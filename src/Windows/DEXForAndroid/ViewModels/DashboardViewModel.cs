using DEXForAndroid.Models;
using DEXForAndroid.Services;

namespace DEXForAndroid.ViewModels;

public sealed class DashboardViewModel : ViewModelBase
{
    private readonly MainViewModel _main;

    public MainViewModel Main => _main;

    public DeviceInfo Device => _main.Device;
    public EnvironmentPaths Environment => _main.EnvironmentPaths;
    public ScrcpyCapabilities Capabilities => _main.ScrcpyCapabilities;
    public DeviceCapabilities DeviceCapabilities => _main.DeviceCapabilities;
    public IReadOnlyList<CapabilityAssessment> CapabilityAssessments => _main.DeviceCapabilities.Assessments;
    public string PlatformSummary => _main.DeviceCapabilities.PlatformSummary;
    public System.Collections.ObjectModel.ObservableCollection<ModeCardViewModel> ModeCards => _main.VisibleModeCards;
    public bool IsSamsungMode => _main.IsSamsungMode;
    public string VisibilityNotice => _main.VisibilityNotice;
    public bool HasVisibilityNotice => _main.HasVisibilityNotice;

    public string ActiveModeText => _main.ActiveMode?.Title ?? LocalizationManager.Text("Hazır", "Ready");
    public string DefaultLaunchButtonText => $"{LaunchModeCatalog.GetById(_main.EffectiveDefaultModeId).ShortTitle} Başlat";
    public string ConnectionHeadline => _main.Device.IsConnected
        ? _main.Device.DisplayModel
        : _main.Device.ConnectionLabel;

    public string ConnectionSubtitle => LocalizationManager.IsTurkish
        ? _main.Device.State switch
        {
            DeviceConnectionState.Connected => $"Seri: {_main.Device.Serial} • USB hata ayıklama yetkili",
            DeviceConnectionState.Unauthorized => "Telefon ekranında 'USB hata ayıklamaya izin ver' onayını verin.",
            DeviceConnectionState.Offline => "Cihaz çevrimdışı görünüyor. USB kablosunu kontrol edip yeniden deneyin.",
            DeviceConnectionState.AdbUnavailable => "adb.exe bulunamadı veya başlatılamadı. Tanılama sayfasını kontrol edin.",
            _ => "Telefonu veri destekli USB kablosuyla bağlayın ve USB hata ayıklamayı etkinleştirin."
        }
        : _main.Device.State switch
        {
            DeviceConnectionState.Connected => $"Serial: {_main.Device.Serial} • USB debugging authorized",
            DeviceConnectionState.Unauthorized => "Approve 'Allow USB debugging' on your phone screen.",
            DeviceConnectionState.Offline => "Device appears offline. Check the USB cable and retry.",
            DeviceConnectionState.AdbUnavailable => "adb.exe not found or failed to start. Check Diagnostics.",
            _ => "Connect a phone via USB data cable with USB debugging enabled."
        };

    public string ConnectionBadgeColor => _main.Device.State switch
    {
        DeviceConnectionState.Connected => "#22C55E",
        DeviceConnectionState.Unauthorized or DeviceConnectionState.Offline => "#F59E0B",
        DeviceConnectionState.AdbUnavailable => "#EF4444",
        _ => "#64748B"
    };

    public string MissingBannerText
    {
        get
        {
            var issues = new List<string>();
            if (!_main.EnvironmentPaths.BatchExists)
                issues.Add("DEX_for_Android_Launcher.bat");
            if (!_main.HasLocalScrcpy)
            {
                if (string.IsNullOrWhiteSpace(_main.EnvironmentPaths.ScrcpyExePath))
                    issues.Add("./scrcpy/scrcpy.exe");
                else
                    issues.Add("./scrcpy/ (şu an harici " + _main.EnvironmentPaths.ScrcpySourceLabel + " kullanılıyor)");
            }
            else if (!_main.EnvironmentPaths.Sdl3Exists)
            {
                issues.Add("SDL3.dll");
            }

            if (issues.Count == 0)
                return string.Empty;

            return $"Çalışma klasörü durumu: {string.Join(", ", issues)}. Güncel resmî sürümü yerel ./scrcpy/ klasörüne kurabilirsiniz.";
        }
    }

    public bool HasMissingBanner => !string.IsNullOrEmpty(MissingBannerText);
    public bool IsInstallingScrcpy => _main.IsInstallingScrcpy;
    public int InstallPercent => _main.InstallPercent;
    public string InstallStatusText => _main.InstallStatusText;
    public bool ShowInstallButton => !_main.IsInstallingScrcpy && !_main.HasLocalScrcpy;
    public string InstallButtonText => "Güncel scrcpy Kur";

    public AsyncRelayCommand LaunchDefaultCommand { get; }
    public AsyncRelayCommand NormalMirrorCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand InstallScrcpyCommand => _main.InstallScrcpyCommand;
    public RelayCommand OpenModesCommand { get; }
    public RelayCommand OpenDiagnosticsCommand { get; }

    public DashboardViewModel(MainViewModel main)
    {
        _main = main;
        LaunchDefaultCommand = new AsyncRelayCommand(() => _main.LaunchModeAsync(_main.EffectiveDefaultModeId), () => !_main.IsSessionBusy);
        NormalMirrorCommand = new AsyncRelayCommand(() => _main.LaunchModeAsync(4), () => !_main.IsSessionBusy);
        RefreshCommand = new AsyncRelayCommand(() => _main.RefreshAllAsync(silent: false));
        OpenModesCommand = new RelayCommand(() => _main.NavigateTo("Modes"));
        OpenDiagnosticsCommand = new RelayCommand(() => _main.NavigateTo("Diagnostics"));
    }

    public void NotifyStateChanged()
    {
        OnPropertyChanged(nameof(Device));
        OnPropertyChanged(nameof(Environment));
        OnPropertyChanged(nameof(Capabilities));
        OnPropertyChanged(nameof(DeviceCapabilities));
        OnPropertyChanged(nameof(CapabilityAssessments));
        OnPropertyChanged(nameof(PlatformSummary));
        OnPropertyChanged(nameof(ActiveModeText));
        OnPropertyChanged(nameof(DefaultLaunchButtonText));
        OnPropertyChanged(nameof(ConnectionHeadline));
        OnPropertyChanged(nameof(ConnectionSubtitle));
        OnPropertyChanged(nameof(ConnectionBadgeColor));
        OnPropertyChanged(nameof(MissingBannerText));
        OnPropertyChanged(nameof(HasMissingBanner));
        OnPropertyChanged(nameof(IsInstallingScrcpy));
        OnPropertyChanged(nameof(InstallPercent));
        OnPropertyChanged(nameof(InstallStatusText));
        OnPropertyChanged(nameof(ShowInstallButton));
        OnPropertyChanged(nameof(InstallButtonText));
        OnPropertyChanged(nameof(IsSamsungMode));
        OnPropertyChanged(nameof(VisibilityNotice));
        OnPropertyChanged(nameof(HasVisibilityNotice));
        LaunchDefaultCommand.RaiseCanExecuteChanged();
        NormalMirrorCommand.RaiseCanExecuteChanged();
    }
}
