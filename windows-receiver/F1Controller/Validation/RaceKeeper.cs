using F1Controller.Engineer;

namespace F1Controller.Validation;

/// <summary>
/// Watches the race snapshots and the radio, and hands each finished lap and answered question to the
/// <see cref="RaceStore"/>. Safe from any thread and never waits on the disk. A race is kept once it has a lap.
/// </summary>
public sealed class RaceKeeper(RaceStore store, Func<DateTime>? now = null)
{
    private const float RestartMaxSessionSeconds = 10f;
    private const float ReorderToleranceSeconds = 1f;

    private readonly Func<DateTime> _now = now ?? (() => DateTime.Now);
    private readonly object _lock = new();
    private RaceLog? _race;
    private RaceSnapshot? _previous;
    private bool _startedInPit;
    private string _heard = "";

    public void OnSnapshot(RaceSnapshot s)
    {
        RaceLog? before, changed;
        lock (_lock)
        {
            before = _race;
            changed = Process(s);
        }
        // Also when a flashback undid its only lap, or the undone lap would stay
        if (changed != null && (changed.Laps.Count > 0 || before is { Laps.Count: > 0 })) store.Put(changed);
    }

    /// <summary>What the phone heard, as it sends it: "words" -> TOPIC.</summary>
    public void OnHeard(string line)
    {
        int from = line.IndexOf('"'), to = line.LastIndexOf('"');
        lock (_lock) _heard = to > from ? line[(from + 1)..to].Trim() : "";
    }

    public void OnAnswer(string text)
    {
        RaceLog? changed = null;
        lock (_lock)
        {
            string question = _heard;
            _heard = "";
            if (_race == null || _previous == null || text == EngineerAnswers.NoData) return;
            changed = _race = _race with { Asked = [.. _race.Asked, new RaceAsked(_previous.Race.Timing.CurrentLap, question, text)] };
        }
        if (changed.Laps.Count > 0) store.Put(changed);
    }

    /// <summary>The race when this snapshot changed it, else null.</summary>
    private RaceLog? Process(RaceSnapshot s)
    {
        if (!s.IsRace) { _race = null; _previous = null; return null; }

        var p = _previous;
        bool firstSeen = p == null && s.SessionTime >= RestartMaxSessionSeconds;
        if (p != null && p.SessionUid == s.SessionUid && s.SessionTime < p.SessionTime)
        {
            if (s.SessionTime < RestartMaxSessionSeconds) p = null;
            else if (p.SessionTime - s.SessionTime <= ReorderToleranceSeconds) return null; // out of order
        }
        _previous = s;
        var t = s.Race.Timing;

        if (_race == null || p == null || p.SessionUid != s.SessionUid)
        {
            _race = (firstSeen ? Interrupted(s) : null)
                ?? new RaceLog(_now(), s.Race.TrackId, false, t.NumPitStops, [], [], s.SessionUid);
            _startedInPit = t.PitStatus != 0;
            return null;
        }

        var before = _race;
        var was = p.Race.Timing;
        if (t.CurrentLap < was.CurrentLap)
        {
            // A flashback across the line: those laps are driven again
            _race = _race with { Laps = _race.Laps.Where(l => l.N < t.CurrentLap).ToArray(), Finished = false };
            _startedInPit = false;
        }
        else if (!_race.Finished)
        {
            if (t.CurrentLap == was.CurrentLap + 1) Complete(was, t.LastLapMs, intoPit: t.PitStatus != 0);
            // The last lap: the game may end it without moving to a next one
            else if (t.CurrentLap == was.CurrentLap && t.Finished && t.LastLapMs != was.LastLapMs) Complete(t, t.LastLapMs, intoPit: false);
            if (t.CurrentLap != was.CurrentLap) _startedInPit = t.PitStatus != 0;
            if (t.Finished) _race = _race with { Finished = true };
        }
        if (t.NumPitStops != _race.Stops) _race = _race with { Stops = t.NumPitStops };
        return ReferenceEquals(before, _race) ? null : _race;
    }

    /// <summary>This race from before FullLock was restarted in the middle of it, or null.</summary>
    private RaceLog? Interrupted(RaceSnapshot s) => s.SessionUid == 0 ? null : store.All().FirstOrDefault(r =>
        r.Session == s.SessionUid && !r.Finished && r.Laps.All(l => l.N < s.Race.Timing.CurrentLap));

    private void Complete(RaceInfo lap, uint ms, bool intoPit)
    {
        if (ms == 0 || lap.CurrentLap == 0) return;
        bool whole = lap.S1 > 0 && lap.S2 > 0 && ms > (uint)lap.S1 + lap.S2;
        var pit = (intoPit ? PitLap.In : PitLap.None) | (_startedInPit ? PitLap.Out : PitLap.None);
        var done = new RaceLap(lap.CurrentLap, ms, lap.S1, lap.S2, whole ? ms - lap.S1 - lap.S2 : 0, pit, lap.LapInvalid);
        _race = _race! with { Laps = [.. _race.Laps.Where(l => l.N != done.N), done] };
    }
}
