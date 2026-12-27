using DEXForAndroid.Models;

namespace DEXForAndroid.Services;

public static class LaunchModeCatalog
{
    public static readonly IReadOnlyList<LaunchModeInfo> Modes =
    [
        new LaunchModeInfo
        {
            Id = 6,
            Title = "DeX",
            ShortTitle = "DeX",
            Badge = "Varsayılan",
            Description = "Samsung harici simüle ekran • telefon ekranında simüle ekran görünür",
            ResolutionNote = "8 profil / özel DPI",
            InputNote = "UHID aktif • --stay-awake",
            UsesOverlayDex = true,
            UsesUhid = true
        },
        new LaunchModeInfo
        {
            Id = 4,
            Title = "Normal Yansıtma",
            ShortTitle = "Normal Yansıtma",
            Badge = "Yansıtma",
            Description = "Telefon ekranı • fare ve klavye aktif",
            ResolutionNote = "Doğal ekran",
            InputNote = "UHID aktif",
            UsesUhid = true
        },
        new LaunchModeInfo
        {
            Id = 5,
            Title = "Hızlı Yansıtma",
            ShortTitle = "Hızlı Yansıtma",
            Badge = "Hızlı",
            Description = "Sade scrcpy • düşük gecikme",
            ResolutionNote = "Varsayılan",
            InputNote = "Sade",
            UsesDefaultScrcpyOnly = true
        },
        new LaunchModeInfo
        {
            Id = 1,
            Title = "Sanal Ekran",
            ShortTitle = "Sanal Ekran",
            Badge = "Deneysel",
            Description = "scrcpy sanal ekranı (--new-display)",
            ResolutionNote = "Ayarlardaki çözünürlük / DPI",
            InputNote = "UHID aktif",
            UsesCustomResolution = true,
            RequiresNewDisplay = true,
            UsesUhid = true,
            IsExperimental = true
        },
        new LaunchModeInfo
        {
            Id = 2,
            Title = "Desktop Mode",
            ShortTitle = "Desktop Mode",
            Badge = "Deneysel",
            Description = "scrcpy pencereli masaüstü (--vd-desktop-mode)",
            ResolutionNote = "Ayarlardaki çözünürlük / DPI",
            InputNote = "UHID aktif",
            UsesCustomResolution = true,
            RequiresNewDisplay = true,
            UsesDesktopMode = true,
            UsesUhid = true,
            IsExperimental = true
        },
        new LaunchModeInfo
        {
            Id = 7,
            Title = "DEX4U Desktop",
            ShortTitle = "DEX4U Desktop",
            Badge = "Launcher",
            Description = "Kendi reklamsız masaüstü başlatıcısı • serbest fare & sağ tık",
            ResolutionNote = "Ayarlardaki çözünürlük / DPI",
            InputNote = "Serbest fare (sdk) + sağ tık menü",
            UsesCustomResolution = true,
            RequiresNewDisplay = true,
            UsesDex4uLauncher = true,
            UsesUhid = true
        }
    ];

    public static readonly IReadOnlyList<string> ResolutionPresets =
    [
        "1920x1080",
        "1920x1200",
        "2560x1440",
        "3840x2160"
    ];

    public static readonly IReadOnlyList<int> DpiPresets = [140, 160, 180, 200, 240, 280, 320];

    public static readonly IReadOnlyList<int> BitrateOptions = [5, 10, 16];

    public static readonly IReadOnlyList<ShortcutOption> ShortcutOptions =
    [
        new("lalt", "Sol Alt (lalt – varsayılan)"),
        new("ralt", "Sağ Alt (ralt)"),
        new("lctrl", "Sol Ctrl (lctrl)"),
        new("rctrl", "Sağ Ctrl (rctrl)"),
        new("lsuper", "Sol Windows (lsuper)"),
        new("rsuper", "Sağ Windows (rsuper)"),
        new("lalt,lsuper", "Sol Alt + Sol Windows")
    ];

    public static LaunchModeInfo GetById(int modeId)
        => Modes.FirstOrDefault(m => m.Id == modeId) ?? Modes[0];
}

public sealed record ShortcutOption(string Value, string Label)
{
    public override string ToString() => Label;
}
