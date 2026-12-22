using Godot;
using MiasmaGame.Levels;
using MiasmaGame.World;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace MiasmaGame.WorldView;

/// <summary>
/// Builds the Godot nodes (meshes and collision) for a <see cref="WorldData"/>: terrain, standing trees and obstacles.
/// The data itself comes from the pure C# library MiasmaGame.World, so the simulation reads exactly the same world.
/// </summary>
public partial class WorldBuilder : Node3D
{
    public WorldData? World { get; private set; }

    /// <summary>Removes any previous build and creates the nodes for <paramref name="world"/>.</summary>
    /// <param name="dressed">A level: stones and steps get their worn shapes, and its trees are drawn by LevelDressing.</param>
    public void Build(WorldData world, bool dressed = false)
    {
        foreach (Node child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
        World = world;
        AddChild(BuildTerrain(world, dressed));
        AddChild(BuildTrees(world.Trees, drawn: !dressed));
        AddChild(BuildObstacles(world.Obstacles, dressed));
        Frost.SetShaderParameter("grid_size", (float)world.Layout.Cells);
    }

    /// <summary>The same nodes under one of their own, for the preview of a level in the editor.</summary>
    public static Node3D Nodes(WorldData world)
    {
        var root = new Node3D { Name = "Preview" };
        root.AddChild(BuildTerrain(world));
        root.AddChild(BuildTrees(world.Trees));
        root.AddChild(BuildObstacles(world.Obstacles));
        return root;
    }

    private static Vector3 ToGodot(NVector3 v) => new(v.X, v.Y, v.Z);

    // ---------------------------------------------------------------- Terrain

    private static StaticBody3D BuildTerrain(WorldData world, bool dressed = false)
    {
        Heightfield t = world.Terrain;
        int n = t.Resolution;
        var body = new StaticBody3D { Name = "Terrain", CollisionLayer = PhysicsLayers.World, CollisionMask = 0 };

        // Collision: HeightMapShape3D is centred on its node and uses 1 unit per sample.
        var shape = new HeightMapShape3D { MapWidth = n, MapDepth = n, MapData = t.Heights };
        body.AddChild(new CollisionShape3D { Name = "Shape", Shape = shape, Position = new Vector3(t.Size * 0.5f, 0f, t.Size * 0.5f) });

        // Mesh: built directly from arrays (SurfaceTool is ~10x slower, see docs/tech/godot-4.8.md).
        var vertices = new Vector3[n * n];
        var normals = new Vector3[n * n];
        var colors = new Color[n * n];
        for (int iz = 0; iz < n; iz++)
        {
            for (int ix = 0; ix < n; ix++)
            {
                int i = iz * n + ix;
                vertices[i] = new Vector3(ix * t.CellSize, t[ix, iz], iz * t.CellSize);
                float hl = t[Mathf.Max(ix - 1, 0), iz], hr = t[Mathf.Min(ix + 1, n - 1), iz];
                float hd = t[ix, Mathf.Max(iz - 1, 0)], hu = t[ix, Mathf.Min(iz + 1, n - 1)];
                normals[i] = new Vector3(hl - hr, 2f * t.CellSize, hd - hu).Normalized();
                colors[i] = dressed ? LevelColor(world, ix, iz, normals[i]) : TerrainColor(world, ix, iz, normals[i]);
            }
        }
        var indices = new int[(n - 1) * (n - 1) * 6];
        int k = 0;
        for (int iz = 0; iz < n - 1; iz++)
        {
            for (int ix = 0; ix < n - 1; ix++)
            {
                int i = iz * n + ix;
                // Same winding as the verified spike terrain (experiments/godot-research). Placeholder materials
                // also disable back-face culling, so a wrong winding could never hide the ground.
                indices[k++] = i; indices[k++] = i + 1; indices[k++] = i + n;
                indices[k++] = i + 1; indices[k++] = i + n + 1; indices[k++] = i + n;
            }
        }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.Color] = colors;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D
        {
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            Roughness = 1f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NextPass = Frost,
        });
        body.AddChild(new MeshInstance3D { Name = "Mesh", Mesh = mesh });
        return body;
    }

    /// <summary>
    /// Frost the miasma leaves, drawn over the world's materials as their next pass (shaders/miasma_frost.gdshader,
    /// fed by MiasmaFogView through a global shader texture). Shared by all of them while a world is built; released
    /// when the builder leaves the tree (a static Godot resource that is never released leaks at exit).
    /// </summary>
    private static ShaderMaterial Frost => _frost ??= new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/miasma_frost.gdshader") };
    private static ShaderMaterial? _frost;

    public override void _ExitTree() => _frost = null;

    public static readonly Color ForestFloor = new(0.33f, 0.31f, 0.25f);

    /// <summary>Worn stone, with the frost of the miasma.</summary>
    public static StandardMaterial3D Stone() => new() { AlbedoColor = new Color(0.52f, 0.51f, 0.49f), VertexColorUseAsAlbedo = true, Roughness = 1f, NextPass = Frost };

    public static StandardMaterial3D Bark() => new() { AlbedoColor = new Color(0.27f, 0.22f, 0.18f), VertexColorUseAsAlbedo = true, Roughness = 1f, NextPass = Frost };

    // A level's ground: litter under the trees, grass by the way in, ash where the miasma lies low, rock where it is steep.
    private static Color LevelColor(WorldData world, int ix, int iz, Vector3 normal)
    {
        WorldLayout l = world.Layout;
        var p = new NVector2(ix, iz);
        float slope = Mathf.RadToDeg(normal.AngleTo(Vector3.Up)), depth = l.BaseHeight - world.Terrain[ix, iz];
        Color c = ForestFloor.Lerp(new Color(0.38f, 0.42f, 0.28f), 0.8f * (1f - Mathf.SmoothStep(4f, 11f, NVector2.Distance(p, l.ClearingCenter))));
        c = c.Lerp(new Color(0.27f, 0.27f, 0.29f), Mathf.SmoothStep(0.4f, 2.5f, depth));
        c = c.Lerp(new Color(0.42f, 0.40f, 0.38f), Mathf.SmoothStep(24f, 42f, slope));
        // Patches, always the same.
        float patch = 0.5f + 0.25f * (Mathf.Sin(ix * 0.7f + 1.3f * Mathf.Sin(iz * 0.41f)) + Mathf.Sin(iz * 0.9f + 1.7f * Mathf.Sin(ix * 0.37f)));
        return c * Mathf.Lerp(0.86f, 1.12f, patch);
    }

    /// <summary>Placeholder colours that make the terrain readable: clearing, slopes, steep faces, hollow.</summary>
    private static Color TerrainColor(WorldData world, int ix, int iz, Vector3 normal)
    {
        WorldLayout l = world.Layout;
        var p = new NVector2(ix, iz);
        float slope = Mathf.RadToDeg(normal.AngleTo(Vector3.Up));
        var grass = new Color(0.45f, 0.52f, 0.36f);
        var forestFloor = new Color(0.40f, 0.38f, 0.30f);
        var rock = new Color(0.50f, 0.49f, 0.47f);
        var hollow = new Color(0.30f, 0.30f, 0.28f);

        Color c = NVector2.Distance(p, l.ClearingCenter) < l.ClearingRadius + 2f || l.InCourse(p, 1f) ? grass : forestFloor;
        float depth = l.BaseHeight - world.Terrain[ix, iz];
        if (depth > 0.3f && NVector2.Distance(p, l.HollowCenter) < l.HollowRadius) c = c.Lerp(hollow, Mathf.Clamp(depth / l.HollowDepth, 0f, 1f));
        if (slope > 25f) c = c.Lerp(rock, Mathf.Clamp((slope - 25f) / 20f, 0f, 1f));
        return c;
    }

    // ---------------------------------------------------------------- Trees

    private static Node3D BuildTrees(IReadOnlyList<TreeTrunk> trees, bool drawn = true)
    {
        var root = new Node3D { Name = "Trees" };

        if (drawn) root.AddChild(DrawTrunks(trees));
        root.AddChild(BuildTrunkColliders(trees));
        return root;
    }

    private static MultiMeshInstance3D DrawTrunks(IReadOnlyList<TreeTrunk> trees)
    {
        // One MultiMesh of unit cylinders scaled per trunk (cheap to render thousands).
        var multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            Mesh = new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 10, Rings = 1 },
            InstanceCount = trees.Count,
        };
        for (int i = 0; i < trees.Count; i++)
        {
            TreeTrunk t = trees[i];
            var basis = Basis.Identity.Scaled(new Vector3(t.Radius, t.Height, t.Radius));
            multimesh.SetInstanceTransform(i, new Transform3D(basis, ToGodot(t.Base) + new Vector3(0f, t.Height * 0.5f, 0f)));
        }
        var trunkMaterial = new StandardMaterial3D { AlbedoColor = new Color(0.33f, 0.26f, 0.20f), Roughness = 1f, NextPass = Frost };
        return new MultiMeshInstance3D { Name = "TrunkMeshes", Multimesh = multimesh, MaterialOverride = trunkMaterial };
    }

    private static StaticBody3D BuildTrunkColliders(IReadOnlyList<TreeTrunk> trees)
    {
        // Collision: one static body with a cylinder shape per trunk, on the "trees" layer.
        var body = new StaticBody3D { Name = "TrunkColliders", CollisionLayer = PhysicsLayers.Trees, CollisionMask = 0 };
        foreach (TreeTrunk t in trees)
        {
            // The node keeps the shape; letting go of the C# side at once spares over a thousand loose references, which
            // crashed Godot when it closed soon after (2026-12-22).
            using var trunk = new CylinderShape3D { Radius = t.Radius, Height = t.Height };
            body.AddChild(new CollisionShape3D
            {
                Shape = trunk,
                Position = ToGodot(t.Base) + new Vector3(0f, t.Height * 0.5f, 0f),
            });
        }
        return body;
    }

    // ---------------------------------------------------------------- Obstacles

    private static Node3D BuildObstacles(IReadOnlyList<Obstacle> obstacles, bool dressed = false)
    {
        var root = new Node3D { Name = "Obstacles" };
        var rockMaterial = new StandardMaterial3D { AlbedoColor = new Color(0.55f, 0.54f, 0.52f), Roughness = 1f, NextPass = Frost };
        var rampMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.62f, 0.56f, 0.44f),
            Roughness = 1f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            NextPass = Frost,
        };
        var logMaterial = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.30f, 0.20f), Roughness = 1f, NextPass = Frost };

        if (dressed) rockMaterial = rampMaterial = Stone();
        ulong seed = 0;
        foreach (Obstacle o in obstacles)
        {
            var body = new StaticBody3D { Name = o.Name, CollisionLayer = PhysicsLayers.World, CollisionMask = 0 };
            seed++;
            switch (o.Kind)
            {
                case ObstacleKind.Rock:
                    body.Transform = new Transform3D(
                        Basis.FromEuler(new Vector3(Mathf.DegToRad(o.PitchDegrees), Mathf.DegToRad(o.YawDegrees), 0f)), ToGodot(o.Center));
                    var size = ToGodot(o.Size);
                    body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
                    body.AddChild(new MeshInstance3D { Mesh = dressed ? LevelMeshes.Stone(size, seed, courses: size.Z < 2.5f && size.X > 2f) : new BoxMesh { Size = size }, MaterialOverride = rockMaterial });
                    break;

                case ObstacleKind.Ramp:
                    body.Transform = new Transform3D(Basis.FromEuler(new Vector3(0f, Mathf.DegToRad(o.YawDegrees), 0f)), ToGodot(o.Center));
                    Vector3[] wedge = WedgePoints(o.Size.X, o.Size.Y, o.Size.Z);
                    body.AddChild(new CollisionShape3D { Shape = new ConvexPolygonShape3D { Points = wedge } });
                    body.AddChild(new MeshInstance3D { Mesh = dressed ? LevelMeshes.Steps(ToGodot(o.Size), seed) : WedgeMesh(wedge), MaterialOverride = rampMaterial });
                    break;

                case ObstacleKind.Log:
                    Vector3 a = ToGodot(o.Start), b = ToGodot(o.End);
                    Vector3 axis = (b - a).Normalized();
                    // Cylinder's local Y along the log axis.
                    Vector3 side = Mathf.Abs(axis.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : axis.Cross(Vector3.Up).Normalized();
                    var basis = new Basis(side, axis, side.Cross(axis).Normalized());
                    body.Transform = new Transform3D(basis, (a + b) * 0.5f);
                    float length = a.DistanceTo(b);
                    body.AddChild(new CollisionShape3D { Shape = new CylinderShape3D { Radius = o.Radius, Height = length } });
                    body.AddChild(new MeshInstance3D
                    {
                        Mesh = new CylinderMesh { TopRadius = o.Radius, BottomRadius = o.Radius, Height = length, RadialSegments = 12 },
                        MaterialOverride = logMaterial,
                    });
                    break;
            }
            root.AddChild(body);
        }
        return root;
    }

    /// <summary>The 6 corners of a wedge centred on its bounding box, rising towards local -Z.</summary>
    private static Vector3[] WedgePoints(float width, float height, float length)
    {
        float w = width * 0.5f, h = height * 0.5f, l = length * 0.5f;
        return
        [
            new(-w, -h, l), new(w, -h, l),      // low front edge (on the ground, +Z side)
            new(-w, -h, -l), new(w, -h, -l),    // back bottom edge
            new(-w, h, -l), new(w, h, -l),      // high back edge
        ];
    }

    private static ArrayMesh WedgeMesh(Vector3[] p)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetSmoothGroup(uint.MaxValue); // flat shading: a wedge has sharp edges
        void Tri(int a, int b, int c) { st.AddVertex(p[a]); st.AddVertex(p[b]); st.AddVertex(p[c]); }
        Tri(0, 4, 1); Tri(1, 4, 5);   // sloped top
        Tri(2, 3, 4); Tri(3, 5, 4);   // back face
        Tri(0, 1, 2); Tri(1, 3, 2);   // bottom
        Tri(0, 2, 4);                 // left side
        Tri(1, 5, 3);                 // right side
        st.GenerateNormals();
        return st.Commit();
    }
}
