namespace Basketball.Sim;

/// <summary>
/// Noise settings that hit the design targets. Mirrors sim/calibration.js, which sim/calibrate.js writes:
/// when that file changes, these numbers change with it, and never by hand.
/// </summary>
public static class Calibration
{
    public static readonly PerKind Mult = new(1.23238525390625, 1.4984252929687498, 1.74371337890625);
    public const double DistIn = 0;
    public const double ContestIn = 6.185546875;
    public const double Premium = 0.04;
    public const double Cap = 1.6;
    public const double TailIn = 12.5;
    public const double ContestTailIn = 1.6;

    /// <summary>Write the calibrated values over a set of noise settings, as the game does when it loads.</summary>
    public static NoiseSettings Apply(NoiseSettings s)
    {
        s.Mult = Mult;
        s.DistIn = DistIn;
        s.ContestIn = ContestIn;
        s.Premium = Premium;
        s.Cap = Cap;
        s.TailIn = TailIn;
        s.ContestTailIn = ContestTailIn;
        return s;
    }
}
