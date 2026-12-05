namespace RuleBreaker.Core.Generation;

/// <summary>
/// Maps the global turn counter to a progression depth tier (1 = Learning …
/// 5 = Mastery). GDD principle 32 requires Identifier Rules (depth 5) to stay
/// locked until the Level 76+ equivalent point of the mode's progression curve.
/// </summary>
public sealed record DepthSchedule
{
    /// <summary>
    /// Default Endless/Chaos schedule: compresses Classic's 10/25/50/75 milestones
    /// so depth 5 (Identifiers and Traps) unlocks at Turn 51.
    /// </summary>
    public static readonly DepthSchedule DefaultEndless = new(
        depth2Turn: 8,
        depth3Turn: 15,
        depth4Turn: 30,
        depth5Turn: 51);

    /// <summary>Classic 1:1 level progression milestones (11 / 26 / 51 / 76).</summary>
    public static readonly DepthSchedule ClassicEquivalent = new(
        depth2Turn: 11,
        depth3Turn: 26,
        depth4Turn: 51,
        depth5Turn: 76);

    public DepthSchedule(int depth2Turn, int depth3Turn, int depth4Turn, int depth5Turn)
    {
        if (depth2Turn <= 1 || depth3Turn <= depth2Turn || depth4Turn <= depth3Turn || depth5Turn <= depth4Turn)
            throw new ArgumentException(
                "Depth transition turns must be strictly ascending and start after turn 1.");

        Depth2Turn = depth2Turn;
        Depth3Turn = depth3Turn;
        Depth4Turn = depth4Turn;
        Depth5Turn = depth5Turn;
    }

    public int Depth2Turn { get; }
    public int Depth3Turn { get; }
    public int Depth4Turn { get; }
    public int Depth5Turn { get; }

    /// <summary>Equivalent progression depth (1–5) for <paramref name="turnNumber"/>.</summary>
    public int DepthForTurn(int turnNumber)
    {
        if (turnNumber < 1)
            throw new ArgumentOutOfRangeException(
                nameof(turnNumber), turnNumber, "The global turn counter starts at 1 (principle 10).");

        if (turnNumber >= Depth5Turn) return 5;
        if (turnNumber >= Depth4Turn) return 4;
        if (turnNumber >= Depth3Turn) return 3;
        if (turnNumber >= Depth2Turn) return 2;
        return 1;
    }

    /// <summary>True once Identifier Rules and Traps (depth 5) are unlocked (principle 32).</summary>
    public bool IsMasteryUnlocked(int turnNumber) => DepthForTurn(turnNumber) >= 5;

    /// <summary>Schedule pinned to a constant depth (useful for tests or custom runs).</summary>
    public static DepthSchedule Fixed(int depth)
    {
        if (depth is < 1 or > 5)
            throw new ArgumentOutOfRangeException(nameof(depth), depth, "Depth must be between 1 and 5.");

        return depth switch
        {
            1 => new(int.MaxValue - 3, int.MaxValue - 2, int.MaxValue - 1, int.MaxValue),
            2 => new(2, int.MaxValue - 2, int.MaxValue - 1, int.MaxValue),
            3 => new(2, 3, int.MaxValue - 1, int.MaxValue),
            4 => new(2, 3, 4, int.MaxValue),
            _ => new(2, 3, 4, 5),
        };
    }
}
