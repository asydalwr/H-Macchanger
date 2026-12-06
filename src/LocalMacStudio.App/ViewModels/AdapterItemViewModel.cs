using LocalMacStudio.App.Services;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.App.ViewModels;

public sealed class AdapterItemViewModel
{
    public AdapterItemViewModel(NetworkAdapterInfo adapter, AdapterSnapshot? snapshot)
    {
        Adapter = adapter;
        Snapshot = snapshot;
    }

    public NetworkAdapterInfo Adapter { get; }
    public AdapterSnapshot? Snapshot { get; }

    public string InterfaceGuid => Adapter.InterfaceGuid;
    public string CleanName => string.IsNullOrWhiteSpace(Adapter.CleanName) ? Adapter.InterfaceDescription : Adapter.CleanName;
    public string InterfaceDescription => Adapter.InterfaceDescription;
    public string Manufacturer => Adapter.Manufacturer;
    public string DriverVersion => string.IsNullOrWhiteSpace(Adapter.DriverVersion) ? "—" : Adapter.DriverVersion;
    public string CategoryDisplay => Adapter.Category.ToString();
    public string Status => Adapter.Status;
    public bool IsConnected => Adapter.IsConnected;
    public bool IsEligible => Adapter.IsEligibleForMacChange;
    public string EligibilityDisplay => IsEligible ? "Eligible" : "Ineligible";
    public string IneligibilityReason => Adapter.IneligibilityReason ?? string.Empty;

    public string CurrentMacDisplay => Adapter.CurrentMac?.ToDashString() ?? "—";

    public string PermanentMacDisplay => Adapter.IsPermanentMacReliable
        ? Adapter.PermanentMac!.Value.ToDashString()
        : AppearanceService.GetString("LblNotReported", "Not reliably reported by driver");

    public string PreviousMacDisplay => Snapshot is not null && !string.IsNullOrWhiteSpace(Snapshot.PreviousMac)
        ? Snapshot.PreviousMac
        : AppearanceService.GetString("LblNoneRecorded", "None recorded");

    public string IPv4Display => Adapter.IPv4Addresses.Count > 0 ? string.Join(", ", Adapter.IPv4Addresses) : "—";
    public string IPv6Display => Adapter.IPv6Addresses.Count > 0 ? string.Join(", ", Adapter.IPv6Addresses) : "—";
    public string GatewaysDisplay
    {
        get
        {
            var gws = Adapter.IPv4Gateways.Concat(Adapter.IPv6Gateways).ToList();
            return gws.Count > 0 ? string.Join(", ", gws) : "—";
        }
    }

    public MacSupportStatus CapabilityStatus => Adapter.Capability.Status;
    public string CapabilityStatusText => Adapter.Capability.Status switch
    {
        MacSupportStatus.Supported => "Supported",
        MacSupportStatus.PossiblySupported => "Possibly Supported",
        MacSupportStatus.Unsupported => "Unsupported",
        _ => "Unknown"
    };

    public string CapabilitySummary => Adapter.Capability.Summary;
    public string CapabilityMechanism => Adapter.Capability.Mechanism;
    public string CapabilityEvidenceText => Adapter.Capability.Evidence.Count > 0
        ? string.Join(Environment.NewLine, Adapter.Capability.Evidence)
        : "—";

    public bool IsCustomizedFromFactory => Adapter.IsCurrentlyCustomized;
    public string CustomizationBadge => Adapter.IsCurrentlyCustomized ? "Customized" : (Adapter.IsPermanentMacReliable ? "Factory / Unmodified" : "Unknown Origin");

    public override string ToString() => $"{CleanName} ({CurrentMacDisplay})";
}
