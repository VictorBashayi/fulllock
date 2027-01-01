using System;
using System.Collections.Generic;
using System.Linq;
using F1Controller.Validation;

namespace F1Controller.Engineer;

public enum Topic : byte
{
    Gap = 1, Catching = 2, Position = 3, LapsLeft = 4, Tyres = 5, TyreTemps = 6, TyreAge = 7, LastLap = 8,
    BestLap = 9, SectorLoss = 10, Fuel = 11, Battery = 12, Flags = 13, Rain = 14, Damage = 15, Summary = 16,
    PitWindow = 17, PitRejoin = 18, CarTyres = 19, Penalties = 20,
    CarReport = 21, CarPace = 22, CarSectors = 23, CarBattery = 24, Stops = 25, CarPenalties = 26, CarDamage = 27,
    CarBest = 28, FastestLap = 29, FieldTyres = 30, StopsAhead = 31, Undercut = 32, NextTyre = 33, Delta = 34,
    SectorTimes = 35, BestSectors = 36, Places = 37, Brakes = 38, Engine = 39, TrackTemp = 40, Drs = 41,
    CarsRunning = 42, LapValid = 43, Pressures = 44, Traffic = 45, Pace = 46, PitTime = 47, SectorGain = 48,
}

/// <summary>P1 to P22 are PositionBase + 1 to 22; a driver is DriverBase + the game's driver id.</summary>
public enum Target : byte
{
    None = 0, Ahead = 1, Behind = 2, FrontLeft = 3, FrontRight = 4, RearLeft = 5, RearRight = 6,
    Leader = 7, Teammate = 8, PositionBase = 32, DriverBase = 64,
}

/// <summary>What the engineer says to one question, from the latest snapshot. Never guesses a missing value.</summary>
public static partial class EngineerAnswers
{
    public const string NoData = "No race data right now.";
    private const string NoTyres = "I don't have the tyre data.";
    private const string LeadingNobodyAhead = "You're leading, nobody ahead.";
    private const string NoGap = "I don't have that gap.";
    private const int WorthSayingMs = 50;  // under 0.05 rounds to nothing

    private static readonly string[] WheelNames = { "front left", "front right", "rear left", "rear right" };

    public static string Answer(Question q, RaceSnapshot s, GapTrend trend) => (Topic)q.Topic switch
    {
        // Any car that isn't simply the next one up or down the road
        Topic.Gap or Topic.Catching when (Target)q.Target > Target.RearRight || !s.IsRace && s.Field != null => AboutCar((Topic)q.Topic, (Target)q.Target, s, trend),
        Topic.Gap => Gap((Target)q.Target, s),
        Topic.Catching => Catching((Target)q.Target, s, trend),
        Topic.Position => s.Race.Timing.Position == 0 ? NoData : $"P{s.Race.Timing.Position}.",
        Topic.LapsLeft => LapsLeft(s),
        Topic.Tyres => Tyres(s.Race, Wheel((Target)q.Target)),
        Topic.TyreTemps => TyreTemps(s.Race.TyreTemp, Wheel((Target)q.Target)),
        Topic.TyreAge => HasCarStatus(s.Race) ? $"{Laps(s.Race.TyreAgeLaps)} old." : NoTyres,
        Topic.LastLap => LapTime(s.Race.Timing.LastLapMs),
        Topic.BestLap => LapTime(s.Race.Timing.BestLapMs),
        Topic.SectorLoss => SectorLoss(s),
        Topic.Fuel => Fuel(s.Race),
        Topic.Battery => s.ErsPercent is byte ers ? $"Battery at {ers} percent." : "I don't have the battery level.",
        Topic.Flags => Flags(s),
        Topic.Rain => Rain(s),
        Topic.Damage => DamageReport(s.Damage),
        Topic.Summary => Summary(s),
        Topic.PitWindow => PitWindow(s),
        Topic.PitRejoin => PitRejoin(s),
        Topic.CarTyres when s.Field == null => CarTyres((Target)q.Target, s),
        Topic.Stops when (Target)q.Target == Target.None => AboutRace(Topic.Stops, Target.None, s),
        Topic.CarTyres or (>= Topic.CarReport and <= Topic.CarBest) or Topic.Undercut => AboutCar((Topic)q.Topic, (Target)q.Target, s, trend),
        Topic.Delta => Delta(s),
        Topic.SectorTimes => SectorTimes(s),
        Topic.BestSectors => BestSectors(s),
        Topic.Pace => Pace(s),
        Topic.SectorGain => SectorGain(s),
        Topic.LapValid => s.Race.Timing.Position == 0 ? NoData : s.Race.Timing.LapInvalid ? "No, this lap won't count." : "Yes, this lap counts so far.",
        >= Topic.FastestLap and <= Topic.PitTime => AboutRace((Topic)q.Topic, (Target)q.Target, s),
        Topic.Penalties => Penalties(s.Race.Timing),
        _ => "I can't answer that one yet.",
    };

    // The compound stays 0 until a car status packet has arrived, and so do tyre age and fuel
    private static bool HasCarStatus(RaceState race) => race.TyreCompound != 0;

    /// <summary>Why there is no gap to talk about, or null when there is a car there.</summary>
    private static string? NoCar(Target target, RaceSnapshot s)
    {
        var t = s.Race.Timing;
        // Gaps come from distance driven, which means nothing outside a race
        if (!s.IsRace || t.Position == 0) return NoGap;
        switch (target)
        {
            case Target.Ahead:
                if (t.Position == 1) return "You're leading, nobody ahead.";
                return t.CarAheadInPit ? "The car ahead is in the pits." : null;
            case Target.Behind:
                if (t.CarBehindIdx < 0) return "Nobody behind you.";
                return t.CarBehindInPit ? "The car behind is in the pits." : null;
            default:
                return NoGap;
        }
    }

    private static string Gap(Target target, RaceSnapshot s)
    {
        if (NoCar(target, s) is string why) return why;
        bool ahead = target == Target.Ahead;
        return (ahead ? s.Race.Timing.GapAheadMs : s.Race.Timing.GapBehindMs) is int ms
            ? $"{EngineerRules.Seconds(ms)} to the car {(ahead ? "ahead" : "behind")}."
            : NoGap;
    }

    private static string Catching(Target target, RaceSnapshot s, GapTrend trend)
    {
        if (NoCar(target, s) is string why) return why;
        if (trend.PerLapMs(target) is not int change) return Recent(target, trend);
        if (change > -WorthSayingMs && change < WorthSayingMs) return "The gap is steady.";
        string rate = EngineerRules.Seconds(Math.Abs((float)change));
        return (target, change < 0) switch
        {
            (Target.Ahead, true) => $"You're catching the car ahead, {rate} a lap.",
            (Target.Ahead, false) => $"The car ahead is pulling away, {rate} a lap.",
            (_, true) => $"The car behind is closing, {rate} a lap.",
            _ => $"You're pulling away from the car behind, {rate} a lap.",
        };
    }

    /// <summary>Before there are whole laps to compare: the change since this car became the one ahead or behind.</summary>
    private static string Recent(Target target, GapTrend trend)
    {
        if (trend.Recent(target) is not var (change, seconds)) return "Too early to say, ask me in 15 seconds.";
        if (change > -WorthSayingMs && change < WorthSayingMs) return "The gap is steady.";
        string by = EngineerRules.Seconds(Math.Abs((float)change)), span = $"in the last {seconds} seconds.";
        return (target, change < 0) switch
        {
            (Target.Ahead, true) => $"You've gained {by} on the car ahead {span}",
            (Target.Ahead, false) => $"You've lost {by} to the car ahead {span}",
            (_, true) => $"The car behind has gained {by} {span}",
            _ => $"You've pulled {by} on the car behind {span}",
        };
    }

    /// <summary>Why there is no stop to talk about, or null.</summary>
    private static string? NoStop(RaceSnapshot s)
    {
        if (!s.IsRace) return "No pit stops to plan in this session.";
        if (s.Race.Timing.Finished) return "The race is over.";
        return s.Race.Timing.PitStatus != 0 ? "You're in the pits." : null;
    }

    private static string PitWindow(RaceSnapshot s)
    {
        if (NoStop(s) is string why) return why;
        int lap = s.Race.Timing.CurrentLap, ideal = s.PitIdealLap, latest = s.PitLatestLap;
        if (ideal == 0) return "No more stops planned.";
        if (lap == 0) return NoData;
        string last = latest > ideal ? $", latest is lap {latest}" : "";
        if (lap < ideal) return lap == ideal - 1 ? $"Not this lap. Box next lap{last}." : $"Not this lap. Box on lap {ideal}{last}.";
        if (lap == ideal) return $"Yes, box this lap{last}.";
        return lap < latest ? $"The window's open, box any lap up to {latest}." : "Box this lap, it's the end of the window.";
    }

    // The game's own prediction. On a recorded race it was one or two places pessimistic, so say "around"
    private static string PitRejoin(RaceSnapshot s)
    {
        if (NoStop(s) is string why) return why;
        int now = s.Race.Timing.Position, then = s.PitRejoin;
        if (now == 0 || then == 0) return "I don't have that yet.";
        int lost = then - now;
        string text = $"Box now and you're out around P{then}" +
            (lost <= 0 ? "." : $", losing about {lost} {(lost == 1 ? "place" : "places")}.");
        // Unknown whether the prediction allows for a slowed field
        return s.SafetyCar is 1 or 2 ? text + " Could be better under the safety car." : text;
    }

    private static string CarTyres(Target target, RaceSnapshot s)
    {
        if (!s.IsRace || target is not (Target.Ahead or Target.Behind)) return NoTyres;
        var t = s.Race.Timing;
        bool ahead = target == Target.Ahead;
        if ((ahead ? t.CarAheadIdx : t.CarBehindIdx) < 0) return ahead ? "You're leading, nobody ahead." : "Nobody behind you.";
        var tyre = ahead ? s.TyreAhead : s.TyreBehind;
        return tyre.Compound == 0 ? "I don't have their tyres."
            : $"The car {(ahead ? "ahead" : "behind")} is on {CompoundName(tyre.Compound).ToLowerInvariant()}, {Laps(tyre.AgeLaps)} old.";
    }

    private static string Penalties(RaceInfo t)
    {
        if (t.Position == 0) return NoData;
        string serve = t.PenaltiesToServe > 0 ? "You have a penalty to serve in the pits. " : "";
        string time = t.PenaltySeconds > 0 ? $"{t.PenaltySeconds} seconds of penalties" : serve == "" ? "No penalties" : "No time penalties";
        return $"{serve}{time}, {(t.Warnings == 0 ? "no" : t.Warnings)} {(t.Warnings == 1 ? "warning" : "warnings")}.";
    }

    private static string LapsLeft(RaceSnapshot s)
    {
        int lap = s.Race.Timing.CurrentLap, total = s.Race.TotalLaps;
        if (!s.IsRace && s.Field?.SecondsLeft is int left) return left < 90 ? $"{left} seconds left." : $"{left / 60} minutes left.";
        if (!s.IsRace || total == 0) return "No race distance in this session.";
        if (s.Race.Timing.Finished || lap > total) return "The race is over.";
        if (lap == 0) return NoData;
        return lap >= total ? "This is the last lap." : $"Lap {lap} of {total}, {total - lap} to go after this one.";
    }

    private static string CompoundName(byte visual) => visual switch
    {
        16 => "Softs", 17 => "Mediums", 18 => "Hards", 7 => "Inters", 8 => "Wets", _ => "Tyres",
    };

    private static string Laps(byte laps) => laps == 1 ? "1 lap" : $"{laps} laps";

    private static int Worst(byte[] wear) => Array.IndexOf(wear, wear.Max());

    /// <summary>Index into the tyre arrays, or null when no single wheel was asked about.</summary>
    private static int? Wheel(Target t) => t is >= Target.FrontLeft and <= Target.RearRight ? t - Target.FrontLeft : null;

    private static string WheelName(int wheel) => char.ToUpperInvariant(WheelNames[wheel][0]) + WheelNames[wheel][1..];

    private static string Tyres(RaceState race, int? wheel)
    {
        if (!HasCarStatus(race)) return NoTyres;
        if (wheel is int w) return $"{WheelName(w)} is {race.TyreWear[w]} percent worn{(race.TyreTemp[w] == 0 ? "" : $", {race.TyreTemp[w]} degrees")}.";
        int worst = Worst(race.TyreWear);
        return $"{CompoundName(race.TyreCompound)}, {Laps(race.TyreAgeLaps)} old. " +
            $"Worst is the {WheelNames[worst]}, {race.TyreWear[worst]} percent worn.";
    }

    // Order is FL FR RL RR; all zero means no car telemetry yet
    private static string TyreTemps(byte[] t, int? wheel) => t.All(c => c == 0)
        ? NoTyres
        : wheel is int w ? $"{WheelName(w)} is {t[w]} degrees."
        : $"Fronts {t[0]} and {t[1]}, rears {t[2]} and {t[3]}.";

    private static string LapTime(uint ms) => ms == 0 ? "No lap time yet." : $"{EngineerRules.FormatLap(ms)}.";

    private static string SectorLoss(RaceSnapshot s)
    {
        var t = s.Race.Timing;
        if (LastSectors(s, pitLapsToo: false) is not var (s1, s2, s3) || t.MyBestS1 == 0 || t.MyBestS2 == 0 || t.MyBestS3 == 0)
            return "I need a full lap first.";
        var losses = new[]
            {
                (Sector: 1, Ms: s1 - t.MyBestS1),
                (Sector: 2, Ms: s2 - t.MyBestS2),
                (Sector: 3, Ms: s3 - t.MyBestS3),
            }
            .Where(l => l.Ms >= WorthSayingMs)
            .OrderByDescending(l => l.Ms)
            .Select((l, n) => $"{(n == 0 ? "Most in" : "Then")} sector {l.Sector}, {EngineerRules.Seconds(l.Ms)}.")
            .ToList();
        return losses.Count == 0 ? "Nothing lost, that matched your best sectors." : string.Join(' ', losses);
    }

    // FuelLaps is the game's margin over the race distance: negative means short
    private static bool HasFuel(RaceState race) => HasCarStatus(race) && float.IsFinite(race.FuelLaps);

    private static bool FuelShort(float laps) => laps <= -WorthSayingMs / 1000f;

    private static string FuelLaps(float laps) => EngineerRules.Seconds(Math.Abs(laps) * 1000f);  // one decimal

    private static string Fuel(RaceState race)
    {
        if (!HasFuel(race)) return "I don't have the fuel level.";
        return FuelShort(race.FuelLaps)
            ? $"Short by {FuelLaps(race.FuelLaps)} laps, lift and coast."
            : $"Fuel's good, {FuelLaps(race.FuelLaps)} laps spare.";
    }

    // Safety car: 1 full, 2 virtual. FIA flag: 2 blue, 3 yellow, 4 red
    private static string Flags(RaceSnapshot s) => s.SafetyCar switch
    {
        1 => "Safety car is out.",
        2 => "Virtual safety car.",
        _ => s.FiaFlag switch
        {
            4 => "Red flag.",
            3 => "Yellow flag.",
            2 => "Blue flag.",
            -1 => "I don't have the flags yet.",
            _ => "Track is clear.",
        },
    };

    // Weather 3 and up is rain
    private static string Rain(RaceSnapshot s) => s.Weather >= 3 ? Raining(s.Field?.DryInMinutes) : s.RainInMinutes switch
    {
        null => "No rain in the forecast.",
        <= 0 => "Rain any minute now.",
        1 => "Rain in about 1 minute.",
        int minutes => $"Rain in about {minutes} minutes.",
    };

    private static string Raining(int? dryIn) => "It's raining." + (dryIn is int m ? $" Should be dry in about {m} {(m == 1 ? "minute" : "minutes")}." : "");

    private static string DamageReport(Damage damage) => DamageList(damage) is string list ? list + "." : "No damage.";

    private static string? DamageList(Damage damage)
    {
        var parts = EngineerRules.DamageParts(damage)
            .Select((pct, i) => (Name: EngineerRules.DamageNames[i], Pct: pct))
            .Where(p => p.Pct > 0)
            .OrderByDescending(p => p.Pct)
            .Select((p, n) => $"{(n == 0 ? p.Name : p.Name.ToLowerInvariant())} {p.Pct} percent")
            .ToList();
        return parts.Count == 0 ? null : string.Join(", ", parts);
    }

    private static string Summary(RaceSnapshot s)
    {
        var t = s.Race.Timing;
        var parts = new List<string>();
        if (t.Position > 0) parts.Add($"P{t.Position}.");

        var gaps = new List<string>();
        if (t.GapAheadMs is int a && NoCar(Target.Ahead, s) == null) gaps.Add($"{EngineerRules.Seconds(a)} ahead");
        if (t.GapBehindMs is int b && NoCar(Target.Behind, s) == null) gaps.Add($"{EngineerRules.Seconds(b)} behind");
        if (gaps.Count > 0) parts.Add(string.Join(", ", gaps) + ".");

        if (HasCarStatus(s.Race))
            parts.Add($"{CompoundName(s.Race.TyreCompound)}, worst {s.Race.TyreWear[Worst(s.Race.TyreWear)]} percent.");
        if (HasFuel(s.Race))
            parts.Add($"Fuel {FuelLaps(s.Race.FuelLaps)} {(FuelShort(s.Race.FuelLaps) ? "short" : "spare")}.");

        var text = string.Join(' ', parts);
        // Only absurd values can overrun the radio packet; drop whole parts, not half a number
        while (System.Text.Encoding.UTF8.GetByteCount(text) > 120)
        {
            parts.RemoveAt(parts.Count - 1);
            text = string.Join(' ', parts);
        }
        return text.Length == 0 ? NoData : text;
    }
}

/// <summary>
/// The gap to the cars ahead and behind at each of the last few lap starts, against the same car.
/// Runs on every snapshot, so it allocates nothing after construction.
/// </summary>
public sealed class GapTrend
{
    private const int Samples = 4;  // up to 3 laps of change

    private readonly List<int> _ahead = new(Samples);
    private readonly List<int> _behind = new(Samples);
    private readonly float _reorderSeconds = new EngineerThresholds().ReorderToleranceSeconds;
    private bool _seen;
    private ulong _uid;
    private float _time;
    private byte _lap;
    private int _aheadCar, _behindCar;
    private Since _aheadSince, _behindSince;

    private const float RecentMinSeconds = 15f;  // shorter than this is mostly noise

    /// <summary>The gap when this car became the neighbour, and now. Gap is null until there is one.</summary>
    private struct Since
    {
        public int? Gap;
        public int Now;
        public float Start;

        public void Update(bool clear, int? gap, float time)
        {
            if (clear || gap is null) Gap = null;
            if (gap is not int now) return;
            if (Gap is null) (Gap, Start) = (now, time);
            Now = now;
        }
    }

    public void Update(RaceSnapshot s)
    {
        var t = s.Race.Timing;
        // A restart or a flashback: laps before the jump can't be compared with laps after it
        if (_seen && s.SessionUid == _uid && s.SessionTime < _time)
        {
            if (_time - s.SessionTime <= _reorderSeconds) return;
            Reset();
        }
        else if (_seen && s.SessionUid != _uid) Reset();

        // A pit stop moves the gap without anyone catching anyone; a skipped lap hides what happened
        bool broken = _seen && (t.PitStatus != 0 || (t.CurrentLap != _lap && t.CurrentLap != _lap + 1));
        bool newAhead = broken || t.CarAheadIdx != _aheadCar || t.CarAheadInPit;
        bool newBehind = broken || t.CarBehindIdx != _behindCar || t.CarBehindInPit;
        if (newAhead) _ahead.Clear();
        if (newBehind) _behind.Clear();
        _aheadSince.Update(newAhead, t.GapAheadMs, s.SessionTime);
        _behindSince.Update(newBehind, t.GapBehindMs, s.SessionTime);

        // Only a real lap start is sampled, so two samples are a whole lap apart
        if (_seen && t.CurrentLap == _lap + 1 && t.PitStatus == 0)
        {
            Add(_ahead, t.CarAheadInPit ? null : t.GapAheadMs);
            Add(_behind, t.CarBehindInPit ? null : t.GapBehindMs);
        }

        _seen = true;
        _uid = s.SessionUid;
        _time = s.SessionTime;
        _lap = t.CurrentLap;
        _aheadCar = t.CarAheadIdx;
        _behindCar = t.CarBehindIdx;
    }

    /// <summary>Average gap change per lap in ms, negative when shrinking; null before one full lap.</summary>
    public int? PerLapMs(Target t)
    {
        var history = t == Target.Behind ? _behind : _ahead;
        return history.Count < 2 ? null : (int)(((long)history[^1] - history[0]) / (history.Count - 1));
    }

    /// <summary>Gap change in ms, and over how many seconds, since this car became the neighbour; null if too short.</summary>
    public (int ChangeMs, int Seconds)? Recent(Target t)
    {
        var since = t == Target.Behind ? _behindSince : _aheadSince;
        return since.Gap is int start && _time - since.Start >= RecentMinSeconds
            ? ((int)((long)since.Now - start), (int)(_time - since.Start))
            : null;
    }

    public void Reset()
    {
        _ahead.Clear();
        _behind.Clear();
        _aheadSince = _behindSince = default;
        _seen = false;
    }

    private static void Add(List<int> history, int? gapMs)
    {
        if (gapMs is not int gap)
        {
            history.Clear();
            return;
        }
        if (history.Count == Samples) history.RemoveAt(0);
        history.Add(gap);
    }
}
