using System.Diagnostics;
using F1Controller.Core;
using F1Controller.Pad;

namespace F1Controller.Tests;

public class PadPipelineTests
{
    static readonly long F = Stopwatch.Frequency;
    static long Ms(double ms) => (long)(ms * F / 1000.0);

    // Flat = gravity along Y; banked puts some of it on X
    static Ds4Report Flat(short gyroX = 0) => new(128, 128, 128, 128, 0, 0, 0, 0, gyroX, 0, 0, 0, 8192, 0, 80);
    static Ds4Report Banked(short gyroX = 0) => new(128, 128, 128, 128, 0, 0, 0, 0, gyroX, 0, 0, 4096, 7094, 0, 80);

    static PadPipeline New() => new(new PadSteering(new PadSettings { LockDeg = 45, DeadzoneDeg = 1 }));

    /// Feeds flat reports every 4 ms from t0 for durationMs; returns the time after the last one.
    static long FeedFlat(PadPipeline p, long t0, double durationMs, short gyroX = 0)
    {
        long t = t0;
        for (; t < t0 + Ms(durationMs); t += Ms(4)) p.Process(Flat(gyroX), t);
        return t;
    }

    [Fact]
    public void CalibratesForOneSecond_ThenSteers()
    {
        var p = New();
        long t = Ms(1);
        Assert.Equal(0, p.Process(Banked(), t));
        Assert.True(p.IsCalibrating);
        t = FeedFlat(p, t + Ms(4), 1000);
        p.Process(Flat(), t); // first report past the window finishes the bias
        Assert.False(p.IsCalibrating);
        short steer = 0;
        for (int i = 0; i < 200; i++) steer = p.Process(Banked(), t += Ms(4));
        Assert.NotEqual(0, steer); // sign depends on the pad axis convention; banked must steer
    }

    [Fact]
    public void OnConnected_RestartsCalibration()
    {
        var p = New();
        long t = FeedFlat(p, Ms(1), 1100);
        Assert.False(p.IsCalibrating);
        p.OnConnected();
        Assert.Equal(0, p.Process(Banked(), t + Ms(4)));
        Assert.True(p.IsCalibrating);
    }

    [Fact]
    public void OnConnected_RecalibratesFromScratch()
    {
        // First pad session with a big gyro bias, then a reconnect with no bias:
        // steering must match a pipeline that only ever saw the second session
        var p = New();
        long t = FeedFlat(p, Ms(1), 1100, gyroX: 30000);
        p.OnConnected();
        long t2 = FeedFlat(p, t + Ms(4), 1100);

        var fresh = New();
        long f2 = FeedFlat(fresh, t + Ms(4), 1100);
        Assert.Equal(t2, f2);

        short a = 0, b = 0;
        for (int i = 0; i < 100; i++) { t2 += Ms(4); a = p.Process(Banked(), t2); b = fresh.Process(Banked(), t2); }
        Assert.Equal(b, a);
    }

    [Fact]
    public void ReportAfterDropout_ResetsFilter()
    {
        // A pad held banked, then a 100 ms gap, then flat: the filter must restart from the flat
        // report's gravity, so the first report after the gap steers like a fresh filter would
        var p = New();
        long t = FeedFlat(p, Ms(1), 1100);
        for (int i = 0; i < 200; i++) p.Process(Banked(), t += Ms(4));
        short afterGap = p.Process(Flat(), t + Ms(100));
        Assert.Equal(0, afterGap);
    }
}
