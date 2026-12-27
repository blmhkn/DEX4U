namespace DEXForAndroid.Models;

public enum DeviceConnectionState
{
    Unknown,
    AdbUnavailable,
    Disconnected,
    Unauthorized,
    Offline,
    Connected,
    MultipleDevices
}

public sealed class DeviceInfo
{
    public DeviceConnectionState State { get; init; } = DeviceConnectionState.Disconnected;
    public string Serial { get; init; } = string.Empty;
    public string RawState { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public string Model { get; init; } = "Bilinmiyor";
    public string AndroidVersion { get; init; } = "Bilinmiyor";
    public string SdkVersion { get; init; } = string.Empty;
    public string ScreenResolution { get; init; } = "Bilinmiyor";
    public string Density { get; init; } = string.Empty;
    public string AdbStatus { get; init; } = "Kontrol edilmedi";
    public int DetectedCount { get; init; }
    public string RawDevicesOutput { get; init; } = string.Empty;
    public string? ErrorMessage { get; init; }

    public bool IsConnected => State == DeviceConnectionState.Connected;
    public bool IsAuthorized => State == DeviceConnectionState.Connected;
    public bool IsSamsungDevice =>
        IsConnected &&
        (Manufacturer.Contains("samsung", StringComparison.OrdinalIgnoreCase) ||
         Model.Contains("samsung", StringComparison.OrdinalIgnoreCase) ||
         Model.StartsWith("SM-", StringComparison.OrdinalIgnoreCase));

    public string ConnectionLabel => Services.LocalizationManager.IsTurkish
        ? State switch
        {
            DeviceConnectionState.Connected => "Bağlı",
            DeviceConnectionState.Unauthorized => "Yetki Bekleniyor",
            DeviceConnectionState.Offline => "Çevrimdışı",
            DeviceConnectionState.Disconnected => "Bağlı Değil",
            DeviceConnectionState.AdbUnavailable => "ADB Bulunamadı",
            DeviceConnectionState.MultipleDevices => $"Çoklu Cihaz ({DetectedCount})",
            _ => "Bilinmiyor"
        }
        : State switch
        {
            DeviceConnectionState.Connected => "Connected",
            DeviceConnectionState.Unauthorized => "Unauthorized",
            DeviceConnectionState.Offline => "Offline",
            DeviceConnectionState.Disconnected => "Disconnected",
            DeviceConnectionState.AdbUnavailable => "ADB Missing",
            DeviceConnectionState.MultipleDevices => $"Multiple ({DetectedCount})",
            _ => "Unknown"
        };

    public string DisplayModel
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Model) || Model == "Bilinmiyor")
                return "Cihaz bağlı değil";
            if (!string.IsNullOrWhiteSpace(Manufacturer) &&
                !Model.StartsWith(Manufacturer, StringComparison.OrdinalIgnoreCase))
                return $"{Manufacturer} {Model}";
            return Model;
        }
    }

    public string DisplayResolution => string.IsNullOrWhiteSpace(Density)
        ? ScreenResolution
        : $"{ScreenResolution} ({Density} DPI)";

    public string DisplayAndroidVersion => string.IsNullOrWhiteSpace(SdkVersion)
        ? AndroidVersion
        : $"Android {AndroidVersion} (API {SdkVersion})";
}
