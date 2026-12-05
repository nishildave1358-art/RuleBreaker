namespace RuleBreaker.Core.Generation;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Model;

/// <summary>
/// Plan ruling R-11: the six Chaos Mode random events.
/// </summary>
public enum ChaosEventKind
{
    RuleBurst,
    SpeedSpike,
    FakeShower,
    RestrictionStorm,
    MemoryFlash,
    IdentifierSwap,
}

/// <summary>
/// Configuration for <see cref="ChaosEventDirector"/> (Phase 14 tunable).
/// </summary>
public sealed record ChaosEventConfig
{
    /// <summary>Earliest turn a random Chaos event may trigger.</summary>
    public int MinTurnForEvents { get; init; } = 5;

    /// <summary>Minimum turns between newly rolled Chaos events.</summary>
    public int CooldownTurns { get; init; } = 6;

    /// <summary>Probability per eligible turn of rolling a Chaos event.</summary>
    public double EventChancePerTurn { get; init; } = 0.25;

    public int SpeedSpikeTurns { get; init; } = 4;
    public int SpeedSpikeTierBoost { get; init; } = 1;
    public int RestrictionStormTurns { get; init; } = 4;
    public int FakeShowerWindowTurns { get; init; } = 5;
    public int FakeShowerTrapCount { get; init; } = 3;
    public int RuleBurstCount { get; init; } = 3;
}

/// <summary>
/// One turn's Chaos scheduling decision: which event (if any) started or is
/// continuing on this turn, plus any generator overrides for the turn.
/// </summary>
public sealed record ChaosTurnPlan(
    ChaosEventKind? Event,
    GenerationOverrides? Overrides,
    bool InjectRuleBurst = false,
    bool TriggerSpeedSpike = false,
    bool SwapIdentifier = false);

/// <summary>
/// Schedules and executes the R-11 Chaos Mode events deterministically.
/// Respects progression depth gating (MemoryFlash at depth 4+, FakeShower and
/// IdentifierSwap at depth 5+) and R-6 blue-trap constraints via the generator.
/// </summary>
public sealed class ChaosEventDirector
{
    private static readonly IReadOnlyDictionary<RuleCategory, int> RestrictionStormWeights =
        new Dictionary<RuleCategory, int>
        {
            [RuleCategory.Restriction] = 70,
            [RuleCategory.Action] = 15,
            [RuleCategory.Modifier] = 15,
            [RuleCategory.Trigger] = 0,
            [RuleCategory.Memory] = 0,
            [RuleCategory.Trap] = 0,
        };

    private readonly Random _random;
    private int _lastEventTurn = int.MinValue / 2;
    private int _fakeShowerRemainingTurns;
    private int _fakeShowerRemainingTraps;
    private int _restrictionStormRemainingTurns;
    private string? _pendingMemoryRecallKey;

    public ChaosEventDirector(ChaosEventConfig? config = null, Random? random = null)
    {
        Config = config ?? new ChaosEventConfig();
        _random = random ?? new Random();
    }

    public ChaosEventConfig Config { get; }

    /// <summary>
    /// Plan the next Chaos turn. Active multi-turn continuations (like the
    /// recall half of MemoryFlash or ongoing FakeShower/RestrictionStorm turns)
    /// take priority before rolling a new event.
    /// </summary>
    public ChaosTurnPlan PlanTurn(int nextTurn, int depth, ChaosEventKind? forcedEvent = null)
    {
        if (forcedEvent is { } forced)
            return BeginEvent(forced, nextTurn, depth);

        if (_pendingMemoryRecallKey is { } recallKey)
        {
            _pendingMemoryRecallKey = null;
            return new ChaosTurnPlan(
                ChaosEventKind.MemoryFlash,
                new GenerationOverrides(
                    ForcedCategory: RuleCategory.Memory,
                    RuleFilter: r => r.MemoryTask is { } task
                        && string.Equals(MemoryEvaluator.KeyFor(task), recallKey, StringComparison.OrdinalIgnoreCase)));
        }

        if (_fakeShowerRemainingTurns > 0)
        {
            _fakeShowerRemainingTurns--;
            if (_fakeShowerRemainingTraps > 0)
            {
                // Spread traps across the 5-turn window while guaranteeing all 3 fire.
                var mustFireNow = _fakeShowerRemainingTraps > _fakeShowerRemainingTurns;
                if (mustFireNow || _random.NextDouble() < 0.6)
                {
                    _fakeShowerRemainingTraps--;
                    return new ChaosTurnPlan(
                        ChaosEventKind.FakeShower,
                        new GenerationOverrides(ForcedCategory: RuleCategory.Trap));
                }
            }

            return new ChaosTurnPlan(ChaosEventKind.FakeShower, Overrides: null);
        }

        if (_restrictionStormRemainingTurns > 0)
        {
            _restrictionStormRemainingTurns--;
            return new ChaosTurnPlan(
                ChaosEventKind.RestrictionStorm,
                new GenerationOverrides(CategoryWeights: RestrictionStormWeights));
        }

        if (nextTurn >= Config.MinTurnForEvents
            && nextTurn - _lastEventTurn >= Config.CooldownTurns
            && _random.NextDouble() < Config.EventChancePerTurn)
        {
            var eligibleEvents = EligibleEventsForDepth(depth);
            var picked = eligibleEvents[_random.Next(eligibleEvents.Count)];
            return BeginEvent(picked, nextTurn, depth);
        }

        return new ChaosTurnPlan(Event: null, Overrides: null);
    }

    /// <summary>
    /// Record the store key chosen by a MemoryFlash store turn so the following
    /// turn recalls that exact key.
    /// </summary>
    public void NotifyMemoryStoreChosen(string storeKey)
    {
        if (!string.IsNullOrWhiteSpace(storeKey))
            _pendingMemoryRecallKey = storeKey;
    }

    public static IReadOnlyList<ChaosEventKind> EligibleEventsForDepth(int depth)
    {
        var list = new List<ChaosEventKind>
        {
            ChaosEventKind.RuleBurst,
            ChaosEventKind.SpeedSpike,
            ChaosEventKind.RestrictionStorm,
        };

        if (depth >= 4)
            list.Add(ChaosEventKind.MemoryFlash);

        if (depth >= 5)
        {
            list.Add(ChaosEventKind.FakeShower);
            list.Add(ChaosEventKind.IdentifierSwap);
        }

        return list;
    }

    private ChaosTurnPlan BeginEvent(ChaosEventKind kind, int nextTurn, int depth)
    {
        _lastEventTurn = nextTurn;

        return kind switch
        {
            ChaosEventKind.RuleBurst => new ChaosTurnPlan(
                ChaosEventKind.RuleBurst,
                Overrides: null,
                InjectRuleBurst: true),

            ChaosEventKind.SpeedSpike => new ChaosTurnPlan(
                ChaosEventKind.SpeedSpike,
                Overrides: null,
                TriggerSpeedSpike: true),

            ChaosEventKind.FakeShower when depth >= 5 => StartFakeShower(),

            ChaosEventKind.FakeShower => new ChaosTurnPlan(
                ChaosEventKind.RestrictionStorm,
                new GenerationOverrides(CategoryWeights: RestrictionStormWeights)),

            ChaosEventKind.RestrictionStorm => StartRestrictionStorm(),

            ChaosEventKind.MemoryFlash when depth >= 4 => new ChaosTurnPlan(
                ChaosEventKind.MemoryFlash,
                new GenerationOverrides(
                    ForcedCategory: RuleCategory.Memory,
                    RuleFilter: r => r.MemoryStoreKey is not null)),

            ChaosEventKind.MemoryFlash => StartRestrictionStorm(),

            ChaosEventKind.IdentifierSwap when depth >= 5 => new ChaosTurnPlan(
                ChaosEventKind.IdentifierSwap,
                new GenerationOverrides(
                    ForcedCategory: RuleCategory.Modifier,
                    RuleFilter: r => r.ModifierSubType == ModifierSubType.Identifier),
                SwapIdentifier: true),

            ChaosEventKind.IdentifierSwap => new ChaosTurnPlan(
                ChaosEventKind.RuleBurst,
                Overrides: null,
                InjectRuleBurst: true),

            _ => new ChaosTurnPlan(Event: null, Overrides: null),
        };
    }

    private ChaosTurnPlan StartFakeShower()
    {
        _fakeShowerRemainingTurns = Math.Max(0, Config.FakeShowerWindowTurns - 1);
        _fakeShowerRemainingTraps = Math.Max(0, Config.FakeShowerTrapCount - 1);
        return new ChaosTurnPlan(
            ChaosEventKind.FakeShower,
            new GenerationOverrides(ForcedCategory: RuleCategory.Trap));
    }

    private ChaosTurnPlan StartRestrictionStorm()
    {
        _restrictionStormRemainingTurns = Math.Max(0, Config.RestrictionStormTurns - 1);
        return new ChaosTurnPlan(
            ChaosEventKind.RestrictionStorm,
            new GenerationOverrides(CategoryWeights: RestrictionStormWeights));
    }
}
