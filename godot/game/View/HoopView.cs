using Godot;

namespace Basketball.View;

/// <summary>
/// One basket: the glass, the rim, a net and what holds them up. It is drawn for the near end, with the rim 5.25 ft in
/// from the baseline, and turned round for the far end.
/// </summary>
public partial class HoopView : Node3D
{
    // the measurements the sim's physics uses, in feet
    const double RimX = 25, RimY = 5.25, RimZ = 10, RimR = 0.75, Tube = 0.026;
    const double BoardY = 4, BoardX0 = 22, BoardX1 = 28, BoardZ0 = 9.5, BoardZ1 = 13, BoardThick = 0.12;

    /// <summary>True for the basket at the far end of the floor.</summary>
    public bool FarEnd;

    public override void _Ready()
    {
        if (FarEnd)
        {   // turned half way round about the middle of the court
            Position = Units.World(CourtView.Width, CourtView.Length);
            Rotation = new Vector3(0, Mathf.Pi, 0);
        }
        var glass = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = new Vector3(Units.M(BoardX1 - BoardX0), Units.M(BoardZ1 - BoardZ0), Units.M(BoardThick)) },
            Position = Units.World(RimX, BoardY - BoardThick / 2, (BoardZ0 + BoardZ1) / 2),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.91f, 0.95f, 0.98f, 0.35f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = 0.1f },
        };
        AddChild(glass);
        var orange = new StandardMaterial3D { AlbedoColor = new Color("E2531E"), Roughness = 0.5f };
        AddChild(new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = Units.M(RimR - Tube), OuterRadius = Units.M(RimR + Tube * 3), Rings = 48, RingSegments = 8 },
            Position = Units.World(RimX, RimY, RimZ), MaterialOverride = orange,
        });
        AddChild(new MeshInstance3D
        {   // the neck from the rim back to the glass
            Mesh = new BoxMesh { Size = new Vector3(Units.M(0.15), Units.M(0.08), Units.M(RimY - BoardY - RimR)) },
            Position = Units.World(RimX, (BoardY + RimY - RimR) / 2, RimZ), MaterialOverride = orange,
        });
        AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = Units.M(RimR), BottomRadius = Units.M(0.45), Height = Units.M(1.5), RadialSegments = 16, Rings = 3, CapTop = false, CapBottom = false },
            Position = Units.World(RimX, RimY, RimZ - 0.75),
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(1, 1, 1, 0.45f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        });
        var steel = new StandardMaterial3D { AlbedoColor = new Color("59636E"), Roughness = 0.7f };
        AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = Units.M(0.3), BottomRadius = Units.M(0.3), Height = Units.M(12) },
            Position = Units.World(RimX, -4, 6), MaterialOverride = steel,
        });
        AddChild(new MeshInstance3D
        {   // the arm from the post to the back of the glass
            Mesh = new BoxMesh { Size = new Vector3(Units.M(0.3), Units.M(0.3), Units.M(4 + BoardY - BoardThick)) },
            Position = Units.World(RimX, (BoardY - BoardThick - 4) / 2, 11.5), MaterialOverride = steel,
        });
    }
}
