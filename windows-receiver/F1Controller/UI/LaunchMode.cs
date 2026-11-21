using System.Runtime.InteropServices;

namespace F1Controller.UI;

public enum Launch { Headless, Window }

/// <summary>How the process uses the terminal it may have been started from.</summary>
public enum ConsoleUse { None, Output, SignalsOnly }

/// <summary>
/// Window or no window, decided from the real stdout handle. Console.IsOutputRedirected can't be used:
/// it reports true for a GUI process with no handle at all, i.e. a double-click.
/// </summary>
public static class LaunchMode
{
    private const uint FileTypeDisk = 1, FileTypePipe = 3;
    private const int StdOutputHandle = -11, AttachParentProcess = -1;

    /// <summary>Piped or redirected to a file → headless status lines (the agent path); anything else → the window.</summary>
    public static Launch Pick(uint stdoutFileType) =>
        stdoutFileType is FileTypeDisk or FileTypePipe ? Launch.Headless : Launch.Window;

    public static Launch Detect() => Pick(GetFileType(GetStdHandle(StdOutputHandle)));

    /// <summary>
    /// The window never stays attached: a terminal's Ctrl+C or close would kill it without restoring HidHide.
    /// One-shot commands print to the terminal. Headless keeps its pipe/file and attaches only so Ctrl+C reaches it.
    /// </summary>
    public static ConsoleUse ConsoleFor(Launch launch, Command command) =>
        launch == Launch.Headless ? ConsoleUse.SignalsOnly
        : command == Command.Run ? ConsoleUse.None
        : ConsoleUse.Output;

    /// <summary>Attach to the parent's console for Ctrl+C only; stdout stays the pipe or file.</summary>
    public static void AttachParentForSignals() => AttachConsole(AttachParentProcess);

    /// <summary>
    /// When started from a terminal, write Console output there (one-shot commands like --new-code).
    /// The std handles stay the GUI defaults after attaching, so CONOUT$ is opened directly.
    /// </summary>
    public static bool AttachParentConsole()
    {
        if (!AttachConsole(AttachParentProcess)) return false;
        try
        {
            var conout = new FileStream("CONOUT$", FileMode.Open, FileAccess.Write);
            var writer = new StreamWriter(conout) { AutoFlush = true };
            Console.SetOut(writer);
            Console.SetError(writer);
            return true;
        }
        catch (IOException) { return false; }
    }

    [DllImport("kernel32.dll")] private static extern IntPtr GetStdHandle(int nStdHandle);
    [DllImport("kernel32.dll")] private static extern uint GetFileType(IntPtr hFile);
    [DllImport("kernel32.dll")] private static extern bool AttachConsole(int dwProcessId);
}
