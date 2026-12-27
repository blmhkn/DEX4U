using System.IO;
using System.IO.Compression;
using System.Text.Json;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public sealed record StartAppOption(string PackageName, string Label)
{
    public override string ToString() => Label;
}

public sealed record PackageInstallResult(bool Succeeded, string? PackageName, string Message);

/// <summary>
/// Queries installed Android launcher/app packages via ADB and installs user-selected local .apk / .xapk files safely.
/// Never downloads third-party closed-source APKs from unofficial mirrors.
/// </summary>
public sealed class AndroidPackageService
{
    public const string Dex4uLauncherPackage = "com.blmhkn.dex4u.launcher";
    public const string BundledDex4uLauncherFileName = "DEX4U-Launcher.apk";

    public static string? FindBundledDex4uLauncherApk(EnvironmentPaths env)
        => FindBundledExtra(env, BundledDex4uLauncherFileName);

    private static string? FindBundledExtra(EnvironmentPaths env, string fileName)
    {
        var inExtras = Path.Combine(env.AppDirectory, "extras", fileName);
        if (File.Exists(inExtras))
            return inExtras;

        var inRoot = Path.Combine(env.AppDirectory, fileName);
        return File.Exists(inRoot) ? inRoot : null;
    }

    private readonly LogService? _log;

    public AndroidPackageService(LogService? log = null)
    {
        _log = log;
    }

    public async Task<IReadOnlyList<StartAppOption>> QueryLauncherOptionsAsync(EnvironmentPaths env, DeviceInfo device, CancellationToken cancellationToken = default)
    {
        var list = new List<StartAppOption>
        {
            new(string.Empty, LocalizationManager.Text("Yok (varsayılan boş sanal ekran)", "None (default empty virtual display)")),
            new("com.android.settings", LocalizationManager.Text("Ayarlar (com.android.settings)", "Settings (com.android.settings)"))
        };

        if (!device.IsConnected || string.IsNullOrWhiteSpace(env.AdbExePath) || string.IsNullOrWhiteSpace(device.Serial))
            return list;

        var discovered = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "com.android.settings" };

        // 1. Query HOME launcher activities
        var homeRes = await ProcessRunner.RunAsync(
            env.AdbExePath,
            ["-s", device.Serial, "shell", "cmd", "package", "query-activities", "--brief", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.HOME"],
            env.AppDirectory,
            5000,
            cancellationToken).ConfigureAwait(false);

        foreach (var pkg in ParsePackageNamesFromBrief(homeRes.StandardOutput))
        {
            if (discovered.Add(pkg))
                list.Add(new(pkg, FormatOptionLabel(pkg, isLauncher: true)));
        }

        // 2. Also check if known desktop launchers are installed (even if not default HOME)
        var thirdPartyRes = await ProcessRunner.RunAsync(
            env.AdbExePath,
            ["-s", device.Serial, "shell", "pm", "list", "packages", "-3"],
            env.AppDirectory,
            5000,
            cancellationToken).ConfigureAwait(false);

        foreach (var pkg in ParsePmListPackages(thirdPartyRes.StandardOutput))
        {
            if ((pkg.Equals(Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase) ||
                 pkg.Contains("launcher", StringComparison.OrdinalIgnoreCase) ||
                 pkg.Contains("desktop", StringComparison.OrdinalIgnoreCase)) &&
                discovered.Add(pkg))
            {
                list.Add(new(pkg, FormatOptionLabel(pkg, isLauncher: false)));
            }
        }

        return list;
    }

    public async Task<PackageInstallResult> InstallLocalPackageAsync(string filePath, EnvironmentPaths env, DeviceInfo device, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return new(false, null, LocalizationManager.Text("Seçilen dosya bulunamadı.", "Selected file was not found."));

        if (!device.IsConnected || string.IsNullOrWhiteSpace(env.AdbExePath) || string.IsNullOrWhiteSpace(device.Serial))
            return new(false, null, LocalizationManager.Text("Önce ADB yetkili bir Android cihaz bağlayın.", "Connect an authorized Android device first."));

        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        if (ext == ".apk")
        {
            _log?.Process("APK", $"Kuruluyor: {Path.GetFileName(filePath)}");
            var res = await ProcessRunner.RunAsync(
                env.AdbExePath,
                ["-s", device.Serial, "install", "-r", filePath],
                env.AppDirectory,
                120000,
                cancellationToken).ConfigureAwait(false);

            if (res.Succeeded && res.CombinedOutput.Contains("Success", StringComparison.OrdinalIgnoreCase))
            {
                _log?.Success("APK", $"Kurulum tamamlandı: {Path.GetFileName(filePath)}");
                return new(true, null, LocalizationManager.Text("APK başarıyla kuruldu.", "APK installed successfully."));
            }

            var err = FormatInstallError(string.IsNullOrWhiteSpace(res.CombinedOutput) ? res.ExceptionMessage ?? "Bilinmeyen hata" : res.CombinedOutput);
            _log?.Error("APK", $"Kurulum başarısız: {err}");
            return new(false, null, err);
        }

        if (ext == ".xapk")
            return await InstallXapkAsync(filePath, env, device, cancellationToken).ConfigureAwait(false);

        return new(false, null, LocalizationManager.Text("Yalnızca .apk veya .xapk dosyaları desteklenir.", "Only .apk or .xapk files are supported."));
    }

    private async Task<PackageInstallResult> InstallXapkAsync(string xapkPath, EnvironmentPaths env, DeviceInfo device, CancellationToken cancellationToken)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "DEX4U_xapk_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            _log?.Process("XAPK", $"Arşiv açılıyor: {Path.GetFileName(xapkPath)}");
            SafeExtractZip(xapkPath, tempDir);

            var apkFiles = Directory.EnumerateFiles(tempDir, "*.apk", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (apkFiles.Count == 0)
                return new(false, null, LocalizationManager.Text("XAPK içinde .apk dosyası bulunamadı.", "No .apk files found inside the XAPK archive."));

            string? packageName = TryReadXapkPackageName(tempDir);

            var args = new List<string> { "-s", device.Serial, "install-multiple", "-r" };
            args.AddRange(apkFiles);

            _log?.Process("XAPK", $"{apkFiles.Count} APK parçası ADB ile kuruluyor...");
            var res = await ProcessRunner.RunAsync(env.AdbExePath!, args, env.AppDirectory, 180000, cancellationToken).ConfigureAwait(false);

            if (res.Succeeded && res.CombinedOutput.Contains("Success", StringComparison.OrdinalIgnoreCase))
            {
                _log?.Success("XAPK", $"Kurulum tamamlandı{(packageName is not null ? $": {packageName}" : string.Empty)}");
                return new(true, packageName, LocalizationManager.Text("XAPK başarıyla kuruldu.", "XAPK installed successfully."));
            }

            var err = FormatInstallError(string.IsNullOrWhiteSpace(res.CombinedOutput) ? res.ExceptionMessage ?? "Bilinmeyen hata" : res.CombinedOutput);
            _log?.Error("XAPK", $"Kurulum başarısız: {err}");
            return new(false, packageName, err);
        }
        catch (Exception ex)
        {
            _log?.Error("XAPK", $"Kurulum hatası: {ex.Message}");
            return new(false, null, ex.Message);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    public static void SafeExtractZip(string zipPath, string destinationDir)
    {
        var fullDest = Path.GetFullPath(destinationDir) + Path.DirectorySeparatorChar;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
                continue;
            var targetPath = Path.GetFullPath(Path.Combine(destinationDir, entry.FullName));
            if (!targetPath.StartsWith(fullDest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Güvenlik nedeniyle arşiv dışı yol engellendi: {entry.FullName}");

            var parent = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            entry.ExtractToFile(targetPath, overwrite: true);
        }
    }

    public static string FormatInstallError(string rawError)
    {
        if (rawError.Contains("INSTALL_FAILED_USER_RESTRICTED", StringComparison.OrdinalIgnoreCase))
        {
            return LocalizationManager.Text(
                "Kurulum cihaz tarafından engellendi (INSTALL_FAILED_USER_RESTRICTED). Xiaomi / MIUI / HyperOS cihazlarda Geliştirici Seçenekleri → 'USB üzerinden yükle' ayarını açın ve telefonda çıkan onay penceresini onaylayın.",
                "Install was restricted by the device (INSTALL_FAILED_USER_RESTRICTED). On Xiaomi / MIUI / HyperOS, enable Developer Options → 'Install via USB' and accept the prompt on your phone.");
        }

        if (rawError.Contains("INSTALL_FAILED_NO_MATCHING_ABIS", StringComparison.OrdinalIgnoreCase))
        {
            return LocalizationManager.Text(
                "Kurulum başarısız (INSTALL_FAILED_NO_MATCHING_ABIS): Bu XAPK yalnızca 32-bit (armeabi-v7a) parçası içeriyor, cihazınız 64-bit (arm64-v8a) istiyor olabilir.",
                "Install failed (INSTALL_FAILED_NO_MATCHING_ABIS): This XAPK only contains 32-bit (armeabi-v7a) split; your device may require 64-bit (arm64-v8a).");
        }

        return rawError;
    }

    public static string? ParseManifestPackageName(string manifestJson)
    {
        if (string.IsNullOrWhiteSpace(manifestJson))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(manifestJson);
            if (doc.RootElement.TryGetProperty("package_name", out var el))
            {
                var pkg = el.GetString();
                return SettingsService.IsValidPackageName(pkg) ? pkg!.Trim() : null;
            }
        }
        catch
        {
            return null;
        }
        return null;
    }

    public static IReadOnlyList<string> ParsePackageNamesFromBrief(string output)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(output))
            return result;

        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            var slash = line.IndexOf('/');
            if (slash <= 0)
                continue;
            var pkg = line[..slash].Trim();
            if (SettingsService.IsValidPackageName(pkg))
                result.Add(pkg);
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static IReadOnlyList<string> ParsePmListPackages(string output)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(output))
            return result;

        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith("package:", StringComparison.OrdinalIgnoreCase))
                continue;
            var pkg = line["package:".Length..].Trim();
            if (SettingsService.IsValidPackageName(pkg))
                result.Add(pkg);
        }
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string? TryReadXapkPackageName(string extractedDir)
    {
        var manifestPath = Path.Combine(extractedDir, "manifest.json");
        if (!File.Exists(manifestPath))
            return null;
        try
        {
            return ParseManifestPackageName(File.ReadAllText(manifestPath));
        }
        catch
        {
            return null;
        }
    }

    private static string FormatOptionLabel(string pkg, bool isLauncher)
    {
        if (pkg.Equals(Dex4uLauncherPackage, StringComparison.OrdinalIgnoreCase))
            return $"DEX4U Desktop ({pkg})";
        return isLauncher ? $"{pkg} ({LocalizationManager.Text("Başlatıcı", "Launcher")})" : pkg;
    }
}
