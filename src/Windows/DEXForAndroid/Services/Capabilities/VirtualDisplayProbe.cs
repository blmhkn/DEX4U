using DEXForAndroid.Models;

namespace DEXForAndroid.Services.Capabilities;

/// <summary>
/// Evaluates standard scrcpy virtual displays (--new-display) purely from scrcpy flags and Android API level.
/// Works identically for Pixel, Xiaomi, Redmi, POCO, OnePlus, OPPO, Vivo, Motorola, Sony, Samsung, and other Android devices.
/// </summary>
public sealed class VirtualDisplayProbe : IAndroidCapabilityProbe
{
    public string ProbeId => "virtual_display";

    public Task<IReadOnlyList<CapabilityAssessment>> ProbeAsync(CapabilityProbeContext context, CancellationToken cancellationToken)
    {
        if (!context.Scrcpy.IsRunnable)
        {
            return Task.FromResult<IReadOnlyList<CapabilityAssessment>>(
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.VirtualDisplay,
                    "Standart Sanal Ekran",
                    CapabilityState.Unsupported,
                    "scrcpy çalıştırılamadı",
                    "scrcpy.exe çalışmadığı için sanal ekran oluşturulamaz.",
                    "scrcpy")
            ]);
        }

        if (!context.Scrcpy.SupportsNewDisplay)
        {
            return Task.FromResult<IReadOnlyList<CapabilityAssessment>>(
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.VirtualDisplay,
                    "Standart Sanal Ekran",
                    CapabilityState.Unsupported,
                    "--new-display yok",
                    "Mevcut scrcpy sürümü --new-display özelliğini desteklemiyor. Güncel resmî Genymobile scrcpy paketini kullanın.",
                    "scrcpy --help")
            ]);
        }

        if (!context.IsDeviceReady)
        {
            return Task.FromResult<IReadOnlyList<CapabilityAssessment>>(
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.VirtualDisplay,
                    "Standart Sanal Ekran",
                    CapabilityState.Unknown,
                    "Cihaz bekleniyor",
                    "scrcpy --new-display destekliyor. Bağlı cihazın Android API seviyesi kontrol edilecek (önerilen: Android 10 / API 29+).",
                    "scrcpy --help")
            ]);
        }

        if (context.ApiLevel is >= 29)
        {
            return Task.FromResult<IReadOnlyList<CapabilityAssessment>>(
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.VirtualDisplay,
                    "Standart Sanal Ekran",
                    CapabilityState.Supported,
                    $"Destekleniyor (API {context.ApiLevel})",
                    "Üreticiden bağımsız standart sanal ekran oluşturma destekleniyor (Android 10+ ve scrcpy --new-display).",
                    $"Android API {context.ApiLevel} + scrcpy")
            ]);
        }

        if (context.ApiLevel is >= 26)
        {
            return Task.FromResult<IReadOnlyList<CapabilityAssessment>>(
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.VirtualDisplay,
                    "Standart Sanal Ekran",
                    CapabilityState.Limited,
                    $"Sınırlı (API {context.ApiLevel})",
                    "Android 8–9 sürümlerinde sanal ekran davranışı kısıtlı olabilir. En iyi sonuç için Android 10 (API 29) ve üzeri önerilir.",
                    $"Android API {context.ApiLevel}")
            ]);
        }

        if (context.ApiLevel is > 0)
        {
            return Task.FromResult<IReadOnlyList<CapabilityAssessment>>(
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.VirtualDisplay,
                    "Standart Sanal Ekran",
                    CapabilityState.Unsupported,
                    $"Desteklenmiyor (API {context.ApiLevel})",
                    "Android 8 (API 26) altı sürümlerde sanal ekran oluşturma desteklenmez. Mod 4 veya Mod 5 ekran yansıtmayı kullanın.",
                    $"Android API {context.ApiLevel}")
            ]);
        }

        return Task.FromResult<IReadOnlyList<CapabilityAssessment>>(
        [
            new CapabilityAssessment(
                CapabilityAssessment.Ids.VirtualDisplay,
                "Standart Sanal Ekran",
                CapabilityState.Limited,
                "API doğrulanamadı",
                "scrcpy --new-display mevcut ancak cihazın Android API seviyesi okunamadı.",
                "ADB")
        ]);
    }
}
