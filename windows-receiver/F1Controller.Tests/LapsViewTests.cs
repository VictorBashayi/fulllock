using F1Controller.UI;
using F1Controller.Validation;

namespace F1Controller.Tests;

public class LapsViewTests
{
    // Bahrain, 1 January 2027: laps 7 to 11, with the stop between 8 and 9
    private static RaceLap Lap(int n, uint s1, uint s2, uint s3, PitLap pit = PitLap.None, bool invalid = false) => new(n, s1 + s2 + s3, s1, s2, s3, pit, invalid);
    private static RaceLog Race(params RaceLap[] laps) => new(new DateTime(2027, 1, 1, 20, 12, 29), 3, true, 1, laps, []);
    private static readonly RaceLap[] Bahrain =
    [
        Lap(7, 29525, 40781, 23050), Lap(8, 30879, 39973, 24960, PitLap.In), Lap(9, 50418, 39614, 22519, PitLap.Out),
        Lap(10, 29742, 40240, 22595), Lap(11, 29311, 40161, 23200),
    ];

    [Fact]
    public void RaceIsNewestLapFirstAgainstTheBest()
    {
        var v = LapsView.Of(Race(Bahrain));
        Assert.Equal("Bahrain", v.Title);
        Assert.Equal("Race, 5 laps, 1 stop", v.Detail);
        Assert.Equal("1:32.577", v.BestLap);
        Assert.Equal(["11", "10", "9", "8", "7"], v.Rows.Select(r => r.N));
        Assert.Equal(["+0.1", "Best lap", "Out of the pits", "Into the pits", "+0.8"], v.Rows.Select(r => r.Gap));
        Assert.Equal([false, true, false, false, false], v.Rows.Select(r => r.Best));
    }

    [Fact]
    public void BestSectorsSkipTheOnesInThePitLane()
    {
        // lap 9's sectors 2 and 3 count, its sector 1 doesn't
        Assert.Equal("1:31.444", LapsView.Of(Race(Bahrain)).BestSectors);
        var inLapShortcut = LapsView.Of(Race([.. Bahrain, Lap(12, 29900, 40000, 10000, PitLap.In)]));
        Assert.Equal("1:31.444", inLapShortcut.BestSectors);
    }

    [Fact]
    public void LapThatDidNotCountIsNeverTheBest()
    {
        var v = LapsView.Of(Race(Lap(2, 30000, 40000, 23000), Lap(3, 29000, 39000, 22000, invalid: true)));
        Assert.Equal("1:33.000", v.BestLap);
        Assert.Equal("-3.0, didn't count", v.Rows[0].Gap);
        Assert.False(v.Rows[0].BestS1);
    }

    [Fact]
    public void QuestionsSitUnderTheirLapAndTheOpenLapGetsItsOwnRow()
    {
        var race = Race(Bahrain) with { Finished = false, Asked = [new(10, "where can i improve", "Most in sector 3, 0.6."), new(12, "", "P3.")] };
        var v = LapsView.Of(race);
        Assert.Equal(("12", "Not finished"), (v.Rows[0].N, v.Rows[0].Gap));
        Assert.Equal(new AskedRow("Radio question", "P3."), Assert.Single(v.Rows[0].Asked));
        Assert.Equal(new AskedRow("Where can I improve", "Most in sector 3, 0.6."), Assert.Single(v.Rows.Single(r => r.N == "10").Asked));
    }

    [Fact]
    public void TimeToFindAveragesTheCleanLaps()
    {
        // laps 7, 10, 11 average 29526, 40394, 22948 against 29311, 39614, 22519
        Assert.Equal(["Sector 2, 0.8", "Sector 3, 0.4", "Sector 1, 0.2"], LapsView.TimeToFind(Race(Bahrain)));
        Assert.Empty(LapsView.TimeToFind(Race(Bahrain[..4])));
    }

    [Fact]
    public void RaceWithoutSectorsOrBestStillShows()
    {
        var v = LapsView.Of(Race(new RaceLap(4, 95000, 0, 0, 0, PitLap.In)));
        Assert.Equal(("–", "–", "–"), (v.BestLap, v.BestSectors, v.Rows[0].S1));
    }

    [Fact]
    public void TimeTrialShowsDryThenWet()
    {
        LapHistory.Lap T(uint ms, ushort s1, ushort s2) => new(ms, s1, s2, new DateOnly(2026, 12, 25));
        var v = LapsView.Of(new LapHistory.TrackLaps(17, [T(63894, 16043, 28397), T(64053, 15921, 28593)], [T(80000, 0, 0)]));
        Assert.Equal("Austria", v.Title);
        Assert.Equal(["Dry", "", "Wet"], v.Rows.Select(r => r.Section));
        Assert.Equal(["Best lap", "+0.159", "Best lap"], v.Rows.Select(r => r.Gap));
        Assert.Equal("25 Dec 2026", v.Rows[0].Date);
        Assert.Equal("1:03.772", v.BestSectors); // 15921 + 28397 + 19454
    }
}
