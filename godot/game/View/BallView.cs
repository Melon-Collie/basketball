using Basketball.Sim;
using Godot;

namespace Basketball.View;

/// <summary>
/// The ball as drawn. It is where the game has it, with one exception: in the game a ball in the hands can change
/// place in an instant (picked up off the dribble into a shot, say), and a ball that does that on screen comes out of
/// nowhere. So when a held ball jumps, the drawn one is carried across over a moment instead, and the hands go with
/// it. By the time it could be let go it is back on the game's own spot.
/// </summary>
public sealed class BallView
{
    const float Carry = 0.2f;         // seconds to bring the ball across
    const double Jump = 0.45;         // feet in one tick that no hand could have moved it

    Vec3 _seen;
    Vector3 _off, _from;              // drawn minus the game's, in feet; and what that was when the carry began
    float _t = 1;                     // how far through the carry, 0 to 1
    bool _any;

    /// <summary>How far the drawn ball is from the game's, in feet: hands on the ball are moved by the same.</summary>
    public Vec3 Offset => new(_off.X, _off.Y, _off.Z);

    /// <summary>Call once for every tick of the game.</summary>
    public void Tick(Game game, float dt)
    {
        if (game.BallPosition is not { } b) { _any = false; _off = Vector3.Zero; _t = 1; return; }
        var step = b - _seen;
        bool held = game.BallState == BallState.Held;
        if (_any && held && Math.Sqrt(step.X * step.X + step.Y * step.Y + step.Z * step.Z) > Jump) { _from = _off - new Vector3((float)step.X, (float)step.Y, (float)step.Z); _t = 0; }
        if (!held) _t = 1;
        _t = Mathf.Min(1, _t + dt / Carry);
        _off = _from * (1 - _t * _t * (3 - 2 * _t));          // eased at both ends: it leaves the old spot gently and arrives gently
        _seen = b; _any = true;
    }

    /// <summary>Where to draw the ball, on the court in feet; null when there is none.</summary>
    public Vec3? Drawn(Game game) => game.BallPosition is { } b ? new Vec3(b.X + _off.X, b.Y + _off.Y, Math.Max(0.39, b.Z + _off.Z)) : null;
}
