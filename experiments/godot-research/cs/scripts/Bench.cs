using System.Diagnostics;
using Godot;

namespace ResearchCs;

public partial class Bench : Node3D
{
    [Export] public TuningResource? Tuning { get; set; }
    [Export] public Node3D? Target { get; set; }              // stored as node_paths in .tscn
    [Export] public int GridSize { get; set; } = 256;

    private static readonly StringName ActionForward = "move_forward";

    public override void _Ready()
    {
        GD.Print($"RESULT exports tuning={(Tuning is null ? "null" : $"{Tuning.MoveSpeed}/{Tuning.Gravity}/{Tuning.Label}")} target={Target?.Name}");

        // Grid debug texture: 256x256 R8 image -> ImageTexture.Update
        int n = GridSize;
        var bytes = new byte[n * n];
        var img = Image.CreateFromData(n, n, false, Image.Format.R8, bytes);
        var tex = ImageTexture.CreateFromImage(img);
        var sw = Stopwatch.StartNew();
        const int reps = 200;
        for (int r = 0; r < reps; r++)
        {
            for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i + r);
            img.SetData(n, n, false, Image.Format.R8, bytes);   // copies bytes into the Image (marshalling copy)
            tex.Update(img);
        }
        sw.Stop();
        GD.Print($"RESULT 2D {n}x{n} R8 fill+SetData+Update: {sw.Elapsed.TotalMilliseconds / reps:F3} ms/frame");

        // 3D texture 64x64x16
        foreach (var (W, H, D) in new[] { (64, 64, 16), (128, 128, 32), (256, 256, 32) }) {
        var slices = new Godot.Collections.Array<Image>();
        var slBytes = new byte[D][];
        for (int z = 0; z < D; z++) { slBytes[z] = new byte[W * H]; slices.Add(Image.CreateFromData(W, H, false, Image.Format.R8, slBytes[z])); }
        var t3 = new ImageTexture3D();
        var err = t3.Create(Image.Format.R8, W, H, D, false, slices);
        GD.Print($"RESULT 3D create err={err}");
        sw.Restart();
        for (int r = 0; r < reps; r++)
        {
            for (int z = 0; z < D; z++)
            {
                for (int i = 0; i < slBytes[z].Length; i++) slBytes[z][i] = (byte)(i + r + z);
                slices[z].SetData(W, H, false, Image.Format.R8, slBytes[z]);
            }
            t3.Update(slices);
        }
        sw.Stop();
        GD.Print($"RESULT 3D {W}x{H}x{D} R8 fill+SetData+Update: {sw.Elapsed.TotalMilliseconds / reps:F3} ms/update");

        // Direct RenderingServer path
        sw.Restart();
        for (int r = 0; r < reps; r++) RenderingServer.Texture3DUpdate(t3.GetRid(), slices);
        sw.Stop();
        GD.Print($"RESULT RS.Texture3DUpdate only {W}x{H}x{D}: {sw.Elapsed.TotalMilliseconds / reps:F3} ms");
        }

        // Terrain from heights
        sw.Restart();
        int hn = 129; var heights = new float[hn * hn];
        for (int z = 0; z < hn; z++) for (int x = 0; x < hn; x++) heights[z * hn + x] = Mathf.Sin(x * 0.1f) * Mathf.Cos(z * 0.1f) * 2f;
        var shape = new HeightMapShape3D { MapWidth = hn, MapDepth = hn, MapData = heights };
        var mesh = BuildTerrain(heights, hn);
        sw.Stop();
        GD.Print($"RESULT terrain {hn}x{hn} mesh+shape: {sw.Elapsed.TotalMilliseconds:F1} ms, surfaces={mesh.GetSurfaceCount()}, verts={((Godot.Collections.Array)mesh.SurfaceGetArrays(0))[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length}");
        sw.Restart();
        int hn2 = 513; var h2 = new float[hn2 * hn2];
        var mesh2 = BuildTerrain(h2, hn2);
        sw.Stop();
        GD.Print($"RESULT terrain {hn2}x{hn2} SurfaceTool mesh: {sw.Elapsed.TotalMilliseconds:F1} ms");

        GD.Print($"RESULT physics tick={Engine.PhysicsTicksPerSecond} Action exists={InputMap.HasAction(ActionForward)}");
        GetTree().Quit();
    }

    // Shared-vertex grid mesh via SurfaceTool (indexed)
    private static ArrayMesh BuildTerrain(float[] h, int n)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                st.SetUV(new Vector2((float)x / (n - 1), (float)z / (n - 1)));
                st.AddVertex(new Vector3(x - (n - 1) / 2f, h[z * n + x], z - (n - 1) / 2f));
            }
        for (int z = 0; z < n - 1; z++)
            for (int x = 0; x < n - 1; x++)
            {
                int i = z * n + x;
                st.AddIndex(i); st.AddIndex(i + 1); st.AddIndex(i + n);
                st.AddIndex(i + 1); st.AddIndex(i + n + 1); st.AddIndex(i + n);
            }
        st.GenerateNormals();
        return st.Commit();
    }
}
