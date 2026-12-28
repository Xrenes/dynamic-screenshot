using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace DynamicScreenshot.App.Dialogs;

/// <summary>A themed two-button confirmation dialog. Enter = primary, Esc = secondary.</summary>
internal partial class MessageDialog : Window
{
    private MessageDialog() => InitializeComponent();

    public static bool Show(Window? owner, string title, string message, string primary, string secondary, bool danger = false, bool isQuestion = false)
    {
        var dialog = new MessageDialog();
        if (owner is { IsVisible: true })
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            dialog.Topmost = true; // nothing of ours is in front, so it could open behind other windows
        }

        dialog.TitleText.Text = title;
        dialog.MessageText.Text = message;
        dialog.PrimaryButton.Content = primary;
        dialog.SecondaryButton.Content = secondary;
        if (isQuestion)
        {
            dialog.TitleIcon.Data = (Geometry)dialog.FindResource("Icon.Logo");
            dialog.TitleIcon.Foreground = (Brush)dialog.FindResource("Brush.AccentText");
        }

        if (danger)
        {
            dialog.PrimaryButton.Background = (Brush)dialog.FindResource("Brush.Danger");
        }

        dialog.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Enter)
            {
                dialog.DialogResult = e.Key == Key.Enter;
                e.Handled = true;
            }
        };
        return dialog.ShowDialog() == true;
    }

    private void OnPrimary(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnSecondary(object sender, RoutedEventArgs e) => DialogResult = false;
}
