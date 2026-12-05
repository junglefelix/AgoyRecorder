using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgoyRecorder.App.Services;
using AgoyRecorder.App.ViewModels;
using AgoyRecorder.App.Views;
using AgoyRecorder.Core;
using AgoyRecorder.Core.Audio;
using AgoyRecorder.Core.Recording;
using AgoyRecorder.Core.Settings;
using Microsoft.Win32;

namespace AgoyRecorder.App;

/// <summary>Puts the parts together and owns the windows.</summary>
public partial class App : Application
{
    static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(100);
    static readonly TimeSpan StatusLogInterval = TimeSpan.FromMinutes(1);

    SingleInstance? _instance;
    RollingLog? _log;
    SettingsService _settings = null!;
    WindowsInventory _system = null!;
    Recorder? _recorder;
    MainViewModel _model = null!;
    MainWindow _window = null!;
    TrayIcon? _tray;
    IdleMeters? _meters;
    SuspendWatcher? _sleep;
    HotKeys? _hotKeys;
    IReadOnlyList<(Shortcut Keys, ShortcutAction Action)> _shortcuts = [];
    DispatcherTimer? _timer;
    SettingsWindow? _settingsWindow;
    RenameWindow? _renameWindow;
    BitmapFrame? _idleIcon, _recordingIcon;
    DateTime _statusLogged;
    bool _confirmingExit;
    string _logFolder = "";

    internal bool Exiting { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;     // closing the window may only hide it
        _instance = SingleInstance.Claim();
        if (_instance == null)
        {
            Shutdown();
            return;
        }

        string folder = AppContext.BaseDirectory;           // everything travels with the application
        _logFolder = Path.Combine(folder, "logs");
        _log = new RollingLog(Path.Combine(_logFolder, "agoy.log"));
        Log($"Agoy Recorder {GetType().Assembly.GetName().Version} started from {folder} on {Environment.OSVersion.VersionString}");
        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log("fatal: " + args.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, args) => Log("unnoticed: " + args.Exception);

        _system = new WindowsInventory();
        _settings = new SettingsService(new SettingsStore(folder));
        _recorder = new Recorder(Plan, Log);
        _model = new MainViewModel(_recorder, _settings, _system, action => Dispatcher.BeginInvoke(action), Log);
        _idleIcon = Icon("idle");
        _recordingIcon = Icon("recording");
        _window = new MainWindow(_model, this) { Icon = _idleIcon };
        _tray = new TrayIcon(_model, this);
        _meters = new IdleMeters(Log);

        _model.PropertyChanged += OnModelChanged;
        _model.ProblemFound += ShowProblem;
        _model.Notification += (title, text) =>
        {
            if (!_window.IsActive) _tray.Notify(title, text);
        };
        _sleep = new SuspendWatcher(_recorder.StopForSleep, Log);
        _hotKeys = new HotKeys(action => _ = _model.DoAsync(action));
        _settings.Changed += () => UseShortcuts(always: false);
        UseShortcuts(always: true);
        SystemEvents.DisplaySettingsChanged += OnDisplaysChanged;
        _instance.WhenAskedToShow(() => Dispatcher.BeginInvoke(ShowMainWindow));
        _timer = new DispatcherTimer(TickInterval, DispatcherPriority.Background, (_, _) => Tick(), Dispatcher);

        _window.Show();
        _ = _model.LookAgainAsync();
    }

    void Log(string message) => _log?.Write(message);

    // Runs on a background thread when a recording is about to start.
    PlanResult Plan(string? name)
    {
        var plan = RecordingPlanner.Plan(_settings.Current, _system, name, DateTime.Now);
        if (plan.Request is not { } request) return plan;

        string ffmpegLog = Path.Combine(_logFolder, "ffmpeg.log");
        try
        {
            if (File.Exists(ffmpegLog)) File.Copy(ffmpegLog, Path.Combine(_logFolder, "ffmpeg.previous.log"), true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log("keeping the previous FFmpeg log: " + ex.Message);
        }
        return plan with { Request = request with { FFmpegLogPath = ffmpegLog } };
    }

    void Tick()
    {
        bool inSettings = _settingsWindow?.IsActive == true;
        IReadOnlyList<AudioInput>? wanted =
            !_model.IsIdle ? null
            : inSettings ? _settingsWindow!.Model.ListeningInputs
            : _window.IsActive ? _model.ListeningInputs
            : null;
        var heard = _meters!.Listen(wanted);
        _model.Tick(inSettings ? default : heard);
        _settingsWindow?.Model.ShowLevels(inSettings ? heard : default);

        if (_model.IsRecording && DateTime.UtcNow - _statusLogged >= StatusLogInterval)
        {
            _statusLogged = DateTime.UtcNow;
            if (_recorder!.Describe() is { } detail) Log($"at {_model.ElapsedText}: {detail}");
        }
    }

    void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.State))
        {
            var icon = _model.IsIdle ? _idleIcon : _recordingIcon;
            if (_window.Icon != icon) _window.Icon = icon;
        }
        if (e.PropertyName is nameof(MainViewModel.State) or nameof(MainViewModel.ElapsedText)
            or nameof(MainViewModel.StatusText))
            _tray?.Update();
    }

    static BitmapFrame Icon(string name) => BitmapFrame.Create(new Uri($"pack://application:,,,/Assets/{name}.ico"));

    void OnDisplaysChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() => _ = _model.RefreshSourcesAsync());

    // ----- windows -----

    internal void ShowMainWindow()
    {
        if (!Exiting) _window.BringToView();
    }

    internal void WentToTray()
    {
        if (_settings.Current.TrayHintShown) return;
        _tray?.Notify("Agoy Recorder is still running",
            "Click the pacifier icon by the clock to open it, or right-click it for the menu.");
        if (_settings.Update(s => s.TrayHintShown = true) is { } problem) Log(problem);
    }

    internal void ShowSettings()
    {
        if (_settingsWindow != null)
        {
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(new SettingsViewModel(_settings, _system), recording: !_model.IsIdle);
        _hotKeys?.Release();            // so that the keys in use can be typed into the window
        try
        {
            MessageWindow.Place(_settingsWindow, _window);
            _settingsWindow.ShowDialog();
        }
        finally
        {
            _settingsWindow = null;
            UseShortcuts(always: true);
        }
    }

    void UseShortcuts(bool always)
    {
        if (_hotKeys == null || _settingsWindow != null || Exiting) return;
        var wanted = Shortcut.Wanted(_settings.Current);
        if (!always && wanted.SequenceEqual(_shortcuts)) return;
        _shortcuts = wanted;
        foreach (var refused in _hotKeys.Use(wanted))
            _model.Warn($"The shortcut {refused} does not work, because another program uses it. Choose another in the settings.");
    }

    internal void ShowRename()
    {
        if (_renameWindow != null)
        {
            _renameWindow.Activate();
            return;
        }
        _renameWindow = new RenameWindow(_model);
        try
        {
            MessageWindow.Place(_renameWindow, _window);
            _renameWindow.ShowDialog();
        }
        finally { _renameWindow = null; }
    }

    internal void OpenRecordingsFolder() => Try("The folder could not be opened", () => Desktop.OpenFolder(_model.RecordingsFolder));

    internal void ShowFile(string path) => Try("The file could not be shown", () => Desktop.ShowFile(path));

    void Try(string failure, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            ShowProblem(new Problem(failure, ex.Message));
        }
    }

    void ShowProblem(Problem problem)
    {
        Log($"problem: {problem.Title}: {problem.Message} {problem.Details}");
        if (Exiting) return;
        _window.BringToView();
        MessageWindow.Show(_window, problem.Title, problem.Message, problem.Details);
    }

    // ----- leaving -----

    internal async Task ExitAsync()
    {
        if (Exiting || _confirmingExit) return;
        if (!_model.IsIdle)
        {
            _confirmingExit = true;
            try
            {
                _window.BringToView();
                if (!MessageWindow.Show(_window, "A recording is running",
                        "Stop it, save it and close Agoy Recorder?", accept: "Stop and close", reject: "Keep recording"))
                    return;
                await _model.StopAsync();
            }
            finally { _confirmingExit = false; }
        }
        Exiting = true;
        _window.Close();
        Shutdown();
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        base.OnSessionEnding(e);
        Log("Windows is signing out or shutting down");
        Exiting = true;
        _recorder?.StopForShutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Exiting = true;
        _timer?.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplaysChanged;
        _sleep?.Dispose();
        _hotKeys?.Dispose();
        _recorder?.Dispose();
        _meters?.Dispose();
        _tray?.Dispose();
        _instance?.Dispose();
        Log("closed");
        _log?.Dispose();
        base.OnExit(e);
    }

    // A fault in the interface must not end a recording that is running well.
    void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log("unexpected: " + e.Exception);
        e.Handled = true;
        if (!Exiting && _window != null)
            MessageWindow.Show(_window, "Something went wrong",
                "Agoy Recorder met a problem it did not expect. A recording that is running continues.", e.Exception.ToString());
    }
}
