using System.Globalization;

namespace LocalMacStudio.Core.Models;

/// <summary>
/// Immutable normalized 48-bit (6-octet) IEEE 802 MAC address representation.
/// </summary>
public readonly record struct MacAddressValue : IEquatable<MacAddressValue>
{
    public byte B0 { get; }
    public byte B1 { get; }
    public byte B2 { get; }
    public byte B3 { get; }
    public byte B4 { get; }
    public byte B5 { get; }

    public MacAddressValue(byte b0, byte b1, byte b2, byte b3, byte b4, byte b5)
    {
        B0 = b0;
        B1 = b1;
        B2 = b2;
        B3 = b3;
        B4 = b4;
        B5 = b5;
    }

    public MacAddressValue(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 6)
        {
            throw new ArgumentException("A MAC address must be exactly 6 bytes.", nameof(bytes));
        }

        B0 = bytes[0];
        B1 = bytes[1];
        B2 = bytes[2];
        B3 = bytes[3];
        B4 = bytes[4];
        B5 = bytes[5];
    }

    /// <summary>True when the I/G (Individual/Group) bit (LSB of first octet) is 0.</summary>
    public bool IsUnicast => (B0 & 0x01) == 0;

    /// <summary>True when the I/G bit (LSB of first octet) is 1.</summary>
    public bool IsMulticast => (B0 & 0x01) == 0x01;

    /// <summary>True when the U/L bit (2nd LSB of first octet) is 1.</summary>
    public bool IsLocallyAdministered => (B0 & 0x02) == 0x02;

    /// <summary>True when the U/L bit (2nd LSB of first octet) is 0 (manufacturer OUI).</summary>
    public bool IsUniversallyAdministered => (B0 & 0x02) == 0;

    /// <summary>True when all 6 octets are 0xFF.</summary>
    public bool IsBroadcast => B0 == 0xFF && B1 == 0xFF && B2 == 0xFF && B3 == 0xFF && B4 == 0xFF && B5 == 0xFF;

    /// <summary>True when all 6 octets are 0x00.</summary>
    public bool IsAllZeros => B0 == 0 && B1 == 0 && B2 == 0 && B3 == 0 && B4 == 0 && B5 == 0;

    public byte[] ToBytes() => [B0, B1, B2, B3, B4, B5];

    /// <summary>Formats as XX-XX-XX-XX-XX-XX (used by Windows NetAdapter cmdlets).</summary>
    public string ToDashString() =>
        string.Create(CultureInfo.InvariantCulture, $"{B0:X2}-{B1:X2}-{B2:X2}-{B3:X2}-{B4:X2}-{B5:X2}");

    /// <summary>Formats as XX:XX:XX:XX:XX:XX.</summary>
    public string ToColonString() =>
        string.Create(CultureInfo.InvariantCulture, $"{B0:X2}:{B1:X2}:{B2:X2}:{B3:X2}:{B4:X2}:{B5:X2}");

    /// <summary>Formats as XXXX.XXXX.XXXX.</summary>
    public string ToDotString() =>
        string.Create(CultureInfo.InvariantCulture, $"{B0:X2}{B1:X2}.{B2:X2}{B3:X2}.{B4:X2}{B5:X2}");

    /// <summary>Formats as XXXXXXXXXXXX (12 uppercase hex chars without separators).</summary>
    public string ToBareHex() =>
        string.Create(CultureInfo.InvariantCulture, $"{B0:X2}{B1:X2}{B2:X2}{B3:X2}{B4:X2}{B5:X2}");

    public override string ToString() => ToDashString();
}
