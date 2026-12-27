using DEXForAndroid.Models;
using DEXForAndroid.Services;

namespace DEXForAndroid.ViewModels;

public sealed class ModesViewModel : ViewModelBase
{
    private readonly MainViewModel _main;
    private bool _showCommands;

    public MainViewModel Main => _main;
    public System.Collections.ObjectModel.ObservableCollection<ModeCardViewModel> ModeCards => _main.VisibleModeCards;
    public bool IsSamsungMode => _main.IsSamsungMode;
    public bool ShowOverlayDexCard => _main.IsSamsungMode;
    public ModeCardViewModel? DexCard => _main.VisibleModeCards.FirstOrDefault(c => c.Id == 6);
    public System.Collections.Generic.IEnumerable<ModeCardViewModel> StandardCards => _main.VisibleModeCards.Where(c => c.Id != 6);
    public string VisibilityNotice => _main.VisibilityNotice;
    public bool HasVisibilityNotice => _main.HasVisibilityNotice;
    public bool IsSessionBusy => _main.IsSessionBusy;
    public string ActiveConfigSummary => $"{_main.Settings.Resolution} / {_main.Settings.Dpi} DPI   •   {_main.Settings.BitrateMbps} Mbps   •   Kısayol: {_main.Settings.ShortcutMod}";
    public AsyncRelayCommand StopCommand => _main.StopCommand;
    public RelayCommand OpenSettingsCommand { get; }

    public bool ShowCommands
    {
        get => _showCommands;
        set => SetProperty(ref _showCommands, value);
    }

    public string OverlayCapabilityLabel => _main.DeviceCapabilities.OverlayDisplay.StateLabel;
    public string OverlayCapabilityReason => _main.DeviceCapabilities.OverlayDisplay.Reason;
    public CapabilityState OverlayCapabilityState => _main.DeviceCapabilities.OverlayDisplay.State;

    public ModesViewModel(MainViewModel main)
    {
        _main = main;
        OpenSettingsCommand = new RelayCommand(() => _main.NavigateTo("Settings"));
    }

    public void NotifyStateChanged()
    {
        OnPropertyChanged(nameof(IsSamsungMode));
        OnPropertyChanged(nameof(ShowOverlayDexCard));
        OnPropertyChanged(nameof(DexCard));
        OnPropertyChanged(nameof(StandardCards));
        OnPropertyChanged(nameof(VisibilityNotice));
        OnPropertyChanged(nameof(HasVisibilityNotice));
        OnPropertyChanged(nameof(IsSessionBusy));
        OnPropertyChanged(nameof(ActiveConfigSummary));
        OnPropertyChanged(nameof(OverlayCapabilityLabel));
        OnPropertyChanged(nameof(OverlayCapabilityReason));
        OnPropertyChanged(nameof(OverlayCapabilityState));
    }
}
