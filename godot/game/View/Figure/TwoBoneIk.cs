using Godot;

namespace Basketball.View.Figure;

/// <summary>
/// A limb of two bones (an arm, a leg): given where it starts and where its end should be, where the joint between
/// them goes. The joint bends toward a pole, a direction that says which way an elbow or a knee points.
/// </summary>
public static class TwoBoneIk
{
    // A limb is never drawn quite straight: at full stretch it still has a little bend, which is what stops an arm
    // looking like a pole and a knee from snapping.
    public const float FullReach = 0.97f;

    /// <summary>The joint, and the end as near to the target as the limb can get.</summary>
    public static (Vector3 Joint, Vector3 End) Solve(Vector3 root, Vector3 target, float upper, float lower, Vector3 pole)
    {
        var d = target - root; float dist = d.Length();
        var dir = dist > 1e-5f ? d / dist : Vector3.Down;
        float max = (upper + lower) * FullReach, min = Mathf.Abs(upper - lower) + 0.01f;
        dist = Mathf.Clamp(dist, min, max);
        // the law of cosines: how far along the line to the end the joint sits, and how far off it
        float along = (upper * upper - lower * lower + dist * dist) / (2 * dist);
        float off = Mathf.Sqrt(Mathf.Max(0, upper * upper - along * along));
        var side = pole - dir * pole.Dot(dir);
        if (side.LengthSquared() < 1e-6f) { side = Vector3.Down - dir * Vector3.Down.Dot(dir); if (side.LengthSquared() < 1e-6f) side = Vector3.Forward; }
        return (root + dir * along + side.Normalized() * off, root + dir * dist);
    }
}

/// <summary>
/// Easing that does not depend on the frame rate: a value chasing a target as a critically damped spring does, so
/// it starts gently, never overshoots and never pops.
/// </summary>
public struct Spring
{
    public Vector3 Value, Velocity;

    public Vector3 Step(Vector3 target, float rate, float dt)
    {
        float w = rate, e = Mathf.Exp(-w * dt);
        var x = Value - target;
        var n = (Velocity + x * w) * dt;
        Velocity = (Velocity - n * w) * e;
        Value = target + (x + n) * e;
        return Value;
    }
}
