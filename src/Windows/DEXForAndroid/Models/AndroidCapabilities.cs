namespace DEXForAndroid.Models;

public enum CapabilityState
{
    Unknown,
    Supported,
    Limited,
    Unsupported
}

public sealed record CapabilityAssessment(
    string Id,
    string Name,
    CapabilityState State,
    string Summary,
    string Reason,
    string Source)
{
    public string StateLabel => State switch
    {
        CapabilityState.Supported => "Destekleniyor",
        CapabilityState.Limited => "Sınırlı",
        CapabilityState.Unsupported => "Desteklenmiyor",
        _ => "Bekleniyor"
    };

    public static class Ids
    {
        public const string ScreenMirroring = "screen_mirroring";
        public const string UhidInput = "uhid_input";
        public const string VirtualDisplay = "virtual_display";
        public const string AndroidDesktopMode = "android_desktop_mode";
        public const string SamsungDeX = "samsung_dex";
        public const string OverlayDisplay = "overlay_display";
    }
}

public sealed class DeviceCapabilities
{
    public IReadOnlyList<CapabilityAssessment> Assessments { get; init; } = [];
    public IReadOnlyDictionary<string, string> Signals { get; init; } = new Dictionary<string, string>();
    public string PlatformSummary { get; init; } = "Cihaz bağlantısı bekleniyor";

    public CapabilityAssessment GetById(string id)
        => Assessments.FirstOrDefault(a => a.Id == id)
           ?? new CapabilityAssessment(id, id, CapabilityState.Unknown, "Değerlendirilmedi", "Cihaz bağlantısı bekleniyor.", "—");

    public CapabilityAssessment ScreenMirroring => GetById(CapabilityAssessment.Ids.ScreenMirroring);
    public CapabilityAssessment UhidInput => GetById(CapabilityAssessment.Ids.UhidInput);
    public CapabilityAssessment VirtualDisplay => GetById(CapabilityAssessment.Ids.VirtualDisplay);
    public CapabilityAssessment AndroidDesktopMode => GetById(CapabilityAssessment.Ids.AndroidDesktopMode);
    public CapabilityAssessment SamsungDeX => GetById(CapabilityAssessment.Ids.SamsungDeX);
    public CapabilityAssessment OverlayDisplay => GetById(CapabilityAssessment.Ids.OverlayDisplay);

    public static DeviceCapabilities Empty { get; } = new()
    {
        PlatformSummary = "Cihaz bağlantısı bekleniyor",
        Assessments =
        [
            new(CapabilityAssessment.Ids.VirtualDisplay, "Standart Sanal Ekran", CapabilityState.Unknown, "Cihaz bekleniyor", "Bağlı cihazın Android sürümü ve scrcpy --new-display desteği birlikte değerlendirilir.", "ADB + scrcpy"),
            new(CapabilityAssessment.Ids.AndroidDesktopMode, "Android Desktop Mode", CapabilityState.Unknown, "Cihaz bekleniyor", "Android sürümü, freeform/desktop ayarları ve scrcpy --vd-desktop-mode desteği kontrol edilir.", "ADB + scrcpy"),
            new(CapabilityAssessment.Ids.OverlayDisplay, "Simüle Ekran (Uyanık)", CapabilityState.Unknown, "Cihaz bekleniyor", "ADB overlay_display_devices yöntemi Samsung DeX cihazlarda doğrulandı; diğer Android cihazlarda deneysel olarak denenebilir.", "ADB + scrcpy"),
            new(CapabilityAssessment.Ids.SamsungDeX, "Samsung DeX", CapabilityState.Unknown, "Cihaz bekleniyor", "Marka adına bakılmaksızın sistemde DeX paketlerinin varlığı ayrı olarak denetlenir.", "ADB"),
            new(CapabilityAssessment.Ids.UhidInput, "UHID Fare ve Klavye", CapabilityState.Unknown, "Cihaz bekleniyor", "Cihazın Android API seviyesi ve scrcpy UHID desteği kontrol edilir.", "ADB + scrcpy"),
            new(CapabilityAssessment.Ids.ScreenMirroring, "Ekran Yansıtma", CapabilityState.Unknown, "Cihaz bekleniyor", "Temel ADB bağlantısı ve scrcpy çalıştırılabilirliği kontrol edilir.", "ADB + scrcpy")
        ]
    };
}

public sealed record ModeCompatibility(
    int ModeId,
    CapabilityState State,
    string BadgeText,
    string Reason,
    bool IsRecommended,
    bool IsLaunchable)
{
    public string StateColorHex => State switch
    {
        CapabilityState.Supported => "#16A34A",
        CapabilityState.Limited => "#D97706",
        CapabilityState.Unsupported => "#DC2626",
        _ => "#71717A"
    };

    public string StateBackgroundHex => State switch
    {
        CapabilityState.Supported => "#2416A34A",
        CapabilityState.Limited => "#24D97706",
        CapabilityState.Unsupported => "#24DC2626",
        _ => "#1F71717A"
    };
}
