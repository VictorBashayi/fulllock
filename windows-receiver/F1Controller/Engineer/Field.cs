using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using F1Controller.Validation;

namespace F1Controller.Engineer;

/// <summary>
/// Every car in the session, read from the newest F1 2021 packet of each kind. Keeping a packet costs one
/// assignment; nothing is worked out until a question needs it. Filled and read on the telemetry thread, so
/// only use it while handling a snapshot.
/// </summary>
public sealed class Field
{
    public const int MaxCars = 22;
    private const int Header = 24;
    private const int LapSize = 43, ParticipantSize = 56, StatusSize = 47, DamageSize = 39, TelemetrySize = 60;
    private const int HistorySize = Header + 7 + 100 * 11 + 8 * 3;

    private byte[]? _session, _lap, _participants, _status, _damage, _telemetry;
    private readonly byte[]?[] _history = new byte[]?[MaxCars];
    private ulong _uid;

    /// <summary>The player's car index.</summary>
    public int Me { get; private set; }

    /// <summary>The player's newest stop, in ms: standing still, and in the pit lane. 0 = none yet.</summary>
    public (int Still, int Lane) LastStop { get; private set; }

    /// <summary>Gap in ms between the player and another car, either way; null when they're too far apart to measure.</summary>
    public Func<int, int?>? GapTo { get; init; }

    /// <param name="packet">A whole datagram. It is kept, not copied, so it must not be reused.</param>
    public void Keep(byte packetId, byte[] packet, int me)
    {
        ulong uid = BinaryPrimitives.ReadUInt64LittleEndian(packet.AsSpan(6));
        if (uid != _uid)
        {
            _uid = uid;
            _session = _lap = _participants = _status = _damage = _telemetry = null;
            Array.Clear(_history);
            LastStop = default;
        }
        Me = me;
        switch (packetId)
        {
            case 1 when packet.Length >= Header + 127: _session = packet; break;
            case 2 when packet.Length >= Header + MaxCars * LapSize: _lap = packet; TimeStop(); break;
            case 4 when packet.Length >= Header + 1 + MaxCars * ParticipantSize: _participants = packet; break;
            case 6 when packet.Length >= Header + MaxCars * TelemetrySize: _telemetry = packet; break;
            case 7 when packet.Length >= Header + MaxCars * StatusSize: _status = packet; break;
            case 10 when packet.Length >= Header + MaxCars * DamageSize: _damage = packet; break;
            case 11 when packet.Length >= HistorySize && packet[Header] < MaxCars: _history[packet[Header]] = packet; break;
        }
    }

    // The game clears both timers as the car leaves the pit lane
    private void TimeStop()
    {
        var e = Lap(Me);
        if (e[37] == 0) return;
        LastStop = (BinaryPrimitives.ReadUInt16LittleEndian(e[40..]), BinaryPrimitives.ReadUInt16LittleEndian(e[38..]));
    }

    private static ReadOnlySpan<byte> Entry(byte[]? packet, int start, int size, int car) =>
        packet == null ? default : packet.AsSpan(Header + start + car * size, size);

    private ReadOnlySpan<byte> Lap(int car) => Entry(_lap, 0, LapSize, car);
    private ReadOnlySpan<byte> Participant(int car) => Entry(_participants, 1, ParticipantSize, car);

    // ---- Who is where ----

    /// <summary>Result status: 2 running, 3 finished, 4 and up out; below 2 the slot is empty.</summary>
    private int Result(int car) => _lap == null ? 0 : Lap(car)[36];
    public bool Running(int car) => Result(car) == 2;
    public bool Out(int car) => Result(car) >= 4;
    public int Position(int car) => Result(car) >= 2 ? Lap(car)[24] : 0;
    public bool InPits(int car) => _lap != null && Lap(car)[26] != 0;

    /// <summary>Cars with a position, leader first.</summary>
    public IEnumerable<int> Order() => Enumerable.Range(0, MaxCars).Where(c => Position(c) > 0).OrderBy(Position);

    public int ByPosition(int position) => Find(c => position > 0 && Position(c) == position);
    public int ByDriver(int driverId) => _participants == null ? -1 : Find(c => Result(c) >= 2 && Participant(c)[1] == driverId);
    public int Teammate() => _participants == null ? -1
        : Find(c => c != Me && Result(c) >= 2 && Participant(c)[3] == Participant(Me)[3]);

    private static int Find(Predicate<int> match)
    {
        for (int c = 0; c < MaxCars; c++) if (match(c)) return c;
        return -1;
    }

    /// <summary>"Hamilton": the game sends surnames in capitals.</summary>
    public string Name(int car)
    {
        if (_participants == null) return "That car";
        var raw = Participant(car).Slice(7, 48);
        int end = raw.IndexOf((byte)0);
        var name = Encoding.UTF8.GetString(end < 0 ? raw : raw[..end]).Trim();
        if (name.Length == 0) return "That car";
        // Online names can be long, and an answer has to fit one radio packet
        if (name.Length > 20) name = name[..20];
        return name == name.ToUpperInvariant() ? name[0] + name[1..].ToLowerInvariant() : name;
    }

    /// <summary>An online player who keeps their car data private: the game sends zeros for it.</summary>
    public bool Hidden(int car) => car != Me && _participants != null && Participant(car)[0] == 0 && Participant(car)[55] == 0;

    // ---- Laps ----

    public uint LastLapMs(int car) => _lap == null ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(Lap(car));
    public float LapDistance(int car) => _lap == null ? 0 : BinaryPrimitives.ReadSingleLittleEndian(Lap(car)[12..]);
    public float TotalDistance(int car) => _lap == null ? 0 : BinaryPrimitives.ReadSingleLittleEndian(Lap(car)[16..]);
    public float SafetyCarDelta => _lap == null ? 0 : BinaryPrimitives.ReadSingleLittleEndian(Lap(Me)[20..]);
    public int Stops(int car) => _lap == null ? 0 : Lap(car)[27];
    public int PenaltySeconds(int car) => _lap == null ? 0 : Lap(car)[30];
    public int PenaltiesToServe(int car) => _lap == null ? 0 : Lap(car)[32] + Lap(car)[33];
    public int GridPosition(int car) => _lap == null ? 0 : Lap(car)[34];

    private ReadOnlySpan<byte> History(int car) => _history[car] == null ? default : _history[car].AsSpan(Header);

    /// <summary>Sector times of a finished lap, all zero when the game hasn't sent them.</summary>
    public (int S1, int S2, int S3) Sectors(int car, int lap)
    {
        var h = History(car);
        if (h.IsEmpty || lap < 1 || lap > Math.Min((int)h[1], 100)) return default;
        var e = h.Slice(7 + (lap - 1) * 11, 11);
        int S(ReadOnlySpan<byte> x, int at) => BinaryPrimitives.ReadUInt16LittleEndian(x[at..]);
        return BinaryPrimitives.ReadUInt32LittleEndian(e) == 0 || S(e, 4) == 0 || S(e, 6) == 0 || S(e, 8) == 0
            ? default : (S(e, 4), S(e, 6), S(e, 8));
    }

    /// <summary>The newest lap the game has all the times for; 0 = none.</summary>
    public int LastFinishedLap(int car)
    {
        var h = History(car);
        for (int lap = h.IsEmpty ? 0 : Math.Min((int)h[1], 100); lap > 0; lap--)
            if (Sectors(car, lap) != default) return lap;
        return 0;
    }

    /// <summary>The best valid time in each sector over the laps before this one; 0 = none.</summary>
    public int[] BestSectorsBefore(int car, int lap)
    {
        var best = new int[3];
        for (int n = 1; n < lap; n++)
        {
            var (s1, s2, s3) = Sectors(car, n);
            if (s1 == 0) continue;
            byte valid = History(car)[7 + (n - 1) * 11 + 10];  // bits 1 to 3: sectors 1 to 3
            int[] times = { s1, s2, s3 };
            for (int i = 0; i < 3; i++)
                if ((valid & (2 << i)) != 0 && (best[i] == 0 || times[i] < best[i])) best[i] = times[i];
        }
        return best;
    }

    public uint BestLapMs(int car)
    {
        var h = History(car);
        return h.IsEmpty || h[3] is 0 or > 100 ? 0 : BinaryPrimitives.ReadUInt32LittleEndian(h[(7 + (h[3] - 1) * 11)..]);
    }

    /// <summary>Each set of tyres so far: the last lap on it (null = still on the car) and its visual compound.</summary>
    public List<(int? EndLap, byte Compound)> Stints(int car)
    {
        var stints = new List<(int?, byte)>();
        var h = History(car);
        for (int i = 0; !h.IsEmpty && i < Math.Min((int)h[2], 8); i++)
        {
            var e = h.Slice(7 + 1100 + i * 3, 3);
            stints.Add((e[0] == 255 ? null : e[0], e[2]));
        }
        return stints;
    }

    // ---- The cars themselves ----

    public CarTyre Tyre(int car) => _status == null ? default : new(Entry(_status, 0, StatusSize, car)[26], Entry(_status, 0, StatusSize, car)[27]);

    public int? Battery(int car) => _status == null || Hidden(car) ? null
        : (int)Math.Clamp(BinaryPrimitives.ReadSingleLittleEndian(Entry(_status, 0, StatusSize, car)[29..]) / 40_000f, 0f, 100f);

    public bool? DrsAllowed => _status == null ? null : Entry(_status, 0, StatusSize, Me)[22] != 0;

    /// <summary>Wear of the worst tyre, in percent.</summary>
    public int? TyreWear(int car)
    {
        if (_damage == null || Hidden(car)) return null;
        var e = Entry(_damage, 0, DamageSize, car);
        float worst = 0;
        for (int w = 0; w < 4; w++) worst = Math.Max(worst, BinaryPrimitives.ReadSingleLittleEndian(e[(w * 4)..]));
        return (int)Math.Clamp(worst, 0f, 100f);
    }

    public Damage? Damage(int car) => _damage == null || Hidden(car) ? null : F1Packets2021.ParseDamage(Entry(_damage, 0, DamageSize, car));

    /// <summary>The player's brake damage (worst wheel), DRS fault, gearbox and engine wear.</summary>
    public (int Brakes, bool DrsFault, int Gearbox, int Engine)? Mechanical
    {
        get
        {
            if (_damage == null) return null;
            var e = Entry(_damage, 0, DamageSize, Me);
            return (Math.Max(Math.Max(e[20], e[21]), Math.Max(e[22], e[23])), e[30] != 0, e[31], e[32]);
        }
    }

    // The game orders wheels RL RR FL FR; answers go FL FR RL RR
    private static readonly int[] WheelOrder = { 2, 3, 0, 1 };

    public int[]? BrakeTemps => _telemetry is not { } p ? null
        : WheelOrder.Select(w => (int)BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(Header + Me * TelemetrySize + 22 + w * 2))).ToArray();

    public float[]? TyrePressures => _telemetry is not { } p ? null
        : WheelOrder.Select(w => BinaryPrimitives.ReadSingleLittleEndian(p.AsSpan(Header + Me * TelemetrySize + 40 + w * 4))).ToArray();

    public int? EngineTemp => _telemetry == null ? null : BinaryPrimitives.ReadUInt16LittleEndian(Entry(_telemetry, 0, TelemetrySize, Me)[38..]);

    // ---- The session ----

    private ReadOnlySpan<byte> Session => _session == null ? default : _session.AsSpan(Header);

    public (int Track, int Air)? Temperatures => _session == null ? null : ((sbyte)Session[1], (sbyte)Session[2]);
    public int TrackLength => _session == null ? 0 : BinaryPrimitives.ReadUInt16LittleEndian(Session[4..]);
    public int? SecondsLeft => _session == null ? null : BinaryPrimitives.ReadUInt16LittleEndian(Session[9..]);

    /// <summary>Minutes until the forecast turns dry; null when it doesn't.</summary>
    public int? DryInMinutes
    {
        get
        {
            var b = Session;
            for (int i = 0; !b.IsEmpty && i < Math.Min((int)b[126], 56) && 135 + i * 8 <= b.Length; i++)
                if (b[127 + i * 8] == b[6] && b[128 + i * 8] > 0 && b[129 + i * 8] < 3) return b[128 + i * 8];
            return null;
        }
    }
}
