namespace RuleBreaker.Core.Tests.Levels;

using RuleBreaker.Core.Levels;
using RuleBreaker.Core.Model;
using Xunit;

public class LevelAuthoringTests
{
    private static IReadOnlyList<RuleDefinition> LoadLibrary()
    {
        var rules = TestPaths.LoadLibrary(out var errors);
        Assert.Empty(errors);
        return rules;
    }

    [Fact]
    public void AllExampleLevels_LoadAndPassLevelValidator()
    {
        var rules = LoadLibrary();
        var levelsDir = Path.Combine(TestPaths.RepoRoot, "data", "levels");
        var files = Directory.GetFiles(levelsDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();

        Assert.True(files.Length >= 5);

        var levels = LevelLoader.LoadAll(files, out var loadErrors);
        Assert.Empty(loadErrors);

        foreach (var level in levels)
        {
            var errors = LevelValidator.Validate(level, rules);
            Assert.True(errors.Count == 0, $"Level {level.LevelId}: {string.Join("; ", errors)}");
        }
    }

    [Fact]
    public void Validator_RejectsTierGatingViolation_AndNonAuthoredMode()
    {
        var rules = LoadLibrary();

        var tooDeep = new LevelScript(
            LevelId: 3,
            Mode: GameMode.Classic,
            BaseTimerSec: 6.0,
            Script: new[] { new LevelTurnEntry(1, new[] { "MOD_LIE_NEXT" }) });

        var depthErrors = LevelValidator.Validate(tooDeep, rules);
        Assert.Contains(depthErrors, e => e.Contains("depth", StringComparison.OrdinalIgnoreCase));

        var endless = new LevelScript(
            LevelId: 1,
            Mode: GameMode.Endless,
            BaseTimerSec: 6.0,
            Script: new[] { new LevelTurnEntry(1, new[] { "ACT_CLICK" }) });

        var modeErrors = LevelValidator.Validate(endless, rules);
        Assert.Contains(modeErrors, e => e.Contains("procedural", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validator_RejectsR6BlueTrapViolation_AndMemoryRecallBeforeStore()
    {
        var rules = LoadLibrary().ToList();
        rules.Add(new RuleDefinition(
            "TRP_BLUE_TEST",
            RuleCategory.Trap,
            "BLUE TRAP",
            new Directive(CoinAction.Click),
            IsFakeByOrigin: true,
            IntroDepth: 5,
            Visual: new VisualMetadata(BorderBlue: true)));

        var blueTrapLevel = new LevelScript(
            LevelId: 80,
            Mode: GameMode.Classic,
            BaseTimerSec: 5.0,
            Script: new[]
            {
                new LevelTurnEntry(1, new[] { "MOD_TRUST_BLUE" }),
                new LevelTurnEntry(2, new[] { "TRP_BLUE_TEST" }),
            });

        var r6Errors = LevelValidator.Validate(blueTrapLevel, rules);
        Assert.Contains(r6Errors, e => e.Contains("R-6", StringComparison.OrdinalIgnoreCase));

        var recallFirst = new LevelScript(
            LevelId: 55,
            Mode: GameMode.Memory,
            BaseTimerSec: 6.0,
            Script: new[] { new LevelTurnEntry(1, new[] { "MEM_CLICK_ODD" }) });

        var memErrors = LevelValidator.Validate(recallFirst, rules);
        Assert.Contains(memErrors, e => e.Contains("Memory recall", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void LevelSessionRunner_PlaysFullLevel_AndSupportsJumpToTurn()
    {
        var rules = LoadLibrary();
        var levelPath = Path.Combine(TestPaths.RepoRoot, "data", "levels", "level_015.json");
        Assert.True(LevelLoader.TryLoadFile(levelPath, out var level, out var loadErrors));
        Assert.Empty(loadErrors);

        var runner = new LevelSessionRunner(level!, rules, Difficulty.Medium);
        runner.JumpToTurn(3);

        Assert.Equal(2, runner.Session.TurnNumber);
        Assert.False(runner.IsCompleted);

        while (!runner.IsCompleted)
        {
            runner.PlayNextTurn(res => res.FinalDirective!.Action);
            Assert.True(runner.Session.Outcome!.IsCorrect);
        }

        Assert.Equal(6, runner.Session.TurnNumber);
        Assert.True(runner.IsCompleted);
    }

    [Fact]
    public void LevelSessionRunner_BossRoundSwitchesToStreaming()
    {
        var rules = LoadLibrary();
        var bossPath = Path.Combine(TestPaths.RepoRoot, "data", "levels", "level_010_boss.json");
        Assert.True(LevelLoader.TryLoadFile(bossPath, out var bossLevel, out _));

        var runner = new LevelSessionRunner(bossLevel!, rules, Difficulty.Hard);
        Assert.True(runner.Session.IsBossRound);
        Assert.Equal(PacingMode.Streaming, runner.Session.EffectivePacingMode);

        runner.PlayNextTurn(res => res.FinalDirective!.Action);
        Assert.Equal(StreamingSpeed.Slow, runner.Session.StreamingSpeed);
        Assert.True(runner.Session.Outcome!.IsCorrect);
    }
}
