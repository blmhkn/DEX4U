using DEXForAndroid.Models;
using DEXForAndroid.Services;

namespace DEXForAndroid.ViewModels;

public sealed class SettingsViewModel : ViewModelBase
{
    private readonly MainViewModel _main;
    private string _resolution = "1920x1080";
    private int _dpi = 200;
    private int _bitrateMbps = 16;
    private int _defaultMode = 6;
    private string _shortcutMod = "lalt";
    private bool _autoDetectDevice = true;
    private bool _autoInstallScrcpyIfMissing = true;
    private bool _retryOnConnectionError;
    private int _maxRetryCount = 2;
    private bool _launchViaBatch = true;
    private bool _turnOffPhoneScreen;
    private string _theme = ThemeManager.SystemTheme;
    private string _language = LocalizationManager.Auto;
    private int _overlayProfileId = 3;
    private bool _overlayUseCustomDpi;
    private int _overlayCustomDpi = 320;
    private string _overlayShortcutMod = "lalt";
    private bool _startWithWindows;
    private bool _startMinimizedToTray;
    private bool _minimizeToTrayOnClose;
    private bool _minimizeToTrayOnMinimize;
    private bool _confirmBeforeExit = true;
    private string _statusMessage = string.Empty;
    private bool _hasError;
    private bool _hasUnsavedChanges;

    public IReadOnlyList<string> ResolutionPresets => LaunchModeCatalog.ResolutionPresets;
    public IReadOnlyList<int> DpiPresets => LaunchModeCatalog.DpiPresets;
    public IReadOnlyList<int> BitrateOptions => LaunchModeCatalog.BitrateOptions;
    public IReadOnlyList<LaunchModeInfo> AvailableModes => LaunchModeCatalog.Modes;
    public IReadOnlyList<ShortcutOption> ShortcutOptions => LaunchModeCatalog.ShortcutOptions;
    public IReadOnlyList<OverlayDisplayProfile> OverlayProfiles => OverlayDexCatalog.Profiles;
    public IReadOnlyList<int> RetryCountOptions { get; } = [1, 2, 3, 4, 5];
    public IReadOnlyList<ThemeOption> ThemeOptions { get; } =
    [
        new(ThemeManager.SystemTheme, "Sistem / System (Windows)"),
        new(ThemeManager.LightTheme, "Açık (Beyaz / Turuncu) — Light"),
        new(ThemeManager.DarkTheme, "Koyu (Füme / Turuncu) — Dark")
    ];
    public IReadOnlyList<LanguageOption> LanguageOptions { get; } =
    [
        new(LocalizationManager.Auto, "Otomatik / Auto (Windows)"),
        new(LocalizationManager.Turkish, "Türkçe"),
        new(LocalizationManager.English, "English")
    ];

    public string SettingsFilePath => _main.EnvironmentPaths.SettingsFilePath;

    public string Resolution
    {
        get => _resolution;
        set { if (SetProperty(ref _resolution, value)) MarkDirty(); }
    }

    public int Dpi
    {
        get => _dpi;
        set { if (SetProperty(ref _dpi, value)) MarkDirty(); }
    }

    public int BitrateMbps
    {
        get => _bitrateMbps;
        set { if (SetProperty(ref _bitrateMbps, value)) MarkDirty(); }
    }

    public int DefaultMode
    {
        get => _defaultMode;
        set { if (SetProperty(ref _defaultMode, value)) MarkDirty(); }
    }

    public string ShortcutMod
    {
        get => _shortcutMod;
        set { if (SetProperty(ref _shortcutMod, value)) MarkDirty(); }
    }

    public bool AutoDetectDevice
    {
        get => _autoDetectDevice;
        set { if (SetProperty(ref _autoDetectDevice, value)) MarkDirty(); }
    }

    public bool AutoInstallScrcpyIfMissing
    {
        get => _autoInstallScrcpyIfMissing;
        set { if (SetProperty(ref _autoInstallScrcpyIfMissing, value)) MarkDirty(); }
    }

    public bool RetryOnConnectionError
    {
        get => _retryOnConnectionError;
        set { if (SetProperty(ref _retryOnConnectionError, value)) MarkDirty(); }
    }

    public int MaxRetryCount
    {
        get => _maxRetryCount;
        set { if (SetProperty(ref _maxRetryCount, value)) MarkDirty(); }
    }

    public bool LaunchViaBatch
    {
        get => _launchViaBatch;
        set { if (SetProperty(ref _launchViaBatch, value)) MarkDirty(); }
    }

    public bool TurnOffPhoneScreen
    {
        get => _turnOffPhoneScreen;
        set { if (SetProperty(ref _turnOffPhoneScreen, value)) MarkDirty(); }
    }

    public string Theme
    {
        get => _theme;
        set
        {
            var normalized = ThemeManager.Normalize(value);
            if (SetProperty(ref _theme, normalized))
            {
                ThemeManager.Apply(normalized);
                MarkDirty();
            }
        }
    }

    public string Language
    {
        get => _language;
        set
        {
            var normalized = LocalizationManager.NormalizeSetting(value);
            if (SetProperty(ref _language, normalized))
            {
                LocalizationManager.Apply(normalized);
                MarkDirty();
            }
        }
    }

    public int OverlayProfileId
    {
        get => _overlayProfileId;
        set { if (SetProperty(ref _overlayProfileId, value)) MarkDirty(); }
    }

    public bool OverlayUseCustomDpi
    {
        get => _overlayUseCustomDpi;
        set { if (SetProperty(ref _overlayUseCustomDpi, value)) MarkDirty(); }
    }

    public int OverlayCustomDpi
    {
        get => _overlayCustomDpi;
        set { if (SetProperty(ref _overlayCustomDpi, value)) MarkDirty(); }
    }

    public string OverlayShortcutMod
    {
        get => _overlayShortcutMod;
        set { if (SetProperty(ref _overlayShortcutMod, value)) MarkDirty(); }
    }

    public bool StartWithWindows
    {
        get => _startWithWindows;
        set { if (SetProperty(ref _startWithWindows, value)) MarkDirty(); }
    }

    public bool StartMinimizedToTray
    {
        get => _startMinimizedToTray;
        set { if (SetProperty(ref _startMinimizedToTray, value)) MarkDirty(); }
    }

    public bool MinimizeToTrayOnClose
    {
        get => _minimizeToTrayOnClose;
        set { if (SetProperty(ref _minimizeToTrayOnClose, value)) MarkDirty(); }
    }

    public bool MinimizeToTrayOnMinimize
    {
        get => _minimizeToTrayOnMinimize;
        set { if (SetProperty(ref _minimizeToTrayOnMinimize, value)) MarkDirty(); }
    }

    public bool ConfirmBeforeExit
    {
        get => _confirmBeforeExit;
        set { if (SetProperty(ref _confirmBeforeExit, value)) MarkDirty(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public bool HasError
    {
        get => _hasError;
        set => SetProperty(ref _hasError, value);
    }

    public bool HasUnsavedChanges
    {
        get => _hasUnsavedChanges;
        set => SetProperty(ref _hasUnsavedChanges, value);
    }

    public RelayCommand SaveCommand { get; }
    public RelayCommand ResetDefaultsCommand { get; }
    public RelayCommand RevertCommand { get; }
    public RelayCommand OpenGitHubCommand { get; }
    public RelayCommand OpenEmailCommand { get; }
    public RelayCommand<int> SelectBitrateCommand { get; }

    public SettingsViewModel(MainViewModel main)
    {
        _main = main;
        LoadFromCurrent();
        SaveCommand = new RelayCommand(Save);
        ResetDefaultsCommand = new RelayCommand(ResetDefaults);
        RevertCommand = new RelayCommand(() =>
        {
            LoadFromCurrent();
            StatusMessage = "Kayıtlı ayarlar geri yüklendi.";
            HasError = false;
        });
        SelectBitrateCommand = new RelayCommand<int>(mbps => BitrateMbps = mbps);
        OpenGitHubCommand = new RelayCommand(() => OpenUrl("https://github.com/blmhkn"));
        OpenEmailCommand = new RelayCommand(() => OpenUrl("mailto:hknblm.works@gmail.com"));
    }

    public void LoadFromCurrent()
    {
        var s = _main.Settings;
        _resolution = s.Resolution;
        _dpi = s.Dpi;
        _bitrateMbps = s.BitrateMbps;
        _defaultMode = s.DefaultMode;
        _shortcutMod = s.ShortcutMod;
        _autoDetectDevice = s.AutoDetectDevice;
        _autoInstallScrcpyIfMissing = s.AutoInstallScrcpyIfMissing;
        _retryOnConnectionError = s.RetryOnConnectionError;
        _maxRetryCount = s.MaxRetryCount;
        _launchViaBatch = s.LaunchViaBatch;
        _turnOffPhoneScreen = s.TurnOffPhoneScreen;
        _theme = ThemeManager.Normalize(s.Theme);
        _language = LocalizationManager.NormalizeSetting(s.Language);
        _overlayProfileId = s.OverlayProfileId;
        _overlayUseCustomDpi = s.OverlayUseCustomDpi;
        _overlayCustomDpi = s.OverlayCustomDpi;
        _overlayShortcutMod = s.OverlayShortcutMod;
        _startWithWindows = s.StartWithWindows;
        _startMinimizedToTray = s.StartMinimizedToTray;
        _minimizeToTrayOnClose = s.MinimizeToTrayOnClose;
        _minimizeToTrayOnMinimize = s.MinimizeToTrayOnMinimize;
        _confirmBeforeExit = s.ConfirmBeforeExit;
        _hasUnsavedChanges = false;

        OnPropertyChanged(nameof(Resolution));
        OnPropertyChanged(nameof(Dpi));
        OnPropertyChanged(nameof(BitrateMbps));
        OnPropertyChanged(nameof(DefaultMode));
        OnPropertyChanged(nameof(ShortcutMod));
        OnPropertyChanged(nameof(AutoDetectDevice));
        OnPropertyChanged(nameof(AutoInstallScrcpyIfMissing));
        OnPropertyChanged(nameof(RetryOnConnectionError));
        OnPropertyChanged(nameof(MaxRetryCount));
        OnPropertyChanged(nameof(LaunchViaBatch));
        OnPropertyChanged(nameof(TurnOffPhoneScreen));
        OnPropertyChanged(nameof(Theme));
        OnPropertyChanged(nameof(Language));
        OnPropertyChanged(nameof(OverlayProfileId));
        OnPropertyChanged(nameof(OverlayUseCustomDpi));
        OnPropertyChanged(nameof(OverlayCustomDpi));
        OnPropertyChanged(nameof(OverlayShortcutMod));
        OnPropertyChanged(nameof(StartWithWindows));
        OnPropertyChanged(nameof(StartMinimizedToTray));
        OnPropertyChanged(nameof(MinimizeToTrayOnClose));
        OnPropertyChanged(nameof(MinimizeToTrayOnMinimize));
        OnPropertyChanged(nameof(ConfirmBeforeExit));
        OnPropertyChanged(nameof(HasUnsavedChanges));
        OnPropertyChanged(nameof(SettingsFilePath));
    }

    private void Save()
    {
        if (!SettingsService.IsValidResolution(Resolution))
        {
            HasError = true;
            StatusMessage = "Geçersiz çözünürlük biçimi. Örnek: 1920x1080";
            return;
        }

        if (!SettingsService.IsValidDpi(Dpi))
        {
            HasError = true;
            StatusMessage = "DPI değeri 80 ile 640 arasında olmalıdır.";
            return;
        }

        if (!SettingsService.IsValidShortcutMod(ShortcutMod))
        {
            HasError = true;
            StatusMessage = "Geçersiz kısayol tuşu. Örnek: lalt, ralt, lctrl";
            return;
        }

        if (OverlayUseCustomDpi && (OverlayCustomDpi < OverlayDexCatalog.MinDpi || OverlayCustomDpi > OverlayDexCatalog.MaxDpi))
        {
            HasError = true;
            StatusMessage = $"DeX özel DPI değeri {OverlayDexCatalog.MinDpi} ile {OverlayDexCatalog.MaxDpi} arasında olmalıdır.";
            return;
        }

        if (!SettingsService.IsValidShortcutMod(OverlayShortcutMod))
        {
            HasError = true;
            StatusMessage = "Geçersiz DeX kısayol tuşu.";
            return;
        }

        var updated = new AppSettings
        {
            Resolution = Resolution.Trim(),
            Dpi = Dpi,
            BitrateMbps = BitrateMbps,
            AudioBufferMs = _main.Settings.AudioBufferMs,
            AudioOutputBufferMs = _main.Settings.AudioOutputBufferMs,
            AudioCodec = _main.Settings.AudioCodec,
            AudioBitRateKbps = _main.Settings.AudioBitRateKbps,
            DefaultMode = DefaultMode,
            ShortcutMod = ShortcutMod.Trim(),
            AutoDetectDevice = AutoDetectDevice,
            AutoInstallScrcpyIfMissing = AutoInstallScrcpyIfMissing,
            RetryOnConnectionError = RetryOnConnectionError,
            MaxRetryCount = MaxRetryCount,
            LaunchViaBatch = LaunchViaBatch,
            TurnOffPhoneScreen = TurnOffPhoneScreen,
            Theme = ThemeManager.Normalize(Theme),
            Language = LocalizationManager.NormalizeSetting(Language),
            OverlayProfileId = OverlayProfileId,
            OverlayUseCustomDpi = OverlayUseCustomDpi,
            OverlayCustomDpi = OverlayCustomDpi,
            OverlayShortcutMod = OverlayShortcutMod.Trim(),
            VirtualDisplayStartApp = _main.Settings.VirtualDisplayStartApp,
            StartWithWindows = StartWithWindows,
            StartMinimizedToTray = StartMinimizedToTray,
            MinimizeToTrayOnClose = MinimizeToTrayOnClose,
            MinimizeToTrayOnMinimize = MinimizeToTrayOnMinimize,
            ConfirmBeforeExit = ConfirmBeforeExit
        };

        try
        {
            _main.ApplySettings(updated);
            var (regOk, regErr) = StartupRegistrationService.Apply(updated.StartWithWindows, updated.StartMinimizedToTray);
            HasUnsavedChanges = false;
            if (!regOk)
            {
                HasError = true;
                StatusMessage = $"Ayarlar kaydedildi ancak Windows başlangıç kaydı güncellenemedi: {regErr}";
            }
            else
            {
                HasError = false;
                StatusMessage = "Ayarlar settings.json dosyasına kaydedildi.";
            }
        }
        catch (Exception ex)
        {
            HasError = true;
            StatusMessage = $"Kaydetme hatası: {ex.Message}";
        }
    }

    private void ResetDefaults()
    {
        var def = new AppSettings();
        Resolution = def.Resolution;
        Dpi = def.Dpi;
        BitrateMbps = def.BitrateMbps;
        DefaultMode = def.DefaultMode;
        ShortcutMod = def.ShortcutMod;
        AutoDetectDevice = def.AutoDetectDevice;
        AutoInstallScrcpyIfMissing = def.AutoInstallScrcpyIfMissing;
        RetryOnConnectionError = def.RetryOnConnectionError;
        MaxRetryCount = def.MaxRetryCount;
        LaunchViaBatch = def.LaunchViaBatch;
        TurnOffPhoneScreen = def.TurnOffPhoneScreen;
        Theme = def.Theme;
        Language = def.Language;
        OverlayProfileId = def.OverlayProfileId;
        OverlayUseCustomDpi = def.OverlayUseCustomDpi;
        OverlayCustomDpi = def.OverlayCustomDpi;
        OverlayShortcutMod = def.OverlayShortcutMod;
        StartWithWindows = def.StartWithWindows;
        StartMinimizedToTray = def.StartMinimizedToTray;
        MinimizeToTrayOnClose = def.MinimizeToTrayOnClose;
        MinimizeToTrayOnMinimize = def.MinimizeToTrayOnMinimize;
        ConfirmBeforeExit = def.ConfirmBeforeExit;
        HasError = false;
        StatusMessage = "Varsayılan değerler yüklendi. Kaydetmek için 'Ayarları Kaydet'e basın.";
    }

    private static void OpenUrl(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore shell launch errors gracefully.
        }
    }

    private void MarkDirty()
    {
        HasUnsavedChanges = true;
        HasError = false;
        StatusMessage = string.Empty;
    }
}

public sealed record ThemeOption(string Value, string Label)
{
    public override string ToString() => Label;
}

public sealed record LanguageOption(string Value, string Label)
{
    public override string ToString() => Label;
}

public sealed class RelayCommand<T> : System.Windows.Input.ICommand
{
    private readonly Action<T> _execute;
    public RelayCommand(Action<T> execute) => _execute = execute;
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter)
    {
        if (parameter is T typed)
            _execute(typed);
        else if (parameter is string str && typeof(T) == typeof(int) && int.TryParse(str, out var parsed))
            _execute((T)(object)parsed);
    }
}
