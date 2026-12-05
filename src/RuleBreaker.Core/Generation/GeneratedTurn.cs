namespace RuleBreaker.Core.Generation;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Model;

/// <summary>
/// One procedurally generated turn produced for Endless or Chaos Mode.
/// Carries the displayed <see cref="Instruction"/>, ambient screen data,
/// any rule that enters <see cref="RuleSetState"/> after the turn resolves,
/// and the pre-verified <see cref="SimulatedResolution"/> proving exactly one
/// valid directive exists (principle 75).
/// </summary>
public sealed record GeneratedTurn(
    int TurnNumber,
    int EquivalentDepth,
    RuleDefinition Rule,
    Instruction Instruction,
    ActiveRule? PostTurnActivation,
    string? ScreenText,
    string? ScreenValue,
    ResolutionResult SimulatedResolution,
    ChaosEventKind? ChaosEvent = null);
