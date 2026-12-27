namespace DEXForAndroid.Models;

public enum DiagnosticStatus
{
    Success,
    Warning,
    Error
}

public sealed class DiagnosticItem
{
    public string Name { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public DiagnosticStatus Status { get; init; }
    public string Summary { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
    public DateTime CheckedAt { get; init; } = DateTime.Now;

    public string StatusLabel => Services.LocalizationManager.IsTurkish
        ? Status switch
        {
            DiagnosticStatus.Success => "Başarılı",
            DiagnosticStatus.Warning => "Uyarı",
            DiagnosticStatus.Error => "Hata",
            _ => "Bilinmiyor"
        }
        : Status switch
        {
            DiagnosticStatus.Success => "Passed",
            DiagnosticStatus.Warning => "Warning",
            DiagnosticStatus.Error => "Error",
            _ => "Unknown"
        };
}
