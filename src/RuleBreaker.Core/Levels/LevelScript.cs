namespace RuleBreaker.Core.Levels;

using RuleBreaker.Core.Model;

/// <summary>
/// Hand-crafted level script schema (plan §5.3, §6 Phase 8).
/// Used by Classic, Memory, and Hardcore modes (GDD principle 73).
/// </summary>
public sealed record LevelScript(
    int LevelId,
    GameMode Mode,
    double BaseTimerSec,
    IReadOnlyList<LevelTurnEntry> Script,
    BossRoundConfig? Boss = null);

/// <summary>
/// One scripted turn in a hand-crafted level.
/// <see cref="Spawn"/> lists one or more rule IDs: the first ID is displayed
/// as the turn's instruction; any additional IDs activate alongside it.
/// </summary>
public sealed record LevelTurnEntry(
    int AtTurn,
    IReadOnlyList<string> Spawn,
    string? ScreenText = null,
    string? ScreenValue = null,
    int? DurationTurns = null,
    string? Note = null);

/// <summary>
/// Boss Round streaming configuration (GDD "BOSS ROUNDS", principle 77).
/// V1 Boss Rounds use existing mechanics only and switch the session to
/// escalating streaming compression.
/// </summary>
public sealed record BossRoundConfig(
    bool Enabled = true,
    int TurnsPerTier = 10,
    StreamingSpeed StartingSpeed = StreamingSpeed.Slow,
    string? Title = null);
