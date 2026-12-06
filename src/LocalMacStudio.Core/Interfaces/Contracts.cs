using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Core.Interfaces;

public sealed record PowerShellExecutionResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut);

public sealed record BackendExecutionOutcome(
    bool Succeeded,
    string MethodUsed,
    string? ErrorMessage = null,
    bool TimedOut = false);

public interface IPowerShellRunner
{
    Task<PowerShellExecutionResult> RunScriptAsync(
        string script,
        IReadOnlyDictionary<string, string>? environmentParameters = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default);
}

public interface IPrivilegeService
{
    bool IsAdministrator();
    Task<string> GetPowerShellExecutionPolicyAsync(CancellationToken cancellationToken = default);
}

public interface INetworkAdapterProvider
{
    Task<IReadOnlyList<NetworkAdapterInfo>> GetAdaptersAsync(bool includeAllProperties = true, CancellationToken cancellationToken = default);
    Task<NetworkAdapterInfo?> GetAdapterByGuidAsync(string adapterGuid, bool includeAllProperties = true, CancellationToken cancellationToken = default);
    Task<ConnectivitySafetyReport> AssessConnectivitySafetyAsync(NetworkAdapterInfo adapter, CancellationToken cancellationToken = default);
}

public interface IMacExecutionBackend
{
    Task<BackendExecutionOutcome> ApplyMacAddressAsync(
        NetworkAdapterInfo adapter,
        MacAddressValue targetMac,
        CancellationToken cancellationToken = default);

    Task<BackendExecutionOutcome> RestoreFactoryMacAsync(
        NetworkAdapterInfo adapter,
        CancellationToken cancellationToken = default);

    Task<BackendExecutionOutcome> RestartAdapterAsync(
        NetworkAdapterInfo adapter,
        CancellationToken cancellationToken = default);
}

public interface IHistoryRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<long> AddAsync(MacHistoryEntry entry, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MacHistoryEntry>> QueryAsync(
        string? searchText = null,
        string? adapterGuid = null,
        CancellationToken cancellationToken = default);
    Task<MacHistoryEntry?> GetLatestAsync(CancellationToken cancellationToken = default);
    Task DeleteByIdAsync(long id, CancellationToken cancellationToken = default);
    Task ClearAllAsync(CancellationToken cancellationToken = default);
}

public interface ISnapshotRepository
{
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task SaveSnapshotAsync(AdapterSnapshot snapshot, CancellationToken cancellationToken = default);
    Task<AdapterSnapshot?> GetLatestSnapshotAsync(string adapterGuid, CancellationToken cancellationToken = default);
    Task DeleteSnapshotAsync(string adapterGuid, CancellationToken cancellationToken = default);
}

public interface ISettingsService
{
    AppSettings Load();
    void Save(AppSettings settings);
}

public interface IAppLogger
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? exception = null);
    string LogDirectory { get; }
}
