using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Core.Services;

public static class AdapterClassifier
{
    private static readonly string[] VpnIndicators =
    [
        "tap-windows",
        "openvpn",
        "wireguard",
        "tailscale",
        "zerotier",
        "anyconnect",
        "cisco",
        "fortinet",
        "forticlient",
        "nordlynx",
        "protonvpn",
        "mullvad",
        "wintun",
        "wan miniport (pptp)",
        "wan miniport (l2tp)",
        "wan miniport (sstp)",
        "wan miniport (ikev2)",
        "wan miniport (pppoe)",
        "vpn"
    ];

    private static readonly string[] VirtualIndicators =
    [
        "virtual",
        "hyper-v",
        "vethernet",
        "vswitch",
        "vmware",
        "vmnet",
        "virtualbox",
        "vboxnet",
        "kernel debug",
        "loopback",
        "wi-fi direct",
        "wan miniport"
    ];

    private static readonly string[] TunnelIndicators =
    [
        "teredo",
        "6to4",
        "ip-https",
        "isatap",
        "tunnel"
    ];

    public static string StripBidiMarks(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("\u200E", string.Empty, StringComparison.Ordinal)
            .Replace("\u200F", string.Empty, StringComparison.Ordinal)
            .Replace("\u202A", string.Empty, StringComparison.Ordinal)
            .Replace("\u202B", string.Empty, StringComparison.Ordinal)
            .Replace("\u202C", string.Empty, StringComparison.Ordinal)
            .Trim();
    }

    public static (AdapterCategory Category, bool IsEligible, string? IneligibilityReason) Classify(
        string? name,
        string? interfaceDescription,
        string? mediaType,
        string? physicalMediaType,
        int ndisPhysicalMedium,
        bool hardwareInterface,
        bool isVirtual,
        string? pnpDeviceId,
        string? driverProvider,
        string? status,
        MacAddressValue? currentMac)
    {
        string combined = $"{StripBidiMarks(name)} {interfaceDescription} {driverProvider}".ToLowerInvariant();
        string media = $"{mediaType} {physicalMediaType}".ToLowerInvariant();

        // 1. Bluetooth PAN
        if (ndisPhysicalMedium == 10 || media.Contains("bluetooth", StringComparison.Ordinal) || combined.Contains("bluetooth", StringComparison.Ordinal))
        {
            return (AdapterCategory.Bluetooth, false, "Bluetooth PAN adapter is excluded from default MAC changes.");
        }

        // 2. WWAN / Mobile Broadband
        if (ndisPhysicalMedium == 8 || media.Contains("wwan", StringComparison.Ordinal) || media.Contains("wirelesswan", StringComparison.Ordinal) || combined.Contains("mobile broadband", StringComparison.Ordinal))
        {
            return (AdapterCategory.Wwan, false, "WWAN mobile broadband adapter is excluded from default MAC changes.");
        }

        // 3. VPN adapters (must be checked before Virtual because many VPN adapters report Virtual=true or TAP-Windows Virtual=false)
        if (ContainsAny(combined, VpnIndicators)
            || media.Contains("connection oriented wan", StringComparison.Ordinal)
            || string.Equals(mediaType, "IP", StringComparison.OrdinalIgnoreCase))
        {
            return (AdapterCategory.Vpn, false, "VPN / WAN miniport adapter is excluded from default MAC changes.");
        }

        // 4. Tunnel pseudo-interfaces
        if (string.Equals(mediaType, "Tunnel", StringComparison.OrdinalIgnoreCase) || ContainsAny(combined, TunnelIndicators))
        {
            return (AdapterCategory.Tunnel, false, "System tunneling pseudo-interface has no configurable hardware MAC.");
        }

        // 5. Virtual adapters
        if (isVirtual || !hardwareInterface || ContainsAny(combined, VirtualIndicators))
        {
            return (AdapterCategory.Virtual, false, "Virtual / software-emulated adapter is excluded from default MAC changes.");
        }

        // 6. Hardware present but missing MAC or Not Present
        if (string.Equals(status, "Not Present", StringComparison.OrdinalIgnoreCase) || !currentMac.HasValue)
        {
            AdapterCategory hwCat = DetermineHardwareCategory(combined, media, ndisPhysicalMedium, pnpDeviceId);
            return (hwCat, false, "Adapter is not present or does not expose an active MAC address.");
        }

        // 7. Physical USB / Wi-Fi / Ethernet
        AdapterCategory category = DetermineHardwareCategory(combined, media, ndisPhysicalMedium, pnpDeviceId);
        return (category, true, null);
    }

    private static AdapterCategory DetermineHardwareCategory(
        string combinedLower,
        string mediaLower,
        int ndisPhysicalMedium,
        string? pnpDeviceId)
    {
        if ((!string.IsNullOrWhiteSpace(pnpDeviceId) && pnpDeviceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase))
            || combinedLower.Contains("usb", StringComparison.Ordinal)
            || combinedLower.Contains("asix", StringComparison.Ordinal)
            || combinedLower.Contains("rtl815", StringComparison.Ordinal))
        {
            return AdapterCategory.Usb;
        }

        if (ndisPhysicalMedium == 9
            || mediaLower.Contains("802.11", StringComparison.Ordinal)
            || combinedLower.Contains("wi-fi", StringComparison.Ordinal)
            || combinedLower.Contains("wireless", StringComparison.Ordinal)
            || combinedLower.Contains("wlan", StringComparison.Ordinal))
        {
            return AdapterCategory.WiFi;
        }

        if (ndisPhysicalMedium == 14
            || mediaLower.Contains("802.3", StringComparison.Ordinal)
            || combinedLower.Contains("ethernet", StringComparison.Ordinal)
            || combinedLower.Contains("gigabit", StringComparison.Ordinal))
        {
            return AdapterCategory.Ethernet;
        }

        return AdapterCategory.Other;
    }

    private static bool ContainsAny(string text, IReadOnlyList<string> needles)
    {
        foreach (string needle in needles)
        {
            if (text.Contains(needle, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }
}
