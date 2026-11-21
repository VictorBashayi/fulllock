namespace F1Controller.UI;

/// <summary>One FullLock per user session: a second copy would fight over UDP 5555 and the virtual pad.</summary>
public sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;

    public SingleInstance(string name)
    {
        _mutex = new Mutex(initiallyOwned: true, @"Local\" + name, out bool createdNew);
        IsFirst = createdNew;
    }

    public bool IsFirst { get; }

    public void Dispose()
    {
        if (IsFirst) _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
