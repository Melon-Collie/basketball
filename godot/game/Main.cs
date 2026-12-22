using Basketball.View;
using Godot;

namespace Basketball;

public partial class Main : Node3D
{
    public override void _Ready()
    {
        AddChild(new CourtView());
        AddChild(new HoopView());
        AddChild(new HoopView { FarEnd = true });
        AddChild(new DirectionalLight3D { Rotation = new Vector3(Mathf.DegToRad(-55), Mathf.DegToRad(25), 0), ShadowEnabled = true, LightEnergy = 1.1f });
        var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("10161D"), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("DDE6F0"), AmbientLightEnergy = 0.6f };
        AddChild(new WorldEnvironment { Environment = env });
        var cam = new Camera3D { Fov = 45 };
        AddChild(cam);
        cam.Position = Units.World(25, 60, 38);
        cam.LookAt(Units.World(25, 18, 2), Vector3.Up);
        if (OS.GetCmdlineUserArgs().Contains("--shot")) Shot();
    }

    /// <summary>Saves a picture of the first frames and quits: for looking at the scene from a script.</summary>
    async void Shot()
    {
        for (var i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetViewport().GetTexture().GetImage().SavePng("user://shot.png");
        GD.Print("saved ", ProjectSettings.GlobalizePath("user://shot.png"));
        GetTree().Quit();
    }
}
