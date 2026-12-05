namespace RuleBreaker.Core.Presentation;

using System.Globalization;
using RuleBreaker.Core.Theme;

/// <summary>
/// Concrete functional colors resolved strictly from <see cref="ThemeColors"/>
/// (plan architecture rule 5; GDD principles 58–66). Neither the core
/// view-models nor the Godot presentation layer may hardcode a gameplay color
/// outside this palette.
/// </summary>
public static class ThemePalette
{
    public static ColorRgb NearBlack { get; } = FromRange("NearBlack", t: 0.25);
    public static ColorRgb VoidBlack { get; } = FromRange("NearBlack", t: 0.0);
    public static ColorRgb MutedGrey { get; } = FromRange("MutedGrey", t: 0.5);
    public static ColorRgb TableSurface { get; } = FromRange("MutedGrey", t: 0.2);
    public static ColorRgb White { get; } = FromRange("White", t: 0.85);
    public static ColorRgb Gold { get; } = FromRange("Gold", t: 0.85);
    public static ColorRgb GoldMuted { get; } = FromRange("Gold", t: 0.15);
    public static ColorRgb DeepRed { get; } = FromRange("DeepRed", t: 0.5);
    public static ColorRgb BrightRed { get; } = FromRange("BrightRed", t: 0.85);
    public static ColorRgb Blue { get; } = FromRange("Blue", t: 0.75);
    public static ColorRgb Amber { get; } = FromRange("Amber", t: 0.65);
    public static ColorRgb Purple { get; } = FromRange("Purple", t: 0.75);

    /// <summary>
    /// 20% response-timer warning orange: derived strictly as the midpoint
    /// between <see cref="Amber"/> and <see cref="BrightRed"/> from <see cref="ThemeColors"/>.
    /// </summary>
    public static ColorRgb TimerOrange { get; } = Lerp(Amber, BrightRed, 0.5);

    public static ColorRgb FromRange(string functionalColorName, double t = 0.5)
    {
        var spec = ThemeColors.GetByName(functionalColorName);
        return Lerp(ParseHex(spec.HexMin), ParseHex(spec.HexMax), Math.Clamp(t, 0.0, 1.0));
    }

    public static ColorRgb ParseHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex) || hex.Length != 7 || hex[0] != '#')
            throw new FormatException($"Expected #RRGGBB hex color, got '{hex}'.");

        var r = byte.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var g = byte.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var b = byte.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return new ColorRgb(r, g, b);
    }

    public static ColorRgb Lerp(ColorRgb a, ColorRgb b, double t)
    {
        var clamped = Math.Clamp(t, 0.0, 1.0);
        return new ColorRgb(
            (byte)Math.Round(a.R + (b.R - a.R) * clamped),
            (byte)Math.Round(a.G + (b.G - a.G) * clamped),
            (byte)Math.Round(a.B + (b.B - a.B) * clamped));
    }
}

/// <summary>Engine-neutral RGB color value convertible to Godot Color in the presentation layer.</summary>
public readonly record struct ColorRgb(byte R, byte G, byte B)
{
    public float Rf => R / 255f;
    public float Gf => G / 255f;
    public float Bf => B / 255f;
    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";
}
