using System.Globalization;
using System.Windows;

namespace DEXForAndroid.Services;

public static class LocalizationManager
{
    public const string Auto = "auto";
    public const string Turkish = "tr";
    public const string English = "en";

    private const string TrUriString = "pack://application:,,,/DEX4U;component/Themes/Strings.tr.xaml";
    private const string EnUriString = "pack://application:,,,/DEX4U;component/Themes/Strings.en.xaml";

    public static string CurrentLanguage { get; private set; } = English;
    public static bool IsTurkish => CurrentLanguage == Turkish;

    public static event EventHandler? LanguageChanged;

    public static string NormalizeSetting(string? setting)
    {
        var val = setting?.Trim().ToLowerInvariant();
        return val switch
        {
            Turkish => Turkish,
            English => English,
            _ => Auto
        };
    }

    public static string ResolveLanguage(string? setting, string? uiCultureTwoLetter = null)
    {
        var normalized = NormalizeSetting(setting);
        if (normalized is Turkish or English)
            return normalized;

        var culture = uiCultureTwoLetter ?? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return string.Equals(culture, "tr", StringComparison.OrdinalIgnoreCase) ? Turkish : English;
    }

    public static void Apply(string? setting)
    {
        var resolved = ResolveLanguage(setting);
        CurrentLanguage = resolved;

        var app = Application.Current;
        if (app is not null)
        {
            var merged = app.Resources.MergedDictionaries;
            var targetUri = new Uri(resolved == Turkish ? TrUriString : EnUriString, UriKind.Absolute);

            var replaced = false;
            for (var i = 0; i < merged.Count; i++)
            {
                var src = merged[i].Source?.OriginalString ?? string.Empty;
                if (src.Contains("Strings.tr.xaml", StringComparison.OrdinalIgnoreCase) ||
                    src.Contains("Strings.en.xaml", StringComparison.OrdinalIgnoreCase))
                {
                    merged[i] = new ResourceDictionary { Source = targetUri };
                    replaced = true;
                    break;
                }
            }

            if (!replaced)
                merged.Add(new ResourceDictionary { Source = targetUri });
        }

        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    public static string T(string key, string fallback = "")
    {
        var app = Application.Current;
        if (app is not null && app.TryFindResource(key) is string str)
            return str;
        return string.IsNullOrEmpty(fallback) ? key : fallback;
    }

    public static string Text(string tr, string en) => IsTurkish ? tr : en;
}
