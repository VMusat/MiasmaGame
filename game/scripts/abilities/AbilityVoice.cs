using System;
using System.Threading.Tasks;
using Godot;
using MiasmaGame.Simulation.Sound;

namespace MiasmaGame.Abilities;

/// <summary>
/// What concentrating and cutting sound like (provisional, made by code: <see cref="AbilitySounds"/>). Focus sounds are in
/// the head; the blow, the empty cut and the whisper before the way closes are where they happen. Not slowed with the game.
/// </summary>
public partial class AbilityVoice : Node
{
    /// <summary>Loudness of it all (dB).</summary>
    [Export] public float Volume = -4f;

    private AudioStreamPlayer _focus = null!, _pulse = null!, _brush = null!, _break = null!;
    private AudioStreamPlayer3D _rip = null!, _empty = null!, _closing = null!;
    private float _pulseLevel, _brushLevel, _pen;
    private double _untilClosing = -1.0;

    /// <summary>Concentrating: the pulse is heard and grows.</summary>
    public bool Focused { get; set; }

    /// <summary>Real seconds concentrating.</summary>
    public float Held { get; set; }

    /// <summary>The last thing it said (tests).</summary>
    public string Last { get; private set; } = "";

    public override void _Ready()
    {
        Name = "Voice";
        // About 0.2 s of work: each on its own thread, so that the scene does not wait seven times.
        var made = new float[7][];
        Func<float[]>[] make = [AbilitySounds.Focus, AbilitySounds.Pulse, AbilitySounds.Brush, AbilitySounds.Break, AbilitySounds.Rip, AbilitySounds.Empty, AbilitySounds.Closing];
        Parallel.For(0, make.Length, k => made[k] = make[k]());
        _focus = Inside(Stream(made[0]));
        _pulse = Inside(Stream(made[1], loop: true));
        _brush = Inside(Stream(made[2], loop: true));
        _break = Inside(Stream(made[3]));
        _rip = There(Stream(made[4]), 14f);
        _empty = There(Stream(made[5]), 10f);
        _closing = There(Stream(made[6]), 12f);
    }

    public void Begin() => Say("focus", _focus);

    /// <summary>The hand moved this much of the screen's height.</summary>
    public void Drawn(float share) => _pen += share;

    public void Cut(Vector3 at) => Say("rip", _rip, at);

    public void Miss(Vector3 at) => Say("empty", _empty, at);

    public void Snap() => Say("break", _break);

    /// <summary>A whisper at a place, so many seconds of game from now.</summary>
    public void WarnIn(double seconds, Vector3 at)
    {
        _untilClosing = Math.Max(seconds, 0.0);
        _closing.GlobalPosition = at;
    }

    public override void _Process(double delta)
    {
        float real = (float)(delta / Mathf.Max(Engine.TimeScale, 0.01));
        _pulseLevel = Mathf.MoveToward(_pulseLevel, Focused ? Mathf.Clamp(0.35f + Held * 0.13f, 0f, 1f) : 0f, real * (Focused ? 1f : 4f));
        // Louder the faster the hand goes; about a screen a second is loud.
        float speed = real > 0f ? _pen / real : 0f;
        _pen = 0f;
        _brushLevel += (Mathf.Clamp(speed * 0.9f, 0f, 1f) - _brushLevel) * (1f - Mathf.Exp(-real * 14f));
        Loop(_pulse, _pulseLevel);
        Loop(_brush, _brushLevel);
        if (_untilClosing < 0) return;
        _untilClosing -= delta;
        if (_untilClosing < 0) Say("closing", _closing, _closing.GlobalPosition);
    }

    private void Loop(AudioStreamPlayer player, float level)
    {
        bool on = level > 0.01f;
        if (on) player.VolumeDb = Volume + Mathf.LinearToDb(level);
        if (on != player.Playing)
        {
            if (on) player.Play();
            else player.Stop();
        }
    }

    private void Say(string what, AudioStreamPlayer player)
    {
        Last = what;
        player.VolumeDb = Volume;
        player.Play();
    }

    private void Say(string what, AudioStreamPlayer3D player, Vector3 at)
    {
        Last = what;
        player.VolumeDb = Volume + 3f;
        player.GlobalPosition = at;
        player.Play();
    }

    private AudioStreamPlayer Inside(AudioStream stream)
    {
        var player = new AudioStreamPlayer { Stream = stream };
        AddChild(player);
        return player;
    }

    private AudioStreamPlayer3D There(AudioStream stream, float size)
    {
        var player = new AudioStreamPlayer3D { Stream = stream, UnitSize = size, MaxDistance = 80f, PanningStrength = 0.7f };
        AddChild(player);
        return player;
    }

    /// <summary>Samples made by code as something Godot plays.</summary>
    public static AudioStreamWav Stream(float[] samples, bool loop = false)
    {
        var bytes = new byte[samples.Length * 2];
        for (int k = 0; k < samples.Length; k++) BitConverter.TryWriteBytes(bytes.AsSpan(2 * k), (short)(samples[k] * 32000f));
        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = AbilitySounds.Rate,
            Data = bytes,
            LoopMode = loop ? AudioStreamWav.LoopModeEnum.Forward : AudioStreamWav.LoopModeEnum.Disabled,
            LoopEnd = samples.Length,
        };
    }
}
