using System.Windows;
using System.Windows.Threading;
using MediaDock.Core;

namespace MediaDock.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        Log.Info($"MediaDock {typeof(App).Assembly.GetName().Version} starting on {Environment.OSVersion}");
        DispatcherUnhandledException += OnUiError;
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log.Error("Fatal", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("Unobserved task", a.Exception); a.SetObserved(); };
        base.OnStartup(e);
    }

    void OnUiError(object s, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("UI exception", e.Exception);
        MessageBox.Show("Something went wrong: " + e.Exception.Message + "\n\nDetails were written to the log.", "MediaDock", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
