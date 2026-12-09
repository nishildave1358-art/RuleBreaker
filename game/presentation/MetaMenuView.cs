namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Leaderboards;
using RuleBreaker.Core.Meta;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;
using RuleBreaker.Game.Theme;

/// <summary>
/// Full clickable Godot UI for all Phase 11 meta screens (Main Menu, Mode
/// Select, Difficulty Select with compatibility-matrix greying, Level Select
/// 1–100, Pre-Session Deck Selection, Collection, Shop, and F1 Settings), plus
/// Pause, Game Over, and R-key Last-Turn Recap overlays.
/// </summary>
public partial class MetaMenuView : CanvasLayer
{
    public const string SettingAudioMuted = "audioMuted";
    public const string SettingPenaltyTooltip = "penaltyTooltip";
    public const string SettingBalanceTelemetry = "balanceTelemetry";

    private PanelContainer _panel = null!;
    private Label _title = null!;
    private Label _subtitle = null!;
    private ScrollContainer _scroll = null!;
    private VBoxContainer _content = null!;
    private DisplayLayoutProfile _displayProfile = DisplayLayoutProfile.FromViewport(DisplaySpec.MinimumWidth, DisplaySpec.MinimumHeight);
    private string? _notice;

    public event Action? StartRunRequested;
    public event Action? RestartRequested;
    public event Action? ResumeRequested;
    public event Action? MainMenuRequested;
    public event Action<string>? SettingToggled;
    public event Action<string>? UiCueRequested;
    public event Action<CardDefinition>? RewardCardChosen;
    public event Action<string?>? EchoTargetChosen;
    public event Action<GameMode, Difficulty>? LeaderboardRequested;

    public override void _Ready()
    {
        _panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(820, 600),
            Visible = false,
        };
        _panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        _panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(GameTheme.NearBlack.R, GameTheme.NearBlack.G, GameTheme.NearBlack.B, 0.97f),
            BorderColor = GameTheme.Gold,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = 28,
            ContentMarginRight = 28,
            ContentMarginTop = 22,
            ContentMarginBottom = 22,
        });
        AddChild(_panel);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 12);
        _panel.AddChild(outer);

        _title = MakeLabel(26, GameTheme.Gold, HorizontalAlignment.Center);
        outer.AddChild(_title);

        _subtitle = MakeLabel(15, GameTheme.Amber, HorizontalAlignment.Center);
        _subtitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        outer.AddChild(_subtitle);

        _scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(760, 440),
        };
        outer.AddChild(_scroll);

        _content = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _content.AddThemeConstantOverride("separation", 10);
        _scroll.AddChild(_content);
    }

    public void HideOverlay() => _panel.Visible = false;

    public void SetDisplayProfile(DisplayLayoutProfile profile) => _displayProfile = profile;

    public void SetNotice(string? notice) => _notice = notice;

    public void RenderScreen(MetaController meta, bool inActiveRun = false)
    {
        ArgumentNullException.ThrowIfNull(meta);

        if (meta.CurrentScreen == MetaScreen.InGame)
        {
            _panel.Visible = false;
            return;
        }

        _panel.Visible = true;
        ClearContent();

        switch (meta.CurrentScreen)
        {
            case MetaScreen.MainMenu:
                RenderMainMenu(meta);
                break;
            case MetaScreen.ModeSelect:
                RenderModeSelect(meta);
                break;
            case MetaScreen.DifficultySelect:
                RenderDifficultySelect(meta);
                break;
            case MetaScreen.LevelSelect:
                RenderLevelSelect(meta);
                break;
            case MetaScreen.DeckSelect:
                RenderDeckSelect(meta);
                break;
            case MetaScreen.Collection:
                RenderCollection(meta);
                break;
            case MetaScreen.Shop:
                RenderShop(meta);
                break;
            case MetaScreen.Settings:
                RenderSettings(meta, inActiveRun);
                break;
            default:
                RenderMainMenu(meta);
                break;
        }

        FocusFirstButton();
    }

    public void ShowRecap(LastTurnRecap? recap, bool visible)
    {
        if (!visible)
        {
            _panel.Visible = false;
            return;
        }

        _panel.Visible = true;
        ClearContent();
        _title.Text = "LAST TURN RECAP [R]";
        _subtitle.Text = "Snapshot of the most recently evaluated turn";

        var text = recap is null
            ? "No evaluated turn yet."
            : $"Turn #{recap.TurnNumber}: {recap.InstructionText}\n" +
              $"Active Rules: {(recap.ActiveRuleTexts.Count == 0 ? "None" : string.Join(", ", recap.ActiveRuleTexts))}\n" +
              $"Resolved Directive: {recap.ResolvedAction}\n" +
              $"Your Action: {recap.PlayerAction}\n" +
              $"Outcome: {recap.OutcomeKind} (Penalty: {recap.Penalty}, +{recap.ScoreAwarded} pts)" +
              (recap.AbsorbedByCardId is not null ? $"\nAbsorbed By: {recap.AbsorbedByCardId}" : string.Empty);

        var body = MakeLabel(16, GameTheme.White);
        body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        body.Text = text;
        _content.AddChild(body);
    }

    public void ShowPause()
    {
        _panel.Visible = true;
        ClearContent();
        _title.Text = "PAUSED [ESC]";
        _subtitle.Text = "Timers, streaming, and rule countdowns are frozen.";

        AddActionButton("RESUME [ESC]", () => ResumeRequested?.Invoke(), GameTheme.Gold);
        AddActionButton("SETTINGS [F1]", () => SettingToggled?.Invoke("openSettings"));
        AddActionButton("RESTART RUN", () => RestartRequested?.Invoke());
        AddActionButton("MAIN MENU", () => MainMenuRequested?.Invoke());
        FocusFirstButton();
    }

    public void ShowGameOver(int finalScore, int turnsSurvived, bool cleared, GameMode mode, Difficulty difficulty, CardReward? pendingChoice = null, int currencyAwarded = 0)
    {
        _panel.Visible = true;
        ClearContent();
        _title.Text = cleared ? "LEVEL COMPLETE!" : "GAME OVER";
        _title.AddThemeColorOverride("font_color", cleared ? GameTheme.Gold : GameTheme.BrightRed);
        _subtitle.Text = $"Final Score: {finalScore}   ·   Turns Survived: {turnsSurvived}" +
            (currencyAwarded > 0 ? $"   ·   +{currencyAwarded} Currency" : string.Empty);

        if (pendingChoice is { IsChoice: true })
        {
            _content.AddChild(MakeLabel(16, GameTheme.Gold, "CHOOSE YOUR REWARD CARD:"));
            foreach (var card in pendingChoice.Offered)
            {
                var picked = card;
                AddActionButton(
                    $"PICK: {card.Name} [{card.Rarity} · {card.Activation}] — {card.Description}",
                    () => RewardCardChosen?.Invoke(picked),
                    GameTheme.Gold);
            }
            FocusFirstButton();
            return;
        }

        AddActionButton("PLAY AGAIN [ENTER]", () => RestartRequested?.Invoke(), GameTheme.Gold);
        AddActionButton("VIEW LEADERBOARDS", () => LeaderboardRequested?.Invoke(mode, difficulty), GameTheme.Amber);
        AddActionButton("MAIN MENU", () => MainMenuRequested?.Invoke());
        FocusFirstButton();
    }

    public void ShowLeaderboards(
        GameMode mode,
        Difficulty difficulty,
        IReadOnlyList<LeaderboardEntry> entries,
        int pendingQueueCount = 0)
    {
        _panel.Visible = true;
        ClearContent();
        _title.AddThemeColorOverride("font_color", GameTheme.Gold);
        _title.Text = $"LEADERBOARDS — {mode.ToString().ToUpperInvariant()} · {difficulty.ToString().ToUpperInvariant()}";
        _subtitle.Text = pendingQueueCount > 0
            ? $"Per-tier isolated rankings (principle 33) · {pendingQueueCount} pending upload(s)"
            : "Per-tier isolated rankings (principle 33 — tiers never mix)";

        var modeRow = new HBoxContainer();
        modeRow.AddThemeConstantOverride("separation", 6);
        foreach (var m in ModeRules.All)
        {
            var pickedMode = m;
            var btn = new Button { Text = m.ToString() };
            btn.AddThemeColorOverride("font_color", m == mode ? GameTheme.Gold : GameTheme.White);
            btn.Pressed += () =>
            {
                var nextDiff = ModeRules.IsCompatible(pickedMode, difficulty)
                    ? difficulty
                    : ModeRules.AllowedDifficulties(pickedMode)[0];
                LeaderboardRequested?.Invoke(pickedMode, nextDiff);
            };
            modeRow.AddChild(btn);
        }
        _content.AddChild(modeRow);

        var diffRow = new HBoxContainer();
        diffRow.AddThemeConstantOverride("separation", 6);
        foreach (var d in DifficultyRules.All)
        {
            var pickedDiff = d;
            var compat = ModeRules.IsCompatible(mode, d);
            var btn = new Button { Text = d.ToString(), Disabled = !compat };
            btn.AddThemeColorOverride("font_color", !compat ? GameTheme.MutedGrey : d == difficulty ? GameTheme.Gold : GameTheme.White);
            btn.Pressed += () => LeaderboardRequested?.Invoke(mode, pickedDiff);
            diffRow.AddChild(btn);
        }
        _content.AddChild(diffRow);

        if (entries.Count == 0)
        {
            _content.AddChild(MakeLabel(16, GameTheme.MutedGrey, "No runs recorded on this board yet."));
        }
        else
        {
            foreach (var entry in entries)
            {
                var color = entry.Rank == 1 ? GameTheme.Gold : GameTheme.White;
                _content.AddChild(MakeLabel(16, color, $"#{entry.Rank}   {entry.PlayerName}   —   {entry.Score} pts"));
            }
        }

        AddActionButton("BACK TO MAIN MENU", () => MainMenuRequested?.Invoke());
        FocusFirstButton();
    }

    public void ShowMilestoneChoice(CardReward reward)
    {
        _panel.Visible = true;
        ClearContent();
        _title.AddThemeColorOverride("font_color", GameTheme.Gold);
        _title.Text = "30+ COMBO MILESTONE!";
        _subtitle.Text = "Pick one Rare card to add to your permanent collection:";

        foreach (var card in reward.Offered)
        {
            var picked = card;
            AddActionButton(
                $"PICK: {card.Name} [{card.Activation}] — {card.Description}",
                () => RewardCardChosen?.Invoke(picked),
                GameTheme.Gold);
        }
        FocusFirstButton();
    }

    public void ShowEchoPicker(IReadOnlyList<ActiveRule> expiredRules)
    {
        _panel.Visible = true;
        ClearContent();
        _title.AddThemeColorOverride("font_color", GameTheme.Purple);
        _title.Text = "ECHO: RESURRECT AN EXPIRED RULE";
        _subtitle.Text = "Choose one expired rule to bring back with a fresh duration:";

        foreach (var rule in expiredRules.GroupBy(r => r.Instruction.RuleId, StringComparer.OrdinalIgnoreCase).Select(g => g.Last()))
        {
            var id = rule.Instruction.RuleId;
            AddActionButton(
                $"{rule.Instruction.Text} ({rule.Instruction.Category})",
                () => EchoTargetChosen?.Invoke(id),
                GameTheme.Amber);
        }

        AddActionButton("CANCEL (DO NOT CONSUME ECHO)", () => EchoTargetChosen?.Invoke(null), GameTheme.MutedGrey);
        FocusFirstButton();
    }

    // ── Meta Screens ────────────────────────────────────────────────────────────
    private void RenderMainMenu(MetaController meta)
    {
        _title.AddThemeColorOverride("font_color", GameTheme.Gold);
        _title.Text = "RULEBREAKER: THE COIN PARADOX";

        var levelLabel = ModeRules.UsesProceduralGeneration(meta.SelectedMode)
            ? "Procedural"
            : $"Level {meta.SelectedLevelId} (Unlocked 1–{meta.UnlockedLevelMax})";
        _subtitle.Text =
            $"{meta.SelectedMode} · {meta.SelectedDifficulty} · {levelLabel} · Currency: {meta.Collection.Currency} · Deck: {meta.SelectedDeck.Count}/3";

        if (!string.IsNullOrWhiteSpace(_notice))
        {
            var noticeLbl = MakeLabel(14, GameTheme.BrightRed, HorizontalAlignment.Center);
            noticeLbl.Text = _notice;
            noticeLbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _content.AddChild(noticeLbl);
            _notice = null;
        }

        AddActionButton("PLAY", () => StartRunRequested?.Invoke(), GameTheme.Gold);
        AddActionButton($"MODE SELECT ({meta.SelectedMode})", () => { meta.NavigateTo(MetaScreen.ModeSelect); RenderScreen(meta); });
        AddActionButton($"DIFFICULTY SELECT ({meta.SelectedDifficulty})", () => { meta.NavigateTo(MetaScreen.DifficultySelect); RenderScreen(meta); });
        AddActionButton($"LEVEL SELECT ({levelLabel})", () => { meta.NavigateTo(MetaScreen.LevelSelect); RenderScreen(meta); });
        AddActionButton($"DECK SELECT ({meta.SelectedDeck.Count}/3)", () => { meta.NavigateTo(MetaScreen.DeckSelect); RenderScreen(meta); });
        AddActionButton($"COLLECTION ({meta.Collection.TotalCopies} cards)", () => { meta.NavigateTo(MetaScreen.Collection); RenderScreen(meta); });
        AddActionButton($"SHOP (Currency: {meta.Collection.Currency})", () => { meta.NavigateTo(MetaScreen.Shop); RenderScreen(meta); });
        AddActionButton("LEADERBOARDS", () => { meta.NavigateTo(MetaScreen.Leaderboards); LeaderboardRequested?.Invoke(meta.SelectedMode, meta.SelectedDifficulty); });
        AddActionButton("SETTINGS [F1]", () => { meta.NavigateTo(MetaScreen.Settings); RenderScreen(meta); });
    }

    private void RenderModeSelect(MetaController meta)
    {
        _title.Text = "MODE SELECT";
        _subtitle.Text = $"Current Mode: {meta.SelectedMode}";

        var descriptions = new Dictionary<GameMode, string>
        {
            [GameMode.Classic] = "Turn-Based · Hand-crafted Levels 1–100 + Boss Rounds",
            [GameMode.Endless] = "Streaming (escalating) · Procedural generator · Score drops",
            [GameMode.Memory] = "Turn-Based · +50% Activation Window · No Nightmare",
            [GameMode.Chaos] = "Streaming · Procedural + R-11 Random Events · No Easy",
            [GameMode.Hardcore] = "1 Life · Expiry fatal · Boss-only streaming · No Easy",
        };

        foreach (var mode in ModeRules.All)
        {
            var selected = mode == meta.SelectedMode ? " [SELECTED]" : string.Empty;
            AddActionButton(
                $"{mode}{selected} — {descriptions[mode]}",
                () =>
                {
                    meta.SelectMode(mode);
                    meta.NavigateTo(MetaScreen.DifficultySelect);
                    RenderScreen(meta);
                },
                mode == meta.SelectedMode ? GameTheme.Gold : GameTheme.White);
        }

        AddActionButton("BACK TO MAIN MENU", () => { meta.NavigateTo(MetaScreen.MainMenu); RenderScreen(meta); });
    }

    private void RenderDifficultySelect(MetaController meta)
    {
        _title.Text = $"DIFFICULTY SELECT ({meta.SelectedMode})";
        _subtitle.Text = "Incompatible Mode × Difficulty combinations are disabled per GDD.";

        foreach (var tier in DifficultyRules.All)
        {
            var compatible = ModeRules.IsCompatible(meta.SelectedMode, tier);
            var mult = tier.Multiplier();
            var label = compatible
                ? $"{tier} ({mult:0.0}x Timer){(tier == meta.SelectedDifficulty ? " [SELECTED]" : string.Empty)}"
                : $"{tier} ({mult:0.0}x) — INCOMPATIBLE WITH {meta.SelectedMode.ToString().ToUpperInvariant()}";

            var btn = AddActionButton(
                label,
                () =>
                {
                    meta.TrySelectDifficulty(tier);
                    RenderScreen(meta);
                },
                compatible ? (tier == meta.SelectedDifficulty ? GameTheme.Gold : GameTheme.White) : GameTheme.MutedGrey);

            btn.Disabled = !compatible;
        }

        AddActionButton("BACK TO MAIN MENU", () => { meta.NavigateTo(MetaScreen.MainMenu); RenderScreen(meta); });
    }

    private void RenderLevelSelect(MetaController meta)
    {
        _title.Text = "LEVEL SELECT (1–100)";
        _subtitle.Text = $"Unlocked up to Level {meta.UnlockedLevelMax} · Selected: Level {meta.SelectedLevelId}";

        var grid = new GridContainer { Columns = 10 };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        _content.AddChild(grid);

        for (var lvl = 1; lvl <= 100; lvl++)
        {
            var levelId = lvl;
            var unlocked = levelId <= meta.UnlockedLevelMax;
            var isBoss = levelId % 10 == 0;
            var isSelected = levelId == meta.SelectedLevelId;

            var btn = new Button
            {
                Text = isBoss ? $"B{levelId}" : levelId.ToString(),
                CustomMinimumSize = new Vector2(66, 38),
                Disabled = !unlocked,
            };
            btn.AddThemeColorOverride(
                "font_color",
                !unlocked
                    ? GameTheme.MutedGrey
                    : isSelected
                        ? GameTheme.Gold
                        : isBoss
                            ? GameTheme.Amber
                            : GameTheme.White);

            btn.Pressed += () =>
            {
                if (meta.TrySelectLevel(levelId))
                    RenderScreen(meta);
            };
            grid.AddChild(btn);
        }

        AddActionButton("PLAY SELECTED LEVEL", () => StartRunRequested?.Invoke(), GameTheme.Gold);
        AddActionButton("BACK TO MAIN MENU", () => { meta.NavigateTo(MetaScreen.MainMenu); RenderScreen(meta); });
    }

    private void RenderDeckSelect(MetaController meta)
    {
        _title.Text = $"PRE-SESSION DECK ({meta.SelectedDeck.Count}/{CardLoadout.MaxSlots})";
        _subtitle.Text = "Select up to 3 cards from your collection. Unused cards return after the run.";

        var loadoutHeader = MakeLabel(16, GameTheme.Gold);
        loadoutHeader.Text = "CURRENT LOADOUT:";
        _content.AddChild(loadoutHeader);

        if (meta.SelectedDeck.Count == 0)
        {
            _content.AddChild(MakeLabel(14, GameTheme.MutedGrey, "  (No cards selected)"));
        }
        else
        {
            for (var i = 0; i < meta.SelectedDeck.Count; i++)
            {
                var idx = i;
                var id = meta.SelectedDeck[i];
                var def = meta.CardLibrary.FirstOrDefault(c => c.Id == id);
                AddActionButton($"Slot {i + 1}: {def?.Name ?? id} — [REMOVE]", () =>
                {
                    var next = meta.SelectedDeck.ToList();
                    next.RemoveAt(idx);
                    meta.SetDeck(next);
                    UiCueRequested?.Invoke("deckConfirmed");
                    RenderScreen(meta);
                }, GameTheme.Amber);
            }
        }

        var ownedHeader = MakeLabel(16, GameTheme.White);
        ownedHeader.Text = "OWNED CARDS:";
        _content.AddChild(ownedHeader);

        foreach (var card in meta.CardLibrary)
        {
            var owned = meta.Collection.CountOf(card.Id);
            var slotted = meta.SelectedDeck.Count(id => string.Equals(id, card.Id, StringComparison.OrdinalIgnoreCase));
            var canAdd = meta.SelectedDeck.Count < CardLoadout.MaxSlots && slotted < owned;

            var btn = AddActionButton(
                $"{card.Name} [{card.Activation}] · Owned: {owned} · Slotted: {slotted} — {(canAdd ? "+ ADD" : owned == 0 ? "NONE OWNED" : "MAX/SLOTTED")}",
                () =>
                {
                    var next = meta.SelectedDeck.ToList();
                    next.Add(card.Id);
                    meta.SetDeck(next);
                    UiCueRequested?.Invoke("deckConfirmed");
                    RenderScreen(meta);
                },
                canAdd ? GameTheme.White : GameTheme.MutedGrey);
            btn.Disabled = !canAdd;
        }

        AddActionButton("CLEAR DECK", () => { meta.SetDeck(Array.Empty<string>()); RenderScreen(meta); });
        AddActionButton("BACK TO MAIN MENU", () => { meta.NavigateTo(MetaScreen.MainMenu); RenderScreen(meta); });
    }

    private void RenderCollection(MetaController meta)
    {
        _title.Text = "CARD COLLECTION";
        _subtitle.Text = $"Distinct Owned: {meta.Collection.DistinctCards}/{meta.CardLibrary.Count} · Total Copies: {meta.Collection.TotalCopies}";

        foreach (var card in meta.CardLibrary)
        {
            var owned = meta.Collection.CountOf(card.Id);
            var lbl = MakeLabel(15, owned > 0 ? GameTheme.White : GameTheme.MutedGrey);
            lbl.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            lbl.Text = $"{card.Name} (x{owned}) [{card.Activation} · {card.Rarity}] — {card.Description} (FX: {card.VisualCue})";
            _content.AddChild(lbl);
        }

        AddActionButton("BACK TO MAIN MENU", () => { meta.NavigateTo(MetaScreen.MainMenu); RenderScreen(meta); });
    }

    private void RenderShop(MetaController meta)
    {
        _title.Text = "CARD SHOP (EARNED CURRENCY ONLY)";
        _subtitle.Text = $"Available Balance: {meta.Collection.Currency}";

        foreach (var card in meta.CardLibrary)
        {
            var price = CurrencyRules.PriceFor(card.Rarity);
            var owned = meta.Collection.CountOf(card.Id);
            var canAfford = meta.Collection.Currency >= price;

            var btn = AddActionButton(
                $"BUY {card.Name} [{card.Rarity} · {card.Activation}] — {price} Currency (Owned: {owned})",
                () =>
                {
                    if (meta.PurchaseCard(card.Id))
                        UiCueRequested?.Invoke("shopPurchase");
                    RenderScreen(meta);
                },
                canAfford ? GameTheme.Gold : GameTheme.MutedGrey);
            btn.Disabled = !canAfford;
        }

        AddActionButton("BACK TO MAIN MENU", () => { meta.NavigateTo(MetaScreen.MainMenu); RenderScreen(meta); });
    }

    private void RenderSettings(MetaController meta, bool inActiveRun)
    {
        _title.Text = "SETTINGS [F1]";
        _subtitle.Text = $"Display: {_displayProfile.SummaryText} · Preferences save automatically.";

        var muted = meta.GetBoolSetting(SettingAudioMuted, defaultValue: false);
        var tooltipOn = meta.GetBoolSetting(SettingPenaltyTooltip, defaultValue: true);
        var telemetryOn = meta.GetBoolSetting(SettingBalanceTelemetry, defaultValue: false);

        AddActionButton(
            $"Audio Master: {(muted ? "MUTED" : "ON")}",
            () =>
            {
                meta.ToggleBoolSetting(SettingAudioMuted, defaultValue: false);
                SettingToggled?.Invoke(SettingAudioMuted);
                RenderScreen(meta, inActiveRun);
            },
            muted ? GameTheme.BrightRed : GameTheme.Gold);

        AddActionButton(
            $"Easy/Medium Penalty Preview Tooltip: {(tooltipOn ? "ON" : "OFF")}",
            () =>
            {
                meta.ToggleBoolSetting(SettingPenaltyTooltip, defaultValue: true);
                SettingToggled?.Invoke(SettingPenaltyTooltip);
                RenderScreen(meta, inActiveRun);
            });

        AddActionButton(
            $"Opt-In Playtest Telemetry JSON: {(telemetryOn ? "ON" : "OFF")}",
            () =>
            {
                meta.ToggleBoolSetting(SettingBalanceTelemetry, defaultValue: false);
                SettingToggled?.Invoke(SettingBalanceTelemetry);
                RenderScreen(meta, inActiveRun);
            },
            telemetryOn ? GameTheme.Gold : GameTheme.MutedGrey);

        AddActionButton(
            inActiveRun ? "CLOSE SETTINGS [F1]" : "BACK TO MAIN MENU",
            () =>
            {
                if (inActiveRun)
                {
                    SettingToggled?.Invoke("closeSettings");
                }
                else
                {
                    meta.NavigateTo(MetaScreen.MainMenu);
                    RenderScreen(meta);
                }
            },
            GameTheme.Gold);
    }

    private void ClearContent()
    {
        foreach (var child in _content.GetChildren())
            child.QueueFree();
    }

    private void FocusFirstButton()
    {
        var first = FindFirstEnabledButton(_content);
        first?.CallDeferred(Control.MethodName.GrabFocus);
    }

    private static Button? FindFirstEnabledButton(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            if (child is Button btn && !btn.Disabled && btn.Visible)
                return btn;

            var nested = FindFirstEnabledButton(child);
            if (nested is not null)
                return nested;
        }

        return null;
    }

    private Button AddActionButton(string text, Action onPressed, Color? color = null)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(0, 42),
            Alignment = HorizontalAlignment.Left,
        };
        btn.AddThemeFontSizeOverride("font_size", 16);
        btn.AddThemeColorOverride("font_color", color ?? GameTheme.White);
        btn.Pressed += onPressed;
        _content.AddChild(btn);
        return btn;
    }

    private static Label MakeLabel(int fontSize, Color color, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var label = new Label { HorizontalAlignment = align };
        label.AddThemeFontSizeOverride("font_size", fontSize);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
