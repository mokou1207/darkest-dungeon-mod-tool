using System.Windows;

namespace DarkestDungeonModTool.App.Services;

/// <summary>在深色/浅色主题之间切换（替换资源字典）。</summary>
public static class ThemeService
{
    public static string Current { get; private set; } = "dark";

    public static event Action<string>? ThemeChanged;

    public static void Apply(string theme)
    {
        theme = theme == "light" ? "light" : "dark";
        var uri = new Uri($"pack://application:,,,/DarkestDungeonModTool;component/Themes/Colors.{(theme == "light" ? "Light" : "Dark")}.xaml", UriKind.Absolute);
        var dict = new ResourceDictionary { Source = uri };

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var index = -1;
        for (var i = 0; i < dictionaries.Count; i++)
        {
            if (dictionaries[i].Source?.OriginalString.Contains("Colors.", StringComparison.OrdinalIgnoreCase) == true)
            {
                index = i;
                break;
            }
        }
        if (index >= 0) dictionaries[index] = dict;
        else dictionaries.Insert(0, dict);

        Current = theme;
        ThemeChanged?.Invoke(theme);
    }

    public static string Toggle()
    {
        Apply(Current == "dark" ? "light" : "dark");
        return Current;
    }
}
