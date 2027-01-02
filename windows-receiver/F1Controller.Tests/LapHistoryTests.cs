using F1Controller.Validation;

namespace F1Controller.Tests;

public class LapHistoryTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "laphistory-" + Guid.NewGuid().ToString("N"));
    private string PathIn => Path.Combine(_dir, "laps.json");

    public LapHistoryTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void KeepsTenFastestSorted()
    {
        var laps = new LapHistory(PathIn);
        for (uint ms = 80011; ms >= 80000; ms--) laps.TryRecord(5, false, ms, 0, 0);
        var dry = laps.Get(5).Dry;
        Assert.Equal(10, dry.Count);
        Assert.Equal(80000u, dry[0].Ms);
        Assert.Equal(80009u, dry[9].Ms);
        Assert.False(laps.TryRecord(5, false, 80011, 0, 0));
    }

    [Fact]
    public void DryAndWetSeparate()
    {
        var laps = new LapHistory(PathIn);
        laps.TryRecord(5, false, 80000, 0, 0);
        laps.TryRecord(5, true, 95000, 0, 0);
        var t = laps.Get(5);
        Assert.Equal(80000u, Assert.Single(t.Dry).Ms);
        Assert.Equal(95000u, Assert.Single(t.Wet).Ms);
        Assert.Empty(laps.Get(6).Dry);
    }

    [Fact]
    public void UnknownTrackOrZeroIgnored()
    {
        var laps = new LapHistory(PathIn);
        Assert.False(laps.TryRecord(-1, false, 80000, 0, 0));
        Assert.False(laps.TryRecord(5, false, 0, 0, 0));
        Assert.Empty(laps.All());
    }

    [Fact]
    public void EqualTimesKeepBoth()
    {
        var laps = new LapHistory(PathIn);
        laps.TryRecord(5, false, 80000, 1, 1);
        Assert.True(laps.TryRecord(5, false, 80000, 2, 2));
        var dry = laps.Get(5).Dry;
        Assert.Equal(2, dry.Count);
        Assert.Equal((ushort)1, dry[0].S1);
        Assert.Equal((ushort)2, dry[1].S1);
    }

    [Fact]
    public void SurvivesRestart()
    {
        new LapHistory(PathIn).TryRecord(5, true, 95000, 27000, 28000);
        var lap = Assert.Single(new LapHistory(PathIn).Get(5).Wet);
        Assert.Equal(new LapHistory.Lap(95000, 27000, 28000, DateOnly.FromDateTime(DateTime.Now)), lap);
    }

    [Fact]
    public void CorruptFileStartsEmptyAndKeepsBad()
    {
        File.WriteAllText(PathIn, "{not json");
        var laps = new LapHistory(PathIn);
        Assert.Empty(laps.Get(5).Dry);
        Assert.True(File.Exists(PathIn + ".bad"));
        Assert.True(laps.TryRecord(5, false, 80000, 0, 0));
        Assert.Equal(80000u, Assert.Single(new LapHistory(PathIn).Get(5).Dry).Ms);
    }

    [Fact]
    public void SeedsFromPbStoreOnce()
    {
        var pbsPath = Path.Combine(_dir, "pbs.json");
        File.WriteAllText(pbsPath,
            "{\"5/13/dry\":{\"Ms\":76204,\"S1\":27062,\"S2\":27522,\"Date\":\"2026-11-20\"}," +
            "\"5/9/dry\":{\"Ms\":75000,\"S1\":0,\"S2\":0,\"Date\":\"2026-11-19\"}}");
        var pbs = new PbStore(pbsPath);

        var laps = new LapHistory(PathIn, pbs);
        var lap = Assert.Single(laps.Get(5).Dry);
        Assert.Equal(new LapHistory.Lap(76204, 27062, 27522, new DateOnly(2026, 11, 20)), lap);
        Assert.Empty(laps.Get(5).Wet);

        // File now exists, so a later start does not seed again.
        Assert.Single(new LapHistory(PathIn, pbs).Get(5).Dry);
    }

    [Fact]
    public void ChangedRaisedWithTrack()
    {
        var laps = new LapHistory(PathIn);
        var changed = new List<sbyte>();
        laps.Changed += id => changed.Add(id);
        laps.TryRecord(5, false, 80000, 0, 0);
        laps.TryRecord(7, true, 90000, 0, 0);
        for (uint ms = 80001; ms <= 80010; ms++) laps.TryRecord(5, false, ms, 0, 0);
        // 80010 is slower than the 10 kept laps, so it raises no event.
        Assert.Equal(11, changed.Count);
        Assert.Equal(7, changed[1]);
        Assert.False(laps.TryRecord(5, false, 90000, 0, 0));
        Assert.Equal(11, changed.Count);
    }

    [Fact]
    public void ChangingWhatALapWasDrivenWithIsSavedAndLeavesTheRest()
    {
        var path = Path.Combine(_dir, "laps.json");
        var laps = new LapHistory(path);
        laps.TryRecord(5, false, 76000, 1, 2);
        laps.TryRecord(5, false, 77000, 1, 2, DrivenWith.Phone);
        laps.TryRecord(5, true, 76000, 1, 2);
        sbyte? changed = null;
        laps.Changed += t => changed = t;

        var lap = laps.Get(5).Dry[0];
        Assert.True(laps.SetWith(5, false, lap, DrivenWith.Gamepad));
        Assert.False(laps.SetWith(5, false, lap, DrivenWith.Phone)); // that lap isn't there any more

        Assert.Equal((sbyte)5, changed);
        var read = new LapHistory(path).Get(5);
        Assert.Equal([DrivenWith.Gamepad, DrivenWith.Phone], read.Dry.Select(l => l.With));
        Assert.Equal([76000u, 77000u], read.Dry.Select(l => l.Ms));
        Assert.Equal(DrivenWith.Unknown, Assert.Single(read.Wet).With);
    }

    [Theory]
    [InlineData(true, true, false, DrivenWith.Gamepad)]
    [InlineData(false, true, true, DrivenWith.Phone)]
    [InlineData(false, false, true, DrivenWith.Gamepad)] // DS4Windows
    [InlineData(false, false, false, DrivenWith.Unknown)]
    public void DrivenByPadPhoneOrDs4Windows(bool pad, bool phone, bool mapper, DrivenWith expected) =>
        Assert.Equal(expected, F1Controller.Core.Engine.DrivenBy(pad, phone, mapper));
}
