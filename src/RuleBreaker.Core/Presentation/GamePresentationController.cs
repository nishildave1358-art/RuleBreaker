namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Input;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

/// <summary>
/// Presentation-side coordinator bridging <see cref="GameSession"/>,
/// <see cref="CardSession"/>, <see cref="SessionInputAdapter"/>, and
/// <see cref="KeyboardShortcuts"/> into immutable <see cref="PresentationSnapshot"/>
/// reads and typed <see cref="VfxCue"/> events (plan architecture rule 4).
/// </summary>
public sealed class GamePresentationController
{
    private readonly List<VfxCue> _vfxQueue = [];
    private readonly IReadOnlyList<CardDefinition> _initialLoadout;
    private double _elapsedSeconds;

    public GamePresentationController(
        GameSession session,
        CardSession? cardSession = null,
        GestureRecognizer? recognizer = null)
    {
        Session = session ?? throw new ArgumentNullException(nameof(session));
        CardSession = cardSession;
        Input = new SessionInputAdapter(session, recognizer);
        _initialLoadout = cardSession?.Loadout.Cards.ToArray() ?? Array.Empty<CardDefinition>();
    }

    public GameSession Session { get; }
    public CardSession? CardSession { get; }
    public SessionInputAdapter Input { get; }

    public bool IsHudVisible { get; private set; } = true;
    public bool IsRuleLogOpen { get; private set; }
    public bool IsRecapOpen { get; private set; }
    public LastTurnRecap? LastRecap { get; private set; }

    public PresentationSnapshot Snapshot =>
        PresentationSnapshot.Capture(
            Session, CardSession, _initialLoadout, IsHudVisible, IsRuleLogOpen, IsRecapOpen, LastRecap);

    public void PointerDown(double x, double y)
    {
        if (Session.IsPaused) return;
        Input.PointerDown(x, y, _elapsedSeconds);
        ResolveCompletedResponseIfReady();
    }

    public void PointerMove(double x, double y)
    {
        if (Session.IsPaused) return;
        Input.PointerMove(x, y, _elapsedSeconds);
        ResolveCompletedResponseIfReady();
    }

    public void PointerUp(double x, double y)
    {
        if (Session.IsPaused) return;
        Input.PointerUp(x, y, _elapsedSeconds);
        ResolveCompletedResponseIfReady();
    }

    /// <summary>Advance presentation clock, gesture timer, and session loop.</summary>
    public void Update(double deltaSeconds)
    {
        if (deltaSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), deltaSeconds, "Delta time cannot be negative.");
        if (Session.IsPaused || deltaSeconds == 0) return;

        _elapsedSeconds += deltaSeconds;
        Input.AdvanceTo(_elapsedSeconds);
        Session.Advance(deltaSeconds);
        ResolveCompletedResponseIfReady();
    }

    /// <summary>Handle a UI-only keyboard shortcut (principles 51–52).</summary>
    public UiCommand? HandleKeyboardShortcut(KeyboardShortcut shortcut)
    {
        var command = KeyboardShortcuts.CommandFor(shortcut);
        switch (command)
        {
            case UiCommand.ToggleHud:
                IsHudVisible = !IsHudVisible;
                break;
            case UiCommand.ToggleRuleLog:
                IsRuleLogOpen = !IsRuleLogOpen;
                break;
            case UiCommand.ShowReplay:
                IsRecapOpen = !IsRecapOpen;
                break;
            case UiCommand.PauseMenu:
                if (Session.IsPaused) Session.Resume();
                else Session.Pause();
                break;
        }

        return command;
    }

    /// <summary>Click one of the three loadout slots during the Activation Window.</summary>
    public CardEffectResult? ActivateLoadoutSlot(int slotIndex, string? targetRuleId = null)
    {
        if (CardSession is null) return null;

        var slots = Snapshot.LoadoutSlots;
        if (slotIndex < 0 || slotIndex >= slots.Count) return null;

        var slot = slots[slotIndex];
        if (!slot.IsClickable || slot.CardId is null) return null;

        var result = CardSession.PlayManual(slot.CardId, targetRuleId);
        if (result.Applied)
            _vfxQueue.Add(VfxCue.FromCardEffect(result.Card.Effect));

        return result;
    }

    public VfxCue[] ReadVfxCues()
    {
        if (_vfxQueue.Count == 0) return Array.Empty<VfxCue>();
        var items = _vfxQueue.ToArray();
        _vfxQueue.Clear();
        return items;
    }

    public CoinFeedback[] ReadCoinFeedback() => Input.ReadFeedback();

    private void ResolveCompletedResponseIfReady()
    {
        if (Session.Phase != TurnPhase.Evaluation) return;

        Session.ResolveEvaluation();

        if (CardSession is not null)
            CardSession.ResolveAutoCardCheck();
        else
            Session.ResolveAutoCardCheck();

        if (Session.LastSettlement is { } settlement)
        {
            _vfxQueue.Add(VfxCue.FromSettlement(settlement));
            LastRecap = LastTurnRecap.Capture(Session);
        }

        if (Snapshot.ActiveRulesPanel.IdentifierStatus.IsInverted)
            _vfxQueue.Add(new VfxCue(VfxCueKind.IdentifierInversionShift, ThemePalette.BrightRed, "IDENTIFIER INVERTED"));
    }
}
