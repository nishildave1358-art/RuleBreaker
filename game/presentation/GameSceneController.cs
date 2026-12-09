namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Audio;
using RuleBreaker.Core.Content;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Input;
using RuleBreaker.Core.Levels;
using RuleBreaker.Core.Meta;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Persistence;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;
using RuleBreaker.Game.Audio;

/// <summary>
/// Scene root controller bridging Godot input/UI with <see cref="MetaController"/>,
/// <see cref="GamePresentationController"/>, <see cref="ProceduralSessionDriver"/>,
/// and <see cref="LevelSessionRunner"/>.
/// </summary>
public partial class GameSceneController : Node
{
    private WorldStage _world = null!;
    private CoinView _coin = null!;
    private HudView _hud = null!;
    private FxOverlayView _fx = null!;
    private AudioPlayerService _audio = null!;
    private MetaMenuView _overlay = null!;

    private IReadOnlyList<RuleDefinition> _rulePool = Array.Empty<RuleDefinition>();
    private IReadOnlyList<CardDefinition> _cardPool = Array.Empty<CardDefinition>();
    private Dictionary<int, LevelScript> _levelsById = [];
    private MetaController _meta = null!;

    private GamePresentationController? _controller;
    private CardSession? _cardSession;
    private ProceduralSessionDriver? _proceduralDriver;
    private LevelSessionRunner? _levelRunner;
    private readonly AudioDirector _audioDirector = new();

    private Vector2 _pressOrigin;
    private bool _pointerDown;
    private int _appliedPostTurnForTurn;
    private bool _runCompleted;
    private bool _inRunSettingsOpen;

    public override void _Ready()
    {
        _world = new WorldStage();
        _coin = new CoinView();
        _hud = new HudView();
        _fx = new FxOverlayView();
        _audio = new AudioPlayerService();
        _overlay = new MetaMenuView();

        AddChild(_world);
        AddChild(_coin);
        AddChild(_hud);
        AddChild(_fx);
        AddChild(_audio);
        AddChild(_overlay);

        LoadContentAndProfile();
        WireEvents();
        ApplyAudioAndTooltipSettings();

        _meta.NavigateTo(MetaScreen.MainMenu);
        _hud.SetMenuMode(true);
        _overlay.RenderScreen(_meta);
    }

    public override void _Process(double delta)
    {
        if (_controller is null || _meta.CurrentScreen != MetaScreen.InGame)
            return;

        if (!_runCompleted)
        {
            _controller.Update(delta);
            var session = _controller.Session;

            _audioDirector.OnTimerUpdated(session);
            _audioDirector.SyncActivationWindow(session.Phase == TurnPhase.ActivationWindow);

            if (session.Phase == TurnPhase.ActivationWindow && _appliedPostTurnForTurn != session.TurnNumber)
            {
                _proceduralDriver?.ApplyPostTurnActivation();
                _levelRunner?.ApplyPostTurnActivation();
                _appliedPostTurnForTurn = session.TurnNumber;
            }

            if (session.IsGameOver || (_levelRunner is not null && _levelRunner.IsCompleted))
            {
                CompleteCurrentRun(cleared: !session.IsGameOver && (_levelRunner?.IsCompleted ?? false));
            }
            else if (session.Phase == TurnPhase.TurnComplete)
            {
                StartNextTurn();
            }
        }

        foreach (var fb in _controller.ReadCoinFeedback())
            _coin.ApplyFeedback(fb, GetViewport().GetMousePosition() - _pressOrigin);

        foreach (var cue in _controller.ReadVfxCues())
        {
            _fx.Play(cue);
            if (_controller.Session.LastSettlement is { } s)
                _audioDirector.OnSettlement(s, _controller.Session.Config.Difficulty);
            if (cue.Kind == VfxCueKind.CorrectGoldPulse) _coin.PulseCorrect();
            else if (cue.Kind == VfxCueKind.PenaltyBrightRedFlash) _coin.FlashPenalty();
        }

        foreach (var audioCue in _audioDirector.ReadCues())
            _audio.Play(audioCue);

        var snapshot = _controller.Snapshot;
        _world.SetStreamingTension(snapshot.Timer.StreamingTensionIntensity);
        _fx.SetStreamingTension(snapshot.Timer.StreamingTensionIntensity);
        _hud.Render(snapshot);

        if (_runCompleted)
            _overlay.ShowGameOver(snapshot.Hud.Score, snapshot.Hud.TurnNumber, !snapshot.Hud.IsGameOver);
        else if (_inRunSettingsOpen)
            return;
        else if (snapshot.Hud.IsPaused)
            _overlay.ShowPause();
        else if (snapshot.IsRecapOpen)
            _overlay.ShowRecap(snapshot.LastTurnRecap, true);
        else
            _overlay.HideOverlay();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            var mapped = MapKey(key.Keycode);
            if (mapped is { } shortcut)
                HandleShortcut(shortcut);
            return;
        }

        if (_controller is null || _runCompleted || _meta.CurrentScreen != MetaScreen.InGame)
            return;

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            var pos = mb.Position;
            if (mb.Pressed)
            {
                _pointerDown = true;
                _pressOrigin = pos;
                _controller.PointerDown(pos.X, pos.Y);
            }
            else if (_pointerDown)
            {
                _pointerDown = false;
                _controller.PointerUp(pos.X, pos.Y);
            }
        }
        else if (@event is InputEventMouseMotion mm && _pointerDown)
        {
            _controller.PointerMove(mm.Position.X, mm.Position.Y);
        }
    }

    private void LoadContentAndProfile()
    {
        var rulesDir = ProjectSettings.GlobalizePath("res://../data/rules");
        var cardsDir = ProjectSettings.GlobalizePath("res://../data/cards");
        var levelsDir = ProjectSettings.GlobalizePath("res://../data/levels");

        var ruleFiles = Directory.GetFiles(rulesDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        var cardFiles = Directory.GetFiles(cardsDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        var levelFiles = Directory.GetFiles(levelsDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();

        _rulePool = RuleLibraryLoader.LoadAll(ruleFiles, out _);
        _cardPool = CardLibraryLoader.LoadAll(cardFiles, out _);
        _levelsById = LevelLoader.LoadAll(levelFiles, out _).ToDictionary(l => l.LevelId);

        var profilePath = ProjectSettings.GlobalizePath("user://profile.json");
        _meta = new MetaController(_cardPool, new ProfileStore(profilePath));
    }

    private void WireEvents()
    {
        _overlay.StartRunRequested += StartRun;
        _overlay.RestartRequested += StartRun;
        _overlay.ResumeRequested += () =>
        {
            _inRunSettingsOpen = false;
            _meta.NavigateTo(MetaScreen.InGame);
            _controller?.Session.Resume();
        };
        _overlay.MainMenuRequested += ReturnToMainMenu;
        _overlay.SettingToggled += action =>
        {
            if (action == "openSettings")
            {
                _inRunSettingsOpen = true;
                _meta.NavigateTo(MetaScreen.Settings);
                _overlay.RenderScreen(_meta, inActiveRun: true);
                _meta.NavigateTo(MetaScreen.InGame);
            }
            else if (action == "closeSettings")
            {
                _inRunSettingsOpen = false;
                _overlay.HideOverlay();
                _controller?.Session.Resume();
            }
            else
            {
                ApplyAudioAndTooltipSettings();
            }
        };

        _hud.LoadoutSlotClicked += slot =>
        {
            if (_controller is null) return;
            var res = _controller.ActivateLoadoutSlot(slot);
            if (res is not null) _audioDirector.OnCardPlayed(res);
        };
    }

    private void StartRun()
    {
        _cardSession?.EndSession();
        _cardSession = null;
        _runCompleted = false;
        _inRunSettingsOpen = false;
        _appliedPostTurnForTurn = 0;
        _pointerDown = false;

        GameSession session;
        if (ModeRules.UsesProceduralGeneration(_meta.SelectedMode))
        {
            var cfg = _meta.StartSessionConfig();
            session = new GameSession(cfg);
            _levelRunner = null;
            _proceduralDriver = new ProceduralSessionDriver(
                session,
                new ProceduralRuleGenerator(_rulePool),
                _meta.SelectedMode == GameMode.Chaos ? new ChaosEventDirector() : null);
        }
        else
        {
            var script = _levelsById.TryGetValue(_meta.SelectedLevelId, out var found)
                ? found
                : _levelsById[1];
            var effectiveScript = script with { Mode = _meta.SelectedMode };
            _levelRunner = new LevelSessionRunner(effectiveScript, _rulePool, _meta.SelectedDifficulty);
            _proceduralDriver = null;
            session = _levelRunner.Session;
            _meta.NavigateTo(MetaScreen.InGame);
        }

        _cardSession = CardSession.Begin(
            session,
            _meta.Collection,
            _meta.SelectedDeck,
            new CardEffectEngine(_rulePool));

        _controller = new GamePresentationController(session, _cardSession);
        _hud.SetMenuMode(false);
        _overlay.HideOverlay();
        StartNextTurn();
    }

    private void StartNextTurn()
    {
        if (_controller is null) return;

        if (_proceduralDriver is not null)
        {
            var turn = _proceduralDriver.BeginNextTurn();
            _audioDirector.OnTurnStarted(_controller.Session, turn.SimulatedResolution);
        }
        else if (_levelRunner is not null && !_levelRunner.IsCompleted)
        {
            _levelRunner.BeginNextTurn();
            _audioDirector.OnTurnStarted(_controller.Session);
        }
    }

    private void CompleteCurrentRun(bool cleared)
    {
        if (_runCompleted || _controller is null) return;
        _runCompleted = true;

        var score = _controller.Session.Run.Score;
        var turns = _controller.Session.TurnNumber;
        _meta.CompleteRun(score, cleared, _cardSession);
        _meta.NavigateTo(MetaScreen.InGame);
        _overlay.ShowGameOver(score, turns, cleared);
    }

    private void ReturnToMainMenu()
    {
        if (!_runCompleted)
        {
            _cardSession?.EndSession();
            _meta.SaveProfile();
        }

        _controller = null;
        _cardSession = null;
        _proceduralDriver = null;
        _levelRunner = null;
        _inRunSettingsOpen = false;
        _runCompleted = false;

        _world.SetStreamingTension(0);
        _fx.SetStreamingTension(0);
        _hud.SetMenuMode(true);
        _meta.NavigateTo(MetaScreen.MainMenu);
        _overlay.RenderScreen(_meta);
    }

    private void HandleShortcut(KeyboardShortcut shortcut)
    {
        if (_controller is null || _meta.CurrentScreen != MetaScreen.InGame)
        {
            if (shortcut == KeyboardShortcut.F1)
            {
                _meta.NavigateTo(_meta.CurrentScreen == MetaScreen.Settings ? MetaScreen.MainMenu : MetaScreen.Settings);
                _overlay.RenderScreen(_meta);
            }
            else if (shortcut == KeyboardShortcut.Escape && _meta.CurrentScreen != MetaScreen.MainMenu)
            {
                _meta.NavigateTo(MetaScreen.MainMenu);
                _overlay.RenderScreen(_meta);
            }
            return;
        }

        if (_runCompleted && shortcut == KeyboardShortcut.Enter)
        {
            StartRun();
            return;
        }

        if (shortcut == KeyboardShortcut.F1 || (_inRunSettingsOpen && shortcut == KeyboardShortcut.Escape))
        {
            _inRunSettingsOpen = !_inRunSettingsOpen;
            if (_inRunSettingsOpen)
            {
                _controller.Session.Pause();
                _meta.NavigateTo(MetaScreen.Settings);
                _overlay.RenderScreen(_meta, inActiveRun: true);
                _meta.NavigateTo(MetaScreen.InGame);
            }
            else
            {
                _overlay.HideOverlay();
                _controller.Session.Resume();
            }
            return;
        }

        _controller.HandleKeyboardShortcut(shortcut);
    }

    private void ApplyAudioAndTooltipSettings()
    {
        var muted = _meta.GetBoolSetting(MetaMenuView.SettingAudioMuted, defaultValue: false);
        var masterIdx = AudioServer.GetBusIndex("Master");
        if (masterIdx >= 0) AudioServer.SetBusMute(masterIdx, muted);

        _hud.TooltipEnabled = _meta.GetBoolSetting(MetaMenuView.SettingPenaltyTooltip, defaultValue: true);
    }

    private static KeyboardShortcut? MapKey(Key key) => key switch
    {
        Key.Escape => KeyboardShortcut.Escape,
        Key.Tab => KeyboardShortcut.Tab,
        Key.F1 => KeyboardShortcut.F1,
        Key.F2 => KeyboardShortcut.F2,
        Key.R => KeyboardShortcut.R,
        Key.Enter => KeyboardShortcut.Enter,
        Key.Up => KeyboardShortcut.ArrowUp,
        Key.Down => KeyboardShortcut.ArrowDown,
        Key.Left => KeyboardShortcut.ArrowLeft,
        Key.Right => KeyboardShortcut.ArrowRight,
        _ => null,
    };
}
