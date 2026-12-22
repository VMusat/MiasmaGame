using System;
using Godot;

namespace MiasmaGame.Survival;

/// <summary>
/// Provisional sound (Milestone 3; there are no sound assets yet): a procedural wind that is always there, muffled as
/// dissolution grows, and whispers (bursts of filtered noise) from level 1, echoes (vault). Generated sample by sample
/// into an <see cref="AudioStreamGenerator"/>. Seeded: the same every run.
/// </summary>
public partial class MiasmaAmbience : Node
{
    [Export] public DissolutionMeter? Meter;
    [Export] public float WindVolume = 0.25f;
    [Export] public float WhisperVolume = 0.35f;
    /// <summary>Low-pass cutoff (Hz) with no dissolution and at full dissolution.</summary>
    [Export] public float ClearCutoff = 6000f;
    [Export] public float MuffledCutoff = 450f;

    private const float MixRate = 22050f;
    private AudioStreamPlayer? _player;
    private AudioStreamGenerator? _stream;
    private AudioStreamGeneratorPlayback? _playback;
    private readonly Random _random = new(5);
    private Vector2[] _buffer = new Vector2[4096];
    private float _wind, _lowLeft, _lowRight, _hissPrevious, _gustPhase;
    private float _whisperEnvelope, _whisperTarget, _whisperPan, _syllablePhase;
    private double _untilWhisper = 1.0, _whisperLeft;

    /// <summary>Somebody is concentrating: the world sounds far away.</summary>
    public bool Muffled { get; set; }

    private float _away;

    /// <summary>Current low-pass cutoff (Hz): lower = more muffled.</summary>
    public float Cutoff { get; private set; }

    /// <summary>Current loudness of the whispers (0..1); 0 below level 1.</summary>
    public float WhisperLevel { get; private set; }

    public override void _Ready()
    {
        Cutoff = ClearCutoff;
        // Movie Maker (scripts/capture.ps1) records no sound, and its audio driver never lets go of a generator's
        // playback: Godot reports it as leaked at exit and the capture fails. The parameters still update.
        if (Engine.GetWriteMoviePath().Length > 0) return;
        _stream = new AudioStreamGenerator { MixRate = MixRate, BufferLength = 0.2f };
        _player = new AudioStreamPlayer { Name = "Player", Stream = _stream };
        AddChild(_player);
        _player.Play();
        _playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback;
    }

    public override void _ExitTree()
    {
        if (_player is null) return;
        _player.Stop();
        _player.Stream = null;
        _playback?.Dispose();
        _playback = null;
        _stream?.Dispose();
        _stream = null;
    }

    public override void _Process(double delta)
    {
        float value = Meter?.State.Value ?? 0f;
        int level = Meter?.State.Level ?? 0;
        Cutoff = Mathf.Lerp(ClearCutoff, MuffledCutoff, Mathf.SmoothStep(0f, 0.8f, value));
        _away = Mathf.MoveToward(_away, Muffled ? 1f : 0f, (float)(delta / Mathf.Max(Engine.TimeScale, 0.01)) * 3f);
        Cutoff = Mathf.Lerp(Cutoff, Mathf.Min(Cutoff, MuffledCutoff), _away);
        WhisperLevel = level >= 1 ? Mathf.SmoothStep(0.2f, 0.7f, value) : 0f;
        if (_playback is null) return;
        int frames = _playback.GetFramesAvailable();
        if (frames <= 0) return;
        if (_buffer.Length < frames) _buffer = new Vector2[frames];
        Fill(frames);
        _playback.PushBuffer(_buffer.AsSpan(0, frames));
    }

    private float White() => (float)(_random.NextDouble() * 2.0 - 1.0);

    private void Fill(int frames)
    {
        float alpha = 1f - Mathf.Exp(-Mathf.Tau * Cutoff / MixRate);
        double dt = 1.0 / MixRate;
        for (int k = 0; k < frames; k++)
        {
            // Wind: brown noise with slow gusts.
            _wind = 0.985f * _wind + 0.015f * White();
            _gustPhase += (float)(Mathf.Tau * 0.08 * dt);
            float wind = _wind * 6f * WindVolume * (0.6f + 0.4f * Mathf.Sin(_gustPhase));

            // Whispers: bursts of hiss (high-passed noise) with a syllable-like flutter, from one side or the other.
            _untilWhisper -= dt;
            if (_untilWhisper <= 0 && WhisperLevel > 0f)
            {
                _untilWhisper = 0.8 + _random.NextDouble() * 2.5 * (1.2 - WhisperLevel);
                _whisperLeft = 0.25 + _random.NextDouble() * 0.6;
                _whisperPan = White() * 0.8f;
            }
            _whisperLeft -= dt;
            _whisperTarget = _whisperLeft > 0 ? WhisperLevel : 0f;
            _whisperEnvelope += (_whisperTarget - _whisperEnvelope) * 0.002f;
            _syllablePhase += (float)(Mathf.Tau * 7.0 * dt);
            float white = White();
            float hiss = white - _hissPrevious;
            _hissPrevious = white;
            float whisper = hiss * _whisperEnvelope * WhisperVolume * (0.5f + 0.5f * Mathf.Sin(_syllablePhase));

            float left = wind + whisper * (1f - _whisperPan) * 0.5f;
            float right = wind + whisper * (1f + _whisperPan) * 0.5f;
            _lowLeft += (left - _lowLeft) * alpha;
            _lowRight += (right - _lowRight) * alpha;
            _buffer[k] = new Vector2(_lowLeft, _lowRight);
        }
    }
}
