namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Game.Theme;

/// <summary>
/// Full PC widescreen HUD matching the GDD layout (1920x1080 minimum, scales to QHD/4K):
///   Top bar: Score, Difficulty badge, Turn counter, Lives, Pacing badge
///   Left panel: Active Rules (prioritized, amber countdowns), Modifier Engine, Identifier Status
///   Center: Floating Instruction Card, Response Timer Bar, Easy/Medium Penalty Preview Tooltip
///   Right panel: 3-slot Session Loadout (glow/dim) + Gold Combo Meter
///   Bottom bar: Activation Window Indicator + Keyboard Shortcut Bar
///   F2 toggles full HUD visibility.
/// </summary>
public partial class HudView : CanvasLayer
{
    private Control _root = null!;
    private Label _scoreLabel = null!;
    private Label _difficultyLabel = null!;
    private Label _turnLabel = null!;
    private Label _livesLabel = null!;
    private Label _pacingLabel = null!;

    private VBoxContainer _rulesList = null!;
    private Label _overflowLabel = null!;
    private Label _modifierStatusLabel = null!;
    private Label _identifierStatusLabel = null!;

    private ProgressBar _timerBar = null!;
    private StyleBoxFlat _timerFill = null!;
    private PanelContainer _screenTextPanel = null!;
    private Label _screenTextLabel = null!;
    private PanelContainer _tooltipPanel = null!;
    private Label _tooltipLabel = null!;

    private readonly Button[] _slotButtons = new Button[LoadoutSlotViewModel.MaxSlots];
    private Label _comboLabel = null!;

    private Label _activationIndicatorLabel = null!;
    private Label _shortcutBarLabel = null!;
    private Label _toastLabel = null!;
    private float _toastTimer;
    private PanelContainer _ruleLogOverlay = null!;
    private Label _ruleLogBody = null!;
    private bool _cardHovered;

    public bool TooltipEnabled { get; set; } = true;
    public InstructionCardView CardView { get; private set; } = null!;

    public event Action<int>? LoadoutSlotClicked;

    public override void _Ready()
    {
        _root = new MarginContainer();
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.AddThemeConstantOverride("margin_left", 24);
        _root.AddThemeConstantOverride("margin_right", 24);
        _root.AddThemeConstantOverride("margin_top", 18);
        _root.AddThemeConstantOverride("margin_bottom", 18);
        AddChild(_root);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 12);
        _root.AddChild(outer);

        BuildTopBar(outer);
        BuildMiddleArea(outer);
        BuildBottomBar(outer);
        BuildRuleLogOverlay();
    }

    public void SetMenuMode(bool inMenu) => _root.Visible = !inMenu;

    public void Render(PresentationSnapshot snapshot)
    {
        _root.Visible = snapshot.IsHudVisible;
        if (!snapshot.IsHudVisible) return;

        var hud = snapshot.Hud;
        _scoreLabel.Text = $"SCORE: {hud.Score}";
        var bossTag = hud.IsBossRound ? "BOSS · " : string.Empty;
        _difficultyLabel.Text = $"[{bossTag}{hud.GameMode.ToString().ToUpperInvariant()} · {hud.Difficulty.ToString().ToUpperInvariant()}]";
        _difficultyLabel.AddThemeColorOverride("font_color", hud.IsBossRound ? GameTheme.BrightRed : GameTheme.White);
        _turnLabel.Text = $"TURN {hud.TurnNumber}";

        var activeLives = new string('●', hud.Lives);
        var spentLives = new string('○', hud.SpentLives);
        _livesLabel.Text = $"LIVES {activeLives}{spentLives}";

        _pacingLabel.Text = hud.StreamingSpeed is { } spd
            ? $"STREAMING: {spd.ToString().ToUpperInvariant()}"
            : "TURN-BASED";

        RenderLeftPanel(snapshot.ActiveRulesPanel);
        CardView.Render(snapshot.CurrentCard);
        RenderScreenText(snapshot.ScreenText);
        RenderTimer(snapshot.Timer);
        RenderTooltip(snapshot.PenaltyTooltip);
        RenderLoadout(snapshot.LoadoutSlots);

        _comboLabel.Text = $"COMBO {hud.ComboCount}  ({hud.Multiplier}x)";
        _comboLabel.Modulate = new Color(1f, 1f, 1f, (float)(0.55 + 0.45 * snapshot.ComboGlowIntensity));

        _activationIndicatorLabel.Text = snapshot.IsActivationWindowOpen
            ? $"ACTIVATION WINDOW OPEN ({snapshot.ActivationWindowRemainingSeconds:0.0}s) — Click a Manual Card"
            : "ACTIVATION WINDOW CLOSED";
        _activationIndicatorLabel.AddThemeColorOverride(
            "font_color",
            snapshot.IsActivationWindowOpen ? GameTheme.Gold : GameTheme.MutedGrey);

        _shortcutBarLabel.Text = string.Join("   |   ", snapshot.ShortcutBar.Select(s => $"[{s.KeyLabel}] {s.ActionLabel}"));

        _ruleLogOverlay.Visible = snapshot.IsRuleLogOpen;
        if (snapshot.IsRuleLogOpen)
        {
            _ruleLogBody.Text = snapshot.ActiveRulesPanel.AllRules.Count == 0
                ? "No active rules."
                : string.Join("\n", snapshot.ActiveRulesPanel.AllRules.Select(r =>
                    $"#{r.ActivationOrder}  {r.Text}" + (r.RemainingTurns is { } rem ? $"  [{rem}T]" : string.Empty)));
        }
    }

    private void BuildTopBar(VBoxContainer outer)
    {
        var bar = new HBoxContainer();
        bar.AddThemeConstantOverride("separation", 24);
        outer.AddChild(bar);

        _scoreLabel = MakeLabel(24, GameTheme.White);
        _difficultyLabel = MakeLabel(20, GameTheme.White);
        _turnLabel = MakeLabel(24, GameTheme.Amber);
        _livesLabel = MakeLabel(24, GameTheme.Gold);
        _pacingLabel = MakeLabel(18, GameTheme.Amber);
        _pacingLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _pacingLabel.HorizontalAlignment = HorizontalAlignment.Right;

        bar.AddChild(_scoreLabel);
        bar.AddChild(_difficultyLabel);
        bar.AddChild(_turnLabel);
        bar.AddChild(_livesLabel);
        bar.AddChild(_pacingLabel);
    }

    private void BuildMiddleArea(VBoxContainer outer)
    {
        var row = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 24);
        outer.AddChild(row);

        // Left: Active Rules Panel
        var leftPanel = MakePanel(360);
        row.AddChild(leftPanel);
        var leftBox = new VBoxContainer();
        leftBox.AddThemeConstantOverride("separation", 8);
        leftPanel.AddChild(leftBox);

        leftBox.AddChild(MakeLabel(18, GameTheme.White, "ACTIVE RULES"));
        _rulesList = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _rulesList.AddThemeConstantOverride("separation", 6);
        leftBox.AddChild(_rulesList);

        _overflowLabel = MakeLabel(14, GameTheme.Amber);
        leftBox.AddChild(_overflowLabel);

        _modifierStatusLabel = MakeLabel(15, GameTheme.Purple);
        leftBox.AddChild(_modifierStatusLabel);

        _identifierStatusLabel = MakeLabel(15, GameTheme.Blue);
        leftBox.AddChild(_identifierStatusLabel);

        // Center: Card + Timer Bar + Tooltip
        var centerBox = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Alignment = BoxContainer.AlignmentMode.End,
        };
        centerBox.AddThemeConstantOverride("separation", 16);
        row.AddChild(centerBox);

        var cardHolder = new CenterContainer { SizeFlagsVertical = Control.SizeFlags.ShrinkBegin };
        var cardMargin = new MarginContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        cardMargin.AddThemeConstantOverride("margin_top", 36);
        cardMargin.AddChild(cardHolder);
        centerBox.AddChild(cardMargin);
        CardView = new InstructionCardView();
        CardView.HoverChanged += hovered => _cardHovered = hovered;
        cardHolder.AddChild(CardView);

        _screenTextPanel = MakePanel(260);
        _screenTextPanel.Visible = false;
        _screenTextLabel = MakeLabel(20, GameTheme.Amber);
        _screenTextLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _screenTextPanel.AddChild(_screenTextLabel);
        var screenTextHolder = new CenterContainer();
        screenTextHolder.AddChild(_screenTextPanel);
        centerBox.AddChild(screenTextHolder);

        _tooltipPanel = MakePanel(420);
        _tooltipPanel.Visible = false;
        _tooltipLabel = MakeLabel(14, GameTheme.White);
        _tooltipLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _tooltipPanel.AddChild(_tooltipLabel);
        centerBox.AddChild(_tooltipPanel);

        _timerBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 1,
            Value = 1,
            ShowPercentage = false,
            CustomMinimumSize = new Vector2(520, 18),
        };
        _timerFill = new StyleBoxFlat { BgColor = GameTheme.Amber, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };
        _timerBar.AddThemeStyleboxOverride("fill", _timerFill);
        centerBox.AddChild(_timerBar);

        // Right: Session Loadout + Combo Meter
        var rightPanel = MakePanel(300);
        row.AddChild(rightPanel);
        var rightBox = new VBoxContainer();
        rightBox.AddThemeConstantOverride("separation", 10);
        rightPanel.AddChild(rightBox);

        rightBox.AddChild(MakeLabel(18, GameTheme.White, "SESSION LOADOUT"));
        for (var i = 0; i < LoadoutSlotViewModel.MaxSlots; i++)
        {
            var slotIndex = i;
            var btn = new Button
            {
                CustomMinimumSize = new Vector2(260, 56),
                Text = "EMPTY SLOT",
            };
            btn.Pressed += () => LoadoutSlotClicked?.Invoke(slotIndex);
            _slotButtons[i] = btn;
            rightBox.AddChild(btn);
        }

        _comboLabel = MakeLabel(24, GameTheme.Gold, "COMBO 0 (1x)");
        _comboLabel.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _comboLabel.VerticalAlignment = VerticalAlignment.Bottom;
        rightBox.AddChild(_comboLabel);

        _toastLabel = MakeLabel(14, GameTheme.Gold);
        _toastLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _toastLabel.Visible = false;
        rightBox.AddChild(_toastLabel);
    }

    public void ShowToast(string message, float durationSec = 2.8f)
    {
        _toastLabel.Text = message;
        _toastLabel.Visible = true;
        _toastTimer = durationSec;
    }

    public override void _Process(double delta)
    {
        if (_toastTimer > 0f)
        {
            _toastTimer = Math.Max(0f, _toastTimer - (float)delta);
            if (_toastTimer <= 0f) _toastLabel.Visible = false;
        }
    }

    private void BuildBottomBar(VBoxContainer outer)
    {
        var bar = new HBoxContainer();
        outer.AddChild(bar);

        _activationIndicatorLabel = MakeLabel(16, GameTheme.MutedGrey);
        _shortcutBarLabel = MakeLabel(14, GameTheme.White);
        _shortcutBarLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _shortcutBarLabel.HorizontalAlignment = HorizontalAlignment.Right;

        bar.AddChild(_activationIndicatorLabel);
        bar.AddChild(_shortcutBarLabel);
    }

    private void BuildRuleLogOverlay()
    {
        _ruleLogOverlay = MakePanel(620);
        _ruleLogOverlay.Visible = false;
        _ruleLogOverlay.SetAnchorsPreset(Control.LayoutPreset.Center);
        var box = new VBoxContainer();
        _ruleLogOverlay.AddChild(box);
        box.AddChild(MakeLabel(20, GameTheme.White, "RULE LOG [TAB]"));
        _ruleLogBody = MakeLabel(15, GameTheme.White);
        box.AddChild(_ruleLogBody);
        _root.AddChild(_ruleLogOverlay);
    }

    private void RenderLeftPanel(ActiveRulesPanelViewModel panel)
    {
        foreach (var child in _rulesList.GetChildren())
            child.QueueFree();

        foreach (var rule in panel.VisibleRules)
        {
            var line = new HBoxContainer();
            var orderLbl = MakeLabel(14, GameTheme.ToGodot(rule.TagColor), $"#{rule.ActivationOrder}");
            var textLbl = MakeLabel(15, GameTheme.White, rule.Text);
            textLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            textLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            line.AddChild(orderLbl);
            line.AddChild(textLbl);

            if (rule.RemainingTurns is { } rem)
                line.AddChild(MakeLabel(14, GameTheme.Amber, $"[{rem}T]"));

            _rulesList.AddChild(line);
        }

        _overflowLabel.Visible = panel.OverflowCount > 0;
        _overflowLabel.Text = $"+{panel.OverflowCount} more active (press Tab)";

        _modifierStatusLabel.Text = panel.ModifierStatus.IsParityInverted
            ? $"MODIFIER ENGINE: INVERTED ({panel.ModifierStatus.ActiveInversionCount})"
            : $"MODIFIER ENGINE: NORMAL ({panel.ModifierStatus.ActiveInversionCount})";

        _identifierStatusLabel.AddThemeColorOverride("font_color", GameTheme.ToGodot(panel.IdentifierStatus.StatusColor));
        _identifierStatusLabel.Text = panel.IdentifierStatus.HasActiveIdentifier
            ? (panel.IdentifierStatus.IsInverted
                ? $"IDENTIFIER INVERTED: {panel.IdentifierStatus.ActiveIdentifierText}"
                : $"IDENTIFIER: {panel.IdentifierStatus.ActiveIdentifierText}")
            : "IDENTIFIER: NONE";
    }

    private void RenderTimer(TimerVisualState timer)
    {
        _timerBar.Value = timer.FractionRemaining;
        _timerBar.CustomMinimumSize = new Vector2(520, timer.IsBolder ? 26 : 18);
        _timerFill.BgColor = GameTheme.ToGodot(timer.BarColor);
    }

    private void RenderScreenText(string? screenText)
    {
        var hasText = !string.IsNullOrWhiteSpace(screenText);
        _screenTextPanel.Visible = hasText;
        if (hasText)
            _screenTextLabel.Text = $"SCREEN: {screenText}";
    }

    private void RenderTooltip(PenaltyPreviewTooltip? tooltip)
    {
        _tooltipPanel.Visible = TooltipEnabled && _cardHovered && tooltip is not null;
        if (tooltip is not null)
            _tooltipLabel.Text = $"{tooltip.Title}: {tooltip.Body}";
    }

    private void RenderLoadout(IReadOnlyList<LoadoutSlotViewModel> slots)
    {
        for (var i = 0; i < _slotButtons.Length && i < slots.Count; i++)
        {
            var slot = slots[i];
            var btn = _slotButtons[i];
            btn.Disabled = !slot.IsClickable;
            btn.Text = !slot.IsOccupied
                ? "EMPTY SLOT"
                : slot.IsConsumed
                    ? $"{slot.CardName} (USED)"
                    : $"{slot.CardName} [{slot.Activation}]";
            btn.AddThemeColorOverride("font_color", GameTheme.ToGodot(slot.TextColor));
        }
    }

    private static PanelContainer MakePanel(float minWidth)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(minWidth, 0) };
        panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(GameTheme.NearBlack.R, GameTheme.NearBlack.G, GameTheme.NearBlack.B, 0.88f),
            BorderColor = GameTheme.MutedGrey,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            ContentMarginLeft = 14,
            ContentMarginRight = 14,
            ContentMarginTop = 12,
            ContentMarginBottom = 12,
        });
        return panel;
    }

    private static Label MakeLabel(int fontSize, Color color, string text = "")
    {
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
