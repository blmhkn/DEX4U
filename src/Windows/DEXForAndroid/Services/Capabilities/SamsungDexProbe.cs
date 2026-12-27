using DEXForAndroid.Models;

namespace DEXForAndroid.Services.Capabilities;

/// <summary>
/// Evaluates Samsung DeX strictly as a separate system package capability — NEVER by manufacturer name.
/// Devices without DeX packages honestly report Unsupported while still supporting universal virtual display / Desktop Mode.
/// </summary>
public sealed class SamsungDexProbe : IAndroidCapabilityProbe
{
    private static readonly string[] DexPackages =
    [
        "com.sec.android.app.desktoplauncher",
        "com.sec.android.desktopmode.uiservice"
    ];

    public string ProbeId => "samsung_dex";

    public async Task<IReadOnlyList<CapabilityAssessment>> ProbeAsync(CapabilityProbeContext context, CancellationToken cancellationToken)
    {
        if (!context.IsDeviceReady)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.SamsungDeX,
                    "Samsung DeX",
                    CapabilityState.Unknown,
                    "Cihaz bekleniyor",
                    "Marka adına bakılmaksızın cihazda DeX sistem paketlerinin varlığı ayrı olarak denetlenir. Standart sanal ekran ve Android Desktop Mode bundan bağımsızdır.",
                    "ADB")
            ];
        }

        var foundPackages = new List<string>();
        foreach (var pkg in DexPackages)
        {
            if (await context.HasPackageAsync(pkg, cancellationToken).ConfigureAwait(false))
                foundPackages.Add(pkg);
        }

        context.Signals["samsung_dex_packages"] = foundPackages.Count == 0
            ? "yok"
            : string.Join(", ", foundPackages);

        if (foundPackages.Count > 0)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.SamsungDeX,
                    "Samsung DeX",
                    CapabilityState.Supported,
                    "Sistem paketi mevcut",
                    $"Cihazda DeX sistem bileşenleri algılandı ({string.Join(", ", foundPackages)}). Not: scrcpy sanal ekran ve Android Desktop Mode bu özellikten bağımsız çalışır.",
                    "ADB paket kontrolü")
            ];
        }

        return
        [
            new CapabilityAssessment(
                CapabilityAssessment.Ids.SamsungDeX,
                "Samsung DeX",
                CapabilityState.Unsupported,
                "Mevcut değil",
                "Bu cihazda Samsung DeX sistem paketleri bulunmuyor. Standart sanal ekran (Mod 1/3), Android Desktop Mode (Mod 2) ve ekran yansıtma (Mod 4/5) ayrı olarak kullanılabilir.",
                "ADB paket kontrolü")
        ];
    }
}
