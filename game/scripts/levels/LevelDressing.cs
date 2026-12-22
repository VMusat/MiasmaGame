using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.World;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Levels;

/// <summary>
/// How a level looks (Milestone 5, provisional art): trees grown crooked by its winds, the forest that goes on beyond its
/// edges, the cracks its miasma comes from and goes to, the lights of the places that hold it back, and the hour of the
/// day. Nothing here changes how it is played, except a wall nobody sees at the edge of the map.
/// </summary>
public partial class LevelDressing : Node3D
{
    private const int Beyond = 44, Crooked = 6;
    // All the trees are drawn as a few objects as large as the map: a lamp would draw every one of them six times over.
    private const uint TreeLayer = 2;
    private const float MostBend = 11f, Slender = 26f;

    [Export] public MiasmaSystem? Miasma;

    private readonly List<(StandardMaterial3D Material, OmniLight3D? Light, Func<float, float> Pulse)> _vents = [];

    public ShaderMaterial Branches { get; } = new();

    /// <summary>Metres the top of each tree leans, by the level's winds (tests).</summary>
    public IReadOnlyList<Vector2> Leans { get; private set; } = [];

    public void Build(Forest forest)
    {
        ArgumentNullException.ThrowIfNull(forest);
        LevelData level = forest.Level;
        Branches.Shader = GD.Load<Shader>("res://shaders/branches.gdshader");
        List<TreeTrunk> trees = [.. level.World.Trees, .. AddBeyond(level)];
        PlantTrees(level, trees);
        // Several waves can come out of one crack; and where a cairn or a lantern holds, it stays shut and dark.
        foreach (IGrouping<NVector2, MiasmaSpring> crack in level.Springs.GroupBy(s => s.Center))
        {
            MiasmaSpring[] waves = [.. crack];
            float held = level.Determined.Select(d => d.At(crack.Key)).DefaultIfEmpty(0f).Max();
            if (held < 0.5f) AddVent(level, crack.Key, waves[0].Radius, time => waves.Max(w => w.Pulse(time)), comesOut: true);
        }
        foreach (MiasmaSink sink in level.Sinks)
        {
            if (!level.Springs.Any(s => NVector2.Distance(s.Center, sink.Center) < 2f)) AddVent(level, sink.Center, sink.Radius, sink.Pulse, comesOut: false);
        }
        foreach (DeterminedPlace place in level.Determined) AddMark(level, place, forest.Marks.GetValueOrDefault(place.Name));
        AddLantern(level, level.Exit + new NVector2(1.6f, -1.6f), 3.2f);
        foreach (Refuge refuge in level.Refuges) AddRing(level, refuge);
        AddEdges(level.World.Layout.Cells);
    }

    private static Vector3 On(LevelData level, NVector2 p, float over = 0f) => new(p.X, level.World.Terrain.SampleHeight(p.X, p.Y) + over, p.Y);

    // ---------------------------------------------------------------- Trees

    private void PlantTrees(LevelData level, List<TreeTrunk> trees)
    {
        var groups = new List<Transform3D>[Crooked];
        for (int k = 0; k < Crooked; k++) groups[k] = [];
        var random = new RandomNumberGenerator { Seed = level.Land.Seed + 7 };
        var leans = new List<Vector2>();
        foreach (TreeTrunk tree in trees)
        {
            Vector2 lean = Lean(level, new NVector2(tree.Base.X, tree.Base.Z));
            leans.Add(lean);
            // Every tree of this wood is a little crooked by itself.
            Vector2 own = Vector2.Right.Rotated(random.Randf() * Mathf.Tau) * random.RandfRange(0.2f, 0.7f), all = lean + own;
            int group = Mathf.Clamp(Mathf.RoundToInt(all.Length() / tree.Radius / MostBend * (Crooked - 1)), 0, Crooked - 1);
            Vector3 x = new Vector3(all.X, 0f, all.Y).Normalized() * tree.Radius, y = new(0f, tree.Height, 0f);
            groups[group].Add(new Transform3D(new Basis(x, y, x.Cross(Vector3.Up)), new Vector3(tree.Base.X, tree.Base.Y, tree.Base.Z)));
        }
        Leans = leans;
        for (int k = 0; k < Crooked; k++)
        {
            if (groups[k].Count == 0) continue;
            float bend = MostBend * k / (Crooked - 1);
            AddChild(Many($"Trunks{k}", LevelMeshes.Trunk(bend, (ulong)(k + 1)), WorldBuilder.Bark(), groups[k]));
            AddChild(Many($"Branches{k}", LevelMeshes.Branches(bend, Slender, (ulong)(k + 11)), Branches, groups[k]));
        }
    }

    /// <summary>Which way and how much (m at the top) the winds have bent a tree there: where they blow hardest, on their way out.</summary>
    public static Vector2 Lean(LevelData level, NVector2 at)
    {
        ArgumentNullException.ThrowIfNull(level);
        NVector2 sum = NVector2.Zero;
        foreach (WindNode wind in level.Winds)
        {
            NVector2 most = NVector2.Zero;
            for (int k = 0; k < 8; k++)
            {
                float time = wind.Period > 0f ? wind.Period * k / 8f : 0f;
                NVector2 w = wind.WindAt(at, time);
                if (wind.Pulse(time) > 0f && w.Length() > most.Length()) most = w;
            }
            sum += most;
        }
        float strength = sum.Length();
        return strength < 0.05f ? Vector2.Zero : new Vector2(sum.X, sum.Y) / strength * 2.8f * Mathf.Min(1f, strength / 2.5f);
    }

    private static MultiMeshInstance3D Many(string name, Mesh mesh, Material material, List<Transform3D> places)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = places.Count };
        for (int k = 0; k < places.Count; k++) many.SetInstanceTransform(k, places[k]);
        return new MultiMeshInstance3D { Name = name, Multimesh = many, MaterialOverride = material, Layers = TreeLayer };
    }

    // ---------------------------------------------------------------- Beyond the map

    /// <summary>The ground goes on, rising, with trees: the level lies in a wood, not on a table.</summary>
    private List<TreeTrunk> AddBeyond(LevelData level)
    {
        int size = level.World.Layout.Cells;
        Heightfield terrain = level.World.Terrain;
        float Height(float x, float z)
        {
            float inX = Mathf.Clamp(x, 0f, size), inZ = Mathf.Clamp(z, 0f, size), far = new Vector2(x - inX, z - inZ).Length();
            float edge = terrain.SampleHeight(inX, inZ), rise = Mathf.SmoothStep(2f, Beyond, far);
            return Mathf.Lerp(edge, level.Land.BaseHeight + 7f, rise) + 1.2f * rise * Mathf.Sin(x * 0.21f) * Mathf.Cos(z * 0.17f);
        }
        const int step = 2;
        int n = (size + 2 * Beyond) / step;
        var points = new List<Vector3>();
        var normals = new List<Vector3>();
        for (int iz = 0; iz < n; iz++)
        {
            for (int ix = 0; ix < n; ix++)
            {
                float x = ix * step - Beyond, z = iz * step - Beyond;
                if (x >= 0 && z >= 0 && x + step <= size && z + step <= size) continue;
                Vector3 a = new(x, Height(x, z), z), b = new(x + step, Height(x + step, z), z), c = new(x + step, Height(x + step, z + step), z + step), d = new(x, Height(x, z + step), z + step);
                Vector3 normal = (d - a).Cross(b - a).Normalized();
                points.AddRange([a, b, c, a, c, d]);
                for (int k = 0; k < 6; k++) normals.Add(normal);
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = normals.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        AddChild(new MeshInstance3D
        {
            Name = "Beyond", Mesh = mesh,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = WorldBuilder.ForestFloor, Roughness = 1f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        });

        var random = new RandomNumberGenerator { Seed = level.Land.Seed + 3 };
        var trees = new List<TreeTrunk>();
        for (int k = 0; k < 1500; k++)
        {
            float x = random.RandfRange(-Beyond, size + Beyond), z = random.RandfRange(-Beyond, size + Beyond);
            if (x > -1f && z > -1f && x < size + 1f && z < size + 1f) continue;
            trees.Add(new TreeTrunk(new System.Numerics.Vector3(x, Height(x, z) - 0.1f, z), random.RandfRange(0.18f, 0.42f), random.RandfRange(8f, 13f)));
        }
        return trees;
    }

    private void AddEdges(int size)
    {
        var body = new StaticBody3D { Name = "Edges", CollisionLayer = PhysicsLayers.World, CollisionMask = 0 };
        (Vector3 Normal, float Offset)[] sides = [(Vector3.Right, 0.6f), (Vector3.Left, 0.6f - size), (Vector3.Back, 0.6f), (Vector3.Forward, 0.6f - size)];
        foreach ((Vector3 normal, float offset) in sides)
            body.AddChild(new CollisionShape3D { Shape = new WorldBoundaryShape3D { Plane = new Plane(normal, offset) } });
        AddChild(body);
    }

    // ---------------------------------------------------------------- Where the miasma comes from and goes to

    private void AddVent(LevelData level, NVector2 at, float radius, Func<float, float> pulse, bool comesOut)
    {
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.02f, 0.02f, 0.03f), Roughness = 1f, EmissionEnabled = true,
            Emission = comesOut ? new Color(0.45f, 0.75f, 1f) : new Color(0.28f, 0.12f, 0.4f), EmissionEnergyMultiplier = 0f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        AddChild(new MeshInstance3D
        {
            Name = comesOut ? "Spring" : "Sink", MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = LevelMeshes.Crack((x, z) => level.World.Terrain.SampleHeight(x, z), new Vector2(at.X, at.Y), Mathf.Min(radius * 0.75f, 6f), (ulong)(at.X * 31f + at.Y)),
        });
        OmniLight3D? light = null;
        if (comesOut)
        {
            light = new OmniLight3D { Position = On(level, at, 1.6f), OmniRange = radius * 1.15f, LightColor = new Color(0.6f, 0.82f, 1f), LightEnergy = 0f, LightVolumetricFogEnergy = 1.2f };
            AddChild(light);
        }
        _vents.Add((material, light, pulse));
    }

    public override void _Process(double delta)
    {
        if (Miasma?.Simulation is not { } sim) return;
        // Ahead, like the rest of the signs: the ground lights up before it breathes out.
        float time = (float)sim.Time + 2f * sim.Settings.Dt / MiasmaSystem.StepInterval;
        foreach ((StandardMaterial3D material, OmniLight3D? light, Func<float, float> pulse) in _vents)
        {
            float on = pulse(time);
            material.EmissionEnergyMultiplier = 0.15f + 2.2f * on;
            if (light is null) continue;
            light.LightEnergy = 1.6f * on;
            light.Visible = on > 0.03f; // a level can have two dozen
        }
    }

    // ---------------------------------------------------------------- What holds it back

    private void AddMark(LevelData level, DeterminedPlace place, DeterminedPiece.Mark mark)
    {
        NVector2 middle = place.To is { } to ? (place.From + to) / 2f : place.From;
        switch (mark)
        {
            case DeterminedPiece.Mark.Lantern:
                AddLantern(level, middle + new NVector2(-1.4f, -1.4f), 3.6f, strong: true);
                break;
            case DeterminedPiece.Mark.StandingStone:
                // The stone itself is part of the level's land; this is what it gives off.
                AddChild(new OmniLight3D { Position = On(level, middle, 3f), OmniRange = 13f, LightColor = new Color(1f, 0.78f, 0.45f), LightEnergy = 2.2f, LightVolumetricFogEnergy = 2f });
                break;
            case DeterminedPiece.Mark.Cairn:
                for (int k = 0; k < 4; k++)
                {
                    float wide = 0.9f - 0.2f * k;
                    AddStone(On(level, middle, 0.12f + 0.28f * k), new Vector3(wide, 0.3f, wide * 0.8f), 0.9f * k, (ulong)k + 40);
                }
                break;
        }
    }

    private void AddLantern(LevelData level, NVector2 at, float height, bool strong = false)
    {
        Vector3 foot = On(level, at);
        var iron = new StandardMaterial3D { AlbedoColor = new Color(0.13f, 0.12f, 0.12f), Roughness = 0.7f };
        var warm = new Color(1f, 0.68f, 0.32f);
        AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.09f, Height = height, RadialSegments = 6 }, MaterialOverride = iron, Position = foot + Vector3.Up * height / 2f });
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.7f, 0.06f, 0.06f) }, MaterialOverride = iron, Position = foot + new Vector3(0.3f, height, 0f) });
        Vector3 lamp = foot + new Vector3(0.6f, height - 0.35f, 0f);
        AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.22f, Height = 0.16f, RadialSegments = 6 }, MaterialOverride = iron, Position = lamp + Vector3.Up * 0.26f });
        AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.16f, BottomRadius = 0.12f, Height = 0.36f, RadialSegments = 6 }, Position = lamp,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = warm, EmissionEnabled = true, Emission = warm, EmissionEnergyMultiplier = 5f },
        });
        AddChild(new OmniLight3D { Name = "LanternLight", Position = lamp, OmniRange = strong ? 15f : 10f, LightColor = warm, LightEnergy = strong ? 5f : 3f, LightVolumetricFogEnergy = 2f, ShadowEnabled = strong, ShadowCasterMask = ~TreeLayer });
    }

    /// <summary>A ring of stones: somebody has waited here before.</summary>
    private void AddRing(LevelData level, Refuge refuge)
    {
        if (refuge.Lookout) return;
        const int stones = 9;
        for (int k = 0; k < stones; k++)
        {
            float a = Mathf.Tau * k / stones;
            NVector2 at = refuge.At + new NVector2(Mathf.Cos(a), Mathf.Sin(a)) * (refuge.Radius + 0.3f);
            AddStone(On(level, at, 0.08f), new Vector3(0.5f, 0.32f, 0.36f), -a, (ulong)k + 60);
        }
    }

    private void AddStone(Vector3 at, Vector3 size, float yaw, ulong seed) => AddChild(new MeshInstance3D
    {
        Mesh = LevelMeshes.Stone(size, seed, courses: false), MaterialOverride = WorldBuilder.Stone(), Position = at, Rotation = new Vector3(0f, yaw, 0f),
    });
}
