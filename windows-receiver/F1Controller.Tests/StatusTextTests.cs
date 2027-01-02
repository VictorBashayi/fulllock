using F1Controller.Pad;
using F1Controller.UI;

namespace F1Controller.Tests;

public class StatusTextTests
{
    private static StatusText Text(Status status, GameStatus game = GameStatus.Sending, int format = 2021, Source rows = Source.Phone, string? warning = null) =>
        StatusText.For(new Snapshot(status, rows, warning, 0, 0, 0, rows == Source.Pad ? (byte)80 : null, 45, 0, 0, "", new(0, 0, 0, 0, 0, false)), new(game, format));

    [Fact]
    public void ReadyNamesWhatSteersWhat()
    {
        Assert.Equal(("Ready to race", "Your phone is steering F1 2021"), (Text(Status.Phone).Title, Text(Status.Phone).Detail));
        Assert.Equal("Connected, 80% battery", Text(Status.Pad, rows: Source.Pad).Controller.Detail);
    }

    [Fact]
    public void GameHelpOnlyBeforeAnythingArrived()
    {
        Assert.True(Text(Status.Phone, GameStatus.NotSeen, 0).ShowGameHelp);
        Assert.Equal("Your phone is steering", Text(Status.Phone, GameStatus.NotSeen, 0).Detail);
        Assert.False(Text(Status.Phone, GameStatus.Quiet).ShowGameHelp); // in the menus
        Assert.False(Text(Status.Phone, GameStatus.PortBusy, 0).ShowGameHelp);
    }

    [Fact]
    public void ProblemsAreMarked()
    {
        Assert.Equal(CheckState.Problem, Text(Status.DriverMissing).Driver.State);
        Assert.Equal(CheckState.Problem, Text(Status.SignalLost).Controller.State);
        Assert.Equal(CheckState.Problem, Text(Status.Phone, GameStatus.PortBusy, 0).Game.State);
        Assert.Equal("Close DS4Windows", Text(Status.Phone, warning: "Close DS4Windows").Warning);
    }

    [Theory]
    [InlineData(2021, "F1 2021", "Sending race data")]
    [InlineData(2023, "F1 23", "Connected, without laps or engineer")]
    public void OnlyF12021HasLaps(int format, string name, string detail)
    {
        var game = Text(Status.Phone, format: format).Game;
        Assert.Equal((name, detail), (game.Name, game.Detail));
    }

    [Fact]
    public void WindowSettingsSurviveAndABadFileMeansDefaults()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            Assert.True(WindowSettings.Load(path).CloseToTray);
            new WindowSettings { CloseToTray = false }.Save(path);
            Assert.False(WindowSettings.Load(path).CloseToTray);
            File.WriteAllText(path, "{ nope");
            Assert.True(WindowSettings.Load(path).CloseToTray);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void SecondCopyAsksTheFirstToShow()
    {
        var name = "FullLockTest" + Guid.NewGuid().ToString("N");
        using var first = new SingleInstance(name);
        using var asked = new ManualResetEventSlim();
        first.OnShowRequested(asked.Set);
        bool secondIsFirst = true;
        // A mutex belongs to a thread, so the second copy needs its own
        var t = new Thread(() => { using var second = new SingleInstance(name); secondIsFirst = second.IsFirst; second.AskFirstToShow(); });
        t.Start();
        t.Join();
        Assert.True(first.IsFirst);
        Assert.False(secondIsFirst);
        Assert.True(asked.Wait(5000));
    }
}
