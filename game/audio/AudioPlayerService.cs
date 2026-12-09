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

    private static AudioStreamWav SynthesizeTone(AudioCueKind kind)
    {
        var (freq, durSec) = ToneSpecFor(kind);
        var sampleCount = (int)(SampleRate * durSec);
        var data = new byte[sampleCount * 2];

        for (var i = 0; i < sampleCount; i++)
        {
            var t = (double)i / SampleRate;
            var env = Math.Max(0.0, 1.0 - (double)i / sampleCount);
            var sample = Math.Sin(2.0 * Math.PI * freq * t) * env * 0.35;
            var pcm = (short)(sample * short.MaxValue);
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

    private static (double FreqHz, double DurationSec) ToneSpecFor(AudioCueKind kind) => kind switch
    {
        AudioCueKind.CorrectDecision or AudioCueKind.ComboBuild => (660, 0.14),
        AudioCueKind.WrongRealInstruction or AudioCueKind.WrongFakeInstructionFull or AudioCueKind.TimerExpiry => (170, 0.24),
        AudioCueKind.WrongFakeInstructionSoftened => (260, 0.16),
        AudioCueKind.TimerWarning20 => (520, 0.08),
        AudioCueKind.TimerCritical10 => (880, 0.10),
        AudioCueKind.IdentifierInverted => (310, 0.22),
        AudioCueKind.ActivationWindowOpen => (740, 0.10),
        AudioCueKind.ActivationWindowClose => (420, 0.07),
        _ => (440, 0.09),
    };
}
