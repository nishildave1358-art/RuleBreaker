namespace RuleBreaker.Core.Levels;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

/// <summary>
/// Executes a validated <see cref="LevelScript"/> against a <see cref="GameSession"/>
/// and supports <see cref="JumpToTurn"/> for fast authoring playtest iteration
/// (plan §6 Phase 8).
/// </summary>
public sealed class LevelSessionRunner
{
    private readonly IReadOnlyDictionary<string, RuleDefinition> _byId;
    private int _scriptIndex;
    private LevelTurnEntry? _currentEntry;

    public LevelSessionRunner(
        LevelScript level,
        IReadOnlyList<RuleDefinition> rulePool,
        Difficulty difficulty = Difficulty.Medium)
    {
        Level = level ?? throw new ArgumentNullException(nameof(level));
        ArgumentNullException.ThrowIfNull(rulePool);

        _byId = rulePool.ToDictionary(r => r.Id, StringComparer.OrdinalIgnoreCase);

        var turnsPerTier = level.Boss is { Enabled: true } boss
            ? boss.TurnsPerTier
            : SessionConfig.DefaultTurnsPerTier;

        var config = SessionConfig.ForMode(
            level.Mode,
            difficulty,
            levelBaseSeconds: level.BaseTimerSec,
            turnsPerTier: turnsPerTier);

        Session = new GameSession(config);
        if (level.Boss is { Enabled: true })
            Session.EnterBossRound();
    }

    public LevelScript Level { get; }
    public GameSession Session { get; }
    public bool IsCompleted => _scriptIndex >= Level.Script.Count && Session.Phase is TurnPhase.NotStarted or TurnPhase.TurnComplete;
    public LevelTurnEntry? CurrentEntry => _currentEntry;

    /// <summary>
    /// Fast-forward the scripted level to just before <paramref name="targetTurn"/>
    /// by simulating turns 1 .. targetTurn-1 with their exact resolved directives.
    /// </summary>
    public void JumpToTurn(int targetTurn)
    {
        if (targetTurn < 1 || targetTurn > Level.Script.Count)
            throw new ArgumentOutOfRangeException(
                nameof(targetTurn), targetTurn, $"Target turn must be in 1–{Level.Script.Count}.");

        while (_scriptIndex < targetTurn - 1)
        {
            PlayNextTurn(res => res.FinalDirective!.Action);
        }
    }

    /// <summary>Display the next scripted turn and open its response window.</summary>
    public LevelTurnEntry BeginNextTurn()
    {
        if (_scriptIndex >= Level.Script.Count)
            throw new InvalidOperationException($"Level {Level.LevelId} has no more scripted turns.");

        var entry = Level.Script[_scriptIndex++];
        _currentEntry = entry;

        var primary = ResolveRule(entry.Spawn[0]);
        Session.ShowInstruction(primary.ToInstruction(), entry.ScreenText, entry.ScreenValue);
        Session.OpenResponseWindow();
        return entry;
    }

    /// <summary>Activate any post-turn rules from the current scripted entry during ActivationWindow.</summary>
    public void ApplyPostTurnActivation()
    {
        if (Session.Phase != TurnPhase.ActivationWindow)
            throw new InvalidOperationException(
                $"Post-turn activation runs in {TurnPhase.ActivationWindow}, not {Session.Phase}.");

        if (_currentEntry is null || Session.NewRulesFrozen)
            return;

        if (Session.Resolution is { IsIgnored: true } or { IsFake: true })
            return;

        foreach (var ruleId in _currentEntry.Spawn)
        {
            var def = ResolveRule(ruleId);
            var active = BuildActiveRule(def, _currentEntry.AtTurn, _currentEntry.DurationTurns);
            if (active is not null)
                Session.ActivateRule(active);
        }
    }

    /// <summary>Play one scripted turn end-to-end using <paramref name="chooseAction"/>.</summary>
    public LevelTurnEntry PlayNextTurn(
        Func<ResolutionResult, CoinAction> chooseAction,
        CardSession? cardSession = null)
    {
        ArgumentNullException.ThrowIfNull(chooseAction);

        var entry = BeginNextTurn();
        var engine = new ModifierEngine();
        var preview = engine.Resolve(
            Session.Instruction!,
            new ResolutionContext(Session.Rules, Session.TurnNumber, Session.ScreenText, Session.Memory, Session.ScreenValue));

        var action = chooseAction(preview);
        if (action == CoinAction.None)
            Session.ConfirmNoInput();
        else
            Session.SubmitInput(action);

        Session.ResolveEvaluation();

        if (cardSession is not null)
            cardSession.ResolveAutoCardCheck();
        else
            Session.ResolveAutoCardCheck();

        ApplyPostTurnActivation();
        Session.CloseActivationWindow();
        return entry;
    }

    private RuleDefinition ResolveRule(string ruleId) =>
        _byId.TryGetValue(ruleId, out var def)
            ? def
            : throw new InvalidOperationException($"Unknown rule ID '{ruleId}' in level {Level.LevelId}.");

    private ActiveRule? BuildActiveRule(RuleDefinition def, int turn, int? durationOverride)
    {
        var instruction = def.ToInstruction();

        if (def.Category == RuleCategory.Modifier)
        {
            if (def.InversionKind == InversionKind.RetroactiveLie)
            {
                if (Session.Rules.OrderedRules.Count == 0) return null;
                return ActiveRule.ForRetroactiveLie(
                    instruction, turn, Session.Rules.OrderedRules[^1].Instruction.RuleId);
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
