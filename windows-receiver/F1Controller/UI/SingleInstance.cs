using System.Runtime.InteropServices;

namespace F1Controller.UI;

/// <summary>One FullLock per user session: a second copy would fight over UDP 5555 and the virtual pad.</summary>
public sealed class SingleInstance : IDisposable
{
    private const int AnyProcess = -1;

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show; // a window hidden in the tray has no handle to look for, so ask by name
    private RegisteredWaitHandle? _waiting;

    public SingleInstance(string name)
    {
        _mutex = new Mutex(initiallyOwned: true, @"Local\" + name, out bool createdNew);
        IsFirst = createdNew;
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + name + ".Show");
    }

    public bool IsFirst { get; }

    /// <summary>First copy: calls <paramref name="show"/> on a pool thread each time another copy is started.</summary>
    public void OnShowRequested(Action show) =>
        _waiting = ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => show(), null, Timeout.Infinite, executeOnlyOnce: false);

    /// <summary>Second copy: asks the first to come forward, and lets it take the foreground from us.</summary>
    public void AskFirstToShow()
    {
        AllowSetForegroundWindow(AnyProcess);
        _show.Set();
    }

    public void Dispose()
    {
        _waiting?.Unregister(null);
        _show.Dispose();
        if (IsFirst) _mutex.ReleaseMutex();
        _mutex.Dispose();
    }

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
}
