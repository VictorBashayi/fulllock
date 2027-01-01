using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using F1Controller.Controller;
using F1Controller.Core;
using F1Controller.UI;

namespace F1Controller;

[SupportedOSPlatform("windows")]
class Program
{
    [STAThread] // WPF needs an STA main thread, so Main can't be async
    static int Main(string[] args)
    {
        var launch = LaunchMode.Detect();
        var cmd = CommandLine.Parse(args);
        switch (LaunchMode.ConsoleFor(launch, cmd.Command))
        {
            case ConsoleUse.Output: LaunchMode.AttachParentConsole(); break; // started from a terminal: print there
            case ConsoleUse.SignalsOnly: LaunchMode.AttachParentForSignals(); break;
        }

        if (cmd.Command == Command.Help) { PrintUsage(); return 0; }
        if (cmd.Command == Command.Error)
        {
            Console.Error.WriteLine(cmd.Error);
            PrintUsage();
            return 1;
        }

        // Uninstaller: undo FullLock's HidHide changes and remove it from the whitelist
        if (cmd.Command == Command.HidHideCleanup)
        {
            Pad.PadMode.CreateHidHideGuard(AppPaths.Default, Console.WriteLine)?.Cleanup();
            return 0;
        }

        // Rotates the pair code without starting the receiver or touching drivers
        if (cmd.Command == Command.NewCode)
        {
            var fresh = Security.PairingStore.CreateNew(AppPaths.Default.PairingFile);
            Console.WriteLine($"New pair code: {Security.PairingCode.Format(fresh.Code)} — re-pair every phone.");
            return 0;
        }

        // The game saturates CPU/GPU; at normal priority our receive loop waits
        // behind it, which adds to ping RTT and input latency.
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.High; }
        catch (Exception) { /* runs fine without it */ }

        using var instance = new SingleInstance("FullLock");
        if (!instance.IsFirst)
        {
            if (launch == Launch.Headless) { Console.WriteLine("FullLock is already running"); return 3; }
            FocusRunningCopy();
            return 0;
        }

        var options = cmd.Options;
        var guard = options.NoVigem ? null : Pad.PadMode.CreateHidHideGuard(AppPaths.Default, Console.WriteLine);
        using var engine = new Engine(options, AppPaths.Default, CreateVirtualPad, guard);
        return launch == Launch.Headless ? RunHeadlessAsync(engine).GetAwaiter().GetResult() : RunWindow(engine);
    }

    /// <summary>The window owns the lifetime: closing it, logging off or crashing all release the pad and un-hide the DS4.</summary>
    static int RunWindow(Engine engine)
    {
        using var cts = new CancellationTokenSource();
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose };
        app.SessionEnding += (_, _) => engine.Dispose();
        app.DispatcherUnhandledException += (_, _) => engine.Dispose();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => engine.Dispose();

        var run = Task.Run(() => engine.RunAsync(cts.Token));
        app.Run(new UI.MainWindow(engine));
        cts.Cancel();
        engine.Dispose();
        try { run.Wait(TimeSpan.FromSeconds(2)); } catch (AggregateException) { /* already shutting down */ }
        return 0;
    }

    /// <summary>Bring the first FullLock's window forward. By process, not window title: a folder window named "FullLock" would match a title.</summary>
    static void FocusRunningCopy()
    {
        int self = Environment.ProcessId;
        foreach (var p in Process.GetProcessesByName("FullLock"))
        {
            if (p.Id == self || p.MainWindowHandle == IntPtr.Zero) continue;
            ShowWindow(p.MainWindowHandle, SwRestore);
            SetForegroundWindow(p.MainWindowHandle);
            return;
        }
    }

    const int SwRestore = 9;
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    /// <summary>The virtual Xbox 360 pad; throws when ViGEmBus is missing or won't start.</summary>
    internal static XInputController CreateVirtualPad()
    {
        if (!Drivers.ViGEmBusInstalled) throw new InvalidOperationException("ViGEmBus is not installed");
        var pad = new XInputController();
        try { pad.Connect(); }
        catch { pad.Dispose(); throw; }
        return pad;
    }

    /// <summary>No window: one status line per second until Ctrl+C, the console closing, or the pipe closing.</summary>
    static async Task<int> RunHeadlessAsync(Engine engine)
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        // Console closed, logoff, shutdown: Windows kills us when the handler returns, so restore HidHide here
        var signals = new[] { PosixSignal.SIGHUP, PosixSignal.SIGTERM, PosixSignal.SIGQUIT }
            .Select(sig => PosixSignalRegistration.Create(sig, _ => { cts.Cancel(); engine.Dispose(); }))
            .ToList();

        var run = engine.RunAsync(cts.Token);
        await Headless.RunLoopAsync(() =>
        {
            var s = engine.Snapshot;
            if (s.Status == Status.DriverMissing) cts.Cancel(); // nothing can run; print the line, then the reason
            return StatusLine.Format(s, DateTime.Now);
        }, Headless.TryWriteStdout, TimeSpan.FromSeconds(1), cts.Token);

        cts.Cancel(); // the pipe closed: stop everything
        await run;
        engine.Dispose();
        foreach (var r in signals) r.Dispose();
        if (engine.Snapshot.Status == Status.DriverMissing)
        {
            Headless.TryWriteStdout(Drivers.ViGEmMissingMessage);
            return Drivers.MissingDriverExitCode;
        }
        PrintValidation(engine);
        return 0;
    }

    static void PrintValidation(Engine engine)
    {
        var c = engine.Correlation;
        if (c == null || c.SampleCount == 0) return;
        Console.WriteLine($"steer_r2={c.SteerR2:F6} steer_mae={c.SteerMAE:F6} throttle_r2={c.ThrottleR2:F6} brake_r2={c.BrakeR2:F6} samples={c.SampleCount} " +
            $"pass={(c.SteerR2 > 0.99 && c.SteerMAE < 0.05 ? "yes" : "no")}");
    }

    internal static void PrintUsage()
    {
        Console.WriteLine("""
            FullLock

            Usage: FullLock.exe [options]

            Options:
              --port <N>        UDP listen port (default: 5555)
              --validate        Enable F1 telemetry validation (port 20777)
              --log-transport   Log transport metrics to CSV
              --record-race     Save race telemetry to the logs folder
              --no-vigem        Disable virtual controller (transport only)
              --no-telemetry    Don't listen for game telemetry / send it to the phone
              --radio-demo      Send one sample engineer call of each priority once the phone connects
              --new-code        Generate a new pair code (every phone must re-pair)
              --hidhide-cleanup Undo FullLock's HidHide changes (used by the uninstaller)
              -h, --help        Show this help

            With output piped or redirected, FullLock runs without a window and prints one status line per second.
            """);
    }
}
