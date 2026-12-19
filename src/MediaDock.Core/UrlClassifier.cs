using System.Text.RegularExpressions;

namespace MediaDock.Core;

/// <summary>Detects platform and URL type. Pure function, no network.</summary>
public static class UrlClassifier
{
    static readonly Regex YtId = new("^[A-Za-z0-9_-]{11}$", RegexOptions.Compiled);
    static readonly Regex PinHost = new(@"^([a-z]{2,3}\.)?pinterest\.[a-z]{2,3}(\.[a-z]{2})?$", RegexOptions.Compiled);

    public static UrlInfo Classify(string? input)
    {
        var text = (input ?? "").Trim().Trim('"', '\'', '<', '>');
        if (text.Length == 0) return Invalid(text, "Paste a link first.");
        if (!text.Contains("://")) text = "https://" + text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https") || !uri.Host.Contains('.'))
            return Invalid(text, "That doesn't look like a web link.");

        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.")) host = host[4..];
        var segs = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var q = ParseQuery(uri.Query);

        // ---------- YouTube ----------
        if (host is "youtu.be")
            return segs.Length >= 1 && YtId.IsMatch(segs[0]) ? Yt(UrlKind.Video, segs[0]) : Unsup(Platform.YouTube, text, "This youtu.be link has no valid video id.");
        if (host is "youtube.com" or "m.youtube.com" or "music.youtube.com" or "youtube-nocookie.com")
        {
            if (segs.Length >= 1 && segs[0] == "watch" && q.TryGetValue("v", out var v) && YtId.IsMatch(v)) return Yt(UrlKind.Video, v);
            if (segs.Length >= 2 && segs[0] is "shorts" && YtId.IsMatch(segs[1])) return Yt(UrlKind.Short, segs[1]);
            if (segs.Length >= 2 && segs[0] is "live" or "embed" or "v" && YtId.IsMatch(segs[1])) return Yt(UrlKind.Video, segs[1]);
            if (segs.Length >= 1 && segs[0] == "playlist")
                return Unsup(Platform.YouTube, text, "Playlists aren't supported yet - open a video from the playlist and paste its link.");
            return Unsup(Platform.YouTube, text, "Channel/home/search pages aren't supported - paste a link to a single video or Short.");
        }

        // ---------- Instagram ----------
        if (host is "instagram.com" or "m.instagram.com" or "instagr.am")
        {
            if (segs.Length >= 2 && segs[0] is "p" or "reel" or "reels" or "tv")
            {
                var kind = segs[0] == "p" ? UrlKind.Post : UrlKind.Reel;
                return new UrlInfo(Platform.Instagram, kind, $"https://www.instagram.com/{(segs[0] == "reels" ? "reel" : segs[0])}/{segs[1]}/", segs[1]);
            }
            // instagram.com/<user>/p/<code> and /<user>/reel/<code>
            if (segs.Length >= 3 && segs[1] is "p" or "reel")
                return new UrlInfo(Platform.Instagram, segs[1] == "p" ? UrlKind.Post : UrlKind.Reel, $"https://www.instagram.com/{segs[1]}/{segs[2]}/", segs[2]);
            if (segs.Length >= 3 && segs[0] == "stories")
                return new UrlInfo(Platform.Instagram, UrlKind.Story, $"https://www.instagram.com/stories/{segs[1]}/{segs[2]}/", segs[2]);
            return Unsup(Platform.Instagram, text, "Profile pages aren't supported - paste a link to a single post, reel or story.");
        }

        // ---------- Pinterest ----------
        if (host == "pin.it")
            return segs.Length >= 1 ? new UrlInfo(Platform.Pinterest, UrlKind.ShortLink, $"https://pin.it/{segs[0]}", null) : Unsup(Platform.Pinterest, text, "Incomplete pin.it link.");
        if (PinHost.IsMatch(host))
        {
            if (segs.Length >= 2 && segs[0] == "pin")
            {
                var m = Regex.Match(segs[1], @"(\d{6,})$");
                if (m.Success) return new UrlInfo(Platform.Pinterest, UrlKind.Pin, $"https://www.pinterest.com/pin/{m.Groups[1].Value}/", m.Groups[1].Value);
            }
            return Unsup(Platform.Pinterest, text, "Boards and profiles aren't supported - open a single pin and paste its link.");
        }

        return new UrlInfo(Platform.Unknown, UrlKind.Unsupported, text, null, "Only YouTube, Instagram and Pinterest links are supported.");

        static UrlInfo Yt(UrlKind k, string id) => new(Platform.YouTube, k, $"https://www.youtube.com/watch?v={id}", id);
    }

    static UrlInfo Invalid(string t, string r) => new(Platform.Unknown, UrlKind.Invalid, t, null, r);
    static UrlInfo Unsup(Platform p, string t, string r) => new(p, UrlKind.Unsupported, t, null, r);

    static Dictionary<string, string> ParseQuery(string query)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            d.TryAdd(Uri.UnescapeDataString(kv[0]), kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "");
        }
        return d;
    }
}
