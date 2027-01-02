using System.Collections.Concurrent;
using F1Controller.Engineer;

namespace F1Controller.Tests;

public class QuestionDeskTests
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Never = TimeSpan.FromMinutes(5);
    private static Question Position(ushort id = 1) => new(id, (byte)Topic.Position, 0);

    private static (QuestionDesk, ConcurrentQueue<RadioCall>) Desk(TimeSpan timeout)
    {
        var sent = new ConcurrentQueue<RadioCall>();
        return (new QuestionDesk(sent.Enqueue, timeout: timeout), sent);
    }

    [Fact]
    public void SnapshotBeforeTheTimeoutGivesTheRealAnswerOnce()
    {
        var (desk, sent) = Desk(Short);
        using var _ = desk;
        desk.Ask(Position());
        desk.OnSnapshot(Snapshots.Make(position: 6));
        desk.OnSnapshot(Snapshots.Make(position: 5));
        Thread.Sleep(300);
        Assert.Equal(new RadioCall("answer", "P6.", RadioPriority.Info, RadioCategory.Answer), Assert.Single(sent));
    }

    [Fact]
    public void NoSnapshotGivesTheTimeoutLineOnly()
    {
        var (desk, sent) = Desk(Short);
        using var _ = desk;
        desk.Ask(Position());
        Assert.True(SpinWait.SpinUntil(() => !sent.IsEmpty, 5000));
        desk.OnSnapshot(Snapshots.Make(position: 6));       // never followed by a late real answer
        Assert.Equal("No race data right now.", Assert.Single(sent).Text);
    }

    [Fact]
    public void ASecondQuestionReplacesTheFirst()
    {
        var (desk, sent) = Desk(Short);
        using var _ = desk;
        desk.Ask(Position(1));
        desk.Ask(new Question(2, (byte)Topic.LastLap, 0));
        desk.OnSnapshot(Snapshots.Make());
        Thread.Sleep(300);
        Assert.Equal("No lap time yet.", Assert.Single(sent).Text);
    }

    [Fact]
    public void AnswersInThePitLaneAndDuringWarmUp()
    {
        var (desk, sent) = Desk(Never);
        using var _ = desk;
        desk.Ask(Position());
        desk.OnSnapshot(Snapshots.Make(t: 0.1f, position: 6, pitStatus: 2));
        Assert.Equal("P6.", Assert.Single(sent).Text);
    }

    [Fact]
    public void KeepsTheGapTrendBetweenQuestions()
    {
        var (desk, sent) = Desk(Never);
        using var _ = desk;
        desk.OnSnapshot(Snapshots.Make(t: 100, lap: 1, position: 6, gapAhead: 2000));
        desk.OnSnapshot(Snapshots.Make(t: 190, lap: 2, position: 6, gapAhead: 2000));
        desk.OnSnapshot(Snapshots.Make(t: 280, lap: 3, position: 6, gapAhead: 1700));
        desk.Ask(new Question(1, (byte)Topic.Catching, (byte)Target.Ahead));
        desk.OnSnapshot(Snapshots.Make(t: 281, lap: 3, position: 6, gapAhead: 1700));
        Assert.Equal("You're catching the car ahead, 0.3 a lap.", Assert.Single(sent).Text);
    }

    [Fact]
    public void ErrorsGoToOnErrorNotTheTelemetryLoop()
    {
        var errors = new ConcurrentQueue<Exception>();
        using var desk = new QuestionDesk(_ => throw new InvalidOperationException("boom"), errors.Enqueue, Short);
        desk.Ask(Position());
        desk.OnSnapshot(Snapshots.Make());
        Assert.Single(errors);
        desk.Ask(Position());                               // and from the timer thread
        Assert.True(SpinWait.SpinUntil(() => errors.Count == 2, 5000));
    }

    [Fact]
    public void DisposeSilencesAPendingQuestion()
    {
        var (desk, sent) = Desk(Short);
        desk.Ask(Position());
        desk.Dispose();
        desk.Ask(Position());
        desk.OnSnapshot(Snapshots.Make());
        Thread.Sleep(300);
        Assert.Empty(sent);
    }

    [Fact]
    public void IdleSnapshotsDoNotAllocate()
    {
        var (desk, _) = Desk(Never);
        using var __ = desk;
        var laps = new[]
        {
            Snapshots.Make(lap: 1, position: 6, gapAhead: 1000, gapBehind: 1000),
            Snapshots.Make(lap: 2, position: 6, gapAhead: 900, gapBehind: 900),
        };
        for (int i = 0; i < 100; i++) desk.OnSnapshot(laps[i & 1]);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) desk.OnSnapshot(laps[i & 1]);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public async Task DisposeWaitsForTheReplyInProgressAndAskNeverDoes()
    {
        using var sending = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        int sent = 0;
        var desk = new QuestionDesk(_ => { sending.Set(); gate.Wait(5000); Interlocked.Increment(ref sent); }, timeout: Never);
        desk.Ask(Position());
        var answering = Task.Run(() => desk.OnSnapshot(Snapshots.Make()));
        Assert.True(sending.Wait(5000));

        var asking = new Thread(() => desk.Ask(Position(2)));   // the control receive loop; its own thread, as a busy pool can start a task late
        asking.Start();
        Assert.True(asking.Join(1000));
        var disposing = Task.Run(desk.Dispose);
        Assert.False(disposing.Wait(200));
        gate.Set();
        await Task.WhenAll(answering, disposing);

        desk.Ask(Position(3));
        desk.OnSnapshot(Snapshots.Make());
        Assert.Equal(1, sent);
    }
}
