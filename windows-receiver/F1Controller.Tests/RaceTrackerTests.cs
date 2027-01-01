using F1Controller.Validation;

namespace F1Controller.Tests;

public class RaceTrackerTests
{
    private const int Header = 24;
    private const int Entry = 43;

    private static void Car(byte[] buf, int idx, byte position, byte pitStatus, byte pitStops = 0)
    {
        int o = Header + idx * Entry;
        buf[o + 24] = position;
        buf[o + 25] = 5;          // lap
        buf[o + 26] = pitStatus;
        buf[o + 27] = pitStops;
        buf[o + 36] = 2;          // active
    }

    private static byte[] PlayerLap(byte lap, uint lastLapMs, bool invalid = false, byte driverStatus = 1,
        byte sector = 0, ushort s1 = 0, ushort s2 = 0, byte pit = 0)
    {
        var buf = new byte[Header + 22 * Entry];
        Car(buf, 0, position: 1, pitStatus: 0);
        int o = Header;
        buf[o + 25] = lap;
        buf[o + 26] = pit;
        buf[o + 29] = (byte)(invalid ? 1 : 0);
        buf[o + 35] = driverStatus;
        buf[o + 28] = sector;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(o + 8), s1);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(o + 10), s2);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(o), lastLapMs);
        return buf;
    }

    [Fact]
    public void FlashbackKeepsBestLapRestartClearsIt()
    {
        var tracker = new RaceTracker();
        tracker.Process(PlayerLap(1, 0), Header, 0, 50f);
        tracker.Process(PlayerLap(2, 80000), Header, 0, 90f);
        Assert.Equal(80000u, tracker.Info.BestLapMs);

        tracker.Process(PlayerLap(2, 80000), Header, 0, 60f);   // flashback 30 s
        Assert.Equal(80000u, tracker.Info.BestLapMs);

        tracker.Process(PlayerLap(1, 0), Header, 0, 2f);        // restart: clock back near zero
        Assert.Equal(0u, tracker.Info.BestLapMs);
    }

    [Fact]
    public void ReadsPitStatusAndNeighboursInPit()
    {
        var buf = new byte[Header + 22 * Entry];
        Car(buf, 0, position: 2, pitStatus: 1, pitStops: 1);  // player
        Car(buf, 1, position: 1, pitStatus: 2);
        Car(buf, 2, position: 3, pitStatus: 0);

        var tracker = new RaceTracker();
        tracker.Process(buf, Header, 0, 100f);

        Assert.Equal(1, tracker.Info.PitStatus);
        Assert.Equal(1, tracker.Info.NumPitStops);
        Assert.True(tracker.Info.CarAheadInPit);
        Assert.False(tracker.Info.CarBehindInPit);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-5f)]
    [InlineData(1e30f)]
    public void LapDistanceNonFiniteOrNegativeDoesNotThrow(float lapDistance)
    {
        var buf = PlayerLap(1, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(Header + 12), lapDistance);

        var tracker = new RaceTracker();
        tracker.Process(buf, Header, 0, 50f);

        Assert.Null(tracker.Info.DeltaMs);
    }

    private static List<uint> Laps(RaceTracker t)
    {
        var laps = new List<uint>();
        t.OnPlayerLapCompleted += (ms, _, _) => laps.Add(ms);
        return laps;
    }

    /// <summary>Drives sectors 1 and 2 of <paramref name="lap"/> so a crossing has real sector times behind it.</summary>
    private static float Sectors(RaceTracker t, byte lap, float time, bool invalid = false, byte status = 1)
    {
        t.Process(PlayerLap(lap, 0, invalid, status, sector: 1, s1: 25000), Header, 0, time + 25);
        t.Process(PlayerLap(lap, 0, invalid, status, sector: 2, s1: 25000, s2: 30000), Header, 0, time + 55);
        return time + 55;
    }

    [Fact]
    public void LapCompleteRaisesEvent()
    {
        var tracker = new RaceTracker();
        var laps = Laps(tracker);
        tracker.Process(PlayerLap(1, 0), Header, 0, 50f);
        tracker.Process(PlayerLap(2, 0), Header, 0, 51f);        // out-lap crossing, no time yet
        Assert.Empty(laps);
        float t = Sectors(tracker, 2, 51f);
        tracker.Process(PlayerLap(3, 80000), Header, 0, t + 20);
        t = Sectors(tracker, 3, t + 20);
        tracker.Process(PlayerLap(4, 82000), Header, 0, t + 20); // slower valid lap still raises
        Assert.Equal(new uint[] { 80000, 82000 }, laps);
    }

    [Fact]
    public void InvalidLapDoesNotRaise()
    {
        var tracker = new RaceTracker();
        var laps = Laps(tracker);
        tracker.Process(PlayerLap(2, 0), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f, invalid: true);   // flag set before the crossing
        tracker.Process(PlayerLap(3, 80000), Header, 0, t + 20);
        Assert.Empty(laps);
    }

    [Fact]
    public void OutLapDoesNotRaise()
    {
        var tracker = new RaceTracker();
        var laps = Laps(tracker);
        tracker.Process(PlayerLap(2, 0, driverStatus: 3), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f, status: 3);        // still an out-lap at the line
        tracker.Process(PlayerLap(3, 80000), Header, 0, t + 20);
        Assert.Empty(laps);
    }

    [Fact]
    public void LapNumberDropDoesNotRaise()
    {
        var tracker = new RaceTracker();
        var laps = Laps(tracker);
        tracker.Process(PlayerLap(5, 0), Header, 0, 50f);
        float t = Sectors(tracker, 5, 50f);
        tracker.Process(PlayerLap(2, 80000), Header, 0, t + 20);
        Assert.Empty(laps);
    }

    [Fact]
    public void PartialLapWithoutSectorTimesDoesNotRaise()
    {
        // e.g. a Time Trial restart that steps the lap number while still "flying": a short time, no S1/S2
        var tracker = new RaceTracker();
        var laps = Laps(tracker);
        tracker.Process(PlayerLap(2, 0), Header, 0, 50f);
        tracker.Process(PlayerLap(3, 12000), Header, 0, 70f);
        Assert.Empty(laps);
    }

    [Fact]
    public void ThrowingSubscriberDoesNotFreezeInfoOrRefire()
    {
        var tracker = new RaceTracker();
        int calls = 0;
        tracker.OnPlayerLapCompleted += (_, _, _) => { calls++; throw new InvalidOperationException("boom"); };
        tracker.Process(PlayerLap(2, 0), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f);
        Assert.Throws<InvalidOperationException>(() => tracker.Process(PlayerLap(3, 80000), Header, 0, t + 20));
        Assert.Equal(3, tracker.Info.CurrentLap);
        tracker.Process(PlayerLap(3, 80000), Header, 0, t + 21);
        Assert.Equal(1, calls);
    }

    [Fact]
    public void LapCompleteCarriesSectorTimes()
    {
        var tracker = new RaceTracker();
        (uint, ushort, ushort)? got = null;
        tracker.OnPlayerLapCompleted += (ms, s1, s2) => got = (ms, s1, s2);
        tracker.Process(PlayerLap(2, 0), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f);
        tracker.Process(PlayerLap(3, 80000), Header, 0, t + 20);
        Assert.Equal(((uint)80000, (ushort)25000, (ushort)30000), got);
    }

    [Fact]
    public void LastAndBestSectorsAreSetByAWholeLapAndClearedByAPartialOne()
    {
        var tracker = new RaceTracker();
        tracker.Process(PlayerLap(2, 0), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f);
        tracker.Process(PlayerLap(3, 80000), Header, 0, t + 20);
        var i = tracker.Info;
        Assert.Equal((25000u, 30000u, 25000u), (i.LastS1, i.LastS2, i.LastS3));
        Assert.Equal((25000u, 30000u, 25000u), (i.MyBestS1, i.MyBestS2, i.MyBestS3));

        tracker.Process(PlayerLap(4, 12000), Header, 0, t + 40);     // no sector times: not a whole lap
        i = tracker.Info;
        Assert.Equal((0u, 0u, 0u), (i.LastS1, i.LastS2, i.LastS3));
        Assert.Equal((25000u, 30000u, 25000u), (i.MyBestS1, i.MyBestS2, i.MyBestS3));
    }

    [Fact]
    public void OutLapLeavesLastSectorsUnset()
    {
        var tracker = new RaceTracker();
        tracker.Process(PlayerLap(2, 0, driverStatus: 3), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f, status: 3);
        tracker.Process(PlayerLap(3, 80000), Header, 0, t + 20);
        Assert.Equal(0u, tracker.Info.LastS1);
    }

    /// <summary>Crosses into <paramref name="lap"/> with a time for the lap before it.</summary>
    private static void Cross(RaceTracker t, byte lap, float time, byte pit = 0, bool invalid = false) =>
        t.Process(PlayerLap(lap, 80000, invalid, driverStatus: 4, pit: pit), Header, 0, time);

    private static (uint, uint, uint) Last(RaceTracker t) => (t.Info.LastS1, t.Info.LastS2, t.Info.LastS3);

    private static readonly (uint, uint, uint) Whole = (25000u, 30000u, 25000u);
    private static readonly (uint, uint, uint) None = (0u, 0u, 0u);

    [Fact]
    public void RacePitLapIsNotAFullLapButStillCompletes()
    {
        var tracker = new RaceTracker();
        var laps = Laps(tracker);
        tracker.Process(PlayerLap(2, 0, driverStatus: 4), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f, status: 4);
        tracker.Process(PlayerLap(2, 0, driverStatus: 4, sector: 2, s1: 25000, s2: 30000, pit: 1), Header, 0, t + 10);
        Cross(tracker, 3, t + 20, pit: 1);               // the pit lane runs across the line
        Assert.Equal(None, Last(tracker));
        Assert.Single(laps);                             // PBs and lap history are as before

        t = Sectors(tracker, 3, t + 20, status: 4);      // left the pits early in this lap
        Cross(tracker, 4, t + 20);
        Assert.Equal(None, Last(tracker));

        t = Sectors(tracker, 4, t + 20, status: 4);
        Cross(tracker, 5, t + 20);
        Assert.Equal(Whole, Last(tracker));
    }

    [Fact]
    public void AnInvalidLapDrivenWholeStillHasItsSectors()
    {
        var tracker = new RaceTracker();
        var laps = Laps(tracker);
        tracker.Process(PlayerLap(2, 0), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f, invalid: true);
        Cross(tracker, 3, t + 20);
        Assert.Equal(Whole, Last(tracker));
        Assert.Empty(laps);
    }

    [Fact]
    public void FlashbackAcrossTheLineClearsLastSectorsAndLaterLapsSetThemAgain()
    {
        var tracker = new RaceTracker();
        tracker.Process(PlayerLap(2, 0, driverStatus: 4), Header, 0, 50f);
        float t = Sectors(tracker, 2, 50f, status: 4);
        Cross(tracker, 3, t + 20);                       // t + 20 = 125
        Assert.Equal(Whole, Last(tracker));

        tracker.Process(PlayerLap(2, 0, driverStatus: 4, sector: 2, s1: 25000, s2: 30000), Header, 0, 110f);
        Assert.Equal(None, Last(tracker));

        Cross(tracker, 3, 130f);                         // sectors were lost in the rewind
        Assert.Equal(None, Last(tracker));
        t = Sectors(tracker, 3, 130f, status: 4);
        Cross(tracker, 4, t + 20);
        Assert.Equal(Whole, Last(tracker));
    }

    [Fact]
    public void FlashbackWithinALapKeepsItsPitMark()
    {
        var tracker = new RaceTracker();
        tracker.Process(PlayerLap(2, 0, driverStatus: 4), Header, 0, 50f);
        tracker.Process(PlayerLap(3, 80000, driverStatus: 4, pit: 1), Header, 0, 100f);   // pit lane over the line
        tracker.Process(PlayerLap(3, 80000, driverStatus: 4), Header, 0, 115f);           // out of the pits
        tracker.Process(PlayerLap(3, 80000, driverStatus: 4), Header, 0, 105f);           // flashback, still sector 1
        float t = Sectors(tracker, 3, 105f, status: 4);
        Cross(tracker, 4, t + 20);
        Assert.Equal(None, Last(tracker));
    }
}
