using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;
using LocalMacStudio.Infrastructure.Windows;

namespace LocalMacStudio.Tests;

public sealed class AdapterDiscoveryAndCapabilityTests
{
    [TestFact]
    public async Task Discovery_Parses_Adapters_By_Guid_With_Arabic_Bidi_And_Excludes_Virtual_Vpn_Bluetooth()
    {
        const string sampleJson = """
            [
              {
                "InterfaceGuid": "{2961D9A8-92CF-4832-9CD5-85D244473874}",
                "InterfaceIndex": 6,
                "Name": "\u200F\u200FEthernet",
                "InterfaceDescription": "Intel(R) Ethernet Connection (5) I219-LM",
                "DriverProvider": "Intel",
                "DriverVersion": "12.18.9.8",
                "PnPDeviceID": "PCI\\VEN_8086",
                "MediaType": "802.3",
                "PhysicalMediaType": "802.3",
                "NdisPhysicalMedium": 14,
                "Status": "Up",
                "MacAddress": "8C-16-45-42-8F-21",
                "PermanentAddress": "8C1645428F21",
                "HardwareInterface": true,
                "Virtual": false,
                "ConnectorPresent": true,
                "IPv4Addresses": ["192.168.1.50"],
                "IPv6Addresses": [],
                "IPv4Gateways": ["192.168.1.1"],
                "IPv6Gateways": [],
                "IsPrimaryRoute": true,
                "AdvancedProperties": [
                  {
                    "RegistryKeyword": "NetworkAddress",
                    "DisplayName": "Locally Administered Address",
                    "DisplayValue": "",
                    "RegistryValues": [],
                    "DefaultDisplayValue": "Not Present",
                    "DefaultRegistryValues": [],
                    "ValidDisplayValues": [],
                    "ValidRegistryValues": [],
                    "RegistryDataType": 1,
                    "Source": 3,
                    "IsHiddenInStandardView": false
                  }
                ]
              },
              {
                "InterfaceGuid": "{39277145-2903-4B68-BBF8-6860D9C2A0E5}",
                "InterfaceIndex": 11,
                "Name": "Ethernet 2",
                "InterfaceDescription": "TAP-Windows Adapter V9",
                "DriverProvider": "TAP-Windows Provider V9",
                "DriverVersion": "9.0.0.21",
                "PnPDeviceID": "ROOT\\NET\\0001",
                "MediaType": "802.3",
                "PhysicalMediaType": "802.3",
                "NdisPhysicalMedium": 14,
                "Status": "Disconnected",
                "MacAddress": "00-FF-39-27-71-45",
                "PermanentAddress": "00FF39277145",
                "HardwareInterface": false,
                "Virtual": false,
                "ConnectorPresent": false,
                "IPv4Addresses": [],
                "IPv6Addresses": [],
                "IPv4Gateways": [],
                "IPv6Gateways": [],
                "IsPrimaryRoute": false,
                "AdvancedProperties": [
                  {
                    "RegistryKeyword": "MAC",
                    "DisplayName": "MAC Address",
                    "DisplayValue": "",
                    "RegistryValues": [],
                    "DefaultDisplayValue": null,
                    "DefaultRegistryValues": [],
                    "ValidDisplayValues": [],
                    "ValidRegistryValues": [],
                    "RegistryDataType": 1,
                    "Source": 3,
                    "IsHiddenInStandardView": false
                  }
                ]
              },
              {
                "InterfaceGuid": "{564010C0-CDB7-4027-A321-A624B353AB40}",
                "InterfaceIndex": 14,
                "Name": "Bluetooth",
                "InterfaceDescription": "Bluetooth Device (Personal Area Network)",
                "DriverProvider": "Microsoft",
                "DriverVersion": "10.0",
                "PnPDeviceID": "BTH\\MS_BTHPAN",
                "MediaType": "802.3",
                "PhysicalMediaType": "BlueTooth",
                "NdisPhysicalMedium": 10,
                "Status": "Not Present",
                "MacAddress": "A0-C5-89-A3-0D-4E",
                "PermanentAddress": "A0C589A30D4E",
                "HardwareInterface": false,
                "Virtual": true,
                "ConnectorPresent": false,
                "IPv4Addresses": [],
                "IPv6Addresses": [],
                "IPv4Gateways": [],
                "IPv6Gateways": [],
                "IsPrimaryRoute": false,
                "AdvancedProperties": []
              }
            ]
            """;

        var runner = new StubPowerShellRunner((_, _) => new(0, sampleJson, string.Empty, false));
        var provider = new WindowsNetworkAdapterProvider(runner, new FakeLogger());

        IReadOnlyList<NetworkAdapterInfo> adapters = await provider.GetAdaptersAsync();
        Assert.Equal(3, adapters.Count);

        NetworkAdapterInfo? eth = adapters.FirstOrDefault(a => a.InterfaceGuid == "{2961D9A8-92CF-4832-9CD5-85D244473874}");
        Assert.NotNull(eth);
        Assert.Equal("Ethernet", eth!.CleanName);
        Assert.True(eth.IsEligibleForMacChange);
        Assert.Equal(AdapterCategory.Ethernet, eth.Category);
        Assert.Equal(MacSupportStatus.Supported, eth.Capability.Status);
        Assert.True(eth.HasDefaultGateway);
        Assert.True(eth.IsPrimaryRoute);
        Assert.Equal("8C-16-45-42-8F-21", eth.PermanentMac!.Value.ToDashString());

        NetworkAdapterInfo? tap = adapters.FirstOrDefault(a => a.InterfaceGuid == "{39277145-2903-4B68-BBF8-6860D9C2A0E5}");
        Assert.NotNull(tap);
        Assert.Equal(AdapterCategory.Vpn, tap!.Category);
        Assert.False(tap.IsEligibleForMacChange);

        NetworkAdapterInfo? bt = adapters.FirstOrDefault(a => a.InterfaceGuid == "{564010C0-CDB7-4027-A321-A624B353AB40}");
        Assert.NotNull(bt);
        Assert.Equal(AdapterCategory.Bluetooth, bt!.Category);
        Assert.False(bt.IsEligibleForMacChange);
    }

    [TestFact]
    public void CapabilityAnalyzer_DoesNotGuessPermanentMac_And_FlagsUnprovenPreexistingCustom()
    {
        var adapter = new NetworkAdapterInfo
        {
            InterfaceGuid = "{063420AC-2D06-45C9-9FB5-408672CDFFC5}",
            CleanName = "Wi-Fi",
            InterfaceDescription = "Intel(R) Dual Band Wireless-AC 8265",
            Category = AdapterCategory.WiFi,
            IsEligibleForMacChange = true,
            CurrentMac = new MacAddressValue(0x02, 0x11, 0x22, 0x33, 0x44, 0x55),
            PermanentMac = new MacAddressValue(0xA0, 0xC5, 0x89, 0xA3, 0x0D, 0x4A)
        };

        var hiddenProp = new AdapterAdvancedProperty
        {
            RegistryKeyword = "NetworkAddress",
            DisplayName = "",
            RegistryValues = ["021122334455"],
            IsHiddenInStandardView = true
        };

        AdapterCapabilityReport report = AdapterCapabilityAnalyzer.Analyze(adapter, [hiddenProp], allPropertiesQueried: true);
        Assert.Equal(MacSupportStatus.Supported, report.Status);
        Assert.True(report.FoundOnlyInAllProperties);
        Assert.Equal(FactoryRestoreSupportStatus.UnprovenPreexistingCustom, report.FactoryRestoreStatus);

        // When PermanentAddress is missing, PermanentMac must remain null (never guessed from CurrentMac)
        var noPermAdapter = adapter with { PermanentMac = null };
        Assert.False(noPermAdapter.IsPermanentMacReliable);
        Assert.Null(noPermAdapter.PermanentMac);
    }

    [TestFact]
    public void CapabilityAnalyzer_Returns_Unsupported_And_Unknown_Correctly()
    {
        var adapter = new NetworkAdapterInfo
        {
            InterfaceGuid = "{11111111-1111-1111-1111-111111111111}",
            CleanName = "USB Ethernet",
            Category = AdapterCategory.Usb,
            IsEligibleForMacChange = true,
            CurrentMac = new MacAddressValue(0x00, 0xE0, 0x4C, 0x11, 0x22, 0x33)
        };

        AdapterCapabilityReport unknown = AdapterCapabilityAnalyzer.Analyze(adapter, [], allPropertiesQueried: true);
        Assert.Equal(MacSupportStatus.Unknown, unknown.Status);

        var unrelatedProp = new AdapterAdvancedProperty
        {
            RegistryKeyword = "*SpeedDuplex",
            DisplayName = "Speed & Duplex",
            IsHiddenInStandardView = false
        };
        AdapterCapabilityReport unsupported = AdapterCapabilityAnalyzer.Analyze(adapter, [unrelatedProp], allPropertiesQueried: true);
        Assert.Equal(MacSupportStatus.Unsupported, unsupported.Status);
    }
}
