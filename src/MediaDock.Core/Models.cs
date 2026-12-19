namespace MediaDock.Core;

public enum Platform { Unknown, YouTube, Instagram, Pinterest }

public enum UrlKind { Video, Short, Post, Reel, Story, Pin, ShortLink, Invalid, Unsupported }

public sealed record UrlInfo(Platform Platform, UrlKind Kind, string NormalizedUrl, string? MediaId, string? Reason = null)
{
    public bool IsDownloadable => Kind is not (UrlKind.Invalid or UrlKind.Unsupported);
}

public enum DownloadStatus { Queued, Downloading, Verifying, Completed, Failed, Cancelled, Interrupted }

public enum ErrorKind
{
    None, InvalidUrl, Unsupported, Network, AuthRequired, AgeRestricted, BotCheck, Private,
    NotFoundOrExpired, Drm, Forbidden, RateLimited, LowDisk, FormatUnavailable, NoVideo, ToolMissing,
    VerificationFailed, Cancelled, Unknown
}

public sealed class MediaDockException : Exception
{
    public ErrorKind Kind { get; }
    public string? Detail { get; }
    public MediaDockException(ErrorKind kind, string message, string? detail = null) : base(message)
    { Kind = kind; Detail = detail; }
}

public sealed record QualityOption(string Label, string FormatSelector, int? MaxHeight, bool AudioOnly, long? EstimatedBytes, bool IsImage = false)
{
    public override string ToString() => EstimatedBytes is > 0 ? $"{Label}  (~{Format.Bytes(EstimatedBytes.Value)})" : Label;
}

public sealed class MediaInfo
{
    public required string Url { get; init; }
    public required Platform Platform { get; init; }
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? Uploader { get; init; }
    public double? DurationSeconds { get; init; }
    public string? ThumbnailUrl { get; init; }
    public int EntryCount { get; init; } = 1;
    public bool IsImage { get; init; }
    public string? DirectImageUrl { get; init; }
    public List<QualityOption> Qualities { get; init; } = new();
}

public sealed record DownloadProgress(string Phase, double? Percent, long? DownloadedBytes, long? TotalBytes, double? SpeedBytesPerSec, int? EtaSeconds);

public sealed class DownloadRecord
{
    public long Id { get; set; }
    public string Url { get; set; } = "";
    public Platform Platform { get; set; }
    public string? MediaId { get; set; }
    public string Title { get; set; } = "";
    public string Quality { get; set; } = "";
    public string? FilePath { get; set; }
    public long? FileSize { get; set; }
    public string? ThumbPath { get; set; }
    public DownloadStatus Status { get; set; }
    public string? Error { get; set; }
    public ErrorKind ErrorKind { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedUtc { get; set; }
}

public static class Format
{
    public static string Bytes(long b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = b; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{b} B" : $"{v:0.0} {u[i]}";
    }
}
