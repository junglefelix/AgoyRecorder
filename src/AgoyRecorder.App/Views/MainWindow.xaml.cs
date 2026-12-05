using System.ComponentModel;
using System.Windows;
using AgoyRecorder.App.ViewModels;

namespace AgoyRecorder.App.Views;

public partial class MainWindow : Window
{
    readonly MainViewModel _model;
    readonly App _app;
    DateTime _looked;

    internal MainWindow(MainViewModel model, App app)
    {
        _model = model;
        _app = app;
        InitializeComponent();
        DataContext = model;
    }

    public void BringToView()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Focus();
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (WindowState != WindowState.Minimized) return;
        Hide();
        _app.WentToTray();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_app.Exiting) return;
        e.Cancel = true;                            // a running recording is asked about first
        Dispatcher.BeginInvoke(() => _ = _app.ExitAsync());
    }

    // Monitors, cameras and devices come and go, so look again whenever the window is turned to.
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Look(atMostEvery: TimeSpan.FromSeconds(10));
    }

    void OnVideoListOpened(object? sender, EventArgs e) => Look(atMostEvery: TimeSpan.FromSeconds(2));

    void Look(TimeSpan atMostEvery)
    {
        if (DateTime.UtcNow - _looked < atMostEvery) return;
        _looked = DateTime.UtcNow;
        _ = _model.RefreshSourcesAsync();
    }

    async void OnToggle(object sender, RoutedEventArgs e) => await _model.ToggleAsync();

    void OnSettings(object sender, RoutedEventArgs e) => _app.ShowSettings();

    void OnRename(object sender, RoutedEventArgs e) => _app.ShowRename();

    void OnOpenFolder(object sender, RoutedEventArgs e) => _app.OpenRecordingsFolder();

    void OnShowFile(object sender, RoutedEventArgs e)
    {
        if (_model.Notice?.File is { } file) _app.ShowFile(file);
    }

    void OnDismiss(object sender, RoutedEventArgs e) => _model.DismissNotice();

    void OnKeepRecording(object sender, RoutedEventArgs e) => _model.KeepRecording();
}
