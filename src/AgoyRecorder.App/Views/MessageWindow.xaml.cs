using System.Windows;

namespace AgoyRecorder.App.Views;

public partial class MessageWindow : Window
{
    MessageWindow() => InitializeComponent();

    /// <summary>Tells the user something, or asks whether to go ahead.</summary>
    /// <param name="owner">The window it belongs to, or null if none is in view.</param>
    /// <param name="reject">The second button, or null to only tell.</param>
    /// <returns>True if the first button was pressed.</returns>
    public static bool Show(Window? owner, string heading, string message, string? details = null,
        string accept = "Close", string? reject = null)
    {
        var window = new MessageWindow();
        window.Heading.Text = heading;
        window.Message.Text = message;
        window.Details.Text = details ?? "";
        window.Details.Visibility = string.IsNullOrWhiteSpace(details) ? Visibility.Collapsed : Visibility.Visible;
        window.Accept.Content = accept;
        window.Reject.Content = reject;
        window.Reject.Visibility = reject == null ? Visibility.Collapsed : Visibility.Visible;
        // A lone button answers to both Enter and Escape. Of two, the careful one is the default,
        // and looks it.
        if (reject == null) window.Accept.IsDefault = window.Accept.IsCancel = true;
        else
        {
            window.Reject.IsDefault = true;
            window.Accept.ClearValue(StyleProperty);
            window.Reject.SetResourceReference(StyleProperty, "AccentButtonStyle");
        }
        Place(window, owner);
        return window.ShowDialog() == true;
    }

    /// <summary>Centres a window on its owner, or on the screen if the owner is not in view.</summary>
    public static void Place(Window window, Window? owner)
    {
        if (owner is { IsVisible: true })
        {
            window.Owner = owner;
            return;
        }
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.ShowInTaskbar = true;
        window.Loaded += (_, _) => window.Activate();
    }

    void OnAccept(object sender, RoutedEventArgs e) => DialogResult = true;
}
