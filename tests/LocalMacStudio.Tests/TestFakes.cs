using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Tests;

internal sealed class FakeLogger : IAppLogger
{
    public List<string> Messages { get; } = [];
    public string LogDirectory => Path.GetTempPath();

    public void Info(string message) => Messages.Add($"[INFO] {message}");
    public void Warn(string message) => Messages.Add($"[WARN] {message}");
    public void Error(string message, Exception? exception = null) => Messages.Add($"[ERROR] {message} {exception?.Message}");
}

internal sealed class FakePrivilegeService : IPrivilegeService
{
    public bool IsAdmin { get; set; } = true;
    public string Policy { get; set; } = "RemoteSigned";

    public bool IsAdministrator() => IsAdmin;
    public Task<string> GetPowerShellExecutionPolicyAsync(CancellationToken cancellationToken = default) => Task.FromResult(Policy);
}

internal sealed class FakeNetworkAdapterProvider : INetworkAdapterProvider
{
    public Dictionary<string, NetworkAdapterInfo> AdaptersByGuid { get; } = new(StringComparer.OrdinalIgnoreCase);
    public ConnectivitySafetyReport NextSafetyReport { get; set; } = new();

    public Task<IReadOnlyList<NetworkAdapterInfo>> GetAdaptersAsync(bool includeAllProperties = true, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<NetworkAdapterInfo>>(AdaptersByGuid.Values.ToList());

    public Task<NetworkAdapterInfo?> GetAdapterByGuidAsync(string adapterGuid, bool includeAllProperties = true, CancellationToken cancellationToken = default)
    {
        AdaptersByGuid.TryGetValue(adapterGuid, out NetworkAdapterInfo? adapter);
        return Task.FromResult(adapter);
    }

    public Task<ConnectivitySafetyReport> AssessConnectivitySafetyAsync(NetworkAdapterInfo adapter, CancellationToken cancellationToken = default) =>
        Task.FromResult(NextSafetyReport);
}

internal sealed class FakeMacExecutionBackend : IMacExecutionBackend
{
    private readonly FakeNetworkAdapterProvider _provider;

    public FakeMacExecutionBackend(FakeNetworkAdapterProvider provider)
    {
        _provider = provider;
    }

    public int ApplyCallCount { get; private set; }
    public int RestoreFactoryCallCount { get; private set; }
    public bool ShouldFailApply { get; set; }
    public bool ShouldTimeoutApply { get; set; }
    public bool SilentIgnoreChange { get; set; }
    public bool DisconnectOnApply { get; set; }
    public string? ErrorMessageToReturn { get; set; } = "Access denied by driver";

    public Task<BackendExecutionOutcome> ApplyMacAddressAsync(
        NetworkAdapterInfo adapter,
        MacAddressValue targetMac,
        CancellationToken cancellationToken = default)
    {
        ApplyCallCount++;

        if (ShouldTimeoutApply)
        {
            return Task.FromResult(new BackendExecutionOutcome(false, "Set-NetAdapter", "Timed out", TimedOut: true));
        }

        if (ShouldFailApply)
        {
            return Task.FromResult(new BackendExecutionOutcome(false, "Set-NetAdapter", ErrorMessageToReturn));
        }

        if (!SilentIgnoreChange && _provider.AdaptersByGuid.TryGetValue(adapter.InterfaceGuid, out NetworkAdapterInfo? current))
        {
            _provider.AdaptersByGuid[adapter.InterfaceGuid] = current with
            {
                CurrentMac = targetMac,
                CurrentMacRaw = targetMac.ToDashString(),
                Status = DisconnectOnApply ? "Disconnected" : current.Status,
                IsConnected = !DisconnectOnApply && current.IsConnected
            };
        }

        return Task.FromResult(new BackendExecutionOutcome(true, "Set-NetAdapter"));
    }

    public Task<BackendExecutionOutcome> RestoreFactoryMacAsync(
        NetworkAdapterInfo adapter,
        CancellationToken cancellationToken = default)
    {
        RestoreFactoryCallCount++;
        if (ShouldFailApply)
        {
            return Task.FromResult(new BackendExecutionOutcome(false, "Reset-NetAdapterAdvancedProperty", ErrorMessageToReturn));
        }

        if (!SilentIgnoreChange &&
            adapter.PermanentMac.HasValue &&
            _provider.AdaptersByGuid.TryGetValue(adapter.InterfaceGuid, out NetworkAdapterInfo? current))
        {
            _provider.AdaptersByGuid[adapter.InterfaceGuid] = current with
            {
                CurrentMac = adapter.PermanentMac.Value,
                CurrentMacRaw = adapter.PermanentMac.Value.ToDashString()
            };
        }

        return Task.FromResult(new BackendExecutionOutcome(true, "Reset-NetAdapterAdvancedProperty + Restart-NetAdapter"));
    }

    public Task<BackendExecutionOutcome> RestartAdapterAsync(NetworkAdapterInfo adapter, CancellationToken cancellationToken = default) =>
        Task.FromResult(new BackendExecutionOutcome(true, "Restart-NetAdapter"));
}

internal sealed class InMemoryHistoryRepository : IHistoryRepository
{
    private long _nextId = 1;
    public List<MacHistoryEntry> Entries { get; } = [];

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<long> AddAsync(MacHistoryEntry entry, CancellationToken cancellationToken = default)
    {
        var saved = entry with { Id = _nextId++ };
        Entries.Insert(0, saved);
        return Task.FromResult(saved.Id);
    }

    public Task<IReadOnlyList<MacHistoryEntry>> QueryAsync(string? searchText = null, string? adapterGuid = null, CancellationToken cancellationToken = default)
    {
        IEnumerable<MacHistoryEntry> q = Entries;
        if (!string.IsNullOrWhiteSpace(adapterGuid))
        {
            q = q.Where(e => string.Equals(e.AdapterGuid, adapterGuid, StringComparison.OrdinalIgnoreCase));
        }
        if (!string.IsNullOrWhiteSpace(searchText))
        {
            q = q.Where(e => e.AdapterName.Contains(searchText, StringComparison.OrdinalIgnoreCase));
        }
        return Task.FromResult<IReadOnlyList<MacHistoryEntry>>(q.ToList());
    }

    public Task<MacHistoryEntry?> GetLatestAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Entries.FirstOrDefault());

    public Task DeleteByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        Entries.RemoveAll(e => e.Id == id);
        return Task.CompletedTask;
    }

    public Task ClearAllAsync(CancellationToken cancellationToken = default)
    {
        Entries.Clear();
        return Task.CompletedTask;
    }
}

internal sealed class InMemorySnapshotRepository : ISnapshotRepository
{
    public Dictionary<string, AdapterSnapshot> Snapshots { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SaveSnapshotAsync(AdapterSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        Snapshots[snapshot.AdapterGuid] = snapshot;
        return Task.CompletedTask;
    }

    public Task<AdapterSnapshot?> GetLatestSnapshotAsync(string adapterGuid, CancellationToken cancellationToken = default)
    {
        Snapshots.TryGetValue(adapterGuid, out AdapterSnapshot? snap);
        return Task.FromResult(snap);
    }

    public Task DeleteSnapshotAsync(string adapterGuid, CancellationToken cancellationToken = default)
    {
        Snapshots.Remove(adapterGuid);
        return Task.CompletedTask;
    }
}

internal sealed class StubPowerShellRunner : IPowerShellRunner
{
    private readonly Func<string, IReadOnlyDictionary<string, string>?, PowerShellExecutionResult> _handler;

    public StubPowerShellRunner(Func<string, IReadOnlyDictionary<string, string>?, PowerShellExecutionResult> handler)
    {
        _handler = handler;
    }

    public Task<PowerShellExecutionResult> RunScriptAsync(
        string script,
        IReadOnlyDictionary<string, string>? environmentParameters = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(_handler(script, environmentParameters));
}
