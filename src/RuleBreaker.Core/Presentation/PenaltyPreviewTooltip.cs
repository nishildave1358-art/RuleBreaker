namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Model;

/// <summary>
/// GDD Accessibility: Penalty Preview Tooltip on hover for Easy and Medium tiers.
/// Disabled on Hard and Nightmare.
/// </summary>
public sealed record PenaltyPreviewTooltip(
    string Title,
    string Body,
    ColorRgb AccentColor)
{
    public static PenaltyPreviewTooltip? For(
        Difficulty difficulty,
        InstructionCardViewModel? card = null)
    {
        if (difficulty is Difficulty.Hard or Difficulty.Nightmare)
            return null;

        var prefix = card is { IsClassifiedFake: true } ? "Classified Fake — " : string.Empty;

        return difficulty switch
        {
            Difficulty.Easy => new PenaltyPreviewTooltip(
                $"{prefix}Easy Tier Preview",
                "Fake instruction mistake: No penalty. Real mistake or timer expiry: Lose 1 life and reset combo.",
                ThemePalette.MutedGrey),
            Difficulty.Medium => new PenaltyPreviewTooltip(
                $"{prefix}Medium Tier Preview",
                "Fake instruction mistake: Combo resets only (no life lost). Real mistake or timer expiry: Lose 1 life.",
                ThemePalette.Amber),
            _ => null,
        };
    }
}
