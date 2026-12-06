namespace LocalMacStudio.Core.Models;

public sealed record NetworkAdapterInfo
{
    public string InterfaceGuid { get; init; } = string.Empty;
    public int InterfaceIndex { get; init; }
    public string Name { get; init; } = string.Empty;
    public string CleanName { get; init; } = string.Empty;
    public string InterfaceDescription { get; init; } = string.Empty;
    public string Manufacturer { get; init; } = string.Empty;
    public string DriverVersion { get; init; } = string.Empty;
    public string PnPDeviceId { get; init; } = string.Empty;
    public AdapterCategory Category { get; init; } = AdapterCategory.Other;
    public string MediaType { get; init; } = string.Empty;
    public string PhysicalMediaType { get; init; } = string.Empty;
    public int NdisPhysicalMedium { get; init; }
    public string Status { get; init; } = string.Empty;
    public bool IsConnected { get; init; }
    public bool HardwareInterface { get; init; }
    public bool Virtual { get; init; }
    public bool ConnectorPresent { get; init; }
    public MacAddressValue? CurrentMac { get; init; }
    public string? CurrentMacRaw { get; init; }
    public MacAddressValue? PermanentMac { get; init; }
    public string? PermanentMacRaw { get; init; }
    public bool IsPermanentMacReliable => PermanentMac.HasValue && !PermanentMac.Value.IsAllZeros;
    public bool IsCurrentlyCustomized => CurrentMac.HasValue && IsPermanentMacReliable && CurrentMac.Value != PermanentMac!.Value;
    public IReadOnlyList<string> IPv4Addresses { get; init; } = [];
    public IReadOnlyList<string> IPv6Addresses { get; init; } = [];
    public IReadOnlyList<string> IPv4Gateways { get; init; } = [];
    public IReadOnlyList<string> IPv6Gateways { get; init; } = [];
    public bool HasDefaultGateway { get; init; }
    public bool IsPrimaryRoute { get; init; }
    public bool IsEligibleForMacChange { get; init; }
    public string? IneligibilityReason { get; init; }
    public AdapterCapabilityReport Capability { get; init; } = new();
    public IReadOnlyList<AdapterAdvancedProperty> AdvancedProperties { get; init; } = [];
}
