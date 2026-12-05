using System.IO;
using System.Windows;
using System.Windows.Input;
using AgoyRecorder.App.Services;
using AgoyRecorder.App.ViewModels;
using Microsoft.Win32;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using TextBox = System.Windows.Controls.TextBox;

namespace AgoyRecorder.App.Views;

public partial class SettingsWindow : Window
{
    internal SettingsViewModel Model { get; }

    internal SettingsWindow(SettingsViewModel model, bool recording)
    {
        Model = model;
        InitializeComponent();
        DataContext = model;
        Footer.Text = recording
            ? "A recording is running. Changes apply from the next one."
            : "Changes apply from the next recording.";
        _ = model.LookAsync();
    }

    void OnBackToPreset(object sender, RoutedEventArgs e) => Model.BackToPreset();

    // A shortcut box takes whatever keys are pressed in it.
    void OnShortcutKey(object sender, KeyEventArgs e)
    {
        var key = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        var modifiers = Keyboard.Modifiers;
        // These keep their usual meaning, so that the window can still be used from the keyboard.
        if (key == Key.Tab && modifiers is ModifierKeys.None or ModifierKeys.Shift) return;
        if (key is Key.Escape or Key.Enter && modifiers == ModifierKeys.None) return;

        e.Handled = true;
        bool start = ReferenceEquals(sender, StartBox);
        if (key is Key.Back or Key.Delete && modifiers == ModifierKeys.None) Set(start, "");
        else if (new Shortcut(modifiers, key) is { IsUsable: true } shortcut) Set(start, shortcut.ToString());
    }

    void OnClearStart(object sender, RoutedEventArgs e) => Set(start: true, "");

    void OnClearStop(object sender, RoutedEventArgs e) => Set(start: false, "");

    void Set(bool start, string keys)
    {
        if (start) Model.StartShortcut = keys;
        else Model.StopShortcut = keys;
    }

    void OnBrowseFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Folder for the recordings" };
        if (Directory.Exists(Model.RecordingsFolder)) dialog.InitialDirectory = Model.RecordingsFolder;
        if (dialog.ShowDialog(this) == true) Model.RecordingsFolder = dialog.FolderName;
    }

    void OnBrowseFFmpeg(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "Where is FFmpeg?", Filter = "ffmpeg.exe|ffmpeg.exe|Programs|*.exe" };
        if (Path.GetDirectoryName(Model.FFmpegPath) is { Length: > 0 } folder && Directory.Exists(folder))
            dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) == true) Model.FFmpegPath = dialog.FileName;
    }

    void OnSave(object sender, RoutedEventArgs e)
    {
        // Enter saves without the text box that has the cursor having been left.
        if (Keyboard.FocusedElement is TextBox { IsReadOnly: false } box)
            box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (Model.Save() is not { } problem)
        {
            Close();
            return;
        }
        MessageWindow.Show(this, "The settings need attention", problem);
    }
}
