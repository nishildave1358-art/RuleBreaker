namespace RuleBreaker.Core.Tests.Audio;

using RuleBreaker.Core.Audio;
using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;
using Xunit;

public class AudioDirectorTests
{
    [Fact]
    public void EveryCueKind_MapsToValidBus_AndAll8CardsAnd4RewardsMap()
    {
        foreach (var cue in AudioCueCatalog.All)
        {
            var bus = AudioCueCatalog.BusFor(cue);
            Assert.True(Enum.IsDefined(bus));
        }

        foreach (var effect in Enum.GetValues<CardEffectKind>())
            Assert.True(Enum.IsDefined(AudioCueCatalog.ForCardEffect(effect)));

        foreach (var source in Enum.GetValues<CardRewardSource>())
            Assert.True(Enum.IsDefined(AudioCueCatalog.ForRewardSource(source)));
    }

    [Fact]
    public void FakeMistake_PlaysSoftenedCueOnEasyAndMedium_FullCueOnHardAndNightmare()
    {
        var director = new AudioDirector();

        var easyFake = new TurnSettlement(
            TurnOutcomeKind.IncorrectAction, SourceTrace.FakeOrigin, PenaltyKind.None, PenaltyKind.None,
            false, false, null, 0, 0, 0, 1, ComboMilestone.None, 3, false);
        director.OnSettlement(easyFake, Difficulty.Easy);
        Assert.Contains(director.ReadCues(), c => c.Kind == AudioCueKind.WrongFakeInstructionSoftened);

        var hardFake = easyFake with { Penalty = PenaltyKind.Full, PenaltyBeforeAbsorption = PenaltyKind.Full };
        director.OnSettlement(hardFake, Difficulty.Hard);
        Assert.Contains(director.ReadCues(), c => c.Kind == AudioCueKind.WrongFakeInstructionFull);
    }

    [Fact]
    public void TimerThresholds_FireOncePerTurnAt20And10Percent()
    {
        var director = new AudioDirector();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Endless, Difficulty.Medium));
        session.ShowInstruction(new Instruction("ACT_CLICK", RuleCategory.Action, "Click", new Directive(CoinAction.Click)));
        session.OpenResponseWindow(); // 5.0s

        session.Advance(4.05); // 19% -> Warning20
        director.OnTimerUpdated(session);
        director.OnTimerUpdated(session); // second call same turn must not duplicate
        var warnCues = director.ReadCues();
        Assert.Single(warnCues, c => c.Kind == AudioCueKind.TimerWarning20);

        session.Advance(0.50); // 9% -> Critical10
        director.OnTimerUpdated(session);
        director.OnTimerUpdated(session);
        var critCues = director.ReadCues();
        Assert.Single(critCues, c => c.Kind == AudioCueKind.TimerCritical10);
    }

    [Fact]
    public void IdentifierInversion_EmitsDistinctCue_AndMusicScalesWithModeAndDifficulty()
    {
        var director = new AudioDirector();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Endless, Difficulty.Nightmare));

        var normalId = new Instruction("MOD_TRUST_BLUE", RuleCategory.Modifier, "Only Trust Blue", null,
            ModifierSubType: ModifierSubType.Identifier, IdentifierMode: IdentifierMode.TrustOnly,
            Visual: new VisualMetadata(BorderBlue: true));
        session.ShowInstruction(normalId);
        director.OnTurnStarted(session);
        Assert.Contains(director.ReadCues(), c => c.Kind == AudioCueKind.IdentifierActivated);

        session.OpenResponseWindow();
        var music = director.ComputeMusicState(session);
        Assert.Equal(MusicMode.StreamingUrgency, music.Mode);
        Assert.Equal(1.0, music.DifficultyIntensity);
        Assert.True(music.TempoScale > 1.0);

        session.ConfirmNoInput();
        session.ResolveEvaluation();
        session.ResolveAutoCardCheck();
        director.SyncActivationWindow(true);
        Assert.Contains(director.ReadCues(), c => c.Kind == AudioCueKind.ActivationWindowOpen);
        session.CloseActivationWindow();
        director.SyncActivationWindow(false);
        Assert.Contains(director.ReadCues(), c => c.Kind == AudioCueKind.ActivationWindowClose);

        var invertedId = normalId with { InversionKind = InversionKind.Lie };
        session.ShowInstruction(invertedId);
        director.OnTurnStarted(session);
        Assert.Contains(director.ReadCues(), c => c.Kind == AudioCueKind.IdentifierInverted);
    }

    [Fact]
    public void OnChaosEvent_EmitsAudioCueForEveryChaosEvent()
    {
        var director = new AudioDirector();
        foreach (var kind in Enum.GetValues<ChaosEventKind>())
        {
            director.OnChaosEvent(kind);
            var cues = director.ReadCues();
            Assert.Contains(cues, c => c.Kind == AudioCueKind.CardChaos);
        }
    }

    [Fact]
    public void TimerTick_EmitsOncePerElapsedSecondBoundary()
    {
        var director = new AudioDirector();
        var session = new GameSession(SessionConfig.ForMode(GameMode.Classic, Difficulty.Medium));
        session.ShowInstruction(new Instruction("ACT_CLICK", RuleCategory.Action, "Click", new Directive(CoinAction.Click)));
        session.OpenResponseWindow(); // 5.0s

        // Initial check at start of turn initializes tick state without emitting.
        director.OnTimerUpdated(session);
        Assert.DoesNotContain(director.ReadCues(), c => c.Kind == AudioCueKind.TimerTick);

        // Crossing 5s -> 4s boundary emits one TimerTick.
        session.Advance(1.1);
        director.OnTimerUpdated(session);
        director.OnTimerUpdated(session); // same second bucket must not duplicate
        Assert.Single(director.ReadCues(), c => c.Kind == AudioCueKind.TimerTick);
    }
}
