using System.Net.NetworkInformation;
using System.Text.Json;
using LocalMacStudio.Core.Interfaces;
using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;
using LocalMacStudio.Infrastructure.PowerShell;

namespace LocalMacStudio.Infrastructure.Windows;

public sealed class WindowsNetworkAdapterProvider : INetworkAdapterProvider
{
    private readonly IPowerShellRunner _powerShellRunner;
    private readonly IAppLogger _logger;
    private readonly TimeSpan _queryTimeout;

    public WindowsNetworkAdapterProvider(
        IPowerShellRunner powerShellRunner,
        IAppLogger logger,
        TimeSpan? queryTimeout = null)
    {
        _powerShellRunner = powerShellRunner;
        _logger = logger;
        _queryTimeout = queryTimeout ?? TimeSpan.FromSeconds(20);
    }

    public async Task<IReadOnlyList<NetworkAdapterInfo>> GetAdaptersAsync(
        bool includeAllProperties = true,
        CancellationToken cancellationToken = default)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LOCALMAC_INCLUDE_ALL_PROPS"] = includeAllProperties ? "1" : "0"
        };

        PowerShellExecutionResult psResult = await _powerShellRunner
            .RunScriptAsync(NetAdapterScripts.DiscoverAdaptersScript, env, _queryTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (psResult.TimedOut || psResult.ExitCode != 0 || string.IsNullOrWhiteSpace(psResult.StandardOutput))
        {
            _logger.Warn($"NetAdapter discovery failed (Exit={psResult.ExitCode}, TimedOut={psResult.TimedOut}): {psResult.StandardError}");
            return [];
        }

        Dictionary<string, NetworkInterface> dotnetNics = QueryNetworkInterfacesSafe();

        var adapters = new List<NetworkAdapterInfo>();
        using JsonDocument doc = JsonDocument.Parse(psResult.StandardOutput);
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in doc.RootElement.EnumerateArray())
            {
                adapters.Add(MapAdapter(item, includeAllProperties, dotnetNics));
            }
        }
        else if (doc.RootElement.ValueKind == JsonValueKind.Object)
        {
            adapters.Add(MapAdapter(doc.RootElement, includeAllProperties, dotnetNics));
        }

        return adapters
            .OrderByDescending(a => a.IsEligibleForMacChange)
            .ThenByDescending(a => a.IsConnected)
            .ThenBy(a => a.CleanName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public async Task<NetworkAdapterInfo?> GetAdapterByGuidAsync(
        string adapterGuid,
        bool includeAllProperties = true,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(adapterGuid))
        {
            return null;
        }

        var env = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["LOCALMAC_ADAPTER_GUID"] = adapterGuid.Trim().ToUpperInvariant(),
            ["LOCALMAC_INCLUDE_ALL_PROPS"] = includeAllProperties ? "1" : "0"
        };

        PowerShellExecutionResult psResult = await _powerShellRunner
            .RunScriptAsync(NetAdapterScripts.GetSingleAdapterScript, env, _queryTimeout, cancellationToken)
            .ConfigureAwait(false);

        if (psResult.TimedOut || psResult.ExitCode != 0 || string.IsNullOrWhiteSpace(psResult.StandardOutput))
        {
            _logger.Warn($"Single adapter query failed for {adapterGuid}: {psResult.StandardError}");
            return null;
        }

        if (string.Equals(psResult.StandardOutput.Trim(), "null", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        Dictionary<string, NetworkInterface> dotnetNics = QueryNetworkInterfacesSafe();

        using JsonDocument doc = JsonDocument.Parse(psResult.StandardOutput);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return MapAdapter(doc.RootElement, includeAllProperties, dotnetNics);
    }

    public Task<ConnectivitySafetyReport> AssessConnectivitySafetyAsync(
        NetworkAdapterInfo adapter,
        CancellationToken cancellationToken = default)
    {
        var warnings = new List<string>();

        if (adapter.IsConnected)
        {
            warnings.Add("Changing the MAC address will temporarily reset this adapter and drop active network connections.");
        }

        if (adapter.HasDefaultGateway)
        {
            warnings.Add("This adapter currently provides a Default Gateway. Changing its MAC may interrupt LAN/Internet routing and DHCP lease renewal.");
        }

        if (adapter.IsPrimaryRoute)
        {
            warnings.Add("This adapter is currently the system's primary default network route.");
        }

        bool rdpActiveOnAdapter = false;
        string? rdpDetails = null;

        try
        {
            TcpConnectionInformation[] activeTcp = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections();
            var rdpConnections = activeTcp
                .Where(c => c.State == TcpState.Established && c.LocalEndPoint.Port == 3389)
                .ToList();

            if (rdpConnections.Count > 0)
            {
                var adapterIps = new HashSet<string>(adapter.IPv4Addresses.Concat(adapter.IPv6Addresses), StringComparer.OrdinalIgnoreCase);
                TcpConnectionInformation? matchingRdp = rdpConnections.FirstOrDefault(c =>
                    adapterIps.Contains(c.LocalEndPoint.Address.ToString()));

                if (matchingRdp is not null)
                {
                    rdpActiveOnAdapter = true;
                    rdpDetails = $"Active RDP connection from {matchingRdp.RemoteEndPoint} to local IP {matchingRdp.LocalEndPoint.Address}.";
                    warnings.Add($"CRITICAL WARNING: {rdpDetails} Modifying this adapter's MAC will likely disconnect your Remote Desktop session!");
                }
                else if (adapter.IsPrimaryRoute)
                {
                    rdpActiveOnAdapter = true;
                    rdpDetails = $"Active RDP session detected ({rdpConnections[0].RemoteEndPoint}) while this adapter is the primary route.";
                    warnings.Add($"WARNING: {rdpDetails}");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warn($"Could not inspect active TCP connections for RDP check: {ex.Message}");
        }

        warnings.Add("Note: Changing a MAC address does not guarantee obtaining a new IP address from DHCP and does not guarantee uninterrupted connectivity.");

        return Task.FromResult(new ConnectivitySafetyReport
        {
            IsConnected = adapter.IsConnected,
            HasDefaultGateway = adapter.HasDefaultGateway,
            IsPrimaryRoute = adapter.IsPrimaryRoute,
            ActiveRdpSessionDetected = rdpActiveOnAdapter,
            RdpDetails = rdpDetails,
            Warnings = warnings
        });
    }

    private static NetworkAdapterInfo MapAdapter(
        JsonElement item,
        bool allPropertiesQueried,
        Dictionary<string, NetworkInterface> dotnetNics)
    {
        string guid = ReadString(item, "InterfaceGuid").ToUpperInvariant();
        int ifIndex = ReadInt(item, "InterfaceIndex");
        string rawName = ReadString(item, "Name");
        string cleanName = AdapterClassifier.StripBidiMarks(rawName);
        string desc = ReadString(item, "InterfaceDescription");
        string driverProvider = ReadString(item, "DriverProvider");
        string driverVersion = ReadString(item, "DriverVersion");
        string pnpId = ReadString(item, "PnPDeviceID");
        string mediaType = ReadString(item, "MediaType");
        string physicalMediaType = ReadString(item, "PhysicalMediaType");
        int ndisMedium = ReadInt(item, "NdisPhysicalMedium");
        string status = ReadString(item, "Status");
        string currentMacRaw = ReadString(item, "MacAddress");
        string permanentMacRaw = ReadString(item, "PermanentAddress");
        bool hardwareInterface = ReadBool(item, "HardwareInterface");
        bool isVirtual = ReadBool(item, "Virtual");
        bool connectorPresent = ReadBool(item, "ConnectorPresent");
        bool isPrimaryRoute = ReadBool(item, "IsPrimaryRoute");

        IReadOnlyList<string> ipv4 = ReadStringList(item, "IPv4Addresses");
        IReadOnlyList<string> ipv6 = ReadStringList(item, "IPv6Addresses");
        IReadOnlyList<string> gw4 = ReadStringList(item, "IPv4Gateways");
        IReadOnlyList<string> gw6 = ReadStringList(item, "IPv6Gateways");

        string manufacturer = string.IsNullOrWhiteSpace(driverProvider) ? "Unknown" : driverProvider;

        // Cross-check CurrentMac with NetworkInterface if Get-NetAdapter returned empty,
        // NEVER substituting PermanentAddress!
        MacAddressValue? currentMac = MacAddressValidator.TryParseAny(currentMacRaw, out MacAddressValue parsedCurrent)
            ? parsedCurrent
            : null;

        if (!currentMac.HasValue && dotnetNics.TryGetValue(guid, out NetworkInterface? nic))
        {
            byte[] physBytes = nic.GetPhysicalAddress().GetAddressBytes();
            if (physBytes.Length == 6)
            {
                currentMac = new MacAddressValue(physBytes);
                currentMacRaw = currentMac.Value.ToDashString();
            }
        }

        // PermanentMac is ONLY populated when OS explicitly reports a valid non-zero PermanentAddress.
        MacAddressValue? permanentMac = MacAddressValidator.TryParseAny(permanentMacRaw, out MacAddressValue parsedPerm) && !parsedPerm.IsAllZeros
            ? parsedPerm
            : null;

        var (category, isEligible, ineligibilityReason) = AdapterClassifier.Classify(
            rawName,
            desc,
            mediaType,
            physicalMediaType,
            ndisMedium,
            hardwareInterface,
            isVirtual,
            pnpId,
            manufacturer,
            status,
            currentMac);

        IReadOnlyList<AdapterAdvancedProperty> advProps = ReadAdvancedProperties(item);

        var preliminary = new NetworkAdapterInfo
        {
            InterfaceGuid = guid,
            InterfaceIndex = ifIndex,
            Name = rawName,
            CleanName = cleanName,
            InterfaceDescription = desc,
            Manufacturer = manufacturer,
            DriverVersion = driverVersion,
            PnPDeviceId = pnpId,
            Category = category,
            MediaType = mediaType,
            PhysicalMediaType = physicalMediaType,
            NdisPhysicalMedium = ndisMedium,
            Status = status,
            IsConnected = string.Equals(status, "Up", StringComparison.OrdinalIgnoreCase),
            HardwareInterface = hardwareInterface,
            Virtual = isVirtual,
            ConnectorPresent = connectorPresent,
            CurrentMac = currentMac,
            CurrentMacRaw = string.IsNullOrWhiteSpace(currentMacRaw) ? null : currentMacRaw,
            PermanentMac = permanentMac,
            PermanentMacRaw = string.IsNullOrWhiteSpace(permanentMacRaw) ? null : permanentMacRaw,
            IPv4Addresses = ipv4,
            IPv6Addresses = ipv6,
            IPv4Gateways = gw4,
            IPv6Gateways = gw6,
            HasDefaultGateway = gw4.Count > 0 || gw6.Count > 0,
            IsPrimaryRoute = isPrimaryRoute,
            IsEligibleForMacChange = isEligible,
            IneligibilityReason = ineligibilityReason,
            AdvancedProperties = advProps
        };

        AdapterCapabilityReport capability = AdapterCapabilityAnalyzer.Analyze(preliminary, advProps, allPropertiesQueried);
        return preliminary with { Capability = capability };
    }

    private static Dictionary<string, NetworkInterface> QueryNetworkInterfacesSafe()
    {
        var map = new Dictionary<string, NetworkInterface>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (!string.IsNullOrWhiteSpace(nic.Id))
                {
                    map[nic.Id.Trim().ToUpperInvariant()] = nic;
                }
            }
        }
        catch
        {
            // Ignore fallback enumeration failures.
        }
        return map;
    }

    private static IReadOnlyList<AdapterAdvancedProperty> ReadAdvancedProperties(JsonElement item)
    {
        if (!item.TryGetProperty("AdvancedProperties", out JsonElement propEl))
        {
            return [];
        }

        var list = new List<AdapterAdvancedProperty>();
        if (propEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement p in propEl.EnumerateArray())
            {
                if (p.ValueKind == JsonValueKind.Object)
                {
                    list.Add(MapAdvancedProperty(p));
                }
            }
        }
        else if (propEl.ValueKind == JsonValueKind.Object)
        {
            list.Add(MapAdvancedProperty(propEl));
        }

        return list;
    }

    private static AdapterAdvancedProperty MapAdvancedProperty(JsonElement p) => new()
    {
        RegistryKeyword = ReadString(p, "RegistryKeyword"),
        DisplayName = ReadString(p, "DisplayName"),
        DisplayValue = ReadString(p, "DisplayValue"),
        RegistryValues = ReadStringList(p, "RegistryValues"),
        DefaultDisplayValue = ReadNullableString(p, "DefaultDisplayValue"),
        DefaultRegistryValues = ReadStringList(p, "DefaultRegistryValues"),
        ValidDisplayValues = ReadStringList(p, "ValidDisplayValues"),
        ValidRegistryValues = ReadStringList(p, "ValidRegistryValues"),
        RegistryDataType = ReadNullableInt(p, "RegistryDataType"),
        Source = ReadNullableInt(p, "Source"),
        IsHiddenInStandardView = ReadBool(p, "IsHiddenInStandardView")
    };

    private static string ReadString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? el.GetString() ?? string.Empty
            : string.Empty;

    private static string? ReadNullableString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.String
            ? el.GetString()
            : null;

    private static int ReadInt(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v)
            ? v
            : 0;

    private static int? ReadNullableInt(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v)
            ? v
            : null;

    private static bool ReadBool(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement el) && (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False) && el.GetBoolean();

    private static IReadOnlyList<string> ReadStringList(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out JsonElement el))
        {
            return [];
        }

        if (el.ValueKind == JsonValueKind.String)
        {
            string? s = el.GetString();
            return string.IsNullOrEmpty(s) ? [] : [s];
        }

        if (el.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<string>();
        foreach (JsonElement item in el.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                string? s = item.GetString();
                if (!string.IsNullOrEmpty(s))
                {
                    result.Add(s);
                }
            }
        }
        return result;
    }
}
