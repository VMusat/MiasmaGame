using MiasmaGame.World;

namespace MiasmaModels;

/// <summary>Top-down picture of a model as a binary PPM (one pixel per cell; Python scales and tiles them).</summary>
public static class Image
{
    public static void Write(string path, Model m, WorldLayout layout)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var g = m.Grid;
        int n = m.N;
        float hMin = float.MaxValue, hMax = float.MinValue;
        foreach (float v in g.H) { hMin = Math.Min(hMin, v); hMax = Math.Max(hMax, v); }

        using var fs = File.Create(path);
        var header = System.Text.Encoding.ASCII.GetBytes($"P6\n{n} {n}\n255\n");
        fs.Write(header);
        var px = new byte[n * n * 3];
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                int i = z * n + x;
                // Ground: brightness by height plus a simple hillshade (light from the north-west).
                float hx = g.H[Math.Min(n - 1, x + 1) + z * n] - g.H[Math.Max(0, x - 1) + z * n];
                float hz = g.H[x + Math.Min(n - 1, z + 1) * n] - g.H[x + Math.Max(0, z - 1) * n];
                float shade = Math.Clamp(0.75f - 0.35f * (hx + hz), 0.3f, 1.1f);
                float baseV = (40f + 100f * (g.H[i] - hMin) / Math.Max(1e-3f, hMax - hMin)) * shade;
                float r = baseV, gr = baseV, b = baseV;
                // Forest tints the ground dark green; trunk cores are darker.
                float f = g.Forest[i];
                r *= 1f - 0.45f * f; b *= 1f - 0.45f * f; gr *= 1f - 0.15f * f;
                if (g.K[i] < 0.1f) { r *= 0.5f; gr *= 0.5f; b *= 0.5f; }
                // Clearing edge (determination 0.5) in yellow.
                if (g.D[i] is > 0.4f and < 0.6f) { r = 200; gr = 180; b = 60; }

                // Miasma: pale grey-blue (bruma) to white (niebla) to violet (corazón).
                float h = m.Density[i];
                if (h > 0.01f)
                {
                    float a = MathF.Pow(Math.Clamp(h / 1.2f, 0f, 1f), 0.6f);
                    float t = Math.Clamp((h - 1f) / 2f, 0f, 1f);
                    float fr = 205f + 20f * t, fg = 215f - 110f * t, fb = 235f + 20f * t;
                    r += (fr - r) * a; gr += (fg - gr) * a; b += (fb - b) * a;
                }
                if (h < -1e-6f || float.IsNaN(h)) { r = 255; gr = 0; b = 0; } // negative: red
                px[i * 3] = (byte)Math.Clamp(r, 0f, 255f);
                px[i * 3 + 1] = (byte)Math.Clamp(gr, 0f, 255f);
                px[i * 3 + 2] = (byte)Math.Clamp(b, 0f, 255f);
            }
        }
        fs.Write(px);
    }
}
