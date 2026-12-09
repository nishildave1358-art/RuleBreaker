namespace RuleBreaker.Game.Audio;

using Godot;
using RuleBreaker.Core.Audio;

/// <summary>
/// Godot audio bus router + procedural placeholder synthesizer (plan §6 Phase 10).
/// Creates Master / Music / Sfx / Ui buses and synthesizes clean PCM tones per
/// <see cref="AudioCueKind"/> so every cue is audible immediately while keeping
/// final asset swaps (D6) data-only.
/// </summary>
public partial class AudioPlayerService : Node
{
    private const int SampleRate = 22050;
    private readonly Dictionary<AudioCueKind, AudioStreamWav> _cache = [];
    private AudioStreamPlayer? _musicPlayer;

    public override void _Ready()
    {
        EnsureBus("Music");
        EnsureBus("Sfx");
        EnsureBus("Ui");
        BuildMusicLoop();
    }

    public void UpdateMusic(MusicState state, bool active)
    {
        if (_musicPlayer is null) return;

        if (!active)
        {
            if (_musicPlayer.Playing) _musicPlayer.Stop();
            return;
        }

        if (!_musicPlayer.Playing) _musicPlayer.Play();
        _musicPlayer.PitchScale = (float)state.TempoScale;
        var intensity = Math.Clamp(state.DifficultyIntensity * 0.5 + state.TimerPressureIntensity * 0.5, 0.0, 1.0);
        _musicPlayer.VolumeDb = -22f + (float)(intensity * 10.0);
    }

    private void BuildMusicLoop()
    {
        // 1-second looping psychological low-pulse drone on the Music bus.
        const double durSec = 1.0;
        var sampleCount = (int)(SampleRate * durSec);
        var data = new byte[sampleCount * 2];

        for (var i = 0; i < sampleCount; i++)
        {
            var t = (double)i / SampleRate;
            var pulse = 0.5 + 0.5 * Math.Sin(2.0 * Math.PI * 2.0 * t);
            var sub = Math.Sin(2.0 * Math.PI * 55.0 * t);
            var fifth = Math.Sin(2.0 * Math.PI * 82.5 * t) * 0.45;
            var sample = (sub + fifth) * (0.25 + 0.20 * pulse) * 0.28;
            var pcm = (short)(Math.Clamp(sample, -1.0, 1.0) * short.MaxValue);
            data[i * 2] = (byte)(pcm & 0xFF);
            data[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
        }

        var loop = new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SampleRate,
            Stereo = false,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward,
            LoopBegin = 0,
            LoopEnd = sampleCount,
            Data = data,
        };

        _musicPlayer = new AudioStreamPlayer
        {
            Stream = loop,
            Bus = "Music",
            VolumeDb = -20f,
        };
        AddChild(_musicPlayer);
    }

    public void Play(AudioCue cue)
    {
        if (!_cache.TryGetValue(cue.Kind, out var stream))
        {
            stream = SynthesizeTone(cue.Kind);
            _cache[cue.Kind] = stream;
        }

        var player = new AudioStreamPlayer
        {
            Stream = stream,
            Bus = cue.Bus.ToString(),
            PitchScale = (float)cue.PitchScale,
            VolumeDb = (float)cue.VolumeDb - 10f,
        };
        AddChild(player);
        player.Finished += () => player.QueueFree();
        player.Play();
    }

    private static void EnsureBus(string busName)
    {
        if (AudioServer.GetBusIndex(busName) >= 0) return;
        var idx = AudioServer.BusCount;
        AudioServer.AddBus(idx);
        AudioServer.SetBusName(idx, busName);
        AudioServer.SetBusSend(idx, "Master");
    }

    private enum WaveShape { Sine, SquareSoft, Harmonic }

    private readonly record struct ToneSpec(
        double StartFreqHz,
        double EndFreqHz,
        double DurationSec,
        WaveShape Shape = WaveShape.Sine,
        double Gain = 0.35);

    private static AudioStreamWav SynthesizeTone(AudioCueKind kind)
    {
        var spec = ToneSpecFor(kind);
        var sampleCount = Math.Max(1, (int)(SampleRate * spec.DurationSec));
        var data = new byte[sampleCount * 2];

        var phase = 0.0;
        for (var i = 0; i < sampleCount; i++)
        {
            var progress = (double)i / sampleCount;
            var freq = spec.StartFreqHz + (spec.EndFreqHz - spec.StartFreqHz) * progress;
            phase += 2.0 * Math.PI * freq / SampleRate;
            var env = Math.Max(0.0, 1.0 - progress);

            var raw = spec.Shape switch
            {
                WaveShape.SquareSoft => Math.Tanh(2.4 * Math.Sin(phase)),
                WaveShape.Harmonic => Math.Sin(phase) * 0.65 + Math.Sin(phase * 1.5) * 0.35,
                _ => Math.Sin(phase),
            };

            var sample = raw * env * spec.Gain;
            var pcm = (short)(Math.Clamp(sample, -1.0, 1.0) * short.MaxValue);
            data[i * 2] = (byte)(pcm & 0xFF);
            data[i * 2 + 1] = (byte)((pcm >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SampleRate,
            Stereo = false,
            Data = data,
        };
    }

    private static ToneSpec ToneSpecFor(AudioCueKind kind) => kind switch
    {
        // Instruction & Turn
        AudioCueKind.InstructionAppear => new(480, 560, 0.07, WaveShape.Sine, 0.25),
        AudioCueKind.TurnBegin => new(330, 390, 0.06, WaveShape.Sine, 0.22),

        // Decisions
        AudioCueKind.CorrectDecision => new(523, 784, 0.14, WaveShape.Harmonic, 0.34),
        AudioCueKind.ComboBuild => new(659, 988, 0.14, WaveShape.Harmonic, 0.32),
        AudioCueKind.WrongRealInstruction => new(190, 110, 0.26, WaveShape.SquareSoft, 0.38),
        AudioCueKind.WrongFakeInstructionFull => new(210, 95, 0.28, WaveShape.SquareSoft, 0.38),
        AudioCueKind.WrongFakeInstructionSoftened => new(275, 220, 0.15, WaveShape.Sine, 0.28),
        AudioCueKind.TimerExpiry => new(165, 82, 0.30, WaveShape.SquareSoft, 0.36),

        // Timer
        AudioCueKind.TimerTick => new(940, 760, 0.028, WaveShape.Sine, 0.18),
        AudioCueKind.TimerWarning20 => new(520, 620, 0.09, WaveShape.SquareSoft, 0.28),
        AudioCueKind.TimerCritical10 => new(880, 1046, 0.11, WaveShape.SquareSoft, 0.34),

        // Card Acquisition & Shop
        AudioCueKind.RewardComboMilestone => new(587, 880, 0.22, WaveShape.Harmonic, 0.36),
        AudioCueKind.RewardLevelCompletion => new(523, 1046, 0.28, WaveShape.Harmonic, 0.38),
        AudioCueKind.RewardRandomDrop => new(660, 990, 0.18, WaveShape.Harmonic, 0.34),
        AudioCueKind.ShopPurchase => new(784, 1175, 0.14, WaveShape.Harmonic, 0.32),

        // Auto Cards
        AudioCueKind.CardJoker => new(587, 880, 0.20, WaveShape.Harmonic, 0.36),
        AudioCueKind.CardShield => new(392, 587, 0.19, WaveShape.Harmonic, 0.36),

        // Manual Cards
        AudioCueKind.CardFreeze => new(1046, 523, 0.24, WaveShape.Harmonic, 0.34),
        AudioCueKind.CardChaos => new(280, 640, 0.22, WaveShape.SquareSoft, 0.32),
        AudioCueKind.CardMirror => new(622, 933, 0.18, WaveShape.Harmonic, 0.32),
        AudioCueKind.CardEcho => new(440, 880, 0.22, WaveShape.Harmonic, 0.32),
        AudioCueKind.CardTimeWarp => new(350, 1200, 0.20, WaveShape.Sine, 0.34),
        AudioCueKind.CardRuleBomb => new(180, 65, 0.26, WaveShape.SquareSoft, 0.40),

        // Window & Deck
        AudioCueKind.ActivationWindowOpen => new(680, 820, 0.10, WaveShape.Harmonic, 0.28),
        AudioCueKind.ActivationWindowClose => new(460, 340, 0.08, WaveShape.Sine, 0.24),
        AudioCueKind.CardAddedToCollection => new(554, 830, 0.15, WaveShape.Harmonic, 0.30),
        AudioCueKind.DeckSelectionConfirmed => new(440, 660, 0.11, WaveShape.Harmonic, 0.28),
        AudioCueKind.CardConsumed => new(520, 260, 0.10, WaveShape.Sine, 0.24),

        // Modifier & Identifier
        AudioCueKind.IdentifierActivated => new(494, 740, 0.14, WaveShape.Harmonic, 0.28),
        AudioCueKind.IdentifierInverted => new(340, 230, 0.22, WaveShape.SquareSoft, 0.32),
        AudioCueKind.ModifierEngineFired => new(415, 554, 0.11, WaveShape.SquareSoft, 0.26),
        AudioCueKind.IgnoreActivated => new(370, 294, 0.12, WaveShape.Sine, 0.24),

        // Streaming & Progression
        AudioCueKind.StreamingActivated => new(330, 660, 0.18, WaveShape.SquareSoft, 0.30),
        AudioCueKind.StreamingSpeedIncreased => new(440, 880, 0.16, WaveShape.SquareSoft, 0.32),
        AudioCueKind.DifficultySelected => new(494, 659, 0.10, WaveShape.Harmonic, 0.28),
        AudioCueKind.DifficultyPenaltyTone => new(140, 105, 0.14, WaveShape.SquareSoft, 0.24),
        AudioCueKind.BossRoundWarning => new(220, 147, 0.30, WaveShape.SquareSoft, 0.38),
        AudioCueKind.BossRoundStart => new(165, 330, 0.34, WaveShape.Harmonic, 0.40),
        _ => new(440, 440, 0.09),
    };
}
