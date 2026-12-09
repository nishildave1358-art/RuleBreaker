namespace RuleBreaker.Core.Meta;

using RuleBreaker.Core.Model;
using RuleBreaker.Core.Persistence;
using RuleBreaker.Core.Systems;

public enum MetaScreen
{
    MainMenu,
    ModeSelect,
    DifficultySelect,
    LevelSelect,
    DeckSelect,
    Collection,
    Shop,
    Settings,
    Leaderboards,
    InGame,
    PauseOverlay,
    GameOver,
}

/// <summary>
/// Full meta-game shell state machine (plan §6 Phase 11):
/// MainMenu → ModeSelect → DifficultySelect → LevelSelect/DeckSelect → InGame →
/// PauseOverlay / GameOver → MainMenu, plus Collection, Shop, Settings (F1), and
/// Leaderboard UI shells.
/// </summary>
public sealed class MetaController
{
    private const string UnlockedLevelSettingKey = "unlockedLevel";

    private readonly IReadOnlyList<CardDefinition> _cardLibrary;
    private readonly ProfileStore? _store;
    private readonly CardAcquisition _acquisition;
    private readonly Dictionary<Difficulty, int> _bestScores = [];
    private readonly Dictionary<string, string> _settings = new(StringComparer.OrdinalIgnoreCase);

    public MetaController(
        IReadOnlyList<CardDefinition> cardLibrary,
        ProfileStore? store = null,
        Random? random = null)
    {
        _cardLibrary = cardLibrary ?? throw new ArgumentNullException(nameof(cardLibrary));
        _store = store;
        _acquisition = new CardAcquisition(_cardLibrary, random);

        var loadedFromBackup = false;
        var profile = _store?.LoadOrCreate(out loadedFromBackup) ?? new PlayerProfile();
        LoadedFromCorruptBackup = loadedFromBackup;
        Collection = profile.ToCollection(_cardLibrary, out _);

        foreach (var (tierName, score) in profile.BestScoresByTier)
        {
            if (Enum.TryParse<Difficulty>(tierName, ignoreCase: true, out var tier))
                _bestScores[tier] = score;
        }

        foreach (var (k, v) in profile.Settings)
            _settings[k] = v;

        if (_settings.TryGetValue(UnlockedLevelSettingKey, out var lvlStr)
            && int.TryParse(lvlStr, out var unlocked)
            && unlocked >= 1)
        {
            UnlockedLevelMax = Math.Min(100, unlocked);
        }

        SelectedDeck = profile.LastLoadout
            .Where(id => Collection.CountOf(id) > 0)
            .Take(CardLoadout.MaxSlots)
            .ToList();
    }

    public MetaScreen CurrentScreen { get; private set; } = MetaScreen.MainMenu;
    public bool LoadedFromCorruptBackup { get; }
    public IReadOnlyList<CardDefinition> CardLibrary => _cardLibrary;
    public CardCollection Collection { get; }
    public GameMode SelectedMode { get; private set; } = GameMode.Classic;
    public Difficulty SelectedDifficulty { get; private set; } = Difficulty.Medium;
    public int SelectedLevelId { get; private set; } = 1;
    public int UnlockedLevelMax { get; private set; } = 1;
    public IReadOnlyList<string> SelectedDeck { get; private set; }
    public IReadOnlyDictionary<Difficulty, int> BestScoresByTier => _bestScores;
    public IReadOnlyDictionary<string, string> Settings => _settings;

    public void NavigateTo(MetaScreen screen) => CurrentScreen = screen;

    public void SelectMode(GameMode mode)
    {
        SelectedMode = mode;
        if (!ModeRules.IsCompatible(mode, SelectedDifficulty))
            SelectedDifficulty = ModeRules.AllowedDifficulties(mode)[0];
    }

    public bool TrySelectDifficulty(Difficulty difficulty)
    {
        if (!ModeRules.IsCompatible(SelectedMode, difficulty))
            return false;

        SelectedDifficulty = difficulty;
        return true;
    }

    public bool TrySelectLevel(int levelId)
    {
        if (levelId < 1 || levelId > UnlockedLevelMax)
            return false;

        SelectedLevelId = levelId;
        return true;
    }

    public void SetDeck(IEnumerable<string> cardIds)
    {
        var loadout = Collection.BuildLoadout(cardIds);
        SelectedDeck = loadout.Cards.Select(c => c.Id).ToList();
        SaveProfile();
    }

    public bool PurchaseCard(string cardId)
    {
        if (!_acquisition.TryPurchase(Collection, cardId))
            return false;

        SaveProfile();
        return true;
    }

    public void UpdateSetting(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Setting key must not be empty.", nameof(key));

        _settings[key] = value;
        SaveProfile();
    }

    public bool GetBoolSetting(string key, bool defaultValue = false) =>
        _settings.TryGetValue(key, out var raw) && bool.TryParse(raw, out var parsed)
            ? parsed
            : defaultValue;

    public bool ToggleBoolSetting(string key, bool defaultValue = false)
    {
        var next = !GetBoolSetting(key, defaultValue);
        UpdateSetting(key, next.ToString());
        return next;
    }

    public SessionConfig StartSessionConfig(double baseTimerSec = 6.0)
    {
        CurrentScreen = MetaScreen.InGame;
        return SessionConfig.ForMode(SelectedMode, SelectedDifficulty, baseTimerSec);
    }

    public void CompleteRun(int finalScore, bool levelCleared, CardSession? cardSession = null)
    {
        cardSession?.EndSession();

        if (!_bestScores.TryGetValue(SelectedDifficulty, out var prev) || finalScore > prev)
            _bestScores[SelectedDifficulty] = finalScore;

        if (levelCleared && !ModeRules.UsesProceduralGeneration(SelectedMode) && SelectedLevelId >= UnlockedLevelMax)
            UnlockedLevelMax = Math.Min(100, SelectedLevelId + 1);

        CurrentScreen = MetaScreen.GameOver;
        SaveProfile();
    }

    public void SaveProfile()
    {
        if (_store is null) return;

        _settings[UnlockedLevelSettingKey] = UnlockedLevelMax.ToString();
        var loadout = SelectedDeck.Count > 0 ? Collection.BuildLoadout(SelectedDeck) : null;
        var profile = PlayerProfile.From(Collection, loadout, _bestScores, _settings);
        _store.Save(profile);
    }
}
