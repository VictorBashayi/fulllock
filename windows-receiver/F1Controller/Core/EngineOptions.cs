namespace F1Controller.Core;

/// <summary>The command-line switches that change how the Engine runs.</summary>
public sealed record EngineOptions(int Port = 5555, bool NoVigem = false, bool NoTelemetry = false,
    bool Validate = false, bool LogTransport = false, bool RadioDemo = false,
    bool RecordRace = false);
