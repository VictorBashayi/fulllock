using System;

namespace F1Controller.Pad;

/// <summary>Builds DS4 output reports.</summary>
public static class Ds4Output
{
    public const int UsbLength = 32;
    public const int BtLength = 78;

    /// <summary>
    /// USB output report 0x05 with only the rumble flag set, so the lightbar is left alone.
    /// </summary>
    /// <param name="heavy">Left (low-frequency) motor, 0..255.</param>
    /// <param name="light">Right (high-frequency) motor, 0..255.</param>
    public static byte[] UsbRumble(byte heavy, byte light)
    {
        var b = new byte[UsbLength];
        b[0] = 0x05;
        b[1] = 0x01; // flags: rumble only
        b[4] = light;
        b[5] = heavy;
        return b;
    }

    /// <summary>
    /// Bluetooth output report 0x11, rumble flag only, padded to <paramref name="length"/>
    /// (Windows wants the device's full output report length). CRC32 over 0xA2 + bytes 0..73 sits at 74..77.
    /// </summary>
    public static byte[] BtRumble(byte heavy, byte light, int length = BtLength)
    {
        var b = new byte[Math.Max(length, BtLength)];
        b[0] = 0x11;
        b[1] = 0xC4; // HID + CRC enabled, input poll every 4 ms (keeps full 0x11 input reports)
        b[3] = 0x01; // flags: rumble only
        b[6] = light;
        b[7] = heavy;
        uint crc = Crc32(new byte[] { 0xA2 }, 0xFFFFFFFF);
        crc = Crc32(b.AsSpan(0, 74), crc) ^ 0xFFFFFFFF;
        BitConverter.TryWriteBytes(b.AsSpan(74, 4), crc); // little-endian on Windows
        return b;
    }

    /// <summary>Standard CRC-32 (IEEE, reflected) step; start at 0xFFFFFFFF and xor the result with it.</summary>
    public static uint Crc32(ReadOnlySpan<byte> data, uint crc)
    {
        foreach (var x in data)
        {
            crc ^= x;
            for (int k = 0; k < 8; k++) crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1));
        }
        return crc;
    }
}
