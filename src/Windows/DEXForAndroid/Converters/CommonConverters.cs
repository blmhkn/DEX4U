using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using DEXForAndroid.Models;

namespace DEXForAndroid.Converters;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var flag = value is bool b && b;
        if (Invert) flag = !flag;
        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public bool Invert { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var isEmpty = string.IsNullOrWhiteSpace(value?.ToString());
        if (Invert) isEmpty = !isEmpty;
        return isEmpty ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class DiagnosticStatusToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush SuccessBrush = new(Color.FromRgb(0x22, 0xC5, 0x5E));
    private static readonly SolidColorBrush WarningBrush = new(Color.FromRgb(0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush ErrorBrush = new(Color.FromRgb(0xEF, 0x44, 0x44));
    private static readonly SolidColorBrush SuccessBg = new(Color.FromArgb(0x26, 0x22, 0xC5, 0x5E));
    private static readonly SolidColorBrush WarningBg = new(Color.FromArgb(0x26, 0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush ErrorBg = new(Color.FromArgb(0x26, 0xEF, 0x44, 0x44));

    public bool IsBackground { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var status = value is DiagnosticStatus s ? s : DiagnosticStatus.Warning;
        return (status, IsBackground) switch
        {
            (DiagnosticStatus.Success, false) => SuccessBrush,
            (DiagnosticStatus.Warning, false) => WarningBrush,
            (DiagnosticStatus.Error, false) => ErrorBrush,
            (DiagnosticStatus.Success, true) => SuccessBg,
            (DiagnosticStatus.Warning, true) => WarningBg,
            _ => ErrorBg
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class LogLevelToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush DarkInfo = new(Color.FromRgb(0xA1, 0xA1, 0xAA));
    private static readonly SolidColorBrush DarkSuccess = new(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly SolidColorBrush DarkWarn = new(Color.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly SolidColorBrush DarkError = new(Color.FromRgb(0xF8, 0x71, 0x71));
    private static readonly SolidColorBrush DarkProcess = new(Color.FromRgb(0xFB, 0x92, 0x3C));

    private static readonly SolidColorBrush LightInfo = new(Color.FromRgb(0x52, 0x52, 0x5B));
    private static readonly SolidColorBrush LightSuccess = new(Color.FromRgb(0x15, 0x80, 0x3D));
    private static readonly SolidColorBrush LightWarn = new(Color.FromRgb(0xB4, 0x53, 0x09));
    private static readonly SolidColorBrush LightError = new(Color.FromRgb(0xB9, 0x1C, 0x1C));
    private static readonly SolidColorBrush LightProcess = new(Color.FromRgb(0xC2, 0x41, 0x0C));

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var isDark = Services.ThemeManager.CurrentTheme == Services.ThemeManager.DarkTheme;
        return value is LogLevel lvl
            ? lvl switch
            {
                LogLevel.Success => isDark ? DarkSuccess : LightSuccess,
                LogLevel.Warning => isDark ? DarkWarn : LightWarn,
                LogLevel.Error => isDark ? DarkError : LightError,
                LogLevel.Process => isDark ? DarkProcess : LightProcess,
                _ => isDark ? DarkInfo : LightInfo
            }
            : (isDark ? DarkInfo : LightInfo);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b ? !b : true;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b ? !b : false;
}

public sealed class BoolToTagConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is bool b && b ? "Active" : string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class IntEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int current && parameter is not null && int.TryParse(parameter.ToString(), out var target))
            return current == target;
        return false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is true && parameter is not null && int.TryParse(parameter.ToString(), out var target))
            return target;
        return Binding.DoNothing;
    }
}

public sealed class CapabilityStateToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush SupportedFg = new(Color.FromRgb(0x4A, 0xDE, 0x80));
    private static readonly SolidColorBrush LimitedFg = new(Color.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly SolidColorBrush UnsupportedFg = new(Color.FromRgb(0xF8, 0x71, 0x71));
    private static readonly SolidColorBrush UnknownFg = new(Color.FromRgb(0x94, 0xA3, 0xB8));

    private static readonly SolidColorBrush SupportedBg = new(Color.FromArgb(0x26, 0x22, 0xC5, 0x5E));
    private static readonly SolidColorBrush LimitedBg = new(Color.FromArgb(0x26, 0xF5, 0x9E, 0x0B));
    private static readonly SolidColorBrush UnsupportedBg = new(Color.FromArgb(0x26, 0xEF, 0x44, 0x44));
    private static readonly SolidColorBrush UnknownBg = new(Color.FromArgb(0x26, 0x64, 0x74, 0x8B));

    public bool IsBackground { get; set; }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var state = value is CapabilityState s ? s : CapabilityState.Unknown;
        return (state, IsBackground) switch
        {
            (CapabilityState.Supported, false) => SupportedFg,
            (CapabilityState.Limited, false) => LimitedFg,
            (CapabilityState.Unsupported, false) => UnsupportedFg,
            (CapabilityState.Unknown, false) => UnknownFg,
            (CapabilityState.Supported, true) => SupportedBg,
            (CapabilityState.Limited, true) => LimitedBg,
            (CapabilityState.Unsupported, true) => UnsupportedBg,
            _ => UnknownBg
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
