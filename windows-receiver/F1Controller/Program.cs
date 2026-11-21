using System;
using System.Diagnostics;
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
        if (launch == Launch.Window) LaunchMode.AttachParentConsole(); // started from a terminal: print there

        int port = 5555;
        bool validate = false, logTransport = false, noVigem = false, noTelemetry = false, radioDemo = false;
        bool hidHideCleanup = false, newCode = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], out port) || port < 1 || port > 65535)
                    {
                        Console.Error.WriteLine("Invalid port number.");
                        return 1;
                    }
                    break;
                case "--validate": validate = true; break;
                case "--log-transport": logTransport = true; break;
                case "--no-vigem": noVigem = true; break;
                case "--no-telemetry": noTelemetry = true; break;
                case "--radio-demo": radioDemo = true; break;
                case "--ds4": break; // the mode is detected now; kept so old shortcuts and scripts still work
                case "--hidhide-cleanup": hidHideCleanup = true; break;
                case "--new-code": newCode = true; break;
                case "--help":
                case "-h":
                    PrintUsage();
                    return 0;
                default:
                    Console.Error.WriteLine($"Unknown argument: {args[i]}");
                    PrintUsage();
                    return 1;
            }
        }

        // Uninstaller: undo FullLock's HidHide changes and remove it from the whitelist
        if (hidHideCleanup)
        {
            Pad.PadMode.CreateHidHideGuard(AppPaths.Default, Console.WriteLine)?.Cleanup();
            return 0;
        }

        // Rotates the pair code without starting the receiver or touching drivers
        if (newCode)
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

        var options = new EngineOptions(port, noVigem, noTelemetry, validate, logTransport, radioDemo);
        var guard = noVigem ? null : Pad.PadMode.CreateHidHideGuard(AppPaths.Default, Console.WriteLine);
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

    /// <summary>No window: one status line per second until Ctrl+C.</summary>
    static async Task<int> RunHeadlessAsync(Engine engine)
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };

        var run = engine.RunAsync(cts.Token);
        while (!cts.IsCancellationRequested)
        {
            Console.WriteLine(StatusLine.Format(engine.Snapshot, DateTime.Now));
            if (engine.Snapshot.Status == Status.DriverMissing)
            {
                Console.WriteLine(Drivers.ViGEmMissingMessage);
                return Drivers.MissingDriverExitCode;
            }
            try { await Task.Delay(1000, cts.Token); }
            catch (OperationCanceledException) { break; }
        }
        await run;
        engine.Dispose();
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
