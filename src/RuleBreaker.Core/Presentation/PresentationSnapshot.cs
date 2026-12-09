namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Input;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

public sealed record LifeIconState(int Index, bool IsActive, ColorRgb Color);

public sealed record ShortcutHint(string KeyLabel, string ActionLabel, UiCommand Command);

/// <summary>
/// Complete immutable presentation snapshot consumed by Godot scenes on each
/// frame (plan architecture rule 4: presentation reads snapshots, never mutates
/// core state directly).
/// </summary>
public sealed record PresentationSnapshot(
    HudSnapshot Hud,
    IReadOnlyList<LifeIconState> LifeIcons,
    TimerVisualState Timer,
    InstructionCardViewModel? CurrentCard,
    ActiveRulesPanelViewModel ActiveRulesPanel,
    IReadOnlyList<LoadoutSlotViewModel> LoadoutSlots,
    IReadOnlyList<ActiveRule> EchoChoices,
    double ComboGlowIntensity,
    ColorRgb ComboColor,
    bool IsActivationWindowOpen,
    double ActivationWindowRemainingSeconds,
    double ActivationWindowTotalSeconds,
    PenaltyPreviewTooltip? PenaltyTooltip,
    bool IsHudVisible,
    bool IsRuleLogOpen,
    IReadOnlyList<ShortcutHint> ShortcutBar,
    bool IsRecapOpen = false,
    LastTurnRecap? LastTurnRecap = null,
    string? ScreenText = null)
{
    public static IReadOnlyList<ShortcutHint> DefaultShortcutBar { get; } = new[]
    {
        new ShortcutHint("Esc", "Pause", UiCommand.PauseMenu),
        new ShortcutHint("Tab", "Rules", UiCommand.ToggleRuleLog),
        new ShortcutHint("F1", "Settings", UiCommand.OpenSettings),
        new ShortcutHint("F2", "Hide HUD", UiCommand.ToggleHud),
        new ShortcutHint("R", "Recap", UiCommand.ShowReplay),
    };

    public static PresentationSnapshot Capture(
        GameSession session,
        CardSession? cardSession = null,
        IReadOnlyList<CardDefinition>? initialLoadout = null,
        bool isHudVisible = true,
        bool isRuleLogOpen = false,
        bool isRecapOpen = false,
        LastTurnRecap? lastTurnRecap = null)
    {
        ArgumentNullException.ThrowIfNull(session);

        var hud = session.Hud;
        var lifeIcons = new List<LifeIconState>(hud.MaxLives);
        for (var i = 0; i < hud.MaxLives; i++)
        {
            var active = i < hud.Lives;
            lifeIcons.Add(new LifeIconState(i, active, active ? ThemePalette.Gold : ThemePalette.MutedGrey));
        }

        var currentCard = session.Instruction is { } inst
            ? InstructionCardViewModel.From(
                inst, session.Resolution, session.Rules, session.Memory, session.ScreenValue, session.TurnNumber)
            : null;

        var rulesPanel = ActiveRulesPanelViewModel.Build(session.Rules, session.TurnNumber);
        var activationOpen = session.Phase == TurnPhase.ActivationWindow;

        var slots = cardSession is not null
            ? LoadoutSlotViewModel.BuildSlots(
                initialLoadout ?? cardSession.Loadout.Cards,
                cardSession.Loadout,
                activationOpen)
            : LoadoutSlotViewModel.BuildSlots(Array.Empty<CardDefinition>(), CardLoadout.Empty, activationOpen);

        var comboIntensity = hud.Multiplier switch
        {
            >= 5 => 1.0,
            >= 3 => 0.75,
            >= 2 => 0.50,
            _ => 0.25,
        };

        return new PresentationSnapshot(
            Hud: hud,
            LifeIcons: lifeIcons,
            Timer: TimerVisualState.Capture(session),
            CurrentCard: currentCard,
            ActiveRulesPanel: rulesPanel,
            LoadoutSlots: slots,
            EchoChoices: cardSession?.EchoChoices ?? session.ExpiredRules,
            ComboGlowIntensity: comboIntensity,
            ComboColor: ThemePalette.Gold,
            IsActivationWindowOpen: activationOpen,
            ActivationWindowRemainingSeconds: session.ActivationWindowRemainingSeconds,
            ActivationWindowTotalSeconds: session.ActivationWindowTotalSeconds,
            PenaltyTooltip: PenaltyPreviewTooltip.For(hud.Difficulty, currentCard),
            IsHudVisible: isHudVisible,
            IsRuleLogOpen: isRuleLogOpen,
            ShortcutBar: DefaultShortcutBar,
            IsRecapOpen: isRecapOpen,
            LastTurnRecap: lastTurnRecap,
            ScreenText: session.ScreenText);
    }
}
