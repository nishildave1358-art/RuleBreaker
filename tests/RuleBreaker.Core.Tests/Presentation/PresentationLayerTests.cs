namespace RuleBreaker.Core.Tests.Presentation;

using RuleBreaker.Core.Engine;
using RuleBreaker.Core.Input;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;
using RuleBreaker.Core.Theme;
using Xunit;

public class PresentationLayerTests
{
    [Fact]
    public void ThemePalette_ResolvesAllColorsWithinGddHexRanges()
    {
        AssertInRange("NearBlack", ThemePalette.NearBlack);
        AssertInRange("MutedGrey", ThemePalette.MutedGrey);
        AssertInRange("White", ThemePalette.White);
        AssertInRange("Gold", ThemePalette.Gold);
        AssertInRange("DeepRed", ThemePalette.DeepRed);
        AssertInRange("BrightRed", ThemePalette.BrightRed);
        AssertInRange("Blue", ThemePalette.Blue);
        AssertInRange("Amber", ThemePalette.Amber);
        AssertInRange("Purple", ThemePalette.Purple);

        Assert.True(ThemePalette.TimerOrange.R >= ThemePalette.BrightRed.R && ThemePalette.TimerOrange.R <= ThemePalette.Amber.R
            || ThemePalette.TimerOrange.R <= ThemePalette.BrightRed.R && ThemePalette.TimerOrange.R >= ThemePalette.Amber.R);
    }

    [Fact]
    public void InstructionCard_StylesAllCategories_AndKeepsDefaultTrapsIdenticalToStandard()
    {
        var state = new RuleSetState();
        var memory = new MemoryBank();
        memory.Store(MemoryKeys.Number, "7");

        var action = new Instruction("ACT_CLICK", RuleCategory.Action, "Click Coin", new Directive(CoinAction.Click));
        var trap = new Instruction("TRP_CLICK_NOW", RuleCategory.Trap, "CLICK NOW", new Directive(CoinAction.Click), IsFakeByOrigin: true);
        var modifier = new Instruction("MOD_LIE_NEXT", RuleCategory.Modifier, "Next Instruction Is A Lie", null, ModifierSubType: ModifierSubType.Inversion, InversionKind: InversionKind.Lie);
        var restriction = new Instruction("RST_NO_CLICK", RuleCategory.Restriction, "Do Not Click", new Directive(CoinAction.Click));
        var trigger = new Instruction("TRG_RATE", RuleCategory.Trigger, "Click When You See RATE", new Directive(CoinAction.Click, "RATE"), TriggerWord: "RATE");
        var recall = new Instruction("MEM_ODD", RuleCategory.Memory, "Click If Number Was Odd", new Directive(CoinAction.Click), MemoryTask: MemoryTask.NumberIsOdd);

        var actionVm = InstructionCardViewModel.From(action, null, state, memory, null, 1);
        var trapVm = InstructionCardViewModel.From(trap, null, state, memory, null, 1);

        // Principle 20: Trap without active Identifier looks identical to Standard card.
        Assert.Equal(CardVisualCategory.Standard, actionVm.VisualCategory);
        Assert.Equal(CardVisualCategory.Standard, trapVm.VisualCategory);
        Assert.Equal(actionVm.SurfaceColor, trapVm.SurfaceColor);
        Assert.Equal(actionVm.BorderColor, trapVm.BorderColor);
        Assert.Equal(actionVm.HeaderColor, trapVm.HeaderColor);
        Assert.False(trapVm.IsClassifiedFake);

        var modVm = InstructionCardViewModel.From(modifier, null, state, memory, null, 1);
        Assert.Equal(ThemePalette.Purple, modVm.BorderColor);
        Assert.Equal(ThemePalette.Purple, modVm.HeaderColor);

        var rstVm = InstructionCardViewModel.From(restriction, null, state, memory, null, 1);
        Assert.Equal(ThemePalette.BrightRed, rstVm.AccentColor);

        var trgVm = InstructionCardViewModel.From(trigger, null, state, memory, null, 1);
        Assert.Equal("RATE", trgVm.HighlightedKeyword);
        Assert.Equal(ThemePalette.Amber, trgVm.AccentColor);

        var memVm = InstructionCardViewModel.From(recall, null, state, memory, null, 1);
        Assert.Equal("7", memVm.MemoryDisplayValue);
        Assert.Equal(ThemePalette.Amber, memVm.AccentColor);
    }

    [Fact]
    public void InstructionCard_ShowsIgnoredStamp_AndBlueTrustedBorder()
    {
        var engine = new ModifierEngine();
        var trustBlue = ActiveRule.Always(
            new Instruction("MOD_TRUST_BLUE", RuleCategory.Modifier, "Only Trust Blue Instruction Cards", null,
                ModifierSubType: ModifierSubType.Identifier, IdentifierMode: IdentifierMode.TrustOnly,
                Visual: new VisualMetadata(BorderBlue: true)),
            activatedAtTurn: 1);

        var trapBlue = new Instruction("TRP_BAIT", RuleCategory.Trap, "BAIT", new Directive(CoinAction.Click),
            IsFakeByOrigin: true, Visual: new VisualMetadata(BorderBlue: true));

        var state = new RuleSetState().Activate(trustBlue);
        var resTrusted = engine.Resolve(trapBlue, new ResolutionContext(state, 2));
        var trustedVm = InstructionCardViewModel.From(trapBlue, resTrusted, state, new MemoryBank(), null, 2);

        Assert.True(trustedVm.IsTrusted);
        Assert.Equal(ThemePalette.Blue, trustedVm.BorderColor);

        var ignoreState = new RuleSetState().Activate(ActiveRule.ForNextInstruction(
            new Instruction("MOD_IGNORE_NEXT", RuleCategory.Modifier, "Ignore Next Instruction", null,
                ModifierSubType: ModifierSubType.Ignore),
            activatedAtTurn: 1));
        var act = new Instruction("ACT_CLICK", RuleCategory.Action, "Click", new Directive(CoinAction.Click));
        var resIgnored = engine.Resolve(act, new ResolutionContext(ignoreState, 2));
        var ignoredVm = InstructionCardViewModel.From(act, resIgnored, ignoreState, new MemoryBank(), null, 2);

        Assert.True(ignoredVm.IsIgnored);
        Assert.Equal("IGNORED", ignoredVm.IgnoreStampText);
        Assert.Equal(ThemePalette.MutedGrey, ignoredVm.SurfaceColor);
    }

    [Fact]
    public void ActiveRulesPanel_StressTestWithTwelveRules_PrioritizesAndShiftsIdentifierBlueToRed()
    {
        var state = new RuleSetState();
        for (var i = 1; i <= 10; i++)
        {
            state = state.Activate(ActiveRule.ForTurns(
                new Instruction($"RST_{i}", RuleCategory.Restriction, $"Do Not Click {i}", new Directive(CoinAction.Click)),
                activatedAtTurn: 1,
                turns: 20 - i));
        }

        // Add a Lie and an Identifier so inverted Identifier shifts Blue -> BrightRed.
        state = state.Activate(ActiveRule.ForNextInstruction(
            new Instruction("MOD_LIE_NEXT", RuleCategory.Modifier, "Next Instruction Is A Lie", null,
                ModifierSubType: ModifierSubType.Inversion, InversionKind: InversionKind.Lie),
            activatedAtTurn: 5));

        state = state.Activate(ActiveRule.Always(
            new Instruction("MOD_IGNORE_FLASHING", RuleCategory.Modifier, "Ignore Flashing Instructions", null,
                ModifierSubType: ModifierSubType.Identifier, IdentifierMode: IdentifierMode.Deny,
                Visual: new VisualMetadata(Flashing: true)),
            activatedAtTurn: 6));

        var panel = ActiveRulesPanelViewModel.Build(state, currentTurn: 6, maxVisible: 8);

        Assert.Equal(12, panel.AllRules.Count);
        Assert.Equal(8, panel.VisibleRules.Count);
        Assert.Equal(4, panel.OverflowCount);
        Assert.True(panel.VisibleRules.Zip(panel.VisibleRules.Skip(1), (a, b) => a.ActivationOrder < b.ActivationOrder).All(x => x));

        Assert.Equal(ThemePalette.Purple, panel.ModifierStatus.StatusColor);
        Assert.True(panel.ModifierStatus.IsParityInverted);

        Assert.True(panel.IdentifierStatus.HasActiveIdentifier);
        Assert.True(panel.IdentifierStatus.IsInverted);
        Assert.Equal(ThemePalette.BrightRed, panel.IdentifierStatus.StatusColor);
    }

    [Fact]
    public void TimerVisualState_TransitionsAmberToOrangeToRed_AndBoldensInStreaming()
    {
        var session = new GameSession(SessionConfig.ForMode(GameMode.Endless, Difficulty.Medium));
        session.ShowInstruction(new Instruction("ACT_CLICK", RuleCategory.Action, "Click", new Directive(CoinAction.Click)));
        session.OpenResponseWindow(); // 5.0s Slow streaming

        var start = TimerVisualState.Capture(session);
        Assert.Equal(ThemePalette.Amber, start.BarColor);
        Assert.True(start.IsBolder);
        Assert.Equal(0.25, start.StreamingTensionIntensity);

        session.Advance(4.05); // 0.95s remaining = 19% -> Warning Orange
        var warn = TimerVisualState.Capture(session);
        Assert.True(warn.IsWarning);
        Assert.False(warn.IsCritical);
        Assert.Equal(ThemePalette.TimerOrange, warn.BarColor);

        session.Advance(0.50); // 0.45s remaining = 9% -> Critical BrightRed
        var crit = TimerVisualState.Capture(session);
        Assert.True(crit.IsCritical);
        Assert.Equal(ThemePalette.BrightRed, crit.BarColor);
    }

    [Fact]
    public void PenaltyPreviewTooltip_IsShownOnEasyAndMedium_HiddenOnHardAndNightmare()
    {
        Assert.NotNull(PenaltyPreviewTooltip.For(Difficulty.Easy));
        Assert.NotNull(PenaltyPreviewTooltip.For(Difficulty.Medium));
        Assert.Null(PenaltyPreviewTooltip.For(Difficulty.Hard));
        Assert.Null(PenaltyPreviewTooltip.For(Difficulty.Nightmare));
    }

    [Fact]
    public void Controller_HandlesF2HudToggle_EscapePause_CardLoadoutGlowAndAll8VfxCues()
    {
        var rules = TestPaths.LoadLibrary(out _);
        var cards = TestPaths.LoadCardLibrary(out _);

        var freeze = cards.Single(c => c.Effect == CardEffectKind.Freeze);
        var joker = cards.Single(c => c.Effect == CardEffectKind.Joker);

        var collection = new CardCollection();
        collection.Add(freeze, 1);
        collection.Add(joker, 1);

        var session = new GameSession(SessionConfig.ForMode(GameMode.Classic, Difficulty.Medium));
        var cardSession = CardSession.Begin(session, collection, [freeze.Id, joker.Id], new CardEffectEngine(rules, new Random(1)));
        var controller = new GamePresentationController(session, cardSession);

        // F2 toggles HUD visibility; Escape pauses session.
        Assert.True(controller.Snapshot.IsHudVisible);
        Assert.Equal(UiCommand.ToggleHud, controller.HandleKeyboardShortcut(KeyboardShortcut.F2));
        Assert.False(controller.Snapshot.IsHudVisible);
        Assert.Equal(UiCommand.PauseMenu, controller.HandleKeyboardShortcut(KeyboardShortcut.Escape));
        Assert.True(session.IsPaused);
        controller.HandleKeyboardShortcut(KeyboardShortcut.Escape);
        Assert.False(session.IsPaused);

        // Turn 1: wrong click -> Joker absorbs -> JokerGoldFlash ("MISTAKE CANCELLED") + activation window opens.
        session.ShowInstruction(new Instruction("ACT_HOLD", RuleCategory.Action, "Hold", new Directive(CoinAction.Hold)));
        session.OpenResponseWindow();

        // While response window is open, Manual slot is NOT clickable and dimmed.
        Assert.False(controller.Snapshot.LoadoutSlots[0].IsClickable);

        controller.PointerDown(10, 10);
        controller.PointerUp(10, 10);
        controller.Update(0.35); // flush double-click window -> commits Click -> wrong action!

        Assert.Equal(TurnPhase.ActivationWindow, session.Phase);
        var cues = controller.ReadVfxCues();
        Assert.Contains(cues, c => c.Kind == VfxCueKind.JokerGoldFlash && c.BannerText == "MISTAKE CANCELLED");

        // Now slot 0 (Freeze, Manual) glows Gold & is clickable; slot 1 (Joker) is consumed!
        var snap = controller.Snapshot;
        Assert.True(snap.LoadoutSlots[0].IsClickable);
        Assert.Equal(ThemePalette.Gold, snap.LoadoutSlots[0].BorderColor);
        Assert.True(snap.LoadoutSlots[1].IsConsumed);
        Assert.False(snap.LoadoutSlots[2].IsOccupied);

        var freezeRes = controller.ActivateLoadoutSlot(0);
        Assert.NotNull(freezeRes);
        Assert.True(freezeRes!.Applied);
        Assert.Contains(controller.ReadVfxCues(), c => c.Kind == VfxCueKind.FreezeClockHalt);

        // All 8 card effects map to a VfxCue cleanly.
        foreach (var effect in Enum.GetValues<CardEffectKind>())
        {
            var cue = VfxCue.FromCardEffect(effect);
            Assert.NotNull(cue);
        }
    }

    [Fact]
    public void PresentationSnapshot_ExposesAmbientScreenText_WhenPresent()
    {
        var session = new GameSession(SessionConfig.ForMode(GameMode.Classic, Difficulty.Medium));
        var controller = new GamePresentationController(session);

        session.ShowInstruction(
            new Instruction("ACT_CLICK", RuleCategory.Action, "Click The Coin", new Directive(CoinAction.Click)),
            screenText: "BLUE");
        Assert.Equal("BLUE", controller.Snapshot.ScreenText);

        session.OpenResponseWindow();
        session.ConfirmNoInput();
        session.ResolveEvaluation();
        session.ResolveAutoCardCheck();
        session.CloseActivationWindow();

        session.ShowInstruction(
            new Instruction("ACT_HOLD", RuleCategory.Action, "Hold The Coin", new Directive(CoinAction.Hold)));
        Assert.Null(controller.Snapshot.ScreenText);
    }

    [Fact]
    public void VfxCue_FromChaosEvent_CoversAllSixChaosEvents()
    {
        foreach (var kind in Enum.GetValues<RuleBreaker.Core.Generation.ChaosEventKind>())
        {
            var cue = VfxCue.FromChaosEvent(kind);
            Assert.False(string.IsNullOrWhiteSpace(cue.BannerText));
        }
    }

    private static void AssertInRange(string colorName, ColorRgb rgb)
    {
        var spec = ThemeColors.GetByName(colorName);
        var min = ThemePalette.ParseHex(spec.HexMin);
        var max = ThemePalette.ParseHex(spec.HexMax);

        Assert.InRange(rgb.R, Math.Min(min.R, max.R), Math.Max(min.R, max.R));
        Assert.InRange(rgb.G, Math.Min(min.G, max.G), Math.Max(min.G, max.G));
        Assert.InRange(rgb.B, Math.Min(min.B, max.B), Math.Max(min.B, max.B));
    }
}
