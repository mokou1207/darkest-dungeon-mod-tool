using System.Windows;
using DarkestDungeonModTool.App.Native;
using DarkestDungeonModTool.App.Services;

namespace DarkestDungeonModTool.App.Views;

public partial class InputDialog : Window
{
    public InputDialog(string title, string label, string initialValue = "")
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        LabelText.Text = label;
        Input.Text = initialValue;
        SourceInitialized += (_, _) => NativeMethods.SetDarkTitleBar(this, ThemeService.Current == "dark");
        Loaded += (_, _) =>
        {
            Input.Focus();
            Input.SelectAll();
        };
    }

    public string Value => Input.Text;

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
