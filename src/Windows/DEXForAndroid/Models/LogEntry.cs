namespace DEXForAndroid.Models;

public enum LogLevel
{
    Info,
    Warning,
    Error,
    Process,
    Success
}

public sealed class LogEntry
{
    public DateTime Timestamp { get; init; } = DateTime.Now;
    public LogLevel Level { get; init; }
    public string Source { get; init; } = "Uygulama";
    public string Message { get; init; } = string.Empty;

    public string TimeText => Timestamp.ToString("HH:mm:ss");
    public string LevelTag => Level switch
    {
        LogLevel.Info => "BİLGİ",
        LogLevel.Warning => "UYARI",
        LogLevel.Error => "HATA",
        LogLevel.Process => "SÜREÇ",
        LogLevel.Success => "TAMAM",
        _ => "LOG"
    };

    public string FormattedLine => $"[{TimeText}] [{LevelTag}] [{Source}] {Message}";
}
