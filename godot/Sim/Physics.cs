namespace Basketball.Sim;

// Shot physics. Mirrors sim/physics.js, operation for operation, so the same launch gives the same flight.
// Pure and deterministic: the same launch always produces the same path.
// Units: feet, seconds. x/y on the court (y = 0 is the baseline), z up. One basket, with the rim at (25, 5.25).

/// <summary>Where a shot leaves the hand, and how fast.</summary>
public record Launch(Vec3 Pos, Vec3 Vel);

/// <summary>
/// Where a defender's hand is at one moment. <see cref="From"/>, if given, is the shoulder, and the arm is a rod
/// between the two.
/// </summary>
public readonly record struct HandPoint(double X, double Y, double Z, Vec3? From = null)
{
    public Vec3 P => new(X, Y, Z);
}

/// <summary>
/// A defender's hand: a sphere of radius <see cref="R"/> at At(t), t being seconds into the ball's flight.
/// At may give nothing, for a time when the arm is no longer in the shot. A radius of 0 means the usual 0.35 ft.
/// </summary>
public sealed record Hand(Func<double, HandPoint?> At, double R = 0.35);

public enum ContactType { Rim, Board, Floor, Hand, Goaltend }

/// <summary>One thing the ball came off: where, when, and its speed before and after.</summary>
public sealed class Contact
{
    public ContactType Type { get; init; }
    public double T { get; init; }
    public double X { get; init; }
    public double Y { get; init; }
    public double Z { get; init; }
    public double Before { get; init; }
    /// <summary>Speed after the touch. A touch that lasts several steps keeps this up to date.</summary>
    public double After { get; internal set; }
    /// <summary>For the backboard: whether it was the back face.</summary>
    public bool Back { get; init; }
}

public readonly record struct PathPoint(double T, double X, double Y, double Z);

public sealed record ShotOptions
{
    /// <summary>Defenders' hands. The index of a hand here is what <see cref="ShotResult.TouchBy"/> names.</summary>
    public IReadOnlyList<Hand>? Hands { get; init; }
    /// <summary>Stop as soon as the outcome is decided, instead of following the ball to the floor.</summary>
    public bool Quick { get; init; }
    /// <summary>Longest flight to follow, s. Physics.TMax if not given.</summary>
    public double? TMax { get; init; }
    /// <summary>Bounces on the floor before the flight is over. 2 if not given.</summary>
    public int? FloorBounces { get; init; }
}

/// <summary>
/// A whole shot: the path (every ~10 ms), the contact log, and the outcome.
///   Blocked   a defender's arm changed the ball's course by a lot, and it did not go in
///   Tipped    an arm touched it, but lightly: it carried on, off line. It may still have gone in
///   TouchT, TouchBy   when an arm first touched it, and which of the hands it was
/// </summary>
public sealed record ShotResult(
    IReadOnlyList<PathPoint> Path, IReadOnlyList<Contact> Contacts, bool Made, double? MadeAt, bool Blocked, bool Tipped,
    bool Goaltend, double? TouchT, int? TouchBy, string Label);

/// <summary>The ball is into the rim: the closest point on the ring, the way out, and how deep.</summary>
public readonly record struct RimHit(Vec3 P, Vec3 N, double Depth);

/// <summary>The ball is into a face of the backboard: the way out, how deep, and whether it is the back face.</summary>
public readonly record struct BoardHit(Vec3 N, double Depth, bool Back);

/// <summary>
/// The ball is into a defender's arm: the point on the arm, the way out, how deep, how far along the arm from the
/// shoulder (0) to the hand (1), and how fast that part of the arm is moving.
/// </summary>
public readonly record struct ArmHit(Vec3 P, Vec3 N, double Depth, double U, Vec3 V);

public static class Physics
{
    public const double G = 32.17;

    /// <summary>The rim: 18 in inner diameter, 5/8 in tube.</summary>
    public static class Rim
    {
        public const double X = 25, Y = 5.25, Z = 10.0, R = 0.75, Tube = 0.026;
        public static Vec3 Center => new(X, Y, Z);
    }

    /// <summary>The backboard: front face 15 in behind rim center; the back face is Thick behind that.</summary>
    public static class Board
    {
        public const double Y = 4.0, X0 = 22, X1 = 28, Z0 = 9.5, Z1 = 13.0, Thick = 0.12;
    }

    public const double BallR = 0.39;                              // 4.7 in
    public const double ERim = 0.6, MuRim = 0.3;                   // starting values, to tune
    public const double EBoard = 0.75, MuBoard = 0.2;
    public const double EFloor = 0.75, MuFloor = 0.1;
    public const double Dt = 0.001, DtNear = 0.0005, DtFar = 0.01; // finer steps near the rim, big ones far from it
    public const double TMax = 3.5;
    public const double NetDepth = 0.6;                            // make confirmed this far below the rim, still inside
    // A ball that has all but stopped bouncing on the rim or the glass is resting on it, and a ball at rest on a
    // slope rolls: RestV is how gently it has to be touching (ft/s into the surface), RollDrag how fast a roll
    // dies away (per second). StillV and StillT are when a ball that has stopped anyway is called at rest.
    public const double RestV = 0.5, RollDrag = 0.5, StillV = 0.05, StillT = 0.5;
    // a defender's arm: a hand gives when the ball hits it, so the ball keeps little of the speed it had into it
    public const double EHand = 0.2, MuHand = 0.3;
    public const double ArmR = 0.17;                               // half the thickness of a forearm, ft
    public const double BlockTakes = 0.4;                          // a touch that changes the ball's velocity by this share of its speed is a block; less is a tip

    public static class Labels
    {
        public const string Blocked = "Blocked", Goaltending = "Goaltending", Swish = "Swish", Bank = "Bank",
            InOffTheRim = "In off the rim", Airball = "Airball", OffTheGlass = "Off the glass",
            OffTheBackOfTheBackboard = "Off the back of the backboard", InAndOut = "In and out",
            FrontRim = "Front rim", BackIron = "Back iron", OffTheSide = "Off the side";
    }

    /// <summary>A vector's length, as the JavaScript measures it (Math.hypot).</summary>
    public static double Len(Vec3 a) => JsMath.Hypot(a.X, a.Y, a.Z);

    /// <summary>Bounce off a surface with outward normal n: restitution on the normal part, Coulomb friction on the rest.</summary>
    public static Vec3 Bounce(Vec3 vel, Vec3 n, double e, double mu)
    {
        double vn = vel.Dot(n);
        if (vn >= 0) return vel;                                   // already separating
        Vec3 velN = n * vn, velT = vel - velN;
        double tl = Len(velT);
        double jn = -(1 + e) * vn;                                 // normal impulse per unit mass
        double tScale = tl > 1e-9 ? Math.Max(0, 1 - mu * jn / tl) : 0;   // friction can stop sliding, never reverse it
        return velT * tScale + velN * -e;
    }

    /// <summary>
    /// Resting on a surface with outward normal n: nothing bounces, and what is left of the velocity runs along the
    /// surface. Friction does not hold a ball on a slope as it would a block; it turns sliding into rolling. So
    /// gravity carries the ball off whichever way the surface tilts, and only the roll's own drag slows it.
    /// </summary>
    public static Vec3 Roll(Vec3 vel, Vec3 n, double dt)
    {
        double vn = vel.Dot(n);
        return (vel - n * vn) * JsMath.Exp(-RollDrag * dt);
    }

    /// <summary>Whether the ball is moving into the surface, but barely.</summary>
    public static bool Touches(Vec3 vel, Vec3 n)
    {
        double vn = vel.Dot(n);
        return vn < 0 && vn > -RestV;
    }

    /// <summary>Ideal launch speed through `target` from `from` at elevation `elev` (radians). Null if unreachable.</summary>
    public static double? IdealSpeed(Vec3 from, Vec3 target, double elev)
    {
        double d = JsMath.Hypot(target.X - from.X, target.Y - from.Y), dz = target.Z - from.Z;
        double cos = JsMath.Cos(elev);
        double denom = 2 * (cos * cos) * (d * JsMath.Tan(elev) - dz);
        return denom > 0 ? Math.Sqrt(G * d * d / denom) : null;
    }

    /// <summary>
    /// Build a launch velocity: speed, elevation (radians), and a horizontal heading toward `target`
    /// rotated by `azimuthOffset` (radians, positive = to the shooter's right).
    /// </summary>
    public static Vec3 LaunchVelocity(Vec3 from, Vec3 target, double speed, double elev, double azimuthOffset = 0)
    {
        // with y growing away from the baseline, the shooter's right is +angle
        double h = JsMath.Atan2(target.Y - from.Y, target.X - from.X) + azimuthOffset;
        return new Vec3(JsMath.Cos(h) * JsMath.Cos(elev) * speed, JsMath.Sin(h) * JsMath.Cos(elev) * speed, JsMath.Sin(elev) * speed);
    }

    public static RimHit? RimContact(Vec3 c)
    {
        double dx = c.X - Rim.X, dy = c.Y - Rim.Y, hl = JsMath.Hypot(dx, dy);
        double ux = hl > 1e-9 ? dx / hl : 1, uy = hl > 1e-9 ? dy / hl : 0;
        var p = new Vec3(Rim.X + ux * Rim.R, Rim.Y + uy * Rim.R, Rim.Z);   // closest point on the ring
        Vec3 d = c - p;
        double dist = Len(d), reach = BallR + Rim.Tube;
        if (dist >= reach) return null;
        return new RimHit(p, d * (1 / (dist != 0 ? dist : 1e-9)), reach - dist);
    }

    /// <summary>
    /// The backboard has two faces. Which one a ball is on is the side of the board's middle its center is on, and
    /// each face pushes out its own way, so a ball thrown at the back of the board comes off the back.
    /// </summary>
    public static BoardHit? BoardContact(Vec3 c)
    {
        if (c.X < Board.X0 || c.X > Board.X1 || c.Z < Board.Z0 || c.Z > Board.Z1) return null;   // edges ignored for now
        if (c.Y >= Board.Y - Board.Thick / 2)
            return c.Y - BallR >= Board.Y ? null : new BoardHit(new Vec3(0, 1, 0), Board.Y + BallR - c.Y, false);
        double back = Board.Y - Board.Thick;
        return c.Y + BallR <= back ? null : new BoardHit(new Vec3(0, -1, 0), c.Y + BallR - back, true);
    }

    /// <summary>
    /// Where the ball at c touches a defender's arm at time t, if it does.
    /// Returns the outward normal, how deep the ball is in, and how fast that part of the arm is moving.
    /// </summary>
    public static ArmHit? ArmContact(Vec3 c, Hand hand, double t)
    {
        HandPoint? at = hand.At(t);
        if (at is not HandPoint H) return null;
        Vec3? S = H.From;
        double rH = hand.R != 0 && !double.IsNaN(hand.R) ? hand.R : 0.35;
        bool found = false;
        Vec3 bestP = default, bestN = default;
        double bestDepth = 0, bestU = 0;
        void TryAt(Vec3 q, double rad, double u)
        {
            Vec3 d = c - q;
            double dist = Len(d), depth = BallR + rad - dist;
            if (depth > 0 && (!found || depth > bestDepth))
            {
                found = true; bestP = q; bestN = d * (1 / (dist != 0 ? dist : 1e-9)); bestDepth = depth; bestU = u;
            }
        }
        TryAt(H.P, rH, 1);
        if (S is Vec3 s)
        {
            Vec3 a = H.P - s;
            double aa = a.Dot(a);
            double u = Math.Max(0, Math.Min(1, (c - s).Dot(a) / (aa != 0 ? aa : 1e-9)));
            TryAt(s + a * u, ArmR, u);
        }
        if (!found) return null;
        // how fast that part of the arm is moving: where it was a moment ago
        const double dt = 0.002;
        HandPoint H0 = hand.At(t - dt) ?? H;
        Vec3 q0 = H0.From is Vec3 s0 ? s0 + (H0.P - s0) * bestU : H0.P;
        Vec3 v = (bestP - q0) * (1 / dt);
        return new ArmHit(bestP, bestN, bestDepth, bestU, v);
    }

    /// <summary>Simulate a whole shot.</summary>
    public static ShotResult SimulateShot(Launch launch, ShotOptions? opts = null)
    {
        opts ??= new ShotOptions();
        Vec3 c = launch.Pos, vel = launch.Vel;
        double t = 0;
        var path = new List<PathPoint> { new(t, c.X, c.Y, c.Z) };
        var contacts = new List<Contact>();
        bool wentIn = false, made = false, goaltend = false;
        double? madeAt = null;
        double sinceSample = 0;
        int floorBounces = 0;
        // the ball's velocity before an arm first touched it, and after it last did
        bool touched = false;
        double touchT = 0;
        int touchBy = 0;
        Vec3 touchV0 = default, touchV1 = default;
        double still = 0;                                          // s the ball has been motionless off the floor
        bool rolling = false;                                      // whether it is rolling along the rim
        IReadOnlyList<Hand> hands = opts.Hands ?? Array.Empty<Hand>();
        double tMax = opts.TMax ?? TMax;
        int maxFloorBounces = opts.FloorBounces ?? 2;
        while (t < tMax)
        {
            double hR = JsMath.Hypot(c.X - Rim.X, c.Y - Rim.Y);
            bool nearRim = hR < 2 && Math.Abs(c.Z - Rim.Z) < 1.5;
            bool byBoard = Math.Abs(c.Y - Board.Y) < 1 && c.X > Board.X0 - 0.5 && c.X < Board.X1 + 0.5;
            bool far = hR > 3.2 && c.Z > 1.5 && !byBoard;           // nothing to hit out here: take big steps
            double dt = nearRim ? DtNear : far ? DtFar : Dt;
            double prevZ = c.Z;
            c = new Vec3(c.X + vel.X * dt, c.Y + vel.Y * dt, c.Z + vel.Z * dt - 0.5 * G * dt * dt);   // exact free flight
            vel = new Vec3(vel.X, vel.Y, vel.Z - G * dt);
            t += dt;

            RimHit? rc = RimContact(c);
            if (rc is RimHit rim)
            {
                double before = Len(vel);
                c = c + rim.N * rim.Depth;
                bool resting = Touches(vel, rim.N);
                Contact? last = contacts.Count > 0 ? contacts[^1] : null;
                vel = resting ? Roll(vel, rim.N, dt) : Bounce(vel, rim.N, ERim, MuRim);
                // the log is of bounces: rolling along the rim is part of the touch that began it, and a bounce after a roll is a new one
                if (resting) rolling = true;
                else if (rolling || last is null || last.Type != ContactType.Rim || t - last.T > 0.02)
                {
                    rolling = false;
                    contacts.Add(new Contact { Type = ContactType.Rim, T = t, X = rim.P.X, Y = rim.P.Y, Z = rim.P.Z, Before = before, After = Len(vel) });
                }
                else last.After = Len(vel);
            }
            BoardHit? bc = BoardContact(c);
            if (bc is BoardHit board && vel.Y * board.N.Y < 0)       // moving into the face it is on
            {
                double before = Len(vel);
                c = c + board.N * board.Depth;
                bool leaning = Touches(vel, board.N);
                vel = leaning ? Roll(vel, board.N, dt) : Bounce(vel, board.N, EBoard, MuBoard);
                // leaning on the glass is not a bounce
                if (!leaning) contacts.Add(new Contact { Type = ContactType.Board, T = t, X = c.X, Y = Board.Y, Z = c.Z, Before = before, After = Len(vel), Back = board.Back });
            }
            // arms: a touch on the way down over the rim is goaltending (counts as a make). Any other touch is a collision
            // with something soft that may be moving: the ball loses nearly all the speed it had into the arm and keeps the
            // rest, so a square hit stops it and a graze only turns it a little.
            if (hands.Count > 0 && !made)
            {
                for (int i = 0; i < hands.Count; i++)
                {
                    if (ArmContact(c, hands[i], t) is not ArmHit k) continue;
                    double before = Len(vel);
                    if (!touched && vel.Z < 0 && c.Z > Rim.Z && JsMath.Hypot(c.X - Rim.X, c.Y - Rim.Y) < 1.6)
                    {
                        goaltend = true; made = true; madeAt = t;
                        contacts.Add(new Contact { Type = ContactType.Goaltend, T = t, X = k.P.X, Y = k.P.Y, Z = k.P.Z, Before = before, After = before });
                        break;
                    }
                    if (!touched) { touched = true; touchT = t; touchBy = i; touchV0 = vel; }
                    c = c + k.N * k.Depth;
                    vel = Bounce(vel - k.V, k.N, EHand, MuHand) + k.V;
                    touchV1 = vel;
                    Contact? last = contacts.Count > 0 ? contacts[^1] : null;
                    if (last is not null && last.Type == ContactType.Hand && t - last.T < 0.05) last.After = Len(vel);
                    else contacts.Add(new Contact { Type = ContactType.Hand, T = t, X = k.P.X, Y = k.P.Y, Z = k.P.Z, Before = before, After = Len(vel) });
                    break;
                }
            }
            // make detection: down through the rim plane with the center inside the ring, then on into the net
            double hl = JsMath.Hypot(c.X - Rim.X, c.Y - Rim.Y);
            if (prevZ >= Rim.Z && c.Z < Rim.Z && vel.Z < 0) wentIn = hl < Rim.R;
            if (wentIn && c.Z > Rim.Z) wentIn = false;               // popped back out
            if (!made && wentIn && c.Z <= Rim.Z - NetDepth && hl < Rim.R)
            {
                made = true; madeAt = t;
                vel = vel * 0.3;                                    // the net takes the pace off
            }
            if (c.Z - BallR < 0)
            {
                c = new Vec3(c.X, c.Y, BallR);
                double before = Len(vel);
                vel = Bounce(vel, new Vec3(0, 0, 1), EFloor, MuFloor);
                contacts.Add(new Contact { Type = ContactType.Floor, T = t, X = c.X, Y = c.Y, Z = 0, Before = before, After = Len(vel) });
                if (++floorBounces >= maxFloorBounces) break;
            }
            if (opts.Quick && (made || (c.Z < Rim.Z - 1.5 && vel.Z < 0))) break;   // outcome decided: stop early
            // a ball that has come to a stop up there, wedged or perfectly balanced, is not coming down: the flight is over
            still = (rc is not null || bc is not null) && Len(vel) < StillV ? still + dt : 0;
            if (still >= StillT) break;
            sinceSample += dt;
            if (sinceSample >= 0.01) { path.Add(new PathPoint(t, c.X, c.Y, c.Z)); sinceSample = 0; }
        }
        path.Add(new PathPoint(t, c.X, c.Y, c.Z));
        double v0Len = touched ? Len(touchV0) : 0;
        double turned = touched ? Len(touchV1 - touchV0) / (v0Len != 0 ? v0Len : 1e-9) : 0;
        bool blocked = !made && turned >= BlockTakes, tipped = touched && !goaltend && !blocked;
        string label = blocked ? Labels.Blocked : LabelFor(launch, contacts.Where(k => k.Type != ContactType.Hand).ToList(), made, madeAt);
        return new ShotResult(path, contacts, made, madeAt, blocked, tipped, goaltend, touched ? touchT : null, touched ? touchBy : null, label);
    }

    /// <summary>What to call a shot, from what it touched (arms left out) and whether it went in.</summary>
    public static string LabelFor(Launch launch, IReadOnlyList<Contact> contacts, bool made, double? madeAt)
    {
        var early = contacts.Where(k => k.Type != ContactType.Floor && (madeAt is null || k.T <= madeAt)).ToList();
        if (contacts.Any(k => k.Type == ContactType.Goaltend)) return Labels.Goaltending;
        if (made)
        {
            if (early.Count == 0) return Labels.Swish;
            return early[0].Type == ContactType.Board ? Labels.Bank : Labels.InOffTheRim;
        }
        var hits = contacts.Where(k => k.Type != ContactType.Floor).ToList();
        if (hits.Count == 0) return Labels.Airball;
        Contact first = hits[0];
        if (first.Type == ContactType.Board) return first.Back ? Labels.OffTheBackOfTheBackboard : Labels.OffTheGlass;
        // which part of the rim: along the shot's horizontal direction
        double ux = Rim.X - launch.Pos.X, uy = Rim.Y - launch.Pos.Y, ul = JsMath.Hypot(ux, uy);
        if (ul == 0) ul = 1;
        double along = ((first.X - Rim.X) * ux + (first.Y - Rim.Y) * uy) / ul / Rim.R;
        int rimHits = hits.Count(k => k.Type == ContactType.Rim);
        if (rimHits >= 2) return Labels.InAndOut;
        if (along < -0.5) return Labels.FrontRim;
        if (along > 0.5) return Labels.BackIron;
        return Labels.OffTheSide;
    }
}
