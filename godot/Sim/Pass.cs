namespace Basketball.Sim;

/// <summary>How a pass is thrown.</summary>
public enum PassKind { Chest, Bounce, Lob }

// Passing. The pass button, with the ball: a tap is a chest pass, a second press before it is gone makes it a bounce
// pass, and a hold is a lob, the higher the longer it is held, thrown on the let-go. Every pass has a wind-up: the
// ball leaves WIND after the press, and where it goes is read then, as it leaves. In the air there is no wind-up: it
// goes at once, as a chest pass (the drive and kick).
// There is no target and no lock-on. A pass is aimed by a direction (PlayerInput.PassAim; a stick at rest is the way
// the body faces) or at the cursor's spot. Nothing about it knows who it is for: it is a ball with a flight, and it
// goes to whoever's reach it comes into first (LooseBall.cs).
public sealed partial class Game
{
    const double PassBallR = 0.4, PassG = 32.2;

    bool CanPass(Player p) => HasBall(p) && p.JumpT < 0;

    void PassPressed(Player p)
    {
        if (p.Passing is PassWindup ps) { if (!ps.Held && !ps.Lob && ps.T < C.WIND) ps.Taps = 2; return; }
        if (!CanPass(p)) return;
        if (p.Shot.State == ShotPhase.Shooting) { if (p.Up * 1000 >= C.LOAD) ThrowPass(p, PassKind.Chest, 0); return; }   // a jump pass; while the legs load, nothing
        if (p.Shot.State != ShotPhase.Idle) return;
        p.Passing = new PassWindup();
    }

    void PassReleased(Player p)
    {
        if (p.Passing is not PassWindup ps) return;
        ps.Held = false;
        if (ps.Lob) ThrowPass(p, PassKind.Lob, LobLift(ps.T));
    }

    static double LobLift(double t) => C.LOB_LIFT0 + (C.LOB_LIFT1 - C.LOB_LIFT0) * Num.Clamp((t - C.LOB_T) / (C.LOB_FULL - C.LOB_T), 0, 1);

    // The wind-up: lost if the ball is, called off by going up (a pass fake into a shot).
    void PassTick(Player p, double dt)
    {
        if (p.Passing is not PassWindup ps) return;
        if (!HasBall(p) || p.Shot.State != ShotPhase.Idle) { p.Passing = null; return; }
        ps.T += dt;
        if (ps.Held && ps.Taps == 1 && ps.T >= C.LOB_T) ps.Lob = true;
        if (ps.Lob) { if (ps.Held && ps.T > 2) ThrowPass(p, PassKind.Lob, LobLift(ps.T)); return; }
        if (ps.T >= C.WIND) ThrowPass(p, ps.Taps > 1 ? PassKind.Bounce : PassKind.Chest, 0);
    }

    /// <summary>A pass's launch: its speed along the floor and up, and the time to get where it is thrown for.</summary>
    internal readonly record struct PassSpeed(double Vh, double Vz, double T);

    // How a pass flies: along the floor at its speed, and up and down as a thrown ball does. d: ft along the floor;
    // z0, z1: ft up where it leaves and where it is meant to be caught.
    static PassSpeed PassLaunch(PassKind kind, double d, double z0, double z1, double lift)
    {
        if (kind == PassKind.Lob)
        {
            double zA = Math.Max(z0, z1) + lift, vz = Math.Sqrt(2 * PassG * (zA - z0)), t = vz / PassG + Math.Sqrt(2 * (zA - z1) / PassG);
            return new PassSpeed(d / t, vz, t);
        }
        bool bounce = kind == PassKind.Bounce;
        double vh = bounce ? C.BOUNCE_V : C.CHEST_V, t1 = (bounce ? d * C.BOUNCE_AT : d) / vh, zEnd = bounce ? PassBallR : z1;
        return new PassSpeed(vh, (zEnd - z0 + PassG * t1 * t1 / 2) / t1, d / vh);
    }

    /// <summary>A flight worked out ahead: its path, when it first hits the floor unplanned, and when it ends.</summary>
    internal readonly record struct Fly(List<PathPoint> Path, double LandT, double EndT);

    // A ball thrown from pos at vel, flown on: off the floor (a bounce pass's one planned bounce keeps its speed along
    // the floor), then rolling, until it stops. Everything in one basket's view.
    // PLACEHOLDER, until there are rules for a ball out of bounds: the court's lines are walls, and the ball comes
    // back off them with 0.6 of its speed.
    Fly FlyBall(Vec3 pos, Vec3 vel, bool planned)
    {
        const double dt = 1.0 / 240, wall = 0.6;
        double x0 = PassBallR, x1 = Court.Width - PassBallR, y0 = PassBallR, y1 = Court.Length - PassBallR;
        double px = Num.Clamp(pos.X, x0, x1), py = Num.Clamp(pos.Y, y0, y1), pz = Math.Max(pos.Z, PassBallR), vx = vel.X, vy = vel.Y, vz = vel.Z, t = 0;
        var pts = new List<PathPoint> { new(0, px, py, pz) };
        double? landT = null;
        bool rolling = false;
        int bounces = 0;
        while (t < 5)
        {
            t += dt;
            if (rolling)
            {
                double sp = JsMath.Hypot(vx, vy), k = sp > 0 ? Math.Max(0, 1 - 8 * dt / sp) : 0;
                vx *= k; vy *= k;
            }
            else vz -= PassG * dt;
            px += vx * dt; py += vy * dt; pz += vz * dt;
            if (px < x0) { px = x0; vx = -vx * wall; } else if (px > x1) { px = x1; vx = -vx * wall; }
            if (py < y0) { py = y0; vy = -vy * wall; } else if (py > y1) { py = y1; vy = -vy * wall; }
            if (!rolling && pz <= PassBallR && vz < 0)
            {
                pz = PassBallR;
                if (planned && bounces == 0) vz = -vz * C.E_FLOOR;
                else
                {
                    landT ??= t;
                    vz = -vz * 0.55; vx *= 0.8; vy *= 0.8;
                    if (vz < 2) { vz = 0; rolling = true; }
                }
                bounces++;
            }
            pts.Add(new PathPoint(t, px, py, pz));
            if (rolling && JsMath.Hypot(vx, vy) < 0.3) break;
        }
        return new Fly(pts, landT ?? t, t);
    }

    // The way a body with the ball faces, as a unit vector in its basket's view.
    static Vec2 FaceOf(Player p) => p.Hold.State == HoldState.Pivot ? p.Hold.Face : p.Hold.State == HoldState.Steps ? p.Hold.StepDir : BodyFrameOf(p).U;

    // Where a pass is thrown for. The ball flies on past it; the spot only sets how far, and so how high, it is thrown.
    //   aimed by direction   a line, not a spot, read now, as the ball leaves; with no direction held, the way the
    //                        body faces. How far along it: as far as the teammate the line points at will be when it
    //                        gets there, or PASS_RANGE with nobody that way. With any number of teammates, the one a
    //                        line points at is the one least off it, of those ahead and no more than 45° to a side.
    //   aimed at the cursor  the cursor's spot.
    // Either way, aimed within MAGNET_R of where a teammate will be when it gets there, it is pulled toward that
    // (Settings.PassAssist): toward the teammate who will be nearest the spot.
    Vec3 PassTarget(Player p, PassKind kind, double lift, Vec3 from)
    {
        double z1 = kind == PassKind.Lob ? C.LOB_Z : C.CHEST_Z;
        double tx = p.Mouse.X, ty = p.Mouse.Y;
        if (p.PassAim is Vec2 aim)
        {
            double l = JsMath.Hypot(aim.X, aim.Y);
            Vec2 fc = FaceOf(p);
            double ux = l > 1e-3 ? aim.X / l : fc.X, uy = l > 1e-3 ? aim.Y / l : fc.Y;
            double Along(double x, double y) => (x - from.X) * ux + (y - from.Y) * uy;
            Player? on = null;
            double least = 1;
            foreach (Player m in _players)
            {
                if (m == p || m.Team != p.Team) continue;
                double a = Along(m.X, m.Y), off = Math.Abs((m.X - from.X) * uy - (m.Y - from.Y) * ux);
                if (a > 4 && off / a <= least) { least = off / a; on = m; }
            }
            double d = C.PASS_RANGE;
            if (on is not null)
            {
                double t0 = PassLaunch(kind, Num.Clamp(Along(on.X, on.Y), 4, 60), from.Z, z1, lift).T, ahead = Along(on.X + on.Vx * t0, on.Y + on.Vy * t0);
                if (ahead > 4) d = Math.Min(ahead, 60);
            }
            tx = from.X + ux * d; ty = from.Y + uy * d;
        }
        double est = PassLaunch(kind, Math.Max(2, JsMath.Hypot(tx - from.X, ty - from.Y)), from.Z, z1, lift).T;
        Vec2? lead = null;
        double ld = C.MAGNET_R;
        foreach (Player m in _players)
        {
            if (m == p || m.Team != p.Team) continue;
            var at = new Vec2(Num.Clamp(m.X + m.Vx * est, FloorX0, FloorX1), Num.Clamp(m.Y + m.Vy * est, FloorY0, FloorY1));
            double md = JsMath.Hypot(at.X - tx, at.Y - ty);
            if (md < ld) { ld = md; lead = at; }
        }
        if (lead is Vec2 to) { double k = Settings.PassAssist / 100; tx += (to.X - tx) * k; ty += (to.Y - ty) * k; }
        double dx = tx - from.X, dy = ty - from.Y, dd = JsMath.Hypot(dx, dy);
        if (dd < 2)
        {
            ShotLine f = FrameOf(p);
            double ux = dd > 0.01 ? dx / dd : f.U.X, uy = dd > 0.01 ? dy / dd : f.U.Y;
            tx = from.X + ux * 2; ty = from.Y + uy * 2;
        }
        return new Vec3(tx, ty, z1);
    }

    static string PassName(PassKind kind) => kind switch { PassKind.Bounce => "Bounce pass", PassKind.Lob => "Lob", _ => "Chest pass" };

    // The ball leaves the hands: from where it is, toward where it is aimed, now.
    void ThrowPass(Player p, PassKind kind, double lift)
    {
        bool air = p.Shot.State == ShotPhase.Shooting;
        Vec3 from;
        if (air) { AirBallSpot b = AirBall(p); from = new Vec3(b.X, b.Y, b.Z); }
        else { BallSpot b = p.Hold.State == HoldState.None ? DribbleBallPos(p) : HeldBallPos(p); from = new Vec3(b.X, b.Y, kind == PassKind.Lob ? 5.5 : C.PASS_Z); }
        Vec3 to = PassTarget(p, kind, lift, from);
        double d = JsMath.Hypot(to.X - from.X, to.Y - from.Y);
        PassSpeed L = PassLaunch(kind, d, from.Z, to.Z, lift);
        double ux = (to.X - from.X) / d, uy = (to.Y - from.Y) / d;
        Fly fl = FlyBall(from, new Vec3(ux * L.Vh, uy * L.Vh, L.Vz), kind == PassKind.Bounce);
        Ball.Owner = null;
        Ball.Free = new FreeBall(p.Basket, FreeKind.Pass, fl.Path, p.Team) { LandT = fl.LandT, ArriveT = L.T, From = p, FromSpot = new Vec2(from.X, from.Y), FromLock = C.PASS_LOCK };
        if (air) { p.Shot.State = ShotPhase.Idle; p.Flash = null; }
        p.Shot.Cooldown = 0.3;
        LoseBall(p);
        p.LastMove = air ? "Jump pass" : PassName(kind);
        Say(p.LastMove, p);
    }

    // What a player who had the ball is left with when it is gone: no gather, no pivot, no post stance, no wind-up.
    static void LoseBall(Player p)
    {
        Gather hold = p.Hold;
        hold.State = HoldState.None; hold.Live = false; hold.Pivot = null; hold.Free = null; hold.Prints.Clear(); hold.FakeT = 0;
        p.Drib.Post = false; p.Drib.FaceA = null; p.Drib.Spin = 0;
        p.Carry = null; p.Passing = null;
    }
}
