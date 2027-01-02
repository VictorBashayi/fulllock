using F1Controller.Pad;
using F1Controller.UI;

namespace F1Controller.Tests;

public class SnapshotTests
{
    static readonly Diagnostics Diag = new(0, 0, 0, 0, 0, false);

    static SnapshotInputs In() => new(
        DriverMissing: false,
        PadConnected: false, PadStale: false, PadCalibrating: false, PadBattery: 0,
        PhoneReceiving: false, PhoneSeen: false,
        PairedBefore: true, LastDriver: Source.None,
        Steer: 0, Throttle: 0, Brake: 0,
        LastingWarning: null, OneOffWarning: null, OneOffAge: TimeSpan.Zero);

    static Snapshot From(SnapshotInputs i, PadSettings? s = null) => Snapshot.From(i, s ?? new PadSettings(), "K7QM2XPA9D", Diag);

    [Fact]
    public void DriverMissing_BeatsEverything() =>
        Assert.Equal(Status.DriverMissing, From(In() with { DriverMissing = true, PadConnected = true }).Status);

    [Fact]
    public void PadCalibrating_ShowsCalibrating_WithPadRows()
    {
        var s = From(In() with { PadConnected = true, PadCalibrating = true });
        Assert.Equal(Status.Calibrating, s.Status);
        Assert.Equal(Source.Pad, s.Rows);
    }

    [Fact]
    public void PadConnected_Driving()
    {
        var s = From(In() with { PadConnected = true, PadBattery = 80, Steer = 16384, Throttle = 255 });
        Assert.Equal(Status.Pad, s.Status);
        Assert.Equal(Source.Pad, s.Rows);
        Assert.Equal((byte)80, s.PadBattery);
        Assert.Equal(0.5, s.Steer, 0.001);
        Assert.Equal(1.0, s.Throttle, 0.0001);
    }

    [Fact]
    public void PadStale_SignalLost_KeepsPadRows()
    {
        var s = From(In() with { PadConnected = true, PadStale = true, Steer = 16384, Throttle = 200, Brake = 100 });
        Assert.Equal(Status.SignalLost, s.Status);
        Assert.Equal(Source.Pad, s.Rows);
        Assert.Equal(0, s.Steer);
        Assert.Equal(0, s.Throttle);
        Assert.Equal(0, s.Brake);
    }

    [Fact]
    public void PadConnected_NeverPaired_SkipsQr() =>
        Assert.Equal(Status.Pad, From(In() with { PairedBefore = false, PadConnected = true }).Status);

    [Fact]
    public void PhoneReceiving_Phone()
    {
        var s = From(In() with { PhoneReceiving = true, PhoneSeen = true, LastDriver = Source.Phone });
        Assert.Equal(Status.Phone, s.Status);
        Assert.Equal(Source.Phone, s.Rows);
        Assert.Null(s.PadBattery);
    }

    [Fact]
    public void PhoneDropped_SignalLost()
    {
        var s = From(In() with { PhoneSeen = true, LastDriver = Source.Phone });
        Assert.Equal(Status.SignalLost, s.Status);
        Assert.Equal(Source.Phone, s.Rows);
    }

    [Fact]
    public void PadUnplugged_AfterPadDrove_NotSignalLost() =>
        Assert.Equal(Status.Waiting, From(In() with { PhoneSeen = true, LastDriver = Source.Pad }).Status);

    [Fact]
    public void NeverPaired_NothingDriving_Pairing() =>
        Assert.Equal(Status.Pairing, From(In() with { PairedBefore = false }).Status);

    [Fact]
    public void Paired_NothingDriving_Waiting()
    {
        var s = From(In());
        Assert.Equal(Status.Waiting, s.Status);
        Assert.Equal(Source.Phone, s.Rows);
    }

    [Fact]
    public void Warning_InRightSlot_WhenDriving()
    {
        var s = From(In() with { PadConnected = true, LastingWarning = "Close DS4Windows" });
        Assert.Equal(Status.Pad, s.Status);
        Assert.Equal("Close DS4Windows", s.Warning);
    }

    [Fact]
    public void Calibrating_And_SignalLost_HoldWarningBack()
    {
        Assert.Null(From(In() with { PadConnected = true, PadCalibrating = true, LastingWarning = "Install HidHide" }).Warning);
        Assert.Null(From(In() with { PadConnected = true, PadStale = true, LastingWarning = "Install HidHide" }).Warning);
    }

    [Fact]
    public void OneOff_BeatsLasting_ForItsTenSeconds()
    {
        // Tuning needs a DS4, which is exactly when "Install HidHide" can show for the whole session
        var both = In() with { PadConnected = true, LastingWarning = "Install HidHide", OneOffWarning = "Settings not saved" };
        Assert.Equal("Settings not saved", From(both with { OneOffAge = TimeSpan.FromSeconds(2) }).Warning);
        Assert.Equal("Install HidHide", From(both with { OneOffAge = TimeSpan.FromSeconds(10) }).Warning);
    }

    [Fact]
    public void OneOff_ClearsAfter10s()
    {
        Assert.Equal("Settings not saved",
            From(In() with { OneOffWarning = "Settings not saved", OneOffAge = TimeSpan.FromSeconds(9.9) }).Warning);
        Assert.Null(From(In() with { OneOffWarning = "Settings not saved", OneOffAge = TimeSpan.FromSeconds(10) }).Warning);
    }

    [Fact]
    public void PadSettingsAndPairCode_CopiedThrough()
    {
        var settings = new PadSettings { LockDeg = 35, DeadzoneDeg = 1.5f, Curve = 0.2f };
        var s = From(In() with { PadConnected = true }, settings);
        Assert.Equal(35f, s.LockDeg);
        Assert.Equal(1.5f, s.DeadzoneDeg);
        Assert.Equal(0.2f, s.Curve);
        Assert.Equal("K7QM2XPA9D", s.PairCode);
    }

    [Theory]
    [InlineData(false, false, true)]   // waiting
    [InlineData(true, false, false)]   // the phone got through
    [InlineData(false, true, false)]   // a pad needs no network
    public void BlockedPhoneOnlyMattersWhileNothingSteers(bool phone, bool pad, bool blocked) =>
        Assert.Equal(blocked, From(In() with { NetworkBlocksPhone = true, PhoneReceiving = phone, PadConnected = pad }).PhoneBlocked);

    [Fact]
    public void BlockedPhoneSaysWhatToDoEvenAfterALostSignal()
    {
        foreach (var i in new[] { In(), In() with { PairedBefore = false }, In() with { PhoneSeen = true, LastDriver = Source.Phone } })
        {
            var text = StatusText.For(From(i with { NetworkBlocksPhone = true }), new(GameStatus.NotSeen, 0));
            Assert.Equal("Windows is blocking your phone", text.Title);
            Assert.Equal(new Check(CheckState.Problem, "Phone", "Blocked"), text.Controller);
        }
    }
}
