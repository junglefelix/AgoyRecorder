using System.IO;
using System.Windows;
using AgoyRecorder.App.ViewModels;
using Microsoft.Win32;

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
        _ = model.CheckFFmpegAsync();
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
        (System.Windows.Input.Keyboard.FocusedElement as System.Windows.Controls.TextBox)
            ?.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
        if (Model.Save() is not { } problem)
        {
            Close();
            return;
        }
        MessageWindow.Show(this, "The settings need attention", problem);
    }
}
