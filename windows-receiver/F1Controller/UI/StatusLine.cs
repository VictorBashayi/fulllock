using System.Globalization;

namespace F1Controller.UI;

/// <summary>One stable key=value line per second for agents and logs (stdout piped or redirected).</summary>
public static class StatusLine
{
    public static string Format(Snapshot s, DateTime now)
    {
        var d = s.Diag;
        return string.Create(CultureInfo.InvariantCulture,
            $"[{now:HH:mm:ss}] status={s.Status.ToString().ToLowerInvariant()} rows={s.Rows.ToString().ToLowerInvariant()} " +
            $"warn={(s.Warning ?? "-").Replace(' ', '_')} steer={s.Steer:F2} thr={s.Throttle:F2} brk={s.Brake:F2} " +
            $"battery={(s.PadBattery?.ToString(CultureInfo.InvariantCulture) ?? "-")} pps={d.PacketsPerSecond} loss={d.LossPercent:F2}% " +
            $"jitter={d.JitterUs:F0}us submit={d.SubmitUs:F0}us rejected={d.RejectedPackets} paired={(d.PairedThisRun ? "yes" : "no")}");
    }
}
