using F1Controller.Validation;

namespace F1Controller.Tests;

public class RaceRecorderTests
{
    // 2021 header: format @0, packetId @5; the tail byte tells datagrams apart.
    private static byte[] Datagram(byte id, byte tag = 0, int format = 2021)
    {
        var buf = new byte[25];
        buf[0] = (byte)format; buf[1] = (byte)(format >> 8);
        buf[5] = id;
        buf[24] = tag;
        return buf;
    }

    private static List<(uint Ms, byte[] Data)> Recorded(params (byte Id, long Ms)[] packets)
    {
        var stream = new MemoryStream();
        using (var rec = new RaceRecorder(stream))
            foreach (var (id, ms) in packets)
                rec.Record(id, Datagram(id), ms);
        return RaceRecorder.Read(new MemoryStream(stream.ToArray())).ToList();
    }

    [Fact]
    public void RoundTrip_TwoEntries()
    {
        var stream = new MemoryStream();
        using (var rec = new RaceRecorder(stream))
        {
            rec.Record(1, Datagram(1, 10), 5);
            rec.Record(3, Datagram(3, 20), 70_000);
        }

        var read = RaceRecorder.Read(new MemoryStream(stream.ToArray())).ToList();

        Assert.Equal(new uint[] { 5, 70_000 }, read.Select(e => e.Ms));
        Assert.Equal(Datagram(1, 10), read[0].Data);
        Assert.Equal(Datagram(3, 20), read[1].Data);
    }

    [Fact]
    public void UnwantedId_Skipped() => Assert.Empty(Recorded((6, 0)));

    [Theory]
    [InlineData(2, 200)]
    [InlineData(7, 200)]
    [InlineData(10, 200)]
    public void FrequentIds_Throttled(byte id, long interval) =>
        Assert.Equal(new uint[] { 0, (uint)interval },
            Recorded((id, 0), (id, interval / 2), (id, interval)).Select(e => e.Ms));

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(4)]
    public void OtherIds_AlwaysKept(byte id) => Assert.Equal(2, Recorded((id, 0), (id, 1)).Count);

    // One car per packet, cycling through the cars: any limit would lose cars
    [Fact]
    public void CarPackets_AlwaysKept() => Assert.Equal(2, Recorded((11, 0), (11, 50)).Count);

    [Theory]
    [InlineData(1)]  // cut inside the body
    [InlineData(28)] // cut inside the entry header
    public void TruncatedLastEntry_Ignored(int cut)
    {
        var stream = new MemoryStream();
        using (var rec = new RaceRecorder(stream))
        {
            rec.Record(1, Datagram(1), 0);
            rec.Record(1, Datagram(1), 1);
        }
        var bytes = stream.ToArray();

        Assert.Single(RaceRecorder.Read(new MemoryStream(bytes[..^cut])));
    }

    private sealed class FullDisk : MemoryStream
    {
        public int Writes;
        public override void Write(byte[] buffer, int offset, int count) { Writes++; throw new IOException("disk full"); }
        public override void Write(ReadOnlySpan<byte> buffer) { Writes++; throw new IOException("disk full"); }
    }

    [Fact]
    public void WriteFailure_StopsRecording_WithoutThrowing()
    {
        var disk = new FullDisk();
        using var rec = new RaceRecorder(disk);

        rec.Record(1, Datagram(1), 0);
        rec.Record(1, Datagram(1), 1);

        Assert.Equal(1, disk.Writes);
    }

    private sealed class BrokenOnFlush : MemoryStream
    {
        public override void Flush() => throw new IOException("disk gone");
        protected override void Dispose(bool disposing) => throw new IOException("disk gone");
    }

    [Fact]
    public void FlushAndDisposeFailures_DoNotThrow()
    {
        var rec = new RaceRecorder(new BrokenOnFlush());

        rec.Record(1, Datagram(1), 5000); // late enough to flush
        rec.Dispose();
    }

    [Fact]
    public void TryOpen_ImpossiblePath_ReturnsNull()
    {
        var file = Path.GetTempFileName(); // a file where the logs folder's parent should be
        try { Assert.Null(RaceRecorder.TryOpen(new AppPaths(file, file, file))); }
        finally { File.Delete(file); }
    }

    [Fact]
    public void Receiver_Records_2021_Only()
    {
        var stream = new MemoryStream();
        using (var rec = new RaceRecorder(stream))
        {
            using var rx = new TelemetryReceiver(0) { Recorder = rec };
            rx.HandleSafely(Datagram(1, 1));
            var newer = Datagram(1, 2, format: 2023).Concat(new byte[8]).ToArray();
            newer[6] = 1; // 2023 keeps the id at 6: a wanted one, so only the format rule can reject it
            rx.HandleSafely(newer);
        }

        var read = RaceRecorder.Read(new MemoryStream(stream.ToArray()));

        Assert.Equal(Datagram(1, 1), Assert.Single(read).Data);
    }
}
