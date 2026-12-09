namespace RuleBreaker.Game.Theme;

using Godot;
using RuleBreaker.Core.Presentation;

/// <summary>
/// Converts the pure-core <see cref="ThemePalette"/> (derived from ThemeColors)
/// into Godot Colors. Zero gameplay hex values exist in the presentation layer.
/// </summary>
public static class GameTheme
{
    public static Color ToGodot(ColorRgb rgb, float alpha = 1f) =>
        new(rgb.Rf, rgb.Gf, rgb.Bf, alpha);

    public static DisplayLayoutProfile ProfileForWindow(Vector2I size) =>
        DisplayLayoutProfile.FromViewport(size.X, size.Y);

    public static float ScaleMetric(float basePx, DisplayLayoutProfile profile) =>
        basePx * (float)profile.ScaleFactor;

    public static Color VoidBlack => ToGodot(ThemePalette.VoidBlack);
    public static Color NearBlack => ToGodot(ThemePalette.NearBlack);
    public static Color MutedGrey => ToGodot(ThemePalette.MutedGrey);
    public static Color TableSurface => ToGodot(ThemePalette.TableSurface);
    public static Color White => ToGodot(ThemePalette.White);
    public static Color Gold => ToGodot(ThemePalette.Gold);
    public static Color DeepRed => ToGodot(ThemePalette.DeepRed);
    public static Color BrightRed => ToGodot(ThemePalette.BrightRed);
    public static Color Blue => ToGodot(ThemePalette.Blue);
    public static Color Amber => ToGodot(ThemePalette.Amber);
    public static Color Purple => ToGodot(ThemePalette.Purple);
    public static Color TimerOrange => ToGodot(ThemePalette.TimerOrange);
}
