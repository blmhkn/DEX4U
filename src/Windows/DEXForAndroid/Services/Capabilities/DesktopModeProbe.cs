using DEXForAndroid.Models;

namespace DEXForAndroid.Services.Capabilities;

/// <summary>
/// Evaluates universal Android Desktop Mode separately from Samsung DeX and standard virtual displays.
/// Checks scrcpy --vd-desktop-mode, Android API level, freeform window feature, and global desktop mode settings.
/// </summary>
public sealed class DesktopModeProbe : IAndroidCapabilityProbe
{
    public string ProbeId => "android_desktop_mode";

    public async Task<IReadOnlyList<CapabilityAssessment>> ProbeAsync(CapabilityProbeContext context, CancellationToken cancellationToken)
    {
        if (!context.Scrcpy.IsRunnable)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.AndroidDesktopMode,
                    "Android Desktop Mode",
                    CapabilityState.Unsupported,
                    "scrcpy çalıştırılamadı",
                    "scrcpy.exe çalışmadığı için Android Desktop Mode başlatılamaz.",
                    "scrcpy")
            ];
        }

        if (!context.Scrcpy.SupportsVdDesktopMode)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.AndroidDesktopMode,
                    "Android Desktop Mode",
                    CapabilityState.Unsupported,
                    "--vd-desktop-mode yok",
                    "Mevcut scrcpy sürümü --vd-desktop-mode parametresini desteklemiyor. Güncel resmî Genymobile scrcpy sürümünü kullanın.",
                    "scrcpy --help")
            ];
        }

        if (!context.IsDeviceReady)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.AndroidDesktopMode,
                    "Android Desktop Mode",
                    CapabilityState.Unknown,
                    "Cihaz bekleniyor",
                    "scrcpy --vd-desktop-mode destekliyor. Bağlı cihazın API seviyesi, freeform desteği ve masaüstü modu ayarları okunacak.",
                    "scrcpy --help")
            ];
        }

        var hasFreeformFeature = context.Features.Contains("android.software.freeform_window_management");
        var forceDesktopSetting = await context.TryGetGlobalSettingAsync("force_desktop_mode_on_external_displays", cancellationToken).ConfigureAwait(false);
        var freeformSetting = await context.TryGetGlobalSettingAsync("enable_freeform_support", cancellationToken).ConfigureAwait(false);

        context.Signals["android.software.freeform_window_management"] = hasFreeformFeature ? "true" : "false";
        context.Signals["force_desktop_mode_on_external_displays"] = forceDesktopSetting ?? "okunamadı";
        context.Signals["enable_freeform_support"] = freeformSetting ?? "okunamadı";

        var forceDesktopEnabled = forceDesktopSetting == "1";
        var freeformEnabled = freeformSetting == "1" || hasFreeformFeature;

        if (context.ApiLevel is < 29 and > 0)
        {
            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.AndroidDesktopMode,
                    "Android Desktop Mode",
                    CapabilityState.Unsupported,
                    $"Desteklenmiyor (API {context.ApiLevel})",
                    "Android Desktop Mode en az Android 10 (API 29) gerektirir. Mod 4 veya Mod 5 ekran yansıtmayı kullanın.",
                    $"Android API {context.ApiLevel}")
            ];
        }

        if (context.ApiLevel is >= 37)
        {
            var reason = LocalizationManager.Text(
                $"Android {context.Device.AndroidVersion} (API {context.ApiLevel}) üzerinde --vd-desktop-mode ve pencereli masaüstü modu destekleniyor.",
                $"--vd-desktop-mode and desktop windowing are supported on Android {context.Device.AndroidVersion} (API {context.ApiLevel}).");

            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.AndroidDesktopMode,
                    "Android Desktop Mode",
                    CapabilityState.Supported,
                    LocalizationManager.Text($"Destekleniyor (API {context.ApiLevel})", $"Supported (API {context.ApiLevel})"),
                    reason,
                    $"Android API {context.ApiLevel} + scrcpy")
            ];
        }

        if (context.ApiLevel is >= 29)
        {
            var reason = LocalizationManager.Text(
                $"scrcpy --vd-desktop-mode Android 17 (API 37) ve üzerini gerektirir. Android {context.Device.AndroidVersion} (API {context.ApiLevel}) cihazlarda bu parametre yok sayılır ve normal sanal ekran açılır.",
                $"scrcpy --vd-desktop-mode requires Android 17 (API 37)+. On Android {context.Device.AndroidVersion} (API {context.ApiLevel}) this flag is ignored and a standard virtual display opens.");

            return
            [
                new CapabilityAssessment(
                    CapabilityAssessment.Ids.AndroidDesktopMode,
                    "Android Desktop Mode",
                    CapabilityState.Limited,
                    LocalizationManager.Text($"Android 17+ gerekli (API {context.ApiLevel})", $"Android 17+ required (API {context.ApiLevel})"),
                    reason,
                    $"Android API {context.ApiLevel} + scrcpy")
            ];
        }

        return
        [
            new CapabilityAssessment(
                CapabilityAssessment.Ids.AndroidDesktopMode,
                "Android Desktop Mode",
                CapabilityState.Limited,
                "API doğrulanamadı",
                "scrcpy --vd-desktop-mode mevcut ancak cihazın API seviyesi okunamadığı için destek doğrulanamadı.",
                "ADB")
        ];
    }
}
