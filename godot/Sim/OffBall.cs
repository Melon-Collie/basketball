namespace Basketball.Sim;

// Without the ball: moving, facing, jumping. One set of rules for everybody who does not have it; the only thing that
// differs is which side of the ball a player's team is on, which sets the speeds and what the body button does.
public sealed partial class Game
{
    // ---------- Facing ----------
    // A body without the ball may face one way of its own (Stance.Facing, radians in its basket's view), and turns at
    // FACE_TURN rad/s, not in the air. The way it faces decides how fast it can go (forward and sliding at full speed,
    // backpedalling slower), where a hand can reach (in front), and how solid it is when set (square to whoever it
    // meets). With no facing of its own it runs any way at full speed.
    static double AngDiff(double a, double b) => JsMath.Atan2(JsMath.Sin(a - b), JsMath.Cos(a - b));
    static double AngTo(Player b, Vec2 to) => JsMath.Atan2(to.Y - b.Y, to.X - b.X);

    static void FaceTick(Player b, double want, double dt)
    {
        if (double.IsNaN(want)) return;
        if (b.Stance.Facing is not double fa) { b.Stance.Facing = want; return; }   // a fresh start: already facing it
        if (b.JumpT >= 0) return;                                          // no turning in the air
        double st = C.FACE_TURN * dt;
        b.Stance.Facing = AngDiff(fa + Num.Clamp(AngDiff(want, fa), -st, st), 0);
    }

    // How much of its top speed a body has going (vx, vy), for the way it faces.
    static double FacingK(Player b, double vx, double vy)
    {
        if (b.Stance.Facing is not double fa || (Math.Abs(vx) < 1e-9 && Math.Abs(vy) < 1e-9)) return 1;
        double th = Math.Abs(AngDiff(JsMath.Atan2(vy, vx), fa));
        return th <= C.FREE_A ? 1 : 1 - (1 - C.BACK_K) * (th - C.FREE_A) / (Math.PI - C.FREE_A);
    }

    // How square a body is to a meeting along (nx, ny), in its own view: 1 with its chest or back to it, SIDE_K
    // side-on (within SQUARE_A of chest-on or back-on is square).
    static double SquareTo(Player b, double nx, double ny)
    {
        if (b.Stance.Facing is not double fa) return 1;
        double fromSide = Math.Abs(Math.Abs(AngDiff(fa, JsMath.Atan2(ny, nx))) - Math.PI / 2);   // 0 side-on .. π/2 square
        return fromSide >= Math.PI / 2 - C.SQUARE_A ? 1 : C.SIDE_K + (1 - C.SIDE_K) * fromSide / (Math.PI / 2 - C.SQUARE_A);
    }

    // Where the ball is on the floor, in a basket's view: with whoever has it, or where it is in the air.
    Vec2 BallSpotIn(Basket view)
    {
        if (Ball.Free is FreeBall f) { PathPoint p = f.Now; return PointIn(view, f.Basket, new Vec2(p.X, p.Y)); }
        if (Ball.Owner is null && Ball.Flight is { Phase: BallPhase.Path } s) { PathPoint p = PathAt(s, s.T); return PointIn(view, s.Basket, new Vec2(p.X, p.Y)); }
        Player o = Ball.Owner ?? Ball.Last;
        return PointIn(view, o.Basket, new Vec2(o.X, o.Y));
    }

    // Is the ball up for grabs, or about to be: a shot in the air, or a loose ball? That is when a box-out means something.
    bool BallUp() => Ball.Free is { Kind: FreeKind.Loose } || (Ball.Flight is not null && !BallFree());

    // ---------- Moving ----------
    // A player without the ball, for one tick.
    //   on offense   the speed without the ball (PSPEED), starting and stopping as a dribbler does. They face nothing,
    //                and run any way at full speed, unless they choose to: the ball while the gather button is held,
    //                or the cursor where the input says it is one to face (Look). That facing costs what a defender's
    //                does, and starts from the way they were running. The body button sets a screen: planted where
    //                they are, wide, facing the cursor, going nowhere until it is let go.
    //   on defense   DEF_SPEED, with a facing always: the ball while the gather button is held, else the cursor; with
    //                the cursor on their own body (a stick at rest), whoever has the ball. The body button, once a
    //                shot is up or the ball is loose, boxes out: wide, back to the nearest opponent, shuffling.
    //                Off balance after a swipe they are slower.
    void MoveOffBall(Player p, double dt)
    {
        Stance st = p.Stance;
        HandState hand = p.Hand;
        bool offense = OnOffense(p);
        if (hand.OffT > 0) hand.OffT -= dt;
        if (hand.SwipeCd > 0) hand.SwipeCd -= dt;
        if (hand.Swiping && (hand.SwipeT += dt) >= C.REACH_T) { hand.SwipeT = -1; hand.SwipeCd = C.SWIPE_CD; }
        if (p.JumpT >= 0) JumpTick(p, dt);
        if (p.Land > 0) p.Land -= dt;

        double cx = p.Mouse.X - p.X, cy = p.Mouse.Y - p.Y;
        bool far = JsMath.Hypot(cx, cy) > 0.6;
        double ax = p.Dir.X, ay = p.Dir.Y, am = p.DirM, top, acc;
        if (offense)
        {
            bool screen = p.Post && p.JumpT < 0 && p.Land <= 0;
            st.ScreenT = screen ? (st.Screen ? st.ScreenT + dt : 0) : 0;
            st.Screen = screen; st.Wide = screen; st.Boxing = false;
            double? want = p.Face ? AngTo(p, BallSpotIn(p.Basket)) : p.Look && far ? JsMath.Atan2(cy, cx) : null;
            if (screen) { if (far) FaceTick(p, JsMath.Atan2(cy, cx), dt); }
            else if (want is not double w) st.Facing = null;
            else
            {
                if (st.Facing is null && JsMath.Hypot(p.Vx, p.Vy) > 1) st.Facing = JsMath.Atan2(p.Vy, p.Vx);
                FaceTick(p, w, dt);
            }
            if (screen) { ax = 0; ay = 0; }
            top = C.PSPEED * p.SpeedK * am * (screen ? 1 : FacingK(p, ax, ay));
            double sp0 = JsMath.Hypot(p.Vx, p.Vy);
            acc = (ax != 0 || ay != 0) && top > sp0 + 0.01 ? C.ACC0 * (1 - 0.6 * Num.Clamp(sp0 / top, 0, 1)) : C.DECEL;
        }
        else
        {
            bool box = p.Post && BallUp();
            st.Screen = false; st.ScreenT = 0; st.Wide = box; st.Boxing = box;
            if (box && NearestOpponent(p, double.PositiveInfinity) is Player foe) { Vec2 at = SeenFrom(p, foe); FaceTick(p, JsMath.Atan2(p.Y - at.Y, p.X - at.X), dt); }
            else if (p.Face || !far) FaceTick(p, AngTo(p, BallSpotIn(p.Basket)), dt);
            else FaceTick(p, JsMath.Atan2(cy, cx), dt);
            top = C.DEF_SPEED * p.SpeedK * FacingK(p, ax, ay) * (box ? C.BOX_SPEED : 1) * (hand.OffT > 0 ? C.OFF_K : 1) * am;
            acc = C.DEF_ACC;
        }
        if (p.JumpT >= 0) { p.Vx *= JsMath.Exp(-dt * 3); p.Vy *= JsMath.Exp(-dt * 3); }   // no steering in the air
        else
        {
            double tx = ax * top, ty = ay * top, dx = tx - p.Vx, dy = ty - p.Vy, dl = JsMath.Hypot(dx, dy), step = acc * p.AccK * dt;
            st.Wish = new Vec2(tx, ty);                                    // where they want to go, for contact
            if (dl <= step || dl < 1e-9) { p.Vx = tx; p.Vy = ty; } else { p.Vx += dx / dl * step; p.Vy += dy / dl * step; }
        }
        p.X = Num.Clamp(p.X + p.Vx * dt, FloorX0, FloorX1); p.Y = Num.Clamp(p.Y + p.Vy * dt, FloorY0, FloorY1);
        if (offense) KeepOut(p);
    }

    // ---------- Jumping ----------
    // The jump button without the ball: up to contest, to block, or for a rebound. Half a second up and down, then a
    // moment to recover before another.
    void JumpWithoutBall(Player p)
    {
        if (p.JumpT < 0 && p.Up < 0 && p.Land <= 0) p.JumpT = 0;
    }

    static void JumpTick(Player p, double dt)
    {
        p.JumpT += dt;
        if (p.JumpT >= C.JUMP_T) { p.JumpT = -1; p.H = 0; p.Land = C.JUMP_LAND; } else p.H = JsMath.Sin(Math.PI * p.JumpT / C.JUMP_T);
    }

    // The pass button on offense without the ball: a call for it. Nothing in the game listens yet; a teammate's brain can.
    void CallForBall(Player p)
    {
        p.LastMove = "Called for the ball";
        Say("Ball!", p);
    }
}
