using System.Globalization;
using F1Controller.Validation;

namespace F1Controller.UI;

public sealed record AskedRow(string Question, string Answer);

/// <summary>One line of the lap table. Bar is 0 to 1; Section is a label above the row, usually empty.</summary>
public sealed record LapRow(string N, string Time, bool Best, double Bar, string Gap, string Date,
    string S1, string S2, string S3, bool BestS1, bool BestS2, bool BestS3, IReadOnlyList<AskedRow> Asked, string Section = "", DrivenWith With = DrivenWith.Unknown,
    LapHistory.Lap Saved = default, bool Wet = false);

/// <summary>A race, or a track's Time Trial laps, worked out for the lap table.</summary>
public sealed record LapsView(string Title, string Detail, string BestLap, string BestSectors, string FirstColumn, bool HasDates,
    IReadOnlyList<LapRow> Rows)
{
    private const int StandingStart = 1;
    private const uint MinScaleMs = 1000, MaxScaleMs = 6000;
    private const int WorthSayingMs = 50; // under 0.05 rounds to nothing
    private const int LapsForAnAverage = 3;

    public static string Time(uint ms) => ms == 0 ? "–" : string.Create(CultureInfo.InvariantCulture, $"{ms / 60000}:{ms % 60000 / 1000.0:00.000}");
    public static string Sector(uint ms) => ms == 0 ? "–" : (ms / 1000.0).ToString("0.000", CultureInfo.InvariantCulture);
    private static string Tenths(double ms) => (ms / 1000).ToString("0.0", CultureInfo.InvariantCulture);
    public static string When(DateTime d) => d.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture);
    private static string Count(int n, string one) => n == 1 ? $"1 {one}" : $"{n} {one}s";

    /// <summary>The fastest lap that counts and never touched the pit lane.</summary>
    public static RaceLap? BestOf(RaceLog race) => race.Laps.Where(l => !l.Invalid && l.Pit == PitLap.None).MinBy(l => l.Ms);

    // Time in the pit lane isn't driving: it falls in sector 3 on the way in and sector 1 on the way out
    private static (uint S1, uint S2, uint S3) BestSectorsOf(RaceLog race)
    {
        var laps = race.Laps.Where(l => !l.Invalid).ToList();
        return (Min(laps.Where(l => !l.Pit.HasFlag(PitLap.Out)).Select(l => l.S1)), Min(laps.Select(l => l.S2)),
            Min(laps.Where(l => !l.Pit.HasFlag(PitLap.In)).Select(l => l.S3)));
    }

    private static uint Min(IEnumerable<uint> times) => times.Where(t => t > 0).DefaultIfEmpty(0u).Min();

    private static string Sum((uint S1, uint S2, uint S3) s) => s.S1 > 0 && s.S2 > 0 && s.S3 > 0 ? Time(s.S1 + s.S2 + s.S3) : "–";

    public static LapsView Of(RaceLog race)
    {
        uint best = BestOf(race)?.Ms ?? 0;
        var sectors = BestSectorsOf(race);
        bool Plain(RaceLap l) => l.Pit == PitLap.None && l.N != StandingStart;
        uint scale = Math.Clamp(race.Laps.Where(Plain).Select(l => l.Ms - Math.Min(best, l.Ms)).DefaultIfEmpty(0u).Max(), MinScaleMs, MaxScaleMs);

        var rows = race.Laps.OrderByDescending(l => l.N).Select(l =>
        {
            bool isBest = best > 0 && l.Ms == best && l.Pit == PitLap.None && !l.Invalid;
            bool bar = Plain(l) && best > 0 && !isBest;
            double off = (double)l.Ms - best;
            string gap = isBest ? "Best lap"
                : l.Pit == (PitLap.In | PitLap.Out) ? "Pit stop"
                : l.Pit == PitLap.In ? "Into the pits"
                : l.Pit == PitLap.Out ? "Out of the pits"
                : l.N == StandingStart ? "Standing start"
                : best == 0 ? "" : (off < 0 ? "-" : "+") + Tenths(Math.Abs(off));
            if (l.Invalid) gap = gap == "" ? "Didn't count" : gap + ", didn't count";
            return new LapRow(l.N.ToString(CultureInfo.InvariantCulture), Time(l.Ms), isBest, bar ? Math.Clamp(off / scale, 0, 1) : 0, gap, "",
                Sector(l.S1), Sector(l.S2), Sector(l.S3),
                !l.Invalid && l.S1 > 0 && l.S1 == sectors.S1 && !l.Pit.HasFlag(PitLap.Out), !l.Invalid && l.S2 > 0 && l.S2 == sectors.S2,
                !l.Invalid && l.S3 > 0 && l.S3 == sectors.S3 && !l.Pit.HasFlag(PitLap.In), AskedOn(race, l.N));
        }).ToList();

        // Asked on a lap that isn't finished yet, or never was
        int last = race.Laps.Count == 0 ? 0 : race.Laps.Max(l => l.N);
        var open = race.Asked.Where(a => a.Lap > last).Select(Row).ToList();
        if (open.Count > 0)
            rows.Insert(0, new LapRow((last + 1).ToString(CultureInfo.InvariantCulture), "–", false, 0, race.Finished ? "" : "Not finished", "", "–", "–", "–", false, false, false, open));

        string stops = race.Stops == 0 ? "no stops" : Count(race.Stops, "stop");
        return new LapsView(TrackNames.Short(race.TrackId), $"Race, {Count(race.Laps.Count, "lap")}, {stops}",
            Time(best), Sum(sectors), "Lap", false, rows);
    }

    public static LapsView Of(LapHistory.TrackLaps track)
    {
        var rows = new List<LapRow>();
        bool both = track.Dry.Count > 0 && track.Wet.Count > 0;
        foreach (var (laps, name) in new[] { (track.Dry, "Dry"), (track.Wet, "Wet") })
        {
            uint s1 = Min(laps.Select(l => (uint)l.S1)), s2 = Min(laps.Select(l => (uint)l.S2)), s3 = Min(laps.Select(S3));
            uint scale = laps.Count == 0 ? MinScaleMs : Math.Clamp(laps[^1].Ms - laps[0].Ms, MinScaleMs, MaxScaleMs);
            for (int i = 0; i < laps.Count; i++)
            {
                var l = laps[i];
                uint off = l.Ms - laps[0].Ms;
                rows.Add(new LapRow((i + 1).ToString(CultureInfo.InvariantCulture), Time(l.Ms), i == 0, (double)off / scale,
                    i == 0 ? "Best lap" : "+" + (off / 1000.0).ToString("0.000", CultureInfo.InvariantCulture),
                    l.Date.ToString("d MMM yyyy", CultureInfo.InvariantCulture), Sector(l.S1), Sector(l.S2), Sector(S3(l)),
                    l.S1 > 0 && l.S1 == s1, l.S2 > 0 && l.S2 == s2, S3(l) > 0 && S3(l) == s3, [], both && i == 0 ? name : "", l.With, l, name == "Wet"));
            }
        }
        var main = track.Dry.Count > 0 ? track.Dry : track.Wet;
        var best = (Min(main.Select(l => (uint)l.S1)), Min(main.Select(l => (uint)l.S2)), Min(main.Select(S3)));
        return new LapsView(TrackNames.Short(track.TrackId), both ? "Time Trial, your fastest laps" : $"Time Trial, your fastest {(track.Wet.Count > 0 ? "wet" : "dry")} laps",
            main.Count == 0 ? "–" : Time(main[0].Ms), Sum(best), "#", true, rows);
    }

    private static uint S3(LapHistory.Lap l) => l.S1 > 0 && l.S2 > 0 && l.Ms > (uint)l.S1 + l.S2 ? l.Ms - l.S1 - l.S2 : 0;

    /// <summary>The sectors where an average clean lap loses most to your best ones, biggest first; empty when it can't be told.</summary>
    public static IReadOnlyList<string> TimeToFind(RaceLog race)
    {
        var clean = race.Laps.Where(l => l.Pit == PitLap.None && l.N != StandingStart && !l.Invalid && l.S1 > 0 && l.S2 > 0 && l.S3 > 0).ToList();
        if (clean.Count < LapsForAnAverage) return [];
        var best = BestSectorsOf(race);
        return new[]
            {
                (Sector: 1, Ms: clean.Average(l => l.S1) - best.S1),
                (Sector: 2, Ms: clean.Average(l => l.S2) - best.S2),
                (Sector: 3, Ms: clean.Average(l => l.S3) - best.S3),
            }
            .Where(x => x.Ms >= WorthSayingMs).OrderByDescending(x => x.Ms)
            .Select(x => $"Sector {x.Sector}, {Tenths(x.Ms)}").ToList();
    }

    private static List<AskedRow> AskedOn(RaceLog race, int lap) => race.Asked.Where(a => a.Lap == lap).Select(Row).ToList();

    public static AskedRow Row(RaceAsked a) => new(Words(a.Question), a.Answer);

    /// <summary>The recogniser writes everything in lower case.</summary>
    private static string Words(string heard)
    {
        if (heard.Length == 0) return "Radio question";
        var words = heard.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => x == "i" || x.StartsWith("i'") ? "I" + x[1..] : x);
        var text = string.Join(' ', words);
        return char.ToUpperInvariant(text[0]) + text[1..];
    }
}
