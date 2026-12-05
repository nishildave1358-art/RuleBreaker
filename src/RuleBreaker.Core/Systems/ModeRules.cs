namespace RuleBreaker.Core.Systems;

using RuleBreaker.Core.Model;

/// <summary>
/// Mode policies and the GDD difficulty compatibility matrix (principles 29,
/// 72–74; plan §6 Phase 7, §10 open defaults + user-adjusted pins).
///
/// Compatibility matrix:
///   Classic  : Easy, Medium, Hard, Nightmare
///   Endless  : Easy, Medium, Hard, Nightmare
///   Memory   : Easy, Medium, Hard (no Nightmare — conflicts with generous recall time)
///   Chaos    : Medium, Hard, Nightmare (no Easy — conflicts with chaos intent)
///   Hardcore : Medium, Hard, Nightmare (no Easy — conflicts with hardcore intent)
/// </summary>
public static class ModeRules
{
    /// <summary>Memory Mode extends the Between-Turns Activation Window by +50% (2.0 s → 3.0 s).</summary>
    public const double MemoryActivationWindowMultiplier = 1.5;

    /// <summary>Hardcore Mode gives the player a single life (GDD "Hardcore Mode").</summary>
    public const int HardcoreStartingLives = 1;

    /// <summary>Endless score step per drop-rate increase (Phase 14 tunable).</summary>
    public const int EndlessDropScaleScoreStep = 2500;

    /// <summary>Endless drop-rate bonus per score step (Phase 14 tunable).</summary>
    public const double EndlessDropScaleBonusPerStep = 0.01;

    /// <summary>Ceiling on Endless score-scaled drop rate (Phase 14 tunable).</summary>
    public const double EndlessMaxDropRate = 0.15;

    public static IReadOnlyList<GameMode> All { get; } = new[]
    {
        GameMode.Classic,
        GameMode.Endless,
        GameMode.Memory,
        GameMode.Chaos,
        GameMode.Hardcore,
    };

    /// <summary>GDD "Difficulty and Game Mode Compatibility" table (principle 29).</summary>
    public static bool IsCompatible(GameMode mode, Difficulty difficulty)
    {
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown game mode.");
        if (!Enum.IsDefined(difficulty))
            throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "Unknown difficulty tier.");

        return mode switch
        {
            GameMode.Classic or GameMode.Endless => true,
            GameMode.Memory => difficulty != Difficulty.Nightmare,
            GameMode.Chaos or GameMode.Hardcore => difficulty != Difficulty.Easy,
            _ => false,
        };
    }

    public static IReadOnlyList<Difficulty> AllowedDifficulties(GameMode mode) =>
        DifficultyRules.All.Where(d => IsCompatible(mode, d)).ToList();

    /// <summary>Throw when an invalid mode × difficulty pairing is requested.</summary>
    public static void ValidateCompatibility(GameMode mode, Difficulty difficulty)
    {
        if (IsCompatible(mode, difficulty)) return;

        var reason = mode == GameMode.Memory
            ? "Nightmare conflicts with Memory Mode's generous recall window."
            : $"Easy difficulty conflicts with {mode} Mode's design intent.";

        throw new ArgumentException(
            $"{mode} Mode cannot be played on {difficulty} difficulty (GDD compatibility matrix): {reason}",
            nameof(difficulty));
    }

    /// <summary>Turn-based for authored modes; streaming for Endless and Chaos.</summary>
    public static PacingMode DefaultPacing(GameMode mode) => mode switch
    {
        GameMode.Endless or GameMode.Chaos => PacingMode.Streaming,
        GameMode.Classic or GameMode.Memory or GameMode.Hardcore => PacingMode.TurnBased,
        _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown game mode."),
    };

    /// <summary>Hardcore runs start with 1 life; all other modes start with 3 (GDD Lives System).</summary>
    public static int StartingLives(GameMode mode) =>
        mode == GameMode.Hardcore ? HardcoreStartingLives : RunState.DefaultStartingLives;

    /// <summary>Memory Mode extends the Between-Turns Activation Window by +50%.</summary>
    public static double ActivationWindowMultiplier(GameMode mode) =>
        mode == GameMode.Memory ? MemoryActivationWindowMultiplier : 1.0;

    /// <summary>GDD principles 72–74: Endless and Chaos use procedural generation.</summary>
    public static bool UsesProceduralGeneration(GameMode mode) =>
        mode is GameMode.Endless or GameMode.Chaos;

    /// <summary>Turn-based authored modes that switch to streaming during Boss Rounds.</summary>
    public static bool AllowsBossStreamingOverride(GameMode mode) =>
        mode is GameMode.Classic or GameMode.Hardcore;

    /// <summary>
    /// GDD "Nightmare — 0.5x Timer Multiplier": streaming speeds run one tier
    /// higher by default (Medium 3.0 s base → 1.5 s after Nightmare multiplier).
    /// </summary>
    public static int StartingStreamingTier(Difficulty difficulty) =>
        difficulty == Difficulty.Nightmare ? 1 : 0;

    /// <summary>
    /// GDD "Endless Mode": card drop rate rises at higher scores (Phase 14 tunes
    /// the exact curve). Other modes keep the configured base rate.
    /// </summary>
    public static double DropRateForScore(
        GameMode mode,
        int score,
        double baseRate = CurrencyRules.DefaultDropRate)
    {
        if (baseRate is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(baseRate), baseRate, "Drop rate must be in [0, 1].");

        if (mode != GameMode.Endless || score <= 0)
            return baseRate;

        var steps = score / EndlessDropScaleScoreStep;
        var scaled = baseRate + steps * EndlessDropScaleBonusPerStep;
        return Math.Min(EndlessMaxDropRate, scaled);
    }
}
