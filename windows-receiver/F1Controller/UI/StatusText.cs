namespace F1Controller.UI;

public enum CheckState { Ok, Wait, Problem }
public readonly record struct Check(CheckState State, string Name, string Detail);

/// <summary>What Home and the tray panel say about the current state, in plain words.</summary>
public sealed record StatusText(string Title, string Detail, Check Controller, Check Game, Check Driver, string? Warning)
{
    public const string PublicNetworkHelp = "This Wi-Fi is set to Public. If it's yours, open its properties in Windows and choose Private.";

    /// <summary>Nothing came from the game yet, so its settings may be why.</summary>
    public bool ShowGameHelp { get; private init; }

    public static StatusText For(Snapshot s, GameLink game)
    {
        string gameName = GameName(game.Format);
        string drives = game.Status == GameStatus.Sending ? $" {gameName}" : "";
        (string title, string detail) = s.Status switch
        {
            _ when s.PhoneBlocked => ("Windows is blocking your phone", PublicNetworkHelp),
            Status.DriverMissing => ("Install ViGEmBus", "FullLock needs it to steer the game. Restart FullLock afterwards."),
            Status.Calibrating => ("Hold still", "Keep the DualShock 4 flat for a second"),
            Status.Pad => ("Ready to race", "Your DualShock 4 is steering" + drives),
            Status.Phone => ("Ready to race", "Your phone is steering" + drives),
            Status.SignalLost => ("Signal lost", "The steering stays centred until it's back"),
            Status.Pairing => ("Pair your phone", "Scan the pair code with the FullLock app, or connect a DualShock 4"),
            _ => ("Waiting for your phone", "Open FullLock on it and tap Connect, or connect a DualShock 4"),
        };

        string device = s.Rows == Source.Pad ? "DualShock 4" : "Phone";
        var controller = s.Status switch
        {
            _ when s.PhoneBlocked => new Check(CheckState.Problem, device, "Blocked"),
            Status.Pad => new Check(CheckState.Ok, device, s.PadBattery is byte b ? $"Connected, {b}% battery" : "Connected"),
            Status.Phone => new Check(CheckState.Ok, device, "Connected"),
            Status.Calibrating => new Check(CheckState.Wait, device, "Calibrating"),
            Status.SignalLost => new Check(CheckState.Problem, device, "Signal lost"),
            Status.Pairing => new Check(CheckState.Wait, device, "Not paired yet"),
            _ => new Check(CheckState.Wait, device, "Not connected"),
        };

        var link = game.Status switch
        {
            GameStatus.Off => new Check(CheckState.Wait, gameName, "Race data is turned off"),
            GameStatus.PortBusy => new Check(CheckState.Problem, gameName, "Another app is using port 20777"),
            GameStatus.NotSeen => new Check(CheckState.Wait, gameName, "No race data yet"),
            GameStatus.Quiet => new Check(CheckState.Wait, gameName, "Not on track"),
            _ when game.Format != 2021 => new Check(CheckState.Ok, gameName, "Connected, without laps or engineer"),
            _ => new Check(CheckState.Ok, gameName, "Sending race data"),
        };

        var driver = s.Status == Status.DriverMissing
            ? new Check(CheckState.Problem, "ViGEmBus", "Not installed")
            : new Check(CheckState.Ok, "ViGEmBus", "Installed");

        return new StatusText(title, detail, controller, link, driver, s.Warning) { ShowGameHelp = game.Status == GameStatus.NotSeen };
    }

    private static string GameName(int format) => format switch { 0 => "F1 game", 2021 => "F1 2021", _ => $"F1 {format % 100}" };
}
