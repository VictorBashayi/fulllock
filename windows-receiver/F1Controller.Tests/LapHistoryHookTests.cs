using System.Buffers.Binary;
using F1Controller.Validation;

namespace F1Controller.Tests;

public class LapHistoryHookTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "laphook-" + Guid.NewGuid().ToString("N"));

    public LapHistoryHookTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    // Same F1 2021 packet builders as TelemetryReceiverTests.
    private static byte[] Header2021(byte packetId, int bodySize, float sessionTime = 0f)
    {
        var buf = new byte[24 + bodySize];
        buf[0] = 0xE5; buf[1] = 0x07; // 2021
        buf[5] = packetId;
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(14), sessionTime);
        return buf;
    }

    private static byte[] SessionPacket(byte sessionType, sbyte trackId)
    {
        var buf = Header2021(1, 632);
        buf[24 + 6] = sessionType;
        buf[24 + 7] = unchecked((byte)trackId);
        return buf;
    }

    private static byte[] StatusPacket(byte visualCompound)
    {
        var buf = Header2021(7, 22 * 47);
        buf[24 + 26] = visualCompound;
        return buf;
    }

    private static byte[] LapPacket(byte lap, uint lastLapMs, float sessionTime, byte sector = 0, ushort s1 = 0, ushort s2 = 0)
    {
        var buf = Header2021(2, 22 * 43, sessionTime);
        int o = 24;
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(o), lastLapMs);
        buf[o + 24] = 1;   // position
        buf[o + 25] = lap;
        buf[o + 35] = 1;   // flying lap
        buf[o + 28] = sector;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(o + 8), s1);
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(o + 10), s2);
        buf[o + 36] = 2;   // active
        return buf;
    }

    private static void DriveSectors(TelemetryReceiver rx, byte lap, float time)
    {
        rx.HandleSafely(LapPacket(lap, 0, time + 25, sector: 1, s1: 25000));
        rx.HandleSafely(LapPacket(lap, 0, time + 55, sector: 2, s1: 25000, s2: 30000));
    }

    /// <summary>Drives one completed lap of <paramref name="ms"/> on track 5 in the given session.</summary>
    private static void CompleteLap(TelemetryReceiver rx, byte sessionType, uint ms)
    {
        rx.HandleSafely(SessionPacket(sessionType, 5));
        rx.HandleSafely(LapPacket(1, 0, 50f));
        DriveSectors(rx, 1, 50f);
        rx.HandleSafely(LapPacket(2, ms, 150f));
    }

    [Fact]
    public void TimeTrialLapGoesIntoLapHistory()
    {
        var laps = new LapHistory(Path.Combine(_dir, "laps.json"));
        using var rx = new TelemetryReceiver(0, null, laps);
        rx.HandleSafely(StatusPacket(16));                      // softs = dry
        CompleteLap(rx, 13, 76204);

        var dry = Assert.Single(laps.Get(5).Dry);
        Assert.Equal(76204u, dry.Ms);
        Assert.Equal((ushort)25000, dry.S1);
        Assert.Equal((ushort)30000, dry.S2);
        Assert.Empty(laps.Get(5).Wet);
    }

    [Fact]
    public void LapRemembersWhatItWasDrivenWithAfterARestart()
    {
        var path = Path.Combine(_dir, "laps.json");
        // A lap from before this was kept still loads
        File.WriteAllText(path, """{"5/dry":[{"Ms":76000,"S1":1,"S2":2,"Date":"2026-12-25"}]}""");
        var with = DrivenWith.Phone;
        using (var rx = new TelemetryReceiver(0, null, new LapHistory(path)) { Driving = () => with })
        {
            rx.HandleSafely(StatusPacket(16));
            CompleteLap(rx, 13, 76204);
        }
        with = DrivenWith.Gamepad;
        using (var rx = new TelemetryReceiver(0, null, new LapHistory(path)) { Driving = () => with })
        {
            rx.HandleSafely(StatusPacket(16));
            CompleteLap(rx, 13, 76100);
        }
        Assert.Equal([DrivenWith.Unknown, DrivenWith.Gamepad, DrivenWith.Phone], new LapHistory(path).Get(5).Dry.Select(l => l.With));
    }

    [Fact]
    public void WetTimeTrialLapGoesIntoWetList()
    {
        var laps = new LapHistory(Path.Combine(_dir, "laps.json"));
        using var rx = new TelemetryReceiver(0, null, laps);
        rx.HandleSafely(StatusPacket(8));                       // full wets
        CompleteLap(rx, 13, 95000);

        Assert.Empty(laps.Get(5).Dry);
        Assert.Equal(95000u, Assert.Single(laps.Get(5).Wet).Ms);
    }

    [Theory]
    [InlineData((byte)1)]   // practice
    [InlineData((byte)9)]   // qualifying
    [InlineData((byte)10)]  // race
    public void OnlyTimeTrialRecorded(byte sessionType)
    {
        var laps = new LapHistory(Path.Combine(_dir, "laps.json"));
        using var rx = new TelemetryReceiver(0, null, laps);
        CompleteLap(rx, sessionType, 76204);

        Assert.Empty(laps.All());
    }
}
