namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Game.Theme;

/// <summary>
/// Full-screen VFX overlay rendering outcome flashes, all eight card-activation
/// effects, inverted-identifier alerts, and streaming edge speed-lines.
/// </summary>
public partial class FxOverlayView : CanvasLayer
{
    private ColorRect _flashRect = null!;
    private Label _bannerLabel = null!;
    private ColorRect _speedBorder = null!;
    private float _flashAlpha;
    private float _bannerTimer;
    private Color _flashColor = Colors.Transparent;

    public override void _Ready()
    {
        _speedBorder = new ColorRect
        {
            Color = new Color(GameTheme.DeepRed.R, GameTheme.DeepRed.G, GameTheme.DeepRed.B, 0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _speedBorder.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_speedBorder);

        _flashRect = new ColorRect
        {
            Color = Colors.Transparent,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _flashRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_flashRect);

        _bannerLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _bannerLabel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _bannerLabel.Position = new Vector2(-260, 110);
        _bannerLabel.CustomMinimumSize = new Vector2(520, 60);
        _bannerLabel.AddThemeFontSizeOverride("font_size", 32);
        AddChild(_bannerLabel);
    }

    public void SetStreamingTension(double intensity)
    {
        var alpha = (float)(Math.Clamp(intensity, 0.0, 1.0) * 0.14);
        _speedBorder.Color = new Color(GameTheme.DeepRed.R, GameTheme.DeepRed.G, GameTheme.DeepRed.B, alpha);
    }

    public void Play(VfxCue cue)
    {
        _flashColor = GameTheme.ToGodot(cue.PrimaryColor);
        _flashAlpha = cue.Kind == VfxCueKind.CorrectGoldPulse ? 0.16f : 0.30f;

        if (!string.IsNullOrEmpty(cue.BannerText))
        {
            _bannerLabel.Text = cue.BannerText;
            _bannerLabel.AddThemeColorOverride("font_color", _flashColor);
            _bannerLabel.Visible = true;
            _bannerTimer = 1.1f;
        }
    }

    public override void _Process(double delta)
    {
        var dt = (float)delta;

        if (_flashAlpha > 0f)
        {
            _flashAlpha = Math.Max(0f, _flashAlpha - dt * 1.4f);
            _flashRect.Color = new Color(_flashColor.R, _flashColor.G, _flashColor.B, _flashAlpha);
        }

        if (_bannerTimer > 0f)
        {
            _bannerTimer = Math.Max(0f, _bannerTimer - dt);
            if (_bannerTimer <= 0f) _bannerLabel.Visible = false;
        }
    }
}
