using Godot;

namespace Basketball.View;

/// <summary>
/// The camera, following one player. Two ways of looking, both still being tried:
///   Tilted  high and tipped back, the basket being attacked up the screen
///   Behind  low, behind the player, looking at that basket
/// A stick is read in the camera's directions, so Forward and Right say what up and right on a stick mean on the floor.
/// </summary>
public partial class CameraRig : Camera3D
{
    public enum Mode { Tilted, Behind }

    public Mode View = Mode.Tilted;
    public float Pitch = 55;             // degrees down from level, for the tilted view

    double _fx, _fy, _yaw;
    bool _placed;

    /// <summary>Up on a stick, as a direction on the floor in the sim's x and y.</summary>
    public (double x, double y) Forward { get; private set; } = (0, -1);
    /// <summary>Right on a stick.</summary>
    public (double x, double y) Right => (-Forward.y, Forward.x);

    /// <summary>Follow a spot on the floor (feet), looking toward another: the basket.</summary>
    public void Follow(double x, double y, double towardX, double towardY, float dt)
    {
        float k = _placed ? 1 - Mathf.Exp(-dt / 0.06f) : 1;
        _fx += (x - _fx) * k; _fy += (y - _fy) * k;
        double dx = towardX - _fx, dy = towardY - _fy, want = Math.Sqrt(dx * dx + dy * dy) > 2 ? Math.Atan2(dy, dx) : _yaw;
        // the tilted view only ever faces one end or the other; the one behind turns with the player
        if (View == Mode.Tilted) want = dy <= 0 ? -Math.PI / 2 : Math.PI / 2;
        _yaw = _placed ? Mathf.LerpAngle((float)_yaw, (float)want, 1 - Mathf.Exp(-dt / 0.25f)) : want;
        _placed = true;
        double ux = Math.Cos(_yaw), uy = Math.Sin(_yaw);
        Forward = (ux, uy);
        if (View == Mode.Tilted)
        {
            double p = Mathf.DegToRad(Pitch), dist = 50, lead = 11;
            var at = (x: _fx + ux * lead, y: _fy + uy * lead);
            Fov = 45;
            Position = Units.World(at.x - ux * dist * Math.Cos(p), at.y - uy * dist * Math.Cos(p), dist * Math.Sin(p));
            LookAt(Units.World(at.x, at.y, 2), Vector3.Up);
        }
        else
        {
            Fov = 55;
            Position = Units.World(_fx - ux * 12, _fy - uy * 12, 9);
            LookAt(Units.World(_fx + ux * 10, _fy + uy * 10, 4), Vector3.Up);
        }
    }
}
