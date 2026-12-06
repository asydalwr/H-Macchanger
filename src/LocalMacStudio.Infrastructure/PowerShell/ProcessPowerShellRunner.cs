using System.Diagnostics;
using System.Text;
using LocalMacStudio.Core.Interfaces;

namespace LocalMacStudio.Infrastructure.PowerShell;

public sealed class ProcessPowerShellRunner : IPowerShellRunner
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);
    private readonly IAppLogger _logger;
    private readonly string _powerShellExecutablePath;

    public ProcessPowerShellRunner(IAppLogger logger, string? powerShellExecutablePath = null)
    {
        _logger = logger;
        _powerShellExecutablePath = string.IsNullOrWhiteSpace(powerShellExecutablePath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe")
            : powerShellExecutablePath;
    }

    public async Task<PowerShellExecutionResult> RunScriptAsync(
        string script,
        IReadOnlyDictionary<string, string>? environmentParameters = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        TimeSpan effectiveTimeout = timeout ?? DefaultTimeout;
        string encodedCommand = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

        var startInfo = new ProcessStartInfo
        {
            FileName = File.Exists(_powerShellExecutablePath) ? _powerShellExecutablePath : "powershell.exe",
            Arguments = $"-NoLogo -NoProfile -NonInteractive -EncodedCommand {encodedCommand}",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (environmentParameters is not null)
        {
            foreach (KeyValuePair<string, string> kvp in environmentParameters)
            {
                startInfo.Environment[kvp.Key] = kvp.Value;
            }
        }

        using var process = new Process { StartInfo = startInfo };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (stdout)
                {
                    stdout.AppendLine(e.Data);
                }
            }
        };

        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (stderr)
                {
                    stderr.AppendLine(e.Data);
                }
            }
        };

        if (!process.Start())
        {
            return new PowerShellExecutionResult(-1, string.Empty, "Failed to start powershell.exe process.", false);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = new CancellationTokenSource(effectiveTimeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
            // Allow async OutputDataReceived/ErrorDataReceived callbacks to flush remaining buffered lines.
            process.WaitForExit();
            return new PowerShellExecutionResult(
                process.ExitCode,
                stdout.ToString().Trim(),
                stderr.ToString().Trim(),
                TimedOut: false);
        }
        catch (OperationCanceledException) when (timeoutCts.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            TryKillProcessTree(process);
            _logger.Warn($"PowerShell execution timed out after {effectiveTimeout.TotalSeconds:F1}s.");
            return new PowerShellExecutionResult(
                -1,
                stdout.ToString().Trim(),
                $"PowerShell execution timed out after {effectiveTimeout.TotalSeconds:F0} seconds.",
                TimedOut: true);
        }
        catch (OperationCanceledException)
        {
            TryKillProcessTree(process);
            throw;
        }
    }

    private void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex)
        {
            _logger.Warn($"Failed to terminate timed-out PowerShell process cleanly: {ex.Message}");
        }
    }
}
