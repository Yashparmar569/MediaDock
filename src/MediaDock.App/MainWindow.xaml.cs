using System.Windows;
using System.Windows.Input;
using MediaDock.Core;

namespace MediaDock.App;

public partial class MainWindow : Window
{
    readonly MainViewModel _vm;
    bool _closingConfirmed;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        Loaded += OnLoaded;
        Closing += OnClosing;
    }

    async void OnLoaded(object? s, RoutedEventArgs e)
    {
        if (!_vm.Settings.AcceptedNotice)
        {
            var r = MessageBox.Show(this,
                "MediaDock downloads media from YouTube, Instagram and Pinterest links that you paste.\n\n" +
                "• Only download content you own, that is licensed for download (e.g. Creative Commons), or that you have permission to save.\n" +
                "• Platform terms of service may restrict downloading. You are responsible for how you use this tool.\n" +
                "• MediaDock does not bypass DRM, private accounts or other access controls.\n\nContinue?",
                "Before you start", MessageBoxButton.OKCancel, MessageBoxImage.Information);
            if (r != MessageBoxResult.OK) { _closingConfirmed = true; Close(); return; }
            _vm.Settings.AcceptedNotice = true; _vm.Settings.Save();
        }
        UrlBox.Focus();
        await _vm.StartupAsync();
    }

    void OnUrlKey(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _vm.Go.CanExecute(null)) { _vm.Go.Execute(null); e.Handled = true; }
    }

    void OnDragOver(object s, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.Text) || e.Data.GetDataPresent("UniformResourceLocatorW") ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void OnDrop(object s, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.UnicodeText) is string t) _vm.UrlText = t.Trim();
    }

    async void OnClosing(object? s, System.ComponentModel.CancelEventArgs e)
    {
        if (_closingConfirmed) return;
        e.Cancel = true;
        if (_vm.ActiveCount > 0 && MessageBox.Show(this,
                $"{_vm.ActiveCount} download(s) in progress. They will be paused and can be resumed with Retry next time.\n\nExit now?",
                "MediaDock", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        IsEnabled = false; Title = "MediaDock - closing...";
        try { await _vm.ShutdownAsync(); } catch (Exception ex) { Log.Error("Shutdown", ex); }
        _closingConfirmed = true;
        Close();
    }
}
