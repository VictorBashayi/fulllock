using F1Controller.Core;

namespace F1Controller.UI;

public enum Command { Run, Help, NewCode, HidHideCleanup, Error }

/// <summary>What the arguments ask for. Parsing happens before any output, so the caller knows whether to attach a console.</summary>
public sealed record CommandLine(Command Command, EngineOptions Options, string? Error = null)
{
    public static CommandLine Parse(string[] args)
    {
        var o = new EngineOptions();
        var command = Command.Run;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], out int port) || port < 1 || port > 65535)
                        return new(Command.Error, o, "Invalid port number.");
                    o = o with { Port = port };
                    break;
                case "--validate": o = o with { Validate = true }; break;
                case "--log-transport": o = o with { LogTransport = true }; break;
                case "--record-race": o = o with { RecordRace = true }; break;
                case "--no-vigem": o = o with { NoVigem = true }; break;
                case "--no-telemetry": o = o with { NoTelemetry = true }; break;
                case "--radio-demo": o = o with { RadioDemo = true }; break;
                case "--ds4": break; // the mode is detected now; kept so old shortcuts and scripts still work
                case "--hidhide-cleanup": command = Command.HidHideCleanup; break;
                case "--new-code": command = Command.NewCode; break;
                case "--help":
                case "-h": return new(Command.Help, o);
                default: return new(Command.Error, o, $"Unknown argument: {args[i]}");
            }
        }
        return new(command, o);
    }
}
