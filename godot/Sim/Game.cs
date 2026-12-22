namespace Basketball.Sim;

/// <summary>One player to start a game with: their team, where they stand on the court, and their body (null for the anchor's).</summary>
public sealed record PlayerSetup(int Team, Vec2 Start, BodyFrame? Frame = null)
{
    /// <summary>
    /// For the player who starts with the ball: holding it in both hands with the dribble still to come (the triple
    /// threat, where every catch and every possession will start), not already dribbling as in the shot lab.
    /// </summary>
    public bool TripleThreat { get; init; }
}

public sealed class GameOptions
{
    /// <summary>The game's random stream.</summary>
    public int Seed { get; init; } = 1;
    public Court Court { get; init; } = Court.Half();
    /// <summary>Who is playing. The first has the ball.</summary>
    public IReadOnlyList<PlayerSetup> Players { get; init; } = new[] { new PlayerSetup(0, new Vec2(25, 26)) };
    /// <summary>
    /// The basket each team attacks, by team number, as a place in Court.Baskets. Left out, team 0 attacks the first
    /// basket, team 1 the second, and so on round, which on a half court is the one basket for everyone.
    /// </summary>
    public IReadOnlyList<int>? Attacks { get; init; }
}

/// <summary>
/// The game: any number of players, one ball, and all the rules of what a player does with it: movement, dribbling,
/// gathers and pivots, the jump, the shot and its release. It knows nothing of how it is drawn or where its input
/// comes from. The same seed and the same inputs always produce the same game.
///
/// This is the shot lab's game: no score and no whistles, and the ball comes back to the shooter after every shot.
/// Passing, defenders that move, loose balls and the rules of a game are still to come; where the code would branch
/// on them, it says so.
///
/// Everything a player does with the ball is worked out in the view of the basket their team attacks (see Basket),
/// which is the one view the rules were written in, so the same code serves both ends of a full court.
/// Units: feet, seconds, and ms where noted.
/// </summary>
public sealed partial class Game
{
    /// <summary>Seconds per step.</summary>
    public const double TickSeconds = 1.0 / 120;

    static readonly Vec2 Rim = Basket.LocalRim;

    readonly Player[] _players;
    readonly List<FloatingText> _fx = new();
    readonly NoiseSettings _noise = NoiseSettings.Default.Clone();

    public Game(GameOptions options)
    {
        Court = options.Court;
        Random = new GameRandom(options.Seed);
        if (options.Players.Count == 0) throw new ArgumentException("A game needs at least one player.", nameof(options));
        _players = new Player[options.Players.Count];
        for (int i = 0; i < _players.Length; i++)
        {
            PlayerSetup s = options.Players[i];
            int basket = options.Attacks is { } a ? a[s.Team] : s.Team % Court.Baskets.Count;
            _players[i] = new Player(i, s.Team, Court.Baskets[basket], s.Frame ?? BodyFrames.Anchor, s.Start);
        }
        Ball = new Ball(_players[0]);
        if (options.Players[0].TripleThreat) TripleThreat(_players[0]);
    }

    public Court Court { get; }
    public IReadOnlyList<Player> Players => _players;
    public Settings Settings { get; } = new();
    /// <summary>Steps taken.</summary>
    public int Tick { get; private set; }
    /// <summary>Seconds played.</summary>
    public double SimT { get; private set; }
    public GameRandom Random { get; }
    public Ball Ball { get; }

    /// <summary>The player with the ball in their hands, or null while it is in the air.</summary>
    public Player? Handler => BallFree() ? Ball.Owner : null;

    /// <summary>
    /// Does its owner have the ball? Not while a shot is in the air and undecided. (Under the rules of a game, also
    /// not while it is loose or dead.)
    /// </summary>
    bool BallFree() => Ball.Flight is null || (Ball.Flight.Phase == BallPhase.Path && Ball.Flight.Announced);
    bool HasBall(Player p) => Ball.Owner == p && BallFree();

    // Where a player's center can be, in their basket's view: anywhere on the floor, up to their own width from its
    // lines. That includes the baseline and the floor under the backboard, whose bottom edge is 9.5 ft up.
    const double FloorX0 = 0.6, FloorX1 = 49.4, FloorY0 = 0.6;
    double FloorY1 => Court.Length - 0.6;

    /// <summary>
    /// One tick. One input for each player, in the order of Players. Presses and releases are read off the change
    /// since the last tick.
    ///   Shoot    pressed, with the ball: leave the floor. Let go: in the air, the ball goes; before the feet have
    ///            left, a pump fake
    ///   Gather   pick the dribble up, or put a ball that has not been dribbled yet on the floor
    ///   Body     held, on the dribble: the post stance
    /// </summary>
    public void Step(ReadOnlySpan<PlayerInput> inputs)
    {
        if (inputs.Length != _players.Length) throw new ArgumentException($"{_players.Length} players need {_players.Length} inputs, not {inputs.Length}.", nameof(inputs));
        for (int i = 0; i < _players.Length; i++)
        {
            Player p = _players[i];
            PlayerInput inp = inputs[i];
            HeldDir(p.Basket.DirToLocal(inp.Move), out p.Dir, out p.DirM);
            p.Post = inp.Body;
            p.Mouse = p.Basket.ToLocal(inp.Cursor);
            if (p == Ball.Owner)
            {
                if (inp.Gather && !p.PrevGather) GatherPressed(p);
                if (inp.Shoot && !p.PrevShoot) TakeOff(p);
                if (!inp.Shoot && p.PrevShoot) ReleaseNow(p);
                // Pass: passing is not here yet.
            }
            // A player without the ball: jumping for it, calling for it, a defender's jump and swipe are not here yet.
            p.PrevShoot = inp.Shoot; p.PrevGather = inp.Gather; p.PrevPass = inp.Pass;
        }
        Tick++;
        Update(TickSeconds);
    }

    // Which way an input is held, and how far (m, 0 to 1): a direction up to 1 long, where how far is how fast its
    // player wants to go. A key held is all the way.
    static void HeldDir(Vec2 move, out Vec2 dir, out double m)
    {
        double l = JsMath.Hypot(move.X, move.Y);
        if (l < 1e-3) { dir = Vec2.Zero; m = 0; return; }
        dir = new Vec2(move.X / l, move.Y / l); m = Math.Min(1, l);
    }
    static Vec2? InputDir(Player p) => p.DirM != 0 ? p.Dir : null;

    void Update(double dt)
    {
        SimT += dt;
        foreach (Player p in _players)
        {
            if (p == Ball.Owner) MoveWithBall(p, dt);
            // A player off the ball stands where they are: moving without it, defending and screens are not here yet.
        }
        // Bodies meeting each other are not here yet. What is left of it is the floor and the rim's keep-out.
        foreach (Player p in _players) KeepOnFloor(p);
        TickBall(dt);
    }

    // The player the ball belongs to, for one tick: the ball hand, the post stance, then whichever of the jump, the
    // gather steps, the pivot or the dribble they are in, and where that takes them.
    void MoveWithBall(Player p, double dt)
    {
        Gather hold = p.Hold;
        ShotState shot = p.Shot;
        if (hold.FakeT > 0) hold.FakeT -= dt;
        double ax = p.Dir.X, ay = p.Dir.Y, am = p.DirM;

        if (hold.State == HoldState.Steps || shot.State == ShotPhase.Shooting) { if (p.Carry is not null) MoveCarry(p, dt); } else p.Carry = null;   // the ball hand
        PostStance(p, dt);
        if (p.Up >= 0) JumpMove(p, dt);                                 // in a jump with the ball, or coming down from one: no steering
        else if (hold.State == HoldState.Steps) StepMove(p, dt);
        else if (hold.State == HoldState.Pivot) PivotMove(p, dt);
        else
        {
            if (BallFree()) UpdateDribble(p, dt);
            double sp0 = JsMath.Hypot(p.Vx, p.Vy), top = (p.Drib.Post ? C.POST_SPEED : C.DRIB_SPEED) * p.SpeedK;   // a walk in the post
            double tx = ax * top * am, ty = ay * top * am, dx = tx - p.Vx, dy = ty - p.Vy, dl = JsMath.Hypot(dx, dy);
            // explosive from a stop, tapering near top speed; stopping and cutting are sharper than starting
            bool speedingUp = (ax != 0 || ay != 0) && top * am > sp0 + 0.01;
            double step = (speedingUp ? C.ACC0 * (1 - 0.6 * Num.Clamp(sp0 / top, 0, 1)) : C.DECEL) * p.AccK * dt;
            if (dl <= step || dl < 1e-9) { p.Vx = tx; p.Vy = ty; } else { p.Vx += dx / dl * step; p.Vy += dy / dl * step; }
        }
        if (p.Land > 0) p.Land -= dt;
        double cap = C.PSPEED * p.SpeedK;
        double sp = JsMath.Hypot(p.Vx, p.Vy);
        if (sp > cap) { p.Vx *= cap / sp; p.Vy *= cap / sp; }
        p.X = Num.Clamp(p.X + p.Vx * dt, FloorX0, FloorX1); p.Y = Num.Clamp(p.Y + p.Vy * dt, FloorY0, FloorY1);
        KeepOut(p);
    }

    // Nobody's center gets closer to the rim's than KEEP_OUT.
    static void KeepOut(Player p)
    {
        double hx = p.X - Rim.X, hy = p.Y - Rim.Y, hd = JsMath.Hypot(hx, hy);
        if (hd < C.KEEP_OUT) { p.X = Rim.X + hx / (hd != 0 ? hd : 1) * C.KEEP_OUT; p.Y = Rim.Y + (hd != 0 ? hy / hd : 1) * C.KEEP_OUT; }
    }

    void KeepOnFloor(Player p)
    {
        p.X = Num.Clamp(p.X, FloorX0, FloorX1); p.Y = Num.Clamp(p.Y, FloorY0, FloorY1);
        if (p == Ball.Owner) KeepOut(p);
    }

    // ---------- Shared small things ----------
    static ShotLine FrameOf(Player p) => Situation.Frame(new Vec2(p.X, p.Y), Rim);
    static double Round(double v) => Math.Floor(v + 0.5);   // JavaScript's Math.round

    /// <summary>The top of a player's jump, where a jumper is let go, and when the feet come down, ms after the press.</summary>
    public static double IdealMs(Player p) => C.LOAD + p.RiseMs;
    public static double LandMs(Player p) => C.LOAD + 2 * p.RiseMs;

    // The players on the other team, as the shot rules read them, in this player's basket's view.
    List<Player> Opponents(Player p)
    {
        var list = new List<Player>();
        foreach (Player o in _players) if (o.Team != p.Team) list.Add(o);
        return list;
    }
    static Vec2 SeenFrom(Player p, Player o) => o.Basket == p.Basket ? new Vec2(o.X, o.Y) : p.Basket.ToLocal(o.Position);
    static DefenderView ViewOf(Player p, Player o)
    {
        Vec2 at = SeenFrom(p, o), v = o.Basket == p.Basket ? new Vec2(o.Vx, o.Vy) : p.Basket.DirToLocal(o.Velocity);
        return new DefenderView(at.X, at.Y, v.X, v.Y)
        {
            Hand = o.HandUp, H = o.H, Land = o.Land, Len = o.Len, JumpT = o.JumpT, Stand = o.Stand, ReachD = o.ReachD, JumpD = o.JumpD,
            ReachK = o.ReachK, Arm = o.Arm, Effort = 1,
        };
    }
    List<DefenderView> Defenders(Player p) => Opponents(p).ConvertAll(o => ViewOf(p, o));
    static ShooterView Shooter(Player p) => new(p.X, p.Y, p.Vx, p.Vy) { ReachD = p.ReachD, ShotJumpD = p.ShotJumpD, H = p.H };

    // The nearest player on the other team within `within` ft, or null. The JavaScript has one on-ball defender; with
    // any number of players, the one the handler deals with is whoever is nearest.
    Player? NearestOpponent(Player p, double within)
    {
        Player? best = null;
        double bd = within;
        foreach (Player o in _players)
        {
            if (o.Team == p.Team) continue;
            Vec2 at = SeenFrom(p, o);
            double d = JsMath.Hypot(at.X - p.X, at.Y - p.Y);
            if (d < bd) { bd = d; best = o; }
        }
        return best;
    }
}
