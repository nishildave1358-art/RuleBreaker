namespace RuleBreaker.Core.Tests.Generation;

using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;
using Xunit;

public class ChaosEventTests
{
    private static IReadOnlyList<RuleDefinition> LoadRealLibrary()
    {
        var rules = TestPaths.LoadLibrary(out var errors);
        Assert.Empty(errors);
        return rules;
    }

    [Theory]
    [InlineData(GameMode.Classic)]
    [InlineData(GameMode.Memory)]
    [InlineData(GameMode.Hardcore)]
    public void ProceduralDriver_RejectsHandCraftedModes(GameMode mode)
    {
        var session = new GameSession(SessionConfig.ForMode(mode, Difficulty.Medium));
        var generator = new ProceduralRuleGenerator(LoadRealLibrary(), random: new Random(1));

        Assert.Throws<ArgumentException>(() => new ProceduralSessionDriver(session, generator));
    }

    [Fact]
    public void ChaosDepthGating_ExcludesFakeShowerAndIdentifierSwapBeforeDepth5()
    {
        Assert.DoesNotContain(ChaosEventKind.MemoryFlash, ChaosEventDirector.EligibleEventsForDepth(3));
        Assert.Contains(ChaosEventKind.MemoryFlash, ChaosEventDirector.EligibleEventsForDepth(4));
        Assert.DoesNotContain(ChaosEventKind.FakeShower, ChaosEventDirector.EligibleEventsForDepth(4));
        Assert.DoesNotContain(ChaosEventKind.IdentifierSwap, ChaosEventDirector.EligibleEventsForDepth(4));
        Assert.Contains(ChaosEventKind.FakeShower, ChaosEventDirector.EligibleEventsForDepth(5));
        Assert.Contains(ChaosEventKind.IdentifierSwap, ChaosEventDirector.EligibleEventsForDepth(5));
    }

    [Fact]
    public void RuleBurst_InjectsThreeRulesInOneTurn_AndStillResolvesCleanly()
    {
        var library = LoadRealLibrary();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Chaos, Difficulty.Medium));
        var generator = new ProceduralRuleGenerator(library, new ProceduralGeneratorConfig { DepthSchedule = DepthSchedule.Fixed(3) }, new Random(5));
        var driver = new ProceduralSessionDriver(session, generator, new ChaosEventDirector(random: new Random(5)), new Random(5));

        var turn = driver.BeginNextTurn(forcedChaosEvent: ChaosEventKind.RuleBurst);

        Assert.Equal(ChaosEventKind.RuleBurst, turn.ChaosEvent);
        Assert.Equal(3, session.Rules.OrderedRules.Count);
        Assert.NotNull(turn.SimulatedResolution.FinalDirective);

        var action = turn.SimulatedResolution.FinalDirective!.Action;
        if (action == CoinAction.None) session.ConfirmNoInput(); else session.SubmitInput(action);
        session.ResolveEvaluation();
        Assert.True(session.Outcome!.IsCorrect);
    }

    [Fact]
    public void SpeedSpike_BoostsStreamingTierTemporarily_ThenReturnsToBaseline()
    {
        var library = LoadRealLibrary();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Chaos, Difficulty.Medium, turnsPerTier: 20));
        var generator = new ProceduralRuleGenerator(library, random: new Random(11));
        var director = new ChaosEventDirector(new ChaosEventConfig { SpeedSpikeTurns = 3, SpeedSpikeTierBoost = 1 }, new Random(11));
        var driver = new ProceduralSessionDriver(session, generator, director, new Random(11));

        var t1 = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action, forcedChaosEvent: ChaosEventKind.SpeedSpike);
        Assert.Equal(ChaosEventKind.SpeedSpike, t1.ChaosEvent);
        Assert.Equal(StreamingSpeed.Medium, session.StreamingSpeed); // boosted from Slow → Medium

        driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action);
        Assert.Equal(StreamingSpeed.Medium, session.StreamingSpeed);

        driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action);
        Assert.Equal(StreamingSpeed.Medium, session.StreamingSpeed);

        // Turn 4: 3-turn spike expired, back to Slow.
        driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action);
        Assert.Equal(StreamingSpeed.Slow, session.StreamingSpeed);
    }

    [Fact]
    public void FakeShower_AtDepth5_ProducesThreeTrapsAcrossFiveTurns()
    {
        var library = LoadRealLibrary();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Chaos, Difficulty.Hard));
        var generator = new ProceduralRuleGenerator(library, new ProceduralGeneratorConfig { DepthSchedule = DepthSchedule.Fixed(5) }, new Random(21));
        var director = new ChaosEventDirector(new ChaosEventConfig { EventChancePerTurn = 0 }, new Random(21));
        var driver = new ProceduralSessionDriver(session, generator, director, new Random(21));

        var traps = 0;
        for (var i = 0; i < 5; i++)
        {
            var forced = i == 0 ? ChaosEventKind.FakeShower : (ChaosEventKind?)null;
            var turn = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action, forcedChaosEvent: forced);
            if (turn.Rule.Category == RuleCategory.Trap) traps++;
        }

        Assert.Equal(3, traps);
    }

    [Fact]
    public void RestrictionStorm_ProducesRestrictionsAcrossWindow()
    {
        var library = LoadRealLibrary();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Chaos, Difficulty.Medium));
        var generator = new ProceduralRuleGenerator(library, new ProceduralGeneratorConfig { DepthSchedule = DepthSchedule.Fixed(3) }, new Random(33));
        var director = new ChaosEventDirector(new ChaosEventConfig { EventChancePerTurn = 0 }, new Random(33));
        var driver = new ProceduralSessionDriver(session, generator, director, new Random(33));

        var restrictions = 0;
        for (var i = 0; i < 4; i++)
        {
            var forced = i == 0 ? ChaosEventKind.RestrictionStorm : (ChaosEventKind?)null;
            var turn = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action, forcedChaosEvent: forced);
            Assert.Equal(ChaosEventKind.RestrictionStorm, turn.ChaosEvent);
            if (turn.Rule.Category == RuleCategory.Restriction) restrictions++;
        }

        Assert.True(restrictions >= 1);
    }

    [Fact]
    public void MemoryFlash_PairsAStoreTurnWithAMatchingRecallTurn()
    {
        var library = LoadRealLibrary();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Chaos, Difficulty.Medium));
        var generator = new ProceduralRuleGenerator(library, new ProceduralGeneratorConfig { DepthSchedule = DepthSchedule.Fixed(4) }, new Random(44));
        var director = new ChaosEventDirector(new ChaosEventConfig { EventChancePerTurn = 0 }, new Random(44));
        var driver = new ProceduralSessionDriver(session, generator, director, new Random(44));

        var storeTurn = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action, forcedChaosEvent: ChaosEventKind.MemoryFlash);
        Assert.Equal(RuleCategory.Memory, storeTurn.Rule.Category);
        Assert.NotNull(storeTurn.Rule.MemoryStoreKey);

        var recallTurn = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action);
        Assert.Equal(RuleCategory.Memory, recallTurn.Rule.Category);
        Assert.NotNull(recallTurn.Rule.MemoryTask);
    }

    [Fact]
    public void IdentifierSwap_ReplacesActiveIdentifierWithANewOne()
    {
        var library = LoadRealLibrary();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Chaos, Difficulty.Nightmare));
        var generator = new ProceduralRuleGenerator(library, new ProceduralGeneratorConfig { DepthSchedule = DepthSchedule.Fixed(5) }, new Random(55));
        var director = new ChaosEventDirector(new ChaosEventConfig { EventChancePerTurn = 0 }, new Random(55));
        var driver = new ProceduralSessionDriver(session, generator, director, new Random(55));

        var firstId = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action, forcedChaosEvent: ChaosEventKind.IdentifierSwap);
        Assert.Equal(ModifierSubType.Identifier, firstId.Rule.ModifierSubType);
        Assert.Single(session.Rules.OrderedRules, r => r.Instruction.ModifierSubType == ModifierSubType.Identifier);

        var secondId = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action, forcedChaosEvent: ChaosEventKind.IdentifierSwap);
        Assert.Equal(ModifierSubType.Identifier, secondId.Rule.ModifierSubType);
        Assert.Single(session.Rules.OrderedRules, r => r.Instruction.ModifierSubType == ModifierSubType.Identifier);
        Assert.Equal(secondId.Rule.Id, session.Rules.OrderedRules.Single(r => r.Instruction.ModifierSubType == ModifierSubType.Identifier).Instruction.RuleId);
    }

    [Fact]
    public void ChaosDriver_1000TurnRun_TriggersAllEventsAndStays100PercentSolvable()
    {
        var library = LoadRealLibrary();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Chaos, Difficulty.Nightmare));
        var generator = new ProceduralRuleGenerator(library, random: new Random(777));
        var director = new ChaosEventDirector(random: new Random(777));
        var driver = new ProceduralSessionDriver(session, generator, director, new Random(777));

        var seenEvents = new HashSet<ChaosEventKind>();
        for (var t = 1; t <= 1000; t++)
        {
            var turn = driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action);
            Assert.NotNull(turn.SimulatedResolution.FinalDirective);
            Assert.True(session.Outcome!.IsCorrect);

            if (turn.ChaosEvent is { } ev)
                seenEvents.Add(ev);
        }

        Assert.Equal(Enum.GetValues<ChaosEventKind>().Length, seenEvents.Count);
    }
}
