namespace RuleBreaker.Core.Tests.Meta;

using RuleBreaker.Core.Input;
using RuleBreaker.Core.Meta;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Persistence;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;
using Xunit;

public class MetaAndPersistenceTests
{
    private static string TempProfilePath() =>
        Path.Combine(Path.GetTempPath(), $"rb_profile_{Guid.NewGuid():N}.json");

    [Fact]
    public void ProfileStore_SavesAtomically_AndRecoversFromBackupIfPrimaryCorrupted()
    {
        var path = TempProfilePath();
        try
        {
            var store = new ProfileStore(path);
            var p1 = new PlayerProfile { Currency = 100 };
            store.Save(p1);

            var p2 = new PlayerProfile { Currency = 250 };
            store.Save(p2); // p1 moves to .bak

            File.WriteAllText(path, "{ corrupted json");

            var loaded = store.LoadOrCreate(out var recovered);
            Assert.True(recovered);
            Assert.Equal(100, loaded.Currency);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void MetaController_FullFlow_MenuToPlayToGameOverToMenu_PersistsUnlocksAndScores()
    {
        var path = TempProfilePath();
        try
        {
            var cards = TestPaths.LoadCardLibrary(out _);
            var store = new ProfileStore(path);
            var meta = new MetaController(cards, store);

            Assert.Equal(MetaScreen.MainMenu, meta.CurrentScreen);
            Assert.Equal(1, meta.UnlockedLevelMax);
            Assert.False(meta.TrySelectLevel(2)); // locked

            meta.SelectMode(GameMode.Memory);
            Assert.False(meta.TrySelectDifficulty(Difficulty.Nightmare)); // incompatible
            Assert.True(meta.TrySelectDifficulty(Difficulty.Hard));

            meta.SelectMode(GameMode.Classic);
            meta.Collection.Earn(100);
            var joker = cards.Single(c => c.Effect == CardEffectKind.Joker);
            Assert.True(meta.PurchaseCard(joker.Id));
            meta.SetDeck([joker.Id]);

            var cfg = meta.StartSessionConfig();
            Assert.Equal(MetaScreen.InGame, meta.CurrentScreen);
            Assert.Equal(GameMode.Classic, cfg.GameMode);

            meta.CompleteRun(finalScore: 1200, levelCleared: true);
            Assert.Equal(MetaScreen.GameOver, meta.CurrentScreen);
            Assert.Equal(2, meta.UnlockedLevelMax);
            Assert.Equal(1200, meta.BestScoresByTier[Difficulty.Hard]);

            // Reload from disk in a fresh MetaController
            var reloaded = new MetaController(cards, store);
            Assert.Equal(2, reloaded.UnlockedLevelMax);
            Assert.Equal(1200, reloaded.BestScoresByTier[Difficulty.Hard]);
            Assert.Single(reloaded.SelectedDeck, joker.Id);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void LastTurnRecap_CapturesEvaluatedTurn_AndTogglesWithRKey()
    {
        var session = new GameSession(SessionConfig.ForMode(GameMode.Classic, Difficulty.Medium));
        var controller = new GamePresentationController(session);

        session.ShowInstruction(new Instruction("ACT_CLICK", RuleCategory.Action, "Click Coin", new Directive(CoinAction.Click)));
        session.OpenResponseWindow();
        controller.PointerDown(10, 10);
        controller.PointerUp(10, 10);
        controller.Update(0.35);

        Assert.False(controller.Snapshot.IsRecapOpen);
        Assert.Equal(UiCommand.ShowReplay, controller.HandleKeyboardShortcut(KeyboardShortcut.R));
        Assert.True(controller.Snapshot.IsRecapOpen);

        var recap = controller.Snapshot.LastTurnRecap;
        Assert.NotNull(recap);
        Assert.Equal(1, recap!.TurnNumber);
        Assert.Equal("Click Coin", recap.InstructionText);
        Assert.Equal(CoinAction.Click, recap.ResolvedAction);
        Assert.Equal(CoinAction.Click, recap.PlayerAction);
        Assert.Equal(TurnOutcomeKind.Correct, recap.OutcomeKind);
    }

    [Fact]
    public void MetaController_ExposesCardLibrary_AndPersistsBooleanSettings()
    {
        var path = TempProfilePath();
        try
        {
            var cards = TestPaths.LoadCardLibrary(out _);
            var store = new ProfileStore(path);
            var meta = new MetaController(cards, store);

            Assert.Equal(8, meta.CardLibrary.Count);
            Assert.False(meta.GetBoolSetting("audioMuted", defaultValue: false));
            Assert.True(meta.ToggleBoolSetting("audioMuted", defaultValue: false));

            var reloaded = new MetaController(cards, store);
            Assert.True(reloaded.GetBoolSetting("audioMuted", defaultValue: false));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void MetaRun_EarnsMilestoneCurrencyAndCard_ReturnsUnusedCards_AndPersists()
    {
        var path = TempProfilePath();
        try
        {
            var rules = TestPaths.LoadLibrary(out _);
            var cards = TestPaths.LoadCardLibrary(out _);
            var store = new ProfileStore(path);
            var meta = new MetaController(cards, store);

            var freeze = cards.Single(c => c.Effect == CardEffectKind.Freeze);
            meta.Collection.Add(freeze, 1);
            meta.SetDeck([freeze.Id]);

            var cfg = meta.StartSessionConfig();
            var session = new GameSession(cfg);
            var cardSession = CardSession.Begin(session, meta.Collection, meta.SelectedDeck, new CardEffectEngine(rules));
            Assert.Equal(0, meta.Collection.CountOf(freeze.Id)); // held by loadout

            var acq = new CardAcquisition(cards, new Random(7));
            var reward = acq.ForLevelCompletion();
            meta.Collection.Add(reward, reward.Offered[0]);
            meta.Collection.Earn(CardAcquisition.CurrencyFor(CardRewardSource.LevelCompletion));

            meta.CompleteRun(finalScore: 800, levelCleared: true, cardSession);

            // Unused Freeze returned + chosen level reward persisted + currency saved.
            var reloaded = new MetaController(cards, store);
            Assert.True(reloaded.Collection.CountOf(freeze.Id) >= 1);
            Assert.Equal(25, reloaded.Collection.Currency);
            Assert.True(reloaded.Collection.TotalCopies >= 2);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }

    [Fact]
    public void MetaController_ReportsLoadedFromCorruptBackup_WhenPrimaryIsInvalid()
    {
        var path = TempProfilePath();
        try
        {
            var cards = TestPaths.LoadCardLibrary(out _);
            var store = new ProfileStore(path);
            var meta = new MetaController(cards, store);
            Assert.False(meta.LoadedFromCorruptBackup);

            meta.UpdateSetting("audioMuted", "True");
            meta.UpdateSetting("penaltyTooltip", "False"); // writes .bak

            File.WriteAllText(path, "{ invalid json");
            var recovered = new MetaController(cards, store);
            Assert.True(recovered.LoadedFromCorruptBackup);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(path + ".bak")) File.Delete(path + ".bak");
        }
    }
}
