namespace Basketball.Sim;

// Noise in launch space. Mirrors sim/noise.js.
// The old scatter components (inches at the rim, already tuned in play) are converted into launch noise
// (speed fraction, direction angle) using each shot's own sensitivities, then scaled by one multiplier per
// shot type found by calibration. Ratings are gone: the shooter term is a universal floor.

/// <summary>
/// The numbers the noise model runs on. A new one holds what sim/noise.js starts with, before calibration;
/// <see cref="Default"/> has the calibration applied, as the game runs it. A copy can be changed freely, which is how
/// the game's "bonus" setting is meant to be passed: copy, set <see cref="Bonus"/>, hand it to the call.
/// </summary>
public sealed class NoiseSettings
{
    public double FloorIn = 3.93;                          // universal floor, inches (the old 80-rated shooter term)
    public double Bonus = 0.30;                            // perfect release shrinks the floor by up to this
    public double DistIn = 0.10, MoveIn = 0.14, ContestIn = 6.0;
    public PerKind DepRatio = new(1.16, 1.45, 1.2);
    public double FloaterFloorIn = 4.6, FloaterMoveIn = 0.08, FloaterContestIn = 5.0;
    public double LayupFloorIn = 2.48;                     // the old 80 finisher
    public PerKind Mult = new(1, 1, 1);                    // set by calibration
    public double Premium = 0.13, Cap = 1.35;              // clean looks; set by calibration
    // noise alone can carry a shot at most TailIn from the rim's center (in): a hard clank off the rim's edge, never
    // clean past it. Airballs come from mistakes. A contest can push past that: a heavily altered shot can airball
    // (set by calibration).
    public double TailIn = 12.5, ContestTailIn = 0;

    public NoiseSettings Clone() => (NoiseSettings)MemberwiseClone();

    /// <summary>The calibrated settings.</summary>
    public static NoiseSettings Default { get; } = Calibration.Apply(new NoiseSettings());
}

/// <summary>
/// What a shot's scatter depends on. bump: inches added to any kind by a body met on the way up. turn: by turning
/// to the rim in the air. extra: inches added to a layup. fadeIn: inches added to a jumper by fading.
/// </summary>
public sealed record ShotScatter
{
    public ShotKind Kind { get; init; } = ShotKind.Jumper;
    /// <summary>In place of one kind: the variances then add by weight.</summary>
    public ShotForm? Form { get; init; }
    /// <summary>Feet from the rim.</summary>
    public double Dist { get; init; }
    /// <summary>How good the release was, 0..1.</summary>
    public double Q { get; init; } = 1;
    public double Move { get; init; }
    public double Contest { get; init; }
    public double Clean { get; init; }
    public double FadeIn { get; init; }
    public double Extra { get; init; }
    public double Bump { get; init; }
    public double Turn { get; init; }
}

/// <summary>Scatter at the rim, in inches.</summary>
public readonly record struct RimScatter(double Lat, double Dep);

/// <summary>Local sensitivities of a launch: inches at the rim per radian of direction and per unit of speed fraction.</summary>
public readonly record struct LaunchSensitivity(double LatPerRad, double DepPerFrac);

/// <summary>A situation to find the make rate of.</summary>
public sealed record ShotSituation
{
    /// <summary>Where the shooter is. Straight out from the rim at Dist if not given.</summary>
    public Vec2? Player { get; init; }
    public double Dist { get; init; }
    public ShotKind Kind { get; init; } = ShotKind.Jumper;
    public ShotForm? Form { get; init; }
    public Vec3? Pos { get; init; }
    public double? RelZ { get; init; }
    public double Contest { get; init; }
    public double TimingMs { get; init; }
    public double Q { get; init; } = 1;
    public double Move { get; init; }
    public double Clean { get; init; }
    public double FadeIn { get; init; }
    public double Extra { get; init; }
    public double Bump { get; init; }
    public double Turn { get; init; }
    /// <summary>Defenders' hands, as the physics takes them: with them, blocks are real collisions and count as misses.</summary>
    public IReadOnlyList<Hand>? Hands { get; init; }
}

/// <summary>Make rate, share blocked, share of misses that came down on the rim, airballs (a count), and how many of each label.</summary>
public sealed record MakeRateResult(double Rate, double Blocks, double NearOfMisses, int Airballs, IReadOnlyDictionary<string, int> Labels);

/// <summary>Share of simulated shots that went in, and that were blocked.</summary>
public readonly record struct ShotRates(double Make, double Block);

/// <summary>The small seeded generator the JavaScript uses (mulberry32): the same seed gives the same numbers.</summary>
public sealed class Mulberry32
{
    private int _seed;
    public Mulberry32(int seed) { _seed = seed; }

    /// <summary>The next number, in [0, 1).</summary>
    public double Next()
    {
        unchecked
        {
            _seed += 0x6D2B79F5;
            uint s = (uint)_seed;
            uint t = (s ^ (s >> 15)) * (1 | s);
            t = (t + (t ^ (t >> 7)) * (61 | t)) ^ t;
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }
}

public static class NoiseModel
{
    // There are three ways a ball is let go, and each scatters in its own way:
    //   jumper    set, at the top of the jump: the tightest from range, and it pays for moving
    //   floater   pushed up early in the jump: looser, but built for moving
    //   layup     at the rim: tight, and what it pays for is speed, awkward angles and hanging
    // A shot is one of them (Kind), or, as the game plays it, a mix (Form: a weight for each, adding to 1) that
    // follows from how far out it was let go and when. Mixed, the variances add by weight.
    public static readonly IReadOnlyList<ShotKind> Forms = ShotForm.Kinds;

    /// <summary>A miss that comes down within this many inches of the rim's center is a near miss.</summary>
    public const double NearMissIn = 11;

    /// <summary>Scatter at the rim, in inches.</summary>
    public static RimScatter ScatterIn(ShotScatter s, NoiseSettings? settings = null)
    {
        NoiseSettings N = settings ?? NoiseSettings.Default;
        if (s.Form is not ShotForm form) return ScatterOne(s.Kind, s, N);
        double lat = 0, dep = 0;
        foreach (ShotKind k in Forms)
        {
            double w = form[k];
            if (w > 0) { RimScatter o = ScatterOne(k, s, N); lat += w * o.Lat * o.Lat; dep += w * o.Dep * o.Dep; }
        }
        return new RimScatter(Math.Sqrt(lat), Math.Sqrt(dep));
    }

    private static RimScatter ScatterOne(ShotKind kind, ShotScatter s, NoiseSettings N)
    {
        double q = s.Q, lat;
        if (kind == ShotKind.Floater)
        {
            double r = N.FloaterFloorIn * (1 - N.Bonus * q);
            lat = JsMath.Hypot(r, N.DistIn * s.Dist, N.FloaterMoveIn * s.Move, N.FloaterContestIn * s.Contest);
        }
        else if (kind == ShotKind.Layup)
        {
            lat = JsMath.Hypot(N.LayupFloorIn, s.Extra, 3.5 * s.Contest);
        }
        else
        {
            double r = N.FloorIn * (1 - N.Bonus * q);
            lat = JsMath.Hypot(r, N.DistIn * s.Dist, JsMath.Hypot(N.MoveIn * s.Move, s.FadeIn), N.ContestIn * s.Contest);
        }
        lat = JsMath.Hypot(lat, s.Bump, s.Turn) * N.Mult[kind] * (1 - N.Premium * s.Clean * q);
        return new RimScatter(lat, lat * N.DepRatio[kind]);
    }

    /// <summary>
    /// Local sensitivities of a launch. Null if the ball cannot get there from where it is: a launch that has no
    /// path has nothing to be sensitive to.
    /// </summary>
    public static LaunchSensitivity? Sensitivity(LaunchInput inp, LaunchSettings? launchSettings = null)
    {
        RimPlaneOffset? At(LaunchNoise? noise)
        {
            BuiltLaunch? L = LaunchModel.BuildLaunch(noise is LaunchNoise n ? inp with { Noise = n } : inp, launchSettings);
            return L is null ? null : LaunchModel.RimPlaneOffset(L, inp.Player);
        }
        RimPlaneOffset? b = At(null), a = At(new LaunchNoise(0, 0, 0.1)), v = At(new LaunchNoise(0.002, 0, 0));
        if (b is null || a is null || v is null) return null;
        return new LaunchSensitivity((a.Value.Lat - b.Value.Lat) / (0.1 * Math.PI / 180), (v.Value.Dep - b.Value.Dep) / 0.002);
    }

    /// <summary>Draw one shot's launch noise. zl, zd = two standard normals (lateral, depth); clean perfect shots get capped.</summary>
    public static LaunchNoise SampleNoise(LaunchInput inp, ShotScatter sc, double zl, double zd, NoiseSettings? settings = null, LaunchSettings? launchSettings = null)
    {
        NoiseSettings N = settings ?? NoiseSettings.Default;
        LaunchSensitivity? found = Sensitivity(inp, launchSettings);
        if (found is not LaunchSensitivity sens || sens.LatPerRad == 0 || double.IsNaN(sens.LatPerRad) || sens.DepPerFrac == 0 || double.IsNaN(sens.DepPerFrac))
            return new LaunchNoise(0, 0, 0);
        double shape = sc.Clean * sc.Q;
        if (shape > 0.05)
        {
            double zr = JsMath.Hypot(zl, zd), cap = N.Cap / shape;
            if (zr > cap) { zl *= cap / zr; zd *= cap / zr; }
        }
        RimScatter s = ScatterIn(sc, N);
        {
            double rin = JsMath.Hypot(zl * s.Lat, zd * s.Dep);
            double lim = N.TailIn + N.ContestTailIn * sc.Contest;
            if (rin > lim) { zl *= lim / rin; zd *= lim / rin; }
        }
        return new LaunchNoise(zd * s.Dep / sens.DepPerFrac, 0, (zl * s.Lat / sens.LatPerRad) * 180 / Math.PI);
    }

    /// <summary>A seeded source of numbers in [0, 1).</summary>
    public static Func<double> Rng(int seed) => new Mulberry32(seed).Next;

    /// <summary>One standard normal from two draws of r.</summary>
    public static double Gauss(Func<double> r)
    {
        double a = Math.Max(1e-9, r()), b = r();
        return Math.Sqrt(-2 * JsMath.Log(a)) * JsMath.Cos(2 * Math.PI * b);
    }

    /// <summary>Make rate (and outcome mix) for a situation, by simulating n shots with noise drawn from a seed.</summary>
    public static MakeRateResult MakeRate(ShotSituation situ, int n = 3000, int seed = 1, NoiseSettings? settings = null, LaunchSettings? launchSettings = null)
        => MakeRate(situ, n, Rng(seed), settings, launchSettings);

    /// <summary>Make rate for a situation, with the random numbers (each in [0, 1)) supplied: four are taken per shot.</summary>
    public static MakeRateResult MakeRate(ShotSituation situ, int n, Func<double> random, NoiseSettings? settings = null, LaunchSettings? launchSettings = null)
    {
        Vec2 player = situ.Player ?? new Vec2(Physics.Rim.X, Physics.Rim.Y + situ.Dist);
        var basis = new LaunchInput { Kind = situ.Kind, Form = situ.Form, Pos = situ.Pos, Player = player, Contest = situ.Contest, TimingMs = situ.TimingMs, RelZ = situ.RelZ };
        var sc = new ShotScatter
        {
            Kind = situ.Kind, Form = situ.Form, Dist = situ.Dist, Q = situ.Q, Move = situ.Move, Contest = situ.Contest,
            Clean = situ.Clean, FadeIn = situ.FadeIn, Extra = situ.Extra, Bump = situ.Bump, Turn = situ.Turn,
        };
        var opts = new ShotOptions { Quick = true, Hands = situ.Hands };
        int made = 0, near = 0, misses = 0, air = 0, blocks = 0;
        var labels = new Dictionary<string, int>();
        for (int i = 0; i < n; i++)
        {
            double zl = Gauss(random), zd = Gauss(random);
            LaunchNoise noise = SampleNoise(basis, sc, zl, zd, settings, launchSettings);
            BuiltLaunch L = LaunchModel.BuildLaunch(basis with { Noise = noise }, launchSettings)
                ?? throw new InvalidOperationException("The ball cannot reach its target from there, so the situation has no make rate.");
            ShotResult res = Physics.SimulateShot(L, opts);
            labels[res.Label] = labels.GetValueOrDefault(res.Label) + 1;
            if (res.Blocked) blocks++;
            if (res.Made) made++;
            else
            {
                misses++;
                if (res.Label == Physics.Labels.Airball) air++;
                // a near miss comes down on the rim, not off its front or back
                if (LaunchModel.RimPlaneOffset(L, player) is RimPlaneOffset o && JsMath.Hypot(o.Lat, o.Dep) <= NearMissIn) near++;
            }
        }
        return new MakeRateResult((double)made / n, (double)blocks / n, misses > 0 ? (double)near / misses : 1, air, labels);
    }

    /// <summary>
    /// Make and block rates over n simulated shots whose normal draws are supplied (zs[i] = lateral, depth), as the
    /// game works out the odds of a release (physRates in sim/game.js). A draw whose launch has no path counts as
    /// neither.
    /// </summary>
    public static ShotRates Rates(LaunchInput inp, ShotScatter sc, int n, IReadOnlyList<(double Zl, double Zd)> zs, IReadOnlyList<Hand>? hands = null,
        NoiseSettings? settings = null, LaunchSettings? launchSettings = null)
    {
        var opts = new ShotOptions { Quick = true, Hands = hands };
        int m = 0, b = 0;
        for (int i = 0; i < n; i++)
        {
            LaunchNoise noise = SampleNoise(inp, sc, zs[i].Zl, zs[i].Zd, settings, launchSettings);
            BuiltLaunch? L = LaunchModel.BuildLaunch(inp with { Noise = noise }, launchSettings);
            if (L is null) continue;
            ShotResult r = Physics.SimulateShot(L, opts);
            if (r.Made) m++;
            if (r.Blocked) b++;
        }
        return new ShotRates((double)m / n, (double)b / n);
    }
}
