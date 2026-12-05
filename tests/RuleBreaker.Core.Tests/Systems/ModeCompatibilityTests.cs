namespace RuleBreaker.Core.Tests.Systems;

using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;
using Xunit;

/// <summary>
/// Phase 7 mode policies and difficulty compatibility matrix (GDD principle 29,
/// "DIFFICULTY AND GAME MODE COMPATIBILITY", "GAME MODES", "BOSS ROUNDS").
/// </summary>
public class ModeCompatibilityTests
{
    private static Instruction ActionClick() =>
        new("ACT_CLICK", RuleCategory.Action, "Click Coin", new Directive(CoinAction.Click));

    private static Instruction TrapFake() =>
        new("TRP_CLICK_NOW", RuleCategory.Trap, "CLICK NOW", new Directive(CoinAction.Click), IsFakeByOrigin: true);

    private static void PlayTurn(GameSession session, Instruction instruction, CoinAction? input = null, bool expire = false)
    {
        session.ShowInstruction(instruction);
        session.OpenResponseWindow();
        if (expire)
            session.Advance(session.Timer.TotalSeconds + 0.01);
        else if (input is { } action)
            session.SubmitInput(action);
        else
            session.ConfirmNoInput();
        session.ResolveEvaluation();
        session.ResolveAutoCardCheck();
        session.CloseActivationWindow();
    }

    // ── compatibility matrix (20 cells) ────────────────────────────────────────
    [Theory]
    [InlineData(GameMode.Classic, Difficulty.Easy, true)]
    [InlineData(GameMode.Classic, Difficulty.Medium, true)]
    [InlineData(GameMode.Classic, Difficulty.Hard, true)]
    [InlineData(GameMode.Classic, Difficulty.Nightmare, true)]
    [InlineData(GameMode.Endless, Difficulty.Easy, true)]
    [InlineData(GameMode.Endless, Difficulty.Medium, true)]
    [InlineData(GameMode.Endless, Difficulty.Hard, true)]
    [InlineData(GameMode.Endless, Difficulty.Nightmare, true)]
    [InlineData(GameMode.Memory, Difficulty.Easy, true)]
    [InlineData(GameMode.Memory, Difficulty.Medium, true)]
    [InlineData(GameMode.Memory, Difficulty.Hard, true)]
    [InlineData(GameMode.Memory, Difficulty.Nightmare, false)]
    [InlineData(GameMode.Chaos, Difficulty.Easy, false)]
    [InlineData(GameMode.Chaos, Difficulty.Medium, true)]
    [InlineData(GameMode.Chaos, Difficulty.Hard, true)]
    [InlineData(GameMode.Chaos, Difficulty.Nightmare, true)]
    [InlineData(GameMode.Hardcore, Difficulty.Easy, false)]
    [InlineData(GameMode.Hardcore, Difficulty.Medium, true)]
    [InlineData(GameMode.Hardcore, Difficulty.Hard, true)]
    [InlineData(GameMode.Hardcore, Difficulty.Nightmare, true)]
    public void CompatibilityMatrix_MatchesTheGddTable(GameMode mode, Difficulty difficulty, bool expected)
    {
        Assert.Equal(expected, ModeRules.IsCompatible(mode, difficulty));

        if (!expected)
            Assert.Throws<ArgumentException>(() => SessionConfig.ForMode(mode, difficulty));
        else
            Assert.Equal(mode, SessionConfig.ForMode(mode, difficulty).GameMode);
    }

    // ── Memory Mode: +50% activation window ────────────────────────────────────
    [Fact]
    public void MemoryMode_ExtendsActivationWindowByFiftyPercent()
    {
        var config = SessionConfig.ForMode(GameMode.Memory, Difficulty.Medium);
        Assert.Equal(PacingMode.TurnBased, config.Mode);
        Assert.Equal(3.0, config.ActivationWindowSeconds);

        var session = new GameSession(config);
        session.ShowInstruction(ActionClick());
        session.OpenResponseWindow();
        session.SubmitInput(CoinAction.Click);
        session.ResolveEvaluation();
        session.ResolveAutoCardCheck();

        Assert.Equal(3.0, session.ActivationWindowTotalSeconds);
    }

    // ── Hardcore Mode: 1 life, expiry fatal, Medium fake = combo reset only ───
    [Fact]
    public void HardcoreMode_StartsWithOneLife_AndEndsOnExpiryAcrossAllAllowedTiers()
    {
        foreach (var difficulty in ModeRules.AllowedDifficulties(GameMode.Hardcore))
        {
            var session = new GameSession(SessionConfig.ForMode(GameMode.Hardcore, difficulty));
            Assert.Equal(1, session.Run.Lives);

            PlayTurn(session, ActionClick(), expire: true);

            Assert.True(session.IsGameOver);
            Assert.Equal(0, session.Run.Lives);
        }
    }

    [Fact]
    public void HardcoreMode_MediumFakeMistakeResetsComboWithoutEndingRun_HardEndsRun()
    {
        var medium = new GameSession(SessionConfig.ForMode(GameMode.Hardcore, Difficulty.Medium));
        PlayTurn(medium, ActionClick(), CoinAction.Click);
        Assert.Equal(1, medium.Run.ConsecutiveCorrect);

        PlayTurn(medium, TrapFake(), CoinAction.Click);
        Assert.False(medium.IsGameOver);
        Assert.Equal(1, medium.Run.Lives);
        Assert.Equal(0, medium.Run.ConsecutiveCorrect);

        var hard = new GameSession(SessionConfig.ForMode(GameMode.Hardcore, Difficulty.Hard));
        PlayTurn(hard, TrapFake(), CoinAction.Click);
        Assert.True(hard.IsGameOver);
        Assert.Equal(0, hard.Run.Lives);
    }

    [Fact]
    public void HardcoreMode_StreamsOnlyDuringBossRounds()
    {
        var session = new GameSession(SessionConfig.ForMode(GameMode.Hardcore, Difficulty.Hard, turnsPerTier: 10));

        PlayTurn(session, ActionClick(), CoinAction.Click);
        Assert.Equal(PacingMode.TurnBased, session.EffectivePacingMode);
        Assert.Null(session.StreamingSpeed);
        Assert.False(session.Hud.IsBossRound);

        session.EnterBossRound();
        session.ShowInstruction(ActionClick());
        Assert.Equal(PacingMode.Streaming, session.EffectivePacingMode);
        Assert.Equal(StreamingSpeed.Slow, session.StreamingSpeed);
        Assert.True(session.Hud.IsBossRound);

        session.OpenResponseWindow();
        session.SubmitInput(CoinAction.Click);
        session.ResolveEvaluation();
        session.ResolveAutoCardCheck();
        session.CloseActivationWindow();

        session.ExitBossRound();
        session.ShowInstruction(ActionClick());
        Assert.Equal(PacingMode.TurnBased, session.EffectivePacingMode);
        Assert.Null(session.StreamingSpeed);
        Assert.False(session.Hud.IsBossRound);
    }

    // ── Endless & Chaos: streaming & Nightmare higher starting rate ────────────
    [Fact]
    public void NightmareStreaming_StartsAtMediumAndEscalatesToMaximum()
    {
        var session = new GameSession(SessionConfig.ForMode(GameMode.Endless, Difficulty.Nightmare, turnsPerTier: 10));

        session.ShowInstruction(ActionClick());
        Assert.Equal(StreamingSpeed.Medium, session.StreamingSpeed);
        Assert.Equal(1.5, session.Context!.LevelBaseSeconds * 0.5 > 0 ? TimerTable.StreamingSeconds(StreamingSpeed.Medium, Difficulty.Nightmare) : 0);

        session.OpenResponseWindow();
        Assert.Equal(1.5, session.Timer.TotalSeconds);
        session.SubmitInput(CoinAction.Click);
        session.ResolveEvaluation();
        session.ResolveAutoCardCheck();
        session.CloseActivationWindow();

        for (var t = 2; t <= 11; t++)
            PlayTurn(session, ActionClick(), CoinAction.Click);

        Assert.Equal(StreamingSpeed.Fast, session.StreamingSpeed);

        for (var t = 12; t <= 21; t++)
            PlayTurn(session, ActionClick(), CoinAction.Click);

        Assert.Equal(StreamingSpeed.Maximum, session.StreamingSpeed);
    }

    [Fact]
    public void EndlessMode_DropRateIncreasesAtHigherScores()
    {
        var baseRate = ModeRules.DropRateForScore(GameMode.Endless, 0);
        var midRate = ModeRules.DropRateForScore(GameMode.Endless, 5000);
        var highRate = ModeRules.DropRateForScore(GameMode.Endless, 50000);

        Assert.True(midRate > baseRate);
        Assert.True(highRate >= midRate);
        Assert.True(highRate <= ModeRules.EndlessMaxDropRate);
        Assert.Equal(baseRate, ModeRules.DropRateForScore(GameMode.Classic, 50000));
    }

    [Fact]
    public void HudSnapshot_ReportsGameModeAndBossRoundState()
    {
        var session = new GameSession(SessionConfig.ForMode(GameMode.Chaos, Difficulty.Medium));
        var hud = session.Hud;

        Assert.Equal(GameMode.Chaos, hud.GameMode);
        Assert.Equal(PacingMode.Streaming, hud.Mode);
        Assert.False(hud.IsBossRound);
    }
}
