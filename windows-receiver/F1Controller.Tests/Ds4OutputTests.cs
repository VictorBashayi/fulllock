using F1Controller.Pad;

namespace F1Controller.Tests;

public class Ds4OutputTests
{
    [Fact]
    public void UsbRumble_PutsMotorsInTheRightBytes_AndOnlySetsTheRumbleFlag()
    {
        var b = Ds4Output.UsbRumble(heavy: 200, light: 50);

        Assert.Equal(32, b.Length);
        Assert.Equal(0x05, b[0]);
        Assert.Equal(0x01, b[1]);   // rumble only: lightbar untouched
        Assert.Equal(50, b[4]);     // right / light motor
        Assert.Equal(200, b[5]);    // left / heavy motor
        Assert.All(b[6..], x => Assert.Equal(0, x));
    }

    [Fact]
    public void Crc32_MatchesTheStandardCheckValue() =>
        Assert.Equal(0xCBF43926u, Ds4Output.Crc32("123456789"u8, 0xFFFFFFFF) ^ 0xFFFFFFFF);

    [Fact]
    public void BtRumble_PutsMotorsInTheRightBytes_PadsToDeviceLength_AndEndsWithCrc()
    {
        var b = Ds4Output.BtRumble(heavy: 200, light: 50, length: 547);

        Assert.Equal(547, b.Length);
        Assert.Equal(0x11, b[0]);
        Assert.Equal(0x01, b[3]);   // rumble only: lightbar untouched
        Assert.Equal(50, b[6]);     // right / light motor
        Assert.Equal(200, b[7]);    // left / heavy motor
        var seeded = new byte[75];
        seeded[0] = 0xA2;
        b.AsSpan(0, 74).CopyTo(seeded.AsSpan(1));
        uint crc = Ds4Output.Crc32(seeded, 0xFFFFFFFF) ^ 0xFFFFFFFF;
        Assert.Equal(crc, BitConverter.ToUInt32(b, 74));
        Assert.All(b[78..], x => Assert.Equal(0, x));
    }
}
