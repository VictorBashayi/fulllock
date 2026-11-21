using System.Net.Sockets;
using F1Controller.Controller;
using F1Controller.Core;
using F1Controller.Pad.HidHide;
using F1Controller.UI;

namespace F1Controller.Tests;

public sealed class EngineTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "fulllock-engine-" + Guid.NewGuid().ToString("N"));
    private AppPaths Paths => new(Path.Combine(_dir, "roaming"), Path.Combine(_dir, "local"), Path.Combine(_dir, "exe"));

    public void Dispose()
    {
        foreach (var f in Directory.Exists(_dir) ? Directory.GetFiles(_dir, "*", SearchOption.AllDirectories) : [])
            File.SetAttributes(f, FileAttributes.Normal);
        try { Directory.Delete(_dir, true); } catch { }
    }

    static int FreeUdpPort()
    {
        using var probe = new UdpClient(0);
        return ((System.Net.IPEndPoint)probe.Client.LocalEndPoint!).Port;
    }

    static XInputController Throws() => throw new InvalidOperationException("ViGEmBus not installed");

    [Fact]
    public async Task Start_PadFactoryThrows_DriverMissing()
    {
        int port = FreeUdpPort();
        using var engine = new Engine(new EngineOptions(Port: port), Paths, Throws, guard: null);
        await engine.RunAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(Status.DriverMissing, engine.Snapshot.Status);
        using var stillFree = new UdpClient(port); // nothing bound the phone port
    }

    [Fact]
    public void Dispose_RestoresHidHide()
    {
        const string pad = @"HID\VID_054C&PID_09CC&MI_03\7&18EAC8C&0&0000";
        var hh = new FakeHidHide();
        Directory.CreateDirectory(Path.Combine(_dir, "local"));
        var guard = new HidHideGuard(hh, @"C:\FullLock\FullLock.exe", Paths.HidHideStateFile, _ => { });
        guard.EnsureHidden(pad);
        Assert.Contains(pad, hh.Hidden);

        var engine = new Engine(new EngineOptions(NoVigem: true), Paths, Throws, guard);
        engine.Dispose();
        Assert.DoesNotContain(pad, hh.Hidden);
    }

    private const string Pad = @"HID\VID_054C&PID_09CC&MI_03\7&18EAC8C&0&0000";

    private (FakeHidHide hh, HidHideGuard guard) NewGuard()
    {
        var hh = new FakeHidHide();
        Directory.CreateDirectory(Path.Combine(_dir, "local"));
        return (hh, new HidHideGuard(hh, @"C:\FullLock\FullLock.exe", Paths.HidHideStateFile, _ => { }));
    }

    [Fact]
    public void PadConnectedDuringDispose_DoesNotRehide()
    {
        var (hh, guard) = NewGuard();
        var engine = new Engine(new EngineOptions(NoVigem: true), Paths, Throws, guard);
        engine.Dispose();
        engine.OnPadConnected(@"\\?\hid#vid_054c&pid_09cc&mi_03#7&18eac8c&0&0000#{4d1e55b2-f16f-11cf-88cb-001111000030}");
        Assert.Empty(hh.Hidden);
    }

    [Fact]
    public void Dispose_DisposableThrows_StillRestores()
    {
        var (hh, guard) = NewGuard();
        guard.EnsureHidden(Pad);
        var engine = new Engine(new EngineOptions(NoVigem: true), Paths, Throws, guard);
        engine.Track(new Throwing());
        engine.Dispose();
        Assert.DoesNotContain(Pad, hh.Hidden);
    }

    private sealed class Throwing : IDisposable
    {
        public void Dispose() => throw new IOException("disk full");
    }

    [Fact]
    public void Dispose_Twice_IsSafe()
    {
        var engine = new Engine(new EngineOptions(NoVigem: true), Paths, Throws, guard: null);
        engine.Dispose();
        engine.Dispose();
    }

    [Fact]
    public void Nudge_SaveFails_RaisesOneOffWarning()
    {
        var paths = Paths;
        paths.EnsureCreated();
        File.WriteAllText(paths.PadSettingsFile, "{\"LockDeg\": 30}");
        File.SetAttributes(paths.PadSettingsFile, FileAttributes.ReadOnly);

        using var engine = new Engine(new EngineOptions(NoVigem: true), paths, Throws, guard: null);
        float before = engine.Snapshot.LockDeg;
        engine.NudgeLock(1);
        Assert.Equal(before + 1, engine.Snapshot.LockDeg);
        Assert.Equal("Settings not saved", engine.Snapshot.Warning);
    }
}
