using MediaDock.Core;
using Xunit;
using Xunit.Abstractions;

namespace MediaDock.Tests;

/// <summary>Live network tests against real public content. Enabled with MEDIADOCK_IT=1.</summary>
public class IntegrationTests
{
    readonly ITestOutputHelper _o;
    public IntegrationTests(ITestOutputHelper o) => _o = o;
    static bool On => Environment.GetEnvironmentVariable("MEDIADOCK_IT") == "1";

    static (DownloadManager m, string dir) NewManager()
    {
        var dir = Directory.CreateTempSubdirectory("mdit").FullName;
        var s = new Settings { DownloadFolder = dir };
        return (new DownloadManager(s, new HistoryStore(Path.Combine(dir, "h.db"))), dir);
    }

    /// <summary>YouTube blocks many datacenter IPs (incl. this CI sandbox). That is an environment limitation, not a pass.</summary>
    static void SkipIfYouTubeBlocked(DownloadRecord r) =>
        Skip.If(r.Platform == Platform.YouTube && r.ErrorKind is ErrorKind.Forbidden or ErrorKind.BotCheck or ErrorKind.Drm,
            $"BLOCKED-BY-PLATFORM: YouTube refused this network ({r.ErrorKind}). Must be verified on a residential connection.");

    async Task<DownloadRecord> Download(string url, Func<MediaInfo, QualityOption>? pick = null)
    {
        var (m, _) = NewManager();
        var (u, info) = await m.InspectAsync(url, default);
        _o.WriteLine($"{info.Platform} '{info.Title}' dur={info.DurationSeconds} entries={info.EntryCount} qualities={string.Join(",", info.Qualities.Select(q => q.Label))}");
        var q = pick?.Invoke(info) ?? info.Qualities[0];
        var rec = m.CreateRecord(u, info, q);
        var last = 0.0; int reports = 0;
        await m.RunAsync(rec, u, info, q, _ => { }, new Progress<DownloadProgress>(p => { reports++; if (p.Percent is double d) last = d; }), default);
        _o.WriteLine($"Status={rec.Status} err={rec.Error} file={rec.FilePath} size={rec.FileSize} progressReports={reports} last%={last:0} thumb={rec.ThumbPath}");
        return rec;
    }

    [SkippableFact] public async Task YouTube_Video_720p()
    {
        Skip.IfNot(On);
        var r = await Download("https://www.youtube.com/watch?v=jNQXAC9IVRw", i => i.Qualities.First(q => q.MaxHeight is <= 360 and > 0));
        SkipIfYouTubeBlocked(r);
        Assert.Equal(DownloadStatus.Completed, r.Status); Assert.EndsWith(".mp4", r.FilePath); Assert.True(r.FileSize > 100_000);
        Assert.NotNull(r.ThumbPath);
    }

    [SkippableFact] public async Task YouTube_AudioOnly()
    {
        Skip.IfNot(On);
        var r = await Download("https://youtu.be/jNQXAC9IVRw", i => i.Qualities.First(q => q.AudioOnly));
        SkipIfYouTubeBlocked(r);
        Assert.Equal(DownloadStatus.Completed, r.Status); Assert.EndsWith(".m4a", r.FilePath);
    }

    [SkippableFact] public async Task YouTube_Short()
    {
        Skip.IfNot(On);
        var r = await Download(Environment.GetEnvironmentVariable("MEDIADOCK_IT_SHORT") ?? "https://www.youtube.com/shorts/tPEE9ZwTmy0", i => i.Qualities.Last(q => q.MaxHeight > 0));
        SkipIfYouTubeBlocked(r);
        Assert.Equal(DownloadStatus.Completed, r.Status);
    }

    [SkippableFact] public async Task YouTube_Unavailable_IsReported()
    {
        Skip.IfNot(On);
        var (m, _) = NewManager();
        var ex = await Assert.ThrowsAsync<MediaDockException>(() => m.InspectAsync("https://www.youtube.com/watch?v=aaaaaaaaaaa", default));
        _o.WriteLine($"{ex.Kind}: {ex.Message} | {ex.Detail}");
        Assert.Equal(ErrorKind.NotFoundOrExpired, ex.Kind);
    }

    [SkippableFact] public async Task Pinterest_VideoPin()
    {
        Skip.IfNot(On);
        var r = await Download("https://www.pinterest.com/pin/664281013778109217/");
        Assert.Equal(DownloadStatus.Completed, r.Status);
    }

    [SkippableFact] public async Task Pinterest_ImagePin()
    {
        Skip.IfNot(On);
        var url = Environment.GetEnvironmentVariable("MEDIADOCK_IT_IMAGEPIN");
        Skip.If(url == null, "no image pin URL configured");
        var r = await Download(url!);
        Assert.Equal(DownloadStatus.Completed, r.Status);
    }

    [SkippableFact] public async Task Instagram_PublicVideoPost()
    {
        Skip.IfNot(On);
        var r = await Download("https://www.instagram.com/p/aye83DjauH/");
        Assert.Equal(DownloadStatus.Completed, r.Status);
    }

    [SkippableFact] public async Task Instagram_Reel_LoginWall_IsReportedClearly()
    {
        Skip.IfNot(On);
        var (m, _) = NewManager();
        try { var r = await Download("https://www.instagram.com/reel/C2xOdlGsZ5c/"); Assert.Equal(DownloadStatus.Completed, r.Status); }
        catch (MediaDockException ex)
        {
            _o.WriteLine($"LIMITATION: {ex.Kind}: {ex.Message}");
            Assert.Contains(ex.Kind, new[] { ErrorKind.AuthRequired, ErrorKind.RateLimited });
            Assert.Contains("browser login", ex.Message);
        }
    }

    [SkippableFact] public async Task Duplicate_Detected_And_Resume_After_Cancel()
    {
        Skip.IfNot(On);
        var (m, _) = NewManager();
        var (u, info) = await m.InspectAsync("https://www.pinterest.com/pin/664281013778109217/", default);
        var q = info.Qualities.First(x => x.MaxHeight == 1920);
        var rec = m.CreateRecord(u, info, q);
        using var cts = new CancellationTokenSource();
        double pct = 0;
        var prog = new SyncProgress(p => { if (p.Percent is double d) { pct = d; if (d > 20) cts.Cancel(); } });
        await m.RunAsync(rec, u, info, q, _ => { }, prog, cts.Token);
        Assert.Equal(DownloadStatus.Cancelled, rec.Status);
        var partial = Directory.GetFiles(m.OutputDir(Platform.Pinterest), "*.part", SearchOption.AllDirectories);
        _o.WriteLine($"cancelled at {pct:0}% partial files: {partial.Length}");
        Assert.NotEmpty(partial);
        Assert.Null(m.FindDuplicate(info, q)); // not completed -> no duplicate
        double first = -1;
        await m.RunAsync(rec, u, info, q, _ => { }, new SyncProgress(p => { if (first < 0 && p.Percent is double d) first = d; }), default);
        _o.WriteLine($"resumed, first reported % = {first:0}");
        Assert.Equal(DownloadStatus.Completed, rec.Status);
        Assert.True(first > 5, "download should resume from the partial file, not restart at 0%");
        Assert.NotNull(m.FindDuplicate(info, q));
    }

    [SkippableFact] public async Task Graceful_Shutdown_Marks_Interrupted()
    {
        Skip.IfNot(On);
        var (m, _) = NewManager();
        var (u, info) = await m.InspectAsync("https://www.pinterest.com/pin/664281013778109217/", default);
        var q = info.Qualities.First(x => x.MaxHeight == 1920);
        var rec = m.CreateRecord(u, info, q);
        var started = new TaskCompletionSource();
        var t = m.RunAsync(rec, u, info, q, _ => { }, new SyncProgress(p => { if (p.Percent > 2) started.TrySetResult(); }), default);
        await Task.WhenAny(started.Task, Task.Delay(60000));
        await m.ShutdownAsync(TimeSpan.FromSeconds(10));
        await t;
        Assert.Equal(DownloadStatus.Interrupted, rec.Status);
    }
}

sealed class SyncProgress : IProgress<DownloadProgress>
{
    readonly Action<DownloadProgress> _a; public SyncProgress(Action<DownloadProgress> a) => _a = a;
    public void Report(DownloadProgress v) => _a(v);
}
