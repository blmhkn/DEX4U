using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using DEXForAndroid.Models;
using DEXForAndroid.Services;
using DEXForAndroid.Services.Capabilities;

namespace DEXForAndroid.ViewModels;

public sealed class MainViewModel : ViewModelBase, IDisposable
{
    private readonly EnvironmentLocator _envLocator;
    private readonly SettingsService _settingsService;
    private readonly AdbDeviceService _adbService;
    private readonly ScrcpyInfoService _scrcpyInfoService;
    private readonly AndroidCapabilityService _capabilityService;
    private readonly DiagnosticsService _diagnosticsService;
    private readonly ScrcpyInstallerService _scrcpyInstaller;
    private readonly AndroidPackageService _packageService;
    private readonly ScrcpyProcessManager _processManager;
    private readonly OverlayDexSessionService _overlayDexService;
    private readonly DispatcherTimer _autoDetectTimer;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private DEXForAndroid.Views.VirtualDisplayNavBar? _navBar;
    private DEXForAndroid.Views.VirtualDisplayBottomBar? _bottomBar;
    private DEXForAndroid.Views.UnlockPhoneDialog? _unlockDialog;

    private EnvironmentPaths _environmentPaths;
    private AppSettings _settings;
    private DeviceInfo _device = new();
    private ScrcpyCapabilities _scrcpyCapabilities = new();
    private DeviceCapabilities _deviceCapabilities = DeviceCapabilities.Empty;
    private int _recommendedModeId = 1;
    private ScrcpySessionState _sessionState = ScrcpySessionState.Idle;
    private LaunchModeInfo? _activeMode;
    private string _sessionStatusText = "Hazır";
    private int? _activePid;
    private string _activePage = "Dashboard";
    private object _currentView = null!;
    private bool _isRefreshing;
    private bool _isInstallingScrcpy;
    private int _installPercent;
    private string _installStatusText = string.Empty;
    private bool _isLogExpanded = true;
    private bool _autoInstallAttempted;
    private bool _disposed;

    public LogService Log { get; }
    public ObservableCollection<LogEntry> LogEntries => Log.Entries;
    public IReadOnlyList<ModeCardViewModel> ModeCards { get; }
    public ObservableCollection<ModeCardViewModel> VisibleModeCards { get; } = [];

    public bool IsSamsungMode => ModeCompatibilityEvaluator.IsSamsungProfileActive(Device, DeviceCapabilities);
    public int EffectiveDefaultModeId => ModeCompatibilityEvaluator.GetEffectiveDefaultMode(Settings, Device, DeviceCapabilities);
    public bool HasVisibilityNotice => !string.IsNullOrEmpty(VisibilityNotice);

    public DashboardViewModel DashboardVm { get; }
    public ModesViewModel ModesVm { get; }
    public DiagnosticsViewModel DiagnosticsVm { get; }
    public SettingsViewModel SettingsVm { get; }

    public EnvironmentPaths EnvironmentPaths
    {
        get => _environmentPaths;
        private set => SetProperty(ref _environmentPaths, value);
    }

    public AppSettings Settings
    {
        get => _settings;
        private set => SetProperty(ref _settings, value);
    }

    public DeviceInfo Device
    {
        get => _device;
        private set => SetProperty(ref _device, value);
    }

    public ScrcpyCapabilities ScrcpyCapabilities
    {
        get => _scrcpyCapabilities;
        private set => SetProperty(ref _scrcpyCapabilities, value);
    }

    public DeviceCapabilities DeviceCapabilities
    {
        get => _deviceCapabilities;
        private set => SetProperty(ref _deviceCapabilities, value);
    }

    public int RecommendedModeId
    {
        get => _recommendedModeId;
        private set => SetProperty(ref _recommendedModeId, value);
    }

    public ScrcpySessionState SessionState
    {
        get => _sessionState;
        private set
        {
            if (SetProperty(ref _sessionState, value))
            {
                OnPropertyChanged(nameof(IsSessionBusy));
                OnPropertyChanged(nameof(SessionBadgeColor));
                StopCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public LaunchModeInfo? ActiveMode
    {
        get => _activeMode;
        private set => SetProperty(ref _activeMode, value);
    }

    public string SessionStatusText
    {
        get => _sessionStatusText;
        private set => SetProperty(ref _sessionStatusText, value);
    }

    public int? ActivePid
    {
        get => _activePid;
        private set
        {
            if (SetProperty(ref _activePid, value))
                OnPropertyChanged(nameof(PidText));
        }
    }

    public string PidText => ActivePid.HasValue ? $"PID: {ActivePid.Value}" : "Süreç yok";
    public bool IsSessionBusy => SessionState is ScrcpySessionState.Starting or ScrcpySessionState.Running or ScrcpySessionState.Retrying or ScrcpySessionState.Stopping;
    public ObservableCollection<StartAppOption> StartAppOptions { get; } = [];
    private string _virtualDisplayStartApp = string.Empty;
    private bool _isInstallingPackage;
    private string _packageStatusText = string.Empty;

    public string VirtualDisplayStartApp
    {
        get => _virtualDisplayStartApp;
        set
        {
            var trimmed = value?.Trim() ?? string.Empty;
            if (trimmed.Length > 0 && !SettingsService.IsValidPackageName(trimmed))
                return;
            if (SetProperty(ref _virtualDisplayStartApp, trimmed))
            {
                Settings.VirtualDisplayStartApp = trimmed;
                _settingsService.Save(Settings);
                UpdateAllModeCards();
            }
        }
    }

    public bool IsInstallingPackage
    {
        get => _isInstallingPackage;
        private set
        {
            if (SetProperty(ref _isInstallingPackage, value))
            {
                InstallLocalPackageCommand.RaiseCanExecuteChanged();
                InstallDex4uLauncherCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string PackageStatusText
    {
        get => _packageStatusText;
        private set => SetProperty(ref _packageStatusText, value);
    }

    public bool ShowVirtualDisplayStartAppPicker => ModeCompatibilityEvaluator.GetVisibleModes(Device, DeviceCapabilities).Any(m => m.RequiresNewDisplay);
    public bool ShowVirtualDisplayLauncherCard => ModeCompatibilityEvaluator.ShouldShowLauncherCard(ShowVirtualDisplayStartAppPicker, ShowDex4uLauncherOption);
    public string LauncherCardTitle => ShowVirtualDisplayStartAppPicker
        ? LocalizationManager.T("Vd.LauncherTitle", "Virtual Display Launcher (--start-app)")
        : LocalizationManager.T("Vd.InstallerOnlyTitle", "Desktop Launcher Installer");
    public bool SupportsXapkOnDevice => Device.IsConnected && ModeCompatibilityEvaluator.GetApiLevel(Device) is >= 29;
    public string LocalPackageButtonText => SupportsXapkOnDevice
        ? LocalizationManager.T("Vd.InstallPkg", "Install .apk / .xapk")
        : LocalizationManager.T("Vd.InstallApkOnly", "Install .apk");
    public string LauncherCardDescription => ShowVirtualDisplayStartAppPicker
        ? LocalizationManager.T("Vd.LauncherDesc", "App launched inside Virtual Display to avoid a blank black screen on devices without Desktop Mode.")
        : LocalizationManager.T("Vd.InstallerOnlyDesc", "On Android 10+ devices you can install DEX4U Desktop Launcher or a local .apk / .xapk.");
    public IReadOnlyList<OverlayDisplayProfile> OverlayProfiles => OverlayDexCatalog.Profiles;
    public IReadOnlyList<ShortcutOption> ShortcutOptions => LaunchModeCatalog.ShortcutOptions;

    private int _selectedOverlayProfileId = 3;
    private bool _overlayUseCustomDpi;
    private int _overlayCustomDpi = 320;
    private string _overlayShortcutMod = "lalt";

    public int SelectedOverlayProfileId
    {
        get => _selectedOverlayProfileId;
        set
        {
            if (SetProperty(ref _selectedOverlayProfileId, value))
            {
                Settings.OverlayProfileId = value;
                _settingsService.Save(Settings);
                OnPropertyChanged(nameof(OverlayCommandPreview));
                DashboardVm?.NotifyStateChanged();
                ModesVm?.NotifyStateChanged();
            }
        }
    }

    public bool OverlayUseCustomDpi
    {
        get => _overlayUseCustomDpi;
        set
        {
            if (SetProperty(ref _overlayUseCustomDpi, value))
            {
                Settings.OverlayUseCustomDpi = value;
                _settingsService.Save(Settings);
                OnPropertyChanged(nameof(OverlayCommandPreview));
                ModesVm?.NotifyStateChanged();
            }
        }
    }

    public int OverlayCustomDpi
    {
        get => _overlayCustomDpi;
        set
        {
            var clamped = Math.Clamp(value, OverlayDexCatalog.MinDpi, OverlayDexCatalog.MaxDpi);
            if (SetProperty(ref _overlayCustomDpi, clamped))
            {
                Settings.OverlayCustomDpi = clamped;
                _settingsService.Save(Settings);
                OnPropertyChanged(nameof(OverlayCommandPreview));
                ModesVm?.NotifyStateChanged();
            }
        }
    }

    public string OverlayShortcutMod
    {
        get => _overlayShortcutMod;
        set
        {
            if (SetProperty(ref _overlayShortcutMod, value))
            {
                Settings.OverlayShortcutMod = value;
                _settingsService.Save(Settings);
                OnPropertyChanged(nameof(OverlayCommandPreview));
                ModesVm?.NotifyStateChanged();
            }
        }
    }

    public string OverlayCommandPreview
    {
        get
        {
            var profile = OverlayDexCatalog.GetById(SelectedOverlayProfileId);
            var dpi = OverlayUseCustomDpi ? OverlayCustomDpi : profile.DefaultDpi;
            var setting = profile.BuildOverlaySetting(OverlayUseCustomDpi ? OverlayCustomDpi : null);
            return $"overlay: {setting}  |  scrcpy --display-id=<ID> --mouse=uhid --keyboard=uhid --shortcut-mod={OverlayShortcutMod} -b {Settings.BitrateMbps}M --keep-active --stay-awake";
        }
    }

    public bool AwakeScriptsAvailable => EnvironmentPaths.AwakeScriptsExist;
    public string AwakeScriptsHint => EnvironmentPaths.AwakeScriptsExist
        ? $"Betik bulundu: {EnvironmentPaths.AwakeBatchPath}"
        : "DEX-BASLAT-UYANIK.bat ve DEX-KONTROL-UYANIK.ps1 dosyalarını ./scrcpy/ veya EXE klasörüne koyun.";

    public string SessionBadgeColor => SessionState switch
    {
        ScrcpySessionState.Running => "#22C55E",
        ScrcpySessionState.Starting or ScrcpySessionState.Retrying or ScrcpySessionState.Stopping => "#F59E0B",
        ScrcpySessionState.Error => "#EF4444",
        _ => "#64748B"
    };

    public string ActivePage
    {
        get => _activePage;
        private set
        {
            if (SetProperty(ref _activePage, value))
            {
                OnPropertyChanged(nameof(IsDashboardActive));
                OnPropertyChanged(nameof(IsModesActive));
                OnPropertyChanged(nameof(IsDiagnosticsActive));
                OnPropertyChanged(nameof(IsSettingsActive));
                OnPropertyChanged(nameof(PageTitle));
                OnPropertyChanged(nameof(PageSubtitle));
            }
        }
    }

    public bool IsDashboardActive => ActivePage == "Dashboard";
    public bool IsModesActive => ActivePage == "Modes";
    public bool IsDiagnosticsActive => ActivePage == "Diagnostics";
    public bool IsSettingsActive => ActivePage == "Settings";

    public string PageTitle => ActivePage switch
    {
        "Modes" => LocalizationManager.T("Nav.Modes", "Modes"),
        "Diagnostics" => LocalizationManager.T("Nav.Diagnostics", "Diagnostics"),
        "Settings" => LocalizationManager.T("Nav.Settings", "Settings"),
        _ => LocalizationManager.T("Nav.Dashboard", "Home")
    };

    public string PageSubtitle => ActivePage switch
    {
        "Modes" => "Standart sanal ekran, Desktop Mode, yansıtma ve Harici Güvenli Uyanık DeX modları",
        "Diagnostics" => "scrcpy, SDL3.dll, ADB ve cihaz özellik uyumluluğunu doğrulayın",
        "Settings" => "Çözünürlük, DPI, bitrate ve otomatik kurulum tercihleri (settings.json)",
        _ => "DEX4U (DeX for you) — bağlı cihaz, ADB ve scrcpy ortam özeti"
    };

    public object CurrentView
    {
        get => _currentView;
        private set => SetProperty(ref _currentView, value);
    }

    public bool IsRefreshing
    {
        get => _isRefreshing;
        private set => SetProperty(ref _isRefreshing, value);
    }

    public bool IsInstallingScrcpy
    {
        get => _isInstallingScrcpy;
        private set
        {
            if (SetProperty(ref _isInstallingScrcpy, value))
            {
                InstallScrcpyCommand.RaiseCanExecuteChanged();
                DashboardVm?.NotifyStateChanged();
            }
        }
    }

    public int InstallPercent
    {
        get => _installPercent;
        private set
        {
            if (SetProperty(ref _installPercent, value))
                DashboardVm?.NotifyStateChanged();
        }
    }

    public string InstallStatusText
    {
        get => _installStatusText;
        private set
        {
            if (SetProperty(ref _installStatusText, value))
                DashboardVm?.NotifyStateChanged();
        }
    }

    public bool HasLocalScrcpy =>
        File.Exists(EnvironmentPaths.LocalScrcpyExePath) &&
        File.Exists(Path.Combine(EnvironmentPaths.LocalScrcpyDirectory, "SDL3.dll"));

    public bool NeedsScrcpyInstall => !HasLocalScrcpy;

    public bool IsLogExpanded
    {
        get => _isLogExpanded;
        set
        {
            if (SetProperty(ref _isLogExpanded, value))
                OnPropertyChanged(nameof(ToggleLogLabel));
        }
    }

    public string ToggleLogLabel => IsLogExpanded
        ? LocalizationManager.Text("Kayıtları Gizle", "Hide Logs")
        : LocalizationManager.Text("Kayıtlar", "Logs");
    public string ThemeToggleLabel => IsDarkTheme
        ? LocalizationManager.Text("Açık Tema", "Light Theme")
        : LocalizationManager.Text("Koyu Tema", "Dark Theme");
    public string VisibilityNotice => !Device.IsConnected
        ? LocalizationManager.Text("Cihaz bağlandığında uygun modlar otomatik listelenir.", "Modes appear automatically when a device connects.")
        : IsSamsungMode
            ? string.Empty
            : (ModeCompatibilityEvaluator.GetApiLevel(Device) is >= 35
                ? LocalizationManager.Text("Android 15+ algılandı: Sanal Ekran ve Desktop Mode etkin.", "Android 15+ detected: Virtual Display and Desktop Mode enabled.")
                : ModeCompatibilityEvaluator.GetApiLevel(Device) is >= 29
                    ? LocalizationManager.Text("Android 10–14 algılandı: Sanal Ekran (Deneysel) etkin.", "Android 10–14 detected: Virtual Display (Experimental) enabled.")
                    : LocalizationManager.Text("Android 9 ve altı cihazlarda Normal ve Hızlı Yansıtma etkindir.", "Normal and Fast Mirroring are enabled on Android 9 and below."));
    public string AppFolderPath => EnvironmentPaths.AppDirectory;

    public RelayCommand<string> NavigateCommand { get; }
    public AsyncRelayCommand StopCommand { get; }
    public AsyncRelayCommand RefreshCommand { get; }
    public RelayCommand ClearLogsCommand { get; }
    public RelayCommand CopyLogsCommand { get; }
    public RelayCommand ToggleLogPanelCommand { get; }
    public RelayCommand OpenAppFolderCommand { get; }
    public AsyncRelayCommand InstallScrcpyCommand { get; }
    public AsyncRelayCommand LaunchOverlayDexCommand { get; }
    public RelayCommand LaunchAwakeConsoleCommand { get; }
    public AsyncRelayCommand RefreshStartAppsCommand { get; }
    public AsyncRelayCommand InstallDex4uLauncherCommand { get; }
    public AsyncRelayCommand InstallLocalPackageCommand { get; }
    public bool ShowDex4uLauncherOption =>
        ModeCompatibilityEvaluator.ShouldShowDex4uLauncherOption(
            AndroidPackageService.FindBundledDex4uLauncherApk(EnvironmentPaths) is not null,
            Device);
    public RelayCommand ToggleThemeCommand { get; }

    public bool IsDarkTheme => ThemeManager.ResolveTheme(Settings.Theme) == ThemeManager.DarkTheme;
    public string ThemeToggleIcon => IsDarkTheme ? "\uE706" : "\uE708";

    public MainViewModel()
    {
        Log = new LogService();
        _envLocator = new EnvironmentLocator();
        _environmentPaths = _envLocator.Locate();
        _settingsService = new SettingsService(_environmentPaths.SettingsFilePath, Log);
        _settings = _settingsService.Load();
        LocalizationManager.Apply(_settings.Language);
        ThemeManager.Apply(_settings.Theme);
        LocalizationManager.LanguageChanged += OnLanguageChanged;

        _adbService = new AdbDeviceService();
        _scrcpyInfoService = new ScrcpyInfoService();
        _capabilityService = new AndroidCapabilityService();
        _diagnosticsService = new DiagnosticsService(_adbService, _scrcpyInfoService, _capabilityService);
        _scrcpyInstaller = new ScrcpyInstallerService(Log);
        _packageService = new AndroidPackageService(Log);
        _processManager = new ScrcpyProcessManager(Log);
        _processManager.StateChanged += OnProcessStateChanged;
        _processManager.BridgeReady += OnBridgeReady;
        _processManager.BridgeStopped += OnBridgeStopped;
        _processManager.WindowModeAvailabilityChanged += OnWindowModeAvailabilityChanged;
        _processManager.BridgeLaunchModeChanged += OnBridgeLaunchModeChanged;
        _processManager.UnlockPromptRequested += OnUnlockPromptRequested;
        _processManager.RecentAppsChanged += OnRecentAppsChanged;
        _overlayDexService = new OverlayDexSessionService(Log);
        _overlayDexService.StateChanged += OnProcessStateChanged;

        _selectedOverlayProfileId = _settings.OverlayProfileId;
        _overlayUseCustomDpi = _settings.OverlayUseCustomDpi;
        _overlayCustomDpi = _settings.OverlayCustomDpi;
        _overlayShortcutMod = _settings.OverlayShortcutMod;
        _virtualDisplayStartApp = _settings.VirtualDisplayStartApp;
        StartAppOptions.Add(new(string.Empty, LocalizationManager.Text("Yok (varsayılan boş sanal ekran)", "None (default empty virtual display)")));
        StartAppOptions.Add(new("com.android.settings", LocalizationManager.Text("Ayarlar (com.android.settings)", "Settings (com.android.settings)")));

        ModeCards = LaunchModeCatalog.Modes
            .Select(m => new ModeCardViewModel(m, _settings, LaunchModeAsync))
            .ToList();

        DashboardVm = new DashboardViewModel(this);
        ModesVm = new ModesViewModel(this);
        DiagnosticsVm = new DiagnosticsViewModel(this, _diagnosticsService);
        SettingsVm = new SettingsViewModel(this);

        _currentView = DashboardVm;

        NavigateCommand = new RelayCommand<string>(NavigateTo);
        StopCommand = new AsyncRelayCommand(StopAllAsync, () => IsSessionBusy);
        RefreshCommand = new AsyncRelayCommand(() => RefreshAllAsync(silent: false));
        ClearLogsCommand = new RelayCommand(() => Log.Clear());
        CopyLogsCommand = new RelayCommand(CopyLogs);
        ToggleLogPanelCommand = new RelayCommand(() => IsLogExpanded = !IsLogExpanded);
        OpenAppFolderCommand = new RelayCommand(OpenAppFolder);
        InstallScrcpyCommand = new AsyncRelayCommand(InstallOfficialScrcpyAsync, () => !IsInstallingScrcpy);
        LaunchOverlayDexCommand = new AsyncRelayCommand(LaunchOverlayDexAsync, () => !IsSessionBusy);
        LaunchAwakeConsoleCommand = new RelayCommand(LaunchAwakeConsole);
        RefreshStartAppsCommand = new AsyncRelayCommand(RefreshStartAppsAsync);
        InstallDex4uLauncherCommand = new AsyncRelayCommand(InstallBundledDex4uLauncherAsync, () => !IsInstallingPackage);
        InstallLocalPackageCommand = new AsyncRelayCommand(InstallLocalPackageAsync, () => !IsInstallingPackage);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);

        _autoDetectTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _autoDetectTimer.Tick += async (_, _) =>
        {
            if (Settings.AutoDetectDevice && !IsRefreshing)
                await RefreshDeviceOnlyAsync();
        };

        Log.Info("Uygulama", $"DEX4U (DeX for you) başlatıldı. Çalışma klasörü: {EnvironmentPaths.AppDirectory}");
        UpdateAllModeCards();
    }

    public async Task InitializeAsync()
    {
        await RefreshAllAsync(silent: false);

        if (Settings.AutoInstallScrcpyIfMissing && !HasLocalScrcpy && !_autoInstallAttempted)
        {
            _autoInstallAttempted = true;
            Log.Info("Ortam", "Yerel ./scrcpy klasöründe güncel scrcpy bulunamadı. Resmî Genymobile sürümü kendi klasörüne otomatik indiriliyor...");
            await InstallOfficialScrcpyAsync();
        }

        if (Settings.AutoDetectDevice)
            _autoDetectTimer.Start();
    }

    public async Task InstallOfficialScrcpyAsync()
    {
        if (IsInstallingScrcpy)
            return;

        if (!IsDashboardActive)
            NavigateTo("Dashboard");

        IsInstallingScrcpy = true;
        InstallPercent = 0;
        InstallStatusText = "Resmî Genymobile/scrcpy sürümü kontrol ediliyor...";

        try
        {
            var env = RefreshEnvironment();
            var progress = new Progress<ScrcpyInstallProgress>(p =>
            {
                InstallPercent = p.Percent;
                InstallStatusText = p.Message;
            });

            var result = await _scrcpyInstaller.InstallOfficialAsync(env, progress);
            InstallStatusText = result.Message;

            if (result.Succeeded)
            {
                await RefreshAllAsync(silent: false);
            }
        }
        finally
        {
            IsInstallingScrcpy = false;
            OnPropertyChanged(nameof(HasLocalScrcpy));
            OnPropertyChanged(nameof(NeedsScrcpyInstall));
            DashboardVm.NotifyStateChanged();
        }
    }

    public void NavigateTo(string? page)
    {
        if (string.IsNullOrWhiteSpace(page))
            return;

        ActivePage = page;
        CurrentView = page switch
        {
            "Modes" => ModesVm,
            "Diagnostics" => DiagnosticsVm,
            "Settings" => SettingsVm,
            _ => DashboardVm
        };

        if (page == "Diagnostics" && DiagnosticsVm.Items.Count == 0)
            _ = DiagnosticsVm.RunAsync();
        else if (page == "Settings")
            SettingsVm.LoadFromCurrent();
    }

    public EnvironmentPaths RefreshEnvironment()
    {
        EnvironmentPaths = _envLocator.Locate();
        OnPropertyChanged(nameof(AppFolderPath));
        OnPropertyChanged(nameof(HasLocalScrcpy));
        OnPropertyChanged(nameof(NeedsScrcpyInstall));
        OnPropertyChanged(nameof(AwakeScriptsAvailable));
        OnPropertyChanged(nameof(AwakeScriptsHint));
        return EnvironmentPaths;
    }

    public async Task RefreshAllAsync(bool silent)
    {
        if (!await _refreshLock.WaitAsync(0))
            return;

        IsRefreshing = true;
        try
        {
            var env = RefreshEnvironment();
            var capsTask = _scrcpyInfoService.InspectAsync(env);
            var deviceTask = _adbService.QueryDeviceAsync(env);
            await Task.WhenAll(capsTask, deviceTask);

        var devCaps = await _capabilityService.EvaluateAsync(env, deviceTask.Result, capsTask.Result);
        UpdateSnapshot(env, capsTask.Result, deviceTask.Result, devCaps);
        if (deviceTask.Result.IsConnected)
            _ = RefreshStartAppsAsync();

            if (!silent)
            {
                Log.Info("Ortam", $"scrcpy: {capsTask.Result.Version} ({env.ScrcpySourceLabel}) | BAT: {(env.BatchExists ? "Var" : "Yok")} | Cihaz: {deviceTask.Result.ConnectionLabel} | Önerilen: Mod {RecommendedModeId}");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Yenileme", $"Durum güncellenemedi: {ex.Message}");
        }
        finally
        {
            IsRefreshing = false;
            _refreshLock.Release();
        }
    }

    private async Task RefreshDeviceOnlyAsync()
    {
        if (!await _refreshLock.WaitAsync(0))
            return;

        try
        {
            var previousState = Device.State;
            var previousSerial = Device.Serial;
            var device = await _adbService.QueryDeviceAsync(EnvironmentPaths);
            if (device.State != previousState || device.Serial != previousSerial)
            {
                var devCaps = await _capabilityService.EvaluateAsync(EnvironmentPaths, device, ScrcpyCapabilities);
                UpdateSnapshot(EnvironmentPaths, ScrcpyCapabilities, device, devCaps);

                if (device.IsConnected)
                {
                    Log.Success("Cihaz", $"Cihaz bağlandı: {device.DisplayModel} ({device.Serial}) — {devCaps.PlatformSummary}");
                    _ = RefreshStartAppsAsync();
                }
                else if (device.State == DeviceConnectionState.Unauthorized)
                    Log.Warn("Cihaz", "Cihaz algılandı ancak USB hata ayıklama yetkisi bekleniyor.");
                else if (previousState == DeviceConnectionState.Connected && !device.IsConnected)
                    Log.Warn("Cihaz", "Cihaz bağlantısı kesildi.");
            }
            else
            {
                Device = device;
                DashboardVm.NotifyStateChanged();
            }
        }
        catch (Exception ex)
        {
            Log.Warn("Cihaz", $"Otomatik algılama uyarısı: {ex.Message}");
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    public void UpdateSnapshot(EnvironmentPaths env, ScrcpyCapabilities caps, DeviceInfo device, DeviceCapabilities deviceCapabilities)
    {
        EnvironmentPaths = env;
        ScrcpyCapabilities = caps;
        Device = device;
        DeviceCapabilities = deviceCapabilities;
        UpdateAllModeCards();
        DashboardVm.NotifyStateChanged();
        ModesVm.NotifyStateChanged();
    }

    public void ApplySettings(AppSettings updated)
    {
        _settingsService.Save(updated);
        Settings = _settingsService.Load();
        _selectedOverlayProfileId = Settings.OverlayProfileId;
        _overlayUseCustomDpi = Settings.OverlayUseCustomDpi;
        _overlayCustomDpi = Settings.OverlayCustomDpi;
        _overlayShortcutMod = Settings.OverlayShortcutMod;
        OnPropertyChanged(nameof(SelectedOverlayProfileId));
        OnPropertyChanged(nameof(OverlayUseCustomDpi));
        OnPropertyChanged(nameof(OverlayCustomDpi));
        OnPropertyChanged(nameof(OverlayShortcutMod));
        OnPropertyChanged(nameof(OverlayCommandPreview));
        LocalizationManager.Apply(Settings.Language);
        ThemeManager.Apply(Settings.Theme);
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeToggleLabel));
        OnPropertyChanged(nameof(ThemeToggleIcon));

        if (Settings.AutoDetectDevice)
            _autoDetectTimer.Start();
        else
            _autoDetectTimer.Stop();

        UpdateAllModeCards();
        DashboardVm.NotifyStateChanged();
        ModesVm.NotifyStateChanged();
    }

    public async Task LaunchModeAsync(int modeId)
    {
        if (modeId == 6)
        {
            await LaunchOverlayDexAsync();
            return;
        }

        var env = RefreshEnvironment();
        var mode = LaunchModeCatalog.GetById(modeId);

        if (!env.BatchExists && string.IsNullOrWhiteSpace(env.ScrcpyExePath))
        {
            Log.Error("Başlatma", "Ne DEX_for_Android_Launcher.bat ne de scrcpy.exe bulundu. Lütfen çalışma klasörünü kontrol edin.");
            SessionStatusText = "Eksik dosyalar";
            return;
        }

        var compat = ModeCompatibilityEvaluator.Evaluate(mode, DeviceCapabilities, ScrcpyCapabilities, Device);
        if (!compat.IsLaunchable)
        {
            Log.Error("Başlatma", $"{mode.ShortTitle} bu ortamda desteklenmiyor: {compat.Reason}");
            SessionStatusText = "Mod desteklenmiyor";
            return;
        }

        if (compat.State == CapabilityState.Limited)
            Log.Warn("Uyumluluk", $"{mode.ShortTitle} sınırlı destekleniyor: {compat.Reason}");

        if (!Device.IsConnected)
        {
            Log.Warn("Başlatma", $"Uyarı: Cihaz durumu '{Device.ConnectionLabel}'. scrcpy yine de başlatılacak ve hata çıktısı kaydedilecektir.");
        }

        if (mode.UsesDex4uLauncher && Device.IsConnected && !string.IsNullOrWhiteSpace(env.AdbExePath) && !string.IsNullOrWhiteSpace(Device.Serial))
        {
            var chk = await ProcessRunner.RunAsync(env.AdbExePath, ["-s", Device.Serial, "shell", "pm", "path", AndroidPackageService.Dex4uLauncherPackage], env.AppDirectory, 4000);
            if (!chk.StandardOutput.Contains("package:", StringComparison.OrdinalIgnoreCase))
            {
                PackageStatusText = LocalizationManager.Text(
                    "Önce aşağıdan 'DEX4U Desktop Launcher Kur' butonuna tıklayın.",
                    "Click 'Install DEX4U Desktop Launcher' below first.");
                Log.Warn("Launcher", PackageStatusText);
                return;
            }
        }

        var started = await _processManager.StartAsync(mode, Settings, env, Device.IsConnected ? Device.Serial : null);
        if (!started)
            UpdateAllModeCards();
    }

    public async Task RefreshStartAppsAsync()
    {
        var opts = await _packageService.QueryLauncherOptionsAsync(EnvironmentPaths, Device);
        var current = VirtualDisplayStartApp;
        StartAppOptions.Clear();
        foreach (var o in opts)
            StartAppOptions.Add(o);

        if (!string.IsNullOrWhiteSpace(current) && !StartAppOptions.Any(o => o.PackageName.Equals(current, StringComparison.OrdinalIgnoreCase)))
            StartAppOptions.Add(new(current, current));

        OnPropertyChanged(nameof(VirtualDisplayStartApp));
    }

    public async Task InstallBundledDex4uLauncherAsync()
    {
        if (IsInstallingPackage)
            return;

        if (!Device.IsConnected)
        {
            PackageStatusText = LocalizationManager.Text("Önce ADB yetkili cihaz bağlayın.", "Connect an authorized device first.");
            Log.Warn("Launcher", PackageStatusText);
            return;
        }

        var api = ModeCompatibilityEvaluator.GetApiLevel(Device);
        if (api is < 29)
        {
            PackageStatusText = LocalizationManager.Text("DEX4U Desktop Launcher Android 10 (API 29) ve üzeri içindir.", "DEX4U Desktop Launcher requires Android 10 (API 29)+.");
            Log.Warn("Launcher", PackageStatusText);
            return;
        }

        var apkPath = AndroidPackageService.FindBundledDex4uLauncherApk(RefreshEnvironment());
        if (apkPath is null)
        {
            PackageStatusText = LocalizationManager.Text("extras\\DEX4U-Launcher.apk bulunamadı.", "extras\\DEX4U-Launcher.apk not found.");
            Log.Warn("Launcher", PackageStatusText);
            return;
        }

        IsInstallingPackage = true;
        PackageStatusText = LocalizationManager.Text("DEX4U Desktop Launcher kuruluyor...", "Installing DEX4U Desktop Launcher...");
        try
        {
            var res = await _packageService.InstallLocalPackageAsync(apkPath, EnvironmentPaths, Device);
            PackageStatusText = res.Message;

            if (res.Succeeded)
            {
                await RefreshStartAppsAsync();
                VirtualDisplayStartApp = AndroidPackageService.Dex4uLauncherPackage;
                Log.Success("Launcher", "DEX4U Desktop Launcher kuruldu ve başlangıç uygulaması olarak ayarlandı.");
            }
        }
        finally
        {
            IsInstallingPackage = false;
        }
    }

    public async Task InstallLocalPackageAsync()
    {
        if (IsInstallingPackage)
            return;

        if (!Device.IsConnected)
        {
            PackageStatusText = LocalizationManager.Text("Önce ADB yetkili cihaz bağlayın.", "Connect an authorized device first.");
            Log.Warn("Paket", PackageStatusText);
            return;
        }

        var allowXapk = SupportsXapkOnDevice;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = allowXapk
                ? LocalizationManager.Text("APK veya XAPK Dosyası Seç", "Select APK or XAPK File")
                : LocalizationManager.Text("APK Dosyası Seç", "Select APK File"),
            Filter = allowXapk
                ? "Android Paketleri (*.apk;*.xapk)|*.apk;*.xapk|APK (*.apk)|*.apk|XAPK (*.xapk)|*.xapk"
                : "APK (*.apk)|*.apk"
        };

        if (dlg.ShowDialog() != true)
            return;

        IsInstallingPackage = true;
        PackageStatusText = LocalizationManager.Text("Kuruluyor...", "Installing...");
        try
        {
            var res = await _packageService.InstallLocalPackageAsync(dlg.FileName, EnvironmentPaths, Device);
            PackageStatusText = res.Message;

            if (res.Succeeded)
            {
                await RefreshStartAppsAsync();
                if (!string.IsNullOrWhiteSpace(res.PackageName))
                    VirtualDisplayStartApp = res.PackageName;
            }
        }
        finally
        {
            IsInstallingPackage = false;
        }
    }

    public async Task LaunchOverlayDexAsync()
    {
        if (IsSessionBusy)
        {
            Log.Warn("Süreç", "Zaten çalışan bir oturum var. Yeni oturumdan önce mevcut oturumu durdurun.");
            return;
        }

        var env = RefreshEnvironment();
        var profile = OverlayDexCatalog.GetById(SelectedOverlayProfileId);
        int? customDpi = OverlayUseCustomDpi ? OverlayCustomDpi : null;

        if (DeviceCapabilities.OverlayDisplay.State == CapabilityState.Limited)
            Log.Warn("Uyumluluk", DeviceCapabilities.OverlayDisplay.Reason);

        var started = await _overlayDexService.StartAsync(profile, customDpi, Settings, env, Device);
        if (!started)
            UpdateAllModeCards();
    }

    public void LaunchAwakeConsole()
    {
        var env = RefreshEnvironment();
        if (!env.AwakeScriptsExist || string.IsNullOrWhiteSpace(env.AwakeBatchPath))
        {
            Log.Warn("Uyanık Betik", "DEX-BASLAT-UYANIK.bat veya DEX-KONTROL-UYANIK.ps1 bulunamadı. İki dosyayı ./scrcpy/ klasörüne (adb.exe ve scrcpy.exe yanına) koyun.");
            return;
        }

        try
        {
            var workDir = System.IO.Path.GetDirectoryName(env.AwakeBatchPath) ?? env.AppDirectory;
            Process.Start(new ProcessStartInfo
            {
                FileName = env.AwakeBatchPath,
                WorkingDirectory = workDir,
                UseShellExecute = true
            });
            Log.Success("Uyanık Betik", $"Konsol başlatıcısı açıldı: {env.AwakeBatchPath}");
        }
        catch (Exception ex)
        {
            Log.Error("Uyanık Betik", $"Betik başlatılamadı: {ex.Message}");
        }
    }

    private async Task StopAllAsync()
    {
        if (_overlayDexService.IsRunning)
            await _overlayDexService.StopAsync();
        await _processManager.StopAsync();
    }

    public void ShutdownOnExit()
    {
        _autoDetectTimer.Stop();
        _overlayDexService.ShutdownImmediately();
        _processManager.ShutdownImmediately();
    }

    private void OnProcessStateChanged(object? sender, SessionStateChangedEventArgs e)
    {
        void Apply()
        {
            SessionState = e.State;
            ActiveMode = e.ActiveMode;
            ActivePid = e.ProcessId;
            SessionStatusText = e.StatusText;
            UpdateAllModeCards();
            LaunchOverlayDexCommand.RaiseCanExecuteChanged();
            DashboardVm.NotifyStateChanged();
            ModesVm.NotifyStateChanged();

            if (e.State == ScrcpySessionState.Running)
                ShowTitleBarControls();
            else if (e.State is ScrcpySessionState.Idle or ScrcpySessionState.Error)
                HideTitleBarControls();
        }

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            dispatcher.BeginInvoke(Apply);
        else
            Apply();
    }

    private void UpdateAllModeCards()
    {
        var activeId = ActiveMode?.Id;
        var busy = IsSessionBusy;
        var visibleModes = ModeCompatibilityEvaluator.GetVisibleModes(Device, DeviceCapabilities);
        var visibleIds = visibleModes.Select(m => m.Id).ToHashSet();
        var effectiveDefault = ModeCompatibilityEvaluator.GetEffectiveDefaultMode(Settings, Device, DeviceCapabilities);

        var compatList = new List<ModeCompatibility>(ModeCards.Count);
        var orderMap = new Dictionary<int, int>();
        for (var i = 0; i < visibleModes.Count; i++)
            orderMap[visibleModes[i].Id] = i + 1;

        foreach (var card in ModeCards)
        {
            var compat = ModeCompatibilityEvaluator.Evaluate(card.Mode, DeviceCapabilities, ScrcpyCapabilities, Device);
            if (visibleIds.Contains(card.Id))
                compatList.Add(compat);
            var order = orderMap.TryGetValue(card.Id, out var o) ? o : 0;
            card.UpdateState(Settings, activeId, busy, compat, order, effectiveDefault);
        }

        VisibleModeCards.Clear();
        foreach (var m in visibleModes)
        {
            var card = ModeCards.First(c => c.Id == m.Id);
            VisibleModeCards.Add(card);
        }

        RecommendedModeId = ModeCompatibilityEvaluator.PickBestRecommendedMode(compatList);
        OnPropertyChanged(nameof(IsSamsungMode));
        OnPropertyChanged(nameof(EffectiveDefaultModeId));
        OnPropertyChanged(nameof(ShowVirtualDisplayStartAppPicker));
        OnPropertyChanged(nameof(ShowVirtualDisplayLauncherCard));
        OnPropertyChanged(nameof(LauncherCardTitle));
        OnPropertyChanged(nameof(LauncherCardDescription));
        OnPropertyChanged(nameof(SupportsXapkOnDevice));
        OnPropertyChanged(nameof(LocalPackageButtonText));
        OnPropertyChanged(nameof(ShowDex4uLauncherOption));
        OnPropertyChanged(nameof(VisibilityNotice));
        OnPropertyChanged(nameof(HasVisibilityNotice));
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(ToggleLogLabel));
        OnPropertyChanged(nameof(ThemeToggleLabel));
        OnPropertyChanged(nameof(PidText));
        OnPropertyChanged(nameof(VisibilityNotice));
        OnPropertyChanged(nameof(LauncherCardTitle));
        OnPropertyChanged(nameof(LauncherCardDescription));
        OnPropertyChanged(nameof(LocalPackageButtonText));
        OnPropertyChanged(nameof(Device));
        UpdateAllModeCards();
        DashboardVm?.NotifyStateChanged();
        ModesVm?.NotifyStateChanged();
    }

    private void ToggleTheme()
    {
        var next = IsDarkTheme ? ThemeManager.LightTheme : ThemeManager.DarkTheme;
        var updated = Settings.Clone();
        updated.Theme = next;
        ApplySettings(updated);
        SettingsVm.LoadFromCurrent();
    }

    private void CopyLogs()
    {
        try
        {
            var text = Log.ExportText();
            if (!string.IsNullOrWhiteSpace(text))
                Clipboard.SetText(text);
        }
        catch (Exception ex)
        {
            Log.Warn("Pano", $"Kayıtlar kopyalanamadı: {ex.Message}");
        }
    }

    private void OpenAppFolder()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = EnvironmentPaths.AppDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Log.Error("Klasör", $"Klasör açılamadı: {ex.Message}");
        }
    }

    private void ShowTitleBarControls()
    {
        if (_navBar is null)
        {
            _navBar = new DEXForAndroid.Views.VirtualDisplayNavBar(
                onBack: () => _ = _processManager.SendBackAsync(EnvironmentPaths, Device.IsConnected ? Device.Serial : null),
                onHome: () =>
                {
                    if (_processManager.IsBridgeActive)
                        _ = _processManager.HideAllRecentsAsync();
                    else
                        _ = _processManager.SendHomeAsync(EnvironmentPaths, Device.IsConnected ? Device.Serial : null);
                },
                onOpenRecent: comp => _ = _processManager.LaunchRecentAsync(comp),
                shortcutMod: Settings.ShortcutMod,
                onRecentsFallback: () =>
                {
                    if (_processManager.IsBridgeActive)
                        return false;
                    _ = _processManager.SendRecentsKeyAsync(EnvironmentPaths, Device.IsConnected ? Device.Serial : null);
                    return true;
                },
                onKillRecent: comp => _ = _processManager.KillRecentAsync(comp),
                onKillAll: () => _ = _processManager.KillAllRecentsAsync(),
                getMainScrcpyPid: () => _processManager.ActiveProcessId,
                onHideRecent: comp => _ = _processManager.HideRecentAsync(comp),
                onHideAll: () => _ = _processManager.HideAllRecentsAsync(),
                hideNavButtons: ActiveMode?.UsesDex4uLauncher == true || _processManager.IsBridgeActive);
            _navBar.UpdateRecents([]);
            _navBar.Show();
        }

        if (_bottomBar is null && _processManager.IsBridgeActive)
        {
            var parsedSdk = int.TryParse(Device.SdkVersion, out var sdkVal) ? sdkVal : 0;
            var allowWindowMode = parsedSdk > 0
                ? ScrcpyProcessManager.IsWindowModeAllowed(parsedSdk)
                : _processManager.BridgeAllowsWindowMode;
            var initialMode = allowWindowMode ? _processManager.CurrentBridgeLaunchMode : BridgeLaunchMode.Fullscreen;
            _bottomBar = new DEXForAndroid.Views.VirtualDisplayBottomBar(
                onBack: () => _ = _processManager.SendBackAsync(EnvironmentPaths, Device.IsConnected ? Device.Serial : null),
                onHome: () =>
                {
                    if (_processManager.IsBridgeActive)
                        _ = _processManager.HideAllRecentsAsync();
                    else
                        _ = _processManager.SendHomeAsync(EnvironmentPaths, Device.IsConnected ? Device.Serial : null);
                },
                onRecents: () => _ = _processManager.SendRecentsKeyAsync(EnvironmentPaths, Device.IsConnected ? Device.Serial : null),
                onOpenRecent: comp => _ = _processManager.LaunchRecentAsync(comp),
                onHideRecent: comp => _ = _processManager.HideRecentAsync(comp),
                onKillRecent: comp => _ = _processManager.KillRecentAsync(comp),
                onKillAll: () => _ = _processManager.KillAllRecentsAsync(),
                onScreenshot: () => _ = _processManager.CaptureScreenshotAsync(),
                onSelectLaunchMode: mode => _processManager.SetBridgeLaunchMode(mode),
                initialMode: initialMode,
                getMainScrcpyPid: () => _processManager.ActiveProcessId,
                initialWindowModeAllowed: allowWindowMode,
                onUploadFiles: dropped => _ = UploadFilesToPhoneAsync(dropped),
                onRamBoost: () => _ = CleanBackgroundRamAsync(),
                getRamExclusions: () => Settings.RamBoostExclusions,
                saveRamExclusions: list =>
                {
                    Settings.RamBoostExclusions = [.. list];
                    _settingsService.Save(Settings);
                },
                getRamCandidates: () => _processManager.GetRamBoostCandidatesAsync());
            _bottomBar.UpdateRecents([]);
            _bottomBar.Show();
            _navBar?.SetBottomBarToggle(ToggleBottomBarVisibility, isHidden: false);
            _navBar?.SetFullscreenAllowed(true);
        }
    }

    private async Task CleanBackgroundRamAsync()
    {
        _bottomBar?.ShowUploadStatus(
            LocalizationManager.Text("RAM temizleniyor...", "Cleaning RAM..."),
            isError: false,
            autoHide: false);

        var (closed, freedMb) = await _processManager.CleanBackgroundRamAsync(Settings.RamBoostExclusions);
        if (closed == 0)
        {
            _bottomBar?.ShowUploadStatus(
                LocalizationManager.Text("RAM zaten temiz", "RAM is already clean"),
                isError: false,
                autoHide: true);
        }
        else if (freedMb > 0)
        {
            _bottomBar?.ShowUploadStatus(
                LocalizationManager.Text($"{closed} kapatıldı · +{freedMb} MB", $"{closed} closed · +{freedMb} MB"),
                isError: false,
                autoHide: true);
        }
        else
        {
            _bottomBar?.ShowUploadStatus(
                LocalizationManager.Text($"{closed} arka plan uygulama kapatıldı", $"{closed} background apps closed"),
                isError: false,
                autoHide: true);
        }
    }

    private async Task UploadFilesToPhoneAsync(IReadOnlyList<string>? droppedFiles)
    {
        IReadOnlyList<string>? files = droppedFiles;
        if (files is null || files.Count == 0)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = LocalizationManager.Text("Telefona Gönderilecek Dosyaları Seçin", "Select Files to Send to Phone"),
                Multiselect = true,
                Filter = LocalizationManager.Text("Tüm dosyalar (*.*)|*.*", "All files (*.*)|*.*")
            };
            if (dlg.ShowDialog() != true || dlg.FileNames.Length == 0)
                return;
            files = dlg.FileNames;
        }

        _bottomBar?.ShowUploadStatus(
            LocalizationManager.Text($"Gönderiliyor (1/{files.Count})...", $"Sending (1/{files.Count})..."),
            isError: false,
            autoHide: false);

        var (ok, fail, err) = await _processManager.PushFilesToDownloadsAsync(
            files,
            onProgress: (idx, total, _) => _bottomBar?.ShowUploadStatus(
                LocalizationManager.Text($"Gönderiliyor ({idx}/{total})...", $"Sending ({idx}/{total})..."),
                isError: false,
                autoHide: false));

        if (fail == 0 && ok > 0)
        {
            _bottomBar?.ShowUploadStatus(
                LocalizationManager.Text(
                    ok == 1 ? "İndirilenler'e gönderildi" : $"İndirilenler'e gönderildi ({ok})",
                    ok == 1 ? "Sent to Downloads" : $"Sent to Downloads ({ok})"),
                isError: false,
                autoHide: true);
        }
        else if (ok > 0)
        {
            _bottomBar?.ShowUploadStatus(
                LocalizationManager.Text($"{ok} gönderildi, {fail} hata", $"{ok} sent, {fail} failed"),
                isError: true,
                autoHide: true);
        }
        else
        {
            _bottomBar?.ShowUploadStatus(
                LocalizationManager.Text("Gönderim başarısız", "Upload failed"),
                isError: true,
                autoHide: true);
            if (!string.IsNullOrWhiteSpace(err))
                Log.Warn("Dosya Gönder", err);
        }
    }

    private bool ToggleBottomBarVisibility()
    {
        if (_bottomBar is null)
            return false;
        var nextHidden = !_bottomBar.IsUserHidden;
        _bottomBar.SetUserHidden(nextHidden);
        return nextHidden;
    }

    private void SendHideApp()
        => _ = _processManager.HideAllRecentsAsync();

    private void HideTitleBarControls()
    {
        _unlockDialog?.Close();
        _unlockDialog = null;
        _navBar?.Close();
        _navBar = null;
        _bottomBar?.Close();
        _bottomBar = null;
    }

    private void OnUnlockPromptRequested(object? sender, EventArgs e)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            if (_unlockDialog is not null)
            {
                _unlockDialog.Activate();
                return;
            }

            _unlockDialog = new DEXForAndroid.Views.UnlockPhoneDialog(
                unlockAction: (password, turnOffScreen) => _processManager.UnlockDeviceAsync(
                    password,
                    turnOffScreen,
                    Settings.ShortcutMod,
                    EnvironmentPaths,
                    Device.IsConnected ? Device.Serial : null),
                defaultTurnOffScreen: Settings.TurnOffPhoneScreen);
            _unlockDialog.Closed += (_, _) => _unlockDialog = null;
            _unlockDialog.Show();
            _unlockDialog.Activate();
        });
    }

    private void OnBridgeReady(object? sender, string displayId)
    {
        Application.Current?.Dispatcher.BeginInvoke(ShowTitleBarControls);
    }

    private void OnBridgeStopped(object? sender, EventArgs e)
    {
        // Closed automatically when the scrcpy session ends
    }

    private void OnWindowModeAvailabilityChanged(object? sender, bool allowed)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _bottomBar?.SetWindowModeAllowed(allowed);
            if (!allowed)
                _navBar?.SetFullscreenAllowed(true);
        });
    }

    private void OnBridgeLaunchModeChanged(object? sender, BridgeLaunchMode mode)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _bottomBar?.UpdateLaunchMode(mode);
            _navBar?.SetFullscreenAllowed(true);
        });
    }

    private void OnRecentAppsChanged(object? sender, IReadOnlyList<string> components)
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _navBar?.UpdateRecents(components);
            _bottomBar?.UpdateRecents(components);
        });
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _autoDetectTimer.Stop();
        LocalizationManager.LanguageChanged -= OnLanguageChanged;
        _processManager.StateChanged -= OnProcessStateChanged;
        _processManager.BridgeReady -= OnBridgeReady;
        _processManager.BridgeStopped -= OnBridgeStopped;
        _processManager.WindowModeAvailabilityChanged -= OnWindowModeAvailabilityChanged;
        _processManager.BridgeLaunchModeChanged -= OnBridgeLaunchModeChanged;
        _processManager.UnlockPromptRequested -= OnUnlockPromptRequested;
        _processManager.RecentAppsChanged -= OnRecentAppsChanged;
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _unlockDialog?.Close();
            _unlockDialog = null;
            _navBar?.Close();
            _navBar = null;
            _bottomBar?.Close();
            _bottomBar = null;
        });
        _overlayDexService.StateChanged -= OnProcessStateChanged;
        _overlayDexService.Dispose();
        _processManager.Dispose();
        _refreshLock.Dispose();
    }
}
