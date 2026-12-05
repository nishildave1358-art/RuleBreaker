namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Model;

public enum CardVisualCategory
{
    Standard,
    Modifier,
    Restriction,
    Trigger,
    Memory,
}

/// <summary>
/// Presentation view-model for the currently displayed instruction card
/// (GDD "COLOR APPLIED TO EACH VISUAL ELEMENT", principles 5, 19, 20, 66).
/// Traps without an active Identifier classification look identical to Standard
/// Action cards so visual metadata never leaks truth prematurely.
/// </summary>
public sealed record InstructionCardViewModel(
    string RuleId,
    string Text,
    CardVisualCategory VisualCategory,
    ColorRgb SurfaceColor,
    ColorRgb BorderColor,
    ColorRgb HeaderColor,
    ColorRgb TextColor,
    ColorRgb? AccentColor,
    string? HeaderLabel,
    string? HighlightedKeyword,
    string? MemoryDisplayValue,
    bool IsIgnored,
    string? IgnoreStampText,
    bool IsTrusted,
    bool IsClassifiedFake,
    string? ClassifiedByRuleId,
    VisualMetadata VisualMetadata)
{
    public static InstructionCardViewModel From(
        Instruction instruction,
        ResolutionResult? resolution,
        RuleSetState activeRules,
        MemoryBank memory,
        string? screenValue,
        int currentTurn)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        ArgumentNullException.ThrowIfNull(activeRules);
        ArgumentNullException.ThrowIfNull(memory);

        var visual = instruction.Visual ?? VisualMetadata.None;
        var isIgnored = resolution?.IsIgnored == true;
        var isTrustedThenReal = resolution?.IsTrustedThenReal == true;

        // Principle 19–20: a trap looks identical to a Standard card unless an
        // active Identifier Rule explicitly classified it.
        var classifiedById = resolution is { IsFake: true } && !string.IsNullOrEmpty(resolution.FakeClassifiedByRuleId)
            ? resolution.FakeClassifiedByRuleId
            : null;
        var isClassifiedFake = classifiedById is not null;

        // Principle 66: Blue border/glow when trusted by an active Identifier
        // (either TrustedThenReal or a real blue-bordered card under TrustOnly Blue).
        var trustBlueActive = activeRules.OrderedRules.Any(r =>
            !r.HasExpired(currentTurn)
            && r.Instruction.ModifierSubType == ModifierSubType.Identifier
            && r.Instruction.IdentifierMode == IdentifierMode.TrustOnly
            && r.Instruction.Visual?.BorderBlue == true
            && r.Instruction.InversionKind is not (InversionKind.Lie or InversionKind.Reverse));

        var isTrusted = !isIgnored && !isClassifiedFake
            && (isTrustedThenReal || (trustBlueActive && visual.BorderBlue));

        var visualCategory = instruction.Category switch
        {
            RuleCategory.Modifier => CardVisualCategory.Modifier,
            RuleCategory.Restriction => CardVisualCategory.Restriction,
            RuleCategory.Trigger => CardVisualCategory.Trigger,
            RuleCategory.Memory => CardVisualCategory.Memory,
            _ => CardVisualCategory.Standard, // Action & Trap share Standard styling (principle 20)
        };

        var surfaceColor = isIgnored ? ThemePalette.MutedGrey : ThemePalette.NearBlack;
        var borderColor = ResolveBorderColor(visualCategory, isIgnored, isTrusted, isClassifiedFake, visual);
        var headerColor = ResolveHeaderColor(visualCategory, isIgnored, isTrusted);
        var textColor = isIgnored
            ? ThemePalette.MutedGrey
            : visual.RedText
                ? ThemePalette.BrightRed
                : ThemePalette.White;

        var accentColor = visualCategory switch
        {
            CardVisualCategory.Restriction => ThemePalette.BrightRed,
            CardVisualCategory.Trigger => ThemePalette.Amber,
            CardVisualCategory.Memory => ThemePalette.Amber,
            CardVisualCategory.Modifier => ThemePalette.Purple,
            _ => (ColorRgb?)null,
        };

        var headerLabel = visualCategory switch
        {
            CardVisualCategory.Modifier => "MODIFIER",
            CardVisualCategory.Restriction => "RESTRICTION",
            CardVisualCategory.Trigger => "TRIGGER",
            CardVisualCategory.Memory => "MEMORY",
            _ => null,
        };

        string? memoryDisplayValue = null;
        if (instruction.Category == RuleCategory.Memory)
        {
            if (instruction.MemoryStoreKey is not null && !string.IsNullOrWhiteSpace(screenValue))
                memoryDisplayValue = screenValue;
            else if (instruction.MemoryTask is { } task)
                memoryDisplayValue = memory.Recall(MemoryEvaluator.KeyFor(task));
        }

        return new InstructionCardViewModel(
            RuleId: instruction.RuleId,
            Text: instruction.Text,
            VisualCategory: visualCategory,
            SurfaceColor: surfaceColor,
            BorderColor: borderColor,
            HeaderColor: headerColor,
            TextColor: textColor,
            AccentColor: accentColor,
            HeaderLabel: headerLabel,
            HighlightedKeyword: instruction.TriggerWord,
            MemoryDisplayValue: memoryDisplayValue,
            IsIgnored: isIgnored,
            IgnoreStampText: isIgnored ? "IGNORED" : null,
            IsTrusted: isTrusted,
            IsClassifiedFake: isClassifiedFake,
            ClassifiedByRuleId: classifiedById,
            VisualMetadata: visual);
    }

    private static ColorRgb ResolveBorderColor(
        CardVisualCategory category,
        bool isIgnored,
        bool isTrusted,
        bool isClassifiedFake,
        VisualMetadata visual)
    {
        if (isIgnored) return ThemePalette.MutedGrey;
        if (isTrusted) return ThemePalette.Blue;
        if (isClassifiedFake) return ThemePalette.BrightRed;
        if (category == CardVisualCategory.Modifier) return ThemePalette.Purple;
        if (visual.BorderBlue) return ThemePalette.Blue;
        return ThemePalette.White;
    }

    private static ColorRgb ResolveHeaderColor(
        CardVisualCategory category,
        bool isIgnored,
        bool isTrusted)
    {
        if (isIgnored) return ThemePalette.MutedGrey;
        if (isTrusted) return ThemePalette.Blue;
        return category switch
        {
            CardVisualCategory.Modifier => ThemePalette.Purple,
            CardVisualCategory.Restriction => ThemePalette.BrightRed,
            CardVisualCategory.Trigger => ThemePalette.Amber,
            CardVisualCategory.Memory => ThemePalette.Amber,
            _ => ThemePalette.White,
        };
    }
}
