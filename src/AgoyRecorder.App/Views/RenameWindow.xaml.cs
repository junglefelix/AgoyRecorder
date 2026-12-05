using System.Windows;
using AgoyRecorder.App.ViewModels;

namespace AgoyRecorder.App.Views;

public partial class RenameWindow : Window
{
    readonly MainViewModel _model;

    internal RenameWindow(MainViewModel model)
    {
        _model = model;
        InitializeComponent();

        bool next = model.IsIdle;
        Title = next ? "Name the next recording" : "Rename the recording";
        Question.Text = next ? "Name of the next recording:" : "Name of the current recording:";
        Hint.Text = next
            ? "Leave empty for an automatic name with the date and time."
            : "The file gets this name when the recording ends. Leave empty to keep the name it has.";
        NameBox.Text = model.NameToEdit;
        Loaded += (_, _) =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        };
    }

    void OnAccept(object sender, RoutedEventArgs e)
    {
        if (_model.Rename(NameBox.Text, out var problem))
        {
            DialogResult = true;
            return;
        }
        Error.Text = problem;
        Error.Visibility = Visibility.Visible;
    }
}
