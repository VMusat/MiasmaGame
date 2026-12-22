using System.Collections.Generic;
using System.Threading.Tasks;
using GdUnit4;
using Godot;
using MiasmaGame.Abilities;
using MiasmaGame.Characters;
using MiasmaGame.Miasma;
using MiasmaGame.Simulation;
using MiasmaGame.Simulation.Bodies;
using MiasmaGame.Tests.Mobility;

namespace MiasmaGame.Tests.AbilityTests;

/// <summary>Concentration (hold F), strokes and Cut in the forest scene.</summary>
[TestSuite]
public class ConcentrationTests
{
    private const string Forest = "res://scenes/world/Forest.tscn";

    private static List<Vector2> Line(Vector2 from, Vector2 to, int points = 20, float wobble = 0f)
    {
        var list = new List<Vector2>();
        Vector2 normal = (to - from).Orthogonal().Normalized();
        for (int i = 0; i <= points; i++)
        {
            float t = i / (float)points;
            list.Add(from.Lerp(to, t) + normal * (wobble * Mathf.Sin(t * Mathf.Pi)));
        }
        return list;
    }

    /// <summary>Valentin, 2026-12-22: a good stroke with no miasma under it costs; one that is no ability does not; both make one wait.</summary>
    [TestCase(false, StrokeFate.Empty), TestCase(true, StrokeFate.Broken), RequireGodotRuntime]
    public async Task TheTwoWaysToFail_LookDifferent_AndOnlyTheEmptyCutCosts(bool scribble, StrokeFate fate)
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(5);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        var power = runner.Scene().GetNode<AspectPower>("AspectPower");
        power.RefillPerSecond = 0f;
        try
        {
            runner.Scene().GetNode<MiasmaSystem>("Miasma").Simulation!.Clear();
            Vector2 size = runner.Scene().GetViewport().GetVisibleRect().Size;
            concentration.Cursor = size * 0.5f;
            Check.True(concentration.Begin(), "could not start concentrating");
            var from = new Vector2(size.X * 0.3f, size.Y * 0.75f);
            List<Vector2> points = Line(from, new Vector2(size.X * 0.7f, size.Y * 0.75f), wobble: scribble ? size.X * 0.25f : 0f);
            concentration.StartStroke(points[0]);
            foreach (Vector2 point in points) concentration.DrawTo(point);
            await runner.SimulateFrames(4);
            Check.Equal(!scribble, concentration.Footprint.Visible);
            float before = power.Current;
            concentration.FinishStroke();
            Check.Equal(fate, concentration.Trail.Fate);
            Check.Equal(scribble ? "break" : "empty", concentration.Voice.Last);
            Check.Equal(scribble ? BodyGesture.Flinch : BodyGesture.Slash, runner.Scene().GetNode<BodyRig>("Player/Visual/Rig").Striking);
            Check.True(!concentration.Footprint.Visible, "the footprint stayed after the stroke");
            if (scribble) CheckExtra.Near(before, power.Current, 0.01f, "aspect power after a broken stroke");
            else CheckExtra.Below(before - 4f, power.Current, "aspect power after a Cut with nothing there");
            CheckExtra.Above(1f, (float)concentration.CooldownLeft, "rest left (s)");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task HoldingF_SlowsTime_AndReleasingRestoresIt()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(2);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        try
        {
            runner.SimulateKeyPress(Key.F);
            await runner.SimulateFrames(2);
            Check.True(concentration.Active, "F did not start concentrating");
            CheckExtra.Near(concentration.SlowTimeScale, (float)Engine.TimeScale, 1e-4f, "game speed while concentrating");

            runner.SimulateKeyRelease(Key.F);
            await runner.SimulateFrames(2);
            Check.True(!concentration.Active, "releasing F did not stop concentrating");
            CheckExtra.Near(1f, (float)Engine.TimeScale, 1e-4f, "game speed after concentrating");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task AStraightStroke_CutsTheMiasmaOnTheGroundUnderIt()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(5);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        var miasma = runner.Scene().GetNode<MiasmaSystem>("Miasma");
        try
        {
            concentration.Begin();
            Vector2 size = runner.Scene().GetViewport().GetVisibleRect().Size;
            // A horizontal stroke across the lower half of the screen: on the ground in front of the camera.
            var from = new Vector2(size.X * 0.3f, size.Y * 0.75f);
            var to = new Vector2(size.X * 0.7f, size.Y * 0.75f);
            Check.Equal(StrokeKind.Line, concentration.ApplyStroke(Line(from, to)));
            Check.Equal(1, miasma.ActiveCuts);

            var (a, b) = concentration.LastCut;
            float length = new Vector2(b.X - a.X, b.Z - a.Z).Length();
            CheckExtra.Above(1f, length, "length of the cut on the ground (m)");
            CheckExtra.Below(concentration.MaxCutLength + 0.01f, length, "length of the cut on the ground (m)");

            concentration.End();
            await runner.SimulateFrames(10);
            // The cut blows the miasma away from the line: wind beside its middle, pointing away from it.
            var sim = miasma.Simulation!;
            Vector3 middle = (a + b) * 0.5f;
            Vector3 side = new Vector3(-(b.Z - a.Z), 0f, b.X - a.X).Normalized();
            Vector3 probe = middle + side * 1.2f;
            int cell = sim.Grid.Index((int)probe.X, (int)probe.Z);
            var wind = new Vector3(sim.WindX[cell], 0f, sim.WindZ[cell]);
            CheckExtra.Above(1f, wind.Length(), "wind beside the cut line (m/s)");
            CheckExtra.Above(0f, wind.Dot(side), "the wind beside the line points away from it");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task OneStroke_EndsTheConcentration_CostsAspectPower_AndNeedsARest()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(5);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        var power = runner.Scene().GetNode<AspectPower>("AspectPower");
        try
        {
            float before = power.Current;
            Check.True(concentration.Begin(), "could not start concentrating");
            Vector2 size = runner.Scene().GetViewport().GetVisibleRect().Size;
            concentration.ApplyStroke(Line(new Vector2(size.X * 0.3f, size.Y * 0.75f), new Vector2(size.X * 0.7f, size.Y * 0.75f)));
            Check.True(!concentration.Active, "the stroke did not end the concentration");
            var (cutFrom, cutTo) = concentration.LastCut;
            float cost = concentration.CutCost(new Vector2(cutTo.X - cutFrom.X, cutTo.Z - cutFrom.Z).Length());
            CheckExtra.Near(before - cost, power.Current, 0.5f, "aspect power after a Cut (holding costs a little too)");
            CheckExtra.Near(1f, (float)Engine.TimeScale, 1e-4f, "game speed after the stroke");
            CheckExtra.Above(0f, (float)concentration.CooldownLeft, "rest left after concentrating (s)");
            Check.True(!concentration.Begin(), "concentrated again without resting");
            Check.True(concentration.Failing, "a failed concentration did not flash");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task WithoutAspectPower_ItCannotConcentrate()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(2);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        var power = runner.Scene().GetNode<AspectPower>("AspectPower");
        try
        {
            power.TrySpend(power.Current);
            Check.True(!concentration.Begin(), "concentrated with no aspect power");
            Check.True(concentration.Failing, "a failed concentration did not flash");
            Check.True(!concentration.Active, "active with no aspect power");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task HoldingTheConcentration_CostsAspectPower_AndBreaksWhenItRunsOut()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(2);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        var power = runner.Scene().GetNode<AspectPower>("AspectPower");
        power.RefillPerSecond = 0f; // the player starts in the clearing, where it would refill
        try
        {
            power.TrySpend(power.Current - 2f);
            Check.True(concentration.Begin(), "could not start concentrating with 2 points");
            // 2 points at 4 per real second: it breaks after ~0.5 s (~30 frames); the flash lasts ~0.45 s more.
            bool flashed = false;
            for (int frame = 0; frame < 60 && !flashed; frame++)
            {
                await runner.SimulateFrames(1);
                flashed = !concentration.Active && concentration.Failing;
            }
            Check.True(!concentration.Active, "the concentration did not break when the power ran out");
            Check.True(flashed, "breaking did not flash red");
            CheckExtra.Below(0.1f, power.Current, "aspect power left");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task AStrokeTowardsTheSky_StillCutsFarAlongIt()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(5);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        try
        {
            concentration.Begin();
            Vector2 size = runner.Scene().GetViewport().GetVisibleRect().Size;
            // From the ground near the bottom of the screen up into the sky.
            var stroke = Line(new Vector2(size.X * 0.5f, size.Y * 0.9f), new Vector2(size.X * 0.55f, size.Y * 0.05f));
            Check.Equal(StrokeKind.Line, concentration.ApplyStroke(stroke));
            var (a, b) = concentration.LastCut;
            CheckExtra.Above(5f, new Vector2(b.X - a.X, b.Z - a.Z).Length(), "length of a cut aimed at the horizon (m)");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task AScribble_DoesNothing()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(5);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        var miasma = runner.Scene().GetNode<MiasmaSystem>("Miasma");
        try
        {
            concentration.Begin();
            Check.Equal(StrokeKind.None, concentration.ApplyStroke(Line(new Vector2(300f, 400f), new Vector2(700f, 400f), wobble: 200f)));
            Check.Equal(0, miasma.ActiveCuts);
            Check.True(!concentration.Active, "a scribble did not end the concentration");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task HoldingWithoutDrawing_ShowsTheMiasmaToCome_FurtherAndFurther_AndDrawingPutsItAway()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(30);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        try
        {
            Vector2 size = runner.Scene().GetViewport().GetVisibleRect().Size;
            concentration.Cursor = size * 0.5f;
            Check.True(concentration.Begin(), "could not start concentrating");
            await runner.SimulateFrames(30);
            Check.Equal(0f, concentration.Ahead.Seconds);
            await runner.SimulateFrames(120);
            float soon = concentration.Ahead.Seconds;
            CheckExtra.Above(concentration.ReadNear - 0.01f, soon, "seconds ahead after holding 2.5 s");
            CheckExtra.Above(0.5f, concentration.Ahead.Strength, "how visible the miasma to come is");
            CheckExtra.Above(runner.Scene().GetNode<MiasmaSystem>("Miasma").Simulation!.StepCount, (float)concentration.Ahead.ShownStep, "step shown");
            await runner.SimulateFrames(60);
            CheckExtra.Above(soon, concentration.Ahead.Seconds, "seconds ahead a second later");
            concentration.StartStroke(size * 0.5f);
            await runner.SimulateFrames(30);
            CheckExtra.Near(0f, concentration.Ahead.Strength, 0.01f, "how visible it is while drawing");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task HangingByTheHands_OneCanRead_ButNotCut()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(2);
        var forest = (MiasmaGame.WorldView.Forest)runner.Scene();
        var concentration = forest.GetNode<Concentration>("Concentration");
        MobilityCharacter player = forest.Player;
        player.ReadDeviceInput = false;
        var ledge = forest.World.Obstacle("ledge_2.2");
        float z = ledge.Center.Z + ledge.Size.Z * 0.5f + 1.2f;
        player.Teleport(new Vector3(ledge.Center.X, forest.World.Terrain.SampleHeight(ledge.Center.X, z) + 0.02f, z));
        try
        {
            for (int k = 0; k < 200 && player.State != MobilityState.Hanging; k++)
            {
                player.Command = new CharacterCommand { Move = Vector3.Forward, JumpPressed = k is > 20 and < 24 };
                await runner.SimulateFrames(1);
            }
            Check.Equal(MobilityState.Hanging, player.State);
            player.Command = default;
            Vector2 size = forest.GetViewport().GetVisibleRect().Size;
            concentration.Cursor = size * 0.5f;
            Check.True(concentration.Begin(), "could not concentrate while hanging");
            await runner.SimulateFrames(100); // past ReadAfter (1.2 s)
            Check.Equal(MobilityState.Hanging, player.State);
            Check.True(concentration.Active, "hanging broke the concentration");
            Check.True(concentration.Ahead.Visible, "the future is not shown");
            concentration.StartStroke(size * new Vector2(0.5f, 0.3f));
            concentration.DrawTo(size * new Vector2(0.5f, 0.7f));
            concentration.FinishStroke();
            Check.True(concentration.Active, "a stroke was accepted while hanging");
        }
        finally
        {
            concentration.End();
            Engine.TimeScale = 1.0;
        }
    }

    [TestCase, RequireGodotRuntime]
    public async Task ConcentratingOneWalksSlowly_AndRunningBreaksIt()
    {
        using var runner = ISceneRunner.Load(Forest, true);
        await runner.SimulateFrames(30);
        var concentration = runner.Scene().GetNode<Concentration>("Concentration");
        var player = runner.Scene().GetNode<MobilityCharacter>("Player");
        player.ReadDeviceInput = false;
        try
        {
            concentration.Cursor = runner.Scene().GetViewport().GetVisibleRect().Size * 0.5f;
            Check.True(concentration.Begin(), "could not start concentrating");
            player.Command.Move = Vector3.Forward;
            await runner.SimulateFrames(120);
            Check.True(concentration.Active, "walking broke the concentration");
            float speed = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
            CheckExtra.Above(0.5f, speed, "walking speed while concentrating (m/s)");
            CheckExtra.Below(player.AbsorbedSpeed + 0.2f, speed, "walking speed while concentrating (m/s)");
            player.Command.Sprint = true;
            await runner.SimulateFrames(3);
            Check.True(!concentration.Active && concentration.Failing, "running did not break the concentration");
            Check.True(!player.Command.Absorbed, "still walking slowly afterwards");
        }
        finally
        {
            Engine.TimeScale = 1.0;
        }
    }
}
