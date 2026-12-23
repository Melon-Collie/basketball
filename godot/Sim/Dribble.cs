namespace Basketball.Sim;

// Dribbling: the cursor is the ball hand. Nothing is triggered. The ball follows the cursor and the body follows the
// stick. "Crossover" and "hesi" are names for what that produces.
public sealed partial class Game
{
    /// <summary>Where a ball is: a spot on the floor and how high.</summary>
    internal readonly record struct BallSpot(double X, double Y, double H);

    static double Tightness(Player p) => p.Drib.Hold;   // 1 = ball pulled in tight; follows the cursor continuously

    // ---------- The post stance ----------
    // The body button, held on the dribble, turns the handler's back to the defender (to the rim, with nobody within
    // 8 ft), so the body is between them and the ball. The dribble goes low and stays on the far side, out to either
    // hip as the cursor says, and the handler moves no faster than a back-down walk. Letting go turns them to face
    // up; moving sideways as they let go, the turn goes that way and carries them past the defender's shoulder: a
    // spin. The ball comes round with the body.
    // The dribble is worked out in the body's frame: facing the rim, as always, except in and out of the stance.
    static ShotLine BodyFrameOf(Player p)
    {
        ShotLine f = FrameOf(p);
        if (p.Drib.FaceA is not double a) return f;
        var u = new Vec2(JsMath.Cos(a), JsMath.Sin(a));
        return new ShotLine(f.Dist, u, new Vec2(-u.Y, u.X));
    }

    static Vec2 Rot(Vec2 v, double a) => new(v.X * JsMath.Cos(a) - v.Y * JsMath.Sin(a), v.X * JsMath.Sin(a) + v.Y * JsMath.Cos(a));

    void PostStance(Player p, double dt)
    {
        Dribble drib = p.Drib;
        if (!(HasBall(p) && p.Hold.State == HoldState.None && p.Shot.State == ShotPhase.Idle && p.JumpT < 0)) { drib.Post = false; drib.FaceA = null; drib.Spin = 0; return; }
        bool want = p.Post;
        ShotLine f = FrameOf(p);
        double rimA = JsMath.Atan2(f.U.Y, f.U.X);
        if (want && !drib.Post) p.LastMove = "Post up";
        if (!want && drib.Post) { ShotLine b = BodyFrameOf(p); double latB = p.Vx * b.R.X + p.Vy * b.R.Y; p.LastMove = Math.Abs(latB) > 2 ? "Spin" : "Face up"; }
        drib.Post = want;
        if (!want && drib.FaceA is null) return;
        drib.FaceA ??= rimA;
        double faceA = drib.FaceA.Value;
        Player? near = NearestOpponent(p, 8);
        double target = rimA;
        if (want)
        {
            if (near is not null) { Vec2 d = SeenFrom(p, near); target = JsMath.Atan2(p.Y - d.Y, p.X - d.X); }
            else target = rimA + Math.PI;
        }
        double da = JsMath.Atan2(JsMath.Sin(target - faceA), JsMath.Cos(target - faceA));
        // A half turn could go either way: the way they are moving, or else the way that keeps the ball away from the
        // defender. The ball goes round with the body, so turning the other way would swing it past them: it goes over
        // to the other hand first, across the front, away from them. Once begun the turn goes on that way.
        ShotLine cur = BodyFrameOf(p);
        double lat = p.Vx * cur.R.X + p.Vy * cur.R.Y;
        if (drib.Spin == 0 && Math.Abs(da) > Math.PI - 0.6)
        {
            int safe = want ? drib.Side : -drib.Side;                      // into the stance they are in front; out of it, behind
            drib.Spin = Math.Abs(lat) > 1 ? Math.Sign(lat) : safe;
            if (drib.Spin != safe)
            {
                Vec2 Mirror(Vec2 v) { double k = 2 * (v.X * cur.U.X + v.Y * cur.U.Y); return new Vec2(k * cur.U.X - v.X, k * cur.U.Y - v.Y); }
                drib.From = Mirror(drib.From); drib.To = Mirror(drib.To); drib.Side = -drib.Side; drib.Crossing = false;
            }
        }
        if (drib.Spin != 0 && Math.Sign(da) != drib.Spin) da += drib.Spin * 2 * Math.PI;
        if (Math.Abs(da) < 0.6) drib.Spin = 0;
        double turn = Num.Clamp(da, -C.TURN * dt, C.TURN * dt);
        drib.FaceA = faceA + turn;
        drib.From = Rot(drib.From, turn); drib.To = Rot(drib.To, turn);     // the ball comes round with the body
        if (!want && Math.Abs(da - turn) < 1e-6) { drib.FaceA = null; drib.Spin = 0; }   // facing up again: the rim's frame
    }

    void UpdateDribble(Player p, double dt)
    {
        Dribble drib = p.Drib;
        double cd = JsMath.Hypot(p.Mouse.X - p.X, p.Mouse.Y - p.Y);
        drib.Hold += ((1 - Num.Clamp((cd - 2) / 8, 0, 1)) - drib.Hold) * Math.Min(1, dt / 0.1);   // the hand reacts now, not at the next bounce
        double sf = Num.Clamp(JsMath.Hypot(p.Vx, p.Vy) / (C.DRIB_SPEED * p.SpeedK), 0, 1), tight = Tightness(p);
        // slow and tight: the ball hangs at the top; in the post, low and quick. A taller body bounces it higher, and slower
        drib.Period = (drib.Post ? 330 : 430 - 110 * sf + 190 * tight * (1 - sf)) * p.RhythmK;
        drib.Top = (drib.Post ? C.POST_TOP : 3 + 1.2 * tight * (1 - sf)) * p.BounceK;
        drib.Phase += dt * 1000 / drib.Period;
        if (drib.Phase >= 1) { drib.Phase -= 1; NewBounce(p); }
    }

    void NewBounce(Player p)
    {
        Dribble drib = p.Drib;
        ShotLine f = BodyFrameOf(p);
        double cdx = p.Mouse.X - p.X, cdy = p.Mouse.Y - p.Y, cd = JsMath.Hypot(cdx, cdy);
        double latC = cdx * f.R.X + cdy * f.R.Y;
        int oldSide = drib.Side;
        if (Math.Abs(latC) > 0.6 && drib.Spin == 0) drib.Side = Math.Sign(latC);         // deadzone: jitter can't cross you; nor can a turn
        // toward the cursor, but never straight ahead into the defender: at least 30 degrees to the ball side
        double ang = cd > 0.3 ? JsMath.Atan2(latC, cdx * f.U.X + cdy * f.U.Y) : drib.Side * Math.PI / 2;
        ang = drib.Side > 0 ? Num.Clamp(ang, Math.PI / 6, Math.PI - 0.2) : Num.Clamp(ang, -(Math.PI - 0.2), -Math.PI / 6);
        double len = (C.REACH_MIN + (C.REACH_MAX - C.REACH_MIN) * Num.Clamp((cd - 2) / 8, 0, 1)) * p.Len;
        if (drib.Post)
        {                                                                  // back to them: from the hip forward, never behind toward them
            ang = drib.Side > 0 ? Num.Clamp(ang, 0.3, Math.PI / 2 + 0.15) : Num.Clamp(ang, -(Math.PI / 2 + 0.15), -0.3);
            len = Math.Min(len, C.POST_REACH);
        }
        double fw = JsMath.Cos(ang) * len, lt = JsMath.Sin(ang) * len;
        drib.From = drib.To;
        drib.To = new Vec2(f.U.X * fw + f.R.X * lt, f.U.Y * fw + f.R.Y * lt);
        { Vec2 o = Shoulder(p, f, drib.Side), t = ReachFrom(o, p.X + drib.To.X, p.Y + drib.To.Y, p.Arm); drib.To = new Vec2(t.X - p.X, t.Y - p.Y); }
        drib.Len = len;
        drib.Crossing = drib.Side != oldSide;
        if (drib.Crossing) p.LastMove = "Crossover";
    }

    // ---------- Hands ----------
    // Two hands, each reaching from its own shoulder. The ball hand carries the dribble; on a crossover the ball
    // travels between them; the free hand guards the ball against the defender's reach (an arm bar).
    static Vec2 Shoulder(Player p, ShotLine f, int s) => new(p.X + f.R.X * C.SHOULDER * s, p.Y + f.R.Y * C.SHOULDER * s);

    static Vec2 ReachFrom(Vec2 o, double tx, double ty, double maxR)
    {
        double dx = tx - o.X, dy = ty - o.Y, d = JsMath.Hypot(dx, dy);
        if (d > maxR) { dx *= maxR / d; dy *= maxR / d; }
        return new Vec2(o.X + dx, o.Y + dy);
    }

    // Where a defender's hand is, in the handler's view: where they have put it, or, for one who has not put it
    // anywhere yet, resting toward the handler and held off their body.
    static Vec2 RestingHand(Player p, Player d)
    {
        if (d.Hand.Spot is Vec2 own) return PointIn(p.Basket, d.Basket, own);
        Vec2 at = SeenFrom(p, d);
        double tx = p.X - at.X, ty = p.Y - at.Y, tl = JsMath.Hypot(tx, ty);
        if (tl == 0) tl = 1;
        double reach = Math.Min((0.85 + 0.75 * d.HandUp) * d.ReachK, Math.Max(0.3, tl - C.HAND_OFF));
        return new Vec2(at.X + tx / tl * reach, at.Y + ty / tl * reach);
    }

    /// <summary>The handler's two hands on the floor plan, in their basket's view, and whether the off hand is up guarding the ball.</summary>
    internal (Vec2 L, Vec2 R, bool Guard) HandPositions(Player p)
    {
        ShotLine f = BodyFrameOf(p);
        Dribble drib = p.Drib;
        int s = drib.Side;
        if (p.Hold.State != HoldState.None)
        {                                                                  // held ball: both hands on it
            BallSpot hb = HeldBallPos(p);
            return (ReachFrom(Shoulder(p, f, -1), hb.X - f.R.X * 0.3, hb.Y - f.R.Y * 0.3, p.Arm), ReachFrom(Shoulder(p, f, 1), hb.X + f.R.X * 0.3, hb.Y + f.R.Y * 0.3, p.Arm), false);
        }
        BallSpot b = DribbleBallPos(p);
        Vec2 ballHand, offHand;
        bool guard = false;
        if (drib.Crossing && drib.Phase < 0.5)
        {
            // mid-crossover: the receiving hand reaches for the landing spot, the other follows through; nobody guards
            ballHand = ReachFrom(Shoulder(p, f, s), p.X + drib.To.X, p.Y + drib.To.Y, p.Arm);
            offHand = ReachFrom(Shoulder(p, f, -s), b.X, b.Y, p.Arm);
        }
        else
        {
            ballHand = ReachFrom(Shoulder(p, f, s), b.X, b.Y, p.Arm);
            Vec2 o = Shoulder(p, f, -s);
            if (NearestOpponent(p, 6) is Player d)
            {                                                              // off arm up between the defender's reach and the ball
                Vec2 h = RestingHand(p, d);
                double mx = (h.X + b.X) / 2, my = (h.Y + b.Y) / 2;
                offHand = ReachFrom(o, mx, my, 1.4 * p.Len); guard = true;
            }
            else offHand = new Vec2(o.X + f.U.X * 0.6, o.Y + f.U.Y * 0.6);
        }
        return s > 0 ? (offHand, ballHand, guard) : (ballHand, offHand, guard);
    }

    /// <summary>Where the dribbled ball is, in the handler's basket's view.</summary>
    internal static BallSpot DribbleBallPos(Player p)
    {
        Dribble drib = p.Drib;
        double ph = drib.Phase, top = drib.Top;
        ShotLine f = BodyFrameOf(p);
        double ox, oy, h;
        if (ph < 0.5)
        {
            double t = ph / 0.5, ax = drib.From.X * 0.75, ay = drib.From.Y * 0.75;
            ox = ax + (drib.To.X - ax) * t; oy = ay + (drib.To.Y - ay) * t;
            if (drib.Crossing) { double b = JsMath.Sin(Math.PI * t) * 0.5; ox += f.U.X * b; oy += f.U.Y * b; }   // crosses in front of the body
            h = top * (1 - t);
        }
        else
        {
            double t = (ph - 0.5) / 0.5, bx = drib.To.X * 0.75, by = drib.To.Y * 0.75;
            ox = drib.To.X + (bx - drib.To.X) * t; oy = drib.To.Y + (by - drib.To.Y) * t;
            h = top * t;
        }
        return new BallSpot(p.X + ox, p.Y + oy, h);
    }
}
