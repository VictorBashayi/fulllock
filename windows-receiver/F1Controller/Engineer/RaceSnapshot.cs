using System.Collections.Generic;
using F1Controller.Validation;

namespace F1Controller.Engineer;

/// <summary>Worst-case car damage percentages. FrontWing = max of the FL/FR wings.</summary>
public readonly record struct Damage(byte FrontWing, byte RearWing, byte Floor, byte Diffuser, byte Sidepod);

/// <summary>Another car's tyres: visual compound (0 = not known) and age.</summary>
public readonly record struct CarTyre(byte Compound, byte AgeLaps);

public enum GameEventKind { DrsEnabled, Penalty }

public readonly record struct GameEvent(GameEventKind Kind, byte PenaltyType = 0, byte Seconds = 0);

/// <summary>Everything the engineer needs from one Lap Data tick. Events are those received since the previous snapshot.</summary>
public sealed record RaceSnapshot(
    float SessionTime,
    ulong SessionUid,
    RaceState Race,
    bool IsRace,
    byte Weather,
    int? RainInMinutes,
    byte SafetyCar,
    sbyte FiaFlag,
    Damage Damage,
    IReadOnlyList<GameEvent> Events,
    byte? ErsPercent = null,
    byte PitIdealLap = 0,   // the game's pit window, 0 = no stop planned
    byte PitLatestLap = 0,
    byte PitRejoin = 0,     // predicted position after a stop now, 0 = none
    CarTyre TyreAhead = default,
    CarTyre TyreBehind = default,
    Field? Field = null);   // every car; changes with the next packet, so read it only while handling this snapshot
