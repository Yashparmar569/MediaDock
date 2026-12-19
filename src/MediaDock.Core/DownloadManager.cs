using System.Net;

namespace MediaDock.Core;

/// <summary>Orchestrates: classify -> metadata -> duplicate check -> disk check -> download -> verify -> history.</summary>
public sealed class DownloadManager : IDisposable
{
    public Settings Settings { get; }
    public HistoryStore History { get; }
    public YtDlpClient YtDlp { get; }
    readonly PinterestImages _pins;
    readonly HttpClient _http;
    readonly SemaphoreSlim _slots;
    readonly SemaphoreSlim _igGate = new(1, 1);
    DateTime _lastIg = DateTime.MinValue;
    readonly CancellationTokenSource _shutdown = new();
    readonly HashSet<Task> _running = new();

    public static readonly TimeSpan InstagramSpacing = TimeSpan.FromSeconds(4);

    public DownloadManager(Settings settings, HistoryStore history)
    {
        Settings = settings; History = history; YtDlp = new YtDlpClient(settings);
        var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = true };
        if (settings.InsecureTls) handler.ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator;
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36");
        _pins = new PinterestImages(_http);
        _slots = new SemaphoreSlim(Math.Clamp(settings.MaxConcurrent, 1, 4));
        var n = history.MarkInterrupted(); if (n > 0) Log.Info($"{n} unfinished downloads marked Interrupted");
    }

    public CancellationToken ShutdownToken => _shutdown.Token;

    /// <summary>Resolves short links (pin.it) and fetches preview info.</summary>
    public async Task<(UrlInfo Url, MediaInfo Info)> InspectAsync(string rawUrl, CancellationToken ct)
    {
        var u = UrlClassifier.Classify(rawUrl);
        if (u.Kind == UrlKind.Invalid) throw new MediaDockException(ErrorKind.InvalidUrl, u.Reason ?? "Invalid link.");
        if (u.Kind == UrlKind.Unsupported) throw new MediaDockException(ErrorKind.Unsupported, u.Reason ?? "Unsupported link.");
        if (u.Kind == UrlKind.ShortLink)
        {
            string resolved;
            try { resolved = await _pins.ResolveShortLinkAsync(u.NormalizedUrl, ct); }
            catch (HttpRequestException ex) { throw new MediaDockException(ErrorKind.Network, ErrorMapper.Message(ErrorKind.Network, u.Platform), ex.Message); }
            u = UrlClassifier.Classify(resolved);
            if (!u.IsDownloadable || u.Kind == UrlKind.ShortLink) throw new MediaDockException(ErrorKind.Unsupported, "This pin.it link doesn't point to a single pin.");
        }
        using var lcts = CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdown.Token);
        if (u.Platform == Platform.Instagram) await SpaceInstagramAsync(lcts.Token);
        try { return (u, await YtDlp.GetInfoAsync(u, lcts.Token)); }
        catch (MediaDockException ex) when (u.Platform == Platform.Pinterest && ex.Kind is ErrorKind.NoVideo or ErrorKind.Unknown or ErrorKind.NotFoundOrExpired)
        {
            Log.Info("No video on pin, trying image: " + ex.Detail);
            return (u, await _pins.GetInfoAsync(u, lcts.Token));
        }
    }

    public Task<string?> FetchThumbnailAsync(MediaInfo info, CancellationToken ct) => Thumbnails.FetchAsync(_http, info, ct);

    public DownloadRecord? FindDuplicate(MediaInfo info, QualityOption q) => History.FindCompleted(info.Platform, info.Id, q.Label);

    public DownloadRecord CreateRecord(UrlInfo u, MediaInfo info, QualityOption q)
    {
        var r = new DownloadRecord { Url = u.NormalizedUrl, Platform = u.Platform, MediaId = info.Id, Title = info.Title, Quality = q.Label, Status = DownloadStatus.Queued };
        History.Save(r);
        return r;
    }

    public string OutputDir(Platform p) => Path.Combine(Settings.DownloadFolder, p.ToString());

    /// <summary>Runs one download to completion. Never reports Completed unless FileVerifier passed.</summary>
    public Task RunAsync(DownloadRecord rec, UrlInfo u, MediaInfo info, QualityOption q, Action<DownloadRecord> onChange,
        IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        var t = RunCoreAsync(rec, u, info, q, onChange, progress, ct);
        lock (_running) _running.Add(t);
        _ = t.ContinueWith(x => { lock (_running) _running.Remove(x); }, TaskScheduler.Default);
        return t;
    }

    async Task RunCoreAsync(DownloadRecord rec, UrlInfo u, MediaInfo info, QualityOption q, Action<DownloadRecord> onChange,
        IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        using var lcts = CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdown.Token);
        var tok = lcts.Token;
        void Set(DownloadStatus s, string? err = null, ErrorKind k = ErrorKind.None) { rec.Status = s; rec.Error = err; rec.ErrorKind = k; History.Save(rec); onChange(rec); }
        try
        {
            Set(DownloadStatus.Queued);
            await _slots.WaitAsync(tok);
            try
            {
                Set(DownloadStatus.Downloading);
                rec.ThumbPath ??= await Thumbnails.FetchAsync(_http, info, tok);
                var dir = OutputDir(u.Platform);
                DiskGuard.Ensure(dir, q.EstimatedBytes);
                if (u.Platform == Platform.Instagram) await SpaceInstagramAsync(tok);

                List<string> files = info.IsImage
                    ? new() { await _pins.DownloadAsync(info, dir, progress, tok) }
                    : (await YtDlp.DownloadAsync(u, q, dir, progress, tok)).Files;

                Set(DownloadStatus.Verifying);
                progress?.Report(new DownloadProgress("Verifying file...", 100, null, null, null, null));
                foreach (var f in files)
                    await FileVerifier.VerifyAsync(f, info.IsImage, info.EntryCount == 1 && !q.AudioOnly ? info.DurationSeconds : null, tok);

                rec.FilePath = files[0];
                rec.FileSize = files.Sum(f => new FileInfo(f).Length);
                if (files.Count > 1) rec.Title = $"{info.Title} ({files.Count} files)";
                rec.CompletedUtc = DateTime.UtcNow;
                Set(DownloadStatus.Completed);
                Log.Info($"Completed #{rec.Id}: {string.Join(", ", files)} ({Format.Bytes(rec.FileSize ?? 0)})");
            }
            finally { _slots.Release(); }
        }
        catch (OperationCanceledException)
        {
            var s = _shutdown.IsCancellationRequested ? DownloadStatus.Interrupted : DownloadStatus.Cancelled;
            Set(s, s == DownloadStatus.Interrupted ? "Interrupted - press Retry to resume." : "Cancelled - press Retry to resume.", ErrorKind.Cancelled);
            Log.Info($"#{rec.Id} {s}");
        }
        catch (MediaDockException ex)
        {
            Log.Warn($"#{rec.Id} failed [{ex.Kind}]: {ex.Message} | {ex.Detail}");
            Set(DownloadStatus.Failed, ex.Message, ex.Kind);
        }
        catch (Exception ex)
        {
            Log.Error($"#{rec.Id} unexpected failure", ex);
            var k = ex is IOException io && ErrorMapper.Classify(io.Message) == ErrorKind.LowDisk ? ErrorKind.LowDisk : ex is HttpRequestException ? ErrorKind.Network : ErrorKind.Unknown;
            Set(DownloadStatus.Failed, ErrorMapper.Message(k, rec.Platform), k);
        }
    }

    async Task SpaceInstagramAsync(CancellationToken ct)
    {
        await _igGate.WaitAsync(ct);
        try
        {
            var wait = _lastIg + InstagramSpacing - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _lastIg = DateTime.UtcNow;
        }
        finally { _igGate.Release(); }
    }

    /// <summary>Graceful shutdown: stop all yt-dlp processes (partial files are kept for resume), wait briefly.</summary>
    public async Task ShutdownAsync(TimeSpan timeout)
    {
        Log.Info("Shutdown requested");
        _shutdown.Cancel();
        Task[] tasks; lock (_running) tasks = _running.ToArray();
        await Task.WhenAny(Task.WhenAll(tasks), Task.Delay(timeout));
        Log.Info("Shutdown complete");
    }

    public void Dispose() { _http.Dispose(); _shutdown.Dispose(); }
}

public static class Thumbnails
{
    /// <summary>Downloads the thumbnail and converts it to a small JPEG (WPF cannot decode WebP natively).</summary>
    public static async Task<string?> FetchAsync(HttpClient http, MediaInfo info, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(info.ThumbnailUrl)) return null;
        try
        {
            var dest = Path.Combine(AppPaths.ThumbDir, FileNamer.Sanitize($"{info.Platform}_{info.Id}", 80) + ".jpg");
            if (File.Exists(dest)) return dest;
            var raw = dest + ".src";
            await File.WriteAllBytesAsync(raw, await http.GetByteArrayAsync(info.ThumbnailUrl, ct), ct);
            var ff = ToolLocator.Find("ffmpeg");
            if (ff != null)
            {
                var r = await ProcessRunner.RunAsync(ff, new[] { "-y", "-v", "error", "-i", raw, "-vf", "scale=320:-2", "-frames:v", "1", dest }, null, ct);
                File.Delete(raw);
                return r.ExitCode == 0 && File.Exists(dest) ? dest : null;
            }
            File.Move(raw, dest, true); return dest;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn("Thumbnail failed: " + ex.Message); return null; }
    }
}
