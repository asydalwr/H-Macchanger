using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;
using LocalMacStudio.Infrastructure.PowerShell;

namespace LocalMacStudio.Infrastructure.Windows;

public sealed class WindowsMacExecutionBackend : IMacExecutionBackend
{
    private readonly IPowerShellRunner _powerShellRunner;
    private readonly IAppLogger _logger;
    private readonly TimeSpan _timeout;

    public WindowsMacExecutionBackend(
        IPowerShellRunner powerShellRunner,
        IAppLogger logger,
        TimeSpan? timeout = null)
    {
        _powerShellRunner = powerShellRunner;
        _logger = logger;
        _timeout = timeout ?? TimeSpan.FromSeconds(25);
    }

    public async Task<BackendExecutionOutcome> ApplyMacAddressAsync(
        NetworkAdapterInfo adapter,
        MacAddressValue targetMac,
        CancellationToken cancellationToken = default)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LOCALMAC_ADAPTER_GUID"] = adapter.InterfaceGuid.ToUpperInvariant(),
            ["LOCALMAC_MAC_ADDRESS"] = targetMac.ToDashString()
        };

        PowerShellExecutionResult primary = await _powerShellRunner
            .RunScriptAsync(NetAdapterScripts.ApplyMacViaSetNetAdapterScript, env, _timeout, cancellationToken)
            .ConfigureAwait(false);

        if (primary.TimedOut)
        {
            return new BackendExecutionOutcome(false, "Set-NetAdapter", primary.StandardError, TimedOut: true);
        }

        if (primary.ExitCode == 0)
        {
            return new BackendExecutionOutcome(true, "Set-NetAdapter");
        }

        _logger.Warn($"Set-NetAdapter failed on '{adapter.CleanName}': {primary.StandardError}");

        // Documented fallback: ONLY if the driver exposes a known non-NetworkAddress keyword
        // (such as "MAC" on certain drivers) via Get-NetAdapterAdvancedProperty.
        string? keyword = adapter.Capability.MatchedPropertyKeyword;
        if (!string.IsNullOrWhiteSpace(keyword) &&
            !string.Equals(keyword, "NetworkAddress", StringComparison.OrdinalIgnoreCase))
        {
            var advEnv = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["LOCALMAC_ADAPTER_GUID"] = adapter.InterfaceGuid.ToUpperInvariant(),
                ["LOCALMAC_PROP_KEYWORD"] = keyword,
                ["LOCALMAC_MAC_BARE"] = targetMac.ToBareHex()
            };

            PowerShellExecutionResult fallback = await _powerShellRunner
                .RunScriptAsync(NetAdapterScripts.ApplyMacViaAdvancedPropertyScript, advEnv, _timeout, cancellationToken)
                .ConfigureAwait(false);

            if (fallback.TimedOut)
            {
                return new BackendExecutionOutcome(false, $"Set-NetAdapterAdvancedProperty ({keyword})", fallback.StandardError, TimedOut: true);
            }

            if (fallback.ExitCode == 0)
            {
                return new BackendExecutionOutcome(true, $"Set-NetAdapterAdvancedProperty ({keyword}) + Restart-NetAdapter");
            }

            string combinedErr = $"Set-NetAdapter: {primary.StandardError} | AdvancedProperty ({keyword}): {fallback.StandardError}";
            return new BackendExecutionOutcome(false, $"Set-NetAdapter -> Set-NetAdapterAdvancedProperty ({keyword})", combinedErr);
        }

        return new BackendExecutionOutcome(false, "Set-NetAdapter", primary.StandardError);
    }

    public async Task<BackendExecutionOutcome> RestoreFactoryMacAsync(
        NetworkAdapterInfo adapter,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(adapter.Capability.MatchedPropertyDisplayName))
        {
            return new BackendExecutionOutcome(
                false,
                "Reset-NetAdapterAdvancedProperty",
                "Driver does not expose a DisplayName for Reset-NetAdapterAdvancedProperty.");
        }

        var env = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LOCALMAC_ADAPTER_GUID"] = adapter.InterfaceGuid.ToUpperInvariant(),
            ["LOCALMAC_PROP_DISPLAYNAME"] = adapter.Capability.MatchedPropertyDisplayName
        };

        PowerShellExecutionResult result = await _powerShellRunner
            .RunScriptAsync(NetAdapterScripts.RestoreFactoryViaResetAdvancedPropertyScript, env, _timeout, cancellationToken)
            .ConfigureAwait(false);

        if (result.TimedOut)
        {
            return new BackendExecutionOutcome(false, "Reset-NetAdapterAdvancedProperty", result.StandardError, TimedOut: true);
        }

        if (result.ExitCode == 0)
        {
            return new BackendExecutionOutcome(true, "Reset-NetAdapterAdvancedProperty + Restart-NetAdapter");
        }

        return new BackendExecutionOutcome(false, "Reset-NetAdapterAdvancedProperty", result.StandardError);
    }

    public async Task<BackendExecutionOutcome> RestartAdapterAsync(
        NetworkAdapterInfo adapter,
        CancellationToken cancellationToken = default)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LOCALMAC_ADAPTER_GUID"] = adapter.InterfaceGuid.ToUpperInvariant()
        };

        PowerShellExecutionResult result = await _powerShellRunner
            .RunScriptAsync(NetAdapterScripts.RestartAdapterScript, env, _timeout, cancellationToken)
            .ConfigureAwait(false);

        if (result.TimedOut)
        {
            return new BackendExecutionOutcome(false, "Restart-NetAdapter", result.StandardError, TimedOut: true);
        }

        return result.ExitCode == 0
            ? new BackendExecutionOutcome(true, "Restart-NetAdapter")
            : new BackendExecutionOutcome(false, "Restart-NetAdapter", result.StandardError);
    }
}
