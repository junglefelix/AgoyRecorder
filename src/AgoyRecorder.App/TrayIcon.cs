using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using AgoyRecorder.App.ViewModels;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace AgoyRecorder.App;

/// <summary>The icon by the clock, red while recording, with its menu and notifications.</summary>
sealed class TrayIcon : IDisposable
{
    const int LongestTip = 127;
    const int NotificationMs = 5000;

    readonly MainViewModel _model;
    readonly App _app;
    readonly Forms.NotifyIcon _icon = new();
    readonly Drawing.Icon _idle = Load("idle"), _recording = Load("recording");

    public TrayIcon(MainViewModel model, App app)
    {
        _model = model;
        _app = app;
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) app.ShowMainWindow();
            else if (e.Button == Forms.MouseButtons.Right) ShowMenu();
        };
        _icon.BalloonTipClicked += (_, _) => app.ShowMainWindow();
        Update();
        _icon.Visible = true;
    }

    static Drawing.Icon Load(string name)
    {
        using var stream = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/{name}.ico")).Stream;
        return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }

    string Status => _model.IsRecording ? $"{_model.StatusText} {_model.ElapsedText}" : _model.StatusText;

    /// <summary>Brings the picture and the tip up to date.</summary>
    public void Update()
    {
        var wanted = _model.IsIdle ? _idle : _recording;
        if (_icon.Icon != wanted) _icon.Icon = wanted;
        string tip = "Agoy Recorder - " + Status;
        _icon.Text = tip.Length > LongestTip ? tip[..LongestTip] : tip;
    }

    public void Notify(string title, string text) =>
        _icon.ShowBalloonTip(NotificationMs, title, text, Forms.ToolTipIcon.None);

    // A WPF menu, so that it matches the rest of the application in light and dark.
    void ShowMenu()
    {
        var menu = new ContextMenu { Placement = PlacementMode.MousePoint };
        menu.Items.Add(new MenuItem { Header = "Status: " + Status, IsEnabled = false });
        menu.Items.Add(Item("Open Agoy Recorder", _app.ShowMainWindow));
        menu.Items.Add(new Separator());
        if (_model.HasQuietWarning) menu.Items.Add(Item("Keep recording although it is quiet", _model.KeepRecording));
        var toggle = Item(_model.IsIdle ? "Start recording" : "Stop recording",
            () => _ = _model.ToggleAsync(), _model.CanToggle);
        toggle.InputGestureText = (_model.IsIdle ? _model.StartShortcutText : _model.StopShortcutText) ?? "";
        menu.Items.Add(toggle);

        var stopAfter = new MenuItem { Header = "Stop after" };
        foreach (var choice in _model.StopAfterChoices)
        {
            var item = Item(choice.Label, () => _model.SelectedStopAfter = choice);
            item.IsChecked = choice == _model.SelectedStopAfter;
            stopAfter.Items.Add(item);
        }
        menu.Items.Add(stopAfter);

        menu.Items.Add(Item(_model.IsIdle ? "Name the next recording…" : "Rename the recording…", _app.ShowRename));
        menu.Items.Add(Item("Open recordings folder", _app.OpenRecordingsFolder));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Settings…", _app.ShowSettings));
        menu.Items.Add(Item("Exit", () => _ = _app.ExitAsync()));

        menu.IsOpen = true;
        // Without the focus the menu would stay open when the user clicks somewhere else.
        if (PresentationSource.FromVisual(menu) is HwndSource window) SetForegroundWindow(window.Handle);
        menu.Focus();
    }

    // The action runs after the menu has closed, so that a dialog it opens is not fighting with it.
    MenuItem Item(string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => _app.Dispatcher.BeginInvoke(action);
        return item;
    }

    public void Dispose()
    {
        _icon.Visible = false;              // otherwise the icon lingers until pointed at
        _icon.Dispose();
        _idle.Dispose();
        _recording.Dispose();
    }

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(nint window);
}
