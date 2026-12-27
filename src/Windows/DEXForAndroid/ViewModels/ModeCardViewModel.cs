using DEXForAndroid.Models;
using DEXForAndroid.Services;

namespace DEXForAndroid.ViewModels;

public sealed class ModeCardViewModel : ViewModelBase
{
    private readonly Func<int, Task> _launchCallback;
    private int _displayOrder;
    private bool _isActive;
    private bool _isDefault;
    private bool _isRecommended;
    private bool _isSupported = true;
    private bool _canLaunch = true;
    private bool _showReasonInline;
    private string _commandPreview = string.Empty;
    private string _compatibilityBadge = "Bekleniyor";
    private string _compatibilityReason = string.Empty;
    private string _compatibilityFgHex = "#71717A";
    private string _compatibilityBgHex = "#1F71717A";

    public LaunchModeInfo Mode { get; }

    public int Id => Mode.Id;
    public int DisplayOrder
    {
        get => _displayOrder;
        set => SetProperty(ref _displayOrder, value);
    }
    public bool IsOverlayDex => Mode.UsesOverlayDex;
    public bool IsExperimental => Mode.IsExperimental;
    public string Title => Mode.Title;
    public string ShortTitle => Mode.Id switch
    {
        6 => "DeX",
        4 => Services.LocalizationManager.Text("Normal Yansıtma", "Normal Mirror"),
        5 => Services.LocalizationManager.Text("Hızlı Yansıtma", "Fast Mirror"),
        1 => Services.LocalizationManager.Text("Sanal Ekran", "Virtual Display"),
        2 => "Desktop Mode",
        _ => Mode.ShortTitle
    };
    public string Badge => Mode.Badge;
    public string Description => Mode.Id switch
    {
        6 => Services.LocalizationManager.Text("Harici simüle ekran • telefon ekranında görünür", "External simulated display • visible on phone"),
        4 => Services.LocalizationManager.Text("Telefon ekranı • fare ve klavye aktif", "Phone screen • mouse & keyboard enabled"),
        5 => Services.LocalizationManager.Text("Sade scrcpy • düşük gecikme", "Plain scrcpy • low latency"),
        1 => Services.LocalizationManager.Text("scrcpy sanal ekranı (--new-display)", "scrcpy virtual display (--new-display)"),
        2 => Services.LocalizationManager.Text("scrcpy pencereli masaüstü (--vd-desktop-mode)", "scrcpy desktop windowing (--vd-desktop-mode)"),
        _ => Mode.Description
    };
    public string ResolutionNote => Mode.ResolutionNote;
    public string InputNote => Mode.InputNote;

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (SetProperty(ref _isActive, value))
                OnPropertyChanged(nameof(LaunchButtonText));
        }
    }

    public bool IsDefault
    {
        get => _isDefault;
        set => SetProperty(ref _isDefault, value);
    }

    public bool IsRecommended
    {
        get => _isRecommended;
        set => SetProperty(ref _isRecommended, value);
    }

    public bool IsSupported
    {
        get => _isSupported;
        set
        {
            if (SetProperty(ref _isSupported, value))
                OnPropertyChanged(nameof(LaunchButtonText));
        }
    }

    public bool CanLaunch
    {
        get => _canLaunch;
        set
        {
            if (SetProperty(ref _canLaunch, value))
                LaunchCommand.RaiseCanExecuteChanged();
        }
    }

    public string CommandPreview
    {
        get => _commandPreview;
        set => SetProperty(ref _commandPreview, value);
    }

    public string CompatibilityBadge
    {
        get => _compatibilityBadge;
        set => SetProperty(ref _compatibilityBadge, value);
    }

    public string CompatibilityReason
    {
        get => _compatibilityReason;
        set => SetProperty(ref _compatibilityReason, value);
    }

    public bool ShowReasonInline
    {
        get => _showReasonInline;
        set => SetProperty(ref _showReasonInline, value);
    }

    public string CompatibilityFgHex
    {
        get => _compatibilityFgHex;
        set => SetProperty(ref _compatibilityFgHex, value);
    }

    public string CompatibilityBgHex
    {
        get => _compatibilityBgHex;
        set => SetProperty(ref _compatibilityBgHex, value);
    }

    public string LaunchButtonText => IsActive
        ? Services.LocalizationManager.Text("Çalışıyor", "Running")
        : !IsSupported ? Services.LocalizationManager.Text("Desteklenmiyor", "Unsupported") : Services.LocalizationManager.Text("Başlat", "Start");

    public AsyncRelayCommand LaunchCommand { get; }

    public ModeCardViewModel(LaunchModeInfo mode, AppSettings settings, Func<int, Task> launchCallback)
    {
        Mode = mode;
        _launchCallback = launchCallback;
        _commandPreview = mode.BuildCommandPreview(settings);
        LaunchCommand = new AsyncRelayCommand(() => _launchCallback(Mode.Id), () => CanLaunch && !IsActive && IsSupported);
    }

    public void UpdateState(AppSettings settings, int? activeModeId, bool isSessionBusy, ModeCompatibility compatibility, int displayOrder, int effectiveDefaultModeId)
    {
        DisplayOrder = displayOrder;
        IsDefault = !Mode.IsExperimental && effectiveDefaultModeId == Mode.Id;
        IsActive = activeModeId == Mode.Id;
        IsRecommended = compatibility.IsRecommended;
        IsSupported = compatibility.IsLaunchable;
        CompatibilityBadge = compatibility.BadgeText;
        CompatibilityReason = compatibility.Reason;
        ShowReasonInline = compatibility.State == CapabilityState.Unsupported;
        CompatibilityFgHex = compatibility.StateColorHex;
        CompatibilityBgHex = compatibility.StateBackgroundHex;
        CanLaunch = !isSessionBusy;
        CommandPreview = Mode.BuildCommandPreview(settings);
        LaunchCommand.RaiseCanExecuteChanged();
        OnPropertyChanged(nameof(ShortTitle));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(LaunchButtonText));
    }
}
