using System.Collections.Generic;
using Godot;

namespace MiasmaGame.Tests.Mobility;

/// <summary>
/// Builds the mobility obstacle course from code (exact dimensions, used by tests and captures).
/// Lanes are laid side by side along X, <see cref="LaneSpacing"/> apart; each feature starts at Z = <see cref="FeatureZ"/>.
/// The character starts at Z = 0 and walks towards +Z. Ground top is at Y = 0.
/// </summary>
public partial class TestCourse : Node3D
{
    public const float LaneSpacing = 7f;
    public const float FeatureZ = 3f;
    public const float LaneWidth = 3f;
    public const float SlopeRise = 2f;
    public const float StairRise = 0.2f;
    public const float StairTread = 0.3f;
    public const int StairCount = 8;
    public const float CeilingGap = 1.0f;
    public const float DropPlatformHeight = 1.0f;
    /// <summary>Depth of blocks and top platforms, long enough that tests never walk off the far end.</summary>
    public const float Depth = 12f;

    private readonly Dictionary<Color, StandardMaterial3D> _materials = new();
    private readonly List<Lane> _lanes = new();

    public static readonly Color Grey = new(0.55f, 0.55f, 0.58f);
    public static readonly Color Blue = new(0.35f, 0.5f, 0.75f);
    public static readonly Color Green = new(0.4f, 0.65f, 0.4f);
    public static readonly Color Red = new(0.75f, 0.35f, 0.35f);
    public static readonly Color Sand = new(0.8f, 0.72f, 0.5f);

    /// <summary>Builds the given lanes (in order) and a ground slab under them.</summary>
    public void Build(params Lane[] lanes)
    {
        _lanes.Clear();
        _lanes.AddRange(lanes);
        float width = lanes.Length * LaneSpacing + 20f;
        float midX = (lanes.Length - 1) * LaneSpacing * 0.5f;
        AddBox(new Vector3(midX, -0.5f, 10f), new Vector3(width, 1f, 50f), Grey);
        for (int i = 0; i < lanes.Length; i++) BuildLane(lanes[i], i * LaneSpacing);
    }

    /// <summary>X coordinate of a lane's centre line.</summary>
    public float LaneX(Lane lane)
    {
        int index = _lanes.IndexOf(lane);
        return index < 0 ? float.NaN : index * LaneSpacing;
    }

    public static float SlopeRun(float degrees) => SlopeRise / Mathf.Tan(Mathf.DegToRad(degrees));

    /// <summary>Z where the top platform of a slope lane starts.</summary>
    public static float SlopeTopZ(float degrees) => FeatureZ + SlopeRun(degrees);

    public static float StairsTopZ => FeatureZ + StairCount * StairTread;
    public static float StairsTopY => StairCount * StairRise;

    private void BuildLane(Lane lane, float x)
    {
        switch (lane)
        {
            case Lane.Flat: break;
            case Lane.Slope20: Slope(x, 20f); break;
            case Lane.Slope35: Slope(x, 35f); break;
            case Lane.Slope45: Slope(x, 45f); break;
            case Lane.Slope55: Slope(x, 55f); break;
            case Lane.Step20: Block(x, 0.2f, Blue); break;
            case Lane.Step30: Block(x, 0.3f, Blue); break;
            case Lane.Step40: Block(x, 0.4f, Blue); break;
            case Lane.Step50: Block(x, 0.5f, Red); break;
            case Lane.Ledge100: Block(x, 1.0f, Green); break;
            case Lane.Ledge130: Block(x, 1.3f, Green); break;
            case Lane.Ledge150: Block(x, 1.5f, Green); break;
            case Lane.Ledge180: Block(x, 1.8f, Green); break;
            case Lane.Ledge200: Block(x, 2.0f, Red); break;
            case Lane.LowCeiling:
                Block(x, 1.3f, Green);
                // Slab over the ledge top only, leaving 1.0 m: no room to stand up there. Thick: its own top is out of reach.
                AddBox(new Vector3(x, 1.3f + CeilingGap + 0.75f, FeatureZ + Depth * 0.5f), new Vector3(LaneWidth, 1.5f, Depth), Red);
                break;
            case Lane.Wall:
                AddBox(new Vector3(x, 2f, FeatureZ + 0.5f), new Vector3(5f, 4f, 1f), Red);
                break;
            case Lane.VCorner:
                // Two 3 m high walls meeting at an apex at Z = FeatureZ + 2, opening towards -Z (60 degree V).
                const float length = 4f;
                const float half = 30f;
                float apexZ = FeatureZ + 2f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float angle = Mathf.DegToRad(half) * side;
                    // Wall direction from the apex back towards -Z, rotated by +-30 degrees.
                    Vector3 dir = new(Mathf.Sin(angle), 0f, -Mathf.Cos(angle));
                    Vector3 centre = new Vector3(x, 1.5f, apexZ) + dir * (length * 0.5f);
                    AddBox(centre, new Vector3(0.3f, 3f, length), Red, -angle);
                }
                break;
            case Lane.Stairs:
                for (int i = 0; i < StairCount; i++)
                {
                    float h = (i + 1) * StairRise;
                    float z0 = FeatureZ + i * StairTread;
                    float z1 = StairsTopZ + Depth;
                    AddBox(new Vector3(x, h * 0.5f, (z0 + z1) * 0.5f), new Vector3(LaneWidth, h, z1 - z0), i % 2 == 0 ? Blue : Sand);
                }
                break;
            case Lane.DropToStep:
                // A 1 m platform the character walks off, and a 0.4 m step it touches while falling.
                AddBox(new Vector3(x, DropPlatformHeight * 0.5f, -1f), new Vector3(LaneWidth, DropPlatformHeight, 4f), Sand);
                AddBox(new Vector3(x, 0.2f, FeatureZ + Depth * 0.5f), new Vector3(LaneWidth, 0.4f, Depth), Blue);
                break;
            case Lane.StepUnderCeiling:
                // A 0.3 m step with only 1.6 m of headroom above it: the 1.8 m capsule does not fit.
                Block(x, 0.3f, Blue);
                AddBox(new Vector3(x, 0.3f + 1.6f + 0.15f, FeatureZ + Depth * 0.5f), new Vector3(LaneWidth, 0.3f, Depth), Red);
                break;
            case Lane.TrimeshStairs:
                TrimeshStairs(x);
                break;
            case Lane.HeightmapHill:
                HeightmapHill(x);
                break;
        }
    }

    /// <summary>The same stairs as <see cref="Lane.Stairs"/>, but as one concave triangle mesh (like an imported model).</summary>
    private void TrimeshStairs(float x)
    {
        var st = new SurfaceTool();
        for (int i = 0; i < StairCount; i++)
        {
            float h = (i + 1) * StairRise;
            float z0 = FeatureZ + i * StairTread;
            float z1 = StairsTopZ + Depth;
            var box = new BoxMesh { Size = new Vector3(LaneWidth, h, z1 - z0) };
            st.AppendFrom(box, 0, new Transform3D(Basis.Identity, new Vector3(0f, h * 0.5f, (z0 + z1) * 0.5f)));
        }
        ArrayMesh mesh = st.Commit();
        var body = new StaticBody3D { Name = "TrimeshStairs", Position = new Vector3(x, 0f, 0f) };
        body.AddChild(new CollisionShape3D { Shape = mesh.CreateTrimeshShape() });
        body.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = Material(Sand) });
        AddChild(body);
    }

    public const int HillSize = 33;
    public const float HillGrade = 0.25f; // about 14 degrees on average

    /// <summary>Height of the bumpy hill at a local position (cell units, centre at 0).</summary>
    public static float HillHeight(float lx, float lz) =>
        (lz + HillSize * 0.5f) * HillGrade + 0.12f * Mathf.Sin(lx * 1.3f) * Mathf.Sin(lz * 0.9f) + 0.12f;

    /// <summary>A bumpy uphill HeightMapShape3D (like the game's terrain), starting at Z = FeatureZ.</summary>
    private void HeightmapHill(float x)
    {
        var data = new float[HillSize * HillSize];
        int half = HillSize / 2;
        for (int z = 0; z < HillSize; z++)
            for (int ix = 0; ix < HillSize; ix++)
                data[z * HillSize + ix] = HillHeight(ix - half, z - half);
        var shape = new HeightMapShape3D { MapWidth = HillSize, MapDepth = HillSize, MapData = data };
        var body = new StaticBody3D { Name = "HeightmapHill", Position = new Vector3(x, 0f, FeatureZ + half) };
        body.AddChild(new CollisionShape3D { Shape = shape });
        body.AddChild(new MeshInstance3D { Mesh = shape.GetDebugMesh(), MaterialOverride = Material(Green) });
        AddChild(body);
    }

    private void Block(float x, float height, Color color) =>
        AddBox(new Vector3(x, height * 0.5f, FeatureZ + Depth * 0.5f), new Vector3(LaneWidth, height, Depth), color);

    private void Slope(float x, float degrees)
    {
        float run = SlopeRun(degrees);
        // PrismMesh with left_to_right = 1 is a right triangle rising towards +X; turn it to rise towards +Z.
        var prism = new PrismMesh { LeftToRight = 1f, Size = new Vector3(run, SlopeRise, LaneWidth) };
        var body = new StaticBody3D { Name = $"Slope{degrees:0}" };
        body.Position = new Vector3(x, SlopeRise * 0.5f, FeatureZ + run * 0.5f);
        body.RotationDegrees = new Vector3(0f, -90f, 0f);
        body.AddChild(new CollisionShape3D { Shape = prism.CreateConvexShape(true, false) });
        body.AddChild(new MeshInstance3D { Mesh = prism, MaterialOverride = Material(Sand) });
        AddChild(body);
        AddBox(new Vector3(x, SlopeRise * 0.5f, FeatureZ + run + Depth * 0.5f), new Vector3(LaneWidth, SlopeRise, Depth), Grey);
    }

    private void AddBox(Vector3 centre, Vector3 size, Color color, float yawRadians = 0f)
    {
        var body = new StaticBody3D();
        body.Position = centre;
        body.Rotation = new Vector3(0f, yawRadians, 0f);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = Material(color) });
        AddChild(body);
    }

    private StandardMaterial3D Material(Color color)
    {
        if (!_materials.TryGetValue(color, out var material))
        {
            material = new StandardMaterial3D { AlbedoColor = color };
            _materials[color] = material;
        }
        return material;
    }
}
