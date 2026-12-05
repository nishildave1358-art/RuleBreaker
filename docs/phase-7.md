# Phase 7 — Modes, difficulty, procedural generation · Completion Documentation

**Status:** ✅ COMPLETE
**Date:** 2026-12-05
**Reference:** `IMPLEMENTATION_PLAN.md` §6 Phase 7 · `RuleBreaker_GDD_Final (1).md` (Instruction Generation System, Difficulty Settings, Compatibility Matrix, Game Modes, Boss Rounds, principles 12, 29, 31–32, 69, 72–77; plan rulings R-6, R-11)

---

## 1. What Phase 7 Was Supposed To Deliver (per plan)

> **Goal:** Five modes + four difficulties + constraint-enforced generator.
> - Mode framework: Classic (turn-based) · Endless (streaming, escalating) · Memory (turn-based, extended activation window — default +50%) · Chaos (streaming + R-11 events) · Hardcore (1 life; timer expiry ends run on all tiers; streaming only in Boss Rounds; Medium fake mistake = combo reset only)
> - Difficulty: multipliers; penalty table; **compatibility matrix enforced in UI** (Memory: no Nightmare; Chaos/Hardcore: no Easy — principle 29 + GDD table)
> - Procedural generator (Endless/Chaos): selects from the 100-rule pool under hard constraints — turn-specific rules reference **future turns only** (principle 12); **every generated sequence simulated through the Modifier Engine to guarantee exactly one correct directive** (principle 75); category weighting 30/25/15/15/10/5; depth-appropriate selection; Identifiers only at 76+ equivalent depth (principle 32); R-6 blue-trap exclusion
> - Streaming compression plumbing (per-tier table), never-overlap guarantee (principles 14, 18)
>
> **Acceptance:** principles 29, 31–32, 72–77; generator fuzz tests (10k sequences, 100% solvable, weighting within tolerance, zero past-turn refs, zero premature Identifiers).

All of it is delivered in `RuleBreaker.Core`. The UI shell that greys out incompatible mode × difficulty tiles is Phase 11; `ModeRules.IsCompatible` exposes the exact truth it reads from.

---

## 2. Delivered Artifacts

```
src/RuleBreaker.Core/
├── Model/
│   ├── GameMode.cs                  Classic · Endless · Memory · Chaos · Hardcore
│   └── TurnContext.cs               SessionConfig (+ GameMode, StartingLives,
│                                    StartingStreamingTier, SessionConfig.ForMode)
├── Systems/
│   ├── ModeRules.cs                 compatibility matrix, lives/window/pacing policies,
│   │                                Nightmare starting tier, Endless drop-rate scaling
│   ├── StreamingPacing.cs           (+ startingTier and tierBoost for Nightmare/SpeedSpike)
│   ├── GameSession.cs               (+ EffectivePacingMode, EnterBossRound/ExitBossRound,
│   │                                ApplySpeedSpike)
│   └── HudSnapshot.cs               (+ GameMode, IsBossRound)
└── Generation/
    ├── DepthSchedule.cs             turn → depth mapping (DefaultEndless unlocks depth 5
    │                                at Turn 51; ClassicEquivalent at Turn 76; Fixed)
    ├── GeneratedTurn.cs             generated instruction, activation, screen text/value,
    │                                simulated resolution, Chaos event tag
    ├── ProceduralGenerator.cs       constraint-enforced Endless/Chaos generator
    ├── ChaosEvents.cs               R-11 ChaosEventKind (6 events) + ChaosEventDirector
    └── ProceduralSessionDriver.cs   loop driver binding generator + Chaos to GameSession

tests/RuleBreaker.Core.Tests/
├── Systems/
│   └── ModeCompatibilityTests.cs    27 tests (20 compatibility cells, Memory +50%, Hardcore
│                                    1-life/Boss streaming, Nightmare Medium start, drops)
└── Generation/
    ├── ProceduralGeneratorTests.cs  9 tests (depth 51 gate, R-6 blue-trap exclusion, Memory
    │                                store-before-recall, Freeze/RetroactiveLie, 10k fuzz)
    └── ChaosEventTests.cs           9 tests (all 6 R-11 events, depth gating, 1k-turn run)
```

Suite: **428 tests / 428 passing** (383 from Phases 0–6, 45 new here). Build: 0 warnings, 0 errors.
Library CLI: **8 rule files, 100 rules, 0 lint errors** · **1 card file, 8 cards, 0 lint errors.**

---

## 3. Mode Policies & User-Locked Defaults

| Mode | Pacing | Allowed Difficulties | Lives | Special Rules |
|---|---|---|---|---|
| **Classic** | Turn-Based (Streaming in Boss) | Easy, Medium, Hard, Nightmare | 3 | Authored sequences (Phase 8/13) |
| **Endless** | Streaming (escalating) | Easy, Medium, Hard, Nightmare | 3 | Procedural; drop rate scales with score |
| **Memory** | Turn-Based | Easy, Medium, Hard *(no Nightmare)* | 3 | Activation window **+50%** (3.0 s base) |
| **Chaos** | Streaming (from start) | Medium, Hard, Nightmare *(no Easy)* | 3 | Procedural + **R-11 random events** |
| **Hardcore** | Turn-Based (Streaming in Boss) | Medium, Hard, Nightmare *(no Easy)* | **1** | Expiry fatal on all tiers; Medium fake = combo reset only |

User-locked Phase 7 defaults (tunable in Phase 14):
- **Endless/Chaos depth schedule (`DepthSchedule.DefaultEndless`):** Depth 1 (Turns 1–7) → Depth 2 (8–14) → Depth 3 (15–29) → Depth 4 (30–50) → **Depth 5 / Mastery at Turn 51** (unlocking Identifiers and Traps).
- **Nightmare streaming start:** Begins one tier higher at **`StreamingSpeed.Medium`** (tier 1: 3.0 s compressed base × 0.5 = 1.5 s), then escalates `Medium → Fast → Maximum`.
- **Memory Mode activation window:** **+50%** longer (`2.0 s × 1.5 = 3.0 s`).

---

## 4. Acceptance Criteria — Verified

| Plan / GDD requirement | Test |
|---|---|
| 5×4 compatibility matrix (principle 29) | `CompatibilityMatrix_MatchesTheGddTable` (all 20 pairs) |
| Memory Mode +50% between-turns window | `MemoryMode_ExtendsActivationWindowByFiftyPercent` |
| Hardcore 1 life; expiry fatal; Medium fake vs Hard fake | `HardcoreMode_StartsWithOneLife_AndEndsOnExpiryAcrossAllAllowedTiers`, `HardcoreMode_MediumFakeMistakeResetsComboWithoutEndingRun_HardEndsRun` |
| Hardcore Boss Round streaming override | `HardcoreMode_StreamsOnlyDuringBossRounds` |
| Nightmare streaming starts at Medium | `NightmareStreaming_StartsAtMediumAndEscalatesToMaximum` |
| Endless card drop scaling at higher scores | `EndlessMode_DropRateIncreasesAtHigherScores` |
| Principle 32: zero Identifiers/Traps before depth 5 | `Generator_EnforcesPrinciple32_ZeroIdentifiersOrTrapsBeforeDepth5` |
| R-6: never place blue-border Trap under Trust Blue | `Generator_EnforcesR6_NeverPlacesBlueBorderTrapWhileTrustBlueIsActive` |
| Memory store-before-recall & ScreenValue | `Generator_MemoryRecallOnlyAppearsAfterStore_AndStoreSuppliesScreenValue` |
| RetroactiveLie live-target & Freeze safety | `Generator_RespectsFreeze_AndRetroactiveLieNeedsLiveTarget`, `EndlessDriver_PlaysFullSessionTurns_AndRespectsFreezeCard` |
| R-11: all 6 Chaos events & depth gating | `ChaosEventTests` (`RuleBurst`, `SpeedSpike`, `FakeShower`, `RestrictionStorm`, `MemoryFlash`, `IdentifierSwap`, 1,000-turn run) |
| 10,000-sequence fuzz: 100% solvable, 30/25/15/15/10/5 weights, zero violations | `Fuzz10000Sequences_AllSolvable_WeightsWithinTolerance_ZeroViolations` |

---

## 5. Design Decisions

| Decision | Why |
|---|---|
| **Post-turn activation for Modifiers/Triggers vs immediate** | Activating `MOD_IGNORE_NEXT` or `MOD_TRUST_BLUE` before `OpenResponseWindow` on the turn the card itself is displayed would cause the modifier to void or classify its own card. Resolving the card on its turn and activating `PostTurnActivation` in `ActivationWindow` keeps self-resolution clean and matches the GDD loop. |
| **Finite procedural lifetimes on Trigger & Identifier rules** | In `data/rules/*.json`, Triggers and Identifiers carry `defaultScope: "Always"`. In an unbounded Endless/Chaos run, permanent `Always` rules would accumulate without limit and break HUD readability; scoping procedural Triggers (5 turns) and Identifiers (6 turns) lets rules rotate cleanly while keeping authored cards untouched. |
| **Depth-gated Chaos events** | `MemoryFlash` unlocks at depth 4 and `FakeShower` / `IdentifierSwap` at depth 5, so Chaos never leaks Identifiers or Traps before depth 5 (principle 32). |
| **Non-breaking `SessionConfig` + `SessionConfig.ForMode`** | Adding optional parameters and a dedicated `ForMode` factory wires all five modes into `GameSession` without altering any of the 383 existing tests. |

---

## 6. Checks That Could Not Run Here

- **UI mode/difficulty greying** — `ModeRules.IsCompatible` and `ModeRules.AllowedDifficulties` supply the rules; Phase 11 renders the selection screen.
- **Level-scripted Classic / Memory / Hardcore progression** — `ProceduralSessionDriver` drives Endless and Chaos; Phase 8 builds the level script loader, validator, and example authored levels.
- **Economy & drop-rate tuning** — `ModeRules.EndlessDropScaleScoreStep` and Chaos event frequencies are named constants ready for Phase 14 balance tuning.
