namespace Basketball.Sim;

// The hand of a player on defense, and what it does to the ball.
// Every defender has one hand in the game, at Hand.Spot, moving at Hand.Velocity. The cursor puts it there: pointed
// away from the body, the arm reaches that way, further and lower the further the cursor is; pointed at the ball
// handler it is a hand up, which is what a contest reads. With the cursor on their own body (a stick at rest) the
// hand is up at the ball: toward whoever has it, and at the ball itself once a shooter is in the air. A hand at rest
// like that is up, not reaching: it contests, and gets in the way of a shot or a pass, but it does not touch a ball
// that is held or dribbled unless it swipes. (A stick at rest must not strip the ball by itself.)
// A hand is passive unless it is swiping (the pass button). What it meets decides what happens:
//   the ball, with nothing in the way      swiping, a steal: the ball is theirs; passive, it is knocked loose, and
//                                          anyone's
//   the handler's off arm, or their body   nothing here yet. (Swiping into them is a reach-in foul, once there are
//                                          fouls; a passive hand just stops at their body.)
// A swipe lasts REACH_T, and leaves the defender off balance until OFF_T after it: slower, and with no brace.
public sealed partial class Game
{
    void Swipe(Player d)
    {
        HandState h = d.Hand;
        if (h.Swiping || h.SwipeCd > 0 || d.Up >= 0) return;
        h.SwipeT = 0; h.OffT = C.REACH_T + C.OFF_T;
    }

    // Where a defender's hand goes this tick. On offense there is no such hand.
    void MoveHand(Player d, double dt)
    {
        HandState hand = d.Hand;
        if (OnOffense(d) || d.Up >= 0) { hand.Spot = null; hand.Velocity = Vec2.Zero; if (OnOffense(d)) d.HandUp = 0; return; }
        Player? has = Ball.Owner;                                          // on the other team, or this player would be on offense
        Vec2 at = has is not null ? SeenFrom(d, has) : BallSpotIn(d.Basket);
        double cx = d.Mouse.X - d.X, cy = d.Mouse.Y - d.Y, far = JsMath.Hypot(cx, cy), cd = far != 0 ? far : 1;
        double px = at.X - d.X, py = at.Y - d.Y, pd = JsMath.Hypot(px, py);
        if (pd == 0) pd = 1;
        double want, gx, gy;
        hand.Resting = far < 0.5;
        if (hand.Resting)
        {
            // The cursor on their own body: a hand up at the ball. It rests toward the handler, held off their body;
            // with the ball up in the air to be shot, it goes to the ball, as far as the arm reaches.
            want = 1;
            double r0 = (0.85 + 0.75 * Math.Max(d.HandUp, d.H)) * d.ReachK, rest = Math.Min(r0, Math.Max(0.3, pd - C.HAND_OFF));
            gx = d.X + px / pd * rest; gy = d.Y + py / pd * rest;
            if (has is not null && has.Shot.State == ShotPhase.Shooting && has.Up * 1000 >= C.LOAD)
            {
                AirBallSpot ab = AirBall(has);
                Vec2 b = PointIn(d.Basket, has.Basket, new Vec2(ab.X, ab.Y));
                double bx = b.X - d.X, by = b.Y - d.Y, bd = JsMath.Hypot(bx, by);
                if (bd == 0) bd = 1;
                double r = Math.Min(r0, bd);
                gx = d.X + bx / bd * r; gy = d.Y + by / bd * r;
                double ox = gx - at.X, oy = gy - at.Y, od = JsMath.Hypot(ox, oy);
                if (od < C.HAND_OFF) { gx = at.X + (od != 0 ? ox / od : -px / pd) * C.HAND_OFF; gy = at.Y + (od != 0 ? oy / od : -py / pd) * C.HAND_OFF; }
            }
        }
        else
        {
            // How far the cursor is from the body is how far the arm reaches: close in it goes nearly straight up,
            // further away it reaches out, and lower. It is up to contest as far as it points at the handler.
            double reachOut = Num.Clamp((far - 1) / 2, 0, 1);
            want = Math.Max(0, (cx * px + cy * py) / (cd * pd));
            gx = d.X + cx / cd * (0.85 + 0.75 * reachOut) * d.ReachK; gy = d.Y + cy / cd * (0.85 + 0.75 * reachOut) * d.ReachK;
        }
        d.HandUp = Num.Clamp(d.HandUp + Num.Clamp(want - d.HandUp, -dt / 0.15, dt / 0.15), 0, 1);   // an arm takes a moment to get up
        SetHand(d, gx, gy, has, at, dt);
    }

    // The hand goes to (x, y): only in front of the body, no further round than REACH_A; and a passive hand stops at
    // the handler's body.
    static void SetHand(Player d, double x, double y, Player? has, Vec2 at, double dt)
    {
        HandState hand = d.Hand;
        if (d.Stance.Facing is double fa)
        {
            double dx = x - d.X, dy = y - d.Y, dl = JsMath.Hypot(dx, dy), off = AngDiff(JsMath.Atan2(dy, dx), fa);
            if (dl > 0.3 && Math.Abs(off) > C.REACH_A) { double a = fa + Math.Sign(off) * C.REACH_A; x = d.X + JsMath.Cos(a) * dl; y = d.Y + JsMath.Sin(a) * dl; }
        }
        hand.WantR = JsMath.Hypot(x - d.X, y - d.Y);                       // how far out the arm is trying to be, before the handler's body stops it
        if (!hand.Swiping && has is not null && has.Shot.State == ShotPhase.Idle)
        {
            double ox = x - at.X, oy = y - at.Y, ol = JsMath.Hypot(ox, oy), r = C.BODY_R + 0.05;
            if (ol < r)
            {
                double bl = JsMath.Hypot(d.X - at.X, d.Y - at.Y);
                if (bl == 0) bl = 1;
                double ux = ol > 1e-6 ? ox / ol : (d.X - at.X) / bl, uy = ol > 1e-6 ? oy / ol : (d.Y - at.Y) / bl;
                x = at.X + ux * r; y = at.Y + uy * r;
            }
        }
        Vec2 was = hand.Spot ?? new Vec2(x, y);
        hand.Spot = new Vec2(x, y); hand.Velocity = new Vec2((x - was.X) / dt, (y - was.Y) / dt);
    }

    // A ball on the far side of the handler's body from a defender, held or dribbled: the arm that would get to it has
    // to go through them first. Everything in the handler's view.
    static bool Shielded(Player p, Vec2 d, BallSpot b)
    {
        double ax = b.X - d.X, ay = b.Y - d.Y, l2 = ax * ax + ay * ay;
        double t = Num.Clamp(((p.X - d.X) * ax + (p.Y - d.Y) * ay) / (l2 != 0 ? l2 : 1), 0, 1);
        return JsMath.Hypot(d.X + ax * t - p.X, d.Y + ay * t - p.Y) < C.BODY_R && JsMath.Hypot(ax, ay) > JsMath.Hypot(p.X - d.X, p.Y - d.Y);
    }

    // The handler's off arm, up between a defender's hand and the dribble: 1 with the way clear, less with the arm in it.
    // h: the defender's hand, in the handler's view.
    double ArmBarFactor(Player p, Vec2 h, BallSpot b)
    {
        Dribble drib = p.Drib;
        if (p.Hold.State != HoldState.None || (drib.Crossing && drib.Phase < 0.5)) return 1;
        (Vec2 L, Vec2 R, bool guard) = HandPositions(p);
        if (!guard) return 1;
        Vec2 off = drib.Side > 0 ? L : R;
        double sx = b.X - h.X, sy = b.Y - h.Y, sl = sx * sx + sy * sy;
        if (sl == 0) sl = 1;
        double t = Num.Clamp(((off.X - h.X) * sx + (off.Y - h.Y) * sy) / sl, 0, 1);
        return JsMath.Hypot(h.X + sx * t - off.X, h.Y + sy * t - off.Y) < 0.6 ? 0.4 : 1;
    }

    // What the defenders' hands have met this tick: the ball in the handler's hands, dribbled or held, if one has got
    // to it with nothing in the way. Defenders are asked in the order of Players; the first to get there has it.
    void HandsOnBall()
    {
        if (Ball.Owner is not Player p || p.Shot.State != ShotPhase.Idle || !HasBall(p)) return;
        BallSpot b = p.Hold.State == HoldState.None ? DribbleBallPos(p) : HeldBallPos(p);
        foreach (Player d in _players)
        {
            if (d.Team == p.Team || d.Hand.Spot is not Vec2 own) continue;
            if (d.Hand.Resting && !d.Hand.Swiping) continue;               // up at the ball, not reaching for it
            Vec2 h = PointIn(p.Basket, d.Basket, own), at = SeenFrom(p, d);
            if (JsMath.Hypot(h.X - b.X, h.Y - b.Y) < C.STEAL_R && ArmBarFactor(p, h, b) == 1 && !Shielded(p, at, b))
            {
                if (d.Hand.Swiping) Steal(d, p, b); else KnockLoose(d, p, h, at, b);
                return;
            }
            // A swipe that met their body or their off arm instead, moving into them, is a reach-in foul: read here, once there are fouls.
        }
    }

    // A swipe got to the ball with nothing in the way: it is the defender's.
    void Steal(Player d, Player p, BallSpot b)
    {
        p.LastMove = p.Hold.State == HoldState.None ? "Picked clean" : "Stripped";
        p.Stats.To++;
        LoseBall(p); p.Shot.Cooldown = 1.0;
        GiveBall(d, PointIn(d.Basket, p.Basket, new Vec2(b.X, b.Y)), "Steal");
    }

    // A passive hand on the ball: it comes off the hand the way the hand met it, and anyone can have it.
    void KnockLoose(Player d, Player p, Vec2 h, Vec2 at, BallSpot b)
    {
        double hx = b.X - h.X, hy = b.Y - h.Y, hl = JsMath.Hypot(hx, hy), bl = JsMath.Hypot(b.X - at.X, b.Y - at.Y);
        if (bl == 0) bl = 1;
        double ux = hl > 1e-6 ? hx / hl : (b.X - at.X) / bl, uy = hl > 1e-6 ? hy / hl : (b.Y - at.Y) / bl;
        Say("Knocked loose", p);
        p.LastMove = "Knocked loose"; d.LastMove = "Deflection";
        var vel = new Vec3(ux * C.LOOSE_V + p.Vx * 0.5, uy * C.LOOSE_V + p.Vy * 0.5, 3);
        LoseBall(p); p.Shot.Cooldown = 0.5;
        Fly fl = FlyBall(new Vec3(b.X, b.Y, 2), vel, false);
        Ball.Owner = null;
        Ball.Free = new FreeBall(p.Basket, FreeKind.Loose, fl.Path, p.Team) { From = p, FromSpot = new Vec2(b.X, b.Y), FromLock = C.TOUCH_LOCK, Toucher = d, TouchT = 0 };
    }
}
