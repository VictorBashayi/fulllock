using F1Controller.Engineer;
using F1Controller.Validation;

namespace F1Controller.Tests;

public sealed class RaceKeeperTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "races-" + Guid.NewGuid().ToString("N"));
    private readonly RaceStore _store;
    private readonly RaceKeeper _keeper;
    private DateTime _now = new(2027, 1, 1, 20, 12, 29);

    public RaceKeeperTests()
    {
        _store = new RaceStore(_dir);
        _keeper = new RaceKeeper(_store, () => _now);
    }

    public void Dispose()
    {
        _store.Flush(); // waits for a background write
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private void Drive(float t, byte lap, uint last = 0, ushort s1 = 0, ushort s2 = 0, byte pit = 0, byte stops = 0,
        bool finished = false, bool invalid = false, bool isRace = true) =>
        _keeper.OnSnapshot(Snapshots.Make(t: t, lap: lap, lastLapMs: last, s1Ms: s1, s2Ms: s2, pitStatus: pit, pitStops: stops,
            finished: finished, lapInvalid: invalid, isRace: isRace));

    private RaceLog Race => Assert.Single(_store.All());

    [Fact]
    public void KeepsEachFinishedLapWithItsSectors()
    {
        Drive(100, 1);
        Drive(190, 1, s1: 30000, s2: 40000);
        Assert.Empty(_store.All()); // nothing to show before a lap is done
        Drive(191, 2, last: 93000);
        Assert.Equal([new RaceLap(1, 93000, 30000, 40000, 23000)], Race.Laps);
        Assert.Equal(_now, Race.Started);
    }

    [Fact]
    public void MarksTheLapsInAndOutOfThePits()
    {
        Drive(99, 8, s1: 30000, s2: 40000);
        Drive(100, 8, s1: 30000, s2: 40000, pit: 1);
        Drive(101, 9, last: 95000, pit: 1);
        Drive(120, 9, s1: 50000, s2: 40000, stops: 1);
        Drive(190, 10, last: 112000, stops: 1);
        Assert.Equal([PitLap.In, PitLap.Out], Race.Laps.Select(l => l.Pit));
        Assert.Equal(1, Race.Stops);
    }

    [Fact]
    public void FlashbackAcrossTheLineDropsTheUndoneLap()
    {
        Drive(100, 3, s1: 30000, s2: 40000);
        Drive(101, 4, last: 93000);
        Drive(96, 3);
        Assert.Empty(Race.Laps.Where(l => l.N == 3));
        Drive(102, 4, last: 92500);
        Assert.Equal(new RaceLap(3, 92500, 0, 0, 0), Assert.Single(Race.Laps));
    }

    [Fact]
    public void LastLapCountsWhenTheGameStaysOnIt()
    {
        Drive(100, 5, last: 94000, s1: 30000, s2: 40000);
        Drive(101, 5, last: 93000, s1: 30000, s2: 40000, finished: true);
        Drive(102, 6, last: 93000, finished: true); // the slow-down lap isn't a lap
        Assert.Equal(5, Assert.Single(Race.Laps).N);
        Assert.True(Race.Finished);
    }

    [Fact]
    public void RestartIsANewRace()
    {
        Drive(100, 1, s1: 30000, s2: 40000);
        Drive(101, 2, last: 93000);
        _now = _now.AddMinutes(5);
        Drive(1, 1);
        Drive(90, 1, s1: 30000, s2: 40000);
        Drive(91, 2, last: 92000);
        Assert.Equal([92000u, 93000u], _store.All().Select(r => r.Laps[0].Ms)); // newest first
    }

    [Fact]
    public void RestartingFullLockMidRaceContinuesTheSameRace()
    {
        Drive(100, 1, s1: 30000, s2: 40000);
        Drive(101, 2, last: 93000);
        _store.Flush();

        var store = new RaceStore(_dir);
        var keeper = new RaceKeeper(store, () => _now.AddHours(1));
        keeper.OnSnapshot(Snapshots.Make(t: 300, lap: 4, s1Ms: 30000, s2Ms: 40000));
        keeper.OnSnapshot(Snapshots.Make(t: 301, lap: 5, lastLapMs: 92000));
        store.Flush();
        var race = Assert.Single(store.All());
        Assert.Equal([1, 4], race.Laps.Select(l => l.N)); // laps 2 and 3 were never seen
        Assert.Equal(_now, race.Started);
    }

    [Fact]
    public void PracticeIsNotKept()
    {
        Drive(100, 1, isRace: false);
        Drive(190, 2, last: 93000, isRace: false);
        Assert.Empty(_store.All());
    }

    [Fact]
    public void AnswerKeepsTheWordsAndTheLap()
    {
        Drive(100, 4, s1: 30000, s2: 40000);
        Drive(101, 5, last: 93000);
        _keeper.OnHeard("\"gap to the car ahead\" -> GAP AHEAD");
        _keeper.OnAnswer("0.5 to the car ahead.");
        _keeper.OnAnswer("P3."); // its words were lost on the way
        Assert.Equal([new RaceAsked(5, "gap to the car ahead", "0.5 to the car ahead."), new RaceAsked(5, "", "P3.")], Race.Asked);
    }

    [Fact]
    public void QuestionNobodyAnsweredDoesNotLeakIntoTheNextAnswer()
    {
        Drive(100, 4, s1: 30000, s2: 40000);
        Drive(101, 5, last: 93000);
        _keeper.OnHeard("\"anyone us\" -> Unknown");
        _keeper.OnHeard("\"best lap\" -> BEST_LAP");
        _keeper.OnAnswer("1:32.763.");
        Assert.Equal("best lap", Assert.Single(Race.Asked).Question);
    }

    [Fact]
    public void AnswerWithNoRaceIsIgnored()
    {
        _keeper.OnHeard("\"gap ahead\" -> GAP AHEAD");
        _keeper.OnAnswer(EngineerAnswers.NoData);
        Assert.Empty(_store.All());
    }

    [Fact]
    public void RacesComeBackAfterARestartAndABadFileIsLeftAlone()
    {
        Drive(100, 1, s1: 30000, s2: 40000);
        Drive(101, 2, last: 93000);
        _keeper.OnHeard("\"best lap\" -> BEST_LAP");
        _keeper.OnAnswer("1:33.000.");
        _store.Flush();
        var bad = Path.Combine(_dir, "race_20270102_000000.json");
        File.WriteAllText(bad, "{ not json");
        File.WriteAllText(Path.Combine(_dir, "race_20270102_000001.json"), "{}");

        var race = Assert.Single(new RaceStore(_dir).All());
        Assert.Equal(Race.Laps, race.Laps);
        Assert.Equal(Race.Asked, race.Asked);
        Assert.Equal(Race.Started, race.Started);
        Assert.True(File.Exists(bad));
    }
}
