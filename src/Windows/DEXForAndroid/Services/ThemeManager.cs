using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace DEXForAndroid.Services;

public static class ThemeManager
{
    public const string SystemTheme = "System";
    public const string LightTheme = "Light";
    public const string DarkTheme = "Dark";

    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;

    private static readonly Uri LightUri = new("pack://application:,,,/DEX4U;component/Themes/ColorsLight.xaml", UriKind.Absolute);
    private static readonly Uri DarkUri = new("pack://application:,,,/DEX4U;component/Themes/ColorsDark.xaml", UriKind.Absolute);

    public static string CurrentTheme { get; private set; } = LightTheme;
    public static bool IsDark => CurrentTheme == DarkTheme;

    public static event EventHandler<bool>? ThemeChanged;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static string Normalize(string? theme)
    {
        var val = theme?.Trim();
        if (string.Equals(val, DarkTheme, StringComparison.OrdinalIgnoreCase))
            return DarkTheme;
        if (string.Equals(val, LightTheme, StringComparison.OrdinalIgnoreCase))
            return LightTheme;
        return SystemTheme;
    }

    public static bool DetectSystemUsesLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var value = key?.GetValue("AppsUseLightTheme");
            if (value is int i)
                return i != 0;
        }
        catch
        {
            // Fall back to light if registry cannot be read.
        }
        return true;
    }

    public static string ResolveTheme(string? setting, bool? systemUsesLight = null)
    {
        var normalized = Normalize(setting);
        if (normalized is DarkTheme or LightTheme)
            return normalized;

        var usesLight = systemUsesLight ?? DetectSystemUsesLightTheme();
        return usesLight ? LightTheme : DarkTheme;
    }

    public static void Apply(string? theme)
    {
        var resolved = ResolveTheme(theme);
        CurrentTheme = resolved;

        var app = Application.Current;
        if (app is not null)
        {
            var merged = app.Resources.MergedDictionaries;
            var targetUri = resolved == DarkTheme ? DarkUri : LightUri;

            for (var i = 0; i < merged.Count; i++)
            {
                var src = merged[i].Source?.OriginalString ?? string.Empty;
                if (src.Contains("ColorsLight.xaml", StringComparison.OrdinalIgnoreCase) ||
                    src.Contains("ColorsDark.xaml", StringComparison.OrdinalIgnoreCase))
                {
                    merged[i] = new ResourceDictionary { Source = targetUri };
                    ThemeChanged?.Invoke(null, resolved == DarkTheme);
                    return;
                }
            }

            merged.Insert(0, new ResourceDictionary { Source = targetUri });
        }

        ThemeChanged?.Invoke(null, resolved == DarkTheme);
    }

    public static void ApplyWindowTitleBarTheme(Window window, bool isDark)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            var darkFlag = isDark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref darkFlag, sizeof(int)) != 0)
                DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeBefore20H1, ref darkFlag, sizeof(int));

            // Win11: seamlessly match title bar background, text, and border (COLORREF = 0x00BBGGRR)
            var captionColor = isDark ? 0x00120F0F : 0x00F5F3F2; // #0F0F12 / #F2F3F5
            var textColor = isDark ? 0x00F5F4F4 : 0x001B1818;    // #F4F4F5 / #18181B
            var borderColor = captionColor;
            DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaTextColor, ref textColor, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderColor, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows versions that do not support DWM caption color attributes.
        }
    }
}
