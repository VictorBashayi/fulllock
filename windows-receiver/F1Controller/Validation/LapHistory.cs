using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace F1Controller.Validation;

/// <summary>What a lap was driven with. Saved as a number, so keep the order. Unknown: an older lap, or neither was connected.</summary>
public enum DrivenWith { Unknown, Phone, Gamepad }

/// <summary>
/// Top 10 Time Trial laps per track / dry|wet, fastest first, kept in laps.json.
/// Same save rules as PbStore: atomic write, a corrupt file is copied to .bad and starts empty,
/// save problems never throw.
/// </summary>
public sealed class LapHistory
{
    public const int MaxLaps = 10;

    public readonly record struct Lap(uint Ms, ushort S1, ushort S2, DateOnly Date, DrivenWith With = DrivenWith.Unknown);
    public readonly record struct TrackLaps(sbyte TrackId, IReadOnlyList<Lap> Dry, IReadOnlyList<Lap> Wet);

    /// <summary>Raised with the track id after a lap enters a list (outside the lock).</summary>
    public event Action<sbyte>? Changed;

    private readonly string _path;
    private readonly object _lock = new();
    private Dictionary<string, List<Lap>> _laps = new();
    private bool _saveFailureLogged;

    /// <summary>When the file does not exist yet, existing Time Trial PBs seed it so they are not lost.</summary>
    public LapHistory(string path, PbStore? seedFrom = null)
    {
        _path = path;
        if (!File.Exists(path))
        {
            if (seedFrom == null) return;
            Seed(seedFrom);
            Save();
            return;
        }
        try
        {
            _laps = JsonSerializer.Deserialize<Dictionary<string, List<Lap>>>(File.ReadAllText(path)) ?? new();
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            try { File.Copy(path, path + ".bad", overwrite: true); } catch (IOException) { }
            _laps = new();
        }
    }

    private static string Key(sbyte trackId, bool wet) => $"{trackId}/{(wet ? "wet" : "dry")}";

    private void Seed(PbStore pbs)
    {
        foreach (var t in pbs.List(PbStore.TimeTrialSession))
        {
            AddSeed(t.TrackId, false, t.Dry);
            AddSeed(t.TrackId, true, t.Wet);
        }

        void AddSeed(sbyte trackId, bool wet, PbStore.PbLap pb)
        {
            if (pb.Ms == 0) return;
            var date = DateOnly.TryParse(pbs.DateOf(trackId, PbStore.TimeTrialSession, wet), out var d)
                ? d : DateOnly.FromDateTime(DateTime.Now);
            _laps[Key(trackId, wet)] = [new Lap(pb.Ms, pb.S1, pb.S2, date)];
        }
    }

    /// <summary>True if the lap entered the top 10 (stored and saved). Unknown track or zero time: false.</summary>
    public bool TryRecord(sbyte trackId, bool wet, uint ms, ushort s1, ushort s2, DrivenWith with = DrivenWith.Unknown)
    {
        if (trackId < 0 || ms == 0) return false;
        lock (_lock)
        {
            var key = Key(trackId, wet);
            if (!_laps.TryGetValue(key, out var list) || list is null) _laps[key] = list = new();
            // Equal times go after the older lap, so both are kept and the older one stays first.
            int at = list.FindIndex(l => l.Ms > ms);
            if (at < 0) at = list.Count;
            if (at >= MaxLaps) return false;
            list.Insert(at, new Lap(ms, s1, s2, DateOnly.FromDateTime(DateTime.Now), with));
            if (list.Count > MaxLaps) list.RemoveAt(list.Count - 1);
            Save();
        }
        Changed?.Invoke(trackId);
        return true;
    }

    /// <summary>Change what a saved lap was driven with. False if the lap is no longer in the list.</summary>
    public bool SetWith(sbyte trackId, bool wet, Lap lap, DrivenWith with)
    {
        lock (_lock)
        {
            int at = _laps.TryGetValue(Key(trackId, wet), out var list) && list is not null ? list.IndexOf(lap) : -1;
            if (at < 0) return false;
            list![at] = lap with { With = with };
            Save();
        }
        Changed?.Invoke(trackId);
        return true;
    }

    /// <summary>Copy of a track's dry and wet top laps (fastest first).</summary>
    public TrackLaps Get(sbyte trackId)
    {
        lock (_lock) return new TrackLaps(trackId, Copy(Key(trackId, false)), Copy(Key(trackId, true)));
    }

    /// <summary>Every track that has at least one key in the file, by track id.</summary>
    public IReadOnlyList<TrackLaps> All()
    {
        var ids = new SortedSet<sbyte>();
        lock (_lock)
        {
            foreach (var key in _laps.Keys)
            {
                var parts = key.Split('/');
                if (parts.Length == 2 && sbyte.TryParse(parts[0], out var id)) ids.Add(id);
            }
        }
        return ids.Select(id => Get(id)).ToList();
    }

    private List<Lap> Copy(string key) =>
        _laps.TryGetValue(key, out var list) && list is not null ? new(list) : new();

    private void Save()
    {
        try
        {
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_laps));
            File.Move(tmp, _path, overwrite: true);
            _saveFailureLogged = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            if (!_saveFailureLogged) Console.Error.WriteLine($"Lap save failed ({e.Message}); keeping laps in memory");
            _saveFailureLogged = true;
        }
    }
}
