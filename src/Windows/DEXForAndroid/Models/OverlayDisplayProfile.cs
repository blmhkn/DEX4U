namespace DEXForAndroid.Models;

public sealed record OverlayDisplayProfile(
    int Id,
    string Name,
    string Resolution,
    int DefaultDpi,
    string UniqueId)
{
    public string DisplayLabel => $"{Id}. {Name} ({Resolution} / {DefaultDpi} DPI)";

    public override string ToString() => DisplayLabel;

    public string BuildOverlaySetting(int? customDpi = null)
    {
        var dpi = customDpi ?? DefaultDpi;
        var uid = customDpi.HasValue && customDpi.Value != DefaultDpi
            ? $"{UniqueId}_dpi{dpi}"
            : UniqueId;
        return $"{Resolution}/{dpi},unique_id={uid},external,secure";
    }
}

public static class OverlayDexCatalog
{
    public static readonly IReadOnlyList<OverlayDisplayProfile> Profiles =
    [
        new(1, "720p Harici Güvenli", "1280x720", 213, "1280x720"),
        new(2, "900p Harici Güvenli", "1600x900", 267, "1600x900"),
        new(3, "1080p Harici Güvenli", "1920x1080", 320, "1920x1080"),
        new(4, "2K QHD Harici Güvenli", "2560x1440", 320, "2560x1440"),
        new(5, "4K UHD Harici Güvenli", "3840x2160", 320, "3840x2160"),
        new(6, "UW-FHD UltraWide", "2560x1080", 320, "2560x1080"),
        new(7, "UWQHD UltraWide", "3440x1440", 320, "3440x1440"),
        new(8, "WQHD+ UltraWide", "3840x1600", 320, "3840x1600")
    ];

    public const int MinDpi = 72;
    public const int MaxDpi = 1000;

    public static OverlayDisplayProfile GetById(int id)
        => Profiles.FirstOrDefault(p => p.Id == id) ?? Profiles[2]; // Default 1080p Harici Güvenli
}
