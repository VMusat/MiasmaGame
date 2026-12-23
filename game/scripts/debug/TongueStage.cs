using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.WorldView;
using NVector2 = System.Numerics.Vector2;

namespace MiasmaGame.DebugTools;

/// <summary>
/// For captures of the tongues that go for people (MIASMA_LEVEL), not used in play: puts the player by an edge, seen from
/// the side. The first time they stay and are reached; the second they leave when it warns.
/// </summary>
public partial class TongueStage : Camera3D
{
    private Forest _forest = null!;
    private MiasmaSystem _miasma = null!;
    private double _time, _since = 99.0;
    private int _turn, _lunges;
    private NVector2 _by, _way;

    public override void _Ready()
    {
        _forest = GetParent().GetNode<Forest>("Forest");
        _miasma = _forest.Miasma;
        _forest.Player.ReadDeviceInput = false;
        _miasma.Tongues.Eagerness = 1f;
        Fov = 62f;
        foreach (string path in new[] { "CompanionHud", "DebugHud", "LevelRun", "StaminaBar", "AspectPower", "DissolutionOverlay" }) _forest.GetNode<CanvasLayer>(path).Visible = false;
        _miasma.TongueStarted += t =>
        {
            if (t.Prey == 0) _since = 0.0;
            GD.Print($"PLAY tongue for {t.Prey} at {_time:0.0} s");
        };
    }

    public override void _PhysicsProcess(double delta)
    {
        _time += delta;
        _since += delta;
        MiasmaSimulation sim = _miasma.Simulation!;
        if (_turn == 0 && _time > 1.0 || _turn == 1 && _since is > 8.0 and < 90.0) Settle(sim);
        if (_miasma.Tongues.Lunges > _lunges)
        {
            _lunges = _miasma.Tongues.Lunges;
            GD.Print($"PLAY lunge at {_time:0.0} s, player at {sim.DensityAt(new NVector2(_forest.Player.GlobalPosition.X, _forest.Player.GlobalPosition.Z)):0.00} m");
        }
        bool leaves = _turn == 2 && _since is > 0.6 and < 3.0;
        _forest.Player.Command = leaves ? new Characters.CharacterCommand { Move = new Vector3(_way.X, 0f, _way.Y), Sprint = true } : default;
    }

    /// <summary>A still edge with clear ground behind: 2 m from it.</summary>
    private void Settle(MiasmaSimulation sim)
    {
        MiasmaGrid grid = sim.Grid;
        var found = new List<(float Moving, NVector2 By, NVector2 Way)>();
        for (int z = 8; z < grid.Size - 8; z++)
        {
            for (int x = 8; x < grid.Size - 8; x++)
            {
                if (sim.Density[grid.Index(x, z)] is < 0.8f or > 2.5f) continue;
                var at = new NVector2(x + 0.5f, z + 0.5f);
                for (int k = 0; k < 16; k++)
                {
                    var way = new NVector2(Mathf.Cos(k * Mathf.Tau / 16f), Mathf.Sin(k * Mathf.Tau / 16f));
                    if (sim.DensityAt(at - way * 2f) < 1f) continue;
                    bool clear = true;
                    for (float d = 2f; d <= 9f && clear; d += 1f)
                    {
                        NVector2 p = at + way * d;
                        int i = grid.Index((int)p.X, (int)p.Y);
                        clear = sim.Density[i] < 0.08f && grid.Determination[i] < 0.05f && grid.MobilityEast[i] > 0.6f && Mathf.Abs(grid.Ground[i] - grid.Ground[grid.Index(x, z)]) < 0.8f;
                    }
                    float moving = sim.VelocityAt(at).Length();
                    if (clear) found.Add((moving, at + way * 2.3f, way));
                }
            }
        }
        PhysicsDirectSpaceState3D space = _forest.GetWorld3D().DirectSpaceState;
        foreach ((float moving, NVector2 by, NVector2 way) in found.OrderBy(f => f.Moving).Take(400))
        {
            float ground = _forest.World.Terrain.SampleHeight(by.X, by.Y);
            foreach (float turn in (ReadOnlySpan<float>)[1f, -1f])
            {
                NVector2 side = new NVector2(-way.Y, way.X) * turn, eye = by + side * 8f + way * 3.5f;
                var from = new Vector3(eye.X, Mathf.Max(ground, _forest.World.Terrain.SampleHeight(eye.X, eye.Y)) + 3f, eye.Y);
                // Seen whole: them, and the ground the tongue will cross.
                bool open = true;
                foreach (float d in (ReadOnlySpan<float>)[-2f, 0f, 2f])
                {
                    var to = new Vector3(by.X + way.X * d, ground + 1f, by.Y + way.Y * d);
                    open &= space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to)).Count == 0;
                }
                if (!open) continue;
                _turn++;
                (_by, _way) = (by, way);
                _forest.Player.Teleport(new Vector3(by.X, ground + 0.05f, by.Y));
                Current = true;
                LookAtFromPosition(from, new Vector3(by.X, ground + 0.7f, by.Y));
                GD.Print($"PLAY by {_by}, edge moving at {moving:0.00}");
                return;
            }
        }
    }
}
