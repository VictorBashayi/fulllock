using System;
using System.Diagnostics;
using F1Controller.Pad.HidHide;

namespace F1Controller.Pad;

/// <summary>Helpers for driving the virtual Xbox pad from a DualShock 4 held flat and banked to steer.</summary>
public static class PadMode
{
    // Spec: neutral within 100 ms. The 20 ms timer really ticks every ~31 ms, so 60 ms + one late tick fits.
    private const double ReportTimeoutMs = 60;

    /// <summary>True when no report has arrived (or none for longer than the timeout).</summary>
    public static bool IsStale(long lastReportTicks, long nowTicks) =>
        lastReportTicks == 0 || (nowTicks - lastReportTicks) * 1000.0 / Stopwatch.Frequency > ReportTimeoutMs;

    /// <summary>DS4 stick byte (0..255, centre 128) → XInput axis. DS4 Y is 0 at the top, XInput Y is positive up.</summary>
    public static short StickAxis(byte raw, bool invert)
    {
        int v = (raw - 128) * 258;
        if (invert) v = -v;
        return (short)Math.Clamp(v, short.MinValue, short.MaxValue);
    }

    /// <summary>The HidHide guard for this exe, or null (with a hint logged) when HidHide isn't installed.</summary>
    public static HidHideGuard? CreateHidHideGuard(AppPaths paths, Action<string> log)
    {
        var cli = HidHideCli.Locate();
        if (cli == null)
        {
            log("[HidHide] Not installed — games may see your DS4 twice. Get it: " + Drivers.HidHideUrl);
            return null;
        }
        return new HidHideGuard(cli, Environment.ProcessPath!, paths.HidHideStateFile, log);
    }
}
