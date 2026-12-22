using System;
using Godot;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.Companions;

/// <summary>
/// The watchful ones warn when the miasma is coming (not when the player walks up to it): once a second it compares the
/// thickness around the player with that of a second before, up to as far as the most watchful one sees.
/// </summary>
public sealed class CompanionLookout
{
    private const float Every = 1f, Silence = 12f, Grown = 0.12f, Thick = 0.3f;

    private float[] _before = [];
    private bool _ready;
    private float _next, _silent;

    /// <summary>Somebody warns now: who, and where from (world, from the player).</summary>
    public bool Watch(CompanionGroup group, float dt, out CompanionBrain who, out NVector2 from)
    {
        who = null!;
        from = default;
        _silent -= dt;
        _next -= dt;
        if (_next > 0f) return false;
        _next = Every;
        float[] now = group.Thickness;
        if (_before.Length != now.Length)
        {
            _before = new float[now.Length];
            _ready = false;
        }
        bool warns = _ready && _silent <= 0f && Sees(group, now, out who, out from);
        if (warns) _silent = Silence;
        Array.Copy(now, _before, now.Length);
        _ready = true;
        return warns;
    }

    private bool Sees(CompanionGroup group, float[] now, out CompanionBrain who, out NVector2 from)
    {
        who = null!;
        from = default;
        float best = 0.5f;
        foreach (CompanionBrain m in group.Members)
        {
            if (!m.Active || m.Gone || m.Stats.Awareness < best) continue;
            best = m.Stats.Awareness;
            who = m;
        }
        NVector2 at = group.LeaderPosition;
        if (who is null || group.ThicknessAt(at) > 0.1f) return false; // in it already: no news
        int n = group.Finder!.Map.Cells, cx = (int)at.X, cz = (int)at.Y;
        float reach = 3f + 6f * best, nearest = reach * reach;
        int r = (int)reach;
        for (int z = Math.Max(0, cz - r); z <= Math.Min(n - 1, cz + r); z++)
        {
            for (int x = Math.Max(0, cx - r); x <= Math.Min(n - 1, cx + r); x++)
            {
                int i = z * n + x;
                if (now[i] < Thick || now[i] - _before[i] < Grown) continue;
                var way = new NVector2(x + 0.5f - at.X, z + 0.5f - at.Y);
                if (way.LengthSquared() >= nearest) continue;
                nearest = way.LengthSquared();
                from = way;
            }
        }
        return from != default;
    }
}
