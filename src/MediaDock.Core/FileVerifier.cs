using System.Globalization;
using System.Text.Json;

namespace MediaDock.Core;

/// <summary>A download is only "Completed" after this passes.</summary>
public static class FileVerifier
{
    public static async Task VerifyAsync(string path, bool isImage, double? expectedDuration, CancellationToken ct)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists) throw Fail($"File missing: {path}");
        if (fi.Length == 0) throw Fail("File is empty.");
        if (path.EndsWith(".part", StringComparison.OrdinalIgnoreCase)) throw Fail("File is still a partial download.");

        if (isImage || IsImageExt(path))
        {
            var head = new byte[12];
            await using (var fs = File.OpenRead(path)) _ = await fs.ReadAsync(head, ct);
            bool ok = (head[0] == 0xFF && head[1] == 0xD8) || (head[0] == 0x89 && head[1] == 0x50 && head[2] == 0x4E && head[3] == 0x47)
                   || (head[0] == 'G' && head[1] == 'I' && head[2] == 'F') || (head[0] == 'R' && head[1] == 'I' && head[2] == 'F' && head[3] == 'F' && head[8] == 'W' && head[9] == 'E');
            if (!ok) throw Fail("File is not a valid image.");
            return;
        }

        var ffprobe = ToolLocator.Find("ffprobe");
        if (ffprobe == null) { Log.Warn("ffprobe missing - only size check performed"); return; }
        var r = await ProcessRunner.RunAsync(ffprobe, new[] { "-v", "error", "-show_entries", "format=duration:stream=codec_type", "-of", "json", path }, null, ct);
        if (r.ExitCode != 0) throw Fail("Media file could not be read: " + r.StdErr.Trim());
        using var doc = JsonDocument.Parse(r.StdOut);
        var streams = doc.RootElement.TryGetProperty("streams", out var s) ? s.GetArrayLength() : 0;
        if (streams == 0) throw Fail("Media file contains no audio/video streams.");
        if (expectedDuration is > 0 && doc.RootElement.TryGetProperty("format", out var f) && f.TryGetProperty("duration", out var d)
            && double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var actual))
        {
            var tol = Math.Max(3, expectedDuration.Value * 0.05);
            if (Math.Abs(actual - expectedDuration.Value) > tol) throw Fail($"Duration mismatch: expected {expectedDuration:0}s, got {actual:0}s (truncated download?)");
        }
    }

    static bool IsImageExt(string p) => Path.GetExtension(p).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif";
    static MediaDockException Fail(string detail) => new(ErrorKind.VerificationFailed, ErrorMapper.Message(ErrorKind.VerificationFailed, Platform.Unknown), detail);
}

public static class DiskGuard
{
    public const long Margin = 200L * 1024 * 1024;
    public const long UnknownSizeMinimum = 500L * 1024 * 1024;

    public static long FreeBytes(string dir)
    {
        Directory.CreateDirectory(dir);
        return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dir))!).AvailableFreeSpace;
    }

    public static void Ensure(string dir, long? estimatedBytes, Func<string, long>? free = null)
    {
        var have = (free ?? FreeBytes)(dir);
        var need = estimatedBytes is > 0 ? (long)(estimatedBytes.Value * 1.1) + Margin : UnknownSizeMinimum;
        if (have < need)
            throw new MediaDockException(ErrorKind.LowDisk, ErrorMapper.Message(ErrorKind.LowDisk, Platform.Unknown),
                $"Need ~{Format.Bytes(need)}, only {Format.Bytes(have)} free on {Path.GetPathRoot(Path.GetFullPath(dir))}");
    }
}
