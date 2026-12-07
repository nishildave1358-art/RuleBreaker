# RuleBreaker: The Coin Paradox

A psychological puzzle game built around one question: *what is the truth right now?*

A single gold coin on a dark table. A stream of floating instruction cards that
lie, reverse, ignore, and contradict each other. Every rule can expire, every
action can become wrong, and a response timer is always running. The challenge
is not reaction speed — it is resolving what the active rules actually mean
before the timer expires.

## Status

**Phase 14 (Balance & economy pass) complete** — pinned `BalanceManifest.V1`
(score, currency earn/spend, drop rates, streaming escalation, Memory window,
Boss cadence, card params, gesture thresholds), opt-in `BalanceTelemetry`, and
17-cell Mode × Difficulty playtest verification, covered by 454 passing tests.
Phases 0–14 are complete; final 80-principle compliance and release prep
(Phase 15) are next. See `docs/phase-0.md` through `docs/phase-14.md`.

## Tech Stack

- **Engine:** Godot 4.x (presentation layer, Phase 9+)
- **Language:** C# / .NET 8
- **Architecture:** pure deterministic simulation core (`RuleBreaker.Core`)
  with zero engine dependencies — all game logic is unit-testable headless
- **Content:** data-driven (JSON) for rules, cards, levels, and pacing tables

## Repository Layout

```
src/RuleBreaker.Core/          Simulation core: models, Modifier Engine, turn systems, scoring, cards, generation, content, theme
tests/RuleBreaker.Core.Tests/  xUnit suite for the core (GDD tables + 10k-run fuzz invariant)
tools/RuleBreaker.Tools.LevelValidator/  CLI that validates rule and card content
game/                          Godot 4 project (presentation layer placeholder)
data/rules/                    Rule definitions (JSON)
data/cards/                    Special Card definitions (JSON)
docs/                          Per-phase development documentation
```

## Getting Started

Requires the .NET 8 SDK.

```bash
# build
dotnet build

# run the test suite
dotnet test

# validate rule content files, then lint the whole 100-rule library
dotnet run --project tools/RuleBreaker.Tools.LevelValidator -- data/rules/*.json
dotnet run --project tools/RuleBreaker.Tools.LevelValidator -- --library data/rules/*.json

# lint the Special Card library (8 cards, 2 auto / 6 manual, pinned parameters)
dotnet run --project tools/RuleBreaker.Tools.LevelValidator -- --cards data/cards/*.json
```

## Design

RuleBreaker launches with 100 unique base instructions across six rule
categories (Action, Modifier, Restriction, Trigger, Memory, Trap). The Modifier
Engine combines them — lie inversions, reversals, ignore effects, identifier
classifications, conflict resolution — into thousands of unique situations,
while always guaranteeing exactly one correct action per turn.

Five game modes (Classic, Endless, Memory, Chaos, Hardcore), four difficulty
tiers, a special-card loadout system, and online leaderboards separated by
difficulty are planned for version 1.
