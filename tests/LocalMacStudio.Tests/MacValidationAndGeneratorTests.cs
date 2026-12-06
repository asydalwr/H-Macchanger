using LocalMacStudio.Core.Models;
using LocalMacStudio.Core.Services;

namespace LocalMacStudio.Tests;

public sealed class MacValidationAndGeneratorTests
{
    [TestFact]
    public void Validate_Accepts_Hyphen_Colon_And_Dot_LocallyAdministered_Unicast()
    {
        var r1 = MacAddressValidator.ValidateForCustomChange("02-AA-BB-CC-DD-EE");
        var r2 = MacAddressValidator.ValidateForCustomChange("06:11:22:33:44:55");
        var r3 = MacAddressValidator.ValidateForCustomChange("0A11.2233.4455");

        Assert.True(r1.IsValid);
        Assert.True(r2.IsValid);
        Assert.True(r3.IsValid);
        Assert.Equal("02-AA-BB-CC-DD-EE", r1.ParsedMac!.Value.ToDashString());
        Assert.Equal("06-11-22-33-44-55", r2.ParsedMac!.Value.ToDashString());
        Assert.Equal("0A-11-22-33-44-55", r3.ParsedMac!.Value.ToDashString());
    }

    [TestFact]
    public void Validate_Rejects_Invalid_Formats()
    {
        Assert.False(MacAddressValidator.ValidateForCustomChange("").IsValid);
        Assert.False(MacAddressValidator.ValidateForCustomChange("02-11-22-33-44").IsValid);
        Assert.False(MacAddressValidator.ValidateForCustomChange("02-ZZ-22-33-44-55").IsValid);
        Assert.False(MacAddressValidator.ValidateForCustomChange("021122334455").IsValid); // bare hex rejected for user input
    }

    [TestFact]
    public void Validate_Rejects_Broadcast_Multicast_AllZeros_And_VendorOui()
    {
        var broadcast = MacAddressValidator.ValidateForCustomChange("FF-FF-FF-FF-FF-FF");
        Assert.False(broadcast.IsValid);
        Assert.Equal("Broadcast", broadcast.ErrorCode);

        var multicast = MacAddressValidator.ValidateForCustomChange("03:11:22:33:44:55");
        Assert.False(multicast.IsValid);
        Assert.Equal("Multicast", multicast.ErrorCode);

        var allZeros = MacAddressValidator.ValidateForCustomChange("00-00-00-00-00-00");
        Assert.False(allZeros.IsValid);
        Assert.Equal("AllZeros", allZeros.ErrorCode);

        // 00-11-22-33-44-55 has U/L bit = 0 (Universally Administered / Vendor OUI) -> must be rejected
        var vendorOui = MacAddressValidator.ValidateForCustomChange("00-11-22-33-44-55");
        Assert.False(vendorOui.IsValid);
        Assert.Equal("NotLocallyAdministered", vendorOui.ErrorCode);
    }

    [TestFact]
    public void RandomMacGenerator_Always_Produces_Valid_Unicast_LocallyAdministered_NonEqual()
    {
        var current = new MacAddressValue(0x02, 0xAA, 0xBB, 0xCC, 0xDD, 0xEE);
        var permanent = new MacAddressValue(0x8C, 0x16, 0x45, 0x42, 0x8F, 0x21);

        var seen = new HashSet<MacAddressValue>();
        for (int i = 0; i < 50; i++)
        {
            MacAddressValue generated = RandomMacGenerator.Generate(current, permanent);
            Assert.True(generated.IsUnicast);
            Assert.False(generated.IsMulticast);
            Assert.True(generated.IsLocallyAdministered);
            Assert.False(generated.IsBroadcast);
            Assert.False(generated.IsAllZeros);
            Assert.NotEqual(current, generated);
            Assert.NotEqual(permanent, generated);
            seen.Add(generated);
        }

        Assert.True(seen.Count > 45, "Expected high-entropy unique random MAC addresses.");
    }
}
