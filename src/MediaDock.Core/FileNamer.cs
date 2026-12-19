using System.Text;

namespace MediaDock.Core;

/// <summary>Produces Windows-safe file names regardless of the host OS.</summary>
public static class FileNamer
{
    static readonly char[] Bad = { '<', '>', ':', '"', '/', '\\', '|', '?', '*' };
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    { "CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9" };

    public static string Sanitize(string? name, int maxLength = 150)
    {
        var sb = new StringBuilder();
        foreach (var c in (name ?? "").Normalize(NormalizationForm.FormC))
        {
            if (c < 32 || Array.IndexOf(Bad, c) >= 0) sb.Append('_');
            else sb.Append(c);
        }
        var s = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim().TrimEnd('.', ' ');
        if (s.Length > maxLength)
        {
            s = s[..maxLength];
            if (char.IsHighSurrogate(s[^1])) s = s[..^1];
            s = s.TrimEnd('.', ' ');
        }
        if (s.Length == 0) s = "media";
        var stem = s.Split('.')[0];
        if (Reserved.Contains(stem)) s = "_" + s;
        return s;
    }

    /// <summary>Returns a path that does not exist yet, appending (2), (3)...</summary>
    public static string Unique(string dir, string fileName)
    {
        var path = Path.Combine(dir, fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName); var ext = Path.GetExtension(fileName);
        for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{stem} ({i}){ext}");
        return path;
    }
}
