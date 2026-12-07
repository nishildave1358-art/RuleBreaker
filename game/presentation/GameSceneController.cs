namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Audio;
using RuleBreaker.Core.Content;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Input;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;
using RuleBreaker.Game.Audio;

/// <summary>
/// Scene root controller connecting Godot mouse/UI input into
/// <see cref="GamePresentationController"/> and feeding snapshots to
/// <see cref="WorldStage"/>, <see cref="CoinView"/>, <see cref="HudView"/>, and
/// <see cref="FxOverlayView"/>.
/// </summary>
public partial class GameSceneController : Node
{
    private WorldStage _world = null!;
    private CoinView _coin = null!;
    private HudView _hud = null!;
    private FxOverlayView _fx = null!;
    private AudioPlayerService _audio = null!;
    private MetaMenuView _overlay = null!;

    private GamePresentationController _controller = null!;
    private ProceduralSessionDriver _driver = null!;
    private readonly AudioDirector _audioDirector = new();
    private Vector2 _pressOrigin;
    private bool _pointerDown;
    private int _appliedPostTurnForTurn;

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

        _overlay.RestartRequested += RestartRun;

        _hud.LoadoutSlotClicked += slot =>
        {
            var res = _controller.ActivateLoadoutSlot(slot);
            if (res is not null) _audioDirector.OnCardPlayed(res);
        };

        var rulesDir = ProjectSettings.GlobalizePath("res://../data/rules");
        var cardsDir = ProjectSettings.GlobalizePath("res://../data/cards");
        var ruleFiles = Directory.GetFiles(rulesDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();
        var cardFiles = Directory.GetFiles(cardsDir, "*.json").OrderBy(f => f, StringComparer.Ordinal).ToArray();

        var rulePool = RuleLibraryLoader.LoadAll(ruleFiles, out _);
        var cardPool = CardLibraryLoader.LoadAll(cardFiles, out _);

        var session = new GameSession(SessionConfig.ForMode(GameMode.Endless, Difficulty.Medium));
        var collection = new CardCollection();
        foreach (var c in cardPool.Take(3))
            collection.Add(c, 1);

        var cardSession = CardSession.Begin(
            session,
            collection,
            cardPool.Take(3).Select(c => c.Id),
            new CardEffectEngine(rulePool));

        _controller = new GamePresentationController(session, cardSession);
        _driver = new ProceduralSessionDriver(session, new ProceduralRuleGenerator(rulePool));
        var first = _driver.BeginNextTurn();
        _audioDirector.OnTurnStarted(session, first.SimulatedResolution);
    }

    public override void _Process(double delta)
    {
        _controller.Update(delta);
        _audioDirector.OnTimerUpdated(_controller.Session);
        _audioDirector.SyncActivationWindow(_controller.Session.Phase == TurnPhase.ActivationWindow);

        if (_controller.Session.Phase == TurnPhase.ActivationWindow
            && _appliedPostTurnForTurn != _controller.Session.TurnNumber)
        {
            _driver.ApplyPostTurnActivation();
            _appliedPostTurnForTurn = _controller.Session.TurnNumber;
        }

        if (_controller.Session.Phase == TurnPhase.TurnComplete && !_controller.Session.IsGameOver)
        {
            var next = _driver.BeginNextTurn();
            _audioDirector.OnTurnStarted(_controller.Session, next.SimulatedResolution);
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

        if (snapshot.Hud.IsGameOver)
            _overlay.ShowGameOver(snapshot.Hud.Score, snapshot.Hud.TurnNumber);
        else if (snapshot.Hud.IsPaused)
            _overlay.ShowPause(true);
        else if (snapshot.IsRecapOpen)
            _overlay.ShowRecap(snapshot.LastTurnRecap, true);
        else
            _overlay.ShowPause(false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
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
        else if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            var mapped = MapKey(key.Keycode);
            if (mapped == KeyboardShortcut.Enter && _controller.Session.IsGameOver)
            {
                RestartRun();
                return;
            }

            if (mapped is { } shortcut)
                _controller.HandleKeyboardShortcut(shortcut);
        }
    }

    private void RestartRun() => GetTree().ReloadCurrentScene();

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
