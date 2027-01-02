namespace F1Controller.Validation;

/// <summary>How a lap touched the pit lane.</summary>
[Flags]
public enum PitLap : byte { None = 0, In = 1, Out = 2 }

/// <summary>One finished lap. Times in ms; a sector is 0 when FullLock didn't see it.</summary>
public sealed record RaceLap(int N, uint Ms, uint S1, uint S2, uint S3, PitLap Pit = PitLap.None, bool Invalid = false);

/// <summary>One radio question and its answer. Question is empty when the phone didn't say what it heard.</summary>
public sealed record RaceAsked(int Lap, string Question, string Answer);

/// <summary>One race as kept on disk. Session is the game's id for it. Immutable: every change makes a new one, so any thread may read it.</summary>
public sealed record RaceLog(DateTime Started, sbyte TrackId, bool Finished, int Stops,
    IReadOnlyList<RaceLap> Laps, IReadOnlyList<RaceAsked> Asked, ulong Session = 0);
