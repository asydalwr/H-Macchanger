using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;
using LocalMacStudio.Infrastructure.Persistence;
using LocalMacStudio.Infrastructure.PowerShell;
using LocalMacStudio.Infrastructure.Windows;

namespace LocalMacStudio.Tests;

public sealed class InfrastructureAndSqliteTests
{
    [TestFact]
    public async Task ProcessPowerShellRunner_Handles_Timeout_And_ParamPassing()
    {
        var runner = new ProcessPowerShellRunner(new FakeLogger());

        PowerShellExecutionResult ok = await runner.RunScriptAsync(
            "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; Write-Output $env:LOCALMAC_TEST_VAL",
            new Dictionary<string, string> { ["LOCALMAC_TEST_VAL"] = "SafeValue-123" },
            TimeSpan.FromSeconds(10));

        Assert.Equal(0, ok.ExitCode);
        Assert.False(ok.TimedOut);
        Assert.Equal("SafeValue-123", ok.StandardOutput);

        PowerShellExecutionResult timedOut = await runner.RunScriptAsync(
            "Start-Sleep -Seconds 10",
            timeout: TimeSpan.FromMilliseconds(500));

        Assert.True(timedOut.TimedOut);
    }

    [TestFact]
    public async Task SqliteRepositories_Persist_Query_Filter_Delete_And_Export()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "LocalMacStudioTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        string dbPath = Path.Combine(tempDir, "test.db");

        try
        {
            var init = new SqliteDatabaseInitializer(dbPath);
            var historyRepo = new SqliteHistoryRepository(init);
            var snapshotRepo = new SqliteSnapshotRepository(init);

            await init.InitializeAsync();

            var snap = new AdapterSnapshot
            {
                AdapterGuid = "{2961D9A8-92CF-4832-9CD5-85D244473874}",
                CapturedAtUtc = DateTimeOffset.UtcNow,
                AdapterName = "Ethernet",
                AdapterDescription = "Intel I219-LM",
                PreviousMac = "8C-16-45-42-8F-21",
                PermanentMac = "8C-16-45-42-8F-21",
                AdvancedPropertyKeyword = "NetworkAddress",
                HadCustomMacBeforeTool = false
            };

            await snapshotRepo.SaveSnapshotAsync(snap);
            AdapterSnapshot? loadedSnap = await snapshotRepo.GetLatestSnapshotAsync("{2961D9A8-92CF-4832-9CD5-85D244473874}");
            Assert.NotNull(loadedSnap);
            Assert.Equal("8C-16-45-42-8F-21", loadedSnap!.PreviousMac);

            long id1 = await historyRepo.AddAsync(new MacHistoryEntry
            {
                TimestampUtc = DateTimeOffset.UtcNow,
                AdapterName = "Ethernet",
                AdapterGuid = "{2961D9A8-92CF-4832-9CD5-85D244473874}",
                AdapterDescription = "Intel I219-LM",
                PreviousMac = "8C-16-45-42-8F-21",
                RequestedMac = "02-AA-BB-CC-DD-EE",
                VerifiedMac = "02-AA-BB-CC-DD-EE",
                OperationType = MacChangeMode.Custom,
                ExecutionMethod = "Set-NetAdapter",
                ResultStatus = MacOperationResultStatus.Success,
                NetworkStateAfter = "Up (IPv4: 192.168.1.50)"
            });

            long id2 = await historyRepo.AddAsync(new MacHistoryEntry
            {
                TimestampUtc = DateTimeOffset.UtcNow,
                AdapterName = "شبكة Wi-Fi",
                AdapterGuid = "{063420AC-2D06-45C9-9FB5-408672CDFFC5}",
                AdapterDescription = "Intel AC 8265",
                PreviousMac = "02-11-22-33-44-55",
                RequestedMac = "06-11-22-33-44-55",
                VerifiedMac = "02-11-22-33-44-55",
                OperationType = MacChangeMode.GenerateRandom,
                ExecutionMethod = "Set-NetAdapter",
                ResultStatus = MacOperationResultStatus.Failed,
                ErrorDetails = "Driver denied change",
                NetworkStateAfter = "Up"
            });

            IReadOnlyList<MacHistoryEntry> all = await historyRepo.QueryAsync();
            Assert.Equal(2, all.Count);

            IReadOnlyList<MacHistoryEntry> filtered = await historyRepo.QueryAsync(searchText: "02-AA-BB");
            Assert.Equal(1, filtered.Count);
            Assert.Equal(id1, filtered[0].Id);

            string csv = HistoryExportService.ExportToCsv(all);
            string json = HistoryExportService.ExportToJson(all);
            Assert.Contains("02-AA-BB-CC-DD-EE", csv);
            Assert.Contains("شبكة Wi-Fi", json);

            await historyRepo.DeleteByIdAsync(id2);
            IReadOnlyList<MacHistoryEntry> afterDel = await historyRepo.QueryAsync();
            Assert.Equal(1, afterDel.Count);

            await historyRepo.ClearAllAsync();
            Assert.Equal(0, (await historyRepo.QueryAsync()).Count);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    [TestFact]
    public async Task ConnectivitySafety_Detects_Gateway_PrimaryRoute_And_ReadOnly_LiveDiscovery()
    {
        var runner = new ProcessPowerShellRunner(new FakeLogger());
        var provider = new WindowsNetworkAdapterProvider(runner, new FakeLogger());

        // Read-only live discovery against the host Windows machine (never modifies any adapter!)
        IReadOnlyList<NetworkAdapterInfo> liveAdapters = await provider.GetAdaptersAsync(includeAllProperties: true);
        Assert.True(liveAdapters.Count > 0, "Expected at least one network adapter on Windows host.");

        NetworkAdapterInfo primary = liveAdapters.FirstOrDefault(a => a.HasDefaultGateway) ?? liveAdapters[0];
        ConnectivitySafetyReport safety = await provider.AssessConnectivitySafetyAsync(primary);
        Assert.True(safety.Warnings.Count > 0);
    }
}
