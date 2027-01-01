using System;
using System.Threading;

namespace F1Controller.Engineer;

/// <summary>
/// Holds the one unanswered question. The next race snapshot answers it; if none arrives in
/// time, a timer says so. Whichever takes the question first replies, so there is one reply.
/// <see cref="Ask"/> may be called from any thread, <see cref="OnSnapshot"/> from the telemetry thread.
/// </summary>
public sealed class QuestionDesk : IDisposable
{
    private sealed class Pending
    {
        public Question Question;
        public Timer Timer = null!;
    }

    private readonly Action<RadioCall> _send;
    private readonly Action<Exception>? _onError;
    private readonly TimeSpan _timeout;
    private readonly GapTrend _trend = new();
    private readonly object _sending = new();  // held while replying, so Dispose can't return mid-reply
    private Pending? _pending;
    private volatile bool _disposed;

    public QuestionDesk(Action<RadioCall> send, Action<Exception>? onError = null, TimeSpan? timeout = null)
    {
        _send = send;
        _onError = onError;
        _timeout = timeout ?? TimeSpan.FromSeconds(1);
    }

    public void Ask(Question q)
    {
        var p = new Pending { Question = q };
        // One timer per question, so a late tick can't time out the question that replaced it
        p.Timer = new Timer(_ => Expire(p), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        Interlocked.Exchange(ref _pending, p)?.Timer.Dispose();
        try { p.Timer.Change(_timeout, Timeout.InfiniteTimeSpan); }
        catch (ObjectDisposedException) { } // a snapshot or a newer question already took it
        if (_disposed) Take()?.Timer.Dispose();
    }

    public void OnSnapshot(RaceSnapshot s)
    {
        try
        {
            _trend.Update(s);
            if (Volatile.Read(ref _pending) == null) return;  // nothing asked: no allocation
            if (Take() is not { } p) return;
            p.Timer.Dispose();
            Reply(EngineerAnswers.Answer(p.Question, s, _trend));
        }
        catch (Exception ex)
        {
            Report(ex);
        }
    }

    public void Dispose()
    {
        lock (_sending) _disposed = true;
        Take()?.Timer.Dispose();
    }

    private Pending? Take() => Interlocked.Exchange(ref _pending, null);

    // Timer thread: an escaping exception would take the process down
    private void Expire(Pending p)
    {
        if (Interlocked.CompareExchange(ref _pending, null, p) != p) return;
        p.Timer.Dispose();
        try { Reply(EngineerAnswers.NoData); }
        catch (Exception ex) { Report(ex); }
    }

    private void Reply(string text)
    {
        lock (_sending)
        {
            if (!_disposed) _send(new RadioCall("answer", text, RadioPriority.Info, RadioCategory.Answer));
        }
    }

    private void Report(Exception ex)
    {
        try { _onError?.Invoke(ex); }
        catch (Exception) { /* the log is closed at shutdown; there is nowhere left to report */ }
    }
}
