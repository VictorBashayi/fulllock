using System.Buffers.Binary;

namespace F1Controller.Validation;

/// <summary>
/// Saves the raw telemetry datagrams needed to confirm packet field positions from real races.
/// Entry: [elapsedMs:u32][length:u16][datagram], little-endian.
/// </summary>
public sealed class RaceRecorder : IDisposable
{
    private const int EntryHeaderSize = 6;
    private const long FlushIntervalMs = 1000;

    private readonly Stream _output;
    private readonly object _gate = new(); // Dispose runs on another thread than Record
    private readonly long[] _nextMs = new long[12];
    private long _nextFlushMs = FlushIntervalMs;
    private bool _stopped;

    public RaceRecorder(Stream output) => _output = output;

    /// <summary>A recorder on a new log file, or null: recording is optional and must never stop the controls.</summary>
    public static RaceRecorder? TryOpen(AppPaths paths)
    {
        try { return new RaceRecorder(File.Create(paths.LogFile("race", "bin"))); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[Recorder] Recording off: {ex.Message}");
            return null;
        }
    }

    public void Record(byte packetId, ReadOnlySpan<byte> datagram, long elapsedMs)
    {
        // Wanted ids and their minimum spacing; the game sends the frequent ones far more often than needed
        int interval;
        switch (packetId)
        {
            case 1 or 3 or 4: interval = 0; break;
            case 2 or 7 or 10: interval = 200; break;
            case 11: interval = 100; break;
            default: return;
        }

        lock (_gate)
        {
            if (_stopped || elapsedMs < _nextMs[packetId]) return;
            _nextMs[packetId] = elapsedMs + interval;
            try
            {
                Span<byte> header = stackalloc byte[EntryHeaderSize];
                BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)elapsedMs);
                BinaryPrimitives.WriteUInt16LittleEndian(header[4..], (ushort)datagram.Length);
                _output.Write(header);
                _output.Write(datagram);
                if (elapsedMs >= _nextFlushMs)
                {
                    _nextFlushMs = elapsedMs + FlushIntervalMs;
                    _output.Flush();
                }
            }
            catch (Exception ex)
            {
                // Never let a full disk cost the phone a packet
                _stopped = true;
                Console.Error.WriteLine($"[Recorder] Stopped: {ex.Message}");
            }
        }
    }

    /// <summary>Entries in order; a cut-off last entry is ignored.</summary>
    public static IEnumerable<(uint Ms, byte[] Data)> Read(Stream s)
    {
        var header = new byte[EntryHeaderSize];
        while (s.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) == header.Length)
        {
            var data = new byte[BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(4))];
            if (s.ReadAtLeast(data, data.Length, throwOnEndOfStream: false) < data.Length)
                yield break;
            yield return (BinaryPrimitives.ReadUInt32LittleEndian(header), data);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _stopped = true;
            try { _output.Dispose(); }
            catch (IOException) { /* the last flush failed: only the tail is lost */ }
        }
    }
}
