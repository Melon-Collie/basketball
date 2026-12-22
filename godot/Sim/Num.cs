namespace Basketball.Sim;

/// <summary>Small numeric helpers shared across the simulation.</summary>
public static class Num
{
    public static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));
    public static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);
}
