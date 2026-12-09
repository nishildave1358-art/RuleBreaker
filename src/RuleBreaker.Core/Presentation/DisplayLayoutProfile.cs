namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Model;

/// <summary>
/// Presentation scaling summary derived from <see cref="DisplaySpec"/>
/// for the current viewport size (GDD principle 53: 16:9, 1080p min, QHD/4K).
/// </summary>
public sealed record DisplayLayoutProfile(
    int Width,
    int Height,
    bool IsSupported,
    bool IsWidescreen,
    double ScaleFactor,
    string TierLabel)
{
    public static DisplayLayoutProfile FromViewport(int width, int height)
    {
        var widescreen = DisplaySpec.IsWidescreen(width, height);
        var supported = DisplaySpec.IsSupported(width, height);
        var scale = supported ? DisplaySpec.ScaleFor(width, height) : 1.0;

        var tier = !supported
            ? (!widescreen ? "Non-16:9 Window" : "Below 1080p Minimum")
            : width >= 3840
                ? "4K UHD"
                : width >= 2560
                    ? "QHD 1440p"
                    : "Full HD 1080p";

        return new DisplayLayoutProfile(width, height, supported, widescreen, scale, tier);
    }

    public string SummaryText => $"{Width}x{Height} · {TierLabel} ({ScaleFactor:0.00}x)";
}
