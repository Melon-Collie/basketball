using Godot;

namespace Basketball.View;

/// <summary>
/// The sim works in feet, on a floor of x (across the court) and y (along it), with z up. Godot draws in metres with
/// y up. Everything drawn goes through here, so the two never mix.
/// </summary>
public static class Units
{
    public const float Metre = 0.3048f;   // metres to a foot

    /// <summary>A spot in the sim (feet) as a spot in the scene (metres).</summary>
    public static Vector3 World(double x, double y, double z = 0) => new((float)x * Metre, (float)z * Metre, (float)y * Metre);

    /// <summary>A length in feet as metres.</summary>
    public static float M(double feet) => (float)feet * Metre;
}
