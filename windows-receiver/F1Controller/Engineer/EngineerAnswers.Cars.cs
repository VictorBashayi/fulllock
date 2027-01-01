using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace F1Controller.Engineer;

/// <summary>Answers that need more than the player's own car: see <see cref="Field"/>.</summary>
public static partial class EngineerAnswers
{
    private const string Private = "They keep their car data private.";
    private const int UndercutMs = 2000;  // about what a lap on fresh tyres is worth

    /// <summary>Which car a question is about, or why there isn't one.</summary>
    private static (int Car, string? Why) Find(Target target, RaceSnapshot s, Field f)
    {
        var t = s.Race.Timing;
        if (t.Position == 0) return (-1, NoData);
        int code = (int)target;
        switch (target)
        {
            case Target.None or Target.Ahead:
                return t.Position == 1 ? (-1, LeadingNobodyAhead) : Or(t.CarAheadIdx, "I can't see the car ahead.");
            case Target.Behind:
                return Or(t.CarBehindIdx, "Nobody behind you.");
            case Target.Leader:
                return t.Position == 1 ? (-1, "That's you, you're leading.") : Or(f.ByPosition(1), NoData);
            case Target.Teammate:
                return Or(f.Teammate(), "You don't have a teammate in this one.");
        }
        if (code > (int)Target.PositionBase && code <= (int)Target.PositionBase + Field.MaxCars)
        {
            int p = code - (int)Target.PositionBase;
            return p == t.Position ? (-1, $"That's you, you're P{p}.") : Or(f.ByPosition(p), $"Nobody in P{p}.");
        }
        return code >= (int)Target.DriverBase ? Or(f.ByDriver(code - (int)Target.DriverBase), "They're not in this race.") : (-1, NoData);

        static (int, string?) Or(int car, string why) => car < 0 ? (-1, why) : (car, null);
    }

    private static string AboutCar(Topic topic, Target target, RaceSnapshot s, GapTrend trend)
    {
        if (s.Field is not { } f) return NoData;
        var (car, why) = Find(target, s, f);
        if (why != null) return why;
        // "Am I catching Hamilton" when he's the car ahead has the better, measured answer
        if (topic is Topic.Gap or Topic.Catching && s.IsRace)
        {
            if (car == s.Race.Timing.CarAheadIdx) return Answer(new Question(0, (byte)topic, (byte)Target.Ahead), s, trend);
            if (car == s.Race.Timing.CarBehindIdx) return Answer(new Question(0, (byte)topic, (byte)Target.Behind), s, trend);
        }
        string who = target switch
        {
            Target.None or Target.Ahead => "The car ahead",
            Target.Behind => "The car behind",
            _ => f.Name(car),
        };
        if (f.Out(car)) return $"{who} is out of the race.";
        return topic switch
        {
            Topic.Gap => s.IsRace ? GapTo(car, s, f) is string gap ? $"{who} is {gap}." : NoGap : BestAgainst(who, car, f),
            Topic.Catching or Topic.CarPace => CarPace(who, car, f),
            Topic.CarReport => CarReport(car, s, f),
            Topic.CarTyres => CarTyres(who, car, f),
            Topic.CarSectors => CarSectors(who, car, f),
            Topic.CarBattery => f.Battery(car) is int b ? $"{who} has {b} percent battery, you have {f.Battery(f.Me)}." : Hidden(car, f),
            Topic.CarPenalties => CarPenalties(who, car, f),
            Topic.CarDamage => f.Damage(car) is not { } d ? Hidden(car, f)
                : DamageList(d) is string list ? $"{who}: {char.ToLowerInvariant(list[0])}{list[1..]}." : $"{who} has no damage.",
            Topic.CarBest => BestAgainst(who, car, f),
            Topic.Stops => Stops(who, car, f),
            Topic.Undercut => Undercut(who, car, s, f),
            _ => NoData,
        };
    }

    private static string Hidden(int car, Field f) => f.Hidden(car) ? Private : NoData;

    /// <summary>"1.2 ahead", for any car in a race; null when it can't be told.</summary>
    private static string? GapTo(int car, RaceSnapshot s, Field f)
    {
        bool ahead = f.Position(car) < s.Race.Timing.Position;
        string side = ahead ? "ahead" : "behind";
        float metres = Math.Abs(f.TotalDistance(car) - f.TotalDistance(f.Me));
        int length = f.TrackLength;
        if (!float.IsFinite(metres) || length == 0) return null;
        int laps = (int)(metres / length);
        if (laps > 0) return $"{laps} {(laps == 1 ? "lap" : "laps")} {side}";
        if (f.GapTo?.Invoke(car) is int ms && ms >= 0) return $"{EngineerRules.Seconds(ms)} {side}";
        // Further apart than the distance history reaches: judge it by lap time
        uint lap = f.LastLapMs(f.Me);
        return lap == 0 ? null : $"about {metres / length * lap / 1000:0} seconds {side}";
    }

    /// <summary>"0.3 quicker than" or "the same as".</summary>
    private static string Against(long theirs, long mine) => Math.Abs(theirs - mine) < WorthSayingMs
        ? "the same as" : $"{EngineerRules.Seconds(Math.Abs(theirs - mine))} {(theirs < mine ? "quicker" : "slower")} than";

    private static string CarPace(string who, int car, Field f)
    {
        uint theirs = f.LastLapMs(car), mine = f.LastLapMs(f.Me);
        if (theirs == 0) return "No lap time from them yet.";
        string text = $"{who} did a {EngineerRules.FormatTenths(theirs)} last lap";
        return mine == 0 ? text + "." : $"{text}, {Against(theirs, mine)} yours.";
    }

    private static string BestAgainst(string who, int car, Field f)
    {
        uint theirs = f.BestLapMs(car), mine = f.BestLapMs(f.Me);
        if (theirs == 0) return "No lap time from them yet.";
        string text = $"{who}'s best is {EngineerRules.FormatTenths(theirs)}";
        return mine == 0 ? text + "." : $"{text}, {Against(theirs, mine)} yours.";
    }

    private static string CarReport(int car, RaceSnapshot s, Field f)
    {
        string where = f.InPits(car) ? ", in the pits" : s.IsRace && GapTo(car, s, f) is string gap ? $", {gap}" : "";
        var tyre = f.Tyre(car);
        uint lap = s.IsRace ? f.LastLapMs(car) : f.BestLapMs(car);
        return Fit($"{f.Name(car)}, P{f.Position(car)}{where}.",
            tyre.Compound == 0 ? "" : $"{CompoundName(tyre.Compound)}, {Laps(tyre.AgeLaps)} old.",
            lap == 0 ? "" : $"{(s.IsRace ? "Last" : "Best")} lap {EngineerRules.FormatTenths(lap)}.");
    }

    private static string CarTyres(string who, int car, Field f)
    {
        var tyre = f.Tyre(car);
        if (tyre.Compound == 0) return "I don't have their tyres.";
        string worn = f.TyreWear(car) is int wear ? $", {wear} percent worn" : "";
        return $"{who} is on {CompoundName(tyre.Compound).ToLowerInvariant()}, {Laps(tyre.AgeLaps)} old{worn}.";
    }

    private static string CarSectors(string who, int car, Field f)
    {
        // The newest lap both have finished, so the sectors are from the same point in the race
        int lap = Math.Min(f.LastFinishedLap(car), f.LastFinishedLap(f.Me));
        var (a, b) = (f.Sectors(f.Me, lap), f.Sectors(car, lap));
        if (a == default || b == default) return "I need a full lap from both of you first.";
        var (ab, bb) = (new[] { a.S1, a.S2, a.S3 }, new[] { b.S1, b.S2, b.S3 });
        string List(bool gaining) => string.Join(", ", Enumerable.Range(0, 3)
            .Where(i => gaining ? bb[i] - ab[i] >= WorthSayingMs : ab[i] - bb[i] >= WorthSayingMs)
            .Select(i => $"{EngineerRules.Seconds(Math.Abs(ab[i] - bb[i]))} in sector {i + 1}"));
        string lost = List(false), gained = List(true);
        if (lost == "" && gained == "") return $"On lap {lap} you matched {Lower(who)} everywhere.";
        return Fit($"On lap {lap} against {Lower(who)}:", lost == "" ? "" : $"lost {lost}.", gained == "" ? "" : $"{(lost == "" ? "g" : "G")}ained {gained}.");
    }

    private static string Lower(string who) => who.StartsWith("The car") ? "the" + who[3..] : who;

    private static string CarPenalties(string who, int car, Field f)
    {
        string serve = f.PenaltiesToServe(car) > 0 ? " a penalty to serve" : "";
        string time = f.PenaltySeconds(car) > 0 ? $" {f.PenaltySeconds(car)} seconds of penalties" : "";
        return serve == "" && time == "" ? $"{who} has no penalties." : $"{who} has{serve}{(serve != "" && time != "" ? " and" : "")}{time}.";
    }

    private static string Stops(string? who, int car, Field f)
    {
        bool me = who == null;
        if (!me && f.InPits(car)) return $"{who} is in the pits now.";
        int stops = f.Stops(car);
        if (stops == 0) return me ? "You haven't stopped yet." : $"{who} hasn't stopped yet.";
        var laps = f.Stints(car).Where(x => x.EndLap != null).Select(x => x.EndLap!.Value).ToList();
        string on = laps.Count != stops ? "" : $", on {(stops == 1 ? "lap" : "laps")} {Join(laps.Select(l => l.ToString()).ToList())}";
        return $"{(me ? "You've" : who + " has")} stopped {(stops == 1 ? "once" : stops == 2 ? "twice" : $"{stops} times")}{on}.";
    }

    private static string Join(List<string> items) => items.Count < 2 ? string.Concat(items)
        : string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1];

    // Says what the driver needs to judge it; whether it would work is a guess
    private static string Undercut(string who, int car, RaceSnapshot s, Field f)
    {
        if (NoStop(s) is string why) return why;
        if ((f.GapTo?.Invoke(car)) is not int gap) return NoGap;
        bool defending = f.Position(car) > s.Race.Timing.Position;
        string range = gap <= UndercutMs
            ? defending ? "close enough to undercut you" : "in undercut range"
            : defending ? "too far back to undercut you" : "too far for an undercut";
        var tyre = f.Tyre(car);
        string window = s.PitIdealLap == 0 ? "You have no stop planned."
            : s.PitLatestLap > s.PitIdealLap ? $"Your window is laps {s.PitIdealLap} to {s.PitLatestLap}." : $"Your stop is lap {s.PitIdealLap}.";
        return Fit($"{EngineerRules.Seconds(gap)} to {Lower(who)}, {range}.",
            tyre.Compound == 0 ? "" : $"{CompoundName(tyre.Compound)}, {Laps(tyre.AgeLaps)} old.", window);
    }

    // ---- The whole race ----

    private static string AboutRace(Topic topic, Target target, RaceSnapshot s)
    {
        if (s.Field is not { } f || s.Race.Timing.Position == 0) return NoData;
        return topic switch
        {
            Topic.Stops => Stops(null, f.Me, f),
            Topic.FastestLap => FastestLap(f),
            Topic.FieldTyres => FieldTyres(target == Target.Ahead, f),
            Topic.StopsAhead => StopsAhead(s, f),
            Topic.NextTyre => NextTyre(s, f),
            Topic.Places => Places(s.Race.Timing.Position, f.GridPosition(f.Me)),
            Topic.CarsRunning => CarsRunning(f),
            Topic.Traffic => Traffic(f),
            Topic.PitTime => f.LastStop.Lane == 0 ? "You haven't stopped yet."
                : $"{EngineerRules.Seconds(f.LastStop.Still)} standing, {EngineerRules.Seconds(f.LastStop.Lane)} in the pit lane.",
            Topic.Brakes => f.BrakeTemps is not { } b ? NoData : $"Brakes: fronts {b[0]} and {b[1]}, rears {b[2]} and {b[3]}." +
                (f.Mechanical is { Brakes: > 0 } m ? $" Damage {m.Brakes} percent." : ""),
            Topic.Engine => f.Mechanical is not { } e ? NoData
                : $"Engine {e.Engine} percent worn, gearbox {e.Gearbox}.{(f.EngineTemp is int deg and > 0 ? $" Engine at {deg} degrees." : "")}",
            Topic.TrackTemp => f.Temperatures is var (track, air) ? $"Track {track} degrees, air {air}." : NoData,
            Topic.Drs => Drs(s, f),
            Topic.Pressures => Pressures(f.TyrePressures, Wheel(target)),
            _ => NoData,
        };
    }

    private static string FastestLap(Field f)
    {
        var best = f.Order().Select(c => (Car: c, Ms: f.BestLapMs(c))).Where(x => x.Ms > 0).OrderBy(x => x.Ms).FirstOrDefault();
        if (best.Ms == 0) return "No lap times yet.";
        if (best.Car == f.Me) return $"You have the fastest lap, {EngineerRules.FormatTenths(best.Ms)}.";
        uint mine = f.BestLapMs(f.Me);
        return $"{f.Name(best.Car)} has it, {EngineerRules.FormatTenths(best.Ms)}{(mine == 0 ? "" : $", {Against(best.Ms, mine)} your best")}.";
    }

    private static string FieldTyres(bool aheadOnly, Field f)
    {
        var groups = f.Order().Where(c => c != f.Me && f.Running(c) && f.Tyre(c).Compound != 0 && (!aheadOnly || f.Position(c) < f.Position(f.Me)))
            .GroupBy(c => f.Tyre(c).Compound).OrderByDescending(g => g.Count())
            .Select(g => $"{g.Count()} on {CompoundName(g.Key).ToLowerInvariant()}").ToList();
        if (groups.Count == 0) return aheadOnly && f.Position(f.Me) == 1 ? LeadingNobodyAhead : NoTyres;
        return $"{(aheadOnly ? "Ahead of you" : "The others")}: {Join(groups)}.";
    }

    private static string StopsAhead(RaceSnapshot s, Field f)
    {
        if (!s.IsRace) return "No pit stops to plan in this session.";
        if (s.Race.Timing.Position == 1) return LeadingNobodyAhead;
        var ahead = f.Order().Where(c => f.Running(c) && f.Position(c) < s.Race.Timing.Position).ToList();
        var fewer = ahead.Where(c => f.Stops(c) < f.Stops(f.Me)).ToList();
        if (fewer.Count == 0) return "Everyone ahead has stopped at least as often as you.";
        return Fit($"{fewer.Count} of the {ahead.Count} ahead {(fewer.Count == 1 ? "has" : "have")} stopped less than you.",
            fewer.Count > 3 ? "" : Join(fewer.Select(f.Name).ToList()) + ".");
    }

    private static string NextTyre(RaceSnapshot s, Field f)
    {
        if (!s.IsRace) return "No pit stops to plan in this session.";
        if (s.Weather >= 3) return s.Weather == 3 ? "Light rain, that's inters." : "Heavy rain, that's full wets.";
        var used = f.Stints(f.Me).Select(x => x.Compound).Append(f.Tyre(f.Me).Compound).Where(c => c != 0).Distinct().ToList();
        if (used.Count == 0) return NoTyres;
        int left = s.Race.TotalLaps - s.Race.Timing.CurrentLap;
        string laps = left > 0 ? $"{left} {(left == 1 ? "lap" : "laps")} to go after this one." : "";
        // The rules ask for two different dry tyres, unless it has been wet
        return used.Count == 1 && used[0] is 16 or 17 or 18
            ? $"You've only run {CompoundName(used[0]).ToLowerInvariant()}, so you need a different dry tyre. {laps}".TrimEnd()
            : $"Free choice, you've done the tyre rule. {laps}".TrimEnd();
    }

    private static string Places(int now, int grid) => grid == 0 ? "I don't have your grid position."
        : now == grid ? $"Started P{grid}, and you're P{now} now."
        : $"Started P{grid}, now P{now}. {(now < grid ? "Up" : "Down")} {Math.Abs(grid - now)}.";

    private static string CarsRunning(Field f)
    {
        var order = f.Order().ToList();
        var retired = order.Where(f.Out).Select(f.Name).ToList();
        return Fit($"{order.Count - retired.Count} cars running.", retired.Count switch
        {
            0 => "Nobody's out.",
            1 => $"{retired[0]} is out.",
            <= 4 => $"{Join(retired)} are out.",
            _ => $"{retired.Count} are out.",
        });
    }

    /// <summary>The nearest cars on the road, whatever lap they're on.</summary>
    private static string Traffic(Field f)
    {
        int length = f.TrackLength;
        if (length == 0) return NoData;
        float Ahead(int c) => ((f.LapDistance(c) - f.LapDistance(f.Me)) % length + length) % length;
        var cars = f.Order().Where(c => c != f.Me && f.Running(c) && !f.InPits(c)).ToList();
        if (cars.Count == 0) return "Nobody near you on track.";
        int next = cars.MinBy(Ahead), last = cars.MaxBy(Ahead);
        return Fit($"Next car on the road is {f.Name(next)}, {Ahead(next):0} metres ahead.", $"Behind, {f.Name(last)} at {length - Ahead(last):0} metres.");
    }

    private static string Drs(RaceSnapshot s, Field f)
    {
        if (f.Mechanical is { DrsFault: true }) return "DRS has a fault.";
        if (f.DrsAllowed is not bool allowed) return NoData;
        if (allowed) return "You have DRS.";
        return s.IsRace && s.Race.Timing.Position > 1 && s.Race.Timing.GapAheadMs is int gap
            ? $"No DRS right now. {EngineerRules.Seconds(gap)} to the car ahead." : "No DRS right now.";
    }

    private static string Pressures(float[]? p, int? wheel)
    {
        if (p == null || p.All(x => x <= 0)) return NoData;
        string One(int w) => p[w].ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        return wheel is int i ? $"{WheelName(i)} is at {One(i)}." : $"Pressures: fronts {One(0)} and {One(1)}, rears {One(2)} and {One(3)}.";
    }

    // ---- The player's own laps ----

    private static string Delta(RaceSnapshot s)
    {
        if (s.SafetyCar is 1 or 2 && s.Field is { } f && float.IsFinite(f.SafetyCarDelta) && f.SafetyCarDelta != 0)
            return $"Safety car delta {(f.SafetyCarDelta < 0 ? "minus" : "plus")} {EngineerRules.Seconds(Math.Abs(f.SafetyCarDelta) * 1000)}.";
        return s.Race.Timing.DeltaMs is not int d ? "I need a clean lap to compare with first."
            : Math.Abs(d) < WorthSayingMs ? "Level with your best lap."
            : $"{EngineerRules.Seconds(Math.Abs((float)d))} {(d < 0 ? "up" : "down")} on your best lap.";
    }

    private static string SectorList((long S1, long S2, long S3) t) =>
        $"{EngineerRules.Seconds(t.S1)}, {EngineerRules.Seconds(t.S2)}, {EngineerRules.Seconds(t.S3)}";

    private static string SectorTimes(RaceSnapshot s) => LastSectors(s, pitLapsToo: true) is var (s1, s2, s3)
        ? $"Last lap's sectors: {SectorList((s1, s2, s3))}." : "I need a full lap first.";

    /// <summary>
    /// The newest lap's sectors. After a flashback over the line our own count is gone, but the game still has it.
    /// </summary>
    private static (long S1, long S2, long S3)? LastSectors(RaceSnapshot s, bool pitLapsToo)
    {
        var t = s.Race.Timing;
        if (t.LastS1 != 0 && t.LastS2 != 0 && t.LastS3 != 0) return (t.LastS1, t.LastS2, t.LastS3);
        if (s.Field is not { } f) return null;
        int lap = t.CurrentLap - 1;
        // A stop ends one lap in the pit lane and starts the next one there
        if (!pitLapsToo && f.Stints(f.Me).Any(x => x.EndLap == lap || x.EndLap == lap - 1)) return null;
        var x = f.Sectors(f.Me, lap);
        return x == default ? null : (x.S1, x.S2, x.S3);
    }

    /// <summary>Where the newest lap beat every lap before it.</summary>
    private static string SectorGain(RaceSnapshot s)
    {
        if (s.Field is not { } f || LastSectors(s, pitLapsToo: false) is not var (s1, s2, s3)) return "I need a full lap first.";
        var before = f.BestSectorsBefore(f.Me, s.Race.Timing.CurrentLap - 1);
        if (before.Contains(0)) return "I need another full lap to compare with first.";
        var gains = new[] { before[0] - s1, before[1] - s2, before[2] - s3 }
            .Select((ms, i) => (Sector: i + 1, Ms: ms)).OrderByDescending(x => x.Ms).ToList();
        var better = gains.Where(g => g.Ms >= WorthSayingMs).Select(g => $"{EngineerRules.Seconds(g.Ms)} in sector {g.Sector}").ToList();
        if (better.Count > 0) return $"Last lap you gained {Join(better)}, against your best before.";
        return gains[0].Ms > -WorthSayingMs ? $"No gains last lap, but you matched your best in sector {gains[0].Sector}."
            : $"No gains last lap. Closest was sector {gains[0].Sector}, {EngineerRules.Seconds(-gains[0].Ms)} off your best.";
    }

    private static string BestSectors(RaceSnapshot s)
    {
        var t = s.Race.Timing;
        if (t.MyBestS1 == 0 || t.MyBestS2 == 0 || t.MyBestS3 == 0) return "I need a full lap first.";
        long ideal = (long)t.MyBestS1 + t.MyBestS2 + t.MyBestS3;
        return $"Best sectors: {SectorList((t.MyBestS1, t.MyBestS2, t.MyBestS3))}. Together that's {EngineerRules.FormatTenths((uint)ideal)}" +
            (t.BestLapMs == 0 ? "." : $", {Against(ideal, t.BestLapMs)} your best lap.");
    }

    private static string Pace(RaceSnapshot s)
    {
        var t = s.Race.Timing;
        if (t.LastLapMs == 0) return "No lap time yet.";
        string best = t.BestLapMs == 0 ? "" : t.LastLapMs <= t.BestLapMs ? ", your best" : $", {EngineerRules.Seconds(t.LastLapMs - t.BestLapMs)} off your best";
        string ahead = s.IsRace && s.Field is { } f && t.Position > 1 && t.CarAheadIdx >= 0 && f.LastLapMs(t.CarAheadIdx) is var ms and > 0
            ? $"The car ahead did a {EngineerRules.FormatTenths(ms)}." : "";
        return Fit($"{EngineerRules.FormatTenths(t.LastLapMs)}{best}.", ahead);
    }

    /// <summary>Joins sentences, dropping whole ones off the end that wouldn't fit one radio packet.</summary>
    private static string Fit(params string[] sentences)
    {
        var parts = sentences.Where(p => p.Length > 0).ToList();
        while (parts.Count > 1 && Encoding.UTF8.GetByteCount(string.Join(' ', parts)) > 120) parts.RemoveAt(parts.Count - 1);
        return string.Join(' ', parts);
    }
}
