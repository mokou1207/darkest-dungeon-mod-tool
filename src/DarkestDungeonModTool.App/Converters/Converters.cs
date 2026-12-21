using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DarkestDungeonModTool.Core.Models;
using DarkestDungeonModTool.Core.Services;

namespace DarkestDungeonModTool.App.Converters;

/// <summary>Mod 预览图：读取 mod 目录图片，失败时使用内置默认图。</summary>
public sealed class ModImageConverter : IValueConverter
{
    private static readonly Dictionary<string, BitmapImage?> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();
    private static BitmapImage? _default;

    public static void ClearCache()
    {
        lock (Sync) Cache.Clear();
    }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        string? path = value switch
        {
            ModInfo mod => mod.PreviewImagePath,
            ActiveModEntryLike entry => entry.PreviewImagePath,
            string text when !string.IsNullOrWhiteSpace(text) => text,
            _ => null,
        };
        if (string.IsNullOrWhiteSpace(path)) return GetDefault();

        lock (Sync)
        {
            if (Cache.TryGetValue(path, out var cached))
                return cached ?? GetDefault();
        }

        if (!File.Exists(path))
        {
            lock (Sync) Cache[path] = null;
            return GetDefault();
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 96;
            image.DecodePixelHeight = 96;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            lock (Sync) Cache[path] = image;
            return image;
        }
        catch
        {
            lock (Sync) Cache[path] = null;
            return GetDefault();
        }
    }

    private static BitmapImage GetDefault()
    {
        if (_default is not null) return _default;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 96;
        image.DecodePixelHeight = 96;
        image.UriSource = new Uri("pack://application:,,,/Assets/default_mod_preview.jpg", UriKind.Absolute);
        image.EndInit();
        image.Freeze();
        _default = image;
        return image;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>供转换器兼容 active 条目（避免 App 转换器直接依赖具体 VM 类型）。</summary>
public interface ActiveModEntryLike
{
    string? PreviewImagePath { get; }
}

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is bool b && b;
        if (Invert) flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Visibility v && v == Visibility.Visible;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && !b;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && !b;
}

public sealed class IndexPlusOneConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is int index ? (index + 1).ToString() : "?";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class CountToVisibilityConverter : IValueConverter
{
    public bool GreaterThanZero { get; set; } = true;

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var count = value is int n ? n : 0;
        var visible = GreaterThanZero ? count > 0 : count <= 0;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class DifficultyBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var mode = value as string;
        var key = mode switch
        {
            "bloodmoon" => "Danger",
            "new_game_plus" => "Warning",
            "radiant" => "Success",
            _ => "TextSecondary",
        };
        return Application.Current.TryFindResource(key) as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class ModSourceBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var isSteam = value is true;
        return Application.Current.TryFindResource(isSteam ? "Accent" : "Success") as Brush ?? Brushes.Gray;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>把字符串裁剪到指定长度，用于紧凑列表展示。</summary>
public sealed class TruncateConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var text = value as string ?? string.Empty;
        var max = parameter is int n ? n : (int.TryParse(parameter as string, out var p) ? p : 40);
        return text.Length <= max ? text : text[..Math.Max(1, max - 1)] + "…";
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
