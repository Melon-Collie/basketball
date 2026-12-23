namespace Basketball.Sim;

// The ball when nobody has it: a pass in the air, a deflection, a ball knocked loose, a miss coming down. It goes to
// whoever's reach it comes into first: within arm's length of the body, and no higher than their hands, which a jump
// raises. So of two players under the ball, the one in the air at the right moment takes it first. Nothing is rolled.
// Whoever gets it has the ball, and their team is on offense from then on, attacking its own basket.
//   a pass, to a teammate       caught: standing, a triple threat; on the move, gather steps with the dribble still there
//   a pass, to an opponent      intercepted, if it comes close enough (PICK_K of a teammate's reach) and they have had
//                               time to see it; thrown into them sooner, or from behind them, it comes off them
//   an opponent's hand on it    without the body there to catch it: deflected. It goes on, slower and off its line
//   nobody                      it lands, and from then it is a loose ball like any other
public sealed partial class Game
{
    void TickFreeBall(double dt)
    {
        if (Ball.Free is not FreeBall b) return;
        b.T += dt;
        if (KeepBallIn(b)) b = Ball.Free!;
        PathPoint bp = b.Now;
        bool pass = b.Kind == FreeKind.Pass;
        Player? best = null;
        double bd = 0;
        foreach (Player body in _players)
        {
            if (body.Up >= 0) continue;                                    // still coming down from their own shot, or a pass from the air
            if (body == b.From && b.T < b.FromLock) continue;              // the passer can't have it straight back, nor a handler the ball knocked off their hand
            if (body == b.Toucher && b.T < b.TouchT + C.TOUCH_LOCK) continue;   // they batted it; they haven't got hold of it
            Vec2 at = PointIn(b.Basket, body.Basket, body.Local);
            double d = JsMath.Hypot(at.X - bp.X, at.Y - bp.Y);
            bool mate = body.Team == b.Team;
            if (bp.Z <= body.CatchHeight && (!pass || bp.Z >= C.CATCH_LOW) && d <= C.CATCH_R * body.Len * (pass && !mate ? C.PICK_K : 1) && (best is null || d < bd)) { best = body; bd = d; }
        }
        if (best is not null)
        {
            Vec2 spot = PointIn(best.Basket, b.Basket, new Vec2(bp.X, bp.Y));
            if (!pass)
            {
                bool same = best.Team == b.Team;
                if (!same && !b.Rebound && b.From is Player lost) lost.Stats.To++;
                GiveBall(best, spot, b.Rebound ? (same ? "Offensive rebound" : "Rebound") : same ? "Recovered" : "Steal");
            }
            else if (best.Team == b.Team) GiveBall(best, spot, "Caught");
            else if ((b.T < Settings.React / 1000 * C.PICK_T || !SeesPass(best, b)) && b.Toucher is null) Deflect(best, b, bp, body: true);   // too quick to catch, or never saw it: off the body or the hands
            else
            {
                if (b.From is Player passer) { passer.Stats.To++; passer.LastMove = "Intercepted"; }
                GiveBall(best, spot, "Intercepted");
            }
            return;
        }
        if (!pass) return;
        if (b.Toucher is null)
        {
            foreach (Player d in _players)
            {
                if (d.Team == b.Team || d.Up >= 0 || d.Hand.Spot is not Vec2 own) continue;
                Vec2 h = PointIn(b.Basket, d.Basket, own);
                if (JsMath.Hypot(h.X - bp.X, h.Y - bp.Y) < C.STEAL_R && bp.Z >= 1 && bp.Z <= d.CatchHeight) { Deflect(d, b, bp, body: false); return; }
            }
        }
        if (b.T >= b.LandT)
        {
            b.Kind = FreeKind.Loose;                                       // nobody caught it: a loose ball
            if (b.From is Player from) from.LastMove = "Nobody there";
        }
    }

    // Can a player see a pass? Not while running away from where it was thrown: their back is to it.
    static bool SeesPass(Player d, FreeBall b)
    {
        Vec2 at = PointIn(b.Basket, d.Basket, d.Local), v = DirIn(b.Basket, d.Basket, d.LocalVelocity);
        return !(JsMath.Hypot(v.X, v.Y) > C.BLIND_V && v.X * (b.FromSpot.X - at.X) + v.Y * (b.FromSpot.Y - at.Y) < 0);
    }

    // A hand or a body on a pass: it goes on, slower and off its line, and anyone can have it. Nothing is rolled: it
    // goes off away from the side it was met on, the further the nearer that is to the ball's edge, and up off the fingers.
    void Deflect(Player def, FreeBall b, PathPoint bp, bool body)
    {
        PathPoint p0 = b.At(Math.Max(0, b.T - 0.02));
        double dt = bp.T - p0.T;
        if (dt == 0) dt = 0.01;
        double vx = (bp.X - p0.X) / dt, vy = (bp.Y - p0.Y) / dt, vl = JsMath.Hypot(vx, vy), k = C.DEFLECT_K;
        if (vl == 0) vl = 1;
        Vec2 h = PointIn(b.Basket, def.Basket, body || def.Hand.Spot is not Vec2 own ? def.Local : own);
        double lat = ((h.X - bp.X) * -vy + (h.Y - bp.Y) * vx) / vl, a = -C.DEFLECT_A * Num.Clamp(lat / C.STEAL_R, -1, 1);
        if (a == 0) a = 0.3;
        var vel = new Vec3((vx * JsMath.Cos(a) - vy * JsMath.Sin(a)) * k, (vx * JsMath.Sin(a) + vy * JsMath.Cos(a)) * k, 4);
        Fly fl = FlyBall(new Vec3(bp.X, bp.Y, bp.Z), vel, false);
        Ball.Free = new FreeBall(b.Basket, FreeKind.Loose, fl.Path, b.Team) { From = b.From, FromSpot = new Vec2(bp.X, bp.Y), Toucher = def, TouchT = 0 };
        if (b.From is Player from) from.LastMove = "Deflected";
        def.LastMove = "Deflection";
        Say("Deflection", def);
    }

    // PLACEHOLDER, until there are rules for a ball out of bounds: the court's lines are walls. A flight worked out by
    // the shot's physics knows nothing of them, so a ball that has crossed a line (or has come to rest up on the rim)
    // is flown on from there as a loose ball that does. True if the ball was given a new flight.
    bool KeepBallIn(FreeBall b)
    {
        PathPoint bp = b.Now;
        bool outX = bp.X < 0 || bp.X > Court.Width, outY = bp.Y < 0 || bp.Y > Court.Length;
        bool stuck = b.T > b.EndT && bp.Z > 1.5;
        if (!outX && !outY && !stuck) return false;
        PathPoint p0 = b.At(Math.Max(0, b.T - 0.02));
        double dt = bp.T - p0.T;
        var vel = dt > 0 ? new Vec3((bp.X - p0.X) / dt, (bp.Y - p0.Y) / dt, (bp.Z - p0.Z) / dt) : Vec3.Zero;
        if (outX) vel = vel with { X = -vel.X * 0.6 };
        if (outY) vel = vel with { Y = -vel.Y * 0.6 };
        if (stuck) vel = new Vec3(0, 2, 0);                               // off the rim, toward the floor in front of it
        Fly fl = FlyBall(new Vec3(bp.X, bp.Y, bp.Z), vel, false);
        Ball.Free = new FreeBall(b.Basket, FreeKind.Loose, fl.Path, b.Team) { From = b.From, FromSpot = b.FromSpot, Rebound = b.Rebound, Toucher = b.Toucher, TouchT = b.TouchT - b.T };
        return true;
    }

    // ---------- A shot comes down ----------
    // A shot's result is known. A miss is live from here: its flight carries on, off the rim, the glass or a hand, as a
    // loose ball. A make is seen through the net first (TickBall), and then AfterMake.
    void ShotDecided(BallFlight b)
    {
        if (b.Toucher is Player t && Last is { Out.Touched: true }) { t.LastMove = Last.Out.Big == "Blocked" ? "Block" : "Deflection"; Say(t.LastMove, t); }
        if (b.Made) return;
        Ball.Flight = null;
        Ball.Free = new FreeBall(b.Basket, FreeKind.Loose, b.Path, b.Shooter.Team)
        {
            From = b.Shooter, FromSpot = b.Shooter.Local, Rebound = true, Toucher = b.Toucher, TouchT = b.TouchT ?? 0, T = b.T,
        };
    }

    // A shot that never had a flight worked out (it could not reach the rim) has come down short: loose from there.
    void CannedShotDown(BallFlight c)
    {
        Fly fl = FlyBall(new Vec3(c.Tx, c.Ty, PassBallR), new Vec3(c.Vx, c.Vy, 0), false);
        Ball.Flight = null;
        Ball.Free = new FreeBall(c.Basket, FreeKind.Loose, fl.Path, c.Shooter.Team) { From = c.Shooter, FromSpot = c.Shooter.Local, Rebound = true };
    }

    // PLACEHOLDER, until there are rules (a score, an inbound pass, a clock): after a made basket the ball is handed to
    // the nearest player of a team that was scored on, who is put on a spot inbounds beside that basket, holding it in
    // a triple threat. With nobody on another team, the scorer has it back where they stand.
    void AfterMake(Player scorer)
    {
        Ball.Flight = null;
        Basket hoop = scorer.Basket;
        Player? to = null;
        double td = 0;
        foreach (Player o in _players)
        {
            if (o.Team == scorer.Team) continue;
            Vec2 at = PointIn(hoop, o.Basket, o.Local);
            double d = JsMath.Hypot(at.X - Rim.X, at.Y - Rim.Y);
            if (to is null || d < td) { to = o; td = d; }
        }
        if (to is null) { scorer.Vx = 0; scorer.Vy = 0; GiveBall(scorer, scorer.Local, ""); return; }
        Vec2 spot = PointIn(to.Basket, hoop, new Vec2(Rim.X + 4, 2.5));
        to.X = spot.X; to.Y = spot.Y; to.Vx = 0; to.Vy = 0;
        if (to.JumpT >= 0) { to.JumpT = -1; to.H = 0; }
        GiveBall(to, spot, "Inbound");
    }

    // ---------- Getting the ball ----------
    // A player has the ball: caught, intercepted, stolen, picked up or handed over. From here they are the handler and
    // their team is on offense. Standing (or in the air) it is a triple threat: held in both hands with the dribble
    // still to come. On the move it is gather steps, so a catch on a cut can be finished, with the dribble still there.
    // at: where the ball was, in their view. word: what to call it, or empty to say nothing.
    void GiveBall(Player p, Vec2 at, string word)
    {
        Ball.Owner = p; Ball.Last = p; Ball.HeldT = 0;
        Ball.Free = null; Ball.Flight = null;
        ShotState shot = p.Shot;
        Dribble drib = p.Drib;
        Gather hold = p.Hold;
        shot.State = ShotPhase.Idle; shot.Cooldown = 0.1;
        drib.Phase = 0; drib.Crossing = false; drib.Post = false; drib.FaceA = null; drib.Spin = 0; drib.Hold = 0;
        hold.Prints.Clear(); hold.FakeT = 0; hold.Drop = false;
        hold.Face = FrameOf(p).U;
        p.Carry = null; p.Passing = null; p.Flash = null;
        // on offense now: no stance or hand of a defender's
        foreach (Player m in _players)
        {
            if (m.Team != p.Team) continue;
            m.Hand.Spot = null; m.Hand.Velocity = Vec2.Zero; m.Hand.SwipeT = -1; m.HandUp = 0; m.Stance.Boxing = false; m.Stance.Wide = false;
        }
        p.Hand.SwipeCd = 0; p.Hand.OffT = 0;
        p.Stance.Facing = null; p.Stance.Screen = false; p.Stance.ScreenT = 0;
        double sp = JsMath.Hypot(p.Vx, p.Vy);
        if (sp < C.GATHER_SPEED || p.JumpT >= 0) { TripleThreat(p); p.LastMove = word.Length > 0 ? word : "Triple threat"; }
        else
        {
            hold.State = HoldState.Steps; hold.Step = 0; hold.T = 0; hold.Speed = sp; hold.Dir = new Vec2(p.Vx / sp, p.Vy / sp); hold.Euro = 0; hold.JumpStop = false;
            hold.LandedT = 0; hold.FirstFoot = 1; hold.Live = true;
            StartCarry(p, at.X, at.Y); BeginStep(p);
            p.LastMove = word == "Caught" ? "Caught on the move" : word;
        }
        if (word.Length > 0) Say(p.LastMove, p);
    }
}
