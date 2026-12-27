using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using DEXForAndroid.Models;
using DEXForAndroid.Services;

namespace DEXForAndroid.ViewModels;

public sealed class DiagnosticsViewModel : ViewModelBase
{
    private readonly MainViewModel _main;
    private readonly DiagnosticsService _diagnosticsService;
    private bool _isRunning;
    private int _successCount;
    private int _warningCount;
    private int _errorCount;
    private string _lastRunText = "Henüz çalıştırılmadı";
    private string _rawVersionOutput = string.Empty;
    private string _rawAdbOutput = string.Empty;
    private string _copyNotice = string.Empty;

    public ObservableCollection<DiagnosticItem> Items { get; } = [];

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (SetProperty(ref _isRunning, value))
                RunDiagnosticsCommand.RaiseCanExecuteChanged();
        }
    }

    public int SuccessCount { get => _successCount; private set => SetProperty(ref _successCount, value); }
    public int WarningCount { get => _warningCount; private set => SetProperty(ref _warningCount, value); }
    public int ErrorCount { get => _errorCount; private set => SetProperty(ref _errorCount, value); }
    public string LastRunText { get => _lastRunText; private set => SetProperty(ref _lastRunText, value); }
    public string RawVersionOutput { get => _rawVersionOutput; private set => SetProperty(ref _rawVersionOutput, value); }
    public string RawAdbOutput { get => _rawAdbOutput; private set => SetProperty(ref _rawAdbOutput, value); }
    public string CopyNotice { get => _copyNotice; private set => SetProperty(ref _copyNotice, value); }

    public AsyncRelayCommand RunDiagnosticsCommand { get; }
    public AsyncRelayCommand InstallScrcpyCommand => _main.InstallScrcpyCommand;
    public RelayCommand CopyReportCommand { get; }

    public DiagnosticsViewModel(MainViewModel main, DiagnosticsService diagnosticsService)
    {
        _main = main;
        _diagnosticsService = diagnosticsService;
        RunDiagnosticsCommand = new AsyncRelayCommand(RunAsync, () => !IsRunning);
        CopyReportCommand = new RelayCommand(CopyReport);
    }

    public async Task RunAsync()
    {
        if (IsRunning)
            return;

        IsRunning = true;
        CopyNotice = string.Empty;
        _main.Log.Info("Tanılama", "Sistem ve bağlantı kontrolleri başlatıldı...");

        try
        {
            var env = _main.RefreshEnvironment();
            var report = await _diagnosticsService.RunAllAsync(env);

            Items.Clear();
            foreach (var item in report.Items)
                Items.Add(item);

            SuccessCount = report.SuccessCount;
            WarningCount = report.WarningCount;
            ErrorCount = report.ErrorCount;
            LastRunText = $"Son kontrol: {report.GeneratedAt:HH:mm:ss}";
            RawVersionOutput = string.IsNullOrWhiteSpace(report.Capabilities.RawVersionOutput)
                ? report.Capabilities.ErrorMessage ?? "Çıktı yok"
                : report.Capabilities.RawVersionOutput;
            RawAdbOutput = string.IsNullOrWhiteSpace(report.Device.RawDevicesOutput)
                ? report.Device.ErrorMessage ?? "Bağlı cihaz yok"
                : report.Device.RawDevicesOutput;

            _main.UpdateSnapshot(report.Environment, report.Capabilities, report.Device, report.DeviceCapabilities);
            _main.Log.Success("Tanılama", $"Tamamlandı — Başarılı: {report.SuccessCount}, Uyarı: {report.WarningCount}, Hata: {report.ErrorCount}");
        }
        catch (Exception ex)
        {
            _main.Log.Error("Tanılama", $"Tanılama sırasında hata oluştu: {ex.Message}");
        }
        finally
        {
            IsRunning = false;
        }
    }

    private void CopyReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== DEX4U (DeX for you) Tanılama Raporu ===");
        sb.AppendLine($"Tarih: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine($"Çalışma Klasörü: {_main.EnvironmentPaths.AppDirectory}");
        sb.AppendLine($"Özet: Başarılı={SuccessCount}, Uyarı={WarningCount}, Hata={ErrorCount}");
        sb.AppendLine();
        foreach (var item in Items)
            sb.AppendLine($"[{item.StatusLabel}] {item.Name}: {item.Summary} — {item.Detail}");
        sb.AppendLine();
        sb.AppendLine("--- scrcpy --version ---");
        sb.AppendLine(RawVersionOutput);
        sb.AppendLine("--- adb devices -l ---");
        sb.AppendLine(RawAdbOutput);

        try
        {
            Clipboard.SetText(sb.ToString());
            CopyNotice = "Rapor panoya kopyalandı.";
        }
        catch (Exception ex)
        {
            CopyNotice = $"Kopyalama başarısız: {ex.Message}";
        }
    }
}
