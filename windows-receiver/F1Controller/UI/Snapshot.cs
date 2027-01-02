using F1Controller.Pad;

namespace F1Controller.UI;

/// <summary>What the window shows, highest precedence first.</summary>
public enum Status { DriverMissing, Calibrating, Pad, Phone, SignalLost, Pairing, Waiting }

/// <summary>An input source, and which row set the window shows (Phone = pair code row, Pad = tuning rows).</summary>
public enum Source { None, Phone, Pad }

/// <summary>The game's race data: off by option, port taken by another program, never seen this run, seen but silent, or arriving.</summary>
public enum GameStatus { Off, PortBusy, NotSeen, Quiet, Sending }

/// <summary>Format is the game's telemetry year (2021, 2023 ...), 0 when nothing has arrived.</summary>
public readonly record struct GameLink(GameStatus Status, int Format);

/// <summary>Numbers for the status line only; the window never shows them.</summary>
public sealed record Diagnostics(int PacketsPerSecond, double LossPercent, double JitterUs, double SubmitUs, long RejectedPackets, bool PairedThisRun);

/// <summary>Raw facts the Engine gathers each time a snapshot is read.</summary>
public readonly record struct SnapshotInputs(
    bool DriverMissing,
    bool PadConnected, bool PadStale, bool PadCalibrating, byte PadBattery,
    bool PhoneReceiving, bool PhoneSeen,
    bool PairedBefore, Source LastDriver,
    short Steer, byte Throttle, byte Brake,
    string? LastingWarning, string? OneOffWarning, TimeSpan OneOffAge,
    bool NetworkBlocksPhone = false);

/// <summary>One immutable picture of FullLock's state, drawn by the window and printed by the status line.</summary>
public sealed record Snapshot(
    Status Status, Source Rows, string? Warning,
    double Steer, double Throttle, double Brake,
    byte? PadBattery, float LockDeg, float DeadzoneDeg, float Curve,
    string PairCode, Diagnostics Diag, bool PhoneBlocked = false)
{
    public static readonly TimeSpan OneOffLifetime = TimeSpan.FromSeconds(10);

    public static Snapshot From(SnapshotInputs i, PadSettings s, string pairCode, Diagnostics d)
    {
        var status =
            i.DriverMissing ? Status.DriverMissing
            : i.PadConnected ? (i.PadCalibrating ? Status.Calibrating : i.PadStale ? Status.SignalLost : Status.Pad)
            : i.PhoneReceiving ? Status.Phone
            : i.PhoneSeen && i.LastDriver == Source.Phone ? Status.SignalLost
            : !i.PairedBefore ? Status.Pairing
            : Status.Waiting;

        var rows = status switch
        {
            Status.DriverMissing or Status.Pairing => Source.None,
            _ when i.PadConnected => Source.Pad,
            _ => Source.Phone,
        };

        // Calibrating and SignalLost need action now; a warning waits until they pass.
        // A fresh one-off beats a lasting warning for its 10 s, or "Install HidHide" would hide every failed save.
        string? oneOff = i.OneOffAge < OneOffLifetime ? i.OneOffWarning : null;
        string? warning = status is Status.Calibrating or Status.SignalLost ? null : oneOff ?? i.LastingWarning;

        bool live = status is Status.Pad or Status.Phone;
        return new Snapshot(status, rows, warning,
            live ? Math.Clamp(i.Steer / 32767.0, -1, 1) : 0,
            live ? i.Throttle / 255.0 : 0,
            live ? i.Brake / 255.0 : 0,
            i.PadConnected ? i.PadBattery : null,
            s.LockDeg, s.DeadzoneDeg, s.Curve, pairCode, d,
            i.NetworkBlocksPhone && !i.PadConnected && status is (Status.Pairing or Status.Waiting or Status.SignalLost));
    }
}
