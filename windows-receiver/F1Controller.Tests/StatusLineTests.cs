using F1Controller.UI;

namespace F1Controller.Tests;

public class StatusLineTests
{
    static Snapshot Phone(string? warning = null) => new(
        Status.Phone, Source.Phone, warning,
        Steer: 0.5, Throttle: 1.0, Brake: 0,
        PadBattery: null, LockDeg: 45, DeadzoneDeg: 1, Curve: 0,
        PairCode: "K7QM2XPA9D",
        Diag: new Diagnostics(PacketsPerSecond: 250, LossPercent: 0, JitterUs: 120, SubmitUs: 80, RejectedPackets: 0, PairedThisRun: true));

    [Fact]
    public void Format_IsStableKeyValue() =>
        Assert.Equal(
            "[12:00:05] status=phone rows=phone warn=- steer=0.50 thr=1.00 brk=0.00 battery=- pps=250 loss=0.00% jitter=120us submit=80us rejected=0 paired=yes",
            StatusLine.Format(Phone(), new DateTime(2026, 11, 21, 12, 0, 5)));

    [Fact]
    public void Format_WarningSpacesBecomeUnderscores() =>
        Assert.Contains(" warn=Close_DS4Windows ", StatusLine.Format(Phone("Close DS4Windows"), DateTime.Now));

    [Fact]
    public void Format_PadBattery()
    {
        var s = Phone() with { Status = Status.Pad, Rows = Source.Pad, PadBattery = 80 };
        Assert.Contains(" status=pad rows=pad ", StatusLine.Format(s, DateTime.Now));
        Assert.Contains(" battery=80 ", StatusLine.Format(s, DateTime.Now));
    }
}
