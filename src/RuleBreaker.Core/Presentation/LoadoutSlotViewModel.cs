namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

/// <summary>
/// One of the three always-visible Session Loadout slots in the right HUD panel
/// (GDD "Special Cards — In-Session", principles 38–40, 43).
/// Slots glow Gold/White when the Between-Turns Activation Window is open for
/// Manual cards and dim to MutedGrey when closed or consumed.
/// </summary>
public sealed record LoadoutSlotViewModel(
    int SlotIndex,
    string? CardId,
    string? CardName,
    CardActivation? Activation,
    string? VisualCue,
    bool IsOccupied,
    bool IsConsumed,
    bool IsClickable,
    ColorRgb BorderColor,
    ColorRgb TextColor)
{
    public const int MaxSlots = CardLoadout.MaxSlots;

    public static IReadOnlyList<LoadoutSlotViewModel> BuildSlots(
        IReadOnlyList<CardDefinition> initialLoadout,
        CardLoadout liveLoadout,
        bool activationWindowOpen)
    {
        ArgumentNullException.ThrowIfNull(initialLoadout);
        ArgumentNullException.ThrowIfNull(liveLoadout);

        // Count remaining live copies per card id so duplicate cards in separate
        // slots show consumed status accurately one slot at a time.
        var remainingById = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var card in liveLoadout.Cards)
        {
            remainingById.TryGetValue(card.Id, out var current);
            remainingById[card.Id] = current + 1;
        }

        var slots = new List<LoadoutSlotViewModel>(MaxSlots);
        for (var i = 0; i < MaxSlots; i++)
        {
            if (i >= initialLoadout.Count)
            {
                slots.Add(new LoadoutSlotViewModel(
                    SlotIndex: i,
                    CardId: null,
                    CardName: null,
                    Activation: null,
                    VisualCue: null,
                    IsOccupied: false,
                    IsConsumed: false,
                    IsClickable: false,
                    BorderColor: ThemePalette.MutedGrey,
                    TextColor: ThemePalette.MutedGrey));
                continue;
            }

            var card = initialLoadout[i];
            remainingById.TryGetValue(card.Id, out var left);
            var available = left > 0;
            if (available)
                remainingById[card.Id] = left - 1;

            var consumed = !available;
            var clickable = available && card.Activation == CardActivation.Manual && activationWindowOpen;

            var borderColor = consumed
                ? ThemePalette.MutedGrey
                : clickable
                    ? ThemePalette.Gold
                    : activationWindowOpen && card.Activation == CardActivation.Manual
                        ? ThemePalette.White
                        : ThemePalette.MutedGrey;

            var textColor = consumed ? ThemePalette.MutedGrey : ThemePalette.White;

            slots.Add(new LoadoutSlotViewModel(
                SlotIndex: i,
                CardId: card.Id,
                CardName: card.Name,
                Activation: card.Activation,
                VisualCue: card.VisualCue,
                IsOccupied: true,
                IsConsumed: consumed,
                IsClickable: clickable,
                BorderColor: borderColor,
                TextColor: textColor));
        }

        return slots;
    }
}
