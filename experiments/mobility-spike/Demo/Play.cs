using Godot;
using MiasmaGame.Characters;
using MobilitySpike.Course;

namespace MobilitySpike.Demo;

/// <summary>The whole obstacle course with a keyboard-and-mouse character (WASD, Space), to feel the movement.</summary>
public partial class Play : Node3D
{
    public override void _Ready()
    {
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.62f, 0.72f, 0.82f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.6f, 0.6f, 0.65f),
                AmbientLightEnergy = 0.6f,
            },
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-55f, 35f, 0f), ShadowEnabled = true });

        var course = new TestCourse { Name = "Course" };
        course.Build((Lane[])System.Enum.GetValues(typeof(Lane)));
        AddChild(course);

        var character = ResourceLoader.Load<PackedScene>("res://Character/Character.tscn").Instantiate<MobilityCharacter>();
        character.ReadDeviceInput = true;
        AddChild(character);
        character.Teleport(new Vector3(course.LaneX(Lane.Step40), 0f, 0f));

        var camera = new FollowCamera { Name = "FollowCamera", Target = character.SmoothedVisual ?? character };
        AddChild(camera);
        character.MovementReference = camera;

        var help = new Label { Text = "WASD move, Space jump, mouse look, Esc frees mouse", Position = new Vector2(16, 12) };
        var ui = new CanvasLayer();
        ui.AddChild(help);
        AddChild(ui);
    }
}
