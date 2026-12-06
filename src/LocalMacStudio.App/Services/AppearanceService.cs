using System.Windows;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.App.Services;

public static class AppearanceService
{
    public static FlowDirection Apply(AppLanguage language, AppThemeMode theme)
    {
        Application app = Application.Current;
        if (app is null)
        {
            return language == AppLanguage.Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }

        string themeUri = theme == AppThemeMode.Dark
            ? "Themes/DarkTheme.xaml"
            : "Themes/LightTheme.xaml";

        string langUri = language == AppLanguage.Arabic
            ? "Localization/Strings.ar.xaml"
            : "Localization/Strings.en.xaml";

        ReplaceThemeDictionary(app.Resources.MergedDictionaries, themeUri);
        ReplaceDictionary(app.Resources.MergedDictionaries, "Localization/Strings.", langUri);

        return language == AppLanguage.Arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }

    public static string GetString(string key, string fallback = "")
    {
        if (Application.Current?.TryFindResource(key) is string val)
        {
            return val;
        }
        return fallback;
    }

    private static void ReplaceThemeDictionary(
        IList<ResourceDictionary> merged,
        string newRelativeSource)
    {
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            string? src = merged[i].Source?.OriginalString;
            if (!string.IsNullOrEmpty(src) &&
                (src.Contains("DarkTheme.xaml", StringComparison.OrdinalIgnoreCase) ||
                 src.Contains("LightTheme.xaml", StringComparison.OrdinalIgnoreCase)))
            {
                merged.RemoveAt(i);
            }
        }

        // Insert theme dictionary at index 0 so SharedStyles.xaml stays intact after it.
        merged.Insert(0, new ResourceDictionary
        {
            Source = new Uri(newRelativeSource, UriKind.Relative)
        });
    }

    private static void ReplaceDictionary(
        IList<ResourceDictionary> merged,
        string prefix,
        string newRelativeSource)
    {
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            string? src = merged[i].Source?.OriginalString;
            if (!string.IsNullOrEmpty(src) && src.Contains(prefix, StringComparison.OrdinalIgnoreCase))
            {
                merged.RemoveAt(i);
            }
        }

        merged.Add(new ResourceDictionary
        {
            Source = new Uri(newRelativeSource, UriKind.Relative)
        });
    }
}
