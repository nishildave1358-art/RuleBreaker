namespace RuleBreaker.Core.Generation;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

/// <summary>
/// Connects <see cref="ProceduralRuleGenerator"/> (and <see cref="ChaosEventDirector"/>
/// in Chaos Mode) to a live <see cref="GameSession"/> for Endless and Chaos runs.
/// Handles turn generation, Chaos event injection, post-turn rule activation in
/// the Between-Turns Window, and Freeze/R-6 safety.
/// </summary>
public sealed class ProceduralSessionDriver
{
    private readonly ModifierEngine _engine = new();
    private readonly Random _random;

    public ProceduralSessionDriver(
        GameSession session,
        ProceduralRuleGenerator generator,
        ChaosEventDirector? chaosDirector = null,
        Random? random = null)
    {
        Session = session ?? throw new ArgumentNullException(nameof(session));
        Generator = generator ?? throw new ArgumentNullException(nameof(generator));

        if (!ModeRules.UsesProceduralGeneration(session.Config.GameMode))
            throw new ArgumentException(
                $"{session.Config.GameMode} Mode uses hand-crafted levels, not the procedural driver (principle 73).",
                nameof(session));

        ChaosDirector = chaosDirector
            ?? (session.Config.GameMode == GameMode.Chaos ? new ChaosEventDirector() : null);
        _random = random ?? new Random();
    }

    public GameSession Session { get; }
    public ProceduralRuleGenerator Generator { get; }
    public ChaosEventDirector? ChaosDirector { get; }
    public GeneratedTurn? CurrentTurn { get; private set; }

    /// <summary>
    /// Generate the next turn, execute Chaos pre-turn/burst effects, display the
    /// instruction, and open the response window.
    /// </summary>
    public GeneratedTurn BeginNextTurn(ChaosEventKind? forcedChaosEvent = null)
    {
        var nextTurn = Session.TurnNumber + 1;
        var depth = Generator.Config.DepthSchedule.DepthForTurn(nextTurn);

        ChaosTurnPlan? plan = null;
        if (ChaosDirector is not null)
        {
            plan = ChaosDirector.PlanTurn(nextTurn, depth, forcedChaosEvent);
            if (plan.TriggerSpeedSpike)
            {
                Session.ApplySpeedSpike(
                    ChaosDirector.Config.SpeedSpikeTurns,
                    ChaosDirector.Config.SpeedSpikeTierBoost);
            }
        }

        var generated = Generator.GenerateNextTurn(
            nextTurn,
            Session.Rules,
            Session.Memory,
            Session.NewRulesFrozen,
            plan?.Overrides);

        if (plan?.Event == ChaosEventKind.MemoryFlash && generated.Rule.MemoryStoreKey is { } storeKey)
            ChaosDirector!.NotifyMemoryStoreChosen(storeKey);

        Session.ShowInstruction(generated.Instruction, generated.ScreenText, generated.ScreenValue);

        if (plan?.SwapIdentifier == true)
            RemoveOldestIdentifier();

        if (plan?.InjectRuleBurst == true && !Session.NewRulesFrozen)
            InjectRuleBurst(nextTurn, depth, generated.Instruction);

        // Re-verify resolution against the live Session.Rules (especially after RuleBurst / IdentifierSwap).
        var liveResolution = _engine.Resolve(
            generated.Instruction,
            new ResolutionContext(Session.Rules, nextTurn, generated.ScreenText, Session.Memory, generated.ScreenValue));

        generated = generated with
        {
            SimulatedResolution = liveResolution,
            ChaosEvent = plan?.Event,
            PostTurnActivation = liveResolution.IsIgnored || liveResolution.IsFake
                ? null
                : generated.PostTurnActivation,
        };

        CurrentTurn = generated;
        Session.OpenResponseWindow();
        return generated;
    }

    /// <summary>
    /// Activate the turn's <see cref="GeneratedTurn.PostTurnActivation"/> during
    /// the Between-Turns Activation Window (when not frozen).
    /// </summary>
    public void ApplyPostTurnActivation()
    {
        if (Session.Phase != TurnPhase.ActivationWindow)
            throw new InvalidOperationException(
                $"Post-turn rule activation runs in {TurnPhase.ActivationWindow}, not {Session.Phase}.");

        if (CurrentTurn?.PostTurnActivation is { } rule && !Session.NewRulesFrozen)
            Session.ActivateRule(rule);
    }

    /// <summary>
    /// Play one full procedural turn end-to-end using <paramref name="chooseAction"/>.
    /// Useful for headless validation, bots, and fuzz testing.
    /// </summary>
    public GeneratedTurn PlayTurn(
        Func<GeneratedTurn, CoinAction> chooseAction,
        CardSession? cardSession = null,
        ChaosEventKind? forcedChaosEvent = null)
    {
        ArgumentNullException.ThrowIfNull(chooseAction);

        var turn = BeginNextTurn(forcedChaosEvent);
        var action = chooseAction(turn);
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
        return turn;
    }

    private void RemoveOldestIdentifier()
    {
        var rules = Session.Rules.OrderedRules;
        for (var i = 0; i < rules.Count; i++)
        {
            if (rules[i].Instruction.ModifierSubType == ModifierSubType.Identifier)
            {
                Session.RemoveRuleAt(i);
                return;
            }
        }
    }

    private void InjectRuleBurst(int currentTurn, int depth, Instruction currentInstruction)
    {
        var count = ChaosDirector?.Config.RuleBurstCount ?? 3;
        var currentIsBlueTrap = currentInstruction.Category == RuleCategory.Trap
            && currentInstruction.Visual?.BorderBlue == true;

        var candidates = Generator.RulePool
            .Where(r => r.IntroDepth <= depth)
            .Where(r => r.Category is RuleCategory.Modifier or RuleCategory.Restriction or RuleCategory.Trigger)
            .Where(r => r.ModifierSubType != ModifierSubType.Ignore)
            .Where(r => r.InversionKind != InversionKind.RetroactiveLie)
            .Where(r => !(currentIsBlueTrap
                          && r.ModifierSubType == ModifierSubType.Identifier
                          && r.IdentifierMode == IdentifierMode.TrustOnly
                          && r.Visual?.BorderBlue == true))
            .ToList();

        if (candidates.Count == 0) return;

        for (var i = 0; i < count; i++)
        {
            var picked = candidates[_random.Next(candidates.Count)];
            var instruction = picked.ToInstruction();
            var duration = picked.SelfDurationTurns ?? 3;
            var active = ActiveRule.ForTurns(instruction, currentTurn, Math.Max(1, duration));
            Session.ActivateRule(active);
        }
    }
}
