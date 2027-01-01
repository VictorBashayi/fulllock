namespace F1Controller.Core;

/// <summary>The command-line switches that change how the Engine runs.</summary>
public sealed record EngineOptions(int Port = 5555, bool NoVigem = false, bool NoTelemetry = false,
    bool Validate = false, bool LogTransport = false, bool RadioDemo = false,
    bool RecordRace = false)
{
    /// <summary>Why --record-race will record nothing, or null.</summary>
    public string? RecordWarning => RecordRace && NoTelemetry && !Validate
        ? "[Recorder] Nothing will be recorded: recording needs telemetry (remove --no-telemetry)."
        : null;
}
