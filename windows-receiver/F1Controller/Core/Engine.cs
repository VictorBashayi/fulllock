using System.Diagnostics;
using F1Controller.Controller;
using F1Controller.Engineer;
using F1Controller.Pad;
using F1Controller.Pad.HidHide;
using F1Controller.Security;
using F1Controller.Transport;
using F1Controller.UI;
using F1Controller.Validation;

namespace F1Controller.Core;

/// <summary>
/// Everything FullLock does, with no UI: the phone receiver, the DS4 reader (always polling),
/// telemetry, engineer and PBs, and the one virtual pad they share. A connected DS4 drives;
/// otherwise the phone does. The window and the status line only read <see cref="Snapshot"/>.
/// </summary>
public sealed class Engine : IDisposable
{
    private readonly EngineOptions _options;
    private readonly AppPaths _paths;
    private readonly Func<XInputController> _createPad;
    private readonly HidHideGuard? _guard;

    private readonly PadSettings _settings;
    private readonly PairingStore _pairing;
    private readonly Session _session;
    private readonly UdpReceiver _receiver;
    private readonly Ds4Reader _reader = new();
    private readonly PadPipeline _pipeline;
    private readonly Failsafe _failsafe = new();
    private readonly PbStore _pbStore;
    private readonly LapHistory _lapHistory;
    private readonly RaceStore _races;
    private readonly RaceKeeper _raceKeeper;
    private readonly List<IDisposable> _disposables = new();
    private readonly CancellationTokenSource _cts = new(); // never disposed: Dispose can race RunAsync linking to it

    private XInputController? _xinput;
    private TelemetryReceiver? _telemetry;
    private bool _driverMissing;
    private int _disposed;
    private Task? _readerTask;

    // Written on the reader / receive threads, read by Snapshot
    private volatile Source _lastDriver = Source.None;
    private short _padSteer;
    private byte _padThrottle, _padBrake;

    private volatile bool _networkBlocksPhone;
    private volatile string? _processWarning; // set while DS4Windows or JoyShockMapper runs
    private string? _oneOff;
    private long _oneOffAt;

    public CorrelationLogger? Correlation { get; }

    public Engine(EngineOptions options, AppPaths paths, Func<XInputController> createPad, HidHideGuard? guard)
    {
        _options = options;
        _paths = paths;
        _createPad = createPad;
        _guard = guard;

        paths.EnsureCreated();
        paths.MigrateLegacySettings();
        _settings = PadSettings.Load(paths.PadSettingsFile);
        _pipeline = new PadPipeline(new PadSteering(_settings));

        _pairing = PairingStore.LoadOrCreate(paths.PairingFile);
        if (_pairing.WasReset) RaiseOneOff("Pair code reset");
        _session = new Session(_pairing.Key);
        _session.Paired += _pairing.MarkPaired;
        _receiver = new UdpReceiver(options.Port, options.LogTransport, _session);
        _pbStore = new PbStore(paths.PbFile);
        _lapHistory = new LapHistory(paths.LapsFile, _pbStore);
        _races = new RaceStore(paths.RacesDir);
        _raceKeeper = new RaceKeeper(_races);

        if (options.Validate) Correlation = new CorrelationLogger();
    }

    /// <summary>Runs until <paramref name="ct"/> is cancelled or the Engine is disposed. Returns at once when the virtual pad can't be created.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        if (!_options.NoVigem)
        {
            try { _xinput = _createPad(); }
            catch (Exception) { _driverMissing = true; return; }
            _xinput.OnRumble += _reader.SetRumble;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _cts.Token);
        var token = linked.Token;

        _guard?.RestorePending();
        _reader.OnConnected += OnPadConnected;
        _reader.OnReport += OnPadReport;
        _receiver.OnPacketReceived += OnPhonePacket;

        WireRadio();

        if (_options.Validate || !_options.NoTelemetry)
        {
            _telemetry = new TelemetryReceiver(20777, _pbStore, _lapHistory) { Driving = () => Driving };
            if (!_options.NoTelemetry) WireTelemetry(_telemetry);
            if (_options.RecordRace && RaceRecorder.TryOpen(_paths) is { } recorder)
            {
                Track(recorder);
                _telemetry.Recorder = recorder;
            }
        }

        if (_options.RecordWarning is { } warning) Console.WriteLine(warning);

        Track(new Timer(_ => FailsafeTick(), null, TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(20)));
        Track(new Timer(_ => CheckProcesses(), null, TimeSpan.Zero, TimeSpan.FromSeconds(2)));
        Track(new Timer(_ => CheckNetwork(), null, TimeSpan.Zero, TimeSpan.FromSeconds(30)));

        _readerTask = _reader.RunAsync(token);
        var tasks = new List<Task>
        {
            _receiver.RunAsync(token),
            new DiscoveryBeacon(_options.Port).RunAsync(token),
            _readerTask,
        };
        if (_telemetry != null) tasks.Add(_telemetry.RunAsync(token));
        if (_options.RadioDemo) tasks.Add(RadioDemoAsync(token));

        try { await Task.WhenAll(tasks).ConfigureAwait(false); }
        catch (OperationCanceledException) { }
    }

    // Reader thread: a pad was opened
    internal void OnPadConnected(string hidPath)
    {
        if (Volatile.Read(ref _disposed) == 1) return; // shutting down: Restore has run or is about to
        _guard?.EnsureHidden(HidHidePaths.ToInstancePath(hidPath));
        _pipeline.OnConnected();
    }

    internal void Track(IDisposable d)
    {
        lock (_disposables) _disposables.Add(d);
    }

    public Snapshot Snapshot
    {
        get
        {
            long now = Stopwatch.GetTimestamp();
            bool padConnected = _reader.IsConnected;
            var pkt = _receiver.LastPacket;
            bool padDrives = padConnected;
            var inputs = new SnapshotInputs(
                DriverMissing: _driverMissing,
                PadConnected: padConnected,
                PadStale: PadMode.IsStale(_reader.LastReportTicks, now),
                PadCalibrating: _pipeline.IsCalibrating,
                PadBattery: _reader.Battery,
                PhoneReceiving: _receiver.IsReceiving,
                PhoneSeen: _receiver.RemoteAddress != null,
                PairedBefore: _pairing.PairedBefore || _session.HasPaired,
                LastDriver: _lastDriver,
                Steer: padDrives ? _padSteer : pkt.Steer,
                Throttle: padDrives ? _padThrottle : pkt.Throttle,
                Brake: padDrives ? _padBrake : pkt.Brake,
                LastingWarning: _processWarning
                    ?? (_guard == null && !_options.NoVigem && padConnected ? "Install HidHide" : null),
                OneOffWarning: _oneOff,
                OneOffAge: _oneOff == null ? TimeSpan.MaxValue : Stopwatch.GetElapsedTime(Interlocked.Read(ref _oneOffAt)),
                NetworkBlocksPhone: _networkBlocksPhone);

            bool receiving = _receiver.IsReceiving;
            var diag = new Diagnostics(
                receiving ? _receiver.PacketsPerSecond : 0, _receiver.PacketLossPercent, _receiver.JitterUs,
                _xinput?.SubmitLatencyUs ?? 0, _receiver.RejectedPackets, _session.HasPaired);
            lock (_settings) return Snapshot.From(inputs, _settings, _pairing.Code, diag);
        }
    }

    // A connected DS4 always drives; see OnPhonePacket
    private DrivenWith Driving => DrivenBy(_reader.IsConnected, _receiver.IsReceiving, _processWarning != null);

    /// <summary>A pad steering through DS4Windows instead of FullLock is still a gamepad.</summary>
    internal static DrivenWith DrivenBy(bool pad, bool phone, bool padMapper) =>
        pad ? DrivenWith.Gamepad : phone ? DrivenWith.Phone : padMapper ? DrivenWith.Gamepad : DrivenWith.Unknown;

    public RaceStore Races => _races;
    public LapHistory TimeTrialLaps => _lapHistory;

    /// <summary>Whether race data is coming from the game.</summary>
    public GameLink Game
    {
        get
        {
            if (_telemetry is not { } t) return new GameLink(_options.NoTelemetry ? GameStatus.Off : GameStatus.NotSeen, 0);
            if (t.PortBusy) return new GameLink(GameStatus.PortBusy, 0);
            long at = t.LastPacketAt;
            if (at == 0) return new GameLink(GameStatus.NotSeen, 0);
            return new GameLink(Stopwatch.GetElapsedTime(at) < GameSilence ? GameStatus.Sending : GameStatus.Quiet, t.PacketFormat);
        }
    }
    private static readonly TimeSpan GameSilence = TimeSpan.FromSeconds(3);

    public void NudgeLock(int steps) => Nudge(s => s.NudgeLock(steps));
    public void NudgeDeadzone(int steps) => Nudge(s => s.NudgeDeadzone(steps));
    public void NudgeCurve(int steps) => Nudge(s => s.NudgeCurve(steps));

    private void Nudge(Action<PadSettings> change)
    {
        bool saved;
        lock (_settings)
        {
            change(_settings);
            saved = _settings.TrySave(_paths.PadSettingsFile, out _);
        }
        if (!saved) RaiseOneOff("Settings not saved");
    }

    private void RaiseOneOff(string text)
    {
        Interlocked.Exchange(ref _oneOffAt, Stopwatch.GetTimestamp());
        _oneOff = text;
    }

    // Reader thread
    private void OnPadReport(Ds4Report r)
    {
        short steer = _pipeline.Process(r, Stopwatch.GetTimestamp());
        _padSteer = steer;
        _padThrottle = r.R2;
        _padBrake = r.L2;
        _lastDriver = Source.Pad;
        _xinput?.SubmitPad(steer,
            PadMode.StickAxis(r.LY, invert: true), PadMode.StickAxis(r.RX, invert: false), PadMode.StickAxis(r.RY, invert: true),
            r.L2, r.R2, r.Buttons);
    }

    // Receive thread
    private void OnPhonePacket(ControlPacket packet, long receiveTicks)
    {
        if (!Failsafe.PhoneMayDrive(_reader.IsConnected)) return;
        _lastDriver = Source.Phone;
        _xinput?.Submit(packet, receiveTicks);

        if (Correlation != null && _telemetry?.HasData == true)
            Correlation.Record(packet.Steer, _telemetry.GameSteer, packet.Throttle, _telemetry.GameThrottle, packet.Brake, _telemetry.GameBrake);
    }

    private void FailsafeTick()
    {
        bool padConnected = _reader.IsConnected;
        if (_failsafe.Tick(padConnected, PadMode.IsStale(_reader.LastReportTicks, Stopwatch.GetTimestamp()), _receiver.IsReceiving))
        {
            _xinput?.SubmitNeutral();
            _padSteer = 0; _padThrottle = 0; _padBrake = 0;
        }
    }

    // Only while nothing steers: reading the firewall rules takes a while, and a phone that gets through isn't blocked
    private void CheckNetwork() => _networkBlocksPhone = !_reader.IsConnected && !_receiver.IsReceiving && PublicNetwork.BlocksPhone();

    private void CheckProcesses()
    {
        foreach (var name in new[] { "DS4Windows", "JoyShockMapper" })
            if (Process.GetProcessesByName(name).Length > 0) { _processWarning = "Close " + name; return; }
        _processWarning = null;
    }

    internal UdpReceiver Receiver => _receiver; // test seam

    // Exists with telemetry off too: a radio question must still be answered ("no race data")
    internal void WireRadio()
    {
        // One sender for everything: the phone drops repeated call IDs
        var radio = _radio = new RadioSender(_receiver);
        // Every call (and any engineer error) also goes to a log file for reviewing the race
        var callLogWriter = new StreamWriter(_paths.LogFile("engineer_log", "txt"), append: false);
        var callLog = _callLog = new CallLog(callLogWriter);
        // Answers skip the dispatcher: the driver asked, so no spacing, cooldown or pit-lane filter
        var desk = _desk = new QuestionDesk(call => { radio.Send(call); callLog.Write(call); _raceKeeper.OnAnswer(call.Text); }, callLog.WriteError);
        Track(desk);            // before the log: disposed in this order, so no reply finds it closed
        Track(callLogWriter);
        _receiver.OnQuestion += desk.Ask;
        _receiver.OnHeard += _raceKeeper.OnHeard; // only stores the words, so the answer finds them
        // Off the receive thread: writing the file must never hold up the controls
        _receiver.OnHeard += text => ThreadPool.QueueUserWorkItem(_ =>
        {
            try { callLog.WriteNote($"heard  {text}"); }
            catch (Exception) { /* the log is closed at shutdown */ }
        });
    }

    internal void WireTelemetry(TelemetryReceiver telemetry)
    {
        var radio = _radio!;
        var callLog = _callLog!;
        var engineer = new EngineerService(new EngineerThresholds(),
            call => { radio.Send(call); callLog.Write(call); },
            callLog.WriteError,
            level: () => _receiver.EngineerLevel,
            log: callLog.WriteNote);
        telemetry.OnSnapshot += _raceKeeper.OnSnapshot; // first: a question is answered on a lap it knows
        telemetry.OnSnapshot += engineer.OnSnapshot;
        telemetry.OnSnapshot += _desk!.OnSnapshot;

        // Called on the telemetry thread only, so one buffer each is enough
        var stateBuf = new byte[ControlPacket.GameStateSize];
        telemetry.OnStateChanged += state =>
        {
            ControlPacket.WriteGameState(stateBuf, state);
            _receiver.SendToPhone(stateBuf);
        };
        var raceBuf = new byte[ControlPacket.RaceStateSize];
        telemetry.OnRaceStateChanged += race =>
        {
            ControlPacket.WriteRaceState(raceBuf, race);
            _receiver.SendToPhone(raceBuf);
        };

        // Time Trial PB list for the phone's PB page: right after a new PB, and every 2 s
        // because UDP can drop one. SendToPhone does nothing while no phone is connected.
        void SendPbs() => _receiver.SendToPhone(ControlPacket.WritePbList(_pbStore.List(PbStore.TimeTrialSession)));
        _pbStore.Changed += SendPbs;
        // Lap lists work the same way: one packet per track, the changed track right after a lap.
        void SendLapLists()
        {
            foreach (var t in _lapHistory.All())
                _receiver.SendToPhone(ControlPacket.WriteLapList(t));
        }
        _lapHistory.Changed += id => _receiver.SendToPhone(ControlPacket.WriteLapList(_lapHistory.Get(id)));
        Track(new Timer(_ => { SendPbs(); SendLapLists(); }, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2)));
    }

    private RadioSender? _radio;
    private CallLog? _callLog;
    private QuestionDesk? _desk;

    /// <summary>Once the phone connects, sends one sample call of each priority, 5 s apart.</summary>
    private async Task RadioDemoAsync(CancellationToken ct)
    {
        var radio = _radio!;
        var calls = new[]
        {
            new RadioCall("demo-chatter", "Purple sector.", RadioPriority.Chatter, RadioCategory.Lap),
            new RadioCall("demo-info", "DRS enabled.", RadioPriority.Info, RadioCategory.Other),
            new RadioCall("demo-important", "Front left is overheating, manage it.", RadioPriority.Important, RadioCategory.Tyres),
            new RadioCall("demo-critical", "Safety car deployed.", RadioPriority.Critical, RadioCategory.Flags),
        };
        try
        {
            while (!_receiver.IsReceiving) await Task.Delay(500, ct);
            foreach (var call in calls)
            {
                await Task.Delay(5000, ct);
                radio.Send(call);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Release the virtual pad, un-hide the DS4, close everything. Safe to call more than once.</summary>
    public void Dispose()
    {
        // Called from the UI thread, logoff and the crash handler: only the first call runs
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        try
        {
            _cts.Cancel();
            // A pad opened right now would hide itself after Restore; let the reader thread finish first
            try { _readerTask?.Wait(TimeSpan.FromSeconds(1)); } catch (AggregateException) { }
            IDisposable[] tracked;
            lock (_disposables) tracked = _disposables.ToArray();
            foreach (var d in tracked) Quietly(d.Dispose); // timers first, so nothing re-submits
            Quietly(() => _xinput?.SubmitNeutral());
        }
        finally
        {
            // The one step that must happen: never leave the real DS4 hidden from other apps
            Quietly(() => _guard?.Restore());
            Quietly(() => _xinput?.Dispose());
            Quietly(() => Correlation?.Dispose());
            Quietly(() => _telemetry?.Dispose());
            Quietly(_receiver.Dispose);
            Quietly(_races.Flush);
        }
    }

    private static void Quietly(Action a)
    {
        try { a(); } catch (Exception) { /* shutting down: the rest must still run */ }
    }
}
