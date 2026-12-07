namespace RuleBreaker.Core.Systems;

using System.Text.Json;
using RuleBreaker.Core.Content;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Input;
using RuleBreaker.Core.Model;

/// <summary>
/// Pinned V1 balance table (plan §6 Phase 14, §10 open defaults). Every
/// cross-system constant lives in its owning type; this manifest captures the
/// authoritative release-candidate numbers in one inspectable snapshot.
/// </summary>
public sealed record BalanceManifest(
    int BaseScorePerCorrect,
    int CommonCardPrice,
    int RareCardPrice,
    int MilestoneReward,
    int LevelCompletionReward,
    int BossRoundReward,
    double BaseRandomDropRate,
    int EndlessDropScaleScoreStep,
    double EndlessMaxDropRate,
    int StreamingTurnsPerTier,
    double BaseActivationWindowSeconds,
    double MemoryActivationWindowMultiplier,
    int BossCadenceLevels,
    int FreezeTurns,
    int TimeWarpTurns,
    double TimeWarpFactor,
    double ChaosEventChancePerTurn,
    double DoubleClickWindowSeconds,
    double HoldThresholdSeconds,
    double DragThresholdPixels)
{
    public static BalanceManifest V1 { get; } = new(
        BaseScorePerCorrect: RunState.BaseScorePerCorrect,
        CommonCardPrice: CurrencyRules.CommonCardPrice,
        RareCardPrice: CurrencyRules.RareCardPrice,
        MilestoneReward: CurrencyRules.MilestoneReward,
        LevelCompletionReward: CurrencyRules.LevelCompletionReward,
        BossRoundReward: CurrencyRules.BossRoundReward,
        BaseRandomDropRate: CurrencyRules.DefaultDropRate,
        EndlessDropScaleScoreStep: ModeRules.EndlessDropScaleScoreStep,
        EndlessMaxDropRate: ModeRules.EndlessMaxDropRate,
        StreamingTurnsPerTier: SessionConfig.DefaultTurnsPerTier,
        BaseActivationWindowSeconds: SessionConfig.DefaultActivationWindowSeconds,
        MemoryActivationWindowMultiplier: ModeRules.MemoryActivationWindowMultiplier,
        BossCadenceLevels: 10,
        FreezeTurns: 3,
        TimeWarpTurns: 5,
        TimeWarpFactor: 0.6,
        ChaosEventChancePerTurn: new ChaosEventConfig().EventChancePerTurn,
        DoubleClickWindowSeconds: GestureConfig.DefaultDoubleClickWindowSeconds,
        HoldThresholdSeconds: GestureConfig.DefaultHoldThresholdSeconds,
        DragThresholdPixels: GestureConfig.DefaultDragThresholdPixels);
}

public sealed record BalanceTelemetrySummary(
    GameMode Mode,
    Difficulty Difficulty,
    int TurnsPlayed,
    int CorrectCount,
    int RealMistakes,
    int FakeMistakes,
    int TimerExpiries,
    int CardsActivated,
    int FinalScore,
    double AverageRemainingTimerFraction);

/// <summary>
/// Strictly opt-in local playtest telemetry for balance verification
/// (plan §6 Phase 14). Records nothing unless <see cref="Enabled"/> is true.
/// </summary>
public sealed class BalanceTelemetry
{
    private readonly List<double> _remainingFractions = [];

    public BalanceTelemetry(bool enabled = false)
    {
        Enabled = enabled;
    }

    public bool Enabled { get; }
    public int TurnsPlayed { get; private set; }
    public int CorrectCount { get; private set; }
    public int RealMistakes { get; private set; }
    public int FakeMistakes { get; private set; }
    public int TimerExpiries { get; private set; }
    public int CardsActivated { get; private set; }

    public void RecordTurn(TurnSettlement settlement, double remainingTimerFraction)
    {
        if (!Enabled) return;
        ArgumentNullException.ThrowIfNull(settlement);

        TurnsPlayed++;
        _remainingFractions.Add(Math.Clamp(remainingTimerFraction, 0.0, 1.0));

        switch (settlement.Kind)
        {
            case TurnOutcomeKind.Correct:
                CorrectCount++;
                break;
            case TurnOutcomeKind.TimerExpiry:
                TimerExpiries++;
                break;
            case TurnOutcomeKind.IncorrectAction when settlement.SourceTrace == Engine.SourceTrace.FakeOrigin:
                FakeMistakes++;
                break;
            case TurnOutcomeKind.IncorrectAction:
                RealMistakes++;
                break;
        }
    }

    public void RecordCardActivated()
    {
        if (Enabled) CardsActivated++;
    }

    public BalanceTelemetrySummary Summarize(GameMode mode, Difficulty difficulty, int finalScore) =>
        new(
            Mode: mode,
            Difficulty: difficulty,
            TurnsPlayed: TurnsPlayed,
            CorrectCount: CorrectCount,
            RealMistakes: RealMistakes,
            FakeMistakes: FakeMistakes,
            TimerExpiries: TimerExpiries,
            CardsActivated: CardsActivated,
            FinalScore: finalScore,
            AverageRemainingTimerFraction: _remainingFractions.Count == 0
                ? 0.0
                : Math.Round(_remainingFractions.Average(), 4));

    public string ToJson(GameMode mode, Difficulty difficulty, int finalScore) =>
        JsonSerializer.Serialize(Summarize(mode, difficulty, finalScore), JsonLoader.Options);
}
