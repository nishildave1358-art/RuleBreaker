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
    private sealed class EffectInstance
    {
        public VfxCueKind Kind;
        public Color Color;
        public float Elapsed;
        public float Duration;
    }

    private sealed partial class FxCanvas : Control
    {
        public readonly List<EffectInstance> Effects = new();

        public override void _Draw()
        {
            if (Effects.Count == 0) return;

            var size = Size;
            var center = size * 0.5f;
            var minDim = MathF.Min(size.X, size.Y);

            foreach (var fx in Effects)
            {
                var t = Math.Clamp(fx.Elapsed / fx.Duration, 0f, 1f);
                var alpha = 1f - t;
                var c = new Color(fx.Color.R, fx.Color.G, fx.Color.B, alpha * 0.85f);

                switch (fx.Kind)
                {
                    case VfxCueKind.ShieldBluePulse:
                        DrawArc(center, minDim * (0.14f + 0.24f * t), 0f, Mathf.Tau, 48, c, 6f * (1f - 0.5f * t), true);
                        DrawArc(center, minDim * (0.10f + 0.16f * t), 0f, Mathf.Tau, 48, new Color(c.R, c.G, c.B, alpha * 0.45f), 3f, true);
                        break;

                    case VfxCueKind.FreezeClockHalt:
                    {
                        var thickness = 10f + 12f * (1f - t);
                        var ice = new Color(fx.Color.R, fx.Color.G, fx.Color.B, alpha * 0.72f);
                        DrawRect(new Rect2(Vector2.Zero, size).Grow(-thickness * 0.5f), ice, false, thickness);
                        var frostCorner = minDim * 0.12f;
                        DrawLine(new Vector2(20, 20), new Vector2(20 + frostCorner, 20), ice, 4f, true);
                        DrawLine(new Vector2(20, 20), new Vector2(20, 20 + frostCorner), ice, 4f, true);
                        DrawLine(new Vector2(size.X - 20, size.Y - 20), new Vector2(size.X - 20 - frostCorner, size.Y - 20), ice, 4f, true);
                        DrawLine(new Vector2(size.X - 20, size.Y - 20), new Vector2(size.X - 20, size.Y - 20 - frostCorner), ice, 4f, true);
                        break;
                    }

                    case VfxCueKind.ChaosPurpleRipple:
                        for (var i = 0; i < 3; i++)
                        {
                            var localT = Math.Clamp((t - i * 0.16f) / 0.68f, 0f, 1f);
                            if (localT <= 0f || localT >= 1f) continue;
                            var rippleColor = new Color(fx.Color.R, fx.Color.G, fx.Color.B, (1f - localT) * 0.85f);
                            DrawArc(center, minDim * (0.08f + 0.42f * localT), 0f, Mathf.Tau, 56, rippleColor, 4.5f, true);
                        }
                        break;

                    case VfxCueKind.MirrorCardEcho:
                    {
                        var offset = size.X * (0.04f + 0.26f * t);
                        var radius = minDim * (0.12f + 0.08f * t);
                        DrawArc(center - new Vector2(offset, 0f), radius, -Mathf.Pi * 0.45f, Mathf.Pi * 0.45f, 24, c, 5f, true);
                        DrawArc(center + new Vector2(offset, 0f), radius, Mathf.Pi * 0.55f, Mathf.Pi * 1.45f, 24, c, 5f, true);
                        break;
                    }

                    case VfxCueKind.EchoRewindShimmer:
                    {
                        var sweepX = size.X * (1f - t);
                        for (var i = 0; i < 4; i++)
                        {
                            var x = sweepX + i * 26f;
                            var lineAlpha = alpha * (0.85f - i * 0.18f);
                            DrawLine(new Vector2(x, 0f), new Vector2(x - 40f, size.Y), new Color(fx.Color.R, fx.Color.G, fx.Color.B, lineAlpha), 6f - i, true);
                        }
                        break;
                    }

                    case VfxCueKind.TimeWarpSpeedLines:
                    {
                        const int count = 24;
                        for (var i = 0; i < count; i++)
                        {
                            var angle = (Mathf.Tau * i) / count;
                            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                            var outerR = minDim * (0.58f - 0.14f * t);
                            var innerR = outerR - minDim * (0.10f + 0.08f * MathF.Sin(t * Mathf.Pi));
                            DrawLine(center + dir * innerR, center + dir * outerR, c, 3.5f, true);
                        }
                        break;
                    }

                    case VfxCueKind.RuleBombShatter:
                    {
                        const int shards = 14;
                        for (var i = 0; i < shards; i++)
                        {
                            var angle = (Mathf.Tau * i) / shards + 0.21f;
                            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                            var start = center + dir * (minDim * (0.04f + 0.34f * t));
                            var end = start + dir * (minDim * 0.07f * (1f - 0.5f * t));
                            DrawLine(start, end, c, 5f, true);
                        }
                        break;
                    }

                    case VfxCueKind.JokerGoldFlash:
                    {
                        const int rays = 8;
                        for (var i = 0; i < rays; i++)
                        {
                            var angle = (Mathf.Tau * i) / rays;
                            var dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                            DrawLine(center + dir * (minDim * 0.08f), center + dir * (minDim * (0.16f + 0.28f * t)), c, 4f, true);
                        }
                        break;
                    }

                    case VfxCueKind.IdentifierInversionShift:
                    {
                        var yTop = size.Y * (0.28f - 0.08f * t);
                        var yBot = size.Y * (0.72f + 0.08f * t);
                        DrawLine(new Vector2(0f, yTop), new Vector2(size.X, yTop), c, 5f, false);
                        DrawLine(new Vector2(0f, yBot), new Vector2(size.X, yBot), c, 5f, false);
                        break;
                    }

                    case VfxCueKind.CorrectGoldPulse:
                        DrawArc(center, minDim * (0.13f + 0.14f * t), 0f, Mathf.Tau, 40, new Color(c.R, c.G, c.B, alpha * 0.55f), 3f, true);
                        break;

                    case VfxCueKind.EasyFakeGreyDismissal:
                    case VfxCueKind.MediumFakeAmberComboFlash:
                    {
                        var y = size.Y * 0.24f;
                        var halfW = size.X * (0.12f + 0.22f * t);
                        DrawLine(new Vector2(center.X - halfW, y), new Vector2(center.X + halfW, y), c, 4f, true);
                        break;
                    }

                    case VfxCueKind.PenaltyBrightRedFlash:
                        DrawRect(new Rect2(Vector2.Zero, size).Grow(-6f), new Color(c.R, c.G, c.B, alpha * 0.70f), false, 12f);
                        break;
                }
            }
        }
    }

    private ColorRect _flashRect = null!;
    private Label _bannerLabel = null!;
    private ColorRect _speedBorder = null!;
    private FxCanvas _canvas = null!;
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

        _canvas = new FxCanvas
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        _canvas.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_canvas);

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
        _flashAlpha = cue.Kind == VfxCueKind.CorrectGoldPulse ? 0.14f : 0.26f;

        var duration = cue.Kind switch
        {
            VfxCueKind.FreezeClockHalt => 1.05f,
            VfxCueKind.ChaosPurpleRipple or VfxCueKind.EchoRewindShimmer => 0.85f,
            VfxCueKind.TimeWarpSpeedLines or VfxCueKind.RuleBombShatter => 0.72f,
            VfxCueKind.CorrectGoldPulse => 0.42f,
            _ => 0.62f,
        };

        _canvas.Effects.Add(new EffectInstance
        {
            Kind = cue.Kind,
            Color = _flashColor,
            Elapsed = 0f,
            Duration = duration,
        });
        _canvas.QueueRedraw();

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

        if (_canvas.Effects.Count > 0)
        {
            for (var i = _canvas.Effects.Count - 1; i >= 0; i--)
            {
                _canvas.Effects[i].Elapsed += dt;
                if (_canvas.Effects[i].Elapsed >= _canvas.Effects[i].Duration)
                    _canvas.Effects.RemoveAt(i);
            }
            _canvas.QueueRedraw();
        }

        if (_bannerTimer > 0f)
        {
            _bannerTimer = Math.Max(0f, _bannerTimer - dt);
            if (_bannerTimer <= 0f) _bannerLabel.Visible = false;
        }
    }
}
