namespace MediaDock.Core;

/// <summary>Turns yt-dlp/OS error text into a category and a plain-language message.</summary>
public static class ErrorMapper
{
    static readonly (ErrorKind Kind, string[] Needles)[] Rules =
    {
        (ErrorKind.LowDisk, new[]{"no space left on device","errno 28","not enough space on the disk","winerror 112"}),
        (ErrorKind.Drm, new[]{"drm protected","this video is drm","drm-protected"}),
        (ErrorKind.Private, new[]{"private video","this account is private","video is private"}),
        (ErrorKind.AgeRestricted, new[]{"confirm your age","age-restricted","age restricted","inappropriate for some users"}),
        (ErrorKind.BotCheck, new[]{"not a bot"}),
        (ErrorKind.RateLimited, new[]{"http error 429","too many requests"}),
        (ErrorKind.AuthRequired, new[]{"login required","log in to access","you need to log in","--cookies","members-only","join this channel","sign in"}),
        (ErrorKind.NotFoundOrExpired, new[]{"video unavailable","video is unavailable","post isn't available","http error 404","has been removed","no longer available","does not exist","this content isn't available","expired","http error 410","not available in your country"}),
        (ErrorKind.Forbidden, new[]{"http error 403","forbidden"}),
        (ErrorKind.NoVideo, new[]{"no video in this post","no video formats found","there's no video"}),
        (ErrorKind.FormatUnavailable, new[]{"requested format is not available"}),
        (ErrorKind.Unsupported, new[]{"unsupported url"}),
        (ErrorKind.Network, new[]{"getaddrinfo","timed out","connection refused","connection reset","network is unreachable","temporary failure in name resolution","winerror 10060","winerror 10054","unable to download webpage","remote end closed","ssl:","certificate verify failed","name or service not known","nodename nor servname"}),
    };

    public static ErrorKind Classify(string text)
    {
        var t = (text ?? "").ToLowerInvariant();
        foreach (var (kind, needles) in Rules)
            foreach (var n in needles) if (t.Contains(n)) return kind;
        return ErrorKind.Unknown;
    }

    public static string Message(ErrorKind k, Platform p) => k switch
    {
        ErrorKind.LowDisk => "Not enough free disk space. Free some space or choose another download folder in Settings.",
        ErrorKind.Drm => "This content is DRM-protected. MediaDock does not download protected content.",
        ErrorKind.Private => "This content is private. MediaDock only downloads what your account is allowed to view.",
        ErrorKind.AgeRestricted => "This video is age-restricted. Sign in to the platform in your browser and enable 'Use browser login' in Settings.",
        ErrorKind.BotCheck => "YouTube asked to confirm you're not a bot. Wait a while, or enable 'Use browser login' in Settings.",
        ErrorKind.RateLimited => $"{p} is rate-limiting requests. Wait a few minutes and press Retry.",
        ErrorKind.AuthRequired => p == Platform.Instagram
            ? "Instagram requires you to be logged in for this post. Log in to Instagram in your browser, then enable 'Use browser login' in Settings and Retry."
            : "This content requires sign-in. Enable 'Use browser login' in Settings and Retry.",
        ErrorKind.NotFoundOrExpired => "The content was not found - it may have been deleted, expired or be unavailable in your region.",
        ErrorKind.Forbidden => $"{p} refused the download (HTTP 403). Try: Settings > Update downloader, then Retry. If it persists, {p} may be limiting your network - enabling 'Use browser login' in Settings usually helps.",
        ErrorKind.NoVideo => p == Platform.Instagram ? "This Instagram post contains no video. Photo-only Instagram posts are not supported." : "No downloadable video was found at this link.",
        ErrorKind.FormatUnavailable => "The selected quality is not available. Choose another quality and Retry.",
        ErrorKind.Unsupported => "This link type is not supported.",
        ErrorKind.Network => "Network problem - check your internet connection (or proxy/firewall) and press Retry.",
        ErrorKind.ToolMissing => "A required component is missing. Reinstall MediaDock.",
        ErrorKind.VerificationFailed => "The downloaded file failed verification (incomplete or corrupt). Press Retry.",
        ErrorKind.Cancelled => "Cancelled.",
        _ => "The download failed. See the log (Settings > Open logs) for details, or try updating the downloader in Settings.",
    };

    public static MediaDockException From(string stderr, Platform p)
    {
        var k = Classify(stderr);
        return new MediaDockException(k, Message(k, p), LastErrorLine(stderr));
    }

    public static string LastErrorLine(string s)
    {
        var lines = (s ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return lines.LastOrDefault(l => l.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase)) ?? lines.LastOrDefault() ?? "";
    }
}
