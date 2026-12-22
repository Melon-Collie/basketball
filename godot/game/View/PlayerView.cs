using Godot;

namespace Basketball.View;

/// <summary>
/// A player as plain shapes: a body to the shoulders, a head, and two arms that go from the shoulders to wherever the
/// hands are. Nothing is animated by hand. Each frame it is told where the body and hands are, in feet, and it draws that.
/// </summary>
public partial class PlayerView : Node3D
{
    readonly MeshInstance3D _torso = new(), _head = new();
    readonly MeshInstance3D[] _arms = { new(), new() }, _hands = { new(), new() };
    readonly StandardMaterial3D _kit = new() { Roughness = 0.8f }, _skin = new() { AlbedoColor = new Color("B98A66"), Roughness = 0.8f };
    float _facing;
    bool _placed;

    public Color Kit { set => _kit.AlbedoColor = value; }

    public override void _Ready()
    {
        _torso.Mesh = new CapsuleMesh { Radius = Units.M(0.5), Height = Units.M(2) };
        _torso.MaterialOverride = _kit;
        _head.Mesh = new SphereMesh { Radius = Units.M(0.4), Height = Units.M(0.8) };
        _head.MaterialOverride = _skin;
        AddChild(_torso); AddChild(_head);
        for (var i = 0; i < 2; i++)
        {
            _arms[i].Mesh = new CylinderMesh { TopRadius = Units.M(0.11), BottomRadius = Units.M(0.13), Height = 1 };
            _arms[i].MaterialOverride = _kit; _arms[i].TopLevel = true;
            _hands[i].Mesh = new SphereMesh { Radius = Units.M(0.2), Height = Units.M(0.4) };
            _hands[i].MaterialOverride = _skin; _hands[i].TopLevel = true;
            AddChild(_arms[i]); AddChild(_hands[i]);
        }
    }

    /// <summary>
    /// Where the body is and what it is doing, in feet. facing: the way the chest points, radians on the floor.
    /// lift: how far the feet are off it. height: the body's own. hands: where each is, left then right; null for
    /// hanging at the sides.
    /// </summary>
    public void Pose(double x, double y, double lift, double facing, double height, double wide, (double x, double y, double z)? left, (double x, double y, double z)? right, float dt)
    {
        // the drawn facing is eased, so it never snaps
        float want = (float)facing;
        _facing = _placed ? Mathf.LerpAngle(_facing, want, 1 - Mathf.Exp(-dt / 0.05f)) : want;
        _placed = true;
        double ux = Math.Cos(_facing), uy = Math.Sin(_facing), rx = -uy, ry = ux, shoulder = height * 0.82;
        Position = Units.World(x, y, lift);
        Rotation = new Vector3(0, -_facing, 0);                       // Godot turns about +y the other way round from the floor's angles
        float tall = Units.M(shoulder - 0.2);
        _torso.Scale = new Vector3(0.7f, tall / Units.M(2), 1.35f * (float)wide);   // local x is forward: shallow front to back, wide across the shoulders
        _torso.Position = new Vector3(0, tall / 2 + Units.M(0.05), 0);
        _head.Position = new Vector3(Units.M(0.12), Units.M(height - 0.42), 0);
        for (var i = 0; i < 2; i++)
        {
            int s = i == 0 ? -1 : 1;
            var from = Units.World(x + rx * 0.62 * s, y + ry * 0.62 * s, lift + shoulder);
            var hand = i == 0 ? left : right;
            var to = hand is { } h ? Units.World(h.x, h.y, h.z) : Units.World(x + rx * 0.8 * s + ux * 0.3, y + ry * 0.8 * s + uy * 0.3, lift + 3.1);
            PlaceArm(i, from, to);
        }
    }

    void PlaceArm(int i, Vector3 from, Vector3 to)
    {
        var d = to - from; float len = Mathf.Max(0.02f, d.Length());
        var up = d / len;
        // a basis whose y runs along the arm
        var side = Mathf.Abs(up.Dot(Vector3.Right)) > 0.9f ? Vector3.Forward : Vector3.Right;
        var z = up.Cross(side).Normalized(); var xAxis = z.Cross(up).Normalized();
        _arms[i].GlobalTransform = new Transform3D(new Basis(xAxis, up * len, z), from + d / 2);
        _hands[i].GlobalPosition = to;
    }
}
