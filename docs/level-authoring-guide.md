# RuleBreaker — Level Authoring Guide (Levels 1–100 & Boss Rounds)

This guide explains how to author hand-crafted levels in `data/levels/*.json` without touching C# code.

## 1. Progression Tiers & Depth Gating

| Tier | Levels | Max `introDepth` | Allowed Mechanics |
|---|---|---|---|
| **Learning** | 1–10 | `1` | Single instructions, long base timers, `Action` + `Restriction` only |
| **Building** | 11–25 | `2` | Multi-turn stacking, first `Modifier` (`Lie` / `Reverse` / `Ignore`) and `Trigger` rules |
| **Intermediate** | 26–50 | `3` | `RetroactiveLie` (`MOD_PREVIOUS_LIE`), category-scoped `Ignore`, deeper inversions |
| **Advanced** | 51–75 | `4` | `Memory` store & recall rules (`MEM_REMEMBER_*` before recall) |
| **Mastery** | 76–100 | `5` | Full priority system, `Identifier` rules, `Trap` cards |

## 2. Level JSON Template

```json
{
  "levelId": 7,
  "mode": "Classic",
  "baseTimerSec": 6.5,
  "script": [
    { "atTurn": 1, "spawn": ["ACT_CLICK"], "note": "warm-up" },
    { "atTurn": 2, "spawn": ["RST_NO_CLICK"], "durationTurns": 3 },
    { "atTurn": 3, "spawn": ["MOD_LIE_NEXT"], "note": "teach inversion" },
    { "atTurn": 4, "spawn": ["ACT_HOLD_COIN"] }
  ],
  "boss": null
}
```

### Field Reference
- `levelId`: `1..100`
- `mode`: `"Classic"`, `"Memory"`, or `"Hardcore"` (never `"Endless"` or `"Chaos"`).
- `baseTimerSec`: positive base response timer in seconds (multiplied by Difficulty at runtime).
- `script`: ordered list of turns (`atTurn >= 1`, strictly ascending).
  - `spawn`: array of rule IDs from `data/rules/*.json` (`spawn[0]` is displayed).
  - `durationTurns` *(optional)*: overrides turn duration for multi-turn Restrictions/Modifiers.
  - `screenText` *(optional)*: ambient text for `Trigger` exact-word matching (e.g. `"RATE"`).
  - `screenValue` *(optional)*: required on `Memory` store turns (e.g. `"7"`, `"Blue"`, `"Star"`, `"RATE"`).
- `boss` *(optional)*: `{ "enabled": true, "turnsPerTier": 10, "startingSpeed": "Slow", "title": "..." }`. Uses existing mechanics only (principle 77).

## 3. Validating Your Levels

Run the validator CLI from `Project_RuleBreaker/`:

```powershell
dotnet run --project tools/RuleBreaker.Tools.LevelValidator -- --levels data/levels/*.json
```

The validator checks tier gating, ascending turn numbers, R-6 blue-trap exclusion, Memory store-before-recall, RetroactiveLie targets, Boss Round schedules, and simulates every turn through `ModifierEngine`.
