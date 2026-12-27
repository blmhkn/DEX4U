using DEXForAndroid.Models;

namespace DEXForAndroid.Services.Capabilities;

public sealed class CapabilityProbeContext
{
    public required EnvironmentPaths Environment { get; init; }
    public required DeviceInfo Device { get; init; }
    public required ScrcpyCapabilities Scrcpy { get; init; }
    public required int? ApiLevel { get; init; }
    public required HashSet<string> Features { get; init; }
    public required Func<string[], CancellationToken, Task<ProcessRunResult>> RunShellAsync { get; init; }
    public required Dictionary<string, string> Signals { get; init; }

    public bool IsDeviceReady => Device.IsConnected && !string.IsNullOrWhiteSpace(Device.Serial);

    public async Task<string?> TryGetGlobalSettingAsync(string key, CancellationToken cancellationToken)
    {
        if (!IsDeviceReady)
            return null;

        var res = await RunShellAsync(["settings", "get", "global", key], cancellationToken).ConfigureAwait(false);
        if (!res.Succeeded)
            return null;

        var value = res.StandardOutput.Trim();
        return string.IsNullOrWhiteSpace(value) || value.Equals("null", StringComparison.OrdinalIgnoreCase)
            ? null
            : value;
    }

    public async Task<bool> HasPackageAsync(string packageName, CancellationToken cancellationToken)
    {
        if (!IsDeviceReady)
            return false;

        var res = await RunShellAsync(["pm", "path", packageName], cancellationToken).ConfigureAwait(false);
        return res.Succeeded && res.StandardOutput.Contains("package:", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Extensible probe contract for vendor-agnostic Android capability discovery.
/// New Android features can be added by implementing this interface and registering it in AndroidCapabilityService.
/// </summary>
public interface IAndroidCapabilityProbe
{
    string ProbeId { get; }
    Task<IReadOnlyList<CapabilityAssessment>> ProbeAsync(CapabilityProbeContext context, CancellationToken cancellationToken);
}
