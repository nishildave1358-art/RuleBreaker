namespace RuleBreaker.Core.Tests.Generation;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;
using Xunit;

public class ProceduralGeneratorTests
{
    private static IReadOnlyList<RuleDefinition> LoadRealLibrary()
    {
        var rules = TestPaths.LoadLibrary(out var errors);
        Assert.Empty(errors);
        return rules;
    }

    [Fact]
    public void DepthSchedule_UnlocksDepth5AtTurn51InEndless_And76InClassic()
    {
        Assert.Equal(1, DepthSchedule.DefaultEndless.DepthForTurn(1));
        Assert.Equal(1, DepthSchedule.DefaultEndless.DepthForTurn(7));
        Assert.Equal(2, DepthSchedule.DefaultEndless.DepthForTurn(8));
        Assert.Equal(3, DepthSchedule.DefaultEndless.DepthForTurn(15));
        Assert.Equal(4, DepthSchedule.DefaultEndless.DepthForTurn(30));
        Assert.Equal(4, DepthSchedule.DefaultEndless.DepthForTurn(50));
        Assert.Equal(5, DepthSchedule.DefaultEndless.DepthForTurn(51));
        Assert.False(DepthSchedule.DefaultEndless.IsMasteryUnlocked(50));
        Assert.True(DepthSchedule.DefaultEndless.IsMasteryUnlocked(51));

        Assert.Equal(4, DepthSchedule.ClassicEquivalent.DepthForTurn(75));
        Assert.Equal(5, DepthSchedule.ClassicEquivalent.DepthForTurn(76));
    }

    [Fact]
    public void Generator_EnforcesPrinciple32_ZeroIdentifiersOrTrapsBeforeDepth5()
    {
        var library = LoadRealLibrary();

        for (var seed = 1; seed <= 10; seed++)
        {
            var generator = new ProceduralRuleGenerator(library, random: new Random(seed));
            var rules = new RuleSetState();
            var memory = new MemoryBank();

            for (var turn = 1; turn <= 50; turn++)
            {
                var generated = generator.GenerateNextTurn(turn, rules, memory);
                Assert.True(generated.EquivalentDepth <= 4);
                Assert.True(generated.Rule.IntroDepth <= 4);
                Assert.NotEqual(ModifierSubType.Identifier, generated.Rule.ModifierSubType);
                Assert.NotEqual(RuleCategory.Trap, generated.Rule.Category);

                if (generated.SimulatedResolution.MemoryWrite is { } write)
                    memory.Apply(write);

                var (surviving, _) = rules.TickExpiry(turn);
                rules = generated.PostTurnActivation is { } act ? surviving.Activate(act) : surviving;
            }
        }
    }

    [Fact]
    public void Generator_EnforcesR6_NeverPlacesBlueBorderTrapWhileTrustBlueIsActive()
    {
        var trustBlue = new RuleDefinition(
            "MOD_TRUST_BLUE",
            RuleCategory.Modifier,
            "Only Trust Blue Instruction Cards",
            ModifierSubType: ModifierSubType.Identifier,
            IdentifierMode: IdentifierMode.TrustOnly,
            Visual: new VisualMetadata(BorderBlue: true),
            DefaultScope: RuleScope.Always,
            IntroDepth: 5);

        var blueTrap = new RuleDefinition(
            "TRP_BLUE_BAIT",
            RuleCategory.Trap,
            "BLUE BONUS",
            BaseDirective: new Directive(CoinAction.Click),
            IsFakeByOrigin: true,
            IntroDepth: 5,
            Visual: new VisualMetadata(BorderBlue: true));

        var safeAction = new RuleDefinition(
            "ACT_CLICK",
            RuleCategory.Action,
            "Click Coin",
            BaseDirective: new Directive(CoinAction.Click),
            IntroDepth: 1);

        var pool = new[] { trustBlue, blueTrap, safeAction };
        var config = new ProceduralGeneratorConfig
        {
            DepthSchedule = DepthSchedule.Fixed(5),
            CategoryWeights = new Dictionary<RuleCategory, int>
            {
                [RuleCategory.Action] = 10,
                [RuleCategory.Modifier] = 0,
                [RuleCategory.Restriction] = 0,
                [RuleCategory.Trigger] = 0,
                [RuleCategory.Memory] = 0,
                [RuleCategory.Trap] = 90,
            },
        };

        var generator = new ProceduralRuleGenerator(pool, config, new Random(42));
        var activeTrustBlue = new RuleSetState()
            .Activate(ActiveRule.ForTurns(trustBlue.ToInstruction(), activatedAtTurn: 1, turns: 1000));
        var memory = new MemoryBank();

        for (var turn = 1; turn <= 500; turn++)
        {
            var generated = generator.GenerateNextTurn(turn, activeTrustBlue, memory);
            Assert.NotEqual("TRP_BLUE_BAIT", generated.Rule.Id);
        }
    }

    [Fact]
    public void Generator_MemoryRecallOnlyAppearsAfterStore_AndStoreSuppliesScreenValue()
    {
        var library = LoadRealLibrary();
        var config = new ProceduralGeneratorConfig
        {
            DepthSchedule = DepthSchedule.Fixed(4),
            CategoryWeights = new Dictionary<RuleCategory, int>
            {
                [RuleCategory.Action] = 0,
                [RuleCategory.Modifier] = 0,
                [RuleCategory.Restriction] = 0,
                [RuleCategory.Trigger] = 0,
                [RuleCategory.Memory] = 100,
                [RuleCategory.Trap] = 0,
            },
        };

        var generator = new ProceduralRuleGenerator(library, config, new Random(7));
        var rules = new RuleSetState();
        var memory = new MemoryBank();

        // First turn with empty MemoryBank MUST be a Store rule with a non-empty ScreenValue.
        var first = generator.GenerateNextTurn(1, rules, memory);
        Assert.NotNull(first.Rule.MemoryStoreKey);
        Assert.Null(first.Rule.MemoryTask);
        Assert.False(string.IsNullOrWhiteSpace(first.ScreenValue));
        Assert.NotNull(first.SimulatedResolution.MemoryWrite);

        memory.Apply(first.SimulatedResolution.MemoryWrite!);

        // Over subsequent turns, recall rules now appear and only for keys already stored.
        var sawRecall = false;
        for (var turn = 2; turn <= 40; turn++)
        {
            var next = generator.GenerateNextTurn(turn, rules, memory);
            if (next.Rule.MemoryTask is { } task)
            {
                sawRecall = true;
                Assert.True(memory.Has(MemoryEvaluator.KeyFor(task)));
            }
            if (next.SimulatedResolution.MemoryWrite is { } w)
                memory.Apply(w);
        }

        Assert.True(sawRecall);
    }

    [Fact]
    public void Generator_RespectsFreeze_AndRetroactiveLieNeedsLiveTarget()
    {
        var library = LoadRealLibrary();
        var generator = new ProceduralRuleGenerator(
            library,
            new ProceduralGeneratorConfig { DepthSchedule = DepthSchedule.Fixed(3) },
            new Random(19));

        var retroOnly = library.Where(r => r.IntroDepth <= 1 || r.InversionKind == InversionKind.RetroactiveLie).ToList();
        var retroGen = new ProceduralRuleGenerator(retroOnly, new ProceduralGeneratorConfig { DepthSchedule = DepthSchedule.Fixed(3) }, new Random(3));

        // Empty rule set → RetroactiveLie cannot be picked.
        for (var i = 0; i < 40; i++)
        {
            var g = retroGen.GenerateNextTurn(1, new RuleSetState(), new MemoryBank());
            Assert.NotEqual(InversionKind.RetroactiveLie, g.Rule.InversionKind);
        }

        // While frozen, PostTurnActivation is always null.
        for (var i = 0; i < 40; i++)
        {
            var g = generator.GenerateNextTurn(10, new RuleSetState(), new MemoryBank(), newRulesFrozen: true);
            Assert.Null(g.PostTurnActivation);
        }
    }

    [Fact]
    public void EndlessDriver_PlaysFullSessionTurns_AndRespectsFreezeCard()
    {
        var library = LoadRealLibrary();
        var cards = TestPaths.LoadCardLibrary(out var cardErrors);
        Assert.Empty(cardErrors);

        var session = new GameSession(SessionConfig.ForMode(GameMode.Endless, Difficulty.Medium));
        var generator = new ProceduralRuleGenerator(library, random: new Random(123));
        var driver = new ProceduralSessionDriver(session, generator, random: new Random(123));

        var collection = new CardCollection();
        var freeze = cards.Single(c => c.Effect == CardEffectKind.Freeze);
        collection.Add(freeze, 1);
        var cardSession = CardSession.Begin(session, collection, [freeze.Id], new CardEffectEngine(library, new Random(123)));

        // Play turn 1, freeze during activation window, then verify turns 2–4 do not throw or activate rules.
        var t1 = driver.BeginNextTurn();
        var a1 = t1.SimulatedResolution.FinalDirective!.Action;
        if (a1 == CoinAction.None) session.ConfirmNoInput(); else session.SubmitInput(a1);
        session.ResolveEvaluation();
        cardSession.ResolveAutoCardCheck();
        var freezeResult = cardSession.PlayManual(freeze.Id);
        Assert.True(freezeResult.Applied);
        driver.ApplyPostTurnActivation();
        session.CloseActivationWindow();

        for (var i = 2; i <= 5; i++)
        {
            var played = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action, cardSession);
            Assert.Equal(i, played.TurnNumber);
            Assert.True(session.Outcome!.IsCorrect);
        }

        Assert.True(session.Run.Score > 0);
        Assert.Equal(5, session.Run.ConsecutiveCorrect);
    }

    [Fact]
    public void Fuzz10000Sequences_AllSolvable_WeightsWithinTolerance_ZeroViolations()
    {
        var library = LoadRealLibrary();
        var rng = new Random(2026);

        // 1) 10,000 generated turns across realistic Endless runs (200 runs × 50+ turns, hitting all 5 depths).
        var endlessConfig = new ProceduralGeneratorConfig();
        var totalRuns = 160;
        var turnsPerRun = 65; // 10,400 turns total covering depths 1..5
        var simulatedTurns = 0;

        for (var run = 0; run < totalRuns; run++)
        {
            var session = new GameSession(SessionConfig.ForMode(GameMode.Endless, Difficulty.Medium));
            var generator = new ProceduralRuleGenerator(library, endlessConfig, new Random(rng.Next()));
            var driver = new ProceduralSessionDriver(session, generator, random: new Random(rng.Next()));

            for (var t = 1; t <= turnsPerRun; t++)
            {
                var turn = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action);
                simulatedTurns++;

                // Principle 75: exactly one directive, verified by both generator & live session.
                Assert.NotNull(turn.SimulatedResolution.FinalDirective);
                Assert.Equal(turn.SimulatedResolution.FinalDirective.Action, session.Resolution!.FinalDirective!.Action);

                // Principle 32: zero Identifiers or Traps before Turn 51 (depth 5).
                if (t < endlessConfig.DepthSchedule.Depth5Turn)
                {
                    Assert.NotEqual(ModifierSubType.Identifier, turn.Rule.ModifierSubType);
                    Assert.NotEqual(RuleCategory.Trap, turn.Rule.Category);
                }

                // Principle 12: any activated rule targets current/future turns only (never expired at activation).
                if (turn.PostTurnActivation is { } act)
                {
                    Assert.True(act.ActivatedAtTurn >= t);
                    Assert.False(act.HasExpired(act.ActivatedAtTurn));
                }

                // R-6: never place a blue-bordered trap while MOD_TRUST_BLUE is active.
                var trustBlueActive = session.Rules.OrderedRules.Any(r =>
                    !r.HasExpired(t)
                    && r.Instruction.ModifierSubType == ModifierSubType.Identifier
                    && r.Instruction.IdentifierMode == IdentifierMode.TrustOnly
                    && r.Instruction.Visual?.BorderBlue == true);
                if (trustBlueActive && turn.Rule.Category == RuleCategory.Trap)
                {
                    Assert.False(turn.Rule.Visual?.BorderBlue == true);
                }
            }
        }

        Assert.True(simulatedTurns >= 10_000);

        // 2) 10,000-turn category distribution check at depth 5 (30 / 25 / 15 / 15 / 10 / 5 within ±2.5%).
        var depth5Config = new ProceduralGeneratorConfig { DepthSchedule = DepthSchedule.Fixed(5) };
        var distGenerator = new ProceduralRuleGenerator(library, depth5Config, new Random(999));
        var counts = Enum.GetValues<RuleCategory>().ToDictionary(c => c, _ => 0);
        var state = new RuleSetState();
        var bank = new MemoryBank();
        const int sampleSize = 10_000;

        for (var turn = 1; turn <= sampleSize; turn++)
        {
            var g = distGenerator.GenerateNextTurn(turn, state, bank);
            counts[g.Rule.Category]++;
            Assert.NotNull(g.SimulatedResolution.FinalDirective);

            if (g.SimulatedResolution.MemoryWrite is { } write)
                bank.Apply(write);

            var (surviving, _) = state.TickExpiry(turn);
            state = g.PostTurnActivation is { } act ? surviving.Activate(act) : surviving;
        }

        AssertShare(counts[RuleCategory.Action], sampleSize, 0.30, 0.025, RuleCategory.Action);
        AssertShare(counts[RuleCategory.Modifier], sampleSize, 0.25, 0.025, RuleCategory.Modifier);
        AssertShare(counts[RuleCategory.Restriction], sampleSize, 0.15, 0.025, RuleCategory.Restriction);
        AssertShare(counts[RuleCategory.Trigger], sampleSize, 0.15, 0.025, RuleCategory.Trigger);
        AssertShare(counts[RuleCategory.Memory], sampleSize, 0.10, 0.025, RuleCategory.Memory);
        AssertShare(counts[RuleCategory.Trap], sampleSize, 0.05, 0.025, RuleCategory.Trap);
    }

    private static void AssertShare(int count, int total, double expectedShare, double tolerance, RuleCategory category)
    {
        var actual = (double)count / total;
        Assert.True(
            Math.Abs(actual - expectedShare) <= tolerance,
            $"{category} share was {actual:P2} ({count}/{total}), expected {expectedShare:P2} ± {tolerance:P2}.");
    }
}
