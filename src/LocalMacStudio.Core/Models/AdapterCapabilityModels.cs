namespace LocalMacStudio.Core.Models;

public sealed record AdapterAdvancedProperty
{
    public string RegistryKeyword { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string DisplayValue { get; init; } = string.Empty;
    public IReadOnlyList<string> RegistryValues { get; init; } = [];
    public string? DefaultDisplayValue { get; init; }
    public IReadOnlyList<string> DefaultRegistryValues { get; init; } = [];
    public IReadOnlyList<string> ValidDisplayValues { get; init; } = [];
    public IReadOnlyList<string> ValidRegistryValues { get; init; } = [];
    public int? RegistryDataType { get; init; }
    public int? Source { get; init; }
    public bool IsHiddenInStandardView { get; init; }
}

public sealed record AdapterCapabilityReport
{
    public MacSupportStatus Status { get; init; } = MacSupportStatus.Unknown;
    public string Mechanism { get; init; } = "None";
    public string? MatchedPropertyKeyword { get; init; }
    public string? MatchedPropertyDisplayName { get; init; }
    public string? CurrentPropertyValue { get; init; }
    public string? DefaultPropertyDisplayValue { get; init; }
    public string? DefaultPropertyRegistryValue { get; init; }
    public IReadOnlyList<string> ValidDisplayValues { get; init; } = [];
    public bool FoundOnlyInAllProperties { get; init; }
    public FactoryRestoreSupportStatus FactoryRestoreStatus { get; init; } = FactoryRestoreSupportStatus.Unavailable;
    public string FactoryRestoreReason { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;
    public IReadOnlyList<string> Evidence { get; init; } = [];
}
