using System.Security.Cryptography;
using LocalMacStudio.Core.Models;

namespace LocalMacStudio.Core.Services;

public static class RandomMacGenerator
{
    private static readonly MacAddressValue SamplePlaceholderMac = new(0x02, 0x11, 0x22, 0x33, 0x44, 0x55);

    /// <summary>
    /// Generates a cryptographically random, Unicast, Locally Administered MAC address
    /// that is never broadcast, multicast, all-zeros, or equal to the excluded MACs.
    /// </summary>
    public static MacAddressValue Generate(MacAddressValue? currentMac = null, MacAddressValue? permanentMac = null)
    {
        Span<byte> bytes = stackalloc byte[6];

        for (int attempt = 0; attempt < 128; attempt++)
        {
            RandomNumberGenerator.Fill(bytes);

            // Force bit 0 = 0 (Unicast) and bit 1 = 1 (Locally Administered / non-OUI).
            bytes[0] = (byte)((bytes[0] & 0b1111_1100) | 0b0000_0010);

            var candidate = new MacAddressValue(bytes);

            if (candidate.IsAllZeros || candidate.IsBroadcast || candidate.IsMulticast || !candidate.IsLocallyAdministered)
            {
                continue;
            }

            if (candidate == SamplePlaceholderMac)
            {
                continue;
            }

            if (currentMac.HasValue && candidate == currentMac.Value)
            {
                continue;
            }

            if (permanentMac.HasValue && candidate == permanentMac.Value)
            {
                continue;
            }

            return candidate;
        }

        throw new InvalidOperationException("Unable to generate a valid unique locally administered MAC address.");
    }
}
