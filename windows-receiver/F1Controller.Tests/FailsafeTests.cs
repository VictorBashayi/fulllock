using F1Controller.Core;

namespace F1Controller.Tests;

public class FailsafeTests
{
    [Fact]
    public void PhoneMayDrive_OnlyWhenPadDisconnected()
    {
        Assert.True(Failsafe.PhoneMayDrive(padConnected: false));
        Assert.False(Failsafe.PhoneMayDrive(padConnected: true));
    }

    [Fact]
    public void PadGoesStale_ReleasesOnce()
    {
        var f = new Failsafe();
        Assert.False(f.Tick(padConnected: true, padStale: false, phoneReceiving: false));
        Assert.True(f.Tick(true, true, false));
        Assert.False(f.Tick(true, true, false));
    }

    [Fact]
    public void PadStale_PhoneReceiving_StillReleases_AndPhoneCantDrive()
    {
        var f = new Failsafe();
        f.Tick(true, false, true);
        Assert.True(f.Tick(true, true, true));
        Assert.False(Failsafe.PhoneMayDrive(true));
    }

    [Fact]
    public void PhoneStops_ReleasesOnce()
    {
        var f = new Failsafe();
        Assert.False(f.Tick(false, false, true));
        Assert.True(f.Tick(false, false, false));
        Assert.False(f.Tick(false, false, false));
    }

    [Fact]
    public void SourceResumes_ArmsAgain()
    {
        var f = new Failsafe();
        f.Tick(false, false, true);
        Assert.True(f.Tick(false, false, false));
        Assert.False(f.Tick(false, false, true));
        Assert.True(f.Tick(false, false, false));
    }

    [Fact]
    public void NothingEverDrove_NoRelease()
    {
        var f = new Failsafe();
        Assert.False(f.Tick(false, false, false));
    }
}
