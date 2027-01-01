using System.Buffers.Binary;
using System.Text;
using F1Controller.Engineer;
using F1Controller.Validation;

namespace F1Controller.Tests;

/// <summary>Questions about other cars, answered from packets laid out as the game sends them.</summary>
public class FieldTests
{
    private const int Me = 5;
    private const uint Lap = 90_000;

    /// <summary>Six cars, car i in P(i+1), a 5000 m lap. Car 5 is the player, car 4 the teammate, car 0 is out.</summary>
    private sealed class Packets
    {
        public readonly byte[] Session = New(1, 625), Laps = New(2, 22 * 43 + 2), People = New(4, 1 + 22 * 56),
            Telemetry = New(6, 22 * 60 + 3), Status = New(7, 22 * 47), Damage = New(10, 22 * 39);
        public readonly byte[][] History = new byte[6][];

        private static byte[] New(byte id, int body)
        {
            var p = new byte[24 + body];
            BinaryPrimitives.WriteUInt16LittleEndian(p, 2021);
            p[5] = id;
            p[6] = 1;
            p[22] = Me;
            return p;
        }

        public static void U16(byte[] p, int at, int v) => BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(24 + at), (ushort)v);
        public static void U32(byte[] p, int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(24 + at), v);
        public static void F32(byte[] p, int at, float v) => BinaryPrimitives.WriteSingleLittleEndian(p.AsSpan(24 + at), v);

        public Packets()
        {
            Session[24 + 1] = 30; Session[24 + 2] = 24; Session[24 + 6] = 10;
            U16(Session, 4, 5000); U16(Session, 9, 725);
            string[] names = { "NORRIS", "HAMILTON", "RÄIKKÖNEN", "RUSSELL", "BUTTON", "Player One" };
            byte[] drivers = { 54, 7, 6, 50, 109, 255 };
            for (int i = 0; i < 6; i++)
            {
                int l = i * 43, who = 1 + i * 56, st = i * 47;
                U32(Laps, l, Lap - (uint)(5 - i) * 300);
                F32(Laps, l + 12, 1000 - i * 50); F32(Laps, l + 16, 26000 - i * 50);
                Laps[24 + l + 24] = (byte)(i + 1); Laps[24 + l + 25] = 6; Laps[24 + l + 34] = (byte)(i + 3); Laps[24 + l + 36] = 2;
                People[24 + who] = (byte)(i == Me ? 0 : 1); People[24 + who + 1] = drivers[i];
                People[24 + who + 3] = (byte)(i >= 4 ? 104 : i); People[24 + who + 55] = 1;
                Encoding.UTF8.GetBytes(names[i]).CopyTo(People, 24 + who + 7);
                Status[24 + st + 26] = (byte)(i < 3 ? 17 : 16); Status[24 + st + 27] = 5;
                F32(Status, st + 29, 1_000_000 + i * 400_000);
                F32(Damage, i * 39, 20 + i);
                var h = History[i] = New(11, 7 + 1100 + 24);
                h[24] = (byte)i; h[24 + 1] = 6; h[24 + 2] = 1; h[24 + 3] = 5;
                for (int n = 0; n < 5; n++)
                {
                    U32(h, 7 + n * 11, Lap - (uint)(5 - i) * 300);
                    U16(h, 7 + n * 11 + 4, 30_000 - (5 - i) * 300); U16(h, 7 + n * 11 + 6, 40_000); U16(h, 7 + n * 11 + 8, 20_000);
                }
                h[24 + 1107] = 255; h[24 + 1107 + 2] = Status[24 + st + 26];
            }
            Laps[24 + 36] = 7;
        }

        public IEnumerable<byte[]> All() => new[] { Session, People, Telemetry, Status, Damage }.Concat(History).Append(Laps);

        public Field Field(int? gap = 1200)
        {
            var f = new Field { GapTo = _ => gap };
            foreach (var p in All()) f.Keep(p[5], p, Me);
            return f;
        }

        public RaceSnapshot Snapshot(int? gap = 1200, bool isRace = true) =>
            Snapshots.Make(lap: 6, position: 6, carAhead: 4, carBehind: -1, gapAhead: gap, lastLapMs: Lap, bestLapMs: Lap, isRace: isRace)
                with { Field = Field(gap), PitIdealLap = 8, PitLatestLap = 10 };
    }

    private static Target P(int p) => Target.PositionBase + (byte)p;
    private static Target Driver(int id) => Target.DriverBase + (byte)id;

    private static string Ask(Topic topic, RaceSnapshot s, Target target = Target.None) =>
        EngineerAnswers.Answer(new Question(1, (byte)topic, (byte)target), s, new GapTrend());

    [Fact]
    public void FindsTheCar()
    {
        var s = new Packets().Snapshot();
        Assert.StartsWith("Button, P5, 1.2 ahead. Softs, 5 laps old. Last lap 1:29.7.", Ask(Topic.CarReport, s, Target.Ahead));
        Assert.StartsWith("Button, P5", Ask(Topic.CarReport, s, Target.Teammate));
        Assert.StartsWith("Hamilton, P2", Ask(Topic.CarReport, s, P(2)));
        Assert.StartsWith("Hamilton, P2", Ask(Topic.CarReport, s, Driver(7)));
        Assert.StartsWith("Räikkönen, P3", Ask(Topic.CarReport, s, Driver(6)));
        Assert.Equal("That's you, you're P6.", Ask(Topic.CarReport, s, P(6)));
        Assert.Equal("Nobody in P9.", Ask(Topic.CarReport, s, P(9)));
        Assert.Equal("They're not in this race.", Ask(Topic.CarReport, s, Driver(9)));
        Assert.Equal("Nobody behind you.", Ask(Topic.CarPace, s, Target.Behind));
        Assert.Equal("Norris is out of the race.", Ask(Topic.CarPace, s, Target.Leader));
    }

    [Fact]
    public void GapToAnyCar()
    {
        var p = new Packets();
        var s = p.Snapshot();
        Assert.Equal("Hamilton is 1.2 ahead.", Ask(Topic.Gap, s, P(2)));
        // The car ahead asked for by name is still the car ahead
        Assert.Equal("1.2 to the car ahead.", Ask(Topic.Gap, s, Target.Teammate));
        // Out of reach of the measured gaps: 200 m of a 5000 m, 90 s lap
        Assert.Equal("Hamilton is about 4 seconds ahead.", Ask(Topic.Gap, p.Snapshot(gap: null), P(2)));
        Packets.F32(p.Laps, 43 + 16, 26000 + 5000);
        Assert.Equal("Hamilton is 1 lap ahead.", Ask(Topic.Gap, p.Snapshot(), P(2)));
        // Outside a race it's about lap times
        Assert.Equal("Hamilton's best is 1:28.8, 1.2 quicker than yours.", Ask(Topic.Gap, p.Snapshot(isRace: false), P(2)));
        Assert.Equal("12 minutes left.", Ask(Topic.LapsLeft, p.Snapshot(isRace: false)));
    }

    [Fact]
    public void RivalCars()
    {
        var p = new Packets();
        var s = p.Snapshot();
        Assert.Equal("Hamilton did a 1:28.8 last lap, 1.2 quicker than yours.", Ask(Topic.CarPace, s, P(2)));
        Assert.Equal("On lap 5 against Hamilton: lost 1.2 in sector 1.", Ask(Topic.CarSectors, s, P(2)));
        Assert.Equal("The car ahead has 65 percent battery, you have 75.", Ask(Topic.CarBattery, s, Target.Ahead));
        Assert.Equal("Hamilton is on mediums, 5 laps old, 21 percent worn.", Ask(Topic.CarTyres, s, P(2)));
        Assert.Equal("The car ahead hasn't stopped yet.", Ask(Topic.Stops, s, Target.Ahead));
        Assert.Equal("The car ahead has no penalties.", Ask(Topic.CarPenalties, s, Target.Ahead));
        Assert.Equal("The car ahead has no damage.", Ask(Topic.CarDamage, s, Target.Ahead));
        p.Laps[24 + 4 * 43 + 30] = 5;
        p.Damage[24 + 4 * 39 + 24] = 40;
        Assert.Equal("The car ahead has 5 seconds of penalties.", Ask(Topic.CarPenalties, s, Target.Ahead));
        Assert.Equal("The car ahead: front wing 40 percent.", Ask(Topic.CarDamage, s, Target.Ahead));
    }

    [Fact]
    public void PrivateDataIsNotReadAsZero()
    {
        var p = new Packets();
        p.People[24 + 1 + 4 * 56] = 0;
        p.People[24 + 1 + 4 * 56 + 55] = 0;
        var s = p.Snapshot();
        Assert.Equal("They keep their car data private.", Ask(Topic.CarBattery, s, Target.Ahead));
        Assert.Equal("They keep their car data private.", Ask(Topic.CarDamage, s, Target.Ahead));
        Assert.Equal("The car ahead is on softs, 5 laps old.", Ask(Topic.CarTyres, s, Target.Ahead));
    }

    [Fact]
    public void StopsAndStrategy()
    {
        var p = new Packets();
        var s = p.Snapshot();
        Assert.Equal("You haven't stopped yet.", Ask(Topic.Stops, s));
        Assert.Equal("1.2 to the car ahead, in undercut range. Softs, 5 laps old. Your window is laps 8 to 10.", Ask(Topic.Undercut, s, Target.Ahead));
        Assert.StartsWith("3.0 to the car ahead, too far for an undercut.", Ask(Topic.Undercut, p.Snapshot(gap: 3000)));
        Assert.Equal("You've only run softs, so you need a different dry tyre. 44 laps to go after this one.", Ask(Topic.NextTyre, s));
        Assert.Equal("Light rain, that's inters.", Ask(Topic.NextTyre, s with { Weather = 3 }));

        p.Laps[24 + Me * 43 + 27] = 1;
        var h = p.History[Me];
        h[24 + 2] = 2; h[24 + 1107] = 3; h[24 + 1107 + 3] = 255; h[24 + 1107 + 5] = 17;
        Assert.Equal("You've stopped once, on lap 3.", Ask(Topic.Stops, s));
        Assert.StartsWith("Free choice", Ask(Topic.NextTyre, s));
        Assert.Equal("4 of the 4 ahead have stopped less than you.", Ask(Topic.StopsAhead, s));
    }

    [Fact]
    public void WholeRace()
    {
        var s = new Packets().Snapshot();
        Assert.Equal("Norris has it, 1:28.5, 1.5 quicker than your best.", Ask(Topic.FastestLap, s));
        Assert.Equal("The others: 2 on mediums and 2 on softs.", Ask(Topic.FieldTyres, s));
        Assert.Equal("Started P8, now P6. Up 2.", Ask(Topic.Places, s));
        Assert.Equal("5 cars running. Norris is out.", Ask(Topic.CarsRunning, s));
        Assert.Equal("Next car on the road is Button, 50 metres ahead. Behind, Hamilton at 4800 metres.", Ask(Topic.Traffic, s));
        Assert.Equal("Track 30 degrees, air 24.", Ask(Topic.TrackTemp, s));
        Assert.Equal("No DRS right now. 1.2 to the car ahead.", Ask(Topic.Drs, s));
        Assert.Equal("1:30.0, your best. The car ahead did a 1:29.7.", Ask(Topic.Pace, s));
    }

    [Fact]
    public void StopTimesAreKeptAfterTheStop()
    {
        var p = new Packets();
        var f = p.Field();
        var stop = (byte[])p.Laps.Clone();
        stop[24 + Me * 43 + 37] = 1;
        Packets.U16(stop, Me * 43 + 38, 24_100);
        Packets.U16(stop, Me * 43 + 40, 2_600);
        f.Keep(2, stop, Me);
        f.Keep(2, p.Laps, Me);
        Assert.Equal("2.6 standing, 24.1 in the pit lane.", Ask(Topic.PitTime, p.Snapshot() with { Field = f }));
    }

    [Fact]
    public void AFlashbackOverTheLineKeepsTheSectors()
    {
        var s = new Packets().Snapshot();
        s = s with { Race = s.Race with { Timing = s.Race.Timing with { MyBestS1 = 29_000, MyBestS2 = 40_000, MyBestS3 = 20_000 } } };
        Assert.Equal("Most in sector 1, 1.0.", Ask(Topic.SectorLoss, s));
        Assert.Equal("Last lap's sectors: 30.0, 40.0, 20.0.", Ask(Topic.SectorTimes, s));
    }

    [Fact]
    public void GainsAreAgainstTheLapsBefore()
    {
        var p = new Packets();
        var h = p.History[Me];
        for (int n = 0; n < 5; n++) h[24 + 7 + n * 11 + 10] = 15;
        void Last(int s1, int s2) { Packets.U16(h, 7 + 4 * 11 + 4, s1); Packets.U16(h, 7 + 4 * 11 + 6, s2); Packets.U16(h, 7 + 4 * 11 + 8, 20_500); }
        Last(29_600, 39_800);
        Assert.Equal("Last lap you gained 0.4 in sector 1 and 0.2 in sector 2, against your best before.", Ask(Topic.SectorGain, p.Snapshot()));
        Last(30_300, 40_000);
        Assert.Equal("No gains last lap, but you matched your best in sector 2.", Ask(Topic.SectorGain, p.Snapshot()));
        Last(30_300, 40_200);
        Assert.Equal("No gains last lap. Closest was sector 2, 0.2 off your best.", Ask(Topic.SectorGain, p.Snapshot()));
        // Corner-cutting laps are nothing to compare with
        for (int n = 0; n < 4; n++) h[24 + 7 + n * 11 + 10] = 0;
        Assert.Equal("I need another full lap to compare with first.", Ask(Topic.SectorGain, p.Snapshot()));
        Assert.Equal("I need a full lap first.", Ask(Topic.SectorGain, Snapshots.Make()));
    }

    [Fact]
    public void ANewSessionForgetsTheOldCars()
    {
        var p = new Packets();
        var f = p.Field();
        var next = (byte[])p.Session.Clone();
        next[6] = 2;
        f.Keep(1, next, Me);
        Assert.Equal(0u, f.BestLapMs(1));
        Assert.Empty(f.Order());
    }

    /// <summary>Whatever is asked, with all, some or none of the packets in: a short answer and no exception.</summary>
    [Fact]
    public void EveryQuestionGetsAnAnswerThatFits()
    {
        var p = new Packets();
        for (int i = 0; i < 6; i++) Encoding.UTF8.GetBytes(new string('W', 40)).CopyTo(p.People, 24 + 1 + i * 56 + 7);
        var snaps = new List<RaceSnapshot> { p.Snapshot(), p.Snapshot(gap: null), p.Snapshot(isRace: false), Snapshots.Make(), Snapshots.Make(position: 0) };
        snaps.Add(p.Snapshot() with { Field = new Field() });
        foreach (var one in p.All())
        {
            var f = new Field();
            f.Keep(one[5], one, Me);
            f.Keep(one[5], one[..60], Me);  // cut short: ignored
            snaps.Add(p.Snapshot() with { Field = f });
        }
        foreach (var s in snaps)
            for (int topic = 0; topic <= 50; topic++)
                for (int target = 0; target < 256; target++)
                {
                    var text = Ask((Topic)topic, s, (Target)target);
                    Assert.InRange(Encoding.UTF8.GetByteCount(text), 1, 120);
                }
    }
}
