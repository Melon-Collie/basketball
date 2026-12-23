namespace Basketball.Sim;

// The jump. One jump for every shot. What you carry into the air is decided at takeoff and nothing changes it after
// that: KEEP of the speed you arrived with, plus up to LEAN ft/s the way the stick is held while the legs load. So
// holding away from the rim from a standstill is a fadeaway, holding toward it off a drive is a runner, and holding
// against your own momentum is a hard stop.
public sealed partial class Game
{
    /// <summary>Where the ball is in the air, in the hand.</summary>
    /// <param name="Out">ft from the body's center.</param>
    /// <param name="Placed">1 when the cursor has it on a straight arm, 0 in a shooting form.</param>
    /// <param name="Side">-1 to 1: how far to the shooter's left or right of their line to the rim it is held.</param>
    internal readonly record struct AirBallSpot(double X, double Y, double Z, double Out, double Placed, double Side);

    // pullup: a jump read as a jumper off the dribble. With nothing held as the legs load, that is a pull-up: the
    // plant stops you, and nothing is carried into the air. Holding a direction still leans you into a fade or a runner.
    static Vec2 AirVelocity(Player p, double vx, double vy, bool pullup = false)
    {
        Vec2? d = InputDir(p);
        if (d is null && pullup) return Vec2.Zero;
        return d is Vec2 dir
            ? new Vec2(vx * C.KEEP + dir.X * C.LEAN * p.DirM, vy * C.KEEP + dir.Y * C.LEAN * p.DirM)   // a stick half way leans half as hard
            : new Vec2(vx * C.KEEP + 0, vy * C.KEEP + 0);
    }

    // The release line, ms after the press. A jump has one, and it stays where it is once the feet have left:
    //   the top of the jump, for a set shot
    //   quick, on the way up, for a jump off a drive from floater range
    // Moving along the shot line would carry the ball long or short, and the release makes up for it: later going
    // away from the rim, earlier going at it. The line is placed where that is, so it is always the release that puts
    // the depth right. The quick line moves half as far. near: how much of the shot is a finish, which has no timed release.
    double LineFor(Player p, bool quick, double vx, double vy, ShotLine f, double near)
    {
        double along = (vx * f.U.X + vy * f.U.Y) * C.DRIFT_DEP * Settings.Drift / C.KT * (1 - near);
        return quick ? C.FL_IDEAL - Round(0.5 * along) : IdealMs(p) - Round(along);
    }

    /// <summary>Which way a jumper taken with this velocity in the air fades. Going away from the rim is a fade; anything else is drift.</summary>
    internal enum Fade { None, Back, Left, Right }

    static Fade FadeOf(double vx, double vy, ShotLine f)
    {
        double along = vx * f.U.X + vy * f.U.Y, lat = vx * f.R.X + vy * f.R.Y;
        if (along > -2) return Fade.None;
        return Math.Abs(lat) < 0.4 * Math.Abs(along) ? Fade.Back : lat < 0 ? Fade.Left : Fade.Right;
    }
    static string FadeName(Fade f) => f switch { Fade.Back => "Fadeaway", Fade.Left => "Side fade left", Fade.Right => "Side fade right", _ => "" };

    // in of scatter from moving through the air at this speed
    double AirScatter(double speed) => Settings.FadeIn * speed / C.LEAN;

    /// <summary>How far up the jump is, 0 to 1, t ms after the press.</summary>
    static double JumpCurve(double t, double rise)
    {
        double a = t - C.LOAD;
        if (a <= 0 || a >= 2 * rise) return 0;
        double k = (a - rise) / rise;
        return 1 - k * k;
    }

    /// <summary>How much of a full jump one taken at this speed is.</summary>
    static double LiftAt(double v0) => C.STAND_LIFT + (1 - C.STAND_LIFT) * Num.Clamp(v0 / C.RUN_UP, 0, 1);

    // How much of a shot is a finish. A jump that started as a finish is all finish, wherever the ball is let go. Any
    // other is by distance: all of it at the rim, none of it from range, and a mix in between.
    static double NearOf(bool finish, double dist) => finish ? 1 : 1 - Num.Clamp((dist - C.NEAR0) / (C.NEAR1 - C.NEAR0), 0, 1);

    // ---------- The ball in the air ----------
    // Where the ball is: in the hand, and the hand is where the cursor puts it (see REACH). h: how far up the jump is.
    internal static AirBallSpot AirBall(Player p) => AirBall(p, p.H);
    internal static AirBallSpot AirBall(Player p, double h)
    {
        ShotState shot = p.Shot;
        ShotLine f = FrameOf(p);
        bool shooting = shot.State == ShotPhase.Shooting;
        Vec2 c = shooting && p.Carry is Vec2 k ? k : new Vec2(p.Mouse.X - p.X, p.Mouse.Y - p.Y);
        double cx = c.X, cy = c.Y, cd = JsMath.Hypot(cx, cy);
        Vec2 dir = cd > 0.05 ? new Vec2(cx / cd, cy / cd) : f.U;
        double reach = C.REACH * p.Len, form = Num.Clamp((cd - reach) / (C.FORM_R - reach), 0, 1);   // longer arms hold it further out
        // a finish goes up with everything the body has; a jump shot with a share of it
        double near = NearOf(shooting && shot.Finish, f.Dist), jumpD = p.ShotJumpD + (p.LeapD - p.ShotJumpD) * near;
        double armOut = Math.Min(cd, reach), armZ = C.P_STAND - p.Arm + Math.Sqrt(p.Arm * p.Arm - armOut * armOut);
        double outD = armOut + (C.FORM_OUT - armOut) * form, z = armZ + (C.FORM_Z - armZ) * form + p.ReachD + (C.P_JUMP + jumpD) * h;
        double x = p.X + dir.X * outD, y = p.Y + dir.Y * outD;
        double side = Num.Clamp(((x - p.X) * f.R.X + (y - p.Y) * f.R.Y) / reach, -1, 1);
        // The hand keeps the ball out from under the rim, where a ball let go has nowhere to go but up into it: the
        // lower the ball, the further out it stays. Once it is high enough to go over the rim, it can.
        if (z < C.DUNK_Z)
        {
            double need = C.UNDER_LOW - (C.UNDER_LOW - C.UNDER_HIGH) * Num.Clamp(z - 9, 0, 1), rx = x - Rim.X, ry = y - Rim.Y, rd = JsMath.Hypot(rx, ry);
            if (rd < need) { double ax = rd > 0.01 ? rx / rd : -f.U.X, ay = rd > 0.01 ? ry / rd : -f.U.Y; x = Rim.X + ax * need; y = Rim.Y + ay * need; }
        }
        return new AirBallSpot(x, y, z, outD, 1 - form, side);
    }

    // ---------- The ball hand ----------
    // On gather steps and in the air the ball is in a hand that goes after the cursor, in a straight line at BALL_V,
    // so a swing from one side to the other takes time and comes across the chest. It does not go behind the back:
    // when the straight way would, it goes by the front instead. Front is the way the steps are going, and in the air
    // the way to the rim. On the steps the ball is held at most HOLD_R out; in the air, out to where the shooting
    // form begins.
    static Vec2 CarryTarget(Player p, double rmax)
    {
        double cx = p.Mouse.X - p.X, cy = p.Mouse.Y - p.Y, cd = JsMath.Hypot(cx, cy), k = cd > rmax ? rmax / cd : 1;
        return new Vec2(cx * k, cy * k);
    }

    // The hand starts where the ball is: a gather picks the dribble up from wherever it was.
    static void StartCarry(Player p, double x, double y)
    {
        double ox = x - p.X, oy = y - p.Y, d = JsMath.Hypot(ox, oy), k = d > C.HOLD_R * p.Len ? C.HOLD_R * p.Len / d : 1;
        p.Carry = new Vec2(ox * k, oy * k);
    }

    static void MoveCarry(Player p, double dt)
    {
        bool air = p.Shot.State == ShotPhase.Shooting;
        Vec2 front = air ? FrameOf(p).U : p.Hold.StepDir, k = p.Carry!.Value;
        Vec2 t = CarryTarget(p, air ? C.FORM_R : C.HOLD_R * p.Len);
        // where the straight way crosses the line straight back from the body, if it does: behind it, go by the front
        double sideK = -k.X * front.Y + k.Y * front.X, sideT = -t.X * front.Y + t.Y * front.X;
        if (sideK * sideT < 0)
        {
            double u = sideK / (sideK - sideT), fx = k.X + (t.X - k.X) * u, fy = k.Y + (t.Y - k.Y) * u;
            if (fx * front.X + fy * front.Y < 0) t = new Vec2(front.X * C.BODY_R, front.Y * C.BODY_R);
        }
        double mx = t.X - k.X, my = t.Y - k.Y, ml = JsMath.Hypot(mx, my), go = C.BALL_V * dt;
        p.Carry = ml <= go ? t : new Vec2(k.X + mx / ml * go, k.Y + my / ml * go);
    }

    // High and close: the ball over the rim. Then it is not shot, it is put through.
    static bool CanDunk(Player p, AirBallSpot ball) =>
        p.Shot.State == ShotPhase.Shooting && ball.Z >= C.DUNK_Z && JsMath.Hypot(ball.X - Rim.X, ball.Y - Rim.Y) <= C.DUNK_BALL;

    // ---------- What a jump is taken for ----------
    // A jump is read as it starts: a shot from range, a floater or a finish. For the shooter it settles what is asked
    // of the release:
    //   a finish            nothing: no line and no aim, wherever the ball is let go. The cursor is the ball
    //   a floater           the quick line, on the way up
    //   a shot from range   the top of the jump
    // All of it is settled as the feet leave, and nothing about it moves after that.
    internal readonly record struct JumpRead(ShotKind Kind, string Note, bool Hook);

    static HoldView HoldViewOf(Player p) => new(p.Hold.State, p.Hold.Pivot, p.Hold.Free ?? default, p.Hold.Ext);

    // What a jump from here would be taken for. Out of the post stance: a hook in close, a turnaround jumper further out.
    static JumpRead ShotContext(Player p)
    {
        if (p.Drib.Post && p.Hold.State == HoldState.None && FrameOf(p).Dist <= C.HOOK_RANGE) return new JumpRead(ShotKind.Layup, "Hook shot", true);
        ShotRead cx = Situation.ShotContext(Shooter(p), HoldViewOf(p), Rim);
        return new JumpRead(cx.Kind, p.Drib.Post && cx.Kind == ShotKind.Jumper ? "Turnaround" : cx.Note, false);
    }

    // The button pressed, with the ball: leave the floor. What comes of it is up to where the ball is and when it is let go.
    void TakeOff(Player p)
    {
        ShotState shot = p.Shot;
        Gather hold = p.Hold;
        if (shot.State != ShotPhase.Idle || shot.Cooldown > 0 || !HasBall(p) || p.Up >= 0 || p.JumpT >= 0 || p.Land > 0) return;
        Ball.Flight = null;
        double fromSteps = hold.State == HoldState.Steps ? hold.Euro : 0;
        JumpRead cx = ShotContext(p);
        ShotLine f = FrameOf(p);
        double v0 = JsMath.Hypot(p.Vx, p.Vy);
        shot.State = ShotPhase.Shooting; shot.Kind = cx.Kind; shot.Note = cx.Note; shot.T = 0; shot.GatherSpeed = v0; shot.VPerpG = p.Vx * f.R.X + p.Vy * f.R.Y;
        shot.Gx = p.X; shot.Gy = p.Y; shot.Finish = cx.Kind == ShotKind.Layup; shot.Quick = cx.Kind == ShotKind.Floater;
        shot.Line = LineFor(p, cx.Kind == ShotKind.Floater, p.Vx * C.KEEP, p.Vy * C.KEEP, f, NearOf(cx.Kind == ShotKind.Layup, f.Dist));
        shot.Avx = p.Vx * C.KEEP; shot.Avy = p.Vy * C.KEEP; shot.Euro = fromSteps; shot.Bump = 0; shot.Pivoted = hold.State == HoldState.Pivot;
        shot.Hook = cx.Hook; shot.FaceA = p.Drib.FaceA; shot.Turned = 0; shot.Pullup = cx.Kind == ShotKind.Jumper && hold.State == HoldState.None;   // out of the post: facing away, still to turn to the rim
        p.Carry ??= CarryTarget(p, C.FORM_R);                              // off the dribble or a pivot the hand is where the cursor is
        hold.State = HoldState.None;                                       // going up ends the gather
        p.Up = 0; p.V0x = p.Vx; p.V0y = p.Vy; p.Lift = LiftAt(v0);
        // A finish is where the defenders' AI will time its shot blockers' jumps from.
    }

    // The body through a jump with the ball: the legs load, the feet leave, and it comes down where its momentum
    // takes it. The ball may be gone by then. If it isn't, that is travelling.
    void JumpMove(Player p, double dt)
    {
        ShotState shot = p.Shot;
        bool shooting = shot.State == ShotPhase.Shooting;
        if (p.Up * 1000 < C.LOAD)
        {
            Vec2 v1 = AirVelocity(p, p.V0x, p.V0y, shot.Pullup);
            double k = Num.Clamp((p.Up + dt) * 1000 / C.LOAD, 0, 1);
            p.Vx = p.V0x + (v1.X - p.V0x) * k; p.Vy = p.V0y + (v1.Y - p.V0y) * k;
            if (shooting) { shot.Avx = v1.X; shot.Avy = v1.Y; }
        }
        p.Up += dt;
        p.H = JumpCurve(p.Up * 1000, p.RiseMs) * p.Lift;
        if (shooting && shot.FaceA is double faceA)
        {
            // out of the post: turning in the air to the rim, or for a hook side-on to it, whichever side is nearer
            ShotLine f = FrameOf(p);
            double rimA = JsMath.Atan2(f.U.Y, f.U.X);
            static double Wrap(double a) => JsMath.Atan2(JsMath.Sin(a), JsMath.Cos(a));
            double target = !shot.Hook ? rimA : Math.Abs(Wrap(rimA + Math.PI / 2 - faceA)) < Math.Abs(Wrap(rimA - Math.PI / 2 - faceA)) ? rimA + Math.PI / 2 : rimA - Math.PI / 2;
            double turn = Num.Clamp(Wrap(target - faceA), -C.TURN * dt, C.TURN * dt);
            shot.FaceA = faceA + turn; shot.Turned += Math.Abs(turn);
        }
        if (shooting)
        {
            // the line is placed while the legs load, as the lean settles what is carried, and does not move once the feet leave
            if (p.Up * 1000 < C.LOAD) { ShotLine f = FrameOf(p); shot.Line = LineFor(p, shot.Quick, shot.Avx, shot.Avy, f, NearOf(shot.Finish, f.Dist)); }
            shot.T = p.Up * 1000;
        }
        if (p.Up * 1000 >= LandMs(p))
        {
            p.Up = -1; p.H = 0; p.Land = C.AIR_LAND;
            if (shot.State == ShotPhase.Shooting) Travel(p);
        }
    }

    void Travel(Player p)
    {
        p.Shot.State = ShotPhase.Idle; p.Shot.Cooldown = 0.5; p.Flash = null;
        p.LastMove = "Travelling: came down with the ball";
        Say("Travelling", p);
        p.Stats.To++;
        LastCall = new Call(SimT, "Travelling", "came down still holding the ball", p);
        // Under the rules of a game this is a whistle, and the ball goes the other way.
    }

    /// <summary>The last thing a referee would have called, and why, in the numbers the rule used. It changes nothing.</summary>
    public Call? LastCall { get; private set; }
}

/// <summary>Something a referee would call: when, what, why, and who did it.</summary>
public sealed record Call(double T, string What, string Why, Player By);
