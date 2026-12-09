namespace RuleBreaker.Core.Audio;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

/// <summary>
/// Pure-core audio event router (plan §6 Phase 10). Maps simulation events
/// (turns, timer thresholds, outcomes, cards, identifiers, streaming, boss
/// rounds) to typed <see cref="AudioCue"/>s and dynamic <see cref="MusicState"/>.
/// </summary>
public sealed class AudioDirector
{
    private readonly List<AudioCue> _queue = [];
    private int _warnedTurn;
    private int _criticalTurn;
    private int _lastTickTurn;
    private int _lastTickSecond;
    private StreamingSpeed? _lastSpeed;
    private bool _wasWindowOpen;

    public void Emit(AudioCueKind kind, double pitchScale = 1.0, double volumeDb = 0.0) =>
        _queue.Add(new AudioCue(kind, AudioCueCatalog.BusFor(kind), pitchScale, volumeDb));

    public void OnTurnStarted(GameSession session, ResolutionResult? resolution = null)
    {
        ArgumentNullException.ThrowIfNull(session);

        Emit(AudioCueKind.TurnBegin);
        Emit(AudioCueKind.InstructionAppear);

        if (session.EffectivePacingMode == PacingMode.Streaming)
        {
            if (_lastSpeed is null)
                Emit(AudioCueKind.StreamingActivated);
            else if (session.StreamingSpeed is { } spd && spd > _lastSpeed)
                Emit(AudioCueKind.StreamingSpeedIncreased);

            _lastSpeed = session.StreamingSpeed;
        }
        else
        {
            _lastSpeed = null;
        }

        if (resolution is not null)
        {
            if (resolution.IsIgnored)
                Emit(AudioCueKind.IgnoreActivated);

            if (resolution.WasInvertedMechanically)
                Emit(AudioCueKind.ModifierEngineFired);
        }

        if (session.Instruction?.ModifierSubType == ModifierSubType.Identifier)
        {
            Emit(session.Instruction.InversionKind is InversionKind.Lie or InversionKind.Reverse
                ? AudioCueKind.IdentifierInverted
                : AudioCueKind.IdentifierActivated);
        }
    }

    public void OnTimerUpdated(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Phase != TurnPhase.ResponseWindow) return;

        var timer = session.Timer;
        var currentSecond = (int)Math.Ceiling(timer.RemainingSeconds);
        if (_lastTickTurn != session.TurnNumber)
        {
            _lastTickTurn = session.TurnNumber;
            _lastTickSecond = currentSecond;
        }
        else if (currentSecond < _lastTickSecond && currentSecond > 0)
        {
            _lastTickSecond = currentSecond;
            Emit(AudioCueKind.TimerTick, pitchScale: 1.0 + (1.0 - timer.FractionRemaining) * 0.18, volumeDb: -6.0);
        }

        if (timer.IsCritical && _criticalTurn != session.TurnNumber)
        {
            _criticalTurn = session.TurnNumber;
            Emit(AudioCueKind.TimerCritical10);
        }
        else if (timer.IsWarning && _warnedTurn != session.TurnNumber)
        {
            _warnedTurn = session.TurnNumber;
            Emit(AudioCueKind.TimerWarning20);
        }
    }

    public void OnSettlement(TurnSettlement settlement, Difficulty difficulty)
    {
        ArgumentNullException.ThrowIfNull(settlement);

        if (settlement.AbsorbedByAutoCard)
        {
            var isShield = settlement.AbsorbedByCardId?.Contains("SHIELD", StringComparison.OrdinalIgnoreCase) ?? false;
            Emit(isShield ? AudioCueKind.CardShield : AudioCueKind.CardJoker);
            Emit(AudioCueKind.CardConsumed);
            return;
        }

        if (settlement.Kind == TurnOutcomeKind.Correct)
        {
            Emit(AudioCueKind.CorrectDecision);
            if (settlement.ComboCount >= 2)
                Emit(AudioCueKind.ComboBuild, pitchScale: 1.0 + Math.Min(0.4, settlement.ComboCount * 0.02));
            return;
        }

        if (settlement.Kind == TurnOutcomeKind.TimerExpiry)
        {
            Emit(AudioCueKind.TimerExpiry);
            Emit(AudioCueKind.DifficultyPenaltyTone);
            return;
        }

        // IncorrectAction: Real vs Fake (softened on Easy/Medium)
        if (settlement.SourceTrace == SourceTrace.FakeOrigin)
        {
            Emit(difficulty is Difficulty.Easy or Difficulty.Medium
                ? AudioCueKind.WrongFakeInstructionSoftened
                : AudioCueKind.WrongFakeInstructionFull);
        }
        else
        {
            Emit(AudioCueKind.WrongRealInstruction);
        }

        Emit(AudioCueKind.DifficultyPenaltyTone);
    }

    public void OnCardPlayed(CardEffectResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (!result.Applied) return;

        Emit(AudioCueCatalog.ForCardEffect(result.Card.Effect));
        Emit(AudioCueKind.CardConsumed);
    }

    public void OnRewardGranted(CardReward reward)
    {
        ArgumentNullException.ThrowIfNull(reward);
        Emit(AudioCueCatalog.ForRewardSource(reward.Source));
        Emit(AudioCueKind.CardAddedToCollection);
    }

    public void SyncActivationWindow(bool isOpen)
    {
        if (isOpen && !_wasWindowOpen)
            Emit(AudioCueKind.ActivationWindowOpen);
        else if (!isOpen && _wasWindowOpen)
            Emit(AudioCueKind.ActivationWindowClose);

        _wasWindowOpen = isOpen;
    }

    public void OnChaosEvent(ChaosEventKind kind)
    {
        Emit(AudioCueKind.CardChaos, pitchScale: 0.92);

        switch (kind)
        {
            case ChaosEventKind.SpeedSpike:
                Emit(AudioCueKind.StreamingSpeedIncreased);
                break;
            case ChaosEventKind.IdentifierSwap:
                Emit(AudioCueKind.IdentifierInverted);
                break;
            case ChaosEventKind.RuleBurst:
            case ChaosEventKind.RestrictionStorm:
                Emit(AudioCueKind.ModifierEngineFired);
                break;
        }
    }

    public MusicState ComputeMusicState(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var isStreaming = session.EffectivePacingMode == PacingMode.Streaming;
        var tempo = session.StreamingSpeed switch
        {
            StreamingSpeed.Slow => 1.05,
            StreamingSpeed.Medium => 1.15,
            StreamingSpeed.Fast => 1.28,
            StreamingSpeed.Maximum => 1.42,
            _ => 1.0,
        };

        var diffIntensity = session.Config.Difficulty switch
        {
            Difficulty.Easy => 0.25,
            Difficulty.Medium => 0.50,
            Difficulty.Hard => 0.75,
            Difficulty.Nightmare => 1.00,
            _ => 0.50,
        };

        var timerPressure = session.Phase == TurnPhase.ResponseWindow
            ? 1.0 - session.Timer.FractionRemaining
            : 0.0;

        return new MusicState(
            Mode: isStreaming ? MusicMode.StreamingUrgency : MusicMode.TurnBasedTension,
            TempoScale: tempo,
            DifficultyIntensity: diffIntensity,
            TimerPressureIntensity: Math.Clamp(timerPressure, 0.0, 1.0));
    }

    public AudioCue[] ReadCues()
    {
        if (_queue.Count == 0) return Array.Empty<AudioCue>();
        var items = _queue.ToArray();
        _queue.Clear();
        return items;
    }
}
