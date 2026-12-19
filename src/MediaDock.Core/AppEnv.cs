using System.Runtime.InteropServices;
using System.Text.Json;

namespace MediaDock.Core;

public static class AppPaths
{
    public static string DataDir { get; } = Init();
    static string Init()
    {
        var d = Environment.GetEnvironmentVariable("MEDIADOCK_DATA");
        if (string.IsNullOrWhiteSpace(d)) d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MediaDock");
        Directory.CreateDirectory(d);
        return d;
    }
    public static string LogDir => Dir("logs");
    public static string ThumbDir => Dir("thumbs");
    public static string DbPath => Path.Combine(DataDir, "history.db");
    public static string SettingsPath => Path.Combine(DataDir, "settings.json");
    static string Dir(string n) { var p = Path.Combine(DataDir, n); Directory.CreateDirectory(p); return p; }

    public static string DefaultDownloadDir()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, "Downloads", "MediaDock");
    }
}

public sealed class Settings
{
    public string DownloadFolder { get; set; } = AppPaths.DefaultDownloadDir();
    /// <summary>"", "firefox", "chrome", "edge", "brave", "opera", "vivaldi" - passed to --cookies-from-browser. Opt-in only.</summary>
    public string CookiesFromBrowser { get; set; } = "";
    public string CookiesFile { get; set; } = "";
    public int MaxConcurrent { get; set; } = 2;
    /// <summary>Paste a link -> download starts automatically in best quality.</summary>
    public bool AutoStartOnPaste { get; set; } = true;
    public bool AutoUpdateTools { get; set; } = true;
    public DateTime LastUpdateCheckUtc { get; set; }
    public bool AcceptedNotice { get; set; }
    /// <summary>Test/diagnostic only: disables TLS verification (needed behind TLS-intercepting proxies).</summary>
    public bool InsecureTls { get; set; } = Environment.GetEnvironmentVariable("MEDIADOCK_INSECURE_TLS") == "1";

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = true };
    public static Settings Load()
    {
        try { if (File.Exists(AppPaths.SettingsPath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(AppPaths.SettingsPath)) ?? new(); }
        catch (Exception ex) { Log.Warn("Settings unreadable, using defaults: " + ex.Message); }
        return new Settings();
    }
    public void Save()
    {
        var tmp = AppPaths.SettingsPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Opt));
        File.Move(tmp, AppPaths.SettingsPath, true);
    }
}

public static class Log
{
    static readonly object Gate = new();
    public static void Info(string m) => Write("INFO", m);
    public static void Warn(string m) => Write("WARN", m);
    public static void Error(string m, Exception? ex = null) => Write("ERROR", ex == null ? m : $"{m} | {ex.GetType().Name}: {ex.Message}");
    static void Write(string lvl, string m)
    {
        try
        {
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{lvl}] {m}{Environment.NewLine}";
            lock (Gate) File.AppendAllText(Path.Combine(AppPaths.LogDir, $"mediadock-{DateTime.Now:yyyyMMdd}.log"), line);
        }
        catch { /* logging must never crash the app */ }
    }
}

public static class ToolLocator
{
    static readonly bool Win = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    public static string ToolsDir => Path.Combine(AppContext.BaseDirectory, "tools");

    public static string? Find(string name)
    {
        var exe = Win ? name + ".exe" : name;
        var local = Path.Combine(ToolsDir, exe);
        if (File.Exists(local)) return local;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try { var p = Path.Combine(dir.Trim('"'), exe); if (File.Exists(p)) return p; } catch { }
        }
        return null;
    }

    public static string Require(string name) => Find(name) ?? throw new MediaDockException(ErrorKind.ToolMissing,
        $"Required component '{name}' is missing. Reinstall MediaDock.");
}
