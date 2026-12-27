using System.IO;
using DEXForAndroid.Models;
using DEXForAndroid.Services.Capabilities;

namespace DEXForAndroid.Services;

public sealed record DiagnosticsReport(
    IReadOnlyList<DiagnosticItem> Items,
    EnvironmentPaths Environment,
    ScrcpyCapabilities Capabilities,
    DeviceInfo Device,
    DeviceCapabilities DeviceCapabilities,
    DateTime GeneratedAt)
{
    public int SuccessCount => Items.Count(i => i.Status == DiagnosticStatus.Success);
    public int WarningCount => Items.Count(i => i.Status == DiagnosticStatus.Warning);
    public int ErrorCount => Items.Count(i => i.Status == DiagnosticStatus.Error);
}

public sealed class DiagnosticsService
{
    private readonly AdbDeviceService _adbService;
    private readonly ScrcpyInfoService _scrcpyInfoService;
    private readonly AndroidCapabilityService _capabilityService;

    public DiagnosticsService(
        AdbDeviceService adbService,
        ScrcpyInfoService scrcpyInfoService,
        AndroidCapabilityService capabilityService)
    {
        _adbService = adbService;
        _scrcpyInfoService = scrcpyInfoService;
        _capabilityService = capabilityService;
    }

    public async Task<DiagnosticsReport> RunAllAsync(EnvironmentPaths env, CancellationToken cancellationToken = default)
    {
        var items = new List<DiagnosticItem>();

        // 1. Launcher BAT check
        items.Add(env.BatchExists
            ? new DiagnosticItem
            {
                Category = "Başlatıcı",
                Name = "DEX_for_Android_Launcher.bat",
                Status = DiagnosticStatus.Success,
                Summary = "BAT dosyası bulundu",
                Detail = env.BatchFilePath
            }
            : new DiagnosticItem
            {
                Category = "Başlatıcı",
                Name = "DEX_for_Android_Launcher.bat",
                Status = DiagnosticStatus.Warning,
                Summary = "BAT dosyası EXE klasöründe yok",
                Detail = $"Beklenen konum: {env.BatchFilePath}. Doğrudan scrcpy başlatma çalışır ancak BAT uyumlu başlatma için dosyayı EXE ile aynı klasöre koyun."
            });

        // 2. scrcpy.exe check
        if (string.IsNullOrWhiteSpace(env.ScrcpyExePath))
        {
            items.Add(new DiagnosticItem
            {
                Category = "scrcpy",
                Name = "scrcpy.exe",
                Status = DiagnosticStatus.Error,
                Summary = "Bulunamadı",
                Detail = $"Resmî Genymobile scrcpy Windows x64 paketini '{env.LocalScrcpyDirectory}' klasörüne çıkarın."
            });
        }
        else if (env.ScrcpyIsShim)
        {
            items.Add(new DiagnosticItem
            {
                Category = "scrcpy",
                Name = "scrcpy.exe",
                Status = DiagnosticStatus.Warning,
                Summary = "Kısayol/Shim tespit edildi",
                Detail = $"Bulunan dosya ({env.ScrcpyExePath}) doğrudan paket klasöründe görünmüyor. Yerel './scrcpy' klasörü önerilir."
            });
        }
        else
        {
            items.Add(new DiagnosticItem
            {
                Category = "scrcpy",
                Name = "scrcpy.exe",
                Status = DiagnosticStatus.Success,
                Summary = $"Mevcut ({env.ScrcpySourceLabel})",
                Detail = env.ScrcpyExePath
            });
        }

        // 3. SDL3.dll check
        if (string.IsNullOrWhiteSpace(env.ScrcpyDirectory))
        {
            items.Add(new DiagnosticItem
            {
                Category = "Bağımlılık",
                Name = "SDL3.dll",
                Status = DiagnosticStatus.Error,
                Summary = "Kontrol edilemedi (scrcpy yok)",
                Detail = "SDL3.dll, scrcpy.exe ile aynı klasörde bulunmalıdır."
            });
        }
        else if (env.Sdl3Exists)
        {
            items.Add(new DiagnosticItem
            {
                Category = "Bağımlılık",
                Name = "SDL3.dll",
                Status = DiagnosticStatus.Success,
                Summary = "Mevcut",
                Detail = env.Sdl3Path ?? string.Empty
            });
        }
        else
        {
            items.Add(new DiagnosticItem
            {
                Category = "Bağımlılık",
                Name = "SDL3.dll",
                Status = DiagnosticStatus.Error,
                Summary = "Eksik",
                Detail = $"scrcpy.exe yanında SDL3.dll bulunamadı: {env.ScrcpyDirectory}. Resmî paketin tüm dosyalarını birlikte çıkarın."
            });
        }

        // 4. Additional scrcpy bundle dependencies
        items.Add(CheckBundleDependencies(env));

        // 5. scrcpy version and feature compatibility
        var caps = await _scrcpyInfoService.InspectAsync(env, cancellationToken).ConfigureAwait(false);
        if (!caps.IsRunnable)
        {
            items.Add(new DiagnosticItem
            {
                Category = "scrcpy",
                Name = "scrcpy Sürümü ve Uyumluluk",
                Status = DiagnosticStatus.Error,
                Summary = "scrcpy çalıştırılamadı",
                Detail = caps.ErrorMessage ?? "DLL bağımlılıklarını ve çalışma zamanı dosyalarını kontrol edin."
            });
        }
        else
        {
            var missingFlags = new List<string>();
            if (!caps.SupportsNewDisplay) missingFlags.Add("--new-display");
            if (!caps.SupportsVdDesktopMode) missingFlags.Add("--vd-desktop-mode");
            if (!caps.SupportsKeepActive) missingFlags.Add("--keep-active");
            if (!caps.SupportsUhidMouse) missingFlags.Add("--mouse=uhid");
            if (!caps.SupportsUhidKeyboard) missingFlags.Add("--keyboard=uhid");

            if (!caps.SupportsNewDisplay)
            {
                items.Add(new DiagnosticItem
                {
                    Category = "scrcpy",
                    Name = "scrcpy Sürümü ve Uyumluluk",
                    Status = DiagnosticStatus.Error,
                    Summary = $"v{caps.Version} (sanal ekran desteklenmiyor)",
                    Detail = $"Eksik parametreler: {string.Join(", ", missingFlags)}. Mod 1–3 için güncel resmî scrcpy sürümü gerekir."
                });
            }
            else if (missingFlags.Count > 0)
            {
                items.Add(new DiagnosticItem
                {
                    Category = "scrcpy",
                    Name = "scrcpy Sürümü ve Uyumluluk",
                    Status = DiagnosticStatus.Warning,
                    Summary = $"v{caps.Version} (bazı parametreler eksik)",
                    Detail = $"Eksik parametreler: {string.Join(", ", missingFlags)}. İlgili modlarda kısıtlama yaşanabilir."
                });
            }
            else
            {
                items.Add(new DiagnosticItem
                {
                    Category = "scrcpy",
                    Name = "scrcpy Sürümü ve Uyumluluk",
                    Status = DiagnosticStatus.Success,
                    Summary = $"v{caps.Version} (tüm mod parametreleri mevcut)",
                    Detail = "Desteklenenler: --new-display, --vd-desktop-mode, --keep-active, UHID fare/klavye ve --shortcut-mod."
                });
            }
        }

        // 6. ADB availability, device detection, USB debugging authorization
        var device = await _adbService.QueryDeviceAsync(env, cancellationToken).ConfigureAwait(false);

        if (device.State == DeviceConnectionState.AdbUnavailable)
        {
            items.Add(new DiagnosticItem
            {
                Category = "ADB",
                Name = "ADB Çalışma Durumu",
                Status = DiagnosticStatus.Error,
                Summary = "ADB çalışmıyor veya bulunamadı",
                Detail = device.ErrorMessage ?? "adb.exe dosyasını scrcpy klasörüne ekleyin."
            });
            items.Add(new DiagnosticItem
            {
                Category = "Cihaz",
                Name = "Telefon Algılama",
                Status = DiagnosticStatus.Error,
                Summary = "Kontrol edilemedi",
                Detail = "ADB kullanılamadığı için cihaz sorgulanamadı."
            });
            items.Add(new DiagnosticItem
            {
                Category = "Cihaz",
                Name = "USB Hata Ayıklama Yetkisi",
                Status = DiagnosticStatus.Error,
                Summary = "Kontrol edilemedi",
                Detail = "Önce ADB sorununu giderin."
            });
        }
        else
        {
            items.Add(new DiagnosticItem
            {
                Category = "ADB",
                Name = "ADB Çalışma Durumu",
                Status = DiagnosticStatus.Success,
                Summary = "Çalışıyor",
                Detail = env.AdbExePath ?? "PATH üzerinde adb.exe"
            });

            switch (device.State)
            {
                case DeviceConnectionState.Connected:
                    items.Add(new DiagnosticItem
                    {
                        Category = "Cihaz",
                        Name = "Telefon Algılama",
                        Status = device.DetectedCount > 1 ? DiagnosticStatus.Warning : DiagnosticStatus.Success,
                        Summary = device.DetectedCount > 1
                            ? $"{device.DetectedCount} cihaz algılandı ({device.DisplayModel})"
                            : $"Algılandı: {device.DisplayModel}",
                        Detail = $"Seri: {device.Serial} | {device.DisplayAndroidVersion} | {device.DisplayResolution}"
                    });
                    items.Add(new DiagnosticItem
                    {
                        Category = "Cihaz",
                        Name = "USB Hata Ayıklama Yetkisi",
                        Status = DiagnosticStatus.Success,
                        Summary = "Yetki verildi",
                        Detail = "Cihaz ADB bağlantısı için yetkilendirilmiş durumda."
                    });
                    break;

                case DeviceConnectionState.Unauthorized:
                    items.Add(new DiagnosticItem
                    {
                        Category = "Cihaz",
                        Name = "Telefon Algılama",
                        Status = DiagnosticStatus.Success,
                        Summary = $"Cihaz algılandı ({device.Serial})",
                        Detail = "Telefon USB üzerinden tanındı ancak yetki bekliyor."
                    });
                    items.Add(new DiagnosticItem
                    {
                        Category = "Cihaz",
                        Name = "USB Hata Ayıklama Yetkisi",
                        Status = DiagnosticStatus.Warning,
                        Summary = "Yetki verilmedi",
                        Detail = "Telefon ekranını açın ve 'Bu bilgisayara her zaman izin ver' seçeneğini işaretleyip USB hata ayıklamayı onaylayın."
                    });
                    break;

                case DeviceConnectionState.Offline:
                    items.Add(new DiagnosticItem
                    {
                        Category = "Cihaz",
                        Name = "Telefon Algılama",
                        Status = DiagnosticStatus.Warning,
                        Summary = "Cihaz çevrimdışı",
                        Detail = "USB kablosunu çıkarıp yeniden bağlayın veya ADB sunucusunu yeniden başlatın."
                    });
                    items.Add(new DiagnosticItem
                    {
                        Category = "Cihaz",
                        Name = "USB Hata Ayıklama Yetkisi",
                        Status = DiagnosticStatus.Warning,
                        Summary = "Doğrulanamadı (çevrimdışı)",
                        Detail = "Cihaz çevrimiçi olduğunda yetki durumu kontrol edilebilir."
                    });
                    break;

                default:
                    items.Add(new DiagnosticItem
                    {
                        Category = "Cihaz",
                        Name = "Telefon Algılama",
                        Status = DiagnosticStatus.Warning,
                        Summary = "Bağlı cihaz yok",
                        Detail = "Telefonu veri destekli USB kablosuyla bağlayın ve Geliştirici Seçenekleri > USB hata ayıklama ayarını açın."
                    });
                    items.Add(new DiagnosticItem
                    {
                        Category = "Cihaz",
                        Name = "USB Hata Ayıklama Yetkisi",
                        Status = DiagnosticStatus.Warning,
                        Summary = "Cihaz bekleniyor",
                        Detail = "Bağlı bir telefon algılandığında USB hata ayıklama yetkisi otomatik kontrol edilir."
                    });
                    break;
            }
        }

        // 7. Vendor-agnostic device capability checks (Virtual Display, Android Desktop Mode, Samsung DeX, UHID, Mirroring)
        var deviceCapabilities = await _capabilityService.EvaluateAsync(env, device, caps, cancellationToken).ConfigureAwait(false);
        foreach (var cap in deviceCapabilities.Assessments)
        {
            var diagStatus = cap.State switch
            {
                CapabilityState.Supported => DiagnosticStatus.Success,
                CapabilityState.Limited or CapabilityState.Unknown => DiagnosticStatus.Warning,
                _ => DiagnosticStatus.Warning
            };
            // Treat missing core mirroring or scrcpy-level unsupported feature accurately; absent vendor DeX is informational Warning, never Error.
            if (cap.Id == CapabilityAssessment.Ids.ScreenMirroring && cap.State == CapabilityState.Unsupported)
                diagStatus = DiagnosticStatus.Error;

            items.Add(new DiagnosticItem
            {
                Category = "Platform Özelliği",
                Name = cap.Name,
                Status = diagStatus,
                Summary = cap.Summary,
                Detail = $"{cap.Reason} (Kaynak: {cap.Source})"
            });
        }

        return new DiagnosticsReport(items, env, caps, device, deviceCapabilities, DateTime.Now);
    }

    private static DiagnosticItem CheckBundleDependencies(EnvironmentPaths env)
    {
        if (string.IsNullOrWhiteSpace(env.ScrcpyDirectory) || !Directory.Exists(env.ScrcpyDirectory))
        {
            return new DiagnosticItem
            {
                Category = "Bağımlılık",
                Name = "Gerekli Bağımlılıklar",
                Status = DiagnosticStatus.Error,
                Summary = "scrcpy klasörü bulunamadı",
                Detail = "scrcpy-server, adb.exe, libusb-1.0.dll ve FFmpeg DLL dosyaları kontrol edilemedi."
            };
        }

        var dir = env.ScrcpyDirectory;
        var missing = new List<string>();
        var present = new List<string>();

        void CheckExact(string fileName)
        {
            if (File.Exists(Path.Combine(dir, fileName))) present.Add(fileName);
            else missing.Add(fileName);
        }

        void CheckPattern(string pattern, string label)
        {
            if (Directory.EnumerateFiles(dir, pattern).Any()) present.Add(label);
            else missing.Add(label);
        }

        CheckExact("scrcpy-server");
        CheckExact("adb.exe");
        CheckExact("AdbWinApi.dll");
        CheckExact("AdbWinUsbApi.dll");
        CheckExact("libusb-1.0.dll");
        CheckPattern("avcodec-*.dll", "avcodec-*.dll");
        CheckPattern("avformat-*.dll", "avformat-*.dll");
        CheckPattern("avutil-*.dll", "avutil-*.dll");
        CheckPattern("swresample-*.dll", "swresample-*.dll");

        if (missing.Count == 0)
        {
            return new DiagnosticItem
            {
                Category = "Bağımlılık",
                Name = "Gerekli Bağımlılıklar",
                Status = DiagnosticStatus.Success,
                Summary = $"Tümü mevcut ({present.Count}/{present.Count})",
                Detail = $"Doğrulanan: {string.Join(", ", present)}"
            };
        }

        var criticalMissing = missing.Any(m => m is "scrcpy-server" or "adb.exe" or "avcodec-*.dll");
        return new DiagnosticItem
        {
            Category = "Bağımlılık",
            Name = "Gerekli Bağımlılıklar",
            Status = criticalMissing ? DiagnosticStatus.Error : DiagnosticStatus.Warning,
            Summary = $"{missing.Count} dosya eksik",
            Detail = $"Eksik: {string.Join(", ", missing)} | Mevcut: {string.Join(", ", present)}"
        };
    }
}
