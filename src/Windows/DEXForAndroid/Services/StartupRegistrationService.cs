using Microsoft.Win32;

namespace DEXForAndroid.Services;

/// <summary>
/// Manages optional auto-start registration for DEX4U in the current user's
/// Windows Run registry key (HKCU — no administrator rights required).
/// </summary>
public static class StartupRegistrationService
{
    public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "DEX4U";
    public const string MinimizedArg = "--minimized";

    public static string BuildRunCommand(string exePath, bool startMinimized)
    {
        var quoted = $"\"{exePath.Trim()}\"";
        return startMinimized ? $"{quoted} {MinimizedArg}" : quoted;
    }

    public static bool IsEnabled()
    {
        if (!OperatingSystem.IsWindows())
            return false;

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
            var val = key?.GetValue(ValueName) as string;
            return !string.IsNullOrWhiteSpace(val);
        }
        catch
        {
            return false;
        }
    }

    public static (bool Ok, string? Error) Apply(bool enable, bool startMinimized)
    {
        if (!OperatingSystem.IsWindows())
            return (true, null);

        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
                return (false, "Windows başlangıç kayıt anahtarı açılamadı.");

            if (!enable)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                return (true, null);
            }

            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath))
                exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrWhiteSpace(exePath))
                return (false, "Çalıştırılabilir dosya yolu belirlenemedi.");

            var cmd = BuildRunCommand(exePath, startMinimized);
            key.SetValue(ValueName, cmd, RegistryValueKind.String);
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }
}
