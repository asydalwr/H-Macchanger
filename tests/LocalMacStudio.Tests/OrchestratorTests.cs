using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;

namespace LocalMacStudio.Tests;

public sealed class OrchestratorTests
{
    private const string EthGuid = "{2961D9A8-92CF-4832-9CD5-85D244473874}";

    private static (FakeNetworkAdapterProvider Provider, FakeMacExecutionBackend Backend, FakePrivilegeService Priv, InMemoryHistoryRepository History, InMemorySnapshotRepository Snapshots, MacChangeOrchestrator Orchestrator) CreateHarness(
        MacSupportStatus supportStatus = MacSupportStatus.Supported,
        FactoryRestoreSupportStatus factoryStatus = FactoryRestoreSupportStatus.VerifiedDriverReset,
        bool isEligible = true)
    {
        var provider = new FakeNetworkAdapterProvider();
        var perm = new MacAddressValue(0x8C, 0x16, 0x45, 0x42, 0x8F, 0x21);
        var adapter = new NetworkAdapterInfo
        {
            InterfaceGuid = EthGuid,
            InterfaceIndex = 6,
            Name = "Ethernet",
            CleanName = "Ethernet",
            InterfaceDescription = "Intel I219-LM",
            Category = AdapterCategory.Ethernet,
            Status = "Up",
            IsConnected = true,
            HardwareInterface = true,
            IsEligibleForMacChange = isEligible,
            IneligibilityReason = isEligible ? null : "Excluded adapter",
            CurrentMac = perm,
            PermanentMac = perm,
            IPv4Addresses = ["192.168.1.50"],
            Capability = new AdapterCapabilityReport
            {
                Status = supportStatus,
                Mechanism = "Set-NetAdapter",
                MatchedPropertyKeyword = "NetworkAddress",
                MatchedPropertyDisplayName = "Locally Administered Address",
                FactoryRestoreStatus = factoryStatus,
                FactoryRestoreReason = factoryStatus == FactoryRestoreSupportStatus.VerifiedDriverReset
                    ? "Verified reset"
                    : "Factory restore unavailable",
                Summary = "Test capability"
            }
        };
        provider.AdaptersByGuid[EthGuid] = adapter;

        var backend = new FakeMacExecutionBackend(provider);
        var priv = new FakePrivilegeService { IsAdmin = true };
        var history = new InMemoryHistoryRepository();
        var snapshots = new InMemorySnapshotRepository();
        var orchestrator = new MacChangeOrchestrator(
            provider,
            backend,
            priv,
            history,
            snapshots,
            new FakeLogger(),
            TimeSpan.FromMilliseconds(10));

        return (provider, backend, priv, history, snapshots, orchestrator);
    }

    [TestFact]
    public async Task ChangeMac_Succeeds_SavesSnapshot_VerifiesMac_And_RecordsHistory()
    {
        var (_, backend, _, history, snapshots, orchestrator) = CreateHarness();

        MacOperationResult res = await orchestrator.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.Custom,
            RequestedMacInput = "02-AA-BB-CC-DD-EE",
            UserConfirmed = true,
            RestartWaitTimeoutSeconds = 2
        });

        Assert.Equal(MacOperationResultStatus.Success, res.Status);
        Assert.Equal("8C-16-45-42-8F-21", res.PreviousMac);
        Assert.Equal("02-AA-BB-CC-DD-EE", res.VerifiedMac);
        Assert.Equal(1, backend.ApplyCallCount);
        Assert.Equal(1, history.Entries.Count);
        Assert.Equal(MacOperationResultStatus.Success, history.Entries[0].ResultStatus);
        Assert.True(snapshots.Snapshots.ContainsKey(EthGuid));
        Assert.Equal("8C-16-45-42-8F-21", snapshots.Snapshots[EthGuid].PreviousMac);
    }

    [TestFact]
    public async Task RestorePrevious_Restores_Snapshot_And_Verifies()
    {
        var (_, _, _, history, _, orchestrator) = CreateHarness();

        await orchestrator.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.Custom,
            RequestedMacInput = "02-12-34-56-78-9A",
            UserConfirmed = true,
            RestartWaitTimeoutSeconds = 2
        });

        MacOperationResult restoreRes = await orchestrator.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.RestorePrevious,
            UserConfirmed = true,
            RestartWaitTimeoutSeconds = 2
        });

        Assert.Equal(MacOperationResultStatus.Success, restoreRes.Status);
        Assert.Equal("8C-16-45-42-8F-21", restoreRes.VerifiedMac);
        Assert.Equal(2, history.Entries.Count);
    }

    [TestFact]
    public async Task VerificationMismatch_Triggers_Rollback_And_NeverClaimsSuccess()
    {
        var (provider, backend, _, history, _, orchestrator) = CreateHarness();
        backend.SilentIgnoreChange = true;

        MacOperationResult res = await orchestrator.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.Custom,
            RequestedMacInput = "02-AA-BB-CC-DD-EE",
            UserConfirmed = true,
            AttemptRollbackOnFailure = true,
            RestartWaitTimeoutSeconds = 1
        });

        Assert.NotEqual(MacOperationResultStatus.Success, res.Status);
        Assert.True(res.RollbackAttempted);
        Assert.Equal("8C-16-45-42-8F-21", res.VerifiedMac);
        Assert.Equal(MacOperationResultStatus.RolledBackAfterFailure, res.Status);
        Assert.Equal(MacOperationResultStatus.RolledBackAfterFailure, history.Entries[0].ResultStatus);
    }

    [TestFact]
    public async Task DriverFailure_Records_Error_And_DoesNotModifyMac()
    {
        var (_, backend, _, history, _, orchestrator) = CreateHarness();
        backend.ShouldFailApply = true;
        backend.ErrorMessageToReturn = "Set-NetAdapter rejected value";

        MacOperationResult res = await orchestrator.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.GenerateRandom,
            UserConfirmed = true,
            RestartWaitTimeoutSeconds = 1
        });

        Assert.Equal(MacOperationResultStatus.Failed, res.Status);
        Assert.Contains("rejected", res.ErrorDetails);
        Assert.Equal("8C-16-45-42-8F-21", res.VerifiedMac);
        Assert.Equal(MacOperationResultStatus.Failed, history.Entries[0].ResultStatus);
    }

    [TestFact]
    public async Task UnsupportedAdapter_And_MissingAdmin_Are_Blocked_Safely()
    {
        var (_, backend1, _, _, _, orchUnsupported) = CreateHarness(supportStatus: MacSupportStatus.Unsupported);
        MacOperationResult unsup = await orchUnsupported.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.GenerateRandom,
            UserConfirmed = true
        });
        Assert.Equal(MacOperationResultStatus.UnsupportedAdapter, unsup.Status);
        Assert.Equal(0, backend1.ApplyCallCount);

        var (_, backend2, priv2, _, _, orchNoAdmin) = CreateHarness();
        priv2.IsAdmin = false;
        MacOperationResult noAdmin = await orchNoAdmin.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.GenerateRandom,
            UserConfirmed = true
        });
        Assert.Equal(MacOperationResultStatus.PrivilegeRequired, noAdmin.Status);
        Assert.Equal(0, backend2.ApplyCallCount);
    }

    [TestFact]
    public async Task NetworkDisconnectAfterApply_IsReported_Accurately()
    {
        var (_, backend, _, _, _, orchestrator) = CreateHarness();
        backend.DisconnectOnApply = true;

        MacOperationResult res = await orchestrator.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.Custom,
            RequestedMacInput = "06-22-33-44-55-66",
            UserConfirmed = true,
            RestartWaitTimeoutSeconds = 1
        });

        Assert.Equal(MacOperationResultStatus.Success, res.Status);
        Assert.Contains("Disconnected", res.NetworkStateAfter);
    }

    [TestFact]
    public async Task BackendTimeout_Returns_TimedOut_Status()
    {
        var (_, backend, _, history, _, orchestrator) = CreateHarness();
        backend.ShouldTimeoutApply = true;

        MacOperationResult res = await orchestrator.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.Custom,
            RequestedMacInput = "06-22-33-44-55-66",
            UserConfirmed = true,
            RestartWaitTimeoutSeconds = 1
        });

        Assert.Equal(MacOperationResultStatus.TimedOut, res.Status);
        Assert.Equal(MacOperationResultStatus.TimedOut, history.Entries[0].ResultStatus);
    }

    [TestFact]
    public async Task FactoryRestore_HonestWhenUnproven_And_WorksWhenVerified()
    {
        var (_, backendUnproven, _, _, _, orchUnproven) = CreateHarness(
            factoryStatus: FactoryRestoreSupportStatus.UnprovenPreexistingCustom);

        MacOperationResult unprovenRes = await orchUnproven.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.RestoreFactory,
            UserConfirmed = true
        });
        Assert.Equal(MacOperationResultStatus.UnsupportedAdapter, unprovenRes.Status);
        Assert.Equal(0, backendUnproven.RestoreFactoryCallCount);

        var (provider, backendVerified, _, _, _, orchVerified) = CreateHarness(
            factoryStatus: FactoryRestoreSupportStatus.VerifiedDriverReset);
        provider.AdaptersByGuid[EthGuid] = provider.AdaptersByGuid[EthGuid] with
        {
            CurrentMac = new MacAddressValue(0x02, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE)
        };

        MacOperationResult verifiedRes = await orchVerified.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.RestoreFactory,
            UserConfirmed = true,
            RestartWaitTimeoutSeconds = 2
        });
        Assert.Equal(MacOperationResultStatus.Success, verifiedRes.Status);
        Assert.Equal("8C-16-45-42-8F-21", verifiedRes.VerifiedMac);
        Assert.Equal(1, backendVerified.RestoreFactoryCallCount);
    }

    [TestFact]
    public async Task ViewInfoMode_DoesNotModifyAdapter_OrCallBackend()
    {
        var (_, backend, _, history, _, orchestrator) = CreateHarness();
        MacOperationResult res = await orchestrator.ExecuteAsync(new MacOperationRequest
        {
            AdapterGuid = EthGuid,
            Mode = MacChangeMode.ViewInfo,
            UserConfirmed = false
        });

        Assert.Equal(MacOperationResultStatus.Success, res.Status);
        Assert.Equal("ReadOnly", res.ExecutionMethod);
        Assert.Equal(0, backend.ApplyCallCount);
        Assert.Equal(0, history.Entries.Count);
    }
}
