namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

/// <summary>
/// Every visual effect listed in the GDD ("COLOR APPLIED TO EACH VISUAL ELEMENT"
/// and "CARD ACTIVATION VISUAL EFFECTS").
/// </summary>
public enum VfxCueKind
{
    CorrectGoldPulse,
    PenaltyBrightRedFlash,
    EasyFakeGreyDismissal,
    MediumFakeAmberComboFlash,
    JokerGoldFlash,
    ShieldBluePulse,
    FreezeClockHalt,
    ChaosPurpleRipple,
    MirrorCardEcho,
    EchoRewindShimmer,
    TimeWarpSpeedLines,
    RuleBombShatter,
    IdentifierInversionShift,
}

public sealed record VfxCue(
    VfxCueKind Kind,
    ColorRgb PrimaryColor,
    string? BannerText = null)
{
    public static VfxCue FromSettlement(TurnSettlement settlement)
    {
        ArgumentNullException.ThrowIfNull(settlement);

        if (settlement.AbsorbedByAutoCard)
        {
            var isShield = string.Equals(settlement.AbsorbedByCardId, "CARD_SHIELD", StringComparison.OrdinalIgnoreCase)
                || (settlement.AbsorbedByCardId?.Contains("SHIELD", StringComparison.OrdinalIgnoreCase) ?? false);

            return isShield
                ? new VfxCue(VfxCueKind.ShieldBluePulse, ThemePalette.Blue, "PROTECTED")
                : new VfxCue(VfxCueKind.JokerGoldFlash, ThemePalette.Gold, "MISTAKE CANCELLED");
        }

        if (settlement.Kind == TurnOutcomeKind.Correct)
            return new VfxCue(VfxCueKind.CorrectGoldPulse, ThemePalette.Gold);

        if (settlement.Penalty == PenaltyKind.None)
            return new VfxCue(VfxCueKind.EasyFakeGreyDismissal, ThemePalette.MutedGrey, "NO PENALTY");

        if (settlement.Penalty == PenaltyKind.ComboResetOnly)
            return new VfxCue(VfxCueKind.MediumFakeAmberComboFlash, ThemePalette.Amber, "COMBO RESET");

        return new VfxCue(VfxCueKind.PenaltyBrightRedFlash, ThemePalette.BrightRed);
    }

    public static VfxCue FromCardEffect(CardEffectKind effect) => effect switch
    {
        CardEffectKind.Joker => new(VfxCueKind.JokerGoldFlash, ThemePalette.Gold, "MISTAKE CANCELLED"),
        CardEffectKind.Shield => new(VfxCueKind.ShieldBluePulse, ThemePalette.Blue, "PROTECTED"),
        CardEffectKind.Freeze => new(VfxCueKind.FreezeClockHalt, ThemePalette.Blue, "FROZEN"),
        CardEffectKind.Chaos => new(VfxCueKind.ChaosPurpleRipple, ThemePalette.Purple),
        CardEffectKind.Mirror => new(VfxCueKind.MirrorCardEcho, ThemePalette.Purple),
        CardEffectKind.Echo => new(VfxCueKind.EchoRewindShimmer, ThemePalette.Purple),
        CardEffectKind.TimeWarp => new(VfxCueKind.TimeWarpSpeedLines, ThemePalette.Amber),
        CardEffectKind.RuleBomb => new(VfxCueKind.RuleBombShatter, ThemePalette.White),
        _ => throw new ArgumentOutOfRangeException(nameof(effect), effect, "Unknown card effect."),
    };
}
