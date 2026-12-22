namespace Basketball.Sim;

// Launch model. Mirrors sim/launch.js.
// Turns what the player did (aim, timing, carried momentum) and the situation (shot type, contest)
// into a launch for the physics: release point, velocity, and the ideal launch it was built from.

/// <summary>The three ways a ball is let go.</summary>
public enum ShotKind { Jumper, Floater, Layup }

/// <summary>One number for each kind of shot.</summary>
public readonly record struct PerKind(double Jumper, double Floater, double Layup)
{
    public double this[ShotKind kind] => kind switch { ShotKind.Floater => Floater, ShotKind.Layup => Layup, _ => Jumper };
}

/// <summary>
/// A shot that is part one kind and part another: a weight for each kind, adding to 1. Anything mixed by weight
/// is added up in the order jumper, floater, layup, and a kind with no weight is left out.
/// </summary>
public readonly record struct ShotForm(double Jumper, double Floater, double Layup)
{
    public double this[ShotKind kind] => kind switch { ShotKind.Floater => Floater, ShotKind.Layup => Layup, _ => Jumper };

    /// <summary>All of one kind.</summary>
    public static ShotForm Of(ShotKind kind) => new(kind == ShotKind.Jumper ? 1 : 0, kind == ShotKind.Floater ? 1 : 0, kind == ShotKind.Layup ? 1 : 0);

    public static readonly ShotKind[] Kinds = { ShotKind.Jumper, ShotKind.Floater, ShotKind.Layup };
}

/// <summary>Noise added on top of a launch: speed (fraction), elevation (degrees), direction (degrees).</summary>
public readonly record struct LaunchNoise(double Dv, double De, double Da);

/// <summary>What goes into a launch.</summary>
public sealed record LaunchInput
{
    public ShotKind Kind { get; init; } = ShotKind.Jumper;
    /// <summary>In place of one kind: the arc and the aim point are then mixed by weight.</summary>
    public ShotForm? Form { get; init; }
    /// <summary>Where the shooter is on the floor.</summary>
    public Vec2 Player { get; init; }
    /// <summary>Where the ball leaves from, if not the usual spot in front of the body.</summary>
    public Vec3? Pos { get; init; }
    /// <summary>Release height, ft, when Pos is not given and the kind's usual height is not wanted.</summary>
    public double? RelZ { get; init; }
    /// <summary>What the shot is aimed at, if not the rim.</summary>
    public Vec3? Target { get; init; }
    public LaunchNoise? Noise { get; init; }
    /// <summary>0..1.</summary>
    public double Contest { get; init; }
    /// <summary>Timing error after the assist, ms. Positive is late.</summary>
    public double TimingMs { get; init; }
    /// <summary>Radians, positive = to the shooter's right.</summary>
    public double AimTheta { get; init; }
    /// <summary>The body's velocity, ft/s.</summary>
    public Vec2 Body { get; init; }
}

/// <summary>A launch, with the ideal speed and the arc it was built from, its target, and where the shooter stood.</summary>
public sealed record BuiltLaunch(Vec3 Pos, Vec3 Vel, double Ideal, double Elev, Vec3 Target, Vec2 From) : Launch(Pos, Vel);

/// <summary>
/// Where a launch's free flight comes down through rim height, as offsets from the rim center in inches:
/// lateral (+ = shooter's right) and depth (+ = long), and when.
/// </summary>
public readonly record struct RimPlaneOffset(double Lat, double Dep, double T);

/// <summary>The spot on the glass to bank a shot off, whether any height works, and how many feet of height do.</summary>
public readonly record struct GlassAim(Vec3 Target, bool Works, double Range);

public readonly record struct LaunchCalibration(double KSpeed, double FLat, double FDep);

/// <summary>The numbers the launch model runs on. <see cref="Default"/> is calibrated; a copy can be changed freely.</summary>
public sealed class LaunchSettings
{
    public double ElevJumper = 48, ElevFloater = 60;       // degrees the ball leaves the hand at
    // A layup is let go from anywhere between right under the rim and several feet out, and from low or high in the
    // jump, so no one angle suits it: from close and low, a fixed one runs into the front of the rim. What stays the
    // same is the angle it comes down into the rim at, and the hand finds whatever angle up gives that.
    public double EntryLayup = 60;                         // degrees
    public PerKind RelZ = new(9.6, 9.2, 9.6);              // release height, ft, when nobody says where the ball is: the game does, from the hand
    // ft past the rim's center that a shot is aimed. Up close a ball that is a little long still drops and one that is
    // a little short hits the front of the rim, so the middle of what goes in is behind the center.
    public PerKind Past = new(0, 2.0 / 12, 2.0 / 12);
    public double RelFwd = 0.7;                            // release point this far in front of the body, toward the target
    public double ContestArc = 6;                          // degrees of extra arc at full contest
    // Calibrated by LaunchModel.Calibrate so sensitivities match the old model at 24 ft
    public double KSpeed;                                  // fraction of launch speed per ms of post-assist timing error
    public double FLat, FDep;                              // share of body velocity the ball inherits, sideways and along the shot
    // The old model, the targets for continuity
    public double OldKt = 0.09, OldDriftLat = 1.6, OldDriftDep = 1.0;

    public LaunchSettings Clone() => (LaunchSettings)MemberwiseClone();

    /// <summary>The settings as sim/launch.js has them once loaded: calibrated at 24 ft.</summary>
    public static LaunchSettings Default { get; } = Calibrated();

    public static LaunchSettings Calibrated(double dist = 24)
    {
        var s = new LaunchSettings();
        LaunchModel.Calibrate(s, dist);
        return s;
    }
}

public static class LaunchModel
{
    private static double Rad(double d) => d * Math.PI / 180;

    /// <summary>Where a launch's free flight comes down through rim height. Pure kinematics, no collisions.</summary>
    public static RimPlaneOffset? RimPlaneOffset(Launch L, Vec2 from)
    {
        double g = Physics.G;
        double a = -g / 2, b = L.Vel.Z, c = L.Pos.Z - Physics.Rim.Z;
        double disc = b * b - 4 * a * c;
        if (disc < 0) return null;
        double t = (-b - Math.Sqrt(disc)) / (2 * a);              // the later root: on the way down
        double x = L.Pos.X + L.Vel.X * t, y = L.Pos.Y + L.Vel.Y * t;
        double ux = Physics.Rim.X - from.X, uy = Physics.Rim.Y - from.Y, ul = JsMath.Hypot(ux, uy);
        double uX = ux / ul, uY = uy / ul, rX = -uY, rY = uX;
        double dx = x - Physics.Rim.X, dy = y - Physics.Rim.Y;
        return new RimPlaneOffset((dx * rX + dy * rY) * 12, (dx * uX + dy * uY) * 12, t);
    }

    /// <summary>
    /// The angle a shot of this kind leaves the hand at, in degrees. For a layup: the one that brings it down to the
    /// target at the entry angle, tan(up) = tan(down) + 2*(rise needed)/(distance), and no steeper than 82.
    /// </summary>
    public static double ElevFor(ShotKind kind, Vec3 pos, Vec3 target, LaunchSettings? settings = null)
    {
        settings ??= LaunchSettings.Default;
        if (kind != ShotKind.Layup) return kind == ShotKind.Floater ? settings.ElevFloater : settings.ElevJumper;
        double d = JsMath.Hypot(target.X - pos.X, target.Y - pos.Y);
        if (d == 0) d = 1e-6;
        return Math.Min(82, JsMath.Atan(JsMath.Tan(Rad(settings.EntryLayup)) + 2 * (target.Z - pos.Z) / d) * 180 / Math.PI);
    }

    /// <summary>Build the launch for these inputs. Null if the ball cannot get to its target from there.</summary>
    public static BuiltLaunch? BuildLaunch(LaunchInput inp, LaunchSettings? settings = null)
    {
        LaunchSettings S = settings ?? LaunchSettings.Default;
        ShotForm form = inp.Form ?? ShotForm.Of(inp.Kind);
        double Mix(Func<ShotKind, double> of)
        {
            double v = 0;
            foreach (ShotKind k in ShotForm.Kinds) if (form[k] > 0) v += form[k] * of(k);
            return v;
        }
        double ux = Physics.Rim.X - inp.Player.X, uy = Physics.Rim.Y - inp.Player.Y, ul = JsMath.Hypot(ux, uy);
        if (ul == 0) ul = 1;
        double uX = ux / ul, uY = uy / ul, rX = -uY, rY = uX;
        Vec3 pos = inp.Pos ?? new Vec3(inp.Player.X + uX * S.RelFwd, inp.Player.Y + uY * S.RelFwd, inp.RelZ ?? Mix(k => S.RelZ[k]));
        double past = Mix(k => S.Past[k]);
        Vec3 target = inp.Target ?? new Vec3(Physics.Rim.X + uX * past, Physics.Rim.Y + uY * past, Physics.Rim.Z);
        LaunchNoise n = inp.Noise ?? default;
        double elev = Rad(Mix(k => ElevFor(k, pos, target, S)) + S.ContestArc * inp.Contest);
        double? idealSpeed = Physics.IdealSpeed(pos, target, elev);
        if (idealSpeed is not double ideal || ideal == 0 || double.IsNaN(ideal)) return null;
        double speed = ideal * (1 + S.KSpeed * inp.TimingMs + n.Dv);
        Vec3 vel = Physics.LaunchVelocity(pos, target, speed, elev + Rad(n.De), inp.AimTheta + Rad(n.Da));
        // carried momentum: the ball inherits part of the body's velocity, split into sideways and along-the-shot parts
        double bl = inp.Body.X * rX + inp.Body.Y * rY, ba = inp.Body.X * uX + inp.Body.Y * uY;
        vel = new Vec3(vel.X + (rX * bl * S.FLat + uX * ba * S.FDep), vel.Y + (rY * bl * S.FLat + uY * ba * S.FDep), vel.Z);
        return new BuiltLaunch(pos, vel, ideal, elev, target, inp.Player);
    }

    /// <summary>
    /// Set KSpeed, FLat and FDep so a jumper from `dist` ft responds like the old model:
    /// 0.09 in of depth per ms, 1.6 in sideways and 1.0 in of depth per ft/s of carried momentum.
    /// </summary>
    public static (LaunchCalibration Before, LaunchCalibration After) Calibrate(LaunchSettings s, double dist = 24)
    {
        var player = new Vec2(Physics.Rim.X, Physics.Rim.Y + dist);
        RimPlaneOffset At(LaunchInput inp) => RimPlaneOffset(BuildLaunch(inp, s)!, player)!.Value;
        RimPlaneOffset Base() => At(new LaunchInput { Player = player });
        var o = new LaunchCalibration(s.KSpeed, s.FLat, s.FDep);
        // depth per unit of speed fraction
        s.KSpeed = 1e-4;
        double dT = At(new LaunchInput { Player = player, TimingMs = 10 }).Dep - Base().Dep;
        s.KSpeed = 1e-4 * s.OldKt * 10 / dT;
        // sideways inheritance: body moving to the shooter's right is +x here (shooter faces -y)
        s.FLat = 0.1;
        double dL = At(new LaunchInput { Player = player, Body = new Vec2(1, 0) }).Lat - Base().Lat;
        s.FLat = 0.1 * s.OldDriftLat / dL;
        s.FDep = 0.1;
        double dD = At(new LaunchInput { Player = player, Body = new Vec2(0, -1) }).Dep - Base().Dep;
        s.FDep = 0.1 * s.OldDriftDep / dD;
        return (o, new LaunchCalibration(s.KSpeed, s.FLat, s.FDep));
    }

    /// <summary>
    /// The spot on the glass, at lateral position aimX, that banks a perfect shot from here into the rim:
    /// the middle of the range of heights that work. Works is false if no height banks it in from here.
    /// relZ, or pos and form: what else is known about the launch, as BuildLaunch takes them.
    /// </summary>
    public static GlassAim GlassTarget(Vec2 player, ShotKind kind, double aimX, double? relZ = null, Vec3? pos = null, ShotForm? form = null, LaunchSettings? settings = null)
    {
        double y = Physics.Board.Y + Physics.BallR;
        var zs = new List<double>();
        for (double z = 10.1; z <= 12.6; z += 0.1)
        {
            BuiltLaunch? L = BuildLaunch(new LaunchInput { Kind = kind, Player = player, RelZ = relZ, Pos = pos, Form = form, Target = new Vec3(aimX, y, z) }, settings);
            if (L is null) continue;
            ShotResult r = Physics.SimulateShot(L, new ShotOptions { Quick = true });
            if (r.Made && r.Contacts.Count > 0 && r.Contacts[0].Type == ContactType.Board) zs.Add(z);
        }
        return zs.Count > 0 ? new GlassAim(new Vec3(aimX, y, zs[zs.Count / 2]), true, zs.Count * 0.1)
                            : new GlassAim(new Vec3(aimX, y, 11.2), false, 0);
    }
}
