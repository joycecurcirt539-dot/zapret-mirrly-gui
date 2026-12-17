using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace ZapretMirrlyGUI.Services;

public static class ThemeTokens
{
    public static string CurrentThemeKey =>
        string.Equals(SettingsManager.Instance.AppTheme, "Light", StringComparison.OrdinalIgnoreCase)
            ? "Light"
            : "Dark";

    public static Brush GetBrush(string key, Brush? fallback = null)
    {
        try
        {
            if (Application.Current?.Resources?.ThemeDictionaries.TryGetValue(CurrentThemeKey, out var dictObj) == true &&
                dictObj is ResourceDictionary dict &&
                dict.TryGetValue(key, out var val) &&
                val is Brush brush)
            {
                return brush;
            }
            if (Application.Current?.Resources?.TryGetValue(key, out var rootVal) == true && rootVal is Brush rootBrush)
            {
                return rootBrush;
            }
        }
        catch { }

        return fallback ?? new SolidColorBrush(Microsoft.UI.Colors.Gray);
    }
}
