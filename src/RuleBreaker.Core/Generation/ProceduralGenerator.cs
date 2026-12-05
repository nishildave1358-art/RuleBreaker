namespace RuleBreaker.Core.Generation;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Model;

/// <summary>
/// Configuration for <see cref="ProceduralRuleGenerator"/>. Defaults follow the
/// GDD's 30/25/15/15/10/5 category distribution and the user-approved Endless
/// depth schedule (depth 5 at Turn 51).
/// </summary>
public sealed record ProceduralGeneratorConfig
{
    public static IReadOnlyDictionary<RuleCategory, int> DefaultCategoryWeights { get; } =
        new Dictionary<RuleCategory, int>
        {
            [RuleCategory.Action] = 30,
            [RuleCategory.Modifier] = 25,
            [RuleCategory.Restriction] = 15,
            [RuleCategory.Trigger] = 15,
            [RuleCategory.Memory] = 10,
            [RuleCategory.Trap] = 5,
        };

    public DepthSchedule DepthSchedule { get; init; } = DepthSchedule.DefaultEndless;

    public IReadOnlyDictionary<RuleCategory, int> CategoryWeights { get; init; } = DefaultCategoryWeights;

    /// <summary>Finite turn lifetime for procedural Identifier rules so they rotate cleanly.</summary>
    public int IdentifierDurationTurns { get; init; } = 6;

    /// <summary>Finite turn lifetime for procedural Trigger rules so stacks stay bounded.</summary>
    public int TriggerDurationTurns { get; init; } = 5;

    /// <summary>Turn lifetime when a procedural Restriction extends across future turns.</summary>
    public int RestrictionDurationTurns { get; init; } = 3;

    /// <summary>Probability that a generated Restriction persists into future turns.</summary>
    public double MultiTurnRestrictionChance { get; init; } = 0.40;

    /// <summary>Probability that ambient ScreenText includes an active Trigger's exact word.</summary>
    public double TriggerWordMatchChance { get; init; } = 0.65;

    /// <summary>Soft ceiling on live rules so Endless HUD stacks remain readable.</summary>
    public int MaxActiveRulesSoftCap { get; init; } = 8;
}

/// <summary>
/// Optional per-turn generation overrides (used by Chaos Mode R-11 events).
/// </summary>
public sealed record GenerationOverrides(
    RuleCategory? ForcedCategory = null,
    IReadOnlyDictionary<RuleCategory, int>? CategoryWeights = null,
    Func<RuleDefinition, bool>? RuleFilter = null,
    int? ForcedDepth = null,
    bool AllowExceedSoftCap = false);

/// <summary>
/// Constraint-enforced procedural instruction generator for Endless and Chaos
/// Modes (GDD principles 12, 32, 69, 72–75; plan §6 Phase 7; ruling R-6).
/// </summary>
public sealed class ProceduralRuleGenerator
{
    private static readonly string[] NumberValues = ["1", "2", "3", "4", "5", "6", "7", "8", "9"];
    private static readonly string[] ColorValues = ["Blue", "Red", "Gold"];
    private static readonly string[] SymbolValues = ["Star", "Circle", "Diamond"];
    private static readonly string[] WordValues = ["RATE", "GOLD", "MIRROR"];
    private static readonly string[] WordTraps = ["RATED", "PIRATE", "GOLDEN", "RATER", "SILVER"];

    private readonly ModifierEngine _engine = new();
    private readonly IReadOnlyList<RuleDefinition> _pool;
    private readonly Random _random;

    public ProceduralRuleGenerator(
        IReadOnlyList<RuleDefinition> rulePool,
        ProceduralGeneratorConfig? config = null,
        Random? random = null)
    {
        _pool = rulePool ?? throw new ArgumentNullException(nameof(rulePool));
        if (_pool.Count == 0)
            throw new ArgumentException("The rule pool must not be empty.", nameof(rulePool));
        if (!_pool.Any(r => r.IntroDepth <= 1))
            throw new ArgumentException("The rule pool must contain at least one depth-1 rule.", nameof(rulePool));

        Config = config ?? new ProceduralGeneratorConfig();
        _random = random ?? new Random();
    }

    public ProceduralGeneratorConfig Config { get; }

    public IReadOnlyList<RuleDefinition> RulePool => _pool;

    /// <summary>
    /// Generate the next turn deterministically while enforcing:
    ///   • depth gating (Identifiers &amp; Traps only at depth 5 — principle 32);
    ///   • R-6 blue-trap exclusion while a blue-trust identifier is active;
    ///   • Memory store-before-recall &amp; RetroactiveLie live-target safety;
    ///   • future-turn-only references (principle 12);
    ///   • full Modifier Engine simulation (principle 75: exactly one directive).
    /// </summary>
    public GeneratedTurn GenerateNextTurn(
        int nextTurn,
        RuleSetState currentRules,
        MemoryBank memory,
        bool newRulesFrozen = false,
        GenerationOverrides? overrides = null)
    {
        if (nextTurn < 1)
            throw new ArgumentOutOfRangeException(
                nameof(nextTurn), nextTurn, "The global turn counter starts at 1 (principle 10).");
        ArgumentNullException.ThrowIfNull(currentRules);
        ArgumentNullException.ThrowIfNull(memory);

        var (surviving, _) = currentRules.TickExpiry(nextTurn);
        var depth = overrides?.ForcedDepth ?? Config.DepthSchedule.DepthForTurn(nextTurn);
        var trustBlueActive = IsBlueTrustActive(surviving, nextTurn);

        var eligible = FilterEligible(
            surviving, nextTurn, depth, trustBlueActive, memory, newRulesFrozen, overrides);

        // If an override filter left no candidates, fall back to unconstrained eligible pool at this depth.
        if (eligible.Count == 0 && overrides is not null)
        {
            eligible = FilterEligible(
                surviving, nextTurn, depth, trustBlueActive, memory, newRulesFrozen, overrides: null);
        }

        if (eligible.Count == 0)
        {
            throw new InvalidOperationException(
                $"No eligible rules found in pool at turn {nextTurn}, depth {depth}.");
        }

        var rule = PickWeightedRule(eligible, overrides);
        var instruction = rule.ToInstruction();

        var screenValue = rule.Category == RuleCategory.Memory && rule.MemoryStoreKey is { } key
            ? PickMemoryValue(key)
            : null;
        var screenText = PickScreenText(rule, surviving, nextTurn);

        var resolution = _engine.Resolve(
            instruction,
            new ResolutionContext(surviving, nextTurn, screenText, memory, screenValue));

        if (resolution.FinalDirective is null)
        {
            throw new InvalidOperationException(
                $"ModifierEngine failed to produce a directive for generated rule '{rule.Id}' on turn {nextTurn}.");
        }

        var activation = BuildPostTurnActivation(
            rule, instruction, resolution, surviving, nextTurn, newRulesFrozen, overrides?.AllowExceedSoftCap == true);

        return new GeneratedTurn(
            TurnNumber: nextTurn,
            EquivalentDepth: depth,
            Rule: rule,
            Instruction: instruction,
            PostTurnActivation: activation,
            ScreenText: screenText,
            ScreenValue: screenValue,
            SimulatedResolution: resolution);
    }

    private List<RuleDefinition> FilterEligible(
        RuleSetState surviving,
        int nextTurn,
        int depth,
        bool trustBlueActive,
        MemoryBank memory,
        bool newRulesFrozen,
        GenerationOverrides? overrides)
    {
        var result = new List<RuleDefinition>(_pool.Count);

        foreach (var rule in _pool)
        {
            // Principle 32: never introduce rules above the current equivalent depth.
            if (rule.IntroDepth > depth) continue;

            // R-6: never place a blue-bordered trap while Only Trust Blue is active.
            if (rule.Category == RuleCategory.Trap
                && trustBlueActive
                && rule.Visual?.BorderBlue == true)
                continue;

            // Principle 3 / 12: Retroactive Lie needs a living rule in the set.
            if (rule.InversionKind == InversionKind.RetroactiveLie
                && (newRulesFrozen || surviving.OrderedRules.Count == 0))
                continue;

            // Memory recall requires its key to have been stored earlier in the run.
            if (rule.Category == RuleCategory.Memory && rule.MemoryTask is { } task)
            {
                var requiredKey = MemoryEvaluator.KeyFor(task);
                if (!memory.Has(requiredKey))
                    continue;
            }

            if (overrides?.RuleFilter is { } filter && !filter(rule))
                continue;

            result.Add(rule);
        }

        return result;
    }

    private RuleDefinition PickWeightedRule(
        List<RuleDefinition> eligible,
        GenerationOverrides? overrides)
    {
        if (overrides?.ForcedCategory is { } forced)
        {
            var forcedPool = eligible.Where(r => r.Category == forced).ToList();
            if (forcedPool.Count > 0)
                return forcedPool[_random.Next(forcedPool.Count)];
        }

        var weights = overrides?.CategoryWeights ?? Config.CategoryWeights;
        var byCategory = eligible.GroupBy(r => r.Category).ToDictionary(g => g.Key, g => g.ToList());

        var totalWeight = 0;
        foreach (var category in Enum.GetValues<RuleCategory>())
        {
            if (!byCategory.ContainsKey(category)) continue;
            var w = weights.TryGetValue(category, out var configured) ? Math.Max(0, configured) : 0;
            totalWeight += w;
        }

        if (totalWeight <= 0)
            return eligible[_random.Next(eligible.Count)];

        var roll = _random.Next(totalWeight);
        var cumulative = 0;
        foreach (var category in Enum.GetValues<RuleCategory>())
        {
            if (!byCategory.TryGetValue(category, out var candidates)) continue;
            var w = weights.TryGetValue(category, out var configured) ? Math.Max(0, configured) : 0;
            cumulative += w;
            if (roll < cumulative)
                return candidates[_random.Next(candidates.Count)];
        }

        return eligible[_random.Next(eligible.Count)];
    }

    private ActiveRule? BuildPostTurnActivation(
        RuleDefinition rule,
        Instruction instruction,
        ResolutionResult resolution,
        RuleSetState surviving,
        int nextTurn,
        bool newRulesFrozen,
        bool allowExceedSoftCap)
    {
        // Freeze (and ignored/fake cards) never add new rules to the live set.
        if (newRulesFrozen || resolution.IsIgnored || resolution.IsFake)
            return null;

        // Keep HUD rule stack readable unless a Chaos event explicitly pushes more.
        if (!allowExceedSoftCap
            && surviving.OrderedRules.Count >= Config.MaxActiveRulesSoftCap
            && rule.Category != RuleCategory.Modifier)
            return null;

        if (rule.Category == RuleCategory.Modifier)
        {
            if (rule.InversionKind == InversionKind.RetroactiveLie)
            {
                if (surviving.OrderedRules.Count == 0) return null;
                var targetId = surviving.OrderedRules[^1].Instruction.RuleId;
                return ActiveRule.ForRetroactiveLie(instruction, nextTurn, targetId);
            }

            if (rule.ModifierSubType == ModifierSubType.Identifier)
            {
                // Starts on nextTurn + 1 so the identifier does not classify its own card.
                return ActiveRule.ForTurns(instruction, nextTurn + 1, Config.IdentifierDurationTurns);
            }

            var scope = rule.DefaultScope ?? RuleScope.NextInstruction;
            return scope switch
            {
                RuleScope.Turns => ActiveRule.ForTurns(
                    instruction, nextTurn + 1, Math.Max(1, rule.SelfDurationTurns ?? 2)),
                RuleScope.NextInstruction => ActiveRule.ForNextInstruction(instruction, nextTurn),
                _ => ActiveRule.Always(instruction, nextTurn + 1),
            };
        }

        if (rule.Category == RuleCategory.Trigger)
        {
            return ActiveRule.ForTurns(instruction, nextTurn + 1, Config.TriggerDurationTurns);
        }

        if (rule.Category == RuleCategory.Restriction
            && _random.NextDouble() < Config.MultiTurnRestrictionChance)
        {
            var futureTurns = Math.Max(1, Config.RestrictionDurationTurns - 1);
            return ActiveRule.ForTurns(instruction, nextTurn + 1, futureTurns);
        }

        return null;
    }

    private string PickMemoryValue(string key) => key.ToLowerInvariant() switch
    {
        MemoryKeys.Number => NumberValues[_random.Next(NumberValues.Length)],
        MemoryKeys.Color => ColorValues[_random.Next(ColorValues.Length)],
        MemoryKeys.Symbol => SymbolValues[_random.Next(SymbolValues.Length)],
        MemoryKeys.Word => WordValues[_random.Next(WordValues.Length)],
        _ => "1",
    };

    private string? PickScreenText(RuleDefinition currentRule, RuleSetState surviving, int nextTurn)
    {
        var activeTriggerWords = surviving.OrderedRules
            .Where(r => !r.HasExpired(nextTurn)
                        && r.Instruction.Category == RuleCategory.Trigger
                        && r.Instruction.TriggerWord is not null)
            .Select(r => r.Instruction.TriggerWord!)
            .ToList();

        if (currentRule.Category == RuleCategory.Trigger && currentRule.TriggerWord is { } ownWord)
            activeTriggerWords.Add(ownWord);

        if (activeTriggerWords.Count > 0 && _random.NextDouble() < Config.TriggerWordMatchChance)
            return activeTriggerWords[_random.Next(activeTriggerWords.Count)];

        return _random.NextDouble() < 0.30
            ? WordTraps[_random.Next(WordTraps.Length)]
            : null;
    }

    private static bool IsBlueTrustActive(RuleSetState state, int turn) =>
        state.OrderedRules.Any(r =>
            !r.HasExpired(turn)
            && r.Instruction.ModifierSubType == ModifierSubType.Identifier
            && r.Instruction.IdentifierMode == IdentifierMode.TrustOnly
            && r.Instruction.Visual?.BorderBlue == true);
}
