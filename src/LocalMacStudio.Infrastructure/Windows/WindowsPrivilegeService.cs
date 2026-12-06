using System.Security.Principal;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Infrastructure.PowerShell;

namespace LocalMacStudio.Infrastructure.Windows;

public sealed class WindowsPrivilegeService : IPrivilegeService
{
    private readonly IPowerShellRunner _powerShellRunner;

    public WindowsPrivilegeService(IPowerShellRunner powerShellRunner)
    {
        _powerShellRunner = powerShellRunner;
    }

    public bool IsAdministrator()
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public async Task<string> GetPowerShellExecutionPolicyAsync(CancellationToken cancellationToken = default)
    {
        PowerShellExecutionResult result = await _powerShellRunner
            .RunScriptAsync(NetAdapterScripts.GetExecutionPolicyScript, timeout: TimeSpan.FromSeconds(10), cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (result.TimedOut || result.ExitCode != 0 || string.IsNullOrWhiteSpace(result.StandardOutput))
        {
            return "Unknown";
        }

        return result.StandardOutput.Trim();
    }
}
