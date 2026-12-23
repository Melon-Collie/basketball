// Mirrors sim/situation.js: same rules, same constants, and the same order of arithmetic, so the numbers agree with it.
//
// The shot situation: what a defender takes a jump for, how contested a shot from range is, and where the defenders'
// hands are. At the rim there is no contest to work out: a defender there is a body and an arm, and the game has both.
// Pure functions of explicit state, so the rules can be tested and measured without the game loop.
// Units: feet, seconds (ms where noted). x/y on the court, as in Physics.cs.
//
// Where the JavaScript reads the one rim out of physics.js, these take the rim's spot on the floor as an argument,
// because a full court has two. Everything else is in the same view as that rim: the three-point line's corners are
// measured from the baseline at y = 0 behind it, so a far basket's players are to be given in that basket's own
// view (Basket.ToLocal in Court.cs), with Situation.Rim as the rim.
namespace Basketball.Sim;

/// <summary>The constants of the shot rules (SITU in situation.js).</summary>
public static class Situ
{
    // shot context
    /// <summary>ft/s toward the rim to count as driving.</summary>
    public const double DriveSpeed = 4;
    /// <summary>Inside this, any shot is a finish.</summary>
    public const double CloseRange = 4;
    public const double LayupRange = 7, StepsLayupRange = 12, DunkRange = 9, FloaterRange = 14;
    public const double DunkSpeed = 7;
    public const double StepThroughExt = 1.2, StepThroughRange = 8;

    // defenders' hands, for the anchor frame: a body's own frame moves them (its stand, arm and jumpD)
    public const double HandRange = 7, HandR = 0.3, HandLow = 6.2, HandJump = 2.2, JumpT = 0.5;
    /// <summary>Shoulder to hand. Standing reach is the arm straight up, so the shoulder is this far below it.</summary>
    public const double Arm = 2.6;
    /// <summary>A contest gains or loses a third for every 3 ft its hand is above or below the ball, against two anchors, within OverKMin and OverKMax.</summary>
    public const double OverFt = 3, OverKMin = 0.5, OverKMax = 1.5;
    /// <summary>s after the release that an arm is in the shot. Past that nobody knows where the defender will be.</summary>
    public const double ArmFor = 0.6;

    // finishing
    /// <summary>in: the part of a layup's scatter nothing takes away, as shown in the readout.</summary>
    public const double FinishFloor = 1.8 + 15 * 0.045;
    /// <summary>A finish let go further out than FinishNear pays FinishFarIn inches for every foot of it: it is a heave.</summary>
    public const double FinishNear = 4, FinishFarIn = 0.8;
    /// <summary>A hook carries further (from 6 ft, 0.35 in a foot), and is meant to be held out to the side.</summary>
    public const double HookNear = 6, HookFarIn = 0.35, HookSide = 0.3;
}

/// <summary>
/// The shooter, as the shot rules read them: where they are and how they are moving, and, for how a contest sits
/// against the ball, their body against the anchor's.
/// </summary>
/// <param name="X">Where on the floor.</param>
/// <param name="Y">Where on the floor.</param>
/// <param name="Vx">ft/s.</param>
/// <param name="Vy">ft/s.</param>
public readonly record struct ShooterView(double X, double Y, double Vx = 0, double Vy = 0)
{
    /// <summary>ft more standing reach than the anchor.</summary>
    public double ReachD { get; init; }
    /// <summary>ft more jump on a shot than the anchor.</summary>
    public double ShotJumpD { get; init; }
    /// <summary>0..1, jump height as a fraction of the peak.</summary>
    public double H { get; init; }

    public Vec2 Pos => new(X, Y);
}

/// <summary>
/// A defender, as the shot rules read them. Made with <c>new DefenderView(x, y, ...)</c>, a defender is on the
/// ground, of the anchor's length and trying; <c>default(DefenderView)</c> is not (its JumpT is 0, mid-jump).
/// </summary>
/// <param name="X">Where on the floor.</param>
/// <param name="Y">Where on the floor.</param>
/// <param name="Vx">ft/s.</param>
/// <param name="Vy">ft/s.</param>
public readonly record struct DefenderView(double X, double Y, double Vx = 0, double Vy = 0)
{
    /// <summary>0..1, how far their hand is up.</summary>
    public double Hand { get; init; }
    /// <summary>0..1, jump height as a fraction of the peak.</summary>
    public double H { get; init; }
    /// <summary>s left recovering from a landing (0 when recovered).</summary>
    public double Land { get; init; }
    /// <summary>Length multiplier on their contests.</summary>
    public double Len { get; init; } = 1;
    /// <summary>s into a jump, or -1 on the ground.</summary>
    public double JumpT { get; init; } = -1;
    /// <summary>ms into the shooter's motion at which they will jump, or null.</summary>
    public double? JumpAt { get; init; }
    /// <summary>Standing reach, ft.</summary>
    public double Stand { get; init; }
    /// <summary>ft more standing reach than the anchor.</summary>
    public double ReachD { get; init; }
    /// <summary>ft more jump than the anchor.</summary>
    public double JumpD { get; init; }
    /// <summary>How far they reach toward the ball, as a share of the anchor's. 0 is the anchor's, as 1 is.</summary>
    public double ReachK { get; init; } = 1;
    /// <summary>Shoulder to hand, ft. 0 is the anchor's (Situ.Arm).</summary>
    public double Arm { get; init; } = Situ.Arm;
    /// <summary>How much of their jump they are giving, 0..1.</summary>
    public double Effort { get; init; } = 1;
    /// <summary>Where they have put their own hand, on the floor (hx, hy in the JavaScript), if they have.</summary>
    public Vec2? HandSpot { get; init; }

    public Vec2 Pos => new(X, Y);
}

/// <summary>How the ball is held once gathered.</summary>
public enum HoldState { None, Steps, Pivot }

/// <summary>The gathered ball: Pivot and Free are the feet, and Ext is how far the free foot is out, in ft.</summary>
public readonly record struct HoldView(HoldState State, Vec2? Pivot = null, Vec2 Free = default, double Ext = 0);

/// <summary>The shot line from a shooter: distance to the rim, unit vector toward it (U), and the shooter's right (R).</summary>
public readonly record struct ShotLine(double Dist, Vec2 U, Vec2 R);

/// <summary>
/// What a jump from here would be (the kinds are ShotKind, in Launch.cs), and a word on why, where there is one to
/// say (else empty). A dunk is not one of the kinds: only the jump itself decides that.
/// </summary>
public readonly record struct ShotRead(ShotKind Kind, string Note);

/// <summary>
/// A contest: how much (C, 0..1), and of the strongest defender in it, the cosine of their angle off the shot line,
/// their distance and their speed. Lat is carried for the game to fill and is 0 from here.
/// </summary>
public readonly record struct Contest(double C, double Cos, double D, double Speed, double Lat)
{
    /// <summary>Nobody there.</summary>
    public static readonly Contest None = new(0, 0, 99, 0, 0);
}

/// <summary>
/// A ball let go at the rim, for <see cref="Situation.FinishScatter"/>.
/// </summary>
/// <param name="Speed">ft/s the shooter was moving.</param>
/// <param name="VPerp">ft/s of that across their line to the rim, to their right.</param>
/// <param name="Side">-1 to 1, how far to the shooter's left or right of their line to the rim the ball was held.</param>
/// <param name="Limit">The speed, in ft/s, that a finish can be taken at under control; every foot per second over it costs.</param>
/// <param name="HangMs">ms the ball was hung on to.</param>
/// <param name="Euro">0..1, euro footwork.</param>
/// <param name="Dist">ft from the rim it was let go, if that is to count (else 0).</param>
/// <param name="Hook">A hook shot.</param>
public readonly record struct FinishInput(double Speed, double VPerp, double Side, double Limit, double HangMs = 0, double Euro = 0, double Dist = 0, bool Hook = false);

/// <summary>
/// What a ball let go at the rim pays for, in inches at the rim. Lat and Dep are the scatter across and along; the
/// three parts are what it is made of: the floor nothing takes away, where the ball was held and how long it was
/// hung on to and how far out it was let go, and speed (parts[0..2] in the JavaScript). Limit is the one given.
/// </summary>
public readonly record struct FinishCost(double Lat, double Dep, double FloorPart, double HandlingPart, double SpeedPart, double Limit);

/// <summary>
/// One defender's arm as plain numbers, which can be kept or sent; <see cref="Situation.HandPath"/> turns it into the
/// moving arm.
/// </summary>
/// <param name="R">The hand's radius, ft.</param>
/// <param name="Hx">Where the hand is at the release.</param>
/// <param name="Hy">Where the hand is at the release.</param>
/// <param name="Vx">The defender's velocity, which carries the arm.</param>
/// <param name="Vy">The defender's velocity, which carries the arm.</param>
/// <param name="Z0">The hand's height with no jump.</param>
/// <param name="JumpStart">s after the release that their jump starts (negative: already in the air), or null for no jump.</param>
/// <param name="Sx">The shoulder.</param>
/// <param name="Sy">The shoulder.</param>
/// <param name="Sz">The shoulder's height with no jump.</param>
/// <param name="Jh">How high their jump lifts the hand, ft.</param>
/// <param name="I">Which of the defenders given this is.</param>
public readonly record struct HandSpec(
    double R, double Hx, double Hy, double Vx, double Vy, double Z0, double? JumpStart,
    double Sx, double Sy, double Sz, double Jh = Situ.HandJump, int I = -1);

public static class Situation
{
    /// <summary>The rim's spot on the floor in a basket's own view, which is the one rim the JavaScript knows.</summary>
    public static readonly Vec2 Rim = Basket.LocalRim;

    // A value not given (0 or NaN, which is what the JavaScript's `v || fallback` lets through) is the fallback.
    static double Or(double v, double fallback) => v == 0 || double.IsNaN(v) ? fallback : v;

    // ---------- Geometry ----------

    /// <summary>The shot line from p to the rim. On the rim itself the distance is a thousandth of a foot, never nothing.</summary>
    public static ShotLine Frame(Vec2 p, Vec2 rim)
    {
        double dx = rim.X - p.X, dy = rim.Y - p.Y, dist = Or(JsMath.Hypot(dx, dy), 0.001);
        var u = new Vec2(dx / dist, dy / dist);
        return new ShotLine(dist, u, new Vec2(-u.Y, u.X));
    }
    public static ShotLine Frame(in ShooterView p, Vec2 rim) => Frame(p.Pos, rim);

    /// <summary>
    /// Whether a shot from p is a three: beyond 22 ft either side of the rim in the corners (up to 14.2 ft from the
    /// baseline), beyond 23.75 ft from the rim above them. p is in the rim's own view, its baseline at y = 0.
    /// </summary>
    public static bool IsThree(Vec2 p, Vec2 rim)
    {
        if (p.Y <= 14.2) return Math.Abs(p.X - rim.X) >= 22;
        return JsMath.Hypot(p.X - rim.X, p.Y - rim.Y) >= 23.75;
    }

    // ---------- Context: what would a jump from here be? ----------

    /// <summary>
    /// What a jump from here would be. A dunk is not one of the answers: it is a finish let go with the hand over the
    /// rim, which only the jump itself decides.
    /// </summary>
    public static ShotRead ShotContext(in ShooterView p, in HoldView hold, Vec2 rim)
    {
        ShotLine f = Frame(p, rim);
        double vAlong = p.Vx * f.U.X + p.Vy * f.U.Y;
        if (hold.State == HoldState.Pivot)
        {
            // stepping through toward the rim with the free foot is a finish; otherwise it's a set shot
            Vec2 ex = hold.Pivot is Vec2 pivot ? new Vec2(hold.Free.X - pivot.X, hold.Free.Y - pivot.Y) : new Vec2(0, 0);
            double el = Or(JsMath.Hypot(ex.X, ex.Y), 1);
            bool through = hold.Ext > Situ.StepThroughExt && (ex.X * f.U.X + ex.Y * f.U.Y) / el > 0.5 && f.Dist <= Situ.StepThroughRange;
            return f.Dist <= Situ.CloseRange || through
                ? new ShotRead(ShotKind.Layup, through ? "Step-through finish" : "")
                : new ShotRead(ShotKind.Jumper, "");
        }
        bool driving = vAlong >= Situ.DriveSpeed || hold.State == HoldState.Steps;   // gather steps are always going somewhere
        // going up early on a drive = floater; keep driving and go up late = layup
        // gather steps are a move to the rim, so going up out of them is a finish from further out
        double layupRange = hold.State == HoldState.Steps ? Situ.StepsLayupRange : Situ.LayupRange;
        bool attack = f.Dist <= Situ.CloseRange || (driving && f.Dist <= layupRange);
        if (!attack) return new ShotRead(driving && f.Dist <= Situ.FloaterRange ? ShotKind.Floater : ShotKind.Jumper, "");
        return new ShotRead(ShotKind.Layup, "");
    }

    // ---------- Contests ----------

    /// <summary>
    /// Several defenders combine as c = 1 - prod(1 - ci); the other fields are the strongest one's (the first of
    /// them, if several are as strong).
    /// </summary>
    public static Contest Combine(IEnumerable<Contest> list)
    {
        double keep = 1;
        Contest top = Contest.None;
        foreach (Contest x in list) { keep *= 1 - x.C; if (x.C > top.C) top = x; }
        return top with { C = 1 - keep };
    }

    /// <summary>
    /// How a defender's hand sits against the ball, against two anchors: their reach and jump, less the shooter's
    /// release, each as far from the anchor's as the bodies are. 1 between two of a size.
    /// </summary>
    public static double OverK(in ShooterView p, in DefenderView def)
    {
        double over = Or(def.ReachD, 0) + Or(def.JumpD, 0) * Or(def.H, 0) - Or(p.ReachD, 0) - Or(p.ShotJumpD, 0) * Or(p.H, 0);
        return Num.Clamp(1 + over / Situ.OverFt, Situ.OverKMin, Situ.OverKMax);
    }

    /// <summary>One defender's contest of a jumper along the shot line f.</summary>
    public static Contest JumperContestOne(in ShooterView p, in ShotLine f, in DefenderView def)
    {
        double tx = def.X - p.X, ty = def.Y - p.Y, d = Or(JsMath.Hypot(tx, ty), 0.001);
        double cos = (tx * f.U.X + ty * f.U.Y) / d;
        double prox = Math.Pow(Num.Clamp((5 - d) / 3.5, 0, 1), 1.5);
        double inline = 0.25 + 0.75 * Num.Clamp(cos, 0, 1);
        double closing = Num.Clamp((def.Vx * (-tx) + def.Vy * (-ty)) / d / 12, 0, 1);
        double handF = 0.35 + 0.65 * Math.Max(def.Hand, def.H) * (def.Land > 0 ? 0.3 : 1);   // just landed off a jump: can't get a hand up
        return new Contest(Num.Clamp(prox * inline * handF * (0.85 + 0.35 * closing) * def.Len * OverK(p, def), 0, 1), cos, d, JsMath.Hypot(def.Vx, def.Vy), 0);
    }

    /// <summary>How contested a jumper from p is by these defenders.</summary>
    public static Contest JumperContest(in ShooterView p, IReadOnlyList<DefenderView> defs, Vec2 rim)
    {
        ShotLine f = Frame(p, rim);
        var each = new Contest[defs.Count];
        for (int i = 0; i < each.Length; i++) each[i] = JumperContestOne(p, f, defs[i]);
        return Combine(each);
    }

    /// <summary>One defender's contest of a floater along the shot line f.</summary>
    public static Contest FloaterContestOne(in ShooterView p, in ShotLine f, in DefenderView def)
    {
        double tx = def.X - p.X, ty = def.Y - p.Y, d = Or(JsMath.Hypot(tx, ty), 0.001);
        double cos = (tx * f.U.X + ty * f.U.Y) / d;
        double prox = Math.Pow(Num.Clamp((4 - d) / 2.5, 0, 1), 1.5);   // the arc clears anyone more than ~4 ft away
        double inline = 0.25 + 0.75 * Num.Clamp(cos, 0, 1);
        double handF = 0.35 + 0.65 * Math.Max(def.Hand, def.H) * (def.Land > 0 ? 0.3 : 1);   // just landed off a jump: can't get a hand up
        return new Contest(Num.Clamp(prox * inline * handF * def.Len * OverK(p, def), 0, 1), cos, d, JsMath.Hypot(def.Vx, def.Vy), 0);
    }

    /// <summary>How contested a floater from p is by these defenders.</summary>
    public static Contest FloaterContest(in ShooterView p, IReadOnlyList<DefenderView> defs, Vec2 rim)
    {
        ShotLine f = Frame(p, rim);
        var each = new Contest[defs.Count];
        for (int i = 0; i < each.Length; i++) each[i] = FloaterContestOne(p, f, defs[i]);
        return Combine(each);
    }

    /// <summary>A clean look: nobody within ~8 ft, feet set, not a fade. Ramps in from 5 ft and from 3 ft/s.</summary>
    public static double CleanLook(in ShooterView p, IReadOnlyList<DefenderView> defs, bool fade, double moveSpeed)
    {
        if (fade) return 0;
        double dmin = 99;
        for (int i = 0; i < defs.Count; i++) dmin = Math.Min(dmin, JsMath.Hypot(defs[i].X - p.X, defs[i].Y - p.Y));
        return Num.Clamp((dmin - 5) / 3, 0, 1) * Num.Clamp((3 - moveSpeed) / 2, 0, 1);
    }

    // ---------- Finishing scatter ----------

    /// <summary>
    /// What a ball let go at the rim pays for, in inches at the rim: the floor nothing takes away; where the ball was
    /// held and how long it was hung on to and how far out it was let go; speed.
    /// </summary>
    public static FinishCost FinishScatter(in FinishInput s)
    {
        double r = Situ.FinishFloor, limit = s.Limit;
        double sp = 0.35 * Math.Max(0, s.Speed - limit);
        double vp = Num.Clamp(s.VPerp / 6, -1, 1);
        // the ball held across your momentum, held out wide, euro footwork
        double turn = 2.2 * Math.Max(0, -s.Side * vp) + (s.Hook ? Situ.HookSide : 0.8) * Math.Abs(s.Side) + 0.6 * Or(s.Euro, 0);
        double hang = 0.9 * Or(s.HangMs, 0) / 100;
        double outD = s.Hook ? Situ.HookFarIn * Math.Max(0, Or(s.Dist, 0) - Situ.HookNear) : Situ.FinishFarIn * Math.Max(0, Or(s.Dist, 0) - Situ.FinishNear);
        double lat = Math.Sqrt(r * r + sp * sp + turn * turn + hang * hang + outD * outD);
        return new FinishCost(lat, lat * 1.2, r, JsMath.Hypot(turn, hang, outD), sp, limit);
    }

    // ---------- Hands ----------
    // Defenders' arms during the ball's flight, for Physics.SimulateShot.
    // An arm is a fixed length from the shoulder, so a hand cannot be both far out and high: reaching `reach` ft toward
    // the ball puts the hand sqrt(ARM^2 - reach^2) above the shoulder, against the full ARM when it goes straight up.
    // The hand is carried by the defender's motion, and rises with any jump in progress or already scheduled.

    /// <summary>
    /// Each defender's arm as plain numbers, for those within Situ.HandRange of p. Each spec's I says which of defs it is.
    /// </summary>
    /// <param name="p">Where the shooter is, which is what a hand reaches toward.</param>
    /// <param name="defs">The defenders.</param>
    /// <param name="shotT">ms into the shooter's motion, or null if nobody is shooting.</param>
    /// <param name="allOwn">Every defender's hand is where they put it (their HandSpot), if they have put it anywhere.</param>
    /// <param name="own">
    /// The one defender, by place in defs, whose hand is where they put it; -1 for none. The others reach toward p.
    /// (The JavaScript's one `own` argument is these two: true, or the defender.)
    /// </param>
    public static List<HandSpec> HandSpecs(Vec2 p, IReadOnlyList<DefenderView> defs, double? shotT, bool allOwn = false, int own = -1)
    {
        var specs = new List<HandSpec>();
        for (int i = 0; i < defs.Count; i++)
        {
            DefenderView d = defs[i];
            double dist = JsMath.Hypot(d.X - p.X, d.Y - p.Y);
            if (dist > Situ.HandRange) continue;
            double dx = p.X - d.X, dy = p.Y - d.Y, reach = (0.85 + 0.75 * Math.Max(d.Hand, d.H)) * Or(d.ReachK, 1);
            if ((allOwn || i == own) && d.HandSpot is Vec2 spot) { dx = spot.X - d.X; dy = spot.Y - d.Y; reach = JsMath.Hypot(dx, dy); }
            double dl = Or(JsMath.Hypot(dx, dy), 1);
            double arm = Or(d.Arm, Situ.Arm);
            reach = Math.Min(reach, arm * 0.95);
            double up = Math.Max(d.Hand, d.JumpT >= 0 ? 1 : 0), shoulder = d.Stand - arm;
            double z0 = Situ.HandLow + Or(d.ReachD, 0) + (shoulder + Math.Sqrt(arm * arm - reach * reach) - Situ.HandLow - Or(d.ReachD, 0)) * up;
            double? jumpStart = d.JumpT >= 0 ? -d.JumpT : (d.JumpAt is double jumpAt && shotT is double t ? Math.Max(0, (jumpAt - t) / 1000) : null);
            specs.Add(new HandSpec(Situ.HandR, d.X + dx / dl * reach, d.Y + dy / dl * reach, d.Vx, d.Vy, z0, jumpStart, d.X, d.Y, shoulder,
                (Situ.HandJump + Or(d.JumpD, 0)) * d.Effort, i));
        }
        return specs;
    }

    /// <summary>The moving arm a spec describes, for the physics: where the hand and the shoulder are t seconds after the release.</summary>
    public static Hand HandPath(HandSpec s) => new(t =>
    {
        if (t > Situ.ArmFor) return null;                              // a ball that comes back out later is a loose ball, not a block
        double tt = Math.Min(t, 0.35), jt = s.JumpStart is double start ? t - start : -1;
        double up = jt >= 0 && jt < Situ.JumpT ? s.Jh * JsMath.Sin(Math.PI * jt / Situ.JumpT) : 0;
        return new HandPoint(s.Hx + s.Vx * tt, s.Hy + s.Vy * tt, s.Z0 + up, new Vec3(s.Sx + s.Vx * tt, s.Sy + s.Vy * tt, s.Sz + up));
    }, s.R);

    /// <summary>The moving arms of the defenders within reach of p: HandSpecs, each through HandPath.</summary>
    public static List<Hand> HandPaths(Vec2 p, IReadOnlyList<DefenderView> defs, double? shotT, bool allOwn = false, int own = -1) =>
        HandSpecs(p, defs, shotT, allOwn, own).ConvertAll(HandPath);
}
