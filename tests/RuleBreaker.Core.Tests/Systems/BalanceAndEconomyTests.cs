namespace RuleBreaker.Core.Tests.Systems;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Levels;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;
using Xunit;

public class BalanceAndEconomyTests
{
    [Fact]
    public void BalanceManifest_MatchesPinnedCardAndContentValues()
    {
        var cards = TestPaths.LoadCardLibrary(out var err);
        Assert.Empty(err);

        var freeze = cards.Single(c => c.Effect == CardEffectKind.Freeze);
        var warp = cards.Single(c => c.Effect == CardEffectKind.TimeWarp);

        Assert.Equal(BalanceManifest.V1.FreezeTurns, freeze.DurationTurns);
        Assert.Equal(BalanceManifest.V1.TimeWarpTurns, warp.DurationTurns);
        Assert.Equal(BalanceManifest.V1.TimeWarpFactor, warp.TimerFactor);
        Assert.Equal(100, BalanceManifest.V1.BaseScorePerCorrect);

        // Verify boss cadence every 10 levels (10, 20, ..., 100) exists in data/levels.
        var levelsDir = Path.Combine(TestPaths.RepoRoot, "data", "levels");
        var allLevels = LevelLoader.LoadAll(Directory.GetFiles(levelsDir, "*.json"), out var lvlErr);
        Assert.Empty(lvlErr);
        for (var bossId = BalanceManifest.V1.BossCadenceLevels; bossId <= 100; bossId += BalanceManifest.V1.BossCadenceLevels)
        {
            var boss = allLevels.Single(l => l.LevelId == bossId);
            Assert.NotNull(boss.Boss);
            Assert.True(boss.Boss!.Enabled);
        }
    }

    [Fact]
    public void PlaytestMatrix_SpotChecksEveryCompatibleModeAndDifficulty()
    {
        var rules = TestPaths.LoadLibrary(out _);
        var level1Path = Path.Combine(TestPaths.RepoRoot, "data", "levels", "level_001.json");
        Assert.True(LevelLoader.TryLoadFile(level1Path, out var level1, out _));

        foreach (var mode in ModeRules.All)
        {
            foreach (var difficulty in ModeRules.AllowedDifficulties(mode))
            {
                var config = SessionConfig.ForMode(mode, difficulty);
                var session = new GameSession(config);

                if (ModeRules.UsesProceduralGeneration(mode))
                {
                    var driver = new ProceduralSessionDriver(
                        session,
                        new ProceduralRuleGenerator(rules, random: new Random(42)),
                        random: new Random(42));

                    for (var t = 0; t < 5; t++)
                    {
                        driver.PlayTurn(g => g.SimulatedResolution.FinalDirective!.Action);
                        Assert.True(session.Outcome!.IsCorrect);
                    }
                }
                else
                {
                    var runner = new LevelSessionRunner(level1!, rules, difficulty);
                    while (!runner.IsCompleted)
                    {
                        runner.PlayNextTurn(res => res.FinalDirective!.Action);
                        Assert.True(runner.Session.Outcome!.IsCorrect);
                    }
                }
            }
        }
    }

    [Fact]
    public void CardEconomy_BalancesEarnedCurrencyAgainstShopPrices()
    {
        var m = BalanceManifest.V1;
        // Two level completions pay for a Common card; one Boss + two milestones pay for a Rare card.
        Assert.True(m.LevelCompletionReward * 2 >= m.CommonCardPrice);
        Assert.True(m.BossRoundReward + m.MilestoneReward * 2 >= m.RareCardPrice);
        Assert.True(m.RareCardPrice > m.CommonCardPrice);
        Assert.InRange(m.BaseRandomDropRate, 0.01, 0.10);
    }

    [Fact]
    public void BalanceTelemetry_IsOptInAndCapturesMetricsOnlyWhenEnabled()
    {
        var disabled = new BalanceTelemetry(enabled: false);
        var enabled = new BalanceTelemetry(enabled: true);

        var correct = new TurnSettlement(
            TurnOutcomeKind.Correct, SourceTrace.Real, PenaltyKind.None, PenaltyKind.None,
            false, false, null, 100, 100, 1, 1, ComboMilestone.None, 3, false);
        var fake = new TurnSettlement(
            TurnOutcomeKind.IncorrectAction, SourceTrace.FakeOrigin, PenaltyKind.Full, PenaltyKind.Full,
            false, false, null, 0, 100, 0, 1, ComboMilestone.None, 2, false);

        disabled.RecordTurn(correct, 0.75);
        disabled.RecordCardActivated();
        Assert.Equal(0, disabled.TurnsPlayed);
        Assert.Equal(0, disabled.CardsActivated);

        enabled.RecordTurn(correct, 0.80);
        enabled.RecordTurn(fake, 0.40);
        enabled.RecordCardActivated();

        var summary = enabled.Summarize(GameMode.Endless, Difficulty.Hard, 100);
        Assert.Equal(2, summary.TurnsPlayed);
        Assert.Equal(1, summary.CorrectCount);
        Assert.Equal(1, summary.FakeMistakes);
        Assert.Equal(1, summary.CardsActivated);
        Assert.Equal(0.60, summary.AverageRemainingTimerFraction);
        Assert.Contains("\"turnsPlayed\":", enabled.ToJson(GameMode.Endless, Difficulty.Hard, 100));
    }
}
