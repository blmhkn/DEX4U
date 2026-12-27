using System.Text.RegularExpressions;
using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public sealed record ParsedAdbDevice(string Serial, string State, string Extra);

public sealed partial class AdbDeviceService
{
    public async Task<DeviceInfo> QueryDeviceAsync(EnvironmentPaths env, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(env.AdbExePath))
        {
            return new DeviceInfo
            {
                State = DeviceConnectionState.AdbUnavailable,
                AdbStatus = "Bulunamadı",
                ErrorMessage = "adb.exe bulunamadı. scrcpy klasörünün eksiksiz olduğundan emin olun."
            };
        }

        var devicesResult = await ProcessRunner.RunAsync(
            env.AdbExePath,
            ["devices", "-l"],
            workingDirectory: env.AppDirectory,
            timeoutMs: 6000,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!devicesResult.Succeeded)
        {
            return new DeviceInfo
            {
                State = DeviceConnectionState.AdbUnavailable,
                AdbStatus = "Hata",
                RawDevicesOutput = devicesResult.CombinedOutput,
                ErrorMessage = devicesResult.ExceptionMessage ?? devicesResult.CombinedOutput
            };
        }

        var parsed = ParseDevicesOutput(devicesResult.StandardOutput);
        if (parsed.Count == 0)
        {
            return new DeviceInfo
            {
                State = DeviceConnectionState.Disconnected,
                AdbStatus = "Çalışıyor",
                RawDevicesOutput = devicesResult.StandardOutput.Trim()
            };
        }

        var authorizedDevices = parsed.Where(d => d.State.Equals("device", StringComparison.OrdinalIgnoreCase)).ToList();
        var primary = authorizedDevices.FirstOrDefault() ?? parsed[0];

        if (primary.State.Equals("unauthorized", StringComparison.OrdinalIgnoreCase))
        {
            return new DeviceInfo
            {
                State = DeviceConnectionState.Unauthorized,
                Serial = primary.Serial,
                RawState = primary.State,
                Model = ExtractModelHint(primary.Extra),
                AdbStatus = "Çalışıyor (Yetki Bekliyor)",
                DetectedCount = parsed.Count,
                RawDevicesOutput = devicesResult.StandardOutput.Trim(),
                ErrorMessage = "Telefonda 'USB hata ayıklamaya izin ver' onayını verin."
            };
        }

        if (primary.State.Equals("offline", StringComparison.OrdinalIgnoreCase))
        {
            return new DeviceInfo
            {
                State = DeviceConnectionState.Offline,
                Serial = primary.Serial,
                RawState = primary.State,
                Model = ExtractModelHint(primary.Extra),
                AdbStatus = "Çalışıyor (Cihaz Çevrimdışı)",
                DetectedCount = parsed.Count,
                RawDevicesOutput = devicesResult.StandardOutput.Trim(),
                ErrorMessage = "Cihaz çevrimdışı görünüyor. USB kablosunu çıkarıp tekrar takın."
            };
        }

        if (!primary.State.Equals("device", StringComparison.OrdinalIgnoreCase))
        {
            return new DeviceInfo
            {
                State = DeviceConnectionState.Unknown,
                Serial = primary.Serial,
                RawState = primary.State,
                Model = ExtractModelHint(primary.Extra),
                AdbStatus = $"Çalışıyor ({primary.State})",
                DetectedCount = parsed.Count,
                RawDevicesOutput = devicesResult.StandardOutput.Trim()
            };
        }

        // Fetch device properties in parallel
        var serial = primary.Serial;
        var manufacturerTask = RunPropAsync(env.AdbExePath, serial, "ro.product.manufacturer", env.AppDirectory, cancellationToken);
        var modelTask = RunPropAsync(env.AdbExePath, serial, "ro.product.model", env.AppDirectory, cancellationToken);
        var androidTask = RunPropAsync(env.AdbExePath, serial, "ro.build.version.release", env.AppDirectory, cancellationToken);
        var sdkTask = RunPropAsync(env.AdbExePath, serial, "ro.build.version.sdk", env.AppDirectory, cancellationToken);
        var sizeTask = ProcessRunner.RunAsync(env.AdbExePath, ["-s", serial, "shell", "wm", "size"], env.AppDirectory, 4000, cancellationToken);
        var densityTask = ProcessRunner.RunAsync(env.AdbExePath, ["-s", serial, "shell", "wm", "density"], env.AppDirectory, 4000, cancellationToken);

        await Task.WhenAll(manufacturerTask, modelTask, androidTask, sdkTask, sizeTask, densityTask).ConfigureAwait(false);

        var manufacturer = manufacturerTask.Result;
        var model = string.IsNullOrWhiteSpace(modelTask.Result) ? ExtractModelHint(primary.Extra) : modelTask.Result;
        var androidVer = string.IsNullOrWhiteSpace(androidTask.Result) ? "Bilinmiyor" : androidTask.Result;
        var sdkVer = sdkTask.Result;
        var screenRes = ParseWmSizeOutput(sizeTask.Result.StandardOutput);
        var density = ParseWmDensityOutput(densityTask.Result.StandardOutput);

        var connectionState = authorizedDevices.Count > 1
            ? DeviceConnectionState.Connected
            : DeviceConnectionState.Connected;

        return new DeviceInfo
        {
            State = connectionState,
            Serial = serial,
            RawState = primary.State,
            Manufacturer = manufacturer,
            Model = string.IsNullOrWhiteSpace(model) ? "Android Cihaz" : model,
            AndroidVersion = androidVer,
            SdkVersion = sdkVer,
            ScreenResolution = string.IsNullOrWhiteSpace(screenRes) ? "Bilinmiyor" : screenRes,
            Density = density,
            AdbStatus = authorizedDevices.Count > 1 ? $"Bağlı ({authorizedDevices.Count} cihaz)" : "Bağlı ve Yetkili",
            DetectedCount = parsed.Count,
            RawDevicesOutput = devicesResult.StandardOutput.Trim()
        };
    }

    public static List<ParsedAdbDevice> ParseDevicesOutput(string output)
    {
        var result = new List<ParsedAdbDevice>();
        if (string.IsNullOrWhiteSpace(output))
            return result;

        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 ||
                line.StartsWith("List of devices attached", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("* daemon", StringComparison.OrdinalIgnoreCase))
                continue;

            var parts = line.Split([' ', '\t'], 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                result.Add(new ParsedAdbDevice(
                    parts[0].Trim(),
                    parts[1].Trim(),
                    parts.Length >= 3 ? parts[2].Trim() : string.Empty));
            }
        }

        return result;
    }

    public static string ParseWmSizeOutput(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return string.Empty;

        var overrideMatch = OverrideSizeRegex().Match(output);
        if (overrideMatch.Success)
            return overrideMatch.Groups[1].Value;

        var physicalMatch = PhysicalSizeRegex().Match(output);
        return physicalMatch.Success ? physicalMatch.Groups[1].Value : string.Empty;
    }

    public static string ParseWmDensityOutput(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return string.Empty;

        var overrideMatch = OverrideDensityRegex().Match(output);
        if (overrideMatch.Success)
            return overrideMatch.Groups[1].Value;

        var physicalMatch = PhysicalDensityRegex().Match(output);
        return physicalMatch.Success ? physicalMatch.Groups[1].Value : string.Empty;
    }

    private static string ExtractModelHint(string extra)
    {
        var match = ModelHintRegex().Match(extra);
        return match.Success ? match.Groups[1].Value.Replace('_', ' ') : "Bilinmiyor";
    }

    private static async Task<string> RunPropAsync(string adbPath, string serial, string prop, string workDir, CancellationToken ct)
    {
        var res = await ProcessRunner.RunAsync(adbPath, ["-s", serial, "shell", "getprop", prop], workDir, 4000, ct).ConfigureAwait(false);
        return res.Succeeded ? res.StandardOutput.Trim() : string.Empty;
    }

    [GeneratedRegex(@"model:(\S+)")]
    private static partial Regex ModelHintRegex();

    [GeneratedRegex(@"Override size:\s*(\d+x\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex OverrideSizeRegex();

    [GeneratedRegex(@"Physical size:\s*(\d+x\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex PhysicalSizeRegex();

    [GeneratedRegex(@"Override density:\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex OverrideDensityRegex();

    [GeneratedRegex(@"Physical density:\s*(\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex PhysicalDensityRegex();
}
