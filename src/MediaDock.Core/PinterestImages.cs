using System.Net;
using System.Text.RegularExpressions;

namespace MediaDock.Core;

/// <summary>Image pins: yt-dlp only handles video pins, so for public image pins we read the
/// image URL the pin page itself publishes (og:image) and fetch the original-size file from pinimg.com.</summary>
public sealed class PinterestImages
{
    readonly HttpClient _http;
    public PinterestImages(HttpClient http) => _http = http;

    public async Task<string> ResolveShortLinkAsync(string url, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        return resp.RequestMessage?.RequestUri?.ToString() ?? url;
    }

    public async Task<MediaInfo> GetInfoAsync(UrlInfo u, CancellationToken ct)
    {
        string html;
        try { html = await _http.GetStringAsync(u.NormalizedUrl, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        { throw new MediaDockException(ErrorKind.NotFoundOrExpired, ErrorMapper.Message(ErrorKind.NotFoundOrExpired, u.Platform)); }
        catch (HttpRequestException ex) { throw new MediaDockException(ErrorKind.Network, ErrorMapper.Message(ErrorKind.Network, u.Platform), ex.Message); }

        var img = Meta(html, "og:image");
        if (img == null || !img.Contains("pinimg.com"))
            throw new MediaDockException(ErrorKind.NoVideo, "No downloadable video or image was found on this pin (it may be private or removed).");
        var title = WebUtility.HtmlDecode(Meta(html, "og:title") ?? Meta(html, "og:description") ?? "Pinterest image");
        var orig = Regex.Replace(img, @"pinimg\.com/\d+x\d*/", "pinimg.com/originals/");
        return new MediaInfo
        {
            Url = u.NormalizedUrl, Platform = Platform.Pinterest, Id = u.MediaId ?? "pin", Title = title,
            ThumbnailUrl = img, IsImage = true, DirectImageUrl = orig,
            Qualities = { new QualityOption("Original image", "image", null, false, null, IsImage: true) },
        };
    }

    public async Task<string> DownloadAsync(MediaInfo info, string outDir, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(outDir);
        foreach (var url in new[] { info.DirectImageUrl!, info.ThumbnailUrl! }.Distinct())
        {
            using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode) { Log.Warn($"Image {url} -> {(int)resp.StatusCode}"); continue; }
            var ext = resp.Content.Headers.ContentType?.MediaType switch { "image/png" => ".png", "image/gif" => ".gif", "image/webp" => ".webp", _ => Path.GetExtension(new Uri(url).AbsolutePath) is { Length: > 1 } e ? e : ".jpg" };
            var final = FileNamer.Unique(outDir, FileNamer.Sanitize($"{info.Title} [{info.Id}]", 120) + ext);
            var tmp = final + ".part";
            long total = resp.Content.Headers.ContentLength ?? 0, done = 0;
            await using (var src = await resp.Content.ReadAsStreamAsync(ct))
            await using (var dst = File.Create(tmp))
            {
                var buf = new byte[81920]; int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct); done += n;
                    progress?.Report(new DownloadProgress("Downloading image", total > 0 ? done * 100.0 / total : null, done, total > 0 ? total : null, null, null));
                }
            }
            File.Move(tmp, final);
            return final;
        }
        throw new MediaDockException(ErrorKind.NotFoundOrExpired, "The pin image could not be downloaded (link expired or removed).");
    }

    static string? Meta(string html, string prop)
    {
        var m = Regex.Match(html, $@"<meta[^>]+(?:property|name)=""{Regex.Escape(prop)}""[^>]+content=""([^""]+)""", RegexOptions.IgnoreCase);
        if (!m.Success) m = Regex.Match(html, $@"<meta[^>]+content=""([^""]+)""[^>]+(?:property|name)=""{Regex.Escape(prop)}""", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }
}
