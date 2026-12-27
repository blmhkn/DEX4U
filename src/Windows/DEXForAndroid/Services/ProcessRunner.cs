using System.Diagnostics;
using System.Text;

namespace DEXForAndroid.Services;

public sealed record ProcessRunResult(int ExitCode, string StandardOutput, string StandardError, bool TimedOut, string? ExceptionMessage = null)
{
    public bool Succeeded => !TimedOut && ExceptionMessage is null && ExitCode == 0;
    public string CombinedOutput => string.IsNullOrWhiteSpace(StandardError)
        ? StandardOutput.Trim()
        : string.IsNullOrWhiteSpace(StandardOutput)
            ? StandardError.Trim()
            : $"{StandardOutput.Trim()}{Environment.NewLine}{StandardError.Trim()}";
}

public static class ProcessRunner
{
    public static async Task<ProcessRunResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string? workingDirectory = null,
        int timeoutMs = 8000,
        CancellationToken cancellationToken = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (!string.IsNullOrWhiteSpace(workingDirectory))
            psi.WorkingDirectory = workingDirectory;

        foreach (var arg in arguments)
            psi.ArgumentList.Add(arg);

        try
        {
            using var process = new Process { StartInfo = psi };
            var stdout = new StringBuilder();
            var stderr = new StringBuilder();

            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    stdout.AppendLine(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                    stderr.AppendLine(e.Data);
            };

            if (!process.Start())
                return new ProcessRunResult(-1, string.Empty, string.Empty, false, "Süreç başlatılamadı.");

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeoutMs);

            try
            {
                await process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                // Ensure async output buffers flush completely
                process.WaitForExit();
                return new ProcessRunResult(process.ExitCode, stdout.ToString(), stderr.ToString(), false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!process.HasExited)
                        process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // Best-effort cleanup on timeout/cancel.
                }

                return new ProcessRunResult(-1, stdout.ToString(), stderr.ToString(), true,
                    cancellationToken.IsCancellationRequested ? "İşlem iptal edildi." : $"İşlem zaman aşımına uğradı ({timeoutMs} ms).");
            }
        }
        catch (Exception ex)
        {
            return new ProcessRunResult(-1, string.Empty, string.Empty, false, ex.Message);
        }
    }
}
