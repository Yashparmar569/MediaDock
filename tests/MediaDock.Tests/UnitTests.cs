using MediaDock.Core;
using Xunit;

namespace MediaDock.Tests;

public class UrlClassifierTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=jNQXAC9IVRw", Platform.YouTube, UrlKind.Video, "jNQXAC9IVRw")]
    [InlineData("youtube.com/watch?v=jNQXAC9IVRw&list=PL123&t=5", Platform.YouTube, UrlKind.Video, "jNQXAC9IVRw")]
    [InlineData("https://youtu.be/jNQXAC9IVRw?si=abc", Platform.YouTube, UrlKind.Video, "jNQXAC9IVRw")]
    [InlineData("https://m.youtube.com/watch?v=jNQXAC9IVRw", Platform.YouTube, UrlKind.Video, "jNQXAC9IVRw")]
    [InlineData("https://www.youtube.com/shorts/abcdefghijk", Platform.YouTube, UrlKind.Short, "abcdefghijk")]
    [InlineData("https://www.youtube.com/live/abcdefghijk", Platform.YouTube, UrlKind.Video, "abcdefghijk")]
    [InlineData("https://music.youtube.com/watch?v=abcdefghijk", Platform.YouTube, UrlKind.Video, "abcdefghijk")]
    [InlineData("https://www.instagram.com/p/aye83DjauH/?foo=bar#abc", Platform.Instagram, UrlKind.Post, "aye83DjauH")]
    [InlineData("https://instagram.com/reel/C2xOdlGsZ5c", Platform.Instagram, UrlKind.Reel, "C2xOdlGsZ5c")]
    [InlineData("https://www.instagram.com/reels/C2xOdlGsZ5c/", Platform.Instagram, UrlKind.Reel, "C2xOdlGsZ5c")]
    [InlineData("https://www.instagram.com/someuser/reel/C2xOdlGsZ5c/", Platform.Instagram, UrlKind.Reel, "C2xOdlGsZ5c")]
    [InlineData("https://www.instagram.com/stories/user/3123456789/", Platform.Instagram, UrlKind.Story, "3123456789")]
    [InlineData("https://www.pinterest.com/pin/664281013778109217/", Platform.Pinterest, UrlKind.Pin, "664281013778109217")]
    [InlineData("https://co.pinterest.com/pin/824721750502199491/", Platform.Pinterest, UrlKind.Pin, "824721750502199491")]
    [InlineData("https://www.pinterest.co.uk/pin/824721750502199491/", Platform.Pinterest, UrlKind.Pin, "824721750502199491")]
    [InlineData("https://pinterest.com/pin/dive-into-serenity-video-in-2024--2885187256207927", Platform.Pinterest, UrlKind.Pin, "2885187256207927")]
    [InlineData("https://pin.it/3xAbCdE", Platform.Pinterest, UrlKind.ShortLink, null)]
    public void Detects(string url, Platform p, UrlKind k, string? id)
    {
        var u = UrlClassifier.Classify(url);
        Assert.Equal(p, u.Platform); Assert.Equal(k, u.Kind); Assert.Equal(id, u.MediaId);
    }

    [Theory]
    [InlineData("", UrlKind.Invalid)]
    [InlineData("hello world", UrlKind.Invalid)]
    [InlineData("ftp://youtube.com/watch?v=jNQXAC9IVRw", UrlKind.Invalid)]
    [InlineData("https://vimeo.com/12345", UrlKind.Unsupported)]
    [InlineData("https://www.youtube.com/@channel", UrlKind.Unsupported)]
    [InlineData("https://www.youtube.com/playlist?list=PL123", UrlKind.Unsupported)]
    [InlineData("https://www.youtube.com/watch?v=short", UrlKind.Unsupported)]
    [InlineData("https://www.instagram.com/natgeo/", UrlKind.Unsupported)]
    [InlineData("https://www.pinterest.com/someone/board/", UrlKind.Unsupported)]
    [InlineData("https://evil-youtube.com/watch?v=jNQXAC9IVRw", UrlKind.Unsupported)]
    public void Rejects(string url, UrlKind k)
    {
        var u = UrlClassifier.Classify(url);
        Assert.Equal(k, u.Kind); Assert.False(u.IsDownloadable); Assert.False(string.IsNullOrEmpty(u.Reason));
    }

    [Fact] public void NormalizesYouTube() => Assert.Equal("https://www.youtube.com/watch?v=jNQXAC9IVRw", UrlClassifier.Classify("youtu.be/jNQXAC9IVRw").NormalizedUrl);
}

public class FileNamerTests
{
    [Theory]
    [InlineData("a/b\\c:d*e?f\"g<h>i|j", "a_b_c_d_e_f_g_h_i_j")]
    [InlineData("CON", "_CON")]
    [InlineData("nul.txt", "_nul.txt")]
    [InlineData("  trailing dots... ", "trailing dots")]
    [InlineData("", "media")]
    [InlineData("tab\tnew\nline", "tab_new_line")]
    [InlineData("Émoji 🎬 ok", "Émoji 🎬 ok")]
    public void Sanitizes(string input, string expected) => Assert.Equal(expected, FileNamer.Sanitize(input));

    [Fact]
    public void TruncatesWithoutBreakingSurrogates()
    {
        var s = FileNamer.Sanitize(new string('a', 149) + "🎬🎬", 150);
        Assert.True(s.Length <= 150); Assert.False(char.IsHighSurrogate(s[^1]));
    }

    [Fact]
    public void UniqueAddsSuffix()
    {
        var d = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(d, "x.mp4"), "1");
        Assert.Equal(Path.Combine(d, "x (2).mp4"), FileNamer.Unique(d, "x.mp4"));
    }
}

public class ErrorMapperTests
{
    [Theory]
    [InlineData("ERROR: [youtube] abc: Private video. Sign in if you've been granted access", ErrorKind.Private)]
    [InlineData("ERROR: [youtube] abc: Sign in to confirm your age. This video may be inappropriate", ErrorKind.AgeRestricted)]
    [InlineData("ERROR: [youtube] abc: Sign in to confirm you’re not a bot.", ErrorKind.BotCheck)]
    [InlineData("ERROR: [Instagram] X: Requested content is not available, rate-limit reached or login required. Use --cookies", ErrorKind.AuthRequired)]
    [InlineData("ERROR: [instagram:story] 1: You need to log in to access this content.", ErrorKind.AuthRequired)]
    [InlineData("ERROR: [youtube] abc: Video unavailable", ErrorKind.NotFoundOrExpired)]
    [InlineData("ERROR: [Pinterest] 1: Unable to download JSON metadata: HTTP Error 404: Not Found", ErrorKind.NotFoundOrExpired)]
    [InlineData("ERROR: unable to write data: [Errno 28] No space left on device", ErrorKind.LowDisk)]
    [InlineData("OSError: [WinError 112] There is not enough space on the disk", ErrorKind.LowDisk)]
    [InlineData("ERROR: [youtube] abc: This video is DRM protected", ErrorKind.Drm)]
    [InlineData("ERROR: Unable to download webpage: <urlopen error [Errno -3] Temporary failure in name resolution>", ErrorKind.Network)]
    [InlineData("ERROR: [Instagram] x: There's no video in this post", ErrorKind.NoVideo)]
    [InlineData("ERROR: [youtube] x: Requested format is not available", ErrorKind.FormatUnavailable)]
    [InlineData("ERROR: HTTP Error 429: Too Many Requests", ErrorKind.RateLimited)]
    [InlineData("ERROR: Unsupported URL: https://example.com", ErrorKind.Unsupported)]
    [InlineData("ERROR: unable to download video data: HTTP Error 403: Forbidden", ErrorKind.Forbidden)]
    [InlineData("ERROR: [youtube] aaaaaaaaaaa: This video is unavailable", ErrorKind.NotFoundOrExpired)]
    [InlineData("something odd", ErrorKind.Unknown)]
    public void Maps(string stderr, ErrorKind k) => Assert.Equal(k, ErrorMapper.Classify(stderr));

    [Fact]
    public void EveryKindHasMessage()
    {
        foreach (ErrorKind k in Enum.GetValues<ErrorKind>()) Assert.False(string.IsNullOrWhiteSpace(ErrorMapper.Message(k, Platform.Instagram)));
    }
}

public class ProgressAndDiskTests
{
    [Fact]
    public void ParsesProgress()
    {
        int part = 0; double last = -1;
        var p = YtDlpClient.ParseProgress("MDPROG|downloading|5242880|10485760|NA|1048576.5|5", ref part, ref last)!;
        Assert.Equal(50, p.Percent!.Value, 1); Assert.Equal(5, p.EtaSeconds); Assert.Equal(1048576.5, p.SpeedBytesPerSec);
        var p2 = YtDlpClient.ParseProgress("MDPROG|downloading|100|NA|1000|NA|NA", ref part, ref last)!;
        Assert.Equal(10, p2.Percent!.Value, 1); Assert.Equal(1, part); Assert.Contains("part 2", p2.Phase);
        var p3 = YtDlpClient.ParseProgress("MDPROG|downloading|100|NA|NA|NA|NA", ref part, ref last)!;
        Assert.Null(p3.Percent);
    }

    [Fact]
    public void LowDiskThrows()
    {
        var ex = Assert.Throws<MediaDockException>(() => DiskGuard.Ensure(Path.GetTempPath(), 1_000_000_000, _ => 500_000_000));
        Assert.Equal(ErrorKind.LowDisk, ex.Kind);
        DiskGuard.Ensure(Path.GetTempPath(), 1_000_000, _ => 10_000_000_000);
        Assert.Throws<MediaDockException>(() => DiskGuard.Ensure(Path.GetTempPath(), null, _ => 100_000_000));
    }

    [Fact]
    public async Task VerifierRejectsEmptyAndGarbage()
    {
        var d = Directory.CreateTempSubdirectory().FullName;
        var empty = Path.Combine(d, "e.mp4"); File.WriteAllBytes(empty, Array.Empty<byte>());
        Assert.Equal(ErrorKind.VerificationFailed, (await Assert.ThrowsAsync<MediaDockException>(() => FileVerifier.VerifyAsync(empty, false, null, default))).Kind);
        var junk = Path.Combine(d, "j.mp4"); File.WriteAllText(junk, "this is not a video");
        if (ToolLocator.Find("ffprobe") != null)
            await Assert.ThrowsAsync<MediaDockException>(() => FileVerifier.VerifyAsync(junk, false, null, default));
        var img = Path.Combine(d, "i.jpg"); File.WriteAllText(img, "nope");
        await Assert.ThrowsAsync<MediaDockException>(() => FileVerifier.VerifyAsync(img, true, null, default));
    }
}

public class HistoryTests
{
    [Fact]
    public void SaveFindInterrupt()
    {
        var db = Path.Combine(Directory.CreateTempSubdirectory().FullName, "h.db");
        var h = new HistoryStore(db);
        var f = Path.Combine(Path.GetDirectoryName(db)!, "v.mp4"); File.WriteAllText(f, "x");
        var r = new DownloadRecord { Url = "u", Platform = Platform.YouTube, MediaId = "id1", Title = "T", Quality = "720p", Status = DownloadStatus.Completed, FilePath = f, FileSize = 1 };
        h.Save(r); Assert.True(r.Id > 0);
        Assert.NotNull(h.FindCompleted(Platform.YouTube, "id1", "720p"));
        Assert.Null(h.FindCompleted(Platform.YouTube, "id1", "1080p"));
        File.Delete(f);
        Assert.Null(h.FindCompleted(Platform.YouTube, "id1", "720p")); // file gone -> not a duplicate
        h.Save(new DownloadRecord { Url = "u2", Platform = Platform.Instagram, Title = "T2", Status = DownloadStatus.Downloading });
        Assert.Equal(1, new HistoryStore(db).MarkInterrupted());
        Assert.Equal(DownloadStatus.Interrupted, h.All()[0].Status);
    }
}
