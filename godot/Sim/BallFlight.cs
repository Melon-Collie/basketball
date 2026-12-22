namespace Basketball.Sim;

/// <summary>
/// What a ball out of the hands is doing: on a simulated path; on a canned flight (a launch that could not reach its
/// target comes up well short); bouncing away; or dropping through the net.
/// </summary>
public enum BallPhase { Path, Flight, Bounce, Drop }

/// <summary>
/// A ball out of the hands. A simulated flight is written once and only read after that. Everything is in the view
/// of the basket it was shot at.
/// </summary>
public sealed class BallFlight
{
    internal BallFlight(Basket basket, BallPhase phase) { Basket = basket; Phase = phase; }

    public Basket Basket { get; }
    public BallPhase Phase { get; internal set; }
    /// <summary>s into this phase.</summary>
    public double T { get; internal set; }

    // On a path.
    public IReadOnlyList<PathPoint> Path { get; internal init; } = Array.Empty<PathPoint>();
    public bool Made { get; internal init; }
    /// <summary>When the result is known: through the net, or the first time the ball drops below the rim after its peak.</summary>
    public double DecideT { get; internal init; }
    public double EndT { get; internal init; }
    /// <summary>When it first came off the rim, the glass or a hand, which everyone can see; null if it never did.</summary>
    public double? HitT { get; internal init; }
    /// <summary>The result has been called out, and the shooter has the ball back.</summary>
    public bool Announced { get; internal set; }
    public double RelZ { get; internal init; }
    public double RimDist { get; internal init; }
    /// <summary>The player whose arm touched it, and when.</summary>
    public Player? Toucher { get; internal init; }
    public double? TouchT { get; internal init; }

    // A canned flight, and the bounce after it.
    internal double Dur, Sx, Sy, Tx, Ty, Hmax, Bx, By, Vx, Vy;
    internal bool Make, Blocked;
}

/// <summary>The ball: whose it is, and its flight while it is out of their hands.</summary>
public sealed class Ball
{
    internal Ball(Player owner) { Owner = owner; }

    /// <summary>The player who has the ball, or who shot it and, in the shot lab, gets it back.</summary>
    public Player Owner { get; internal set; }
    /// <summary>The ball in flight, or null while it is in its owner's hands.</summary>
    public BallFlight? Flight { get; internal set; }
}

/// <summary>What is left of the last simulated shot, for a replay: its path, what it touched, where it left the hand, whether it went in.</summary>
public sealed record FlightRecord(IReadOnlyList<PathPoint> Path, IReadOnlyList<Contact> Contacts, Vec3 From, bool Made, Basket Basket);

public sealed partial class Game
{
    /// <summary>The last simulated shot, in the view of the basket it was shot at.</summary>
    public FlightRecord? LastFlight { get; private set; }

    // when the result is known: through the net, or the first time the ball drops below the rim after its peak
    static double DecideTime(ShotResult res)
    {
        if (res.Made) return res.MadeAt!.Value;
        IReadOnlyList<PathPoint> path = res.Path;
        int apex = 0;
        for (int i = 1; i < path.Count; i++) if (path[i].Z > path[apex].Z) apex = i;
        for (int i = apex + 1; i < path.Count; i++) if (path[i].Z < 9.2) return path[i].T;
        return path[^1].T;
    }

    void StartPathBall(Player p, Flown shot)
    {
        ShotResult res = shot.Res;
        Launch L = shot.L;
        Contact? hit = null;
        foreach (Contact k in res.Contacts) if (k.Type is ContactType.Rim or ContactType.Board or ContactType.Hand) { hit = k; break; }   // the first thing it came off, which everyone can see
        double rimDist = JsMath.Hypot(L.Pos.X - Physics.Rim.X, L.Pos.Y - Physics.Rim.Y);
        Ball.Flight = new BallFlight(p.Basket, BallPhase.Path)
        {
            Path = res.Path, Made = res.Made, DecideT = DecideTime(res), EndT = res.Path[^1].T, HitT = hit?.T,
            RelZ = L.Pos.Z, RimDist = rimDist != 0 ? rimDist : 1, Toucher = shot.Toucher, TouchT = res.TouchT,
        };
        LastFlight = new FlightRecord(res.Path, res.Contacts, L.Pos, res.Made, p.Basket);
    }

    /// <summary>Where a ball on a path is, t seconds into it.</summary>
    public static PathPoint PathAt(BallFlight b, double t)
    {
        int i = 0;
        while (i < b.Path.Count - 1 && b.Path[i + 1].T <= t) i++;
        return b.Path[i];
    }

    // Canned ball flight for a launch that can't reach its target: it comes up well short and goes out.
    void LaunchBall(Player p, ShotLine f, double dur, double hmax)
    {
        double sx = p.X, sy = p.Y;
        int sd = p.Drib.Side != 0 ? p.Drib.Side : 1;
        Ball.Flight = new BallFlight(p.Basket, BallPhase.Flight)
        {
            Dur = dur, Sx = sx, Sy = sy, Tx = sx + f.R.X * sd * 7 + f.U.X * 1.5, Ty = sy + f.R.Y * sd * 7 + f.U.Y * 1.5, Hmax = hmax, Make = false, Blocked = true,
        };
    }

    // The ball in the air, and the timers that run whether or not the ball is live.
    void TickBall(double dt)
    {
        Player owner = Ball.Owner;
        if (Ball.Flight is BallFlight b && b.Phase == BallPhase.Path)
        {
            b.T += dt;
            if (!b.Announced && b.T >= b.DecideT)
            {
                b.Announced = true;
                if (b.Made) { _fx.Add(new FloatingText(FxKind.Ring, "", null)); Say(Last!.Out.Sub == "And one" ? "And one!" : Last.Out.Big); }
                else Say(Last!.Out.Big == "Blocked" ? "Blocked" : Last.Out.Sub);
                owner.Shot.State = ShotPhase.Idle; owner.Shot.Cooldown = 0.35;
                // Under the rules, this is where the shot is scored, or the miss becomes a loose ball. In the lab the shooter has it back.
            }
            if (b.T > b.EndT + 0.2) Ball.Flight = null;
        }
        else if (Ball.Flight is BallFlight c)
        {
            c.T += dt;
            if (c.Phase == BallPhase.Flight && c.T >= c.Dur)
            {
                c.T = 0;
                if (c.Blocked) { c.Phase = BallPhase.Bounce; c.Bx = c.Tx; c.By = c.Ty; c.Vx = (c.Tx - c.Sx) * 1.2; c.Vy = (c.Ty - c.Sy) * 1.2; }
                else if (c.Make) { c.Phase = BallPhase.Drop; _fx.Add(new FloatingText(FxKind.Ring, "", null)); Say(Last!.Out.Sub == "And one" ? "And one!" : Last.Out.Big); }
                else { c.Phase = BallPhase.Bounce; c.Bx = c.Tx; c.By = c.Ty; Say(Last!.Out.Sub); }
                owner.Shot.State = ShotPhase.Idle; owner.Shot.Cooldown = 0.35;
            }
            else if (c.Phase == BallPhase.Bounce)
            {
                c.Bx += c.Vx * dt; c.By += c.Vy * dt; c.Vx *= JsMath.Exp(-dt * 1.5); c.Vy *= JsMath.Exp(-dt * 1.5);
                if (c.T > 0.9) Ball.Flight = null;
            }
            else if (c.Phase == BallPhase.Drop && c.T > 0.4) Ball.Flight = null;
        }
        foreach (Player p in _players)
        {
            if (p.Shot.Cooldown > 0) p.Shot.Cooldown -= dt;
            if (p.Flash is MeterFlash m) { m.T -= dt; if (m.T <= 0) p.Flash = null; }
        }
        _fx.RemoveAll(o => (o.Age += dt) >= 1.1);
    }
}
