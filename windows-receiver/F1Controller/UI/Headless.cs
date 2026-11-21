using System.Runtime.InteropServices;
using System.Text;

namespace F1Controller.UI;

/// <summary>
/// The no-window mode: one status line per second to the pipe or file, until Ctrl+C or the reader goes away.
/// Console.WriteLine can't tell: .NET swallows broken-pipe errors on stdout, so a closed pipe would leave
/// FullLock running invisibly, holding the pad and the single-instance lock.
/// </summary>
public static class Headless
{
    public static async Task RunLoopAsync(Func<string> line, Func<string, bool> tryWrite, TimeSpan interval, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (!tryWrite(line())) return;
            try { await Task.Delay(interval, ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Writes one line straight to the stdout handle; false when the pipe is closed (or the write fails).</summary>
    public static bool TryWriteStdout(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text + Environment.NewLine);
        return WriteFile(GetStdHandle(-11), bytes, bytes.Length, out int written, IntPtr.Zero) && written == bytes.Length;
    }

    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int nStdHandle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteFile(IntPtr hFile, byte[] buffer, int count, out int written, IntPtr overlapped);
}
