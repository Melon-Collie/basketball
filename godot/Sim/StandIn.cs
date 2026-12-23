namespace Basketball.Sim;

/// <summary>
/// A PLACEHOLDER brain, so that one person can try a game with every other player doing something. It is not the
/// game's AI and is not meant to grow into it: it has no reads, no reaction time and no plan, and it keeps nothing
/// from one tick to the next. It sees only what anyone can see of a game (its public state), and answers with an
/// input like a person's.
///   on defense       guard the opponent in the same place on their team's list (the nearest, if there is none):
///                    stand between them and the basket, 3.5 ft off the ball or 5 ft off anyone else, a hand up; go
///                    up as the man in front lets the ball go, which is a little late: a contest, seldom a block
///   a loose ball     the nearest of each team goes and gets it, and jumps for one just overhead
///   on offense       without the ball, go to a spot (top, wings, corners, by place on the team's list) and face the
///                    ball. With it: a long way from the basket, dribble it up to that spot; there, hold it, and after
///                    two seconds pass to a teammate with nobody in the way (after five, to the nearest whatever is in
///                    the way). Shoot when alone within 8 ft of the rim; and, so that shots get taken at all, from
///                    anywhere in range during the last three seconds of every twelve on the game's clock
/// </summary>
public static class StandIn
{
    // Where the offense stands, in the view of the basket it attacks: the top, the wings, the corners.
    static readonly Vec2[] Spots = { new(25, 30), new(9, 23), new(41, 23), new(4, 7), new(46, 7) };

    public static PlayerInput For(Game g, Player p)
    {
        Vec2 me = p.Position;
        var inp = new PlayerInput { Cursor = me };
        if (g.Handler == p) return WithBall(g, p);
        if (g.BallState == BallState.Loose && g.BallPosition is Vec3 ball && NearestOfTeam(g, p, new Vec2(ball.X, ball.Y)))
        {
            var to = new Vec2(ball.X, ball.Y);
            Go(ref inp, me, to, 0.3);
            inp.Shoot = Dist(me, to) < 1.6 && ball.Z > 8 && ball.Z < 10.5;
            return inp;
        }
        return g.OnOffense(p) ? Spacing(g, p) : Defend(g, p);
    }

    static double Dist(Vec2 a, Vec2 b) => JsMath.Hypot(a.X - b.X, a.Y - b.Y);

    // Hold the stick toward a spot: all the way from far off, easing in, and not at all once there.
    static void Go(ref PlayerInput inp, Vec2 me, Vec2 to, double within)
    {
        double d = Dist(me, to);
        if (d < within) return;
        double k = Math.Min(1, d / 3) / d;
        inp.Move = new Vec2((to.X - me.X) * k, (to.Y - me.Y) * k);
    }

    static int PlaceOnTeam(Game g, Player p)
    {
        int n = 0;
        foreach (Player o in g.Players) { if (o == p) break; if (o.Team == p.Team) n++; }
        return n;
    }

    static bool NearestOfTeam(Game g, Player p, Vec2 to)
    {
        double mine = Dist(p.Position, to);
        foreach (Player o in g.Players) if (o != p && o.Team == p.Team && (Dist(o.Position, to) < mine || (Dist(o.Position, to) == mine && o.Id < p.Id))) return false;
        return true;
    }

    static PlayerInput Spacing(Game g, Player p)
    {
        Vec2 me = p.Position, spot = p.Basket.ToCourt(Spots[PlaceOnTeam(g, p) % Spots.Length]);
        var inp = new PlayerInput { Cursor = me };
        Go(ref inp, me, spot, 0.5);
        inp.Gather = Dist(me, spot) < 1.5;                                 // there: turn and face the ball
        return inp;
    }

    static PlayerInput Defend(Game g, Player p)
    {
        Vec2 me = p.Position;
        var inp = new PlayerInput { Cursor = me };                         // the cursor on the body: a hand up at the ball
        int place = PlaceOnTeam(g, p), n = 0;
        Player? man = null, near = null;
        foreach (Player o in g.Players)
        {
            if (o.Team == p.Team) continue;
            if (n++ == place) man = o;
            if (near is null || Dist(o.Position, me) < Dist(near.Position, me)) near = o;
        }
        man ??= near;
        if (man is null) return inp;
        Vec2 at = man.Position, hoop = man.Basket.Rim;
        double far = Dist(at, hoop), gap = Math.Min(man == g.Handler ? 3.5 : 5, far * 0.6);
        Vec2 spot = far > 1e-6 ? new Vec2(at.X + (hoop.X - at.X) / far * gap, at.Y + (hoop.Y - at.Y) / far * gap) : at;
        Go(ref inp, me, spot, 0.3);
        inp.Shoot = man.Shot.State == ShotPhase.Shooting && man.Shot.T >= man.Shot.Line - 60 && Dist(me, at) < 5;   // late: a contest, seldom a block
        return inp;
    }

    static PlayerInput WithBall(Game g, Player p)
    {
        Vec2 me = p.Position, rim = p.Basket.Rim;
        double toRim = Dist(me, rim);
        Vec2 ahead = toRim > 1e-6 ? new Vec2((rim.X - me.X) / toRim, (rim.Y - me.Y) / toRim) : new Vec2(0, 1);
        var inp = new PlayerInput { Cursor = new Vec2(me.X + ahead.X, me.Y + ahead.Y) };   // the ball in tight, in front
        if (p.Shot.State == ShotPhase.Shooting)
        {
            inp.Cursor = rim; inp.Shoot = p.Shot.T < p.Shot.Line;          // up: aim at the rim and let go on the line
            return inp;
        }
        double held = g.Ball.HeldT, foe = double.PositiveInfinity;
        foreach (Player o in g.Players) if (o.Team != p.Team) foe = Math.Min(foe, Dist(o.Position, me));
        bool late = g.Tick % 1440 >= 1080;                                 // a crude shot clock, off the game's own
        if ((toRim < 8 && foe > 6) || ((late || held > 8) && toRim < 26))
        {
            inp.Cursor = rim; inp.Shoot = g.Tick % 20 != 0;                // press, and press again if the jump did not start
            return inp;
        }
        bool dead = p.Hold.State == HoldState.Pivot && !p.Hold.Live;
        if (toRim > 26 && !dead)
        {
            // a long way out: put it on the floor and bring it up to this player's spot
            inp.Gather = p.Hold.State != HoldState.None && g.Tick % 10 < 5;
            Go(ref inp, me, p.Basket.ToCourt(Spots[PlaceOnTeam(g, p) % Spots.Length]), 0.5);
            return inp;
        }
        // a teammate to pass to, of those with the way clear (which of them changes every three seconds); after five
        // seconds with nobody clear, the nearest
        var open = new List<Player>();
        Player? any = null;
        foreach (Player m in g.Players)
        {
            if (m == p || m.Team != p.Team) continue;
            double d = Dist(m.Position, me);
            if (d < 5) continue;
            if (any is null || d < Dist(any.Position, me)) any = m;
            bool clear = true;
            foreach (Player o in g.Players) if (o.Team != p.Team && OffLine(o.Position, me, m.Position) < 3) clear = false;
            if (clear) open.Add(m);
        }
        Player? to = open.Count > 0 ? open[g.Tick / 360 % open.Count] : held > 5 ? any : null;
        if (held > 2 && to is not null)
        {
            inp.PassAim = new Vec2(to.Position.X - me.X, to.Position.Y - me.Y);
            inp.Pass = g.Tick % 45 == 0;                                   // a tap: a chest pass, gone a moment later
        }
        else if (any is not null) inp.PassAim = new Vec2(any.Position.X - me.X, any.Position.Y - me.Y);   // a pass already wound up still has somewhere to go
        return inp;
    }

    // How far a spot is from the line between two others.
    static double OffLine(Vec2 o, Vec2 a, Vec2 b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy, t = l2 > 0 ? Num.Clamp(((o.X - a.X) * dx + (o.Y - a.Y) * dy) / l2, 0, 1) : 0;
        return JsMath.Hypot(a.X + dx * t - o.X, a.Y + dy * t - o.Y);
    }
}
