namespace RuleBreaker.Game.Presentation;

using Godot;
using RuleBreaker.Core.Audio;
using RuleBreaker.Core.Content;
using RuleBreaker.Core.Generation;
using RuleBreaker.Core.Input;
using RuleBreaker.Core.Leaderboards;
using RuleBreaker.Core.Levels;
using RuleBreaker.Core.Meta;
using RuleBreaker.Core.Model;
using RuleBreaker.Core.Persistence;
using RuleBreaker.Core.Presentation;
using RuleBreaker.Core.Systems;
using RuleBreaker.Game.Audio;
using RuleBreaker.Game.Theme;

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
    private LeaderboardClient _leaderboards = null!;

    private GamePresentationController? _controller;
    private CardSession? _cardSession;
    private ProceduralSessionDriver? _proceduralDriver;
    private LevelSessionRunner? _levelRunner;
    private readonly AudioDirector _audioDirector = new();
    private readonly Random _rng = new();
    private BalanceTelemetry _telemetry = new(enabled: false);

    private Vector2 _pressOrigin;
    private bool _pointerDown;
    private int _appliedPostTurnForTurn;
    private int _rewardsProcessedForTurn;
    private int _maxCombo;
    private bool _runCompleted;
    private bool _inRunSettingsOpen;
    private int? _pendingEchoSlot;
    private CardReward? _pendingMilestoneChoice;
    private CardReward? _pendingCompletionReward;
    private int _completionCurrencyAwarded;
    private ChaosEventKind? _lastChaosEvent;
    private bool _warnedUnsupportedViewport;
    private string _activeOverlayKey = "none";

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
        ConfigureDisplayScaling();

        if (_meta.LoadedFromCorruptBackup)
            _overlay.SetNotice("Primary save file was corrupted — profile recovered from backup.");

        _meta.NavigateTo(MetaScreen.MainMenu);
        _hud.SetMenuMode(true);
        _overlay.RenderScreen(_meta);
    }

    public override void _Process(double delta)
    {
        foreach (var audioCue in _audioDirector.ReadCues())
            _audio.Play(audioCue);

        if (_controller is null || _meta.CurrentScreen != MetaScreen.InGame)
        {
            _audio.UpdateMusic(new MusicState(MusicMode.TurnBasedTension, 1.0, 0.25, 0.0), active: false);
            return;
        }

        _audio.UpdateMusic(_audioDirector.ComputeMusicState(_controller.Session), active: !_runCompleted && !_controller.Session.IsPaused);

        if (!_runCompleted)
        {
            _controller.Update(delta);
            var session = _controller.Session;
            _maxCombo = Math.Max(_maxCombo, session.Run.ConsecutiveCorrect);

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
            {
                _audioDirector.OnSettlement(s, _controller.Session.Config.Difficulty);
                if (_rewardsProcessedForTurn != _controller.Session.TurnNumber)
                {
                    _rewardsProcessedForTurn = _controller.Session.TurnNumber;
                    _telemetry.RecordTurn(s, _controller.Session.Timer.FractionRemaining);
                    if (s.AbsorbedByAutoCard) _telemetry.RecordCardActivated();
                    ProcessTurnRewards(s);
                }
            }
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
        {
            if (_activeOverlayKey != "gameOver")
            {
                _activeOverlayKey = "gameOver";
                _overlay.ShowGameOver(snapshot.Hud.Score, snapshot.Hud.TurnNumber, !snapshot.Hud.IsGameOver, _meta.SelectedMode, _meta.SelectedDifficulty, _pendingCompletionReward, _completionCurrencyAwarded);
            }
        }
        else if (_pendingEchoSlot is not null || _pendingMilestoneChoice is not null || _inRunSettingsOpen)
        {
            _activeOverlayKey = "modal";
            return;
        }
        else if (snapshot.Hud.IsPaused)
        {
            if (_activeOverlayKey != "pause")
            {
                _activeOverlayKey = "pause";
                _overlay.ShowPause();
            }
        }
        else if (snapshot.IsRecapOpen)
        {
            var recapKey = $"recap:{snapshot.LastTurnRecap?.TurnNumber ?? 0}";
            if (_activeOverlayKey != recapKey)
            {
                _activeOverlayKey = recapKey;
                _overlay.ShowRecap(snapshot.LastTurnRecap, true);
            }
        }
        else if (_activeOverlayKey != "none")
        {
            _activeOverlayKey = "none";
            _overlay.HideOverlay();
        }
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

        var lbPath = ProjectSettings.GlobalizePath("user://leaderboards.json");
        var lbQueuePath = ProjectSettings.GlobalizePath("user://leaderboard_queue.json");
        _leaderboards = new LeaderboardClient(new FileLeaderboardBackend(lbPath), lbQueuePath);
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
        _overlay.LeaderboardRequested += (mode, diff) =>
        {
            _meta.NavigateTo(MetaScreen.Leaderboards);
            var top = _leaderboards.FetchTopAsync(mode, diff).GetAwaiter().GetResult();
            _overlay.ShowLeaderboards(mode, diff, top, _leaderboards.PendingCount);
        };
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
        _overlay.UiCueRequested += cueName =>
        {
            if (cueName == "shopPurchase") _audioDirector.Emit(AudioCueKind.ShopPurchase);
            else if (cueName == "deckConfirmed") _audioDirector.Emit(AudioCueKind.DeckSelectionConfirmed);
        };

        _hud.LoadoutSlotClicked += slot =>
        {
            if (_controller is null) return;
            var slotVm = _controller.Snapshot.LoadoutSlots[slot];
            var def = _cardPool.FirstOrDefault(c => string.Equals(c.Id, slotVm.CardId, StringComparison.OrdinalIgnoreCase));
            if (def?.Effect == CardEffectKind.Echo)
            {
                if (_controller.Session.ExpiredRules.Count == 0)
                {
                    _hud.ShowToast("Echo: no expired rules yet (not consumed).");
                    return;
                }
                _pendingEchoSlot = slot;
                _controller.Session.Pause();
                _overlay.ShowEchoPicker(_controller.Session.ExpiredRules);
                return;
            }

            var res = _controller.ActivateLoadoutSlot(slot);
            if (res is not null)
            {
                _audioDirector.OnCardPlayed(res);
                if (res.Applied)
                {
                    _telemetry.RecordCardActivated();
                    if (res.RuleRemoved is { } removed)
                        _hud.ShowToast($"Rule Bomb destroyed: {removed.Instruction.Text}");
                    else if (res.RuleActivated is { } activated)
                        _hud.ShowToast($"{res.Card.Name}: {activated.Instruction.Text}");
                    else
                        _hud.ShowToast($"{res.Card.Name}: {res.Message}");
                }
                else
                {
                    _hud.ShowToast(res.Message);
                }
            }
        };

        _overlay.EchoTargetChosen += targetRuleId =>
        {
            var slot = _pendingEchoSlot;
            _pendingEchoSlot = null;
            _overlay.HideOverlay();
            _controller?.Session.Resume();

            if (_controller is null || slot is null || string.IsNullOrEmpty(targetRuleId)) return;
            var res = _controller.ActivateLoadoutSlot(slot.Value, targetRuleId);
            if (res is not null)
            {
                _audioDirector.OnCardPlayed(res);
                if (res.Applied)
                {
                    _telemetry.RecordCardActivated();
                    _hud.ShowToast($"Echo restored: {res.RuleActivated?.Instruction.Text}");
                }
            }
        };

        _overlay.RewardCardChosen += chosen =>
        {
            if (_pendingMilestoneChoice is not null)
            {
                _meta.Collection.Add(_pendingMilestoneChoice, chosen);
                _audioDirector.OnRewardGranted(_pendingMilestoneChoice);
                _pendingMilestoneChoice = null;
                _meta.SaveProfile();
                _hud.ShowToast($"Milestone Card: +{chosen.Name}");
                _overlay.HideOverlay();
                _controller?.Session.Resume();
            }
            else if (_pendingCompletionReward is not null)
            {
                _meta.Collection.Add(_pendingCompletionReward, chosen);
                _audioDirector.OnRewardGranted(_pendingCompletionReward);
                _pendingCompletionReward = null;
                _meta.SaveProfile();
                if (_controller is not null)
                    _overlay.ShowGameOver(_controller.Session.Run.Score, _controller.Session.TurnNumber, true, _meta.SelectedMode, _meta.SelectedDifficulty, null, _completionCurrencyAwarded);
            }
        };
    }

    private void StartRun()
    {
        _cardSession?.EndSession();
        _cardSession = null;
        _runCompleted = false;
        _inRunSettingsOpen = false;
        _pendingEchoSlot = null;
        _pendingMilestoneChoice = null;
        _pendingCompletionReward = null;
        _completionCurrencyAwarded = 0;
        _appliedPostTurnForTurn = 0;
        _rewardsProcessedForTurn = 0;
        _maxCombo = 0;
        _pointerDown = false;
        _lastChaosEvent = null;
        _activeOverlayKey = "none";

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

        var maxIntroDepth = _levelRunner is not null
            ? Math.Clamp((_levelRunner.Level.LevelId - 1) / 20 + 1, 1, 5)
            : 5;

        _cardSession = CardSession.Begin(
            session,
            _meta.Collection,
            _meta.SelectedDeck,
            new CardEffectEngine(_rulePool, maxIntroDepth: maxIntroDepth));

        _controller = new GamePresentationController(session, _cardSession);
        _telemetry = new BalanceTelemetry(_meta.GetBoolSetting(MetaMenuView.SettingBalanceTelemetry, defaultValue: false));
        _hud.SetMenuMode(false);
        _overlay.HideOverlay();
        _audioDirector.Emit(AudioCueKind.DifficultySelected);
        if (session.IsBossRound)
        {
            var bossTitle = _levelRunner?.Level.Boss?.Title ?? "BOSS ROUND";
            _audioDirector.Emit(AudioCueKind.BossRoundWarning);
            _audioDirector.Emit(AudioCueKind.BossRoundStart);
            _fx.Play(new VfxCue(VfxCueKind.ChaosPurpleRipple, ThemePalette.BrightRed, bossTitle.ToUpperInvariant()));
            _hud.ShowToast($"{bossTitle} — Streaming Pacing Engaged!");
        }
        StartNextTurn();
    }

    private void StartNextTurn()
    {
        if (_controller is null) return;

        if (_proceduralDriver is not null)
        {
            var turn = _proceduralDriver.BeginNextTurn();
            _audioDirector.OnTurnStarted(_controller.Session, turn.SimulatedResolution);
            var prevChaos = _lastChaosEvent;
            _lastChaosEvent = turn.ChaosEvent;
            if (turn.ChaosEvent is { } chaos && chaos != prevChaos)
            {
                _fx.Play(VfxCue.FromChaosEvent(chaos));
                _audioDirector.OnChaosEvent(chaos);
                _hud.ShowToast(DescribeChaosEvent(chaos));
            }
        }
        else if (_levelRunner is not null && !_levelRunner.IsCompleted)
        {
            _lastChaosEvent = null;
            _levelRunner.BeginNextTurn();
            _audioDirector.OnTurnStarted(_controller.Session);
        }
    }

    private static string DescribeChaosEvent(ChaosEventKind chaos) => chaos switch
    {
        ChaosEventKind.RuleBurst => "Chaos: Rule Burst injected extra rules!",
        ChaosEventKind.SpeedSpike => "Chaos: Speed Spike — streaming tempo surged!",
        ChaosEventKind.FakeShower => "Chaos: Fake Shower — trap frequency surged!",
        ChaosEventKind.RestrictionStorm => "Chaos: Restriction Storm — watch active limits!",
        ChaosEventKind.MemoryFlash => "Chaos: Memory Flash — store now, recall next turn!",
        ChaosEventKind.IdentifierSwap => "Chaos: Identifier Swap — oldest classifier replaced!",
        _ => $"Chaos Event: {chaos}",
    };

    private void ProcessTurnRewards(TurnSettlement settlement)
    {
        if (_controller is null || _cardPool.Count == 0) return;

        var dropRate = ModeRules.DropRateForScore(_meta.SelectedMode, _controller.Session.Run.Score);
        var acq = new CardAcquisition(_cardPool, _rng, dropRate);

        if (settlement.Milestone != ComboMilestone.None)
        {
            var milestoneReward = acq.ForMilestone(settlement.Milestone);
            var currency = CardAcquisition.CurrencyFor(CardRewardSource.ComboMilestone);
            _meta.Collection.Earn(currency);

            if (milestoneReward.IsChoice)
            {
                _pendingMilestoneChoice = milestoneReward;
                _controller.Session.Pause();
                _overlay.ShowMilestoneChoice(milestoneReward);
            }
            else
            {
                _meta.Collection.Add(milestoneReward);
                _audioDirector.OnRewardGranted(milestoneReward);
                _hud.ShowToast($"Combo Milestone! +{milestoneReward.Guaranteed!.Name} & +{currency} Currency");
                _meta.SaveProfile();
            }
        }

        if (!_controller.Session.IsGameOver && acq.TryRandomDrop() is { } drop)
        {
            _meta.Collection.Add(drop);
            _audioDirector.OnRewardGranted(drop);
            _hud.ShowToast($"Card Drop: +{drop.Guaranteed!.Name}");
            _meta.SaveProfile();
        }
    }

    private void CompleteCurrentRun(bool cleared)
    {
        if (_runCompleted || _controller is null) return;
        _runCompleted = true;

        var score = _controller.Session.Run.Score;
        var turns = _controller.Session.TurnNumber;

        _pendingCompletionReward = null;
        _completionCurrencyAwarded = 0;

        if (cleared && _cardPool.Count > 0)
        {
            var acq = new CardAcquisition(_cardPool, _rng);
            var isBoss = _levelRunner?.Level.Boss is { Enabled: true } || (_meta.SelectedLevelId % 10 == 0);
            if (isBoss)
            {
                var bossReward = acq.ForBossCompletion();
                var currency = CardAcquisition.CurrencyFor(CardRewardSource.BossCompletion);
                _meta.Collection.Add(bossReward);
                _meta.Collection.Earn(currency);
                _audioDirector.OnRewardGranted(bossReward);
                _completionCurrencyAwarded = currency;
                _hud.ShowToast($"Boss Reward: +{bossReward.Guaranteed!.Name}");
            }
            else
            {
                var choice = acq.ForLevelCompletion();
                var currency = CardAcquisition.CurrencyFor(CardRewardSource.LevelCompletion);
                _meta.Collection.Earn(currency);
                _completionCurrencyAwarded = currency;
                if (choice.IsChoice)
                {
                    _pendingCompletionReward = choice;
                }
                else
                {
                    _meta.Collection.Add(choice);
                    _audioDirector.OnRewardGranted(choice);
                }
            }
        }

        _meta.CompleteRun(score, cleared, _cardSession);
        if (_telemetry.Enabled)
        {
            var telemetryPath = ProjectSettings.GlobalizePath($"user://telemetry_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss}.json");
            File.WriteAllText(telemetryPath, _telemetry.ToJson(_meta.SelectedMode, _meta.SelectedDifficulty, score));
        }
        _leaderboards.SubmitRunAsync(
            "local_player", "Player", _meta.SelectedMode, _meta.SelectedDifficulty, score, turns, _maxCombo)
            .GetAwaiter().GetResult();
        _leaderboards.FlushPendingAsync().GetAwaiter().GetResult();
        _meta.NavigateTo(MetaScreen.InGame);
        _activeOverlayKey = "gameOver";
        _overlay.ShowGameOver(score, turns, cleared, _meta.SelectedMode, _meta.SelectedDifficulty, _pendingCompletionReward, _completionCurrencyAwarded);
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
        _activeOverlayKey = "none";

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

    private void ConfigureDisplayScaling()
    {
        var root = GetTree().Root;
        root.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
        root.SizeChanged += UpdateDisplayProfile;
        UpdateDisplayProfile();
    }

    private void UpdateDisplayProfile()
    {
        var profile = GameTheme.ProfileForWindow(DisplayServer.WindowGetSize());
        _overlay.SetDisplayProfile(profile);
        if (!profile.IsSupported && !_warnedUnsupportedViewport && _controller is not null)
        {
            _warnedUnsupportedViewport = true;
            _hud.ShowToast($"Display {profile.Width}x{profile.Height} is below 1920x1080 16:9 spec.");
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
