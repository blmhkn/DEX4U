using DEXForAndroid.Models;

namespace DEXForAndroid.Services.Capabilities;

public sealed class MirroringAndUhidProbe : IAndroidCapabilityProbe
{
    public string ProbeId => "mirroring_uhid";

    public Task<IReadOnlyList<CapabilityAssessment>> ProbeAsync(CapabilityProbeContext context, CancellationToken cancellationToken)
    {
        var list = new List<CapabilityAssessment>(2);

        // 1. Standard screen mirroring (universal fallback across all ADB Android devices)
        if (!context.Scrcpy.IsRunnable)
        {
            list.Add(new CapabilityAssessment(
                CapabilityAssessment.Ids.ScreenMirroring,
                "Ekran Yansıtma",
                CapabilityState.Unsupported,
                "scrcpy çalıştırılamadı",
                "scrcpy.exe veya gerekli DLL dosyaları eksik olduğu için ekran yansıtma başlatılamaz.",
                "scrcpy"));
        }
        else if (!context.IsDeviceReady)
        {
            list.Add(new CapabilityAssessment(
                CapabilityAssessment.Ids.ScreenMirroring,
                "Ekran Yansıtma",
                CapabilityState.Unknown,
                "Cihaz bekleniyor",
                "scrcpy hazır. ADB yetkili bir Android cihaz bağlandığında tüm üreticilerde kullanılabilir.",
                "scrcpy"));
        }
        else
        {
            list.Add(new CapabilityAssessment(
                CapabilityAssessment.Ids.ScreenMirroring,
                "Ekran Yansıtma",
                CapabilityState.Supported,
                "Destekleniyor",
                "Temel ADB ve scrcpy bağlantısı aktif. Üreticiden bağımsız olarak kullanılabilir.",
                "ADB + scrcpy"));
        }

        // 2. UHID mouse & keyboard support
        var scrcpyHasUhid = context.Scrcpy.SupportsUhidMouse && context.Scrcpy.SupportsUhidKeyboard;
        if (!context.Scrcpy.IsRunnable || !scrcpyHasUhid)
        {
            list.Add(new CapabilityAssessment(
                CapabilityAssessment.Ids.UhidInput,
                "UHID Fare ve Klavye",
                CapabilityState.Unsupported,
                "scrcpy desteği eksik",
                "Mevcut scrcpy sürümü --mouse=uhid veya --keyboard=uhid parametrelerini bildirmiyor.",
                "scrcpy --help"));
        }
        else if (!context.IsDeviceReady)
        {
            list.Add(new CapabilityAssessment(
                CapabilityAssessment.Ids.UhidInput,
                "UHID Fare ve Klavye",
                CapabilityState.Unknown,
                "Cihaz bekleniyor",
                "scrcpy UHID destekliyor. Cihaz bağlandığında Android API seviyesi kontrol edilecektir.",
                "scrcpy --help"));
        }
        else if (context.ApiLevel is >= 28)
        {
            list.Add(new CapabilityAssessment(
                CapabilityAssessment.Ids.UhidInput,
                "UHID Fare ve Klavye",
                CapabilityState.Supported,
                $"Destekleniyor (API {context.ApiLevel})",
                "Android 9+ ve scrcpy UHID fare/klavye desteği mevcut. Bazı üreticilerde USB hata ayıklama (Güvenlik ayarları) ek onay isteyebilir.",
                $"Android API {context.ApiLevel} + scrcpy"));
        }
        else if (context.ApiLevel is > 0)
        {
            list.Add(new CapabilityAssessment(
                CapabilityAssessment.Ids.UhidInput,
                "UHID Fare ve Klavye",
                CapabilityState.Limited,
                $"Sınırlı (API {context.ApiLevel})",
                "Android 9 (API 28) altı sürümlerde UHID giriş desteği sınırlı olabilir. Sorun yaşanırsa Mod 5'i deneyin.",
                $"Android API {context.ApiLevel}"));
        }
        else
        {
            list.Add(new CapabilityAssessment(
                CapabilityAssessment.Ids.UhidInput,
                "UHID Fare ve Klavye",
                CapabilityState.Limited,
                "API okunamadı",
                "scrcpy UHID destekliyor ancak cihazın API seviyesi okunamadığı için uyumluluk doğrulanamadı.",
                "ADB"));
        }

        return Task.FromResult<IReadOnlyList<CapabilityAssessment>>(list);
    }
}
