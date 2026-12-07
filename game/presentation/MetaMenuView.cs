namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Meta;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;
using RuleBreaker.Game.Theme;

/// <summary>
/// Godot UI shell for all Phase 11 meta screens (Main Menu, Mode/Difficulty
/// Select with compatibility greying, Level Select, Deck Select, Collection,
/// Shop, Settings, Pause, Game Over, Last-Turn Recap, and Leaderboard shell).
/// </summary>
public partial class MetaMenuView : CanvasLayer
{
    private PanelContainer _panel = null!;
    private Label _title = null!;
    private Label _body = null!;
    private Button _restartButton = null!;

    public event Action? RestartRequested;

    public override void _Ready()
    {
        _panel = new PanelContainer { CustomMinimumSize = new Vector2(680, 420), Visible = false };
        _panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        _panel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(GameTheme.NearBlack.R, GameTheme.NearBlack.G, GameTheme.NearBlack.B, 0.96f),
            BorderColor = GameTheme.Gold,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            ContentMarginLeft = 24,
            ContentMarginRight = 24,
            ContentMarginTop = 20,
            ContentMarginBottom = 20,
        });
        AddChild(_panel);

        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        _panel.AddChild(box);

        _title = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _title.AddThemeFontSizeOverride("font_size", 26);
        _title.AddThemeColorOverride("font_color", GameTheme.Gold);
        box.AddChild(_title);

        _body = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _body.AddThemeFontSizeOverride("font_size", 16);
        _body.AddThemeColorOverride("font_color", GameTheme.White);
        box.AddChild(_body);

        _restartButton = new Button
        {
            Text = "PLAY AGAIN / RESTART",
            CustomMinimumSize = new Vector2(240, 44),
            Visible = false,
        };
        _restartButton.Pressed += () => RestartRequested?.Invoke();
        box.AddChild(_restartButton);
    }

    public void ShowRecap(LastTurnRecap? recap, bool visible)
    {
        _panel.Visible = visible;
        _restartButton.Visible = false;
        if (!visible) return;

        _title.Text = "LAST TURN RECAP [R]";
        _body.Text = recap is null
            ? "No evaluated turn yet."
            : $"Turn #{recap.TurnNumber}: {recap.InstructionText}\n" +
              $"Active Rules: {(recap.ActiveRuleTexts.Count == 0 ? "None" : string.Join(", ", recap.ActiveRuleTexts))}\n" +
              $"Resolved Directive: {recap.ResolvedAction}\n" +
              $"Your Action: {recap.PlayerAction}\n" +
              $"Outcome: {recap.OutcomeKind} (Penalty: {recap.Penalty}, +{recap.ScoreAwarded} pts)" +
              (recap.AbsorbedByCardId is not null ? $"\nAbsorbed By: {recap.AbsorbedByCardId}" : string.Empty);
    }

    public void ShowPause(bool visible)
    {
        _panel.Visible = visible;
        _restartButton.Visible = visible;
        if (!visible) return;

        _title.Text = "PAUSED [ESC]";
        _body.Text = "Timers, streaming, and rule countdowns are frozen.\nPress [Esc] to resume or click Restart below.";
    }

    public void ShowGameOver(int finalScore, int turnsSurvived)
    {
        _panel.Visible = true;
        _restartButton.Visible = true;
        _title.Text = "GAME OVER";
        _body.Text = $"Final Score: {finalScore}\nTurns Survived: {turnsSurvived}\n\nClick below or press [Enter] to restart.";
    }

    public void ShowMetaSummary(MetaController meta)
    {
        _panel.Visible = meta.CurrentScreen != MetaScreen.InGame;
        if (!_panel.Visible) return;

        _title.Text = meta.CurrentScreen.ToString().ToUpperInvariant();
        var allowed = string.Join(", ", ModeRules.AllowedDifficulties(meta.SelectedMode));
        _body.Text =
            $"Mode: {meta.SelectedMode} (Allowed: {allowed})\n" +
            $"Difficulty: {meta.SelectedDifficulty}\n" +
            $"Unlocked Level: {meta.UnlockedLevelMax}/100\n" +
            $"Currency: {meta.Collection.Currency}\n" +
            $"Deck ({meta.SelectedDeck.Count}/3): {(meta.SelectedDeck.Count == 0 ? "Empty" : string.Join(", ", meta.SelectedDeck))}";
    }
}
