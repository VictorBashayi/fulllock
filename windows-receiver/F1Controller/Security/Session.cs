using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using F1Controller.Transport;

namespace F1Controller.Security;

public enum AcceptResult { Rejected, Ping, Control, ControlNewPhone, Question, Heard }

/// <summary>Gatekeeper for the paired control port: decides which datagrams are authentic,
/// which phone is active, and seals everything the PC sends (spec §3.3).</summary>
public sealed class Session
{
    public const int NonceSize = 8, PingPayloadSize = 25, PongPayloadSize = 24;
    const int PingDatagramSize = PingPayloadSize + PacketAuth.TrailerSize;
    const int ControlDatagramSize = ControlPacket.Size + PacketAuth.TrailerSize;
    const int QuestionDatagramSize = ControlPacket.QuestionSize + PacketAuth.TrailerSize;
    const int HeardDatagramSize = ControlPacket.HeardSize + PacketAuth.TrailerSize;
    const int MaxPending = 4;
    const int PingNonceOffset = 17, PingEchoSize = 16;

    readonly byte[] _key;
    readonly byte[] _pcSession;
    readonly object _lock = new();
    readonly List<ulong> _pending = []; // most recent last
    // Last accepted ctr per nonce, kept after a nonce is dropped so a replayed ping + old
    // control of a former phone can't re-enter at ctr 0. Grows by one per phone (re)connect only.
    readonly Dictionary<ulong, uint> _lastCtr = [];
    ulong? _active;
    ulong _sendCtr = 1; // ulong so exhaustion is detectable instead of wrapping to 0
    IPEndPoint? _activeEndPoint;
    bool _hasPaired;
    long _rejected;

    public Session(byte[] key) : this(key, RandomNumberGenerator.GetBytes(NonceSize)) { }

    public Session(byte[] key, byte[] pcSession)
    {
        if (key is not { Length: 32 }) throw new ArgumentException("key must be 32 bytes", nameof(key));
        if (pcSession is not { Length: NonceSize }) throw new ArgumentException("pcSession must be 8 bytes", nameof(pcSession));
        _key = (byte[])key.Clone();
        _pcSession = (byte[])pcSession.Clone();
    }

    public ReadOnlyMemory<byte> PcSession => _pcSession;
    public IPEndPoint? ActiveEndPoint { get { lock (_lock) return _activeEndPoint; } }
    public bool HasPaired { get { lock (_lock) return _hasPaired; } }
    public long RejectedPackets { get { lock (_lock) return _rejected; } }
    public event Action? Paired;
    internal ulong NextSendCtr { set { lock (_lock) _sendCtr = value; } } // test seam

    void Ctx(ulong nonce, Span<byte> ctx)
    {
        _pcSession.CopyTo(ctx);
        BinaryPrimitives.WriteUInt64LittleEndian(ctx[NonceSize..], nonce);
    }

    public AcceptResult Accept(ReadOnlySpan<byte> datagram, IPEndPoint from, out int payloadLength)
    {
        payloadLength = 0;
        bool raisePaired = false;
        AcceptResult result;
        lock (_lock)
        {
            result = datagram.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(datagram) == ControlPacket.PingMarker
                ? AcceptPing(datagram, out payloadLength)
                : datagram.Length is QuestionDatagramSize or HeardDatagramSize
                    ? AcceptQuestion(datagram, out payloadLength)
                    : AcceptControl(datagram, from, out payloadLength);
            if (result == AcceptResult.Rejected) _rejected++;
            else if (result == AcceptResult.ControlNewPhone && !_hasPaired) raisePaired = _hasPaired = true;
        }
        if (raisePaired) Paired?.Invoke();
        return result;
    }

    AcceptResult AcceptPing(ReadOnlySpan<byte> d, out int n)
    {
        if (d.Length != PingDatagramSize || !PacketAuth.TryOpen(_key, PacketAuth.DirPhoneToPc, [], d, out n, out uint ctr))
        {
            n = 0;
            return AcceptResult.Rejected;
        }
        ulong nonce = BinaryPrimitives.ReadUInt64LittleEndian(d[PingNonceOffset..]);
        // The phone's ctr is shared by pings and controls, so a stale one is a replay.
        if (ctr <= _lastCtr.GetValueOrDefault(nonce)) { n = 0; return AcceptResult.Rejected; }
        _lastCtr[nonce] = ctr;
        if (nonce == _active) return AcceptResult.Ping; // keep pending for takeover candidates only
        _pending.Remove(nonce);
        _pending.Add(nonce);
        if (_pending.Count > MaxPending) _pending.RemoveAt(0);
        return AcceptResult.Ping;
    }

    AcceptResult AcceptControl(ReadOnlySpan<byte> d, IPEndPoint from, out int n)
    {
        n = 0;
        if (d.Length != ControlDatagramSize) return AcceptResult.Rejected;
        Span<byte> ctx = stackalloc byte[PacketAuth.ContextSize];
        for (int i = -1; i < _pending.Count; i++)
        {
            ulong nonce;
            if (i < 0) { if (_active is not { } a) continue; nonce = a; }
            else nonce = _pending[_pending.Count - 1 - i];
            Ctx(nonce, ctx);
            if (!PacketAuth.TryOpen(_key, PacketAuth.DirPhoneToPc, ctx, d, out int len, out uint ctr)) continue;
            // A tag matches only one nonce, so a stale ctr here is a replay: stop searching.
            if (ctr <= _lastCtr.GetValueOrDefault(nonce)) return AcceptResult.Rejected;
            _lastCtr[nonce] = ctr;
            _activeEndPoint = from;
            n = len;
            if (nonce == _active) return AcceptResult.Control;
            _pending.Remove(nonce);
            _active = nonce;
            return AcceptResult.ControlNewPhone;
        }
        return AcceptResult.Rejected;
    }

    // Only the active phone may ask, and asking never changes who is active or where it is.
    AcceptResult AcceptQuestion(ReadOnlySpan<byte> d, out int n)
    {
        n = 0;
        if (_active is not { } nonce) return AcceptResult.Rejected;
        Span<byte> ctx = stackalloc byte[PacketAuth.ContextSize];
        Ctx(nonce, ctx);
        if (!PacketAuth.TryOpen(_key, PacketAuth.DirPhoneToPc, ctx, d, out int len, out uint ctr)
            || ctr <= _lastCtr.GetValueOrDefault(nonce))
            return AcceptResult.Rejected;
        var result = ControlPacket.ParseQuestion(d[..len]) != null ? AcceptResult.Question
            : ControlPacket.ParseHeard(d[..len]) != null ? AcceptResult.Heard
            : AcceptResult.Rejected;
        if (result == AcceptResult.Rejected) return result;
        _lastCtr[nonce] = ctr;
        n = len;
        return result;
    }

    /// <summary>True if this accepted ping payload comes from the active phone's nonce (pings replayed
    /// from an earlier PC run authenticate too, but their nonce never becomes active here).</summary>
    public bool IsActivePing(ReadOnlySpan<byte> pingPayload)
    {
        if (pingPayload.Length != PingPayloadSize) return false;
        ulong nonce = BinaryPrimitives.ReadUInt64LittleEndian(pingPayload[PingNonceOffset..]);
        lock (_lock) return nonce == _active;
    }

    public byte[] BuildPong(ReadOnlySpan<byte> pingPayload)
    {
        if (pingPayload.Length != PingPayloadSize || BinaryPrimitives.ReadUInt32LittleEndian(pingPayload) != ControlPacket.PingMarker)
            throw new ArgumentException("not a 25-byte ping payload", nameof(pingPayload));
        Span<byte> pong = stackalloc byte[PongPayloadSize];
        pingPayload[..PingEchoSize].CopyTo(pong);
        _pcSession.CopyTo(pong[PingEchoSize..]);
        Span<byte> ctx = stackalloc byte[PacketAuth.ContextSize];
        Ctx(BinaryPrimitives.ReadUInt64LittleEndian(pingPayload[PingNonceOffset..]), ctx);
        var dest = new byte[PongPayloadSize + PacketAuth.TrailerSize];
        lock (_lock)
        {
            if (_sendCtr > uint.MaxValue) throw new InvalidOperationException("PC send counter exhausted");
            PacketAuth.Seal(_key, PacketAuth.DirPcToPhone, ctx, pong, (uint)_sendCtr++, dest);
        }
        return dest;
    }

    public byte[]? SealForActive(ReadOnlySpan<byte> payload)
    {
        Span<byte> ctx = stackalloc byte[PacketAuth.ContextSize];
        var dest = new byte[payload.Length + PacketAuth.TrailerSize];
        lock (_lock)
        {
            // Stop sealing rather than wrap: a reused ctr would be dropped by the phone anyway.
            if (_active is not { } nonce || _sendCtr > uint.MaxValue) return null;
            Ctx(nonce, ctx);
            PacketAuth.Seal(_key, PacketAuth.DirPcToPhone, ctx, payload, (uint)_sendCtr++, dest);
        }
        return dest;
    }
}
