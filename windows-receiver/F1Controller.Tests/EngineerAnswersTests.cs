using System.Text;
using F1Controller.Engineer;
using F1Controller.Validation;

namespace F1Controller.Tests;

public class EngineerAnswersTests
{
    /// <summary>A race snapshot whose car status has arrived (mediums, 11 laps old).</summary>
    private static RaceSnapshot Snap(RaceSnapshot? s = null, byte compound = 17, byte age = 11,
        Func<RaceInfo, RaceInfo>? timing = null)
    {
        s ??= Snapshots.Make();
        var race = s.Race with { TyreCompound = compound, TyreAgeLaps = age };
        if (timing != null) race = race with { Timing = timing(race.Timing) };
        return s with { Race = race };
    }

    private static string Ask(Topic topic, RaceSnapshot s, Target target = Target.None, GapTrend? trend = null)
    {
        var text = EngineerAnswers.Answer(new Question(1, (byte)topic, (byte)target), s, trend ?? new GapTrend());
        Assert.True(Encoding.UTF8.GetByteCount(text) <= 120, text);
        return text;
    }

    [Fact]
    public void Gap()
    {
        var s = Snap(Snapshots.Make(position: 6, gapAhead: 1800, gapBehind: 900));
        Assert.Equal("1.8 to the car ahead.", Ask(Topic.Gap, s, Target.Ahead));
        Assert.Equal("0.9 to the car behind.", Ask(Topic.Gap, s, Target.Behind));
        Assert.Equal("You're leading, nobody ahead.", Ask(Topic.Gap, Snap(Snapshots.Make(position: 1, carAhead: -1)), Target.Ahead));
        Assert.Equal("Nobody behind you.", Ask(Topic.Gap, Snap(Snapshots.Make(position: 20, carBehind: -1)), Target.Behind));
        Assert.Equal("The car ahead is in the pits.", Ask(Topic.Gap, Snap(Snapshots.Make(position: 6, aheadInPit: true)), Target.Ahead));
        Assert.Equal("The car behind is in the pits.", Ask(Topic.Gap, Snap(Snapshots.Make(position: 6, behindInPit: true)), Target.Behind));
        Assert.Equal("I don't have that gap.", Ask(Topic.Gap, Snap(Snapshots.Make(position: 6)), Target.Ahead));
        Assert.Equal("I don't have that gap.", Ask(Topic.Gap, Snap(Snapshots.Make(position: 0, gapAhead: 500)), Target.Ahead));
        // Distance-based gaps mean nothing outside a race
        Assert.Equal("I don't have that gap.", Ask(Topic.Gap, Snap(Snapshots.Make(position: 6, gapAhead: 1800, isRace: false)), Target.Ahead));
    }

    private static GapTrend Trend(int first, int second, byte position = 6)
    {
        var trend = new GapTrend();
        trend.Update(Snapshots.Make(t: 100, lap: 1, position: position, gapAhead: first, gapBehind: first));
        trend.Update(Snapshots.Make(t: 190, lap: 2, position: position, gapAhead: first, gapBehind: first));
        trend.Update(Snapshots.Make(t: 280, lap: 3, position: position, gapAhead: second, gapBehind: second));
        return trend;
    }

    [Fact]
    public void Catching()
    {
        var s = Snap(Snapshots.Make(position: 6));
        Assert.Equal("You're catching the car ahead, 0.3 a lap.", Ask(Topic.Catching, s, Target.Ahead, Trend(2000, 1700)));
        Assert.Equal("The car ahead is pulling away, 0.3 a lap.", Ask(Topic.Catching, s, Target.Ahead, Trend(1700, 2000)));
        Assert.Equal("The car behind is closing, 0.3 a lap.", Ask(Topic.Catching, s, Target.Behind, Trend(2000, 1700)));
        Assert.Equal("You're pulling away from the car behind, 0.3 a lap.", Ask(Topic.Catching, s, Target.Behind, Trend(1700, 2000)));
        Assert.Equal("The gap is steady.", Ask(Topic.Catching, s, Target.Ahead, Trend(2000, 1960)));
        Assert.Equal("Too early to say, ask me in 15 seconds.", Ask(Topic.Catching, s, Target.Ahead));
        Assert.Equal("You're leading, nobody ahead.", Ask(Topic.Catching, Snap(Snapshots.Make(position: 1)), Target.Ahead));
        Assert.Equal("Nobody behind you.", Ask(Topic.Catching, Snap(Snapshots.Make(position: 20, carBehind: -1)), Target.Behind));
        Assert.Equal("The car ahead is in the pits.", Ask(Topic.Catching, Snap(Snapshots.Make(position: 6, aheadInPit: true)), Target.Ahead));
    }

    [Fact]
    public void CatchingBeforeTwoLapStartsUsesTheTimeBehindThisCar()
    {
        var s = Snap(Snapshots.Make(position: 6));
        GapTrend After(float seconds, int from, int to)
        {
            var trend = new GapTrend();
            trend.Update(Snapshots.Make(t: 90, position: 6, gapAhead: 9000, gapBehind: 9000, carAhead: 3, carBehind: 4));
            trend.Update(Snapshots.Make(t: 100, position: 6, gapAhead: from, gapBehind: from));
            trend.Update(Snapshots.Make(t: 100 + seconds, position: 6, gapAhead: to, gapBehind: to));
            return trend;
        }
        Assert.Equal("You've gained 0.3 on the car ahead in the last 40 seconds.", Ask(Topic.Catching, s, Target.Ahead, After(40, 2000, 1700)));
        Assert.Equal("You've lost 0.3 to the car ahead in the last 40 seconds.", Ask(Topic.Catching, s, Target.Ahead, After(40, 1700, 2000)));
        Assert.Equal("The car behind has gained 0.3 in the last 40 seconds.", Ask(Topic.Catching, s, Target.Behind, After(40, 2000, 1700)));
        Assert.Equal("You've pulled 0.3 on the car behind in the last 40 seconds.", Ask(Topic.Catching, s, Target.Behind, After(40, 1700, 2000)));
        Assert.Equal("The gap is steady.", Ask(Topic.Catching, s, Target.Ahead, After(40, 2000, 2000)));
        Assert.Equal("Too early to say, ask me in 15 seconds.", Ask(Topic.Catching, s, Target.Ahead, After(14, 2000, 1700)));
        var lost = After(40, 2000, 1700);
        lost.Update(Snapshots.Make(t: 141, position: 6));  // the gap dropped out
        Assert.Null(lost.Recent(Target.Ahead));
    }

    [Fact]
    public void PitWindow()
    {
        RaceSnapshot At(byte lap, byte ideal = 18, byte latest = 23) =>
            Snapshots.Make(lap: lap) with { PitIdealLap = ideal, PitLatestLap = latest };
        Assert.Equal("Not this lap. Box on lap 18, latest is lap 23.", Ask(Topic.PitWindow, At(12)));
        Assert.Equal("Not this lap. Box next lap, latest is lap 23.", Ask(Topic.PitWindow, At(17)));
        Assert.Equal("Yes, box this lap, latest is lap 23.", Ask(Topic.PitWindow, At(18)));
        Assert.Equal("Yes, box this lap.", Ask(Topic.PitWindow, At(18, latest: 18)));
        Assert.Equal("The window's open, box any lap up to 23.", Ask(Topic.PitWindow, At(20)));
        Assert.Equal("Box this lap, it's the end of the window.", Ask(Topic.PitWindow, At(23)));
        Assert.Equal("Box this lap, it's the end of the window.", Ask(Topic.PitWindow, At(25)));
        Assert.Equal("No more stops planned.", Ask(Topic.PitWindow, At(25, 0, 0)));
        Assert.Equal("You're in the pits.", Ask(Topic.PitWindow, Snapshots.Make(pitStatus: 1)));
        Assert.Equal("The race is over.", Ask(Topic.PitWindow, Snapshots.Make(finished: true)));
        Assert.Equal("No pit stops to plan in this session.", Ask(Topic.PitWindow, Snapshots.Make(isRace: false)));
    }

    [Fact]
    public void PitRejoin()
    {
        RaceSnapshot At(byte position, byte rejoin, byte sc = 0) => Snapshots.Make(position: position, sc: sc) with { PitRejoin = rejoin };
        Assert.Equal("Box now and you're out around P6, losing about 5 places.", Ask(Topic.PitRejoin, At(1, 6)));
        Assert.Equal("Box now and you're out around P6, losing about 1 place.", Ask(Topic.PitRejoin, At(5, 6)));
        Assert.Equal("Box now and you're out around P6.", Ask(Topic.PitRejoin, At(6, 6)));
        Assert.EndsWith(" Could be better under the safety car.", Ask(Topic.PitRejoin, At(1, 6, sc: 1)));
        Assert.Equal("I don't have that yet.", Ask(Topic.PitRejoin, At(1, 0)));
        Assert.Equal("You're in the pits.", Ask(Topic.PitRejoin, Snapshots.Make(pitStatus: 2)));
    }

    [Fact]
    public void OtherCarsTyres()
    {
        var s = Snapshots.Make(position: 6) with { TyreAhead = new CarTyre(17, 8), TyreBehind = new CarTyre(18, 1) };
        Assert.Equal("The car ahead is on mediums, 8 laps old.", Ask(Topic.CarTyres, s, Target.Ahead));
        Assert.Equal("The car behind is on hards, 1 lap old.", Ask(Topic.CarTyres, s, Target.Behind));
        Assert.Equal("I don't have their tyres.", Ask(Topic.CarTyres, Snapshots.Make(position: 6), Target.Ahead));
        Assert.Equal("You're leading, nobody ahead.", Ask(Topic.CarTyres, Snapshots.Make(carAhead: -1), Target.Ahead));
    }

    [Fact]
    public void PenaltiesAndWarnings()
    {
        string With(byte seconds, byte warnings, byte serve = 0) => Ask(Topic.Penalties,
            Snap(timing: t => t with { PenaltySeconds = seconds, Warnings = warnings, PenaltiesToServe = serve }));
        Assert.Equal("No penalties, no warnings.", With(0, 0));
        Assert.Equal("No penalties, 1 warning.", With(0, 1));
        Assert.Equal("5 seconds of penalties, 3 warnings.", With(5, 3));
        Assert.Equal("You have a penalty to serve in the pits. No time penalties, 2 warnings.", With(0, 2, 1));
    }

    [Fact]
    public void OneWheel()
    {
        var s = Snap(Snapshots.Make(wear: new byte[] { 41, 30, 20, 10 }, temps: new byte[] { 98, 96, 101, 99 }));
        Assert.Equal("Front left is 10 percent worn.", Ask(Topic.Tyres, Snap(Snapshots.Make(temps: new byte[4])), Target.FrontLeft));
        Assert.Equal("Rear right is 99 degrees.", Ask(Topic.TyreTemps, s, Target.RearRight));
        Assert.Equal("Front left is 41 percent worn, 98 degrees.", Ask(Topic.Tyres, s, Target.FrontLeft));
    }

    [Fact]
    public void TrendAveragesTheLastThreeLaps()
    {
        var trend = new GapTrend();
        int[] gaps = { 9000, 5000, 4000, 3800, 3500 };
        for (byte lap = 1; lap <= gaps.Length; lap++)
        {
            trend.Update(Snapshots.Make(t: lap * 90, lap: lap, gapAhead: gaps[lap - 1]));
            // the first sample is the first lap start, so lap 2 has no full lap of history yet
            if (lap <= 2) Assert.Null(trend.PerLapMs(Target.Ahead));
        }
        Assert.Equal(-500, trend.PerLapMs(Target.Ahead));   // 5000 → 3500 over 3 laps
        Assert.Null(trend.PerLapMs(Target.Behind));
    }

    [Fact]
    public void TrendResets()
    {
        RaceSnapshot At(float t, byte lap, int carAhead = 7, ulong uid = 1) =>
            Snapshots.Make(t: t, lap: lap, gapAhead: 2000, carAhead: carAhead) with { SessionUid = uid };
        GapTrend Built()
        {
            var trend = Trend(2000, 1700);
            Assert.NotNull(trend.PerLapMs(Target.Ahead));
            return trend;
        }

        var g = Built();
        g.Update(At(281, 3, carAhead: 9));          // another car ahead
        Assert.Null(g.PerLapMs(Target.Ahead));
        Assert.NotNull(g.PerLapMs(Target.Behind));

        g = Built();
        g.Update(At(1, 1, uid: 2));                 // new session
        Assert.Null(g.PerLapMs(Target.Ahead));

        g = Built();
        g.Update(At(200, 2));                       // flashback
        Assert.Null(g.PerLapMs(Target.Ahead));

        g = Built();
        g.Update(At(279.5f, 2));                    // packet out of order: ignored
        Assert.NotNull(g.PerLapMs(Target.Ahead));

        g.Reset();
        Assert.Null(g.PerLapMs(Target.Ahead));
    }

    [Fact]
    public void PositionAndLapsLeft()
    {
        Assert.Equal("P6.", Ask(Topic.Position, Snap(Snapshots.Make(position: 6))));
        Assert.Equal("No race data right now.", Ask(Topic.Position, Snap(Snapshots.Make(position: 0))));
        Assert.Equal("Lap 12 of 29, 17 to go after this one.", Ask(Topic.LapsLeft, Snap(Snapshots.Make(lap: 12, totalLaps: 29))));
        Assert.Equal("This is the last lap.", Ask(Topic.LapsLeft, Snap(Snapshots.Make(lap: 29, totalLaps: 29))));
        Assert.Equal("No race distance in this session.", Ask(Topic.LapsLeft, Snap(Snapshots.Make(isRace: false))));
        Assert.Equal("No race distance in this session.", Ask(Topic.LapsLeft, Snap(Snapshots.Make(totalLaps: 0))));
        Assert.Equal("The race is over.", Ask(Topic.LapsLeft, Snap(Snapshots.Make(lap: 29, totalLaps: 29, finished: true))));
        Assert.Equal("The race is over.", Ask(Topic.LapsLeft, Snap(Snapshots.Make(lap: 12, totalLaps: 29, finished: true))));
        Assert.Equal("The race is over.", Ask(Topic.LapsLeft, Snap(Snapshots.Make(lap: 30, totalLaps: 29))));
        Assert.Equal("No race distance in this session.", Ask(Topic.LapsLeft, Snap(Snapshots.Make(isRace: false, finished: true))));
    }

    [Fact]
    public void Tyres()
    {
        var s = Snap(Snapshots.Make(wear: new byte[] { 41, 30, 20, 10 }, temps: new byte[] { 98, 96, 101, 99 }));
        Assert.Equal("Mediums, 11 laps old. Worst is the front left, 41 percent worn.", Ask(Topic.Tyres, s));
        Assert.Equal("Fronts 98 and 96, rears 101 and 99.", Ask(Topic.TyreTemps, s));
        Assert.Equal("11 laps old.", Ask(Topic.TyreAge, s));
        Assert.Equal("1 lap old.", Ask(Topic.TyreAge, Snap(age: 1)));
        foreach (var (code, name) in new[] { (16, "Softs"), (18, "Hards"), (7, "Inters"), (8, "Wets"), (99, "Tyres") })
            Assert.StartsWith(name + ", 1 lap old.", Ask(Topic.Tyres, Snap(compound: (byte)code, age: 1)));
        Assert.Equal("I don't have the tyre data.", Ask(Topic.Tyres, Snap(compound: 0)));
        Assert.Equal("I don't have the tyre data.", Ask(Topic.TyreAge, Snap(compound: 0)));
        Assert.Equal("I don't have the tyre data.", Ask(Topic.TyreTemps, Snap(Snapshots.Make(temps: new byte[4]))));
    }

    [Fact]
    public void LapTimes()
    {
        var s = Snap(Snapshots.Make(lastLapMs: 91204, bestLapMs: 90007));
        Assert.Equal("1:31.204.", Ask(Topic.LastLap, s));
        Assert.Equal("1:30.007.", Ask(Topic.BestLap, s));
        Assert.Equal("No lap time yet.", Ask(Topic.LastLap, Snap()));
        Assert.Equal("No lap time yet.", Ask(Topic.BestLap, Snap()));
    }

    [Fact]
    public void SectorLoss()
    {
        RaceSnapshot Laps(uint s1, uint s2, uint s3) => Snap(timing: t => t with
        {
            LastS1 = s1, LastS2 = s2, LastS3 = s3, MyBestS1 = 30000, MyBestS2 = 30000, MyBestS3 = 30000,
        });
        Assert.Equal("Most in sector 2, 0.4. Then sector 1, 0.1.", Ask(Topic.SectorLoss, Laps(30100, 30400, 30040)));
        Assert.Equal("Most in sector 3, 0.2.", Ask(Topic.SectorLoss, Laps(29000, 30000, 30200)));
        Assert.Equal("Nothing lost, that matched your best sectors.", Ask(Topic.SectorLoss, Laps(30049, 29900, 30000)));
        Assert.Equal("I need a full lap first.", Ask(Topic.SectorLoss, Snap()));
        Assert.Equal("I need a full lap first.", Ask(Topic.SectorLoss, Laps(0, 0, 0)));
    }

    [Fact]
    public void FuelAndBattery()
    {
        Assert.Equal("Fuel's good, 0.4 laps spare.", Ask(Topic.Fuel, Snap(Snapshots.Make(fuel: 0.4f))));
        Assert.Equal("Short by 0.3 laps, lift and coast.", Ask(Topic.Fuel, Snap(Snapshots.Make(fuel: -0.3f))));
        Assert.Equal("Fuel's good, 0.0 laps spare.", Ask(Topic.Fuel, Snap(Snapshots.Make(fuel: -0.04f))));
        Assert.Equal("I don't have the fuel level.", Ask(Topic.Fuel, Snap(compound: 0)));
        Assert.Equal("I don't have the fuel level.", Ask(Topic.Fuel, Snap(Snapshots.Make(fuel: float.NaN))));
        Assert.Equal("Battery at 62 percent.", Ask(Topic.Battery, Snap() with { ErsPercent = 62 }));
        Assert.Equal("I don't have the battery level.", Ask(Topic.Battery, Snap()));
    }

    [Fact]
    public void FlagsInOrderOfPriority()
    {
        Assert.Equal("Safety car is out.", Ask(Topic.Flags, Snapshots.Make(sc: 1, fiaFlag: 4)));
        Assert.Equal("Virtual safety car.", Ask(Topic.Flags, Snapshots.Make(sc: 2, fiaFlag: 4)));
        Assert.Equal("Red flag.", Ask(Topic.Flags, Snapshots.Make(fiaFlag: 4)));
        Assert.Equal("Yellow flag.", Ask(Topic.Flags, Snapshots.Make(fiaFlag: 3)));
        Assert.Equal("Blue flag.", Ask(Topic.Flags, Snapshots.Make(fiaFlag: 2)));
        Assert.Equal("Track is clear.", Ask(Topic.Flags, Snapshots.Make(sc: 3, fiaFlag: 1)));
        Assert.Equal("I don't have the flags yet.", Ask(Topic.Flags, Snapshots.Make(fiaFlag: -1)));
        Assert.Equal("Safety car is out.", Ask(Topic.Flags, Snapshots.Make(sc: 1, fiaFlag: -1)));
    }

    [Fact]
    public void Rain()
    {
        Assert.Equal("It's raining.", Ask(Topic.Rain, Snapshots.Make(weather: 3, rainIn: 0)));
        Assert.Equal("Rain any minute now.", Ask(Topic.Rain, Snapshots.Make(rainIn: 0)));
        Assert.Equal("Rain in about 1 minute.", Ask(Topic.Rain, Snapshots.Make(rainIn: 1)));
        Assert.Equal("Rain in about 9 minutes.", Ask(Topic.Rain, Snapshots.Make(rainIn: 9)));
        Assert.Equal("No rain in the forecast.", Ask(Topic.Rain, Snapshots.Make(weather: 2)));
    }

    [Fact]
    public void DamageBiggestFirst()
    {
        Assert.Equal("Front wing 30 percent, floor 10 percent.",
            Ask(Topic.Damage, Snapshots.Make(damage: new Damage(30, 0, 10, 0, 0))));
        Assert.Equal("Sidepod 50 percent, front wing 20 percent.",
            Ask(Topic.Damage, Snapshots.Make(damage: new Damage(20, 0, 0, 0, 50))));
        Assert.Equal("No damage.", Ask(Topic.Damage, Snapshots.Make()));
    }

    [Fact]
    public void Summary()
    {
        var s = Snap(Snapshots.Make(position: 6, gapAhead: 1800, gapBehind: 900, wear: new byte[] { 41, 0, 0, 0 }, fuel: 0.4f));
        Assert.Equal("P6. 1.8 ahead, 0.9 behind. Mediums, worst 41 percent. Fuel 0.4 spare.", Ask(Topic.Summary, s));
        Assert.Equal("P1. 0.9 behind. Mediums, worst 10 percent. Fuel 0.3 short.",
            Ask(Topic.Summary, Snap(Snapshots.Make(gapBehind: 900, fuel: -0.3f))));
        Assert.Equal("P6.", Ask(Topic.Summary, Snap(Snapshots.Make(position: 6), compound: 0)));
        Assert.Equal("No race data right now.", Ask(Topic.Summary, Snap(Snapshots.Make(position: 0), compound: 0)));
    }

    [Fact]
    public void UnknownTopic()
    {
        Assert.Equal("I can't answer that one yet.", Ask((Topic)0, Snap()));
        Assert.Equal("I can't answer that one yet.", Ask((Topic)200, Snap()));
    }

    [Fact]
    public void WorstCaseValuesStayWithin120Bytes()
    {
        var s = Snapshots.Make(position: 22, lap: 254, totalLaps: 255, gapAhead: int.MaxValue, gapBehind: int.MaxValue,
            lastLapMs: uint.MaxValue, bestLapMs: uint.MaxValue, fuel: float.MinValue, rainIn: int.MaxValue,
            wear: new byte[] { 100, 100, 100, 100 }, temps: new byte[] { 255, 255, 255, 255 },
            damage: new Damage(100, 100, 100, 100, 100)) with
        {
            PitIdealLap = 255, PitLatestLap = 255, PitRejoin = 255, SafetyCar = 2,
            TyreAhead = new(17, 255), TyreBehind = new(17, 255),
        };
        s = Snap(s, age: 255, timing: t => t with
        {
            LastS1 = uint.MaxValue, LastS2 = uint.MaxValue, LastS3 = uint.MaxValue, MyBestS1 = 1, MyBestS2 = 1, MyBestS3 = 1,
            PenaltySeconds = 255, Warnings = 255, PenaltiesToServe = 255,
        }) with { ErsPercent = 100 };
        foreach (var topic in Enum.GetValues<Topic>())
        foreach (var target in Enum.GetValues<Target>())
            Ask(topic, s, target, Trend(int.MaxValue, 0, position: 22));   // Ask asserts the length
    }
}
