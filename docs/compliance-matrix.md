# RuleBreaker V1 — 80-Principle Compliance Matrix

Every locked design principle (Q1–Q15, `RuleBreaker_GDD_Final (1).md` #1–#80) mapped to its implementation and verification evidence.

| Principles | Topic | Implementation | Verification |
|---|---|---|---|
| **1–2** | Inversion parity (odd/even) & non-binary "Do Not" | `ModifierEngine.ComputeInversion`, `EvaluateDirective` | `ModifierEngineGddTableTests` |
| **3–4, 8** | Retroactive Lie forward-only; dead rules stay dead; Echo-only resurrection | `ActiveRule.ForRetroactiveLie`, `RuleSetState.TickExpiry`, `CardEffectEngine.ApplyEcho` | `ModifierEngineGddTableTests`, `CardEffectTests` |
| **5–6** | Ignored instruction visible + IGNORED stamp; scope = 1 next instruction | `ModifierEngine.ResolveViaIgnore`, `InstructionCardViewModel`, `InstructionCardView` | `ModifierEngineGddTableTests`, `PresentationLayerTests` |
| **7** | Conflict resolution (newest active wins, always 1 directive) | `ModifierEngine.ResolveConflicts` | `ModifierEngineGddTableTests`, fuzz tests |
| **9–11** | One instruction = one turn; global turn counter; turn-based countdowns | `GameSession.ShowInstruction`, `ActiveRule.RemainingTurns` | `GameSessionLoopTests` |
| **12** | Future-turn references only | `TurnContext.ValidateFutureTurnReference`, `ProceduralRuleGenerator`, `LevelValidator` | `GameSessionLoopTests`, `ProceduralGeneratorTests`, `LevelAuthoringTests` |
| **13–18** | Response timer; streaming compression (never 0); Time Warp multiplier; window timing | `TimerTable`, `GameSession.OpenResponseWindow`, `ResolveAutoCardCheck` | `TimerSystemTests`, `GameSessionLoopTests`, `CardEffectTests` |
| **19–23** | Fake identification via rules; identical default Trap; Identifier trust inversion | `ModifierEngine.TryClassifyAsFakeViaIdentifiers`, `InstructionCardViewModel` | `ModifierEngineGddTableTests`, `PresentationLayerTests` |
| **24–28** | Final-action eval; Source A/B tracing; Easy/Medium/Hard/Nightmare fake penalties | `SourceTracker`, `PenaltyRules`, `RunState.Settle` | `PenaltyMatrixTests`, `RunStateTests` |
| **29–32** | Difficulty orthogonal to levels; timer multipliers; Depth 5 / Level 76+ Identifiers | `DifficultyRules`, `ModeRules`, `DepthSchedule`, `LevelValidator`, `RuleLibraryLinter` | `ModeCompatibilityTests`, `ProceduralGeneratorTests` |
| **33** | Per-tier global leaderboards | `LeaderboardBoardId`, `InMemoryLeaderboardBackend` | `LeaderboardTests` |
| **34** | Visual traps vs fake instructions | `SourceTracker`, `WordMatcher` | `Phase4ContentRulesTests` |
| **35–48** | 4 card acquisition channels; earned currency; persistence; 3-slot loadout; hybrid Auto/Manual; Joker/Shield/RuleBomb; milestones | `CardCollection`, `CardAcquisition`, `CardSession`, `CardEffectEngine`, `PlayerProfile`, `ProfileStore` | `CardLibraryTests`, `CardCollectionTests`, `CardEffectTests`, `CardAcquisitionTests`, `PlayerProfileTests` |
| **49–54** | PC-only V1; mouse-first gestures; 10 UI-only keyboard shortcuts; 16:9 / 1920×1080+ | `GestureRecognizer`, `SessionInputAdapter`, `KeyboardShortcuts`, `DisplaySpec` | `GestureRecognizerTests`, `KeyboardShortcutTests`, `DisplaySpecTests`, `ReleaseComplianceTests` |
| **55–57** | 2.5D psychological look; fixed static 30–45° camera (38°) | `WorldStage` | `WorldStage.cs` + Godot runtime launch |
| **58–66** | 9-color functional system; color-mechanic unification (Blue trust) | `ThemeColors`, `ThemePalette`, `GameTheme`, `InstructionCardViewModel` | `ThemeColorsTests`, `PresentationLayerTests` |
| **67–71** | 100 base rules; 30/25/15/15/10/5 split; Identifiers within Modifier 25% | `data/rules/*.json`, `RuleLibraryLinter` | `RuleLibraryTests`, `--library` CLI |
| **72–76** | Hybrid generation (hand-crafted 1–100 + procedural Endless/Chaos); 10k fuzz constraints | `ProceduralRuleGenerator`, `ChaosEventDirector`, `LevelValidator`, `data/levels/*.json` | `ProceduralGeneratorTests` (10k fuzz), `ChaosEventTests`, `ReleaseComplianceTests` |
| **77–80** | V1 Boss Round existing mechanics only; Modifier Engine foundation for future expansion | `BossRoundConfig`, `LevelValidator`, `ModifierEngine` | `LevelAuthoringTests`, `ReleaseComplianceTests` |
