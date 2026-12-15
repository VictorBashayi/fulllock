using System.Buffers.Binary;
using F1Controller.Transport;
using F1Controller.Validation;

namespace F1Controller.Tests;

public class LapListPacketTests
{
    private static LapHistory.Lap Lap(uint ms, ushort s1, ushort s2, DateOnly date) => new(ms, s1, s2, date);

    [Fact]
    public void OneDryLapLayout()
    {
        var t = new LapHistory.TrackLaps(5,
            new[] { Lap(76204, 27062, 27522, new DateOnly(2026, 11, 20)) },
            Array.Empty<LapHistory.Lap>());
        var buf = ControlPacket.WriteLapList(t);
        Assert.Equal(17, buf.Length);
        Assert.Equal(0xFFFFFFF9u, BinaryPrimitives.ReadUInt32LittleEndian(buf));
        Assert.Equal(5, buf[4]);
        Assert.Equal(1, buf[5]);
        Assert.Equal(76204u, BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(6)));
        Assert.Equal(27062, BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(10)));
        Assert.Equal(27522, BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(12)));
        Assert.Equal(20777, BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(14)));
        Assert.Equal(0, buf[16]);
    }

    [Fact]
    public void FullDryAndWetListIs207Bytes()
    {
        var date = new DateOnly(2026, 11, 20);
        var laps = Enumerable.Range(0, 10).Select(i => Lap((uint)(80000 + i), 1, 2, date)).ToArray();
        var t = new LapHistory.TrackLaps(-1, laps, laps);
        var buf = ControlPacket.WriteLapList(t);
        Assert.Equal(207, buf.Length);
        Assert.Equal(10, buf[5]);
        Assert.Equal(10, buf[106]);
    }
}
