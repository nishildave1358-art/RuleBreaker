namespace RuleBreaker.Core.Levels;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

/// <summary>
/// Validates hand-crafted <see cref="LevelScript"/> files against all GDD and
/// plan §5.3 / §6 Phase 8 constraints:
///   • authored mode (Classic, Memory, Hardcore — principle 73);
///   • strictly ascending turn numbers (principle 12);
///   • progression tier gating (Learning 1–10 → Mastery 76–100);
///   • R-6 blue-border trap exclusion under Trust Blue;
///   • Memory store-before-recall &amp; ScreenValue presence;
///   • RetroactiveLie live target;
///   • Boss Round streaming schedule sanity (principle 77);
///   • full ModifierEngine solvability simulation (principle 75).
/// </summary>
public static class LevelValidator
{
    public static int MaxIntroDepthForLevel(int levelId) => levelId switch
    {
        <= 10 => 1,
        <= 25 => 2,
        <= 50 => 3,
        <= 75 => 4,
        _ => 5,
    };

    public static IReadOnlyList<string> Validate(
        LevelScript level,
        IReadOnlyList<RuleDefinition> rulePool)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(rulePool);

        var errors = new List<string>();
        var byId = rulePool.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);

        if (level.LevelId is < 1 or > 100)
            errors.Add($"LevelId {level.LevelId} must be in 1–100 for V1.");

        if (ModeRules.UsesProceduralGeneration(level.Mode))
            errors.Add($"Level {level.LevelId} uses {level.Mode}, which is procedural; hand-crafted levels must use Classic, Memory, or Hardcore (principle 73).");

        if (level.BaseTimerSec <= 0)
            errors.Add($"Level {level.LevelId}: BaseTimerSec must be positive (got {level.BaseTimerSec}).");

        if (level.Boss is { Enabled: true } boss && boss.TurnsPerTier < SessionConfig.MinimumTurnsPerTier)
            errors.Add($"Level {level.LevelId}: Boss.TurnsPerTier ({boss.TurnsPerTier}) must be at least {SessionConfig.MinimumTurnsPerTier}.");

        if (level.Script is null || level.Script.Count == 0)
        {
            errors.Add($"Level {level.LevelId}: Script must contain at least one turn.");
            return errors;
        }

        var maxDepth = MaxIntroDepthForLevel(Math.Clamp(level.LevelId, 1, 100));
        var engine = new ModifierEngine();
        var state = new RuleSetState();
        var memory = new MemoryBank();
        var previousTurn = 0;

        foreach (var entry in level.Script)
        {
            if (entry.AtTurn < 1 || entry.AtTurn <= previousTurn)
            {
                errors.Add($"Level {level.LevelId}: AtTurn {entry.AtTurn} must be >= 1 and strictly greater than previous turn {previousTurn} (principle 12).");
                continue;
            }
            previousTurn = entry.AtTurn;

            if (entry.DurationTurns is <= 0)
                errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: DurationTurns must be positive.");

            if (entry.Spawn is null || entry.Spawn.Count == 0)
            {
                errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: Spawn must list at least one rule ID.");
                continue;
            }

            var resolvedRules = new List<RuleDefinition>();
            foreach (var ruleId in entry.Spawn)
            {
                if (!byId.TryGetValue(ruleId, out var def))
                {
                    errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: unknown rule ID '{ruleId}'.");
                    continue;
                }

                if (def.IntroDepth > maxDepth)
                    errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: rule '{def.Id}' requires depth {def.IntroDepth}, but level {level.LevelId} allows max depth {maxDepth}.");

                resolvedRules.Add(def);
            }

            if (resolvedRules.Count == 0) continue;

            var (surviving, _) = state.TickExpiry(entry.AtTurn);
            var primary = resolvedRules[0];
            var primaryInstruction = primary.ToInstruction();

            // R-6: never place a blue-bordered trap while Only Trust Blue is active.
            var trustBlueActive = surviving.OrderedRules.Any(r =>
                !r.HasExpired(entry.AtTurn)
                && r.Instruction.ModifierSubType == ModifierSubType.Identifier
                && r.Instruction.IdentifierMode == IdentifierMode.TrustOnly
                && r.Instruction.Visual?.BorderBlue == true);

            if (trustBlueActive && primary.Category == RuleCategory.Trap && primary.Visual?.BorderBlue == true)
                errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: trap '{primary.Id}' has borderBlue=true while Trust Blue is active (R-6).");

            if (primary.Category == RuleCategory.Memory)
            {
                if (primary.MemoryStoreKey is not null && string.IsNullOrWhiteSpace(entry.ScreenValue))
                    errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: Memory store rule '{primary.Id}' requires a non-empty ScreenValue.");

                if (primary.MemoryTask is { } task && !memory.Has(MemoryEvaluator.KeyFor(task)))
                    errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: Memory recall rule '{primary.Id}' runs before any rule stored '{MemoryEvaluator.KeyFor(task)}'.");
            }

            if (primary.InversionKind == InversionKind.RetroactiveLie && surviving.OrderedRules.Count == 0)
                errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: RetroactiveLie '{primary.Id}' has no active prior rule to target (principle 3).");

            var resolution = engine.Resolve(
                primaryInstruction,
                new ResolutionContext(surviving, entry.AtTurn, entry.ScreenText, memory, entry.ScreenValue));

            if (resolution.FinalDirective is null)
                errors.Add($"Level {level.LevelId} turn {entry.AtTurn}: ModifierEngine produced no directive for '{primary.Id}' (principle 75).");

            if (resolution.MemoryWrite is { } write)
                memory.Apply(write);

            // Advance simulated rule set for subsequent turns.
            state = surviving;
            if (!resolution.IsIgnored && !resolution.IsFake)
            {
                foreach (var def in resolvedRules)
                {
                    var active = BuildActiveRule(def, entry.AtTurn, entry.DurationTurns, state);
                    if (active is not null)
                        state = state.Activate(active);
                }
            }
        }

        return errors;
    }

    private static ActiveRule? BuildActiveRule(
        RuleDefinition def,
        int turn,
        int? durationOverride,
        RuleSetState currentState)
    {
        var instruction = def.ToInstruction();

        if (def.Category == RuleCategory.Modifier)
        {
            if (def.InversionKind == InversionKind.RetroactiveLie)
            {
                if (currentState.OrderedRules.Count == 0) return null;
                return ActiveRule.ForRetroactiveLie(instruction, turn, currentState.OrderedRules[^1].Instruction.RuleId);
            }

            if (def.ModifierSubType == ModifierSubType.Identifier)
                return ActiveRule.ForTurns(instruction, turn + 1, durationOverride ?? 6);

            var scope = def.DefaultScope ?? RuleScope.NextInstruction;
            return scope switch
            {
                RuleScope.Turns => ActiveRule.ForTurns(instruction, turn + 1, durationOverride ?? def.SelfDurationTurns ?? 2),
                RuleScope.NextInstruction => ActiveRule.ForNextInstruction(instruction, turn),
                _ => ActiveRule.Always(instruction, turn + 1),
            };
        }

        if (def.Category == RuleCategory.Trigger)
            return ActiveRule.ForTurns(instruction, turn + 1, durationOverride ?? 5);

        if (def.Category == RuleCategory.Restriction && durationOverride is { } d && d > 1)
            return ActiveRule.ForTurns(instruction, turn + 1, d - 1);

        return null;
    }
}
