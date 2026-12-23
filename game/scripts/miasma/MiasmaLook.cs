using Godot;
using MiasmaGame.Simulation;

namespace MiasmaGame.Miasma;

/// <summary>
/// How the miasma looks, as a Godot resource editable in the inspector (also while the game runs: the fog view
/// re-applies it every second). Only visual: nothing here changes the simulation.
/// </summary>
[GlobalClass]
public partial class MiasmaLook : Resource
{
    private static readonly AmbientLayerSettings A = AmbientLayerSettings.Default;

    [ExportGroup("Base layer")]
    /// <summary>Extinction per metre of deep miasma: how opaque it is.</summary>
    [Export] public float BaseDensity = 1.6f;
    /// <summary>Share of that opacity a thin mist keeps (0..1): thin mist is see-through.</summary>
    [Export] public float ThinShare = 0.35f;
    /// <summary>Half-height (m) of the soft top of the layer.</summary>
    [Export] public float SoftTop = 0.2f;
    [Export] public Color BaseColor = new(0.9f, 0.95f, 1f);
    /// <summary>Cold light the harmful layer gives off, so it stands out from the grey haze over it (Valentin, 2026-12-22).</summary>
    [Export] public float Glow = 0.1f;
    [Export] public Color GlowColor = new(0.72f, 0.88f, 1f);
    /// <summary>Strength of the iridescent sheen on the dense miasma's top and edges, and the thickness (m) it starts at.</summary>
    [Export] public float Iridescence = 0.025f;
    [Export] public float IridescenceFrom = 1f;

    [ExportGroup("Veils and tongues")]
    /// <summary>Thin sheets, one inside another, that give it layers, folds and threads (read when it is built).</summary>
    [Export] public int VeilSheets = 4;
    [Export] public float VeilOpacity = 0.75f;
    /// <summary>Tone of the folds and the inner sheets, and of the crests and the outer ones.</summary>
    [Export] public Color VeilShade = new(0.27f, 0.31f, 0.4f);
    [Export] public Color VeilLight = new(0.93f, 0.96f, 1f);
    [Export] public float VeilGlow = 0.12f;
    /// <summary>Colour along the torn edges of the sheets, only where the miasma is deep.</summary>
    [Export] public float VeilIridescence = 0.35f;
    /// <summary>How much the surface swells (m, up or down).</summary>
    [Export] public float Swell = 0.7f;
    /// <summary>How far (m) its fronts reach out or in, in lobes and fingers, from where the simulation has them.</summary>
    [Export] public float FrontRagged = 1.3f;
    /// <summary>How far (m) under the sheets the volumetric fog starts.</summary>
    [Export] public float VeilDepth = 0.35f;
    /// <summary>Ribbons that lick out of its fronts and crests, at most (read when it is built).</summary>
    [Export] public int Tongues = 220;
    [Export] public float TongueOpacity = 0.75f;

    [ExportGroup("High layer")]
    /// <summary>Extinction per metre of the high ambient haze: neutral grey, only for the mood, it does no harm.</summary>
    [Export] public float HighDensity = 0.07f;
    [Export] public Color HighColor = new(0.62f, 0.64f, 0.68f);
    /// <summary>Share of its height up to which it keeps its full body (0..1).</summary>
    [Export] public float HighFade = 0.6f;
    /// <summary>Clearer band (m) just over the harmful layer, so its surface reads.</summary>
    [Export] public float HighGap = 1.2f;
    /// <summary>How much the haze gathers in drifting banks (0 = even, 1 = banks with clear air between them).</summary>
    [Export] public float HighBanks = 0.8f;
    /// <summary>Height (m) it rises over a full base layer in the open, and among trees.</summary>
    [Export] public float HighOpen = A.OpenHeight;
    [Export] public float HighForest = A.ForestHeight;
    /// <summary>Smoothing radius (cells) and share of the gap closed per update (10 per second).</summary>
    [Export] public int HighBlur = A.BlurRadius;
    [Export] public float HighLag = A.Lag;

    [ExportGroup("Wake")]
    /// <summary>
    /// The wake the character leaves walking, only visual (Valentin, 2026-12-21: slight, ~1 m, closes right behind,
    /// does not protect): radius (m), how much of the fog it clears (0..1), seconds it takes to close.
    /// </summary>
    [Export] public float WakeRadius = 1f;
    [Export] public float WakeDepth = 0.85f;
    [Export] public float WakeCloseSeconds = 1f;

    [ExportGroup("Tear")]
    /// <summary>
    /// The tear a Cut leaves in the high haze (only visual): seconds it takes to close once the Cut lets go, how ragged
    /// its edges are (m), how brightly they shine just after the blow, and how thick the shreds thrown aside are (0 = none).
    /// </summary>
    [Export] public float TearCloseSeconds = 4f;
    [Export] public float TearRagged = 1.1f;
    [Export] public float TearShine = 0.5f;
    [Export] public float TearShreds = 0.7f;

    [ExportGroup("Focus")]
    /// <summary>While concentrating: how many times brighter the harmful layer glows, and how much the haze thins (0..1).</summary>
    [Export] public float FocusGlow = 3f;
    [Export] public float FocusHaze = 0.7f;

    [ExportGroup("Volume")]
    /// <summary>Distance (m) over which the volumetric fog is computed: shorter = more detail.</summary>
    [Export] public float FogLength = 64f;
    /// <summary>How much the sky's ambient light lights the fog (0..1+): without it, fog in shade is near black.</summary>
    [Export] public float AmbientLight = 0.6f;

    public AmbientLayerSettings ToAmbientSettings() =>
        A with { OpenHeight = HighOpen, ForestHeight = HighForest, BlurRadius = HighBlur, Lag = HighLag };

    /// <summary>How the eye sees this fog, for aiming strokes at it.</summary>
    public FogSight ToSight() => new(BaseDensity, ThinShare, SoftTop, HighDensity, HighFade, HighGap);

    /// <summary>Pushes the shader values into a fog material.</summary>
    public void ApplyTo(ShaderMaterial material)
    {
        material.SetShaderParameter("base_density", BaseDensity);
        material.SetShaderParameter("thin_share", ThinShare);
        material.SetShaderParameter("soft_top", SoftTop);
        material.SetShaderParameter("base_albedo", BaseColor);
        material.SetShaderParameter("iridescence", Iridescence);
        material.SetShaderParameter("iridescence_from", IridescenceFrom);
        material.SetShaderParameter("veil_opacity", VeilOpacity);
        material.SetShaderParameter("veil_shade", VeilShade);
        material.SetShaderParameter("veil_light", VeilLight);
        material.SetShaderParameter("veil_glow", VeilGlow);
        material.SetShaderParameter("veil_iridescence", VeilIridescence);
        material.SetShaderParameter("tongue_opacity", TongueOpacity);
        material.SetShaderParameter("swell_height", Swell);
        material.SetShaderParameter("front_ragged", FrontRagged);
        material.SetShaderParameter("veil_depth", VeilDepth);
        material.SetShaderParameter("high_banks", HighBanks);
        material.SetShaderParameter("high_density", HighDensity);
        material.SetShaderParameter("high_albedo", HighColor);
        material.SetShaderParameter("high_fade", HighFade);
        material.SetShaderParameter("high_gap", HighGap);
        material.SetShaderParameter("glow", Glow);
        material.SetShaderParameter("glow_color", GlowColor);
        material.SetShaderParameter("tear_ragged", TearRagged);
        material.SetShaderParameter("focus_glow", FocusGlow);
        material.SetShaderParameter("focus_haze", FocusHaze);
        material.SetShaderParameter("tear_shine", TearShine);
        material.SetShaderParameter("tear_shreds", TearShreds);
        material.SetShaderParameter("wake_radius", WakeRadius);
        material.SetShaderParameter("wake_depth", WakeDepth);
    }
}
