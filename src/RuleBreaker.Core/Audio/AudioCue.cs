namespace RuleBreaker.Core.Audio;

using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

public enum AudioBus
{
    Master,
    Music,
    Sfx,
    Ui,
}

/// <summary>
/// Complete GDD SFX catalog (GDD "AUDIO DESIGN", ~40 cues).
/// </summary>
public enum AudioCueKind
{
    // Instruction & Turn
    InstructionAppear,
    TurnBegin,

    // Decision
    CorrectDecision,
    WrongRealInstruction,
    WrongFakeInstructionFull,
    WrongFakeInstructionSoftened,
    TimerExpiry,

    // Timer
    TimerTick,
    TimerWarning20,
    TimerCritical10,

    // Card Acquisition
    RewardComboMilestone,
    RewardLevelCompletion,
    RewardRandomDrop,
    ShopPurchase,

    // Card Activation — Auto
    CardJoker,
    CardShield,

    // Card Activation — Manual
    CardFreeze,
    CardChaos,
    CardMirror,
    CardEcho,
    CardTimeWarp,
    CardRuleBomb,

    // Between-Turns Window
    ActivationWindowOpen,
    ActivationWindowClose,

    // Collection & Deck
    CardAddedToCollection,
    DeckSelectionConfirmed,
    CardConsumed,

    // Identifier & Modifier
    IdentifierActivated,
    IdentifierInverted,
    ModifierEngineFired,
    IgnoreActivated,

    // Streaming
    StreamingActivated,
    StreamingSpeedIncreased,

    // Difficulty & Progression
    DifficultySelected,
    DifficultyPenaltyTone,
    ComboBuild,
    BossRoundWarning,
    BossRoundStart,
}

public enum MusicMode
{
    TurnBasedTension,
    StreamingUrgency,
}

public sealed record AudioCue(
    AudioCueKind Kind,
    AudioBus Bus,
    double PitchScale = 1.0,
    double VolumeDb = 0.0);

public sealed record MusicState(
    MusicMode Mode,
    double TempoScale,
    double DifficultyIntensity,
    double TimerPressureIntensity);

public static class AudioCueCatalog
{
    public static IReadOnlyList<AudioCueKind> All { get; } = Enum.GetValues<AudioCueKind>();

    public static AudioBus BusFor(AudioCueKind kind) => kind switch
    {
        AudioCueKind.DeckSelectionConfirmed or AudioCueKind.DifficultySelected or AudioCueKind.ShopPurchase
            => AudioBus.Ui,
        _ => AudioBus.Sfx,
    };

    public static AudioCueKind ForCardEffect(CardEffectKind effect) => effect switch
    {
        CardEffectKind.Joker => AudioCueKind.CardJoker,
        CardEffectKind.Shield => AudioCueKind.CardShield,
        CardEffectKind.Freeze => AudioCueKind.CardFreeze,
        CardEffectKind.Chaos => AudioCueKind.CardChaos,
        CardEffectKind.Mirror => AudioCueKind.CardMirror,
        CardEffectKind.Echo => AudioCueKind.CardEcho,
        CardEffectKind.TimeWarp => AudioCueKind.CardTimeWarp,
        CardEffectKind.RuleBomb => AudioCueKind.CardRuleBomb,
        _ => throw new ArgumentOutOfRangeException(nameof(effect), effect, "Unknown card effect."),
    };

    public static AudioCueKind ForRewardSource(CardRewardSource source) => source switch
    {
        CardRewardSource.ComboMilestone => AudioCueKind.RewardComboMilestone,
        CardRewardSource.LevelCompletion => AudioCueKind.RewardLevelCompletion,
        CardRewardSource.BossCompletion => AudioCueKind.RewardLevelCompletion,
        CardRewardSource.RandomDrop => AudioCueKind.RewardRandomDrop,
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown reward source."),
    };
}
