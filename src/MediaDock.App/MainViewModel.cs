using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using MediaDock.Core;

namespace MediaDock.App;

public sealed class MainViewModel : Observable
{
    public DownloadManager Manager { get; }
    public Settings Settings => Manager.Settings;
    public ObservableCollection<DownloadItemViewModel> Items { get; } = new();
    public ICollectionView YouTubeItems { get; } public ICollectionView InstagramItems { get; } public ICollectionView PinterestItems { get; }

    readonly DispatcherTimer _debounce = new() { Interval = TimeSpan.FromMilliseconds(450) };
    CancellationTokenSource? _inspectCts;
    UrlInfo? _url;
    bool _toolsReady;

    public MainViewModel()
    {
        Manager = new DownloadManager(Settings.Load(), new HistoryStore(AppPaths.DbPath));
        foreach (var r in Manager.History.All()) Items.Add(new DownloadItemViewModel(r, this));
        YouTubeItems = Filter(Platform.YouTube); InstagramItems = Filter(Platform.Instagram); PinterestItems = Filter(Platform.Pinterest);

        _debounce.Tick += async (_, _) => { _debounce.Stop(); await InspectAsync(autoStart: Settings.AutoStartOnPaste); };
        Paste = new Relay(() => { try { if (Clipboard.ContainsText()) { UrlText = Clipboard.GetText().Trim(); } } catch { } });
        Download = new Relay(async () => await DownloadAsync(), () => Preview != null && SelectedQuality != null && !Busy && _toolsReady);
        Go = new Relay(async () => { if (Preview != null && !Busy) await DownloadAsync(); else { _debounce.Stop(); await InspectAsync(autoStart: true); } });
        ClearUrl = new Relay(() => UrlText = "");
        BrowseFolder = new Relay(BrowseDownloadFolder);
        BrowseCookies = new Relay(BrowseCookiesFile);
        SaveSettings = new Relay(() => { Settings.Save(); Banner("Settings saved.", false); });
        OpenLogs = new Relay(() => DownloadItemViewModel.Shell(AppPaths.LogDir));
        OpenDownloads = new Relay(() => { Directory.CreateDirectory(Settings.DownloadFolder); DownloadItemViewModel.Shell(Settings.DownloadFolder); });
        UpdateTools = new Relay(async () => await UpdateToolsAsync(force: true), () => !Updating);
        ClearHistory = new Relay(ClearFinished);
        DismissBanner = new Relay(() => BannerText = null);
    }

    ICollectionView Filter(Platform p)
    {
        var v = new CollectionViewSource { Source = Items }.View;
        v.Filter = o => ((DownloadItemViewModel)o).Platform == p;
        return v;
    }

    // ---------- bindable state ----------
    string _urlText = "";
    public string UrlText
    {
        get => _urlText;
        set
        {
            if (!Set(ref _urlText, value)) return;
            _inspectCts?.Cancel(); Preview = null; Qualities.Clear();
            var u = UrlClassifier.Classify(value);
            _url = u;
            if (string.IsNullOrWhiteSpace(value)) { DetectText = ""; DetectError = false; return; }
            if (!u.IsDownloadable) { DetectText = u.Reason ?? "Unsupported link."; DetectError = true; return; }
            DetectText = $"Detected: {u.Platform} {u.Kind.ToString().ToLowerInvariant()}  - fetching details...";
            DetectError = false;
            SelectedTab = TabFor(u.Platform);
            _debounce.Stop(); _debounce.Start();
        }
    }
    string _detect = ""; public string DetectText { get => _detect; set => Set(ref _detect, value); }
    bool _detectErr; public bool DetectError { get => _detectErr; set => Set(ref _detectErr, value); }
    MediaInfo? _preview; public MediaInfo? Preview { get => _preview; set { Set(ref _preview, value); Raise(nameof(PreviewMeta)); } }
    public string PreviewMeta => Preview == null ? "" : string.Join("  ·  ", new[]
    {
        Preview.Platform.ToString(), Preview.Uploader,
        Preview.DurationSeconds is double d ? TimeSpan.FromSeconds(d).ToString(d >= 3600 ? @"h\:mm\:ss" : @"m\:ss") : null,
        Preview.EntryCount > 1 ? $"{Preview.EntryCount} items" : null, Preview.IsImage ? "Image" : null,
    }.Where(s => !string.IsNullOrEmpty(s)));
    string? _previewThumb; public string? PreviewThumb { get => _previewThumb; set => Set(ref _previewThumb, value); }
    public ObservableCollection<QualityOption> Qualities { get; } = new();
    QualityOption? _q; public QualityOption? SelectedQuality { get => _q; set => Set(ref _q, value); }
    bool _busy; public bool Busy { get => _busy; set => Set(ref _busy, value); }
    int _tab; public int SelectedTab { get => _tab; set => Set(ref _tab, value); }
    string? _banner; public string? BannerText { get => _banner; set => Set(ref _banner, value); }
    bool _bannerErr; public bool BannerIsError { get => _bannerErr; set => Set(ref _bannerErr, value); }
    bool _updating; public bool Updating { get => _updating; set => Set(ref _updating, value); }
    string _versions = ""; public string ToolVersions { get => _versions; set => Set(ref _versions, value); }
    public string[] Browsers { get; } = { "(none)", "firefox", "chrome", "edge", "brave", "opera", "vivaldi" };
    public string BrowserChoice
    {
        get => string.IsNullOrEmpty(Settings.CookiesFromBrowser) ? "(none)" : Settings.CookiesFromBrowser;
        set { Settings.CookiesFromBrowser = value == "(none)" ? "" : value; Settings.Save(); Raise(); }
    }
    public int ActiveCount => Items.Count(i => i.IsActive);

    public ICommand Paste { get; } public ICommand Download { get; } public ICommand Go { get; } public ICommand ClearUrl { get; }
    public ICommand BrowseFolder { get; } public ICommand BrowseCookies { get; } public ICommand SaveSettings { get; }
    public ICommand OpenLogs { get; } public ICommand OpenDownloads { get; } public ICommand UpdateTools { get; }
    public ICommand ClearHistory { get; } public ICommand DismissBanner { get; }

    static int TabFor(Platform p) => p switch { Platform.YouTube => 0, Platform.Instagram => 1, Platform.Pinterest => 2, _ => 0 };
    void Banner(string text, bool error) { BannerText = text; BannerIsError = error; }

    // ---------- startup ----------
    public async Task StartupAsync()
    {
        if (ToolLocator.Find("yt-dlp") == null || ToolLocator.Find("ffmpeg") == null)
        { Banner("Required components (yt-dlp/ffmpeg) are missing from the tools folder. Please reinstall MediaDock.", true); return; }
        if (Settings.AutoUpdateTools && DateTime.UtcNow - Settings.LastUpdateCheckUtc > TimeSpan.FromDays(1)) await UpdateToolsAsync(force: false);
        await RefreshVersionsAsync();
        _toolsReady = true; CommandManager.InvalidateRequerySuggested();
    }

    async Task RefreshVersionsAsync()
    {
        try { ToolVersions = $"yt-dlp {await Manager.YtDlp.VersionAsync(default)}  ·  data: {AppPaths.DataDir}"; }
        catch (Exception ex) { ToolVersions = "yt-dlp unavailable: " + ex.Message; }
    }

    async Task UpdateToolsAsync(bool force)
    {
        if (ActiveCount > 0) { if (force) Banner("Finish or cancel active downloads before updating.", true); return; }
        Updating = true;
        if (force) Banner("Updating downloader...", false);
        try
        {
            var msg = await Manager.YtDlp.UpdateAsync(default);
            Settings.LastUpdateCheckUtc = DateTime.UtcNow; Settings.Save();
            if (force) Banner(msg.Contains("up to date", StringComparison.OrdinalIgnoreCase) ? "Downloader is already up to date." : "Downloader update: " + msg.Split('\n').Last(), false);
        }
        catch (Exception ex) { Log.Warn("Update failed: " + ex.Message); if (force) Banner("Update failed: " + ex.Message, true); }
        finally { Updating = false; await RefreshVersionsAsync(); }
    }

    // ---------- inspect / download ----------
    async Task InspectAsync(bool autoStart)
    {
        if (_url is not { IsDownloadable: true } || !_toolsReady) { if (!_toolsReady && _url?.IsDownloadable == true) DetectText = "Getting ready, please wait..."; return; }
        _inspectCts?.Cancel();
        var cts = _inspectCts = new CancellationTokenSource();
        var text = UrlText;
        Busy = true;
        try
        {
            var (u, info) = await Manager.InspectAsync(text, cts.Token);
            if (cts.IsCancellationRequested || text != UrlText) return;
            _url = u; Preview = info;
            Qualities.Clear(); foreach (var q in info.Qualities) Qualities.Add(q);
            SelectedQuality = Qualities.FirstOrDefault();
            DetectText = $"Ready: {u.Platform} {u.Kind.ToString().ToLowerInvariant()}"; DetectError = false;
            PreviewThumb = null;
            _ = LoadPreviewThumbAsync(info, cts.Token);
            Busy = false;
            if (autoStart) await DownloadAsync();
        }
        catch (OperationCanceledException) { }
        catch (MediaDockException ex) { if (text == UrlText) { DetectText = ex.Message; DetectError = true; } }
        catch (Exception ex) { Log.Error("Inspect", ex); DetectText = "Could not read this link: " + ex.Message; DetectError = true; }
        finally { if (_inspectCts == cts) Busy = false; }
    }

    async Task LoadPreviewThumbAsync(MediaInfo info, CancellationToken ct)
    {
        var p = await Manager.FetchThumbnailAsync(info, ct);
        if (Preview == info) PreviewThumb = p;
    }

    async Task DownloadAsync()
    {
        if (Preview == null || SelectedQuality == null || _url == null) return;
        var info = Preview; var q = SelectedQuality; var u = _url;
        var dup = Manager.FindDuplicate(info, q);
        if (dup != null && MessageBox.Show($"You already downloaded this ({q.Label}) on {dup.CompletedUtc?.ToLocalTime():g}:\n{dup.FilePath}\n\nDownload it again?",
                "Already downloaded", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            var existing = Items.FirstOrDefault(i => i.Record.Id == dup.Id);
            if (existing != null) existing.OpenFolder.Execute(null);
            return;
        }
        if (Items.Any(i => i.IsActive && i.Record.Platform == info.Platform && i.Record.MediaId == info.Id && i.Record.Quality == q.Label))
        { Banner("This item is already downloading.", false); return; }

        var rec = Manager.CreateRecord(u, info, q);
        var vm = new DownloadItemViewModel(rec, this) { Indeterminate = true, Detail = "Queued" };
        Items.Insert(0, vm);
        SelectedTab = TabFor(info.Platform);
        _urlText = ""; Raise(nameof(UrlText)); Preview = null; PreviewThumb = null; Qualities.Clear(); DetectText = ""; // ready for the next link
        await RunAsync(vm, u, info, q);
    }

    async Task RunAsync(DownloadItemViewModel vm, UrlInfo u, MediaInfo info, QualityOption q)
    {
        vm.Cts = new CancellationTokenSource();
        var disp = Application.Current.Dispatcher;
        var progress = new Progress<DownloadProgress>(vm.OnProgress);
        await Manager.RunAsync(vm.Record, u, info, q, _ => disp.BeginInvoke(() => { vm.Refresh(); Raise(nameof(ActiveCount)); }), progress, vm.Cts.Token);
        vm.Refresh();
        if (vm.Record.Status == DownloadStatus.Failed && vm.Record.ErrorKind == ErrorKind.LowDisk) Banner(vm.Record.Error!, true);
    }

    public async void Retry(DownloadItemViewModel vm)
    {
        vm.Record.Status = DownloadStatus.Queued; vm.Record.Error = null; vm.Indeterminate = true; vm.Detail = "Reconnecting..."; vm.Refresh();
        try
        {
            var (u, info) = await Manager.InspectAsync(vm.Record.Url, Manager.ShutdownToken);
            var q = info.Qualities.FirstOrDefault(x => x.Label == vm.Record.Quality) ?? info.Qualities[0];
            vm.Record.Quality = q.Label;
            await RunAsync(vm, u, info, q);
        }
        catch (Exception ex)
        {
            vm.Record.Status = DownloadStatus.Failed;
            vm.Record.Error = ex is MediaDockException m ? m.Message : "Retry failed: " + ex.Message;
            vm.Record.ErrorKind = ex is MediaDockException m2 ? m2.Kind : ErrorKind.Unknown;
            Manager.History.Save(vm.Record); vm.Refresh();
        }
    }

    public void Remove(DownloadItemViewModel vm) { Manager.History.Delete(vm.Record.Id); Items.Remove(vm); }

    void ClearFinished()
    {
        if (MessageBox.Show("Remove all finished/failed entries from history? (Downloaded files are kept.)", "Clear history", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        foreach (var i in Items.Where(i => !i.IsActive).ToList()) Remove(i);
    }

    void BrowseDownloadFolder()
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = "Choose download folder", InitialDirectory = Settings.DownloadFolder };
        if (d.ShowDialog() == true) { Settings.DownloadFolder = d.FolderName; Raise(nameof(Settings)); Settings.Save(); }
    }

    void BrowseCookiesFile()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = "Select cookies.txt (Netscape format)", Filter = "Cookies file|*.txt|All files|*.*" };
        if (d.ShowDialog() == true) { Settings.CookiesFile = d.FileName; Raise(nameof(Settings)); Settings.Save(); }
    }

    public async Task ShutdownAsync()
    {
        _inspectCts?.Cancel();
        Settings.Save();
        await Manager.ShutdownAsync(TimeSpan.FromSeconds(8));
        Manager.Dispose();
    }
}
