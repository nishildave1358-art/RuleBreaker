namespace RuleBreaker.Core.Presentation;

using RuleBreaker.Core.Model;
using RuleBreaker.Core.Systems;

/// <summary>
/// Plan ruling R-3: lightweight last-turn recap overlay (R key).
/// Shows the instruction card, active modifiers, resolved directive, player
/// action, and outcome — not a full Replay System.
/// </summary>
public sealed record LastTurnRecap(
    int TurnNumber,
    string InstructionText,
    IReadOnlyList<string> ActiveRuleTexts,
    CoinAction ResolvedAction,
    CoinAction PlayerAction,
    TurnOutcomeKind OutcomeKind,
    PenaltyKind Penalty,
    int ScoreAwarded,
    string? AbsorbedByCardId)
{
    public static LastTurnRecap? Capture(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.Outcome is not { } outcome || session.Instruction is null)
            return null;

        var settlement = session.LastSettlement;
        return new LastTurnRecap(
            TurnNumber: outcome.TurnNumber,
            InstructionText: session.Instruction.Text,
            ActiveRuleTexts: session.Rules.OrderedRules.Select(r => r.Instruction.Text).ToList(),
            ResolvedAction: outcome.RequiredAction,
            PlayerAction: outcome.FinalAction ?? CoinAction.None,
            OutcomeKind: outcome.Kind,
            Penalty: settlement?.Penalty ?? PenaltyKind.None,
            ScoreAwarded: settlement?.ScoreAwarded ?? 0,
            AbsorbedByCardId: outcome.AbsorbedByCardId);
    }
}
