namespace RuleBreaker.Core.Tests.Compliance;

using System.Diagnostics;
using RuleBreaker.Core.Content;
using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Levels;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;
using Xunit;

public class ReleaseComplianceTests
{
    [Fact]
    public void RuleBreakerCore_HasZeroGodotReferences()
    {
        var refs = typeof(ModifierEngine).Assembly.GetReferencedAssemblies();
        Assert.DoesNotContain(refs, r => r.Name?.StartsWith("Godot", StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public void ReleaseCandidate_All100Rules_8Cards_And100LevelsPassValidation()
    {
        var rules = TestPaths.LoadLibrary(out var ruleLoadErrors);
        Assert.Empty(ruleLoadErrors);
        Assert.Equal(100, rules.Count);
        Assert.Empty(RuleLibraryLinter.Validate(rules));

        var cards = TestPaths.LoadCardLibrary(out var cardLoadErrors);
        Assert.Empty(cardLoadErrors);
        Assert.Equal(8, cards.Count);
        Assert.Empty(CardLibraryLinter.Validate(cards));

        var levelsDir = Path.Combine(TestPaths.RepoRoot, "data", "levels");
        var levelFiles = Directory.GetFiles(levelsDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        var levels = LevelLoader.LoadAll(levelFiles, out var levelLoadErrors);
        Assert.Empty(levelLoadErrors);
        Assert.Equal(100, levels.Count);

        foreach (var level in levels)
        {
            var errors = LevelValidator.Validate(level, rules);
            Assert.True(errors.Count == 0, $"Level {level.LevelId}: {string.Join("; ", errors)}");
        }
    }

    [Fact]
    public void PerformanceBudget_1000FramesWith12ActiveRules_StaysFarBelow16MsPerFrame()
    {
        var session = new GameSession(SessionConfig.ForMode(GameMode.Endless, Difficulty.Nightmare));
        session.ShowInstruction(new Instruction("ACT_CLICK", RuleCategory.Action, "Click Coin", new Directive(CoinAction.Click)));
        for (var i = 1; i <= 12; i++)
        {
            session.ActivateRule(ActiveRule.ForTurns(
                new Instruction($"RST_{i}", RuleCategory.Restriction, $"Do Not Click {i}", new Directive(CoinAction.Click)),
                activatedAtTurn: 1,
                turns: 2000));
        }

        var controller = new GamePresentationController(session);
        var engine = new ModifierEngine();
        var inst = new Instruction("ACT_HOLD", RuleCategory.Action, "Hold Coin", new Directive(CoinAction.Hold));

        // Warmup JIT
        _ = engine.Resolve(inst, new ResolutionContext(session.Rules, 1));
        _ = controller.Snapshot;

        var sw = Stopwatch.StartNew();
        for (var frame = 0; frame < 1000; frame++)
        {
            var res = engine.Resolve(inst, new ResolutionContext(session.Rules, 1));
            Assert.NotNull(res.FinalDirective);
            var snap = controller.Snapshot;
            Assert.Equal(8, snap.ActiveRulesPanel.VisibleRules.Count);
        }
        sw.Stop();

        // 1,000 resolve+snapshot frames must complete well under 500ms (< 0.5ms/frame vs 16.6ms 60fps budget).
        Assert.True(sw.ElapsedMilliseconds < 500, $"1,000 frames took {sw.ElapsedMilliseconds} ms.");
    }

    [Fact]
    public void DisplaySpec_Supports1080pQhdAnd4K_AndRejectsPortrait()
    {
        Assert.True(DisplaySpec.IsSupported(1920, 1080));
        Assert.True(DisplaySpec.IsSupported(2560, 1440));
        Assert.True(DisplaySpec.IsSupported(3840, 2160));
        Assert.False(DisplaySpec.IsSupported(1080, 1920));
        Assert.False(DisplaySpec.IsSupported(1280, 720));
    }
}
