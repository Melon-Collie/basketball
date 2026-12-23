using System.Globalization;

namespace Basketball.Sim;

// Gather: a state change, not a move. The gather button changes what the ball is: dribbled to held, and, while the
// dribble has not been used yet, held to dribbled.
public sealed partial class Game
{
    void GatherPressed(Player p)
    {
        Gather hold = p.Hold;
        ShotState shot = p.Shot;
        if (shot.State == ShotPhase.Idle && HasBall(p) && (hold.State == HoldState.Pivot || hold.State == HoldState.Steps) && hold.Live) { StartDribble(p); return; }   // a catch on the move, too
        if (shot.State != ShotPhase.Idle || !HasBall(p) || hold.State != HoldState.None || shot.Cooldown > 0) return;
        double sp = JsMath.Hypot(p.Vx, p.Vy);
        if (p.Drib.Post) { DropStep(p); return; }
        if (sp < C.GATHER_SPEED) { EnterPivot(p); p.LastMove = "Gathered: dead dribble"; return; }
        // the ball-side foot steps first, then the other
        hold.State = HoldState.Steps; hold.Step = 0; hold.T = 0; hold.Speed = sp; hold.Dir = new Vec2(p.Vx / sp, p.Vy / sp); hold.Euro = 0; hold.JumpStop = false;
        hold.LandedT = 0; hold.FirstFoot = p.Drib.Side; hold.Prints.Clear(); hold.Drop = false;
        BallSpot b = DribbleBallPos(p); StartCarry(p, b.X, b.Y);
        p.LastMove = "Gathered on the move";
        BeginStep(p);
    }

    void BeginStep(Player p) { Gather hold = p.Hold; hold.Step++; hold.T = 0; hold.From = new Vec2(p.X, p.Y); AimStep(p); }

    // The gather button in the post stance: a drop step. Two gather steps from a standstill, each a big one: the first
    // swings round the defender's hip toward the rim, on the ball's side unless the stick says otherwise, and the
    // second goes on to the rim (or where the stick steers it). Going up out of them is a finish, as out of any
    // gather steps.
    void DropStep(Player p)
    {
        Gather hold = p.Hold;
        ShotLine f = FrameOf(p), b = BodyFrameOf(p);
        int side = p.Drib.Side;
        double ballX = b.R.X * side, ballY = b.R.Y * side, c = JsMath.Cos(C.DROP_AROUND + 0.1), s = JsMath.Sin(C.DROP_AROUND + 0.1);
        var dir = new Vec2(f.U.X * c + ballX * s, f.U.Y * c + ballY * s);
        hold.State = HoldState.Steps; hold.Step = 0; hold.T = 0; hold.Speed = C.DROP_LEN / 0.2; hold.Dir = dir; hold.Euro = 0; hold.JumpStop = false;
        hold.LandedT = 0; hold.FirstFoot = side; hold.Prints.Clear(); hold.Drop = true;
        BallSpot bp = DribbleBallPos(p); StartCarry(p, bp.X, bp.Y);
        p.LastMove = "Drop step";
        BeginStep(p);
    }

    // Where a drop step's first step goes: where the stick says, unless that is into the defender, when it goes round
    // them on that side (on the ball's, if straight at them).
    Vec2 DropAround(Player p, Vec2 d)
    {
        if (NearestOpponent(p, double.PositiveInfinity) is not Player def) return d;
        Vec2 at = SeenFrom(p, def);
        double tx = at.X - p.X, ty = at.Y - p.Y, tl = JsMath.Hypot(tx, ty);
        if (tl == 0) tl = 1;
        double ux = tx / tl, uy = ty / tl;
        double off = JsMath.Atan2(ux * d.Y - uy * d.X, ux * d.X + uy * d.Y);           // signed angle from the line to them
        if (Math.Abs(off) >= C.DROP_AROUND) return d;
        int around = Math.Sign(ux * p.Hold.Dir.Y - uy * p.Hold.Dir.X);
        double sgn = Math.Abs(off) > 0.25 ? Math.Sign(off) : around != 0 ? around : 1, a = (C.DROP_AROUND + 0.1) * sgn;
        return new Vec2(ux * JsMath.Cos(a) - uy * JsMath.Sin(a), ux * JsMath.Sin(a) + uy * JsMath.Cos(a));
    }

    // The landing spot follows the stick for the whole step: you steer the foot until it plants.
    void AimStep(Player p)
    {
        Gather hold = p.Hold;
        Vec2? d = InputDir(p);
        hold.Stopping = hold.Step == 2 && d is null && !hold.Drop;                 // nothing held on the second step: two-foot stop
        if (hold.Drop && hold.Step == 2 && d is null) d = FrameOf(p).U;            // a drop step goes on to the rim
        Vec2 dir = d ?? hold.Dir;
        if (hold.Drop && hold.Step == 1) dir = DropAround(p, dir);
        double len = hold.Stopping ? 0.8 : Num.Clamp(hold.Speed * 0.2, 1.2, 3.0);
        hold.StepDir = dir;
        hold.To = new Vec2(hold.From.X + dir.X * len, hold.From.Y + dir.Y * len);
    }

    /// <summary>Which foot a gather step is: +1 the right, -1 the left.</summary>
    public static int StepFoot(Player p, int k) => (k == 1 ? 1 : -1) * p.Hold.FirstFoot;
    /// <summary>Where a foot comes down: feet sit either side of the line of travel.</summary>
    public static Vec2 FootSpot(Vec2 at, Vec2 dir, int foot) => new(at.X - dir.Y * 0.6 * foot, at.Y + dir.X * 0.6 * foot);

    void StepMove(Player p, double dt)
    {
        Gather hold = p.Hold;
        if (hold.T < C.STEP_T)
        {
            hold.T += dt;
            AimStep(p);
            double rem = Math.Max(0.02, C.STEP_T - hold.T);
            p.Vx = (hold.To.X - p.X) / rem; p.Vy = (hold.To.Y - p.Y) / rem;
            if (hold.Step == 2 && !hold.Drop)
            {                                                              // sideways off the first step's line, so far = euro
                hold.Euro = Math.Abs((p.X - hold.From.X) * (-hold.Dir.Y) + (p.Y - hold.From.Y) * hold.Dir.X);
            }
            if (hold.T >= C.STEP_T) PlantStep(p);
            return;
        }
        hold.LandedT += dt;                                                // planted on the second step: go up now or stop
        p.Vx *= JsMath.Exp(-dt / 0.08); p.Vy *= JsMath.Exp(-dt / 0.08);
        if (hold.LandedT > 0.3) { EnterPivot(p); p.LastMove = hold.Live ? "Stopped on the second step" : "Stopped on the second step: dead dribble"; }
    }

    void PlantStep(Player p)
    {
        Gather hold = p.Hold;
        if (hold.Step == 2 && hold.Stopping)
        {
            hold.Prints.Add(FootSpot(hold.To, hold.Dir, StepFoot(p, 2)));
            EnterPivot(p); p.LastMove = hold.Live ? "Jump stop" : "Jump stop: dead dribble"; return;
        }
        hold.Prints.Add(FootSpot(hold.To, hold.StepDir, StepFoot(p, hold.Step)));
        if (hold.Step == 1)
        {
            double dx = hold.To.X - hold.From.X, dy = hold.To.Y - hold.From.Y, dl = JsMath.Hypot(dx, dy);
            if (dl == 0) dl = 1;
            hold.Dir = new Vec2(dx / dl, dy / dl);                         // the first step is the reference line
            BeginStep(p);
        }
        else if (hold.Euro > 0.8) p.LastMove = $"Euro step: {hold.Euro.ToString("F1", CultureInfo.InvariantCulture)} ft sideways";
        else if (hold.Drop) p.LastMove = "Drop step";
    }

    // The button let go while the legs are still loading: the jump is called off. The ball went up and the feet stay
    // down, so it was a pump fake. From a dribble or gather steps that picks the ball up; from a pivot the pivot foot
    // is still the one it was, and the body is back where it went up from.
    void PumpFake(Player p)
    {
        ShotState shot = p.Shot;
        if (shot.State != ShotPhase.Shooting || p.Up * 1000 >= C.LOAD) return;
        shot.State = ShotPhase.Idle; p.Up = -1; p.H = 0;
        if (shot.Pivoted) { p.Hold.State = HoldState.Pivot; p.X = shot.Gx; p.Y = shot.Gy; p.Vx = 0; p.Vy = 0; }
        else EnterPivot(p);                                                // rising into a shot picks up the dribble
        p.Hold.FakeT = 0.3; shot.Cooldown = 0.15;
        p.LastMove = "Pump fake";
        Say("Pump fake", p);
    }

    // The triple threat: the ball in both hands with the dribble still to come. Everything a dead dribble allows
    // (shoot, fake, pivot, jab with the free foot), plus putting it on the floor. A possession starts here, and so
    // does every catch.
    void TripleThreat(Player p)
    {
        EnterPivot(p);
        p.Hold.Live = true;
        p.LastMove = "Triple threat";
    }

    // Out of the triple threat and onto the floor. From here it is a dribble like any other: the next gather kills it.
    void StartDribble(Player p)
    {
        Gather hold = p.Hold;
        hold.State = HoldState.None; hold.Live = false; hold.Pivot = null; hold.Free = null; hold.Prints.Clear(); hold.FakeT = 0;
        p.Drib.Phase = 0; p.Drib.Crossing = false;
        NewBounce(p); p.Drib.Crossing = false;                             // the first bounce goes to the hand the cursor is on
        p.LastMove = "Put it on the floor";
    }

    void EnterPivot(Player p)
    {
        Gather hold = p.Hold;
        p.Vx = 0; p.Vy = 0;
        if (p.Drib.FaceA is not null) hold.Face = BodyFrameOf(p).U;        // out of the post: still facing where they were
        hold.State = HoldState.Pivot; hold.Center = new Vec2(p.X, p.Y); hold.Pivot = null; hold.Free = null; hold.FreeSide = 0; hold.Ext = 0; hold.StripT = 0;
    }

    void PivotMove(Player p, double dt)
    {
        Gather hold = p.Hold;
        p.Vx = 0; p.Vy = 0;
        ShotLine f = FrameOf(p);
        double cdx = p.Mouse.X - p.X, cdy = p.Mouse.Y - p.Y, cd = JsMath.Hypot(cdx, cdy);
        if (cd > 0.5) hold.Face = new Vec2(cdx / cd, cdy / cd);            // the body turns to follow the ball
        Vec2 face = hold.Face, perp = new(-face.Y, face.X);                // perp = the body's right
        Vec2? d = InputDir(p);
        if (hold.Pivot is null)
        {
            if (d is null) return;
            // the first foot to move is the free foot: the one on the ball's side
            hold.FreeSide = (cdx * f.R.X + cdy * f.R.Y) >= 0 ? 1 : -1;
            hold.Pivot = new Vec2(hold.Center.X - perp.X * 0.7 * hold.FreeSide, hold.Center.Y - perp.Y * 0.7 * hold.FreeSide);
            hold.Free = new Vec2(hold.Center.X + perp.X * 0.7 * hold.FreeSide, hold.Center.Y + perp.Y * 0.7 * hold.FreeSide);
            p.LastMove = $"Pivot set: {(hold.FreeSide > 0 ? "left" : "right")} foot";
        }
        Vec2 pivot = hold.Pivot.Value, free = hold.Free!.Value;
        // free foot reaches the way the stick is held, otherwise returns to stance beside the pivot (which turns with the body)
        var stance = new Vec2(pivot.X + perp.X * 1.4 * hold.FreeSide, pivot.Y + perp.Y * 1.4 * hold.FreeSide);
        Vec2 tgt = d is Vec2 dd ? new Vec2(pivot.X + dd.X * 2.6, pivot.Y + dd.Y * 2.6) : stance;
        double mx = tgt.X - free.X, my = tgt.Y - free.Y, ml = JsMath.Hypot(mx, my), stepL = 14 * dt;
        free = ml <= stepL ? tgt : new Vec2(free.X + mx / ml * stepL, free.Y + my / ml * stepL);
        hold.Free = free;
        hold.Ext = JsMath.Hypot(free.X - stance.X, free.Y - stance.Y);
        p.X = (pivot.X + free.X) / 2; p.Y = (pivot.Y + free.Y) / 2;
    }

    /// <summary>Where a held ball is, in the handler's basket's view.</summary>
    internal static BallSpot HeldBallPos(Player p)
    {
        Gather hold = p.Hold;
        if (hold.State == HoldState.Steps && p.Carry is Vec2 k) return new BallSpot(p.X + k.X, p.Y + k.Y, C.HOLD_Z);
        return new BallSpot(p.X + hold.Face.X * 0.9, p.Y + hold.Face.Y * 0.9, 3.2 + 6 * Math.Max(0, hold.FakeT));
    }
}
