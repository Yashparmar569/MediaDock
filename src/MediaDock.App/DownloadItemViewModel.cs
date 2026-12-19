using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Media;
using MediaDock.Core;

namespace MediaDock.App;

public sealed class DownloadItemViewModel : Observable
{
    public DownloadRecord Record { get; }
    readonly MainViewModel _owner;
    public CancellationTokenSource? Cts { get; set; }

    public DownloadItemViewModel(DownloadRecord r, MainViewModel owner)
    {
        Record = r; _owner = owner;
        Open = new Relay(() => Shell(Record.FilePath!), () => CanOpen);
        OpenFolder = new Relay(OpenInExplorer, () => Record.FilePath != null || Directory.Exists(_owner.Manager.OutputDir(Record.Platform)));
        Retry = new Relay(() => _owner.Retry(this), () => CanRetry);
        Cancel = new Relay(() => Cts?.Cancel(), () => CanCancel);
        Remove = new Relay(() => _owner.Remove(this), () => !CanCancel);
        CopyLink = new Relay(() => { try { System.Windows.Clipboard.SetText(Record.Url); } catch { } });
    }

    public ICommand Open { get; } public ICommand OpenFolder { get; } public ICommand Retry { get; }
    public ICommand Cancel { get; } public ICommand Remove { get; } public ICommand CopyLink { get; }

    public string Title => Record.Title;
    public Platform Platform => Record.Platform;
    public string PlatformText => Record.Platform.ToString();
    public string? Thumb => Record.ThumbPath;
    public string Quality => Record.Quality;
    public string DateText => (Record.CompletedUtc ?? Record.CreatedUtc).ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    public string SizeText => Record.FileSize is > 0 ? Format.Bytes(Record.FileSize.Value) : "";
    public string FileName => Record.FilePath != null ? Path.GetFileName(Record.FilePath) : "";
    public bool FileMissing => Record.Status == DownloadStatus.Completed && (Record.FilePath == null || !File.Exists(Record.FilePath));
    public string StatusText => FileMissing ? "File moved/deleted" : Record.Status switch
    {
        DownloadStatus.Downloading => "Downloading", DownloadStatus.Verifying => "Verifying",
        DownloadStatus.Queued => "Queued", DownloadStatus.Completed => "Completed", DownloadStatus.Failed => "Failed",
        DownloadStatus.Cancelled => "Cancelled", _ => "Interrupted",
    };
    public Brush StatusBrush => (Brush)System.Windows.Application.Current.Resources[
        Record.Status == DownloadStatus.Completed && !FileMissing ? "Ok" : Record.Status is DownloadStatus.Failed ? "Err" : "Sub"];
    public bool IsActive => Record.Status is DownloadStatus.Queued or DownloadStatus.Downloading or DownloadStatus.Verifying;
    public bool CanOpen => Record.Status == DownloadStatus.Completed && !FileMissing;
    public bool CanRetry => !IsActive && (Record.Status != DownloadStatus.Completed || FileMissing);
    public bool CanCancel => IsActive;
    public string? ErrorText => Record.Status is DownloadStatus.Failed or DownloadStatus.Cancelled or DownloadStatus.Interrupted ? Record.Error : null;

    double _progress; public double Progress { get => _progress; set => Set(ref _progress, value); }
    bool _indeterminate; public bool Indeterminate { get => _indeterminate; set => Set(ref _indeterminate, value); }
    string _detail = ""; public string Detail { get => _detail; set => Set(ref _detail, value); }

    public void OnProgress(DownloadProgress p)
    {
        Indeterminate = p.Percent == null;
        if (p.Percent is double d) Progress = d;
        var parts = new List<string> { p.Phase };
        if (p.Percent is double pc) parts.Add($"{pc:0.0}%");
        if (p.DownloadedBytes is long done) parts.Add(p.TotalBytes is long t ? $"{Format.Bytes(done)} / {Format.Bytes(t)}" : Format.Bytes(done));
        if (p.SpeedBytesPerSec is double s && s > 0) parts.Add($"{Format.Bytes((long)s)}/s");
        if (p.EtaSeconds is int e && e >= 0) parts.Add($"ETA {TimeSpan.FromSeconds(e):mm\\:ss}");
        Detail = string.Join("  ·  ", parts);
    }

    public void Refresh()
    {
        if (!IsActive) { Indeterminate = false; Detail = ""; if (Record.Status == DownloadStatus.Completed) Progress = 100; }
        foreach (var n in new[] { nameof(Title), nameof(Thumb), nameof(DateText), nameof(SizeText), nameof(FileName), nameof(StatusText), nameof(StatusBrush),
            nameof(IsActive), nameof(CanOpen), nameof(CanRetry), nameof(CanCancel), nameof(ErrorText), nameof(FileMissing) }) Raise(n);
        CommandManager.InvalidateRequerySuggested();
    }

    void OpenInExplorer()
    {
        if (Record.FilePath != null && File.Exists(Record.FilePath)) Process.Start("explorer.exe", $"/select,\"{Record.FilePath}\"");
        else Shell(_owner.Manager.OutputDir(Record.Platform));
    }

    internal static void Shell(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception ex) { Log.Warn("Open failed: " + ex.Message); System.Windows.MessageBox.Show("Could not open: " + ex.Message, "MediaDock"); }
    }
}
