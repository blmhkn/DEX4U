using DEXForAndroid.Models;

namespace DEXForAndroid.Services.Capabilities;

/// <summary>
/// Evaluates ADB overlay_display_devices external/secure simulated display mode (Mod 6 / DEX-KONTROL-UYANIK.ps1).
/// Confirmed on Samsung DeX devices; honestly marked Limited/experimental on other Android 10+ devices.
/// </summary>
public sealed class OverlayDisplayProbe : IAndroidCapabilityProbe
{
    public string ProbeId => "overlay_display";

    public async Task<IReadOnlyList<CapabilityAssessment>> ProbeAsync(CapabilityProbeContext context, CancellationToken cancellationToken)
    {
        if (!context.Scrcpy.IsRunnable)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.OverlayDisplay,
                    "Simüle Ekran (Uyanık)",
                    CapabilityState.Unsupported,
                    "scrcpy çalıştırılamadı",
                    "scrcpy.exe çalışmadığı için simüle ekran (overlay_display_devices) oturumu başlatılamaz.",
                    "scrcpy")
            ];
        }

        if (!context.IsDeviceReady)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.OverlayDisplay,
                    "Simüle Ekran (Uyanık)",
                    CapabilityState.Unknown,
                    "Cihaz bekleniyor",
                    "Harici-güvenli simüle ekran yöntemi (overlay_display_devices) Samsung DeX cihazlarda doğrulandı; diğer Android cihazlarda deneysel olarak denenebilir.",
                    "ADB")
            ];
        }

        if (context.ApiLevel is < 29 and > 0)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.OverlayDisplay,
                    "Simüle Ekran (Uyanık)",
                    CapabilityState.Unsupported,
                    $"Desteklenmiyor (API {context.ApiLevel})",
                    "Harici-güvenli overlay_display_devices yöntemi Android 10 (API 29) ve üzeri cihazlar için uygundur.",
                    $"Android API {context.ApiLevel}")
            ];
        }

        var hasDexPkg = await context.HasPackageAsync("com.sec.android.app.desktoplauncher", cancellationToken).ConfigureAwait(false)
                        || await context.HasPackageAsync("com.sec.android.desktopmode.uiservice", cancellationToken).ConfigureAwait(false);

        if (hasDexPkg)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.OverlayDisplay,
                    "Simüle Ekran (Uyanık)",
                    CapabilityState.Supported,
                    "Doğrulandı (DeX + Uyanık)",
                    "Sistemde DeX bileşenleri mevcut ve Android 10+ API doğrulandı. Mod 6 (Harici Güvenli Uyanık Ekran) bu yapılandırmada doğrulanmış yöntemdir.",
                    "ADB + DeX paket")
            ];
        }

        return
        [
            new CapabilityAssessment(
                CapabilityAssessment.Ids.OverlayDisplay,
                "Simüle Ekran (Uyanık)",
                CapabilityState.Limited,
                "Deneysel (Üreticiye bağlı)",
                "Android simüle ekran (overlay_display_devices) bu cihazda denenebilir ancak masaüstü davranışı üretici arayüzüne göre değişir. Samsung DeX cihazlarda doğrulanmıştır.",
                context.ApiLevel.HasValue ? $"Android API {context.ApiLevel}" : "ADB")
        ];
    }
}
