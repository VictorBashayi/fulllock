using System;
using System.Collections.Generic;
using System.Linq;
using F1Controller.Validation;

namespace F1Controller.Engineer;

public enum Topic : byte
{
    Gap = 1, Catching = 2, Position = 3, LapsLeft = 4, Tyres = 5, TyreTemps = 6, TyreAge = 7, LastLap = 8,
    BestLap = 9, SectorLoss = 10, Fuel = 11, Battery = 12, Flags = 13, Rain = 14, Damage = 15, Summary = 16,
}

public enum Target : byte { None = 0, Ahead = 1, Behind = 2 }

/// <summary>What the engineer says to one question, from the latest snapshot. Never guesses a missing value.</summary>
public static class EngineerAnswers
{
    public const string NoData = "No race data right now.";
    private const string NoTyres = "I don't have the tyre data.";
    private const string NoGap = "I don't have that gap.";
    private const int WorthSayingMs = 50;  // under 0.05 rounds to nothing

    private static readonly string[] WheelNames = { "front left", "front right", "rear left", "rear right" };

    public static string Answer(Question q, RaceSnapshot s, GapTrend trend) => (Topic)q.Topic switch
    {
        Topic.Gap => Gap((Target)q.Target, s),
        Topic.Catching => Catching((Target)q.Target, s, trend),
        Topic.Position => s.Race.Timing.Position == 0 ? NoData : $"P{s.Race.Timing.Position}.",
        Topic.LapsLeft => LapsLeft(s),
        Topic.Tyres => Tyres(s.Race),
        Topic.TyreTemps => TyreTemps(s.Race.TyreTemp),
        Topic.TyreAge => HasCarStatus(s.Race) ? $"{Laps(s.Race.TyreAgeLaps)} old." : NoTyres,
        Topic.LastLap => LapTime(s.Race.Timing.LastLapMs),
        Topic.BestLap => LapTime(s.Race.Timing.BestLapMs),
        Topic.SectorLoss => SectorLoss(s.Race.Timing),
        Topic.Fuel => Fuel(s.Race),
        Topic.Battery => s.ErsPercent is byte ers ? $"Battery at {ers} percent." : "I don't have the battery level.",
        Topic.Flags => Flags(s),
        Topic.Rain => Rain(s),
        Topic.Damage => DamageReport(s.Damage),
        Topic.Summary => Summary(s),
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
        if (trend.PerLapMs(target) is not int change) return "Ask me again in a lap.";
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

    private static string LapsLeft(RaceSnapshot s)
    {
        int lap = s.Race.Timing.CurrentLap, total = s.Race.TotalLaps;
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

    private static string Tyres(RaceState race)
    {
        if (!HasCarStatus(race)) return NoTyres;
        int worst = Worst(race.TyreWear);
        return $"{CompoundName(race.TyreCompound)}, {Laps(race.TyreAgeLaps)} old. " +
            $"Worst is the {WheelNames[worst]}, {race.TyreWear[worst]} percent worn.";
    }

    // Order is FL FR RL RR; all zero means no car telemetry yet
    private static string TyreTemps(byte[] t) => t.All(c => c == 0)
        ? NoTyres
        : $"Fronts {t[0]} and {t[1]}, rears {t[2]} and {t[3]}.";

    private static string LapTime(uint ms) => ms == 0 ? "No lap time yet." : $"{EngineerRules.FormatLap(ms)}.";

    private static string SectorLoss(RaceInfo t)
    {
        if (t.LastS1 == 0 || t.LastS2 == 0 || t.LastS3 == 0 || t.MyBestS1 == 0 || t.MyBestS2 == 0 || t.MyBestS3 == 0)
            return "I need a full lap first.";
        var losses = new[]
            {
                (Sector: 1, Ms: (long)t.LastS1 - t.MyBestS1),
                (Sector: 2, Ms: (long)t.LastS2 - t.MyBestS2),
                (Sector: 3, Ms: (long)t.LastS3 - t.MyBestS3),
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
    private static string Rain(RaceSnapshot s) => s.Weather >= 3 ? "It's raining." : s.RainInMinutes switch
    {
        null => "No rain in the forecast.",
        <= 0 => "Rain any minute now.",
        1 => "Rain in about 1 minute.",
        int minutes => $"Rain in about {minutes} minutes.",
    };

    private static string DamageReport(Damage damage)
    {
        var parts = EngineerRules.DamageParts(damage)
            .Select((pct, i) => (Name: EngineerRules.DamageNames[i], Pct: pct))
            .Where(p => p.Pct > 0)
            .OrderByDescending(p => p.Pct)
            .Select((p, n) => $"{(n == 0 ? p.Name : p.Name.ToLowerInvariant())} {p.Pct} percent")
            .ToList();
        return parts.Count == 0 ? "No damage." : string.Join(", ", parts) + ".";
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
        if (broken || t.CarAheadIdx != _aheadCar || t.CarAheadInPit) _ahead.Clear();
        if (broken || t.CarBehindIdx != _behindCar || t.CarBehindInPit) _behind.Clear();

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

    public void Reset()
    {
        _ahead.Clear();
        _behind.Clear();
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
