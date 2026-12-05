namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Content;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Input;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;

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

    private GamePresentationController _controller = null!;
    private ProceduralSessionDriver _driver = null!;
    private Vector2 _pressOrigin;
    private bool _pointerDown;
    private int _appliedPostTurnForTurn;

    public override void _Ready()
    {
        _world = new WorldStage();
        _coin = new CoinView();
        _hud = new HudView();
        _fx = new FxOverlayView();

        AddChild(_world);
        AddChild(_coin);
        AddChild(_hud);
        AddChild(_fx);

        _hud.LoadoutSlotClicked += slot => _controller.ActivateLoadoutSlot(slot);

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
        _driver.BeginNextTurn();
    }

    public override void _Process(double delta)
    {
        _controller.Update(delta);

        if (_controller.Session.Phase == TurnPhase.ActivationWindow
            && _appliedPostTurnForTurn != _controller.Session.TurnNumber)
        {
            _driver.ApplyPostTurnActivation();
            _appliedPostTurnForTurn = _controller.Session.TurnNumber;
        }

        if (_controller.Session.Phase == TurnPhase.TurnComplete && !_controller.Session.IsGameOver)
            _driver.BeginNextTurn();

        foreach (var fb in _controller.ReadCoinFeedback())
            _coin.ApplyFeedback(fb, GetViewport().GetMousePosition() - _pressOrigin);

        foreach (var cue in _controller.ReadVfxCues())
        {
            _fx.Play(cue);
            if (cue.Kind == VfxCueKind.CorrectGoldPulse) _coin.PulseCorrect();
            else if (cue.Kind == VfxCueKind.PenaltyBrightRedFlash) _coin.FlashPenalty();
        }

        var snapshot = _controller.Snapshot;
        _world.SetStreamingTension(snapshot.Timer.StreamingTensionIntensity);
        _fx.SetStreamingTension(snapshot.Timer.StreamingTensionIntensity);
        _hud.Render(snapshot);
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
            if (mapped is { } shortcut)
                _controller.HandleKeyboardShortcut(shortcut);
        }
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
