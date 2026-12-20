using System.Diagnostics;
using Godot;

namespace ResearchCs;

public partial class Terrain : Node3D
{
    public override void _Ready()
    {
        foreach (int n in new[] { 129, 257, 513, 129, 257, 513 })
        {
            var h = new float[n * n];
            for (int z = 0; z < n; z++) for (int x = 0; x < n; x++) h[z * n + x] = Mathf.Sin(x * 0.05f) * Mathf.Cos(z * 0.05f) * 3f;
            var sw = Stopwatch.StartNew();
            var mesh = BuildDirect(h, n, 1f);
            double tMesh = sw.Elapsed.TotalMilliseconds; sw.Restart();
            var shape = new HeightMapShape3D { MapWidth = n, MapDepth = n, MapData = h };
            double tShape = sw.Elapsed.TotalMilliseconds;
            GD.Print($"RESULT terrain {n}x{n}: ArrayMesh direct {tMesh:F1} ms, HeightMapShape3D {tShape:F1} ms, verts {n * n}, tris {(n - 1) * (n - 1) * 2}");
        }
        GetTree().Quit();
    }

    // Indexed grid, normals from central differences, no SurfaceTool.
    private static ArrayMesh BuildDirect(float[] h, int n, float cell)
    {
        var verts = new Vector3[n * n]; var norms = new Vector3[n * n]; var uvs = new Vector2[n * n];
        float off = (n - 1) * cell * 0.5f;
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                verts[i] = new Vector3(x * cell - off, h[i], z * cell - off);
                float hl = h[z * n + System.Math.Max(x - 1, 0)], hr = h[z * n + System.Math.Min(x + 1, n - 1)];
                float hd = h[System.Math.Max(z - 1, 0) * n + x], hu = h[System.Math.Min(z + 1, n - 1) * n + x];
                norms[i] = new Vector3(hl - hr, 2f * cell, hd - hu).Normalized();
                uvs[i] = new Vector2((float)x / (n - 1), (float)z / (n - 1));
            }
        var idx = new int[(n - 1) * (n - 1) * 6]; int k = 0;
        for (int z = 0; z < n - 1; z++)
            for (int x = 0; x < n - 1; x++)
            {
                int i = z * n + x;
                idx[k++] = i; idx[k++] = i + 1; idx[k++] = i + n;       // clockwise = front face in Godot
                idx[k++] = i + 1; idx[k++] = i + n + 1; idx[k++] = i + n;
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts; arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs; arrays[(int)Mesh.ArrayType.Index] = idx;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
