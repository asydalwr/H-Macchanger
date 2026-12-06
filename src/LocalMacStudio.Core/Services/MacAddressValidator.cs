using System.Globalization;
using System.Text.RegularExpressions;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Core.Services;

public sealed record MacValidationResult(
    bool IsValid,
    MacAddressValue? ParsedMac,
    string ErrorCode,
    string ErrorMessage)
{
    public static MacValidationResult Success(MacAddressValue mac) =>
        new(true, mac, string.Empty, string.Empty);

    public static MacValidationResult Failure(string code, string message) =>
        new(false, null, code, message);
}

public static partial class MacAddressValidator
{
    [GeneratedRegex("^([0-9A-Fa-f]{2}-){5}[0-9A-Fa-f]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex DashFormatRegex();

    [GeneratedRegex("^([0-9A-Fa-f]{2}:){5}[0-9A-Fa-f]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex ColonFormatRegex();

    [GeneratedRegex("^([0-9A-Fa-f]{4}\\.){2}[0-9A-Fa-f]{4}$", RegexOptions.CultureInvariant)]
    private static partial Regex DotFormatRegex();

    [GeneratedRegex("^[0-9A-Fa-f]{12}$", RegexOptions.CultureInvariant)]
    private static partial Regex BareHexFormatRegex();

    /// <summary>
    /// Parses user-supplied MAC formats: XX-XX-XX-XX-XX-XX, XX:XX:XX:XX:XX:XX, or XXXX.XXXX.XXXX.
    /// </summary>
    public static bool TryParseUserFormat(string? input, out MacAddressValue mac)
    {
        mac = default;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();
        if (!DashFormatRegex().IsMatch(trimmed)
            && !ColonFormatRegex().IsMatch(trimmed)
            && !DotFormatRegex().IsMatch(trimmed))
        {
            return false;
        }

        return TryParseHexDigits(ExtractHex(trimmed), out mac);
    }

    /// <summary>
    /// Parses standard user formats plus bare 12-hex strings reported by Windows/CIM drivers.
    /// </summary>
    public static bool TryParseAny(string? input, out MacAddressValue mac)
    {
        mac = default;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();
        if (TryParseUserFormat(trimmed, out mac))
        {
            return true;
        }

        if (BareHexFormatRegex().IsMatch(trimmed))
        {
            return TryParseHexDigits(trimmed, out mac);
        }

        return false;
    }

    /// <summary>
    /// Validates a user-entered custom MAC address.
    /// Enforces format, rejects all-zeros/broadcast/multicast, and requires Locally Administered (bit 1 = 1)
    /// so vendor OUIs cannot be spoofed or cloned.
    /// </summary>
    public static MacValidationResult ValidateForCustomChange(
        string? input,
        MacAddressValue? currentMac = null,
        bool rejectSameAsCurrent = false)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return MacValidationResult.Failure("Empty", "MAC address cannot be empty.");
        }

        if (!TryParseUserFormat(input, out MacAddressValue mac))
        {
            return MacValidationResult.Failure(
                "InvalidFormat",
                "Invalid MAC format. Use XX-XX-XX-XX-XX-XX, XX:XX:XX:XX:XX:XX, or XXXX.XXXX.XXXX.");
        }

        if (mac.IsAllZeros)
        {
            return MacValidationResult.Failure(
                "AllZeros",
                "All-zero MAC address (00-00-00-00-00-00) is not valid.");
        }

        if (mac.IsBroadcast)
        {
            return MacValidationResult.Failure(
                "Broadcast",
                "Broadcast MAC address (FF-FF-FF-FF-FF-FF) is not allowed.");
        }

        if (mac.IsMulticast)
        {
            return MacValidationResult.Failure(
                "Multicast",
                "Multicast MAC address (odd first octet / I/G bit = 1) is not allowed. Must be Unicast.");
        }

        if (!mac.IsLocallyAdministered)
        {
            return MacValidationResult.Failure(
                "NotLocallyAdministered",
                "Custom MAC must be Locally Administered (second hex digit must be 2, 6, A, or E). Vendor OUI spoofing is disallowed.");
        }

        if (rejectSameAsCurrent && currentMac.HasValue && currentMac.Value == mac)
        {
            return MacValidationResult.Failure(
                "SameAsCurrent",
                "Requested MAC address is identical to the adapter's current MAC address.");
        }

        return MacValidationResult.Success(mac);
    }

    private static string ExtractHex(string value)
    {
        Span<char> hex = stackalloc char[12];
        int idx = 0;
        foreach (char c in value)
        {
            if (Uri.IsHexDigit(c))
            {
                if (idx >= 12)
                {
                    return string.Empty;
                }
                hex[idx++] = c;
            }
        }

        return idx == 12 ? new string(hex) : string.Empty;
    }

    private static bool TryParseHexDigits(string hex12, out MacAddressValue mac)
    {
        mac = default;
        if (hex12.Length != 12)
        {
            return false;
        }

        Span<byte> bytes = stackalloc byte[6];
        for (int i = 0; i < 6; i++)
        {
            if (!byte.TryParse(hex12.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
            {
                return false;
            }
        }

        mac = new MacAddressValue(bytes);
        return true;
    }
}
