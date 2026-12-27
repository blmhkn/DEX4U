using System.Text.RegularExpressions;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public sealed partial class ScrcpyInfoService
{
    public async Task<ScrcpyCapabilities> InspectAsync(EnvironmentPaths env, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(env.ScrcpyExePath))
        {
            return new ScrcpyCapabilities
            {
                IsRunnable = false,
                Version = "Bulunamadı",
                ErrorMessage = "scrcpy.exe bulunamadı."
            };
        }

        var workDir = env.ScrcpyDirectory ?? env.AppDirectory;
        var versionRes = await ProcessRunner.RunAsync(env.ScrcpyExePath, ["--version"], workDir, 5000, cancellationToken).ConfigureAwait(false);
        if (!versionRes.Succeeded)
        {
            return new ScrcpyCapabilities
            {
                IsRunnable = false,
                Version = "Çalıştırılamadı",
                RawVersionOutput = versionRes.CombinedOutput,
                ErrorMessage = string.IsNullOrWhiteSpace(versionRes.ExceptionMessage)
                    ? $"scrcpy --version hata kodu: {versionRes.ExitCode}. {versionRes.CombinedOutput}"
                    : versionRes.ExceptionMessage
            };
        }

        var version = ParseVersion(versionRes.StandardOutput);
        var helpRes = await ProcessRunner.RunAsync(env.ScrcpyExePath, ["--help"], workDir, 5000, cancellationToken).ConfigureAwait(false);
        var helpText = helpRes.StandardOutput + "\n" + helpRes.StandardError;

        return new ScrcpyCapabilities
        {
            IsRunnable = true,
            Version = version,
            RawVersionOutput = versionRes.StandardOutput.Trim(),
            SupportsNewDisplay = helpText.Contains("--new-display", StringComparison.OrdinalIgnoreCase),
            SupportsVdDesktopMode = helpText.Contains("--vd-desktop-mode", StringComparison.OrdinalIgnoreCase),
            SupportsKeepActive = helpText.Contains("--keep-active", StringComparison.OrdinalIgnoreCase),
            SupportsUhidMouse = helpText.Contains("--mouse", StringComparison.OrdinalIgnoreCase),
            SupportsUhidKeyboard = helpText.Contains("--keyboard", StringComparison.OrdinalIgnoreCase),
            SupportsShortcutMod = helpText.Contains("--shortcut-mod", StringComparison.OrdinalIgnoreCase)
        };
    }

    public static string ParseVersion(string versionOutput)
    {
        if (string.IsNullOrWhiteSpace(versionOutput))
            return "Bilinmiyor";

        var match = VersionRegex().Match(versionOutput);
        return match.Success ? match.Groups[1].Value : versionOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)[0].Trim();
    }

    [GeneratedRegex(@"scrcpy\s+([0-9]+(?:\.[0-9]+)+(?:-[A-Za-z0-9.]+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex VersionRegex();
}
