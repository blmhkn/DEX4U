using DEXForAndroid.Models;

namespace DEXForAndroid.Services.Capabilities;

public sealed class AndroidCapabilityService
{
    private readonly IReadOnlyList<IAndroidCapabilityProbe> _probes;

    public AndroidCapabilityService(IEnumerable<IAndroidCapabilityProbe>? customProbes = null)
    {
        _probes = customProbes?.ToList() ??
        [
            new VirtualDisplayProbe(),
            new DesktopModeProbe(),
            new OverlayDisplayProbe(),
            new SamsungDexProbe(),
            new MirroringAndUhidProbe()
        ];
    }

    public async Task<DeviceCapabilities> EvaluateAsync(
        EnvironmentPaths env,
        DeviceInfo device,
        ScrcpyCapabilities scrcpy,
        CancellationToken cancellationToken = default)
    {
        var apiLevel = ParseApiLevel(device.SdkVersion);
        var signals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var features = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Task<ProcessRunResult> RunShellAsync(string[] shellArgs, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(env.AdbExePath) || string.IsNullOrWhiteSpace(device.Serial))
                return Task.FromResult(new ProcessRunResult(-1, string.Empty, string.Empty, false, "ADB hazır değil."));

            var args = new List<string> { "-s", device.Serial, "shell" };
            args.AddRange(shellArgs);
            return ProcessRunner.RunAsync(env.AdbExePath, args, env.AppDirectory, 4000, ct);
        }

        if (device.IsConnected && !string.IsNullOrWhiteSpace(env.AdbExePath) && !string.IsNullOrWhiteSpace(device.Serial))
        {
            var featuresRes = await RunShellAsync(["pm", "list", "features"], cancellationToken).ConfigureAwait(false);
            if (featuresRes.Succeeded)
            {
                foreach (var feature in ParsePmFeatures(featuresRes.StandardOutput))
                    features.Add(feature);
            }

            if (apiLevel.HasValue)
                signals["android_api"] = apiLevel.Value.ToString();
            signals["android_release"] = device.AndroidVersion;
        }

        var context = new CapabilityProbeContext
        {
            Environment = env,
            Device = device,
            Scrcpy = scrcpy,
            ApiLevel = apiLevel,
            Features = features,
            RunShellAsync = RunShellAsync,
            Signals = signals
        };

        var allAssessments = new List<CapabilityAssessment>();
        foreach (var probe in _probes)
        {
            var results = await probe.ProbeAsync(context, cancellationToken).ConfigureAwait(false);
            allAssessments.AddRange(results);
        }

        return new DeviceCapabilities
        {
            Assessments = allAssessments,
            Signals = signals,
            PlatformSummary = BuildPlatformSummary(device, apiLevel, allAssessments)
        };
    }

    public static int? ParseApiLevel(string? sdkVersion)
        => int.TryParse(sdkVersion?.Trim(), out var api) && api > 0 ? api : null;

    public static IReadOnlyList<string> ParsePmFeatures(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return [];

        var list = new List<string>();
        foreach (var rawLine in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith("feature:", StringComparison.OrdinalIgnoreCase))
                continue;

            var feature = line["feature:".Length..].Trim();
            var eqIdx = feature.IndexOf('=');
            if (eqIdx > 0)
                feature = feature[..eqIdx];

            if (!string.IsNullOrWhiteSpace(feature))
                list.Add(feature);
        }
        return list;
    }

    private static string BuildPlatformSummary(DeviceInfo device, int? apiLevel, IReadOnlyList<CapabilityAssessment> assessments)
    {
        if (!device.IsConnected)
            return "Evrensel Android • Cihaz bağlantısı bekleniyor";

        var supportedNames = assessments
            .Where(a => a.State == CapabilityState.Supported)
            .Select(a => a.Id switch
            {
                CapabilityAssessment.Ids.VirtualDisplay => "Sanal Ekran",
                CapabilityAssessment.Ids.AndroidDesktopMode => "Desktop Mode",
                CapabilityAssessment.Ids.OverlayDisplay => "Simüle Ekran",
                CapabilityAssessment.Ids.SamsungDeX => "DeX Paketi",
                CapabilityAssessment.Ids.UhidInput => "UHID",
                CapabilityAssessment.Ids.ScreenMirroring => "Yansıtma",
                _ => a.Name
            })
            .ToList();

        var versionPart = apiLevel.HasValue
            ? $"Android {device.AndroidVersion} (API {apiLevel.Value})"
            : $"Android {device.AndroidVersion}";

        return supportedNames.Count == 0
            ? $"{versionPart} • Özellik doğrulaması sınırlı"
            : $"{versionPart} • Desteklenen: {string.Join(", ", supportedNames)}";
    }
}
