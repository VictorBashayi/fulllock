using F1Controller.Core;
using F1Controller.UI;

namespace F1Controller.Tests;

public class CommandLineTests
{
    [Fact]
    public void NoArgs_Run() => Assert.Equal(Command.Run, CommandLine.Parse([]).Command);

    [Theory]
    [InlineData("--new-code", Command.NewCode)]
    [InlineData("--hidhide-cleanup", Command.HidHideCleanup)]
    [InlineData("--help", Command.Help)]
    [InlineData("-h", Command.Help)]
    [InlineData("--bogus", Command.Error)]
    [InlineData("--ds4", Command.Run)]
    public void OneFlag(string flag, Command expected) => Assert.Equal(expected, CommandLine.Parse([flag]).Command);

    [Fact]
    public void Port_Parsed()
    {
        var c = CommandLine.Parse(["--port", "6000", "--no-vigem"]);
        Assert.Equal(Command.Run, c.Command);
        Assert.Equal(6000, c.Options.Port);
        Assert.True(c.Options.NoVigem);
    }

    [Fact]
    public void RecordRace_OffUnlessAsked()
    {
        Assert.False(CommandLine.Parse([]).Options.RecordRace);
        Assert.True(CommandLine.Parse(["--record-race"]).Options.RecordRace);
    }

    [Theory]
    [InlineData(true, false, false, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, true, false)] // --validate still runs telemetry
    [InlineData(false, true, false, false)]
    public void RecordWithoutTelemetry_Warns(bool record, bool noTelemetry, bool validate, bool warns)
    {
        var options = new EngineOptions(RecordRace: record, NoTelemetry: noTelemetry, Validate: validate);
        Assert.Equal(warns, options.RecordWarning != null);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("70000")]
    [InlineData("x")]
    public void BadPort_Error(string port) => Assert.Equal(Command.Error, CommandLine.Parse(["--port", port]).Command);
}

public class ConsoleUseTests
{
    // The window must not stay attached to a terminal: its Ctrl+C / close would kill FullLock without restoring HidHide
    [Fact]
    public void Window_Run_DoesNotAttach() => Assert.Equal(ConsoleUse.None, LaunchMode.ConsoleFor(Launch.Window, Command.Run));

    [Theory]
    [InlineData(Command.Help)]
    [InlineData(Command.NewCode)]
    [InlineData(Command.HidHideCleanup)]
    [InlineData(Command.Error)]
    public void Window_OneShot_PrintsToTerminal(Command c) => Assert.Equal(ConsoleUse.Output, LaunchMode.ConsoleFor(Launch.Window, c));

    // Headless writes to its pipe/file; it attaches only so Ctrl+C reaches it
    [Fact]
    public void Headless_AttachesForSignalsOnly() => Assert.Equal(ConsoleUse.SignalsOnly, LaunchMode.ConsoleFor(Launch.Headless, Command.Run));
}

public class HeadlessLoopTests
{
    [Fact]
    public async Task StopsWhenTheWriteFails()
    {
        int calls = 0;
        bool TryWrite(string _) => ++calls < 3; // the reader went away on the 3rd line
        var loop = Headless.RunLoopAsync(() => "line", TryWrite, TimeSpan.FromMilliseconds(1), CancellationToken.None);
        Assert.Same(loop, await Task.WhenAny(loop, Task.Delay(5000)));
        Assert.Equal(3, calls);
    }

    [Fact]
    public async Task StopsOnCancel()
    {
        using var cts = new CancellationTokenSource();
        var loop = Headless.RunLoopAsync(() => "line", _ => true, TimeSpan.FromMilliseconds(1), cts.Token);
        cts.Cancel();
        Assert.Same(loop, await Task.WhenAny(loop, Task.Delay(5000)));
    }
}
