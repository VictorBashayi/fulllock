using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using F1Controller.Controller;
using F1Controller.Core;
using F1Controller.Pad.HidHide;
using F1Controller.Security;
using F1Controller.Transport;
using F1Controller.Validation;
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

    /// <summary>
    /// Pairs like the phone does (engineer calls Off), asks for the position, and keeps the link alive until the
    /// answer arrives. Only the engine's receiver and radio run: no beacon, pad reader or game port.
    /// </summary>
    private async Task<string> AskPosition(bool telemetry)
    {
        var engine = new Engine(new EngineOptions(Port: 0, NoVigem: true), Paths, Throws, guard: null);
        using var cts = new CancellationTokenSource();
        using var game = new TelemetryReceiver(0);
        using var phone = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        Task? run = null;
        try
        {
            engine.WireRadio();
            if (telemetry) engine.WireTelemetry(game);
            run = engine.Receiver.RunAsync(cts.Token);
            for (int i = 0; i < 200 && engine.Receiver.BoundPort == 0; i++) await Task.Delay(10);
            var pc = new IPEndPoint(IPAddress.Loopback, engine.Receiver.BoundPort);

            var key = PairingStore.LoadOrCreate(Paths.PairingFile).Key;
            byte[] nonce = [1, 2, 3, 4, 5, 6, 7, 8], context = [];
            uint ctr = 0, seq = 0;
            Task Send(byte[] payload)
            {
                var d = new byte[payload.Length + PacketAuth.TrailerSize];
                PacketAuth.Seal(key, PacketAuth.DirPhoneToPc, payload.Length == Session.PingPayloadSize ? [] : context,
                    payload, ++ctr, d);
                return phone.SendAsync(d, pc).AsTask();
            }

            var ping = new byte[Session.PingPayloadSize];
            BinaryPrimitives.WriteUInt32LittleEndian(ping, ControlPacket.PingMarker);
            nonce.CopyTo(ping, 17);   // byte 16, the engineer level, stays 0 = Off
            await Send(ping);
            var pong = (await phone.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5))).Buffer;
            context = [.. pong.AsSpan(16, 8), .. nonce];

            async Task Control()
            {
                var p = new byte[ControlPacket.Size];
                BinaryPrimitives.WriteUInt32LittleEndian(p, ++seq);
                await Send(p);
            }
            await Control();
            await Send(Convert.FromHexString("FAFFFFFF07000300"));   // question 7, Position

            var receive = phone.ReceiveAsync();
            for (int i = 0; i < 250; i++)
            {
                await Control();
                if (telemetry) game.HandleSafely(LapData());
                if (await Task.WhenAny(receive, Task.Delay(20)) != receive) continue;
                var d = (await receive).Buffer;
                receive = phone.ReceiveAsync();
                if (!PacketAuth.TryOpen(key, PacketAuth.DirPcToPhone, context, d, out int n, out _)) continue;
                if (BinaryPrimitives.ReadUInt32LittleEndian(d) != ControlPacket.RadioMarker) continue;
                return System.Text.Encoding.UTF8.GetString(d.AsSpan(ControlPacket.RadioHeaderSize, n - ControlPacket.RadioHeaderSize));
            }
            return "no reply";
        }
        finally
        {
            cts.Cancel();
            if (run != null) await Task.WhenAny(run, Task.Delay(2000));
            engine.Dispose();
        }
    }

    /// <summary>F1 2021 Lap Data: the player is first.</summary>
    private static byte[] LapData()
    {
        var buf = new byte[24 + 22 * 43];
        buf[0] = 0xE5; buf[1] = 0x07;   // 2021
        buf[5] = 2;                     // lap data
        buf[24 + 24] = 1;               // position
        buf[24 + 25] = 1;               // lap
        buf[24 + 36] = 2;               // active
        return buf;
    }

    private string EngineerLog() => File.ReadAllText(Assert.Single(
        Directory.GetFiles(_dir, "engineer_log_*.txt", SearchOption.AllDirectories)));

    [Fact]
    public async Task Question_WithNoTelemetry_SaysNoData()
    {
        Assert.Equal("No race data right now.", await AskPosition(telemetry: false));
        Assert.Contains("answer  No race data right now.", EngineerLog());
    }

    [Fact]
    public async Task Question_IsAnsweredFromTheNextSnapshot()
    {
        Assert.Equal("P1.", await AskPosition(telemetry: true));
        Assert.Contains("answer  P1.", EngineerLog());
    }
}
