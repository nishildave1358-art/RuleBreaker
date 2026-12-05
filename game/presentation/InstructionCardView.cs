namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Game.Theme;

/// <summary>
/// Floating instruction card view consuming <see cref="InstructionCardViewModel"/>.
/// Renders category borders/headers, IGNORED strikethrough + stamp, Blue trust
/// border/glow, Fake classification warnings, and visual metadata animations.
/// </summary>
public partial class InstructionCardView : PanelContainer
{
    private Label _headerLabel = null!;
    private Label _bodyLabel = null!;
    private Label _detailLabel = null!;
    private Label _stampLabel = null!;
    private StyleBoxFlat _style = null!;
    private InstructionCardViewModel? _model;
    private float _animClock;

    public event Action<bool>? HoverChanged;

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(440, 190);
        MouseFilter = MouseFilterEnum.Pass;

        _style = new StyleBoxFlat
        {
            BgColor = GameTheme.NearBlack,
            BorderColor = GameTheme.White,
            BorderWidthLeft = 3,
            BorderWidthRight = 3,
            BorderWidthTop = 3,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 20,
            ContentMarginRight = 20,
            ContentMarginTop = 16,
            ContentMarginBottom = 16,
        };
        AddThemeStyleboxOverride("panel", _style);

        var root = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        root.AddThemeConstantOverride("separation", 8);
        AddChild(root);

        _headerLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _headerLabel.AddThemeFontSizeOverride("font_size", 14);
        root.AddChild(_headerLabel);

        _bodyLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
        };
        _bodyLabel.AddThemeFontSizeOverride("font_size", 26);
        root.AddChild(_bodyLabel);

        _detailLabel = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        _detailLabel.AddThemeFontSizeOverride("font_size", 16);
        root.AddChild(_detailLabel);

        _stampLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Visible = false,
        };
        _stampLabel.AddThemeFontSizeOverride("font_size", 20);
        _stampLabel.AddThemeColorOverride("font_color", GameTheme.BrightRed);
        root.AddChild(_stampLabel);

        MouseEntered += () => HoverChanged?.Invoke(true);
        MouseExited += () => HoverChanged?.Invoke(false);
    }

    public void Render(InstructionCardViewModel? model)
    {
        _model = model;
        Visible = model is not null;
        if (model is null) return;

        _style.BgColor = GameTheme.ToGodot(model.SurfaceColor, 0.94f);
        _style.BorderColor = GameTheme.ToGodot(model.BorderColor);
        var borderWidth = model.IsTrusted || model.VisualCategory == CardVisualCategory.Modifier ? 4 : 2;
        _style.BorderWidthLeft = borderWidth;
        _style.BorderWidthRight = borderWidth;
        _style.BorderWidthTop = borderWidth;
        _style.BorderWidthBottom = borderWidth;

        _headerLabel.Visible = !string.IsNullOrEmpty(model.HeaderLabel);
        _headerLabel.Text = model.HeaderLabel ?? string.Empty;
        _headerLabel.AddThemeColorOverride("font_color", GameTheme.ToGodot(model.HeaderColor));

        _bodyLabel.Text = model.IsIgnored ? $"~~ {model.Text} ~~" : model.Text;
        _bodyLabel.AddThemeColorOverride("font_color", GameTheme.ToGodot(model.TextColor));

        if (!string.IsNullOrEmpty(model.HighlightedKeyword))
        {
            _detailLabel.Visible = true;
            _detailLabel.Text = $"Keyword: {model.HighlightedKeyword}";
            _detailLabel.AddThemeColorOverride("font_color", GameTheme.Amber);
        }
        else if (!string.IsNullOrEmpty(model.MemoryDisplayValue))
        {
            _detailLabel.Visible = true;
            _detailLabel.Text = $"Memory Value: {model.MemoryDisplayValue}";
            _detailLabel.AddThemeColorOverride("font_color", GameTheme.Amber);
        }
        else
        {
            _detailLabel.Visible = false;
        }

        if (model.IsIgnored)
        {
            _stampLabel.Visible = true;
            _stampLabel.Text = model.IgnoreStampText ?? "IGNORED";
            _stampLabel.AddThemeColorOverride("font_color", GameTheme.MutedGrey);
        }
        else if (model.IsClassifiedFake)
        {
            _stampLabel.Visible = true;
            _stampLabel.Text = "FAKE (IDENTIFIER)";
            _stampLabel.AddThemeColorOverride("font_color", GameTheme.BrightRed);
        }
        else if (model.IsTrusted)
        {
            _stampLabel.Visible = true;
            _stampLabel.Text = "TRUSTED";
            _stampLabel.AddThemeColorOverride("font_color", GameTheme.Blue);
        }
        else
        {
            _stampLabel.Visible = false;
        }
    }

    public override void _Process(double delta)
    {
        if (_model is null || !Visible) return;
        _animClock += (float)delta;

        Modulate = _model.VisualMetadata.Flashing
            ? new Color(1f, 1f, 1f, 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(_animClock * 7f)))
            : Colors.White;

        Scale = _model.VisualMetadata.Animated
            ? Vector2.One * (1f + 0.025f * Mathf.Sin(_animClock * 4.5f))
            : Vector2.One;
    }
}
