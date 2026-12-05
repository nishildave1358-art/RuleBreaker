namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Model;

public sealed record ActiveRuleViewModel(
    int ActivationOrder,
    string RuleId,
    string Text,
    RuleCategory Category,
    ModifierSubType? ModifierSubType,
    int? RemainingTurns,
    bool IsInvertedIdentifier,
    ColorRgb TagColor,
    ColorRgb CountdownColor);

public sealed record ModifierEngineStatusViewModel(
    bool AnyInversionActive,
    int ActiveInversionCount,
    bool IsParityInverted,
    string? ActiveIgnoreText,
    ColorRgb StatusColor);

public sealed record IdentifierStatusViewModel(
    bool HasActiveIdentifier,
    string? ActiveIdentifierText,
    bool IsInverted,
    ColorRgb StatusColor);

/// <summary>
/// Left-panel active rules view-model, including 10+ rule prioritization
/// (keeps newest and soonest-expiring rules visible at 1080p) plus Modifier
/// Engine (Purple) and Identifier Rule (Blue → BrightRed on inversion) statuses.
/// </summary>
public sealed record ActiveRulesPanelViewModel(
    IReadOnlyList<ActiveRuleViewModel> VisibleRules,
    IReadOnlyList<ActiveRuleViewModel> AllRules,
    int OverflowCount,
    ModifierEngineStatusViewModel ModifierStatus,
    IdentifierStatusViewModel IdentifierStatus)
{
    public const int DefaultMaxVisibleRules = 8;

    public static ActiveRulesPanelViewModel Build(
        RuleSetState state,
        int currentTurn,
        int maxVisible = DefaultMaxVisibleRules)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (maxVisible <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxVisible), maxVisible, "Max visible rules must be positive.");

        var live = new List<ActiveRuleViewModel>();
        var ordered = state.OrderedRules;
        var inversionCount = 0;
        string? activeIgnoreText = null;
        ActiveRule? newestIdentifier = null;

        for (var i = 0; i < ordered.Count; i++)
        {
            var rule = ordered[i];
            if (currentTurn > 0 && rule.HasExpired(currentTurn))
                continue;

            var inst = rule.Instruction;
            var isRetroDead = rule.IsRetroactiveLie
                && (rule.RetroactiveTargetRuleId is null || !state.IsInstructionActive(rule.RetroactiveTargetRuleId, currentTurn));

            if (inst.ModifierSubType == ModifierSubType.Inversion && !isRetroDead)
                inversionCount++;

            if (inst.ModifierSubType == ModifierSubType.Ignore)
                activeIgnoreText = inst.Text;

            if (inst.ModifierSubType == ModifierSubType.Identifier)
                newestIdentifier = rule;

            var isInvertedIdentifier = inst.ModifierSubType == ModifierSubType.Identifier
                && inst.InversionKind is InversionKind.Lie or InversionKind.Reverse;

            var tagColor = inst.ModifierSubType == ModifierSubType.Identifier
                ? (isInvertedIdentifier ? ThemePalette.BrightRed : ThemePalette.Blue)
                : inst.Category switch
                {
                    RuleCategory.Modifier => ThemePalette.Purple,
                    RuleCategory.Restriction => ThemePalette.BrightRed,
                    RuleCategory.Trigger => ThemePalette.Amber,
                    RuleCategory.Memory => ThemePalette.Amber,
                    _ => ThemePalette.White,
                };

            live.Add(new ActiveRuleViewModel(
                ActivationOrder: i + 1,
                RuleId: inst.RuleId,
                Text: inst.Text,
                Category: inst.Category,
                ModifierSubType: inst.ModifierSubType,
                RemainingTurns: currentTurn > 0 ? rule.RemainingTurns(currentTurn) : rule.DurationTurns,
                IsInvertedIdentifier: isInvertedIdentifier,
                TagColor: tagColor,
                CountdownColor: ThemePalette.Amber));
        }

        // Prioritize newest + soonest-expiring rules when 10+ rules stack up,
        // then restore activation order so conflict priority (#1..#N) stays clear.
        IReadOnlyList<ActiveRuleViewModel> visible;
        if (live.Count <= maxVisible)
        {
            visible = live;
        }
        else
        {
            visible = live
                .OrderBy(r => r.RemainingTurns ?? int.MaxValue)
                .ThenByDescending(r => r.ActivationOrder)
                .Take(maxVisible)
                .OrderBy(r => r.ActivationOrder)
                .ToList();
        }

        var identifierInverted = newestIdentifier is not null
            && (newestIdentifier.Instruction.InversionKind is InversionKind.Lie or InversionKind.Reverse
                || inversionCount % 2 == 1);

        var modifierStatus = new ModifierEngineStatusViewModel(
            AnyInversionActive: inversionCount > 0,
            ActiveInversionCount: inversionCount,
            IsParityInverted: inversionCount % 2 == 1,
            ActiveIgnoreText: activeIgnoreText,
            StatusColor: ThemePalette.Purple);

        var identifierStatus = new IdentifierStatusViewModel(
            HasActiveIdentifier: newestIdentifier is not null,
            ActiveIdentifierText: newestIdentifier?.Instruction.Text,
            IsInverted: identifierInverted,
            StatusColor: identifierInverted ? ThemePalette.BrightRed : ThemePalette.Blue);

        return new ActiveRulesPanelViewModel(
            VisibleRules: visible,
            AllRules: live,
            OverflowCount: Math.Max(0, live.Count - visible.Count),
            ModifierStatus: modifierStatus,
            IdentifierStatus: identifierStatus);
    }
}
