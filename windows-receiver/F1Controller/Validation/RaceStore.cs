using System.Globalization;
using System.Text.Json;

namespace F1Controller.Validation;

/// <summary>
/// Past races, one small JSON file each, newest first. Files are written in the background, never on
/// the caller's thread. An unreadable file is skipped and left alone; save problems never throw.
/// </summary>
public sealed class RaceStore
{
    /// <summary>Only the newest races are listed; older files stay on disk.</summary>
    public const int MaxListed = 50;

    private const string Stamp = "yyyyMMdd_HHmmss";

    private readonly string _dir;
    private readonly object _lock = new();
    private readonly object _io = new(); // one writer at a time; never taken while holding _lock
    private readonly List<RaceLog> _races = new();
    private readonly HashSet<DateTime> _unsaved = new();
    private bool _saveFailureLogged;

    /// <summary>Raised on the caller's thread after a race is added or changed.</summary>
    public event Action<RaceLog>? Changed;

    public RaceStore(string dir)
    {
        _dir = dir;
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.GetFiles(dir, "race_*.json").OrderByDescending(f => f, StringComparer.Ordinal).Take(MaxListed))
                if (Read(file) is { } race) _races.Add(race);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* start with what was read */ }
    }

    public IReadOnlyList<RaceLog> All() { lock (_lock) return _races.ToArray(); }

    /// <summary>Adds the race, or replaces the one that started at the same time.</summary>
    public void Put(RaceLog race)
    {
        lock (_lock)
        {
            int at = _races.FindIndex(r => r.Started == race.Started);
            if (at >= 0) _races[at] = race;
            else _races.Insert(0, race);
            _unsaved.Add(race.Started);
        }
        ThreadPool.QueueUserWorkItem(_ => Flush());
        Changed?.Invoke(race);
    }

    /// <summary>Writes every race that isn't on disk yet. A failed one is tried again next time.</summary>
    public void Flush()
    {
        lock (_io)
        {
            RaceLog[] races;
            lock (_lock)
            {
                races = _races.Where(r => _unsaved.Contains(r.Started)).ToArray();
                _unsaved.Clear();
            }
            foreach (var race in races) Write(race);
        }
    }

    private void Write(RaceLog race)
    {
        try
        {
            Directory.CreateDirectory(_dir);
            var path = Path.Combine(_dir, $"race_{race.Started.ToString(Stamp, CultureInfo.InvariantCulture)}.json");
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(race));
            File.Move(path + ".tmp", path, overwrite: true);
            _saveFailureLogged = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            lock (_lock) _unsaved.Add(race.Started);
            if (!_saveFailureLogged) Console.Error.WriteLine($"Race save failed ({e.Message}); keeping it in memory");
            _saveFailureLogged = true;
        }
    }

    private static RaceLog? Read(string file)
    {
        try
        {
            var race = JsonSerializer.Deserialize<RaceLog>(File.ReadAllText(file));
            return race is { Laps: not null, Asked: not null } && !race.Laps.Contains(null!) && !race.Asked.Contains(null!) ? race : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }
}
