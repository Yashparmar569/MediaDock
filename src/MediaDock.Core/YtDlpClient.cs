using System.Globalization;
using System.Text.Json;

namespace MediaDock.Core;

public sealed record DownloadOutcome(List<string> Files);

/// <summary>Thin, testable wrapper around the yt-dlp executable.</summary>
public sealed class YtDlpClient
{
    readonly Settings _s;
    public YtDlpClient(Settings s) => _s = s;

    public const string SortSpec = "res,fps,codec:avc:m4a"; // highest resolution, prefer H.264/AAC (plays everywhere on Windows)

    List<string> Common(Platform p)
    {
        var a = new List<string> { "--ignore-config", "--encoding", "utf-8", "--color", "never", "--no-cache-dir",
            "--socket-timeout", "30", "--retries", "5", "--fragment-retries", "10" };
        var ff = ToolLocator.Find("ffmpeg");
        if (ff != null) { a.Add("--ffmpeg-location"); a.Add(Path.GetDirectoryName(ff)!); }
        if (!string.IsNullOrWhiteSpace(_s.CookiesFile) && File.Exists(_s.CookiesFile)) { a.Add("--cookies"); a.Add(_s.CookiesFile); }
        else if (!string.IsNullOrWhiteSpace(_s.CookiesFromBrowser)) { a.Add("--cookies-from-browser"); a.Add(_s.CookiesFromBrowser); }
        if (_s.InsecureTls) a.Add("--no-check-certificates");
        if (p == Platform.YouTube) a.Add("--no-playlist"); // watch?v=..&list=.. -> only the video
        return a;
    }

    public async Task<MediaInfo> GetInfoAsync(UrlInfo u, CancellationToken ct)
    {
        var exe = ToolLocator.Require("yt-dlp");
        var args = Common(u.Platform); args.AddRange(new[] { "-J", "--", u.NormalizedUrl });
        Log.Info($"Metadata: {u.NormalizedUrl}");
        var r = await ProcessRunner.RunAsync(exe, args, null, ct).ConfigureAwait(false);
        if (r.ExitCode != 0 || !r.StdOut.TrimStart().StartsWith("{"))
        {
            Log.Warn($"Metadata failed ({r.ExitCode}): {ErrorMapper.LastErrorLine(r.StdErr)}");
            throw ErrorMapper.From(r.StdErr, u.Platform);
        }
        return Parse(r.StdOut, u);
    }

    public static MediaInfo Parse(string json, UrlInfo u)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var first = root;
        int count = 1;
        var formats = new List<JsonElement>();
        if (Str(root, "_type") == "playlist" && root.TryGetProperty("entries", out var entries) && entries.ValueKind == JsonValueKind.Array)
        {
            count = entries.GetArrayLength();
            if (count == 0) throw new MediaDockException(ErrorKind.NoVideo, ErrorMapper.Message(ErrorKind.NoVideo, u.Platform));
            first = entries[0];
            foreach (var e in entries.EnumerateArray()) if (e.TryGetProperty("formats", out var f)) formats.AddRange(f.EnumerateArray());
        }
        else if (root.TryGetProperty("formats", out var f)) formats.AddRange(f.EnumerateArray());

        double? dur = Num(first, "duration") ?? Num(root, "duration");
        var info = new MediaInfo
        {
            Url = u.NormalizedUrl, Platform = u.Platform,
            Id = Str(root, "id") ?? u.MediaId ?? "unknown",
            Title = FirstNonEmpty(Str(root, "title"), Str(first, "title"), Str(first, "description")?.Split('\n')[0], u.MediaId, "Untitled")!,
            Uploader = Str(root, "uploader") ?? Str(first, "uploader") ?? Str(first, "channel"),
            DurationSeconds = count == 1 ? dur : null,
            ThumbnailUrl = Str(root, "thumbnail") ?? Str(first, "thumbnail") ?? LastThumb(first),
            EntryCount = count,
        };
        info.Qualities.AddRange(BuildQualities(formats, dur, count));
        return info;
    }

    static List<QualityOption> BuildQualities(List<JsonElement> formats, double? dur, int count)
    {
        var video = new List<(int h, long? size)>(); long? bestAudio = null; bool hasAudioOnly = false;
        foreach (var f in formats)
        {
            var vc = Str(f, "vcodec"); var ac = Str(f, "acodec");
            long? size = (long?)(Num(f, "filesize") ?? Num(f, "filesize_approx"));
            if (size == null && Num(f, "tbr") is double tbr && dur is double d) size = (long)(tbr * 1000 / 8 * d);
            var h = (int?)Num(f, "height");
            if (vc == "none" && ac != null && ac != "none") { hasAudioOnly = true; if (size > (bestAudio ?? 0)) bestAudio = size; }
            else if (h is > 0) video.Add((h.Value, size));
        }
        var list = new List<QualityOption>();
        long? Est(int? max) { var c = video.Where(v => max == null || v.h <= max).OrderByDescending(v => v.h).ThenByDescending(v => v.size ?? 0).FirstOrDefault(); return c.size == null ? null : (c.size + (bestAudio ?? 0)) * Math.Max(1, count); }
        list.Add(new QualityOption("Best available", "bv*+ba/b", null, false, Est(null)));
        foreach (var h in video.Select(v => v.h).Distinct().OrderByDescending(x => x).Where(x => x >= 144))
            list.Add(new QualityOption($"{h}p", $"bv*[height<={h}]+ba/b[height<={h}]/bv*+ba/b", h, false, Est(h)));
        if (hasAudioOnly) list.Add(new QualityOption("Audio only (m4a)", "ba[ext=m4a]/ba/b", null, true, bestAudio * Math.Max(1, count)));
        return list;
    }

    /// <summary>Downloads with real progress. Resumes from .part files automatically (--continue).</summary>
    public async Task<DownloadOutcome> DownloadAsync(UrlInfo u, QualityOption q, string outDir, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        var exe = ToolLocator.Require("yt-dlp");
        Directory.CreateDirectory(outDir);
        var args = Common(u.Platform);
        args.AddRange(new[]
        {
            "-f", q.FormatSelector, "-S", SortSpec,
            "-P", outDir, "-P", "temp:" + Path.Combine(outDir, ".mediadock-partial"),
            "-o", "%(title).120B [%(id)s].%(ext)s",
            "--windows-filenames", "--trim-filenames", "180",
            "--continue", "--no-overwrites", "--no-mtime", "--newline", "--progress", "--no-simulate",
            "--progress-template", "download:MDPROG|%(progress.status)s|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(progress.speed)s|%(progress.eta)s",
            "--print", "after_move:MDFILE|%(filepath)s",
        });
        if (!q.AudioOnly) { args.Add("--merge-output-format"); args.Add("mp4"); }
        args.Add("--"); args.Add(u.NormalizedUrl);

        var files = new List<string>(); int part = 0; double lastPct = -1;
        Log.Info($"Download start: {u.NormalizedUrl} q={q.Label} -> {outDir}");
        var r = await ProcessRunner.RunAsync(exe, args, line =>
        {
            if (line.StartsWith("MDPROG|")) { var p = ParseProgress(line, ref part, ref lastPct); if (p != null) progress?.Report(p); }
            else if (line.StartsWith("MDFILE|")) files.Add(line[7..].Trim());
            else if (line.StartsWith("[Merger]") || line.StartsWith("[VideoConvertor]") || line.StartsWith("[FixupM3u8]")) progress?.Report(new DownloadProgress("Merging audio and video...", null, null, null, null, null));
            else if (line.Contains("has already been downloaded")) progress?.Report(new DownloadProgress("Already on disk", 100, null, null, null, null));
        }, ct, captureStdout: false).ConfigureAwait(false);

        if (r.ExitCode != 0)
        {
            Log.Warn($"yt-dlp exit {r.ExitCode}: {ErrorMapper.LastErrorLine(r.StdErr)}");
            throw ErrorMapper.From(r.StdErr, u.Platform);
        }
        // Fallback if the printed path could not be read (encoding edge cases): locate by [id]
        files = files.Where(File.Exists).Distinct().ToList();
        if (files.Count == 0 && u.MediaId != null)
            files = Directory.GetFiles(outDir, $"*[[]{u.MediaId}[]]*").Where(f => !f.EndsWith(".part")).ToList();
        if (files.Count == 0) throw new MediaDockException(ErrorKind.VerificationFailed, "The downloader finished but no file was produced.", r.StdErr);
        return new DownloadOutcome(files);
    }

    public static DownloadProgress? ParseProgress(string line, ref int part, ref double lastPct)
    {
        var x = line.Split('|');
        if (x.Length < 7) return null;
        long? L(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? (long)d : null;
        var done = L(x[2]); var total = L(x[3]) ?? L(x[4]);
        double? speed = double.TryParse(x[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var sp) ? sp : null;
        int? eta = (int?)L(x[6]);
        double? pct = done != null && total is > 0 ? Math.Min(100, done.Value * 100.0 / total.Value) : null;
        if (pct != null) { if (pct < lastPct - 30) part++; /* progress never goes backwards within one stream */ lastPct = pct.Value; }
        var phase = x[1] == "finished" ? "Finishing..." : part == 0 ? "Downloading" : $"Downloading (part {part + 1})";
        return new DownloadProgress(phase, pct, done, total, speed, eta);
    }

    public async Task<string> VersionAsync(CancellationToken ct)
    {
        var r = await ProcessRunner.RunAsync(ToolLocator.Require("yt-dlp"), new[] { "--version" }, null, ct);
        return r.StdOut.Trim();
    }

    /// <summary>Self-update of the official yt-dlp.exe (yt-dlp verifies the release checksums itself).</summary>
    public async Task<string> UpdateAsync(CancellationToken ct)
    {
        var args = new List<string> { "-U" }; if (_s.InsecureTls) args.Add("--no-check-certificates");
        var r = await ProcessRunner.RunAsync(ToolLocator.Require("yt-dlp"), args, null, ct);
        var msg = (r.StdOut + r.StdErr).Trim();
        Log.Info("yt-dlp -U: " + msg.Replace('\n', ' '));
        return msg;
    }

    static string? Str(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    static double? Num(JsonElement e, string n) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    static string? FirstNonEmpty(params string?[] s) => s.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
    static string? LastThumb(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("thumbnails", out var t) && t.ValueKind == JsonValueKind.Array && t.GetArrayLength() > 0)
            return Str(t[t.GetArrayLength() - 1], "url");
        return null;
    }
}
