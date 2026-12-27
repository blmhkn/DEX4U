using System.IO;
using System.Windows;

namespace DEXForAndroid;

public partial class App : Application
{
    public static bool LaunchedMinimized { get; private set; }
    private int _showingErrorDialog;

    protected override void OnStartup(StartupEventArgs e)
    {
        LaunchedMinimized = e.Args.Any(a =>
            string.Equals(a, Services.StartupRegistrationService.MinimizedArg, StringComparison.OrdinalIgnoreCase));
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Services.ScrcpyProcessManager.RestoreWindowsTaskbar();
        try
        {
            // Ensure working directory is always the EXE's folder (portable behavior)
            var exeDir = AppContext.BaseDirectory;
            if (!string.IsNullOrWhiteSpace(exeDir) && Directory.Exists(exeDir))
                Directory.SetCurrentDirectory(exeDir);
        }
        catch
        {
            // Do not crash if cwd cannot be switched; EnvironmentLocator still uses AppContext.BaseDirectory.
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            if (Interlocked.CompareExchange(ref _showingErrorDialog, 1, 0) != 0)
                return;

            try
            {
                var detail = FormatExceptionChain(args.Exception);
                MessageBox.Show(
                    $"Beklenmeyen bir hata oluştu:\n\n{detail}",
                    "DEX4U",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            finally
            {
                Interlocked.Exchange(ref _showingErrorDialog, 0);
            }
        };

        base.OnStartup(e);
    }

    private static string FormatExceptionChain(Exception ex)
    {
        var messages = new List<string>();
        Exception? current = ex;
        var depth = 0;
        while (current is not null && depth < 5)
        {
            messages.Add(current.Message);
            current = current.InnerException;
            depth++;
        }
        return string.Join("\n→ ", messages);
    }
}
