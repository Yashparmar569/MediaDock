using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace MediaDock.App;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; Raise(name); return true;
    }
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class Relay : ICommand
{
    readonly Action<object?> _run; readonly Func<object?, bool>? _can;
    public Relay(Action<object?> run, Func<object?, bool>? can = null) { _run = run; _can = can; }
    public Relay(Action run, Func<bool>? can = null) : this(_ => run(), can == null ? null : _ => can()) { }
    public bool CanExecute(object? p) => _can?.Invoke(p) ?? true;
    public void Execute(object? p) => _run(p);
    public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
}

/// <summary>Loads an image from disk without locking the file; null-safe.</summary>
public sealed class PathToImage : IValueConverter
{
    public object? Convert(object? v, Type t, object? p, CultureInfo c)
    {
        if (v is not string path || !File.Exists(path)) return null;
        try
        {
            var bi = new BitmapImage();
            bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 240; bi.UriSource = new Uri(path); bi.EndInit(); bi.Freeze();
            return bi;
        }
        catch { return null; }
    }
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class BoolToVis : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => (v is true) ^ (p as string == "invert") ? Visibility.Visible : Visibility.Collapsed;
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}

public sealed class NullToVis : IValueConverter
{
    public object Convert(object? v, Type t, object? p, CultureInfo c) => (v == null || v as string == "") ^ (p as string == "invert") ? Visibility.Collapsed : Visibility.Visible;
    public object ConvertBack(object? v, Type t, object? p, CultureInfo c) => throw new NotSupportedException();
}
