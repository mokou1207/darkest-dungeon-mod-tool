using System.Windows;
using System.Windows.Media;
using DarkestDungeonModTool.App.Native;
using DarkestDungeonModTool.App.Services;

namespace DarkestDungeonModTool.App.Views;

public enum DialogIcon
{
    Info,
    Question,
    Warning,
    Error,
    Success,
}

public partial class MessageDialog : Window
{
    public MessageDialog(string title, string message, string primaryText, string? secondaryText, DialogIcon icon)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        PrimaryButton.Content = primaryText;
        if (secondaryText is null)
        {
            SecondaryButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            SecondaryButton.Content = secondaryText;
        }

        var (geometryKey, brushKey) = icon switch
        {
            DialogIcon.Question => ("IconInfo", "Accent"),
            DialogIcon.Warning => ("IconInfo", "Warning"),
            DialogIcon.Error => ("IconClose", "Danger"),
            DialogIcon.Success => ("IconCheck", "Success"),
            _ => ("IconInfo", "Accent"),
        };
        IconPath.Data = (Geometry)FindResource(geometryKey);
        IconPath.Fill = (Brush)FindResource(brushKey);

        SourceInitialized += (_, _) => NativeMethods.SetDarkTitleBar(this, ThemeService.Current == "dark");
        Loaded += (_, _) =>
        {
            if (secondaryText is null)
            {
                PrimaryButton.Focus();
            }
            else
            {
                PrimaryButton.Focus();
            }
        };
    }

    private void PrimaryButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void SecondaryButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
