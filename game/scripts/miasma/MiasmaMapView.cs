using Godot;
using MiasmaGame.Simulation;
using MiasmaGame.Stalkers;

namespace MiasmaGame.Miasma;

/// <summary>
/// Top-down debug map of the miasma grid in a corner of the screen, cycled with miasma_map (F3): off → thickness →
/// flow → determination → wind (with the springs and sinks) → off. With a stalker about, what it perceives comes first
/// (<see cref="StalkerView"/>). One texel per cell, refreshed after every simulation step; the player is a dot.
/// Map orientation: +X to the right, +Z down.
/// </summary>
public partial class MiasmaMapView : CanvasLayer
{
    private static readonly StringName ActionMap = "miasma_map";

    public enum Mode { Off, Thickness, Flow, Determination, Wind, Stalkers }

    [Export] public MiasmaSystem? Miasma;
    [Export] public Node3D? Player;
    [Export] public StalkerPack? Pack;
    /// <summary>Screen pixels per cell.</summary>
    [Export] public int PixelsPerCell = 3;
    /// <summary>Small maps are drawn larger, up to about this side (px).</summary>
    [Export] public int WantedSide = 384;
    /// <summary>Wind (m/s) shown as the strongest colour.</summary>
    [Export] public float FullWind = 5f;
    /// <summary>Thickness (m) shown as the strongest colour.</summary>
    [Export] public float FullThickness = 2.5f;
    /// <summary>Speed (m/s) shown as the strongest colour in flow mode.</summary>
    [Export] public float FullSpeed = 1.5f;
    /// <summary>Mode at start (Off in play; the capture scene shows the map).</summary>
    [Export] public Mode StartMode = Mode.Off;

    private TextureRect _rect = null!;
    private ColorRect _dot = null!, _dog = null!;
    private Label _legend = null!;
    private Image? _image;
    private ImageTexture? _texture;
    private byte[] _pixels = [];
    private int _size;

    public Mode Current { get; private set; } = Mode.Off;

    /// <summary>The texture shown (for tests).</summary>
    public ImageTexture? Texture => _texture;

    public override void _Ready()
    {
        Layer = 90;
        _rect = new TextureRect { Name = "Map", TextureFilter = CanvasItem.TextureFilterEnum.Nearest, StretchMode = TextureRect.StretchModeEnum.Scale };
        _dot = new ColorRect { Name = "Player", Color = new Color(1f, 0.55f, 0.1f), Size = new Vector2(6f, 6f) };
        _legend = new Label { Name = "Legend" };
        _legend.AddThemeColorOverride("font_outline_color", Colors.Black);
        _legend.AddThemeConstantOverride("outline_size", 4);
        AddChild(_rect);
        _rect.AddChild(_dot);
        _dog = new ColorRect { Name = "Stalker", Color = new Color(1f, 0.1f, 0.15f), Size = new Vector2(8f, 8f), Visible = false };
        _rect.AddChild(_dog);
        AddChild(_legend);
        Current = StartMode;
        Visible = Current != Mode.Off;
        if (Miasma is not null) Miasma.Stepped += OnStepped;
    }

    public override void _ExitTree()
    {
        if (Miasma is not null) Miasma.Stepped -= OnStepped;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(ActionMap)) Cycle();
    }

    public void Cycle()
    {
        Current = Current switch
        {
            Mode.Off when Pack is { Dogs.Count: > 0 } => Mode.Stalkers,
            Mode.Stalkers => Mode.Thickness,
            _ => (Mode)(((int)Current + 1) % 5),
        };
        Visible = Current != Mode.Off;
        if (Visible) Refresh();
    }

    private void OnStepped()
    {
        if (Visible) Refresh();
    }

    /// <summary>Redraws the map from the simulation's current state.</summary>
    public void Refresh()
    {
        MiasmaSimulation? sim = Miasma?.Simulation;
        if (sim is null || Current == Mode.Off) return;
        EnsureTexture(sim.Grid.Size);
        Fill(sim);
        _image!.SetData(_size, _size, false, Image.Format.Rgb8, _pixels);
        _texture!.Update(_image);
        Place(sim.Grid);
    }

    private void EnsureTexture(int size)
    {
        if (_image is not null && _size == size) return;
        _size = size;
        _pixels = new byte[size * size * 3];
        _image = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
        _texture = ImageTexture.CreateFromImage(_image);
        _rect.Texture = _texture;
    }

    private void Fill(MiasmaSimulation sim)
    {
        MiasmaGrid grid = sim.Grid;
        int n = grid.Size;
        for (int i = 0; i < grid.Count; i++)
        {
            // Background: open ground light, forest darker green, the clearing slightly blue.
            float forest = grid.Forest[i];
            float r = 0.55f - 0.35f * forest, g = 0.58f - 0.25f * forest, b = 0.5f - 0.3f * forest;
            switch (Current)
            {
                case Mode.Thickness or Mode.Stalkers:
                {
                    float t = Mathf.Clamp(sim.Density[i] / FullThickness, 0f, 1f);
                    // Grey-white mist turning violet where it is thick (corazón).
                    float a = Mathf.Clamp(sim.Density[i] / 0.15f, 0f, 1f);
                    Blend(ref r, ref g, ref b, 0.85f - 0.2f * t, 0.85f - 0.45f * t, 0.9f, a);
                    break;
                }
                case Mode.Flow:
                {
                    int x = i % n, z = i / n;
                    float h = Mathf.Max(sim.Density[i], 0.05f);
                    float qx = 0.5f * (sim.FluxEast[i] + (x > 0 ? sim.FluxEast[i - 1] : 0f));
                    float qz = 0.5f * (sim.FluxSouth[i] + (z > 0 ? sim.FluxSouth[i - n] : 0f));
                    float speed = Mathf.Sqrt(qx * qx + qz * qz) / h;
                    float s = Mathf.Clamp(speed / FullSpeed, 0f, 1f);
                    if (sim.Density[i] < 0.01f) s = 0f;
                    // Direction as hue, speed as strength.
                    var c = Color.FromHsv((Mathf.Atan2(qz, qx) / Mathf.Tau + 1f) % 1f, 0.9f, 1f);
                    Blend(ref r, ref g, ref b, c.R, c.G, c.B, s);
                    break;
                }
                case Mode.Determination:
                    Blend(ref r, ref g, ref b, 0.3f, 0.6f, 1f, grid.Determination[i]);
                    break;
                case Mode.Wind:
                {
                    // Hue = where it blows to; what is sheltered from it stays the colour of the ground.
                    System.Numerics.Vector2 wind = sim.NodeWindAt(new System.Numerics.Vector2(i % n + 0.5f, i / n + 0.5f), (float)sim.Time);
                    var c = Color.FromHsv((Mathf.Atan2(wind.Y, wind.X) / Mathf.Tau + 1f) % 1f, 0.8f, 1f);
                    Blend(ref r, ref g, ref b, c.R, c.G, c.B, Mathf.Clamp(wind.Length() / FullWind, 0f, 1f));
                    break;
                }
            }
            if (Current == Mode.Wind) MarkSources(sim, i % n, i / n, ref r, ref g, ref b);
            _pixels[3 * i] = (byte)(Mathf.Clamp(r, 0f, 1f) * 255f);
            _pixels[3 * i + 1] = (byte)(Mathf.Clamp(g, 0f, 1f) * 255f);
            _pixels[3 * i + 2] = (byte)(Mathf.Clamp(b, 0f, 1f) * 255f);
        }
    }

    // Springs as red rings and sinks as black ones, filled while they work.
    private static void MarkSources(MiasmaSimulation sim, int x, int z, ref float r, ref float g, ref float b)
    {
        System.Numerics.Vector2 at = new(x + 0.5f, z + 0.5f);
        float time = (float)sim.Time;
        foreach (MiasmaSink sink in sim.Sinks)
        {
            float d = System.Numerics.Vector2.Distance(at, sink.Center);
            if (d < 1.5f || MathF.Abs(d - sink.Radius) < 0.5f) Blend(ref r, ref g, ref b, 0f, 0f, 0f, d < 1.5f ? sink.Pulse(time) : 0.7f);
        }
        foreach (MiasmaSpring spring in sim.Springs)
        {
            float d = System.Numerics.Vector2.Distance(at, spring.Center);
            if (d is >= 1.5f and < 3f || MathF.Abs(d - spring.Radius) < 0.5f) Blend(ref r, ref g, ref b, 1f, 0.1f, 0.1f, d < 3f ? spring.Pulse(time) : 0.7f);
        }
    }

    private static void Blend(ref float r, ref float g, ref float b, float tr, float tg, float tb, float amount)
    {
        r += (tr - r) * amount;
        g += (tg - g) * amount;
        b += (tb - b) * amount;
    }

    private void Place(MiasmaGrid grid)
    {
        int pixels = Mathf.Max(PixelsPerCell, WantedSide / grid.Size);
        float side = grid.Size * pixels;
        Vector2 screen = GetViewport().GetVisibleRect().Size;
        _rect.Position = new Vector2(screen.X - side - 12f, 12f);
        _rect.Size = new Vector2(side, side);
        _legend.Position = new Vector2(_rect.Position.X, side + 16f);
        _legend.Text = Current switch
        {
            Mode.Thickness => $"Miasma thickness (violet = {FullThickness:0.#} m+)   F3 next",
            Mode.Flow => $"Miasma flow (hue = direction, strength = speed up to {FullSpeed:0.#} m/s)   F3 next",
            Mode.Determination => "Determination (blue = 1)   F3 next",
            Mode.Stalkers => "Stalker (red) and you. On the ground: what each head sees\nred ring = last seen, green = heard   F3 next",
            _ => $"Wind (hue = direction, up to {FullWind:0.#} m/s)\nSprings red, sinks black   F3 off",
        };
        _dog.Visible = Pack is { Dogs.Count: > 0 };
        if (_dog.Visible) _dog.Position = new Vector2(Pack!.Dogs[0].GlobalPosition.X * pixels - 4f, Pack.Dogs[0].GlobalPosition.Z * pixels - 4f);
        if (Player is null) return;
        Vector3 p = Player.GlobalPosition;
        _dot.Position = new Vector2(p.X * pixels - 3f, p.Z * pixels - 3f);
    }
}
