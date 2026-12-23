namespace Basketball.Sim;

public enum FxKind { Text, Ring }

/// <summary>Something that floats up and fades: a word, or the ring round the rim on a make. At is where on the court, or null for over the rim.</summary>
public sealed class FloatingText
{
    internal FloatingText(FxKind kind, string text, Vec2? at) { Kind = kind; Text = text; At = at; }
    public FxKind Kind { get; }
    public string Text { get; }
    /// <summary>s since it appeared. It is gone at 1.1.</summary>
    public double Age { get; internal set; }
    public Vec2? At { get; }
}

/// <summary>
/// What a shot meter shows, in ms after the press: the release Line with Perfect either side of it and Assist of free
/// error beyond that, on a bar from 0 to Max (the feet come down), with Load (the feet leave) and Top (the top of the
/// jump) marked. Up: in the air with the ball, and T is now. Otherwise it is the after-image of a release: T is when
/// the ball was let go, Error how far off the line that was, and Fade how much of it is left, 1 to 0.
/// Near is how much of the shot is a finish, 0 to 1: at 1 there is no line to hit, and past Top is a hang.
/// </summary>
public readonly record struct MeterReading(bool Up, double Line, double Perfect, double Assist, double Near, double Load, double Top, double Max, double T, double Error, double Fade, bool Quick);

// What a renderer asks: where things are, on the court, now. None of it changes the game.
public sealed partial class Game
{
    void Say(string text, Player? at = null) => _fx.Add(new FloatingText(FxKind.Text, text, at?.Position));
    void SayAt(string text, Vec2? court) => _fx.Add(new FloatingText(FxKind.Text, text, court));

    /// <summary>Everything floating: words and rings.</summary>
    public IReadOnlyList<FloatingText> Effects => _fx;
    /// <summary>The floating words.</summary>
    public IEnumerable<FloatingText> Texts => _fx.Where(o => o.Kind == FxKind.Text);

    /// <summary>A name for the last thing done with the ball, by whoever has it or had it last. Each player has their own (Player.LastMove).</summary>
    public string LastMove => Ball.Last.LastMove;
    /// <summary>How the last shot was resolved, or null before any.</summary>
    public LastShot? LastShot => Last;

    /// <summary>
    /// Where the ball is, on the court, whatever it is doing: in the hands, on the dribble (with its bounce), in the
    /// air on a shot or a pass, loose, or lying where it stopped. All real heights.
    /// </summary>
    public Vec3? BallPosition
    {
        get
        {
            Basket k;
            Vec3 On(double x, double y, double z) { Vec2 c = k.ToCourt(new Vec2(x, y)); return new Vec3(c.X, c.Y, z); }
            if (Ball.Free is FreeBall free) { k = free.Basket; PathPoint p = free.Now; return On(p.X, p.Y, Math.Max(Physics.BallR, p.Z)); }
            if (Ball.Owner is Player o)
            {
                k = o.Basket;
                if (o.Shot.State == ShotPhase.Shooting) { AirBallSpot b = AirBall(o); return On(b.X, b.Y, b.Z); }
                if (o.Shot.State == ShotPhase.Idle && BallFree())
                {
                    BallSpot b = o.Hold.State == HoldState.None ? DribbleBallPos(o) : HeldBallPos(o);
                    return On(b.X, b.Y, Math.Max(Physics.BallR, b.H));
                }
            }
            if (Ball.Flight is not BallFlight f) return null;
            k = f.Basket;
            switch (f.Phase)
            {
                case BallPhase.Path: { PathPoint p = PathAt(f, f.T); return On(p.X, p.Y, Math.Max(Physics.BallR, p.Z)); }
                case BallPhase.Bounce: return On(f.Bx, f.By, Physics.BallR + 3 * Math.Abs(JsMath.Sin(f.T * 7)) * (1 - f.T));
                case BallPhase.Drop: return On(Rim.X, Rim.Y, Math.Max(Physics.BallR, Physics.Rim.Z - f.T * 20));
                default: { double t = f.T / f.Dur; return On(f.Sx + (f.Tx - f.Sx) * t, f.Sy + (f.Ty - f.Sy) * t, Math.Max(Physics.BallR, 4 * f.Hmax * t * (1 - t))); }
            }
        }
    }

    // Which way a body faces, as a direction in its basket's view. With the ball, the way the game has it facing. In
    // the air after letting it go, still the way it went up. Without the ball: the way it has chosen to face, if it
    // has (Stance.Facing); else the way it is running; standing, toward the ball.
    Vec2 FacingDir(Player p)
    {
        if (p == Ball.Owner)
        {
            if (p.Shot.State == ShotPhase.Idle && BallFree())
                return p.Hold.State == HoldState.Pivot ? p.Hold.Face : p.Hold.State == HoldState.Steps ? p.Hold.StepDir : BodyFrameOf(p).U;
            if (p.Shot.State == ShotPhase.Shooting) return BodyFrameOf(p).U;
        }
        else
        {
            if (p.Up >= 0) return FrameOf(p).U;
            if (p.Stance.Facing is double fa) return new Vec2(JsMath.Cos(fa), JsMath.Sin(fa));
            if (JsMath.Hypot(p.Vx, p.Vy) > 1) return new Vec2(p.Vx, p.Vy);
        }
        Vec2 w = BallPosition is Vec3 b ? p.Basket.ToLocal(new Vec2(b.X, b.Y)) : p.Basket.ToLocal(Ball.Last.Position);
        double fx = w.X - p.X, fy = w.Y - p.Y;
        if (JsMath.Hypot(fx, fy) > 0.2) return new Vec2(fx, fy);
        return p == Ball.Owner ? FrameOf(p).U : new Vec2(0, -1);
    }

    /// <summary>The way a player faces, on the court: radians from +x toward +y.</summary>
    public double Facing(Player p)
    {
        Vec2 d = p.Basket.DirToCourt(FacingDir(p));
        return JsMath.Atan2(d.Y, d.X);
    }

    /// <summary>
    /// A player's two hands, on the court. With the ball they are where the game has them: on the ball in the air and
    /// when it is held, one on the dribble and the other out in front or up guarding it. Without it: both reaching for
    /// a ball in the air that is close enough to get; on defense, the hand the game has (Player.Hand) at its real
    /// height, on whichever arm is on that side, and the other arm at the side; in a jump, both up; otherwise at the sides.
    /// </summary>
    public (Vec3 Left, Vec3 Right) Hands(Player p)
    {
        Vec3 On(double x, double y, double z) { Vec2 c = p.Basket.ToCourt(new Vec2(x, y)); return new Vec3(c.X, c.Y, z); }
        Vec2 d = FacingDir(p);
        double dl = JsMath.Hypot(d.X, d.Y);
        Vec2 u = new(d.X / dl, d.Y / dl), r = new(-u.Y, u.X);
        if (p == Ball.Owner && p.Shot.State == ShotPhase.Shooting)
        {
            // What the arms do says what the shot is, from the moment the feet load, so it can be read before the
            // ball goes. A jump shot is two hands: the shooting hand under the ball and the other on its side. A
            // floater is one hand pushing it up, the other arm down. A finish is one hand too, and it is the hand on
            // the side the ball has been taken to, so the arm follows the stick.
            AirBallSpot ab = AirBall(p);
            ShotState sh = p.Shot;
            int strong = p.Drib.Side < 0 ? -1 : 1;
            Vec3 Spot(double across, double ahead, double z) => On(ab.X + r.X * across + u.X * ahead, ab.Y + r.Y * across + u.Y * ahead, z);
            Vec3 Rest(int side) => On(p.X + r.X * 0.75 * side + u.X * 0.55, p.Y + r.Y * 0.75 * side + u.Y * 0.55, p.FeetOffFloor + p.Height * 0.58);
            if (sh.Finish || sh.Quick || sh.Hook)
            {
                int hand = sh.Finish && Math.Abs(ab.Side) > 0.15 ? Math.Sign(ab.Side) : strong;
                Vec3 on = Spot(0, 0, ab.Z - 0.3), off = Rest(-hand);
                return hand < 0 ? (on, off) : (off, on);
            }
            Vec3 under = Spot(0.1 * strong, -0.2, ab.Z - 0.25), guide = Spot(-0.38 * strong, 0.05, ab.Z + 0.05);
            return strong < 0 ? (under, guide) : (guide, under);
        }
        if (p == Ball.Owner && p.Shot.State == ShotPhase.Idle && BallFree())
        {
            (Vec2 L, Vec2 R, bool guard) = HandPositions(p);
            bool held = p.Hold.State != HoldState.None;
            double bz = held ? HeldBallPos(p).H : 3.2;
            double lz = held ? bz : guard && p.Drib.Side > 0 ? 4.3 : 3.1, rz = held ? bz : guard && p.Drib.Side <= 0 ? 4.3 : 3.1;
            return (On(L.X, L.Y, lz), On(R.X, R.Y, rz));
        }
        double z = p.FeetOffFloor + 3.1;
        Vec3 Side(int s) => On(p.X + r.X * 0.8 * s + u.X * 0.3, p.Y + r.Y * 0.8 * s + u.Y * 0.3, z);
        if (p != Ball.Owner && p.Up < 0)
        {
            double shoulderZ = p.FeetOffFloor + p.Stand - p.Arm;
            // an arm from its shoulder toward a spot in the air, as far as it reaches
            Vec3 Reach(int s, double x, double y, double h)
            {
                double sx = p.X + r.X * C.SHOULDER * s, sy = p.Y + r.Y * C.SHOULDER * s, dx = x - sx, dy = y - sy, dz = h - shoulderZ, l = JsMath.Hypot(dx, dy, dz);
                double k = l > p.Arm ? p.Arm / l : 1;
                return On(sx + dx * k, sy + dy * k, shoulderZ + dz * k);
            }
            if (Ball.Free is FreeBall free && !(free.From == p && free.T < free.FromLock))
            {
                PathPoint bp = free.Now;
                Vec2 at = PointIn(p.Basket, free.Basket, new Vec2(bp.X, bp.Y));
                if (JsMath.Hypot(at.X - p.X, at.Y - p.Y) < 5 && bp.Z < p.CatchHeight + 3)
                {
                    double h = Num.Clamp(bp.Z, 1, p.CatchHeight);
                    return (Reach(-1, at.X - r.X * 0.3, at.Y - r.Y * 0.3, h), Reach(1, at.X + r.X * 0.3, at.Y + r.Y * 0.3, h));
                }
            }
            if (p.Hand.Spot is Vec2 hs)
            {
                double reach = Math.Min(JsMath.Hypot(hs.X - p.X, hs.Y - p.Y), p.Arm * 0.95), up = Math.Max(p.HandUp, p.JumpT >= 0 ? 1 : 0), low = Situ.HandLow + p.ReachD;
                double hz = p.Hand.Swiping ? 3.0 : low + (p.Stand - p.Arm + Math.Sqrt(p.Arm * p.Arm - reach * reach) - low) * up + (Situ.HandJump + p.JumpD) * p.H;
                Vec3 on = On(hs.X, hs.Y, hz);
                return (hs.X - p.X) * r.X + (hs.Y - p.Y) * r.Y < -0.1 ? (on, Side(1)) : (Side(-1), on);   // the right arm, unless the spot is clearly to the left
            }
            if (p.JumpT >= 0)
            {
                double top = p.Stand + (Situ.HandJump + p.JumpD) * p.H;
                return (On(p.X - r.X * 0.6 + u.X * 0.3, p.Y - r.Y * 0.6 + u.Y * 0.3, top), On(p.X + r.X * 0.6 + u.X * 0.3, p.Y + r.Y * 0.6 + u.Y * 0.3, top));
            }
        }
        return (Side(-1), Side(1));
    }

    /// <summary>What a player's shot meter shows: in the air with the ball, the jump so far; after a release, its after-image; otherwise null.</summary>
    public MeterReading? Meter(Player p)
    {
        ShotState sh = p.Shot;
        bool up = p == Ball.Owner && sh.State == ShotPhase.Shooting;
        if (!up && p.Flash is null) return null;
        MeterFlash? flash = up ? null : p.Flash;
        double line = up ? sh.Line : flash!.Line;
        bool quick = up ? sh.Quick : flash!.Quick;
        double near = up ? NearOf(sh.Finish, FrameOf(p).Dist) : flash!.Near;
        return new MeterReading(up, line, quick ? C.FL_PERFECT : C.PERFECT_MS, Settings.TAssist, near, C.LOAD, IdealMs(p), LandMs(p),
            up ? sh.T : flash!.At, up ? 0 : flash!.E, up ? 1 : Math.Min(1, flash!.T / 0.3), quick);
    }
}
