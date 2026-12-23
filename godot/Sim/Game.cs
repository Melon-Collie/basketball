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
    /// <summary>Who is playing. The first has the ball, unless BallTo says who.</summary>
    public IReadOnlyList<PlayerSetup> Players { get; init; } = new[] { new PlayerSetup(0, new Vec2(25, 26)) };
    /// <summary>Which of Players starts with the ball.</summary>
    public int BallTo { get; init; }
    /// <summary>
    /// The shot lab: the ball comes back to the shooter after every shot, whatever it did. Left out, a game with one
    /// player is the lab and a game with more is not (see Settings.Lab).
    /// </summary>
    public bool? Lab { get; init; }
    /// <summary>
    /// The basket each team attacks, by team number, as a place in Court.Baskets. Left out, team 0 attacks the first
    /// basket, team 1 the second, and so on round, which on a half court is the one basket for everyone.
    /// </summary>
    public IReadOnlyList<int>? Attacks { get; init; }
}

/// <summary>
/// The game: any number of players, one ball, and all the rules of what a player does with it and without it:
/// movement, dribbling, gathers and pivots, the jump, the shot and its release, passing, defending, bodies meeting,
/// and a ball that is anyone's when nobody has it. It knows nothing of how it is drawn or where its input comes from.
/// The same seed and the same inputs always produce the same game.
///
/// Nobody has a role. The handler is whoever has the ball; a team is on offense while it has the ball or had it last;
/// everyone else is on defense. Possession follows the ball: whoever holds it attacks the basket their team attacks.
/// There are no whistles yet: no score kept as a game, no fouls, no violations, no out of bounds. Where the rules will
/// go, the code says so, and what stands in for them is marked as a placeholder.
///
/// Everything a player does is worked out in the view of the basket their team attacks (see Basket), which is the one
/// view the rules were written in, so the same code serves both ends of a full court. Where one player reads another
/// on the other team, the other is turned into the reader's view first (SeenFrom, PointIn, DirIn).
/// Units: feet, seconds, and ms where noted.
/// </summary>
public sealed partial class Game
{
    /// <summary>Seconds per step.</summary>
    public const double TickSeconds = 1.0 / 120;

    static readonly Vec2 Rim = Basket.LocalRim;

    readonly Player[] _players;
    readonly Vec2[] _v0;
    readonly List<FloatingText> _fx = new();
    readonly NoiseSettings _noise = NoiseSettings.Default.Clone();

    public Game(GameOptions options)
    {
        Court = options.Court;
        Random = new GameRandom(options.Seed);
        if (options.Players.Count == 0) throw new ArgumentException("A game needs at least one player.", nameof(options));
        if (options.BallTo < 0 || options.BallTo >= options.Players.Count) throw new ArgumentException("BallTo has to name one of the players.", nameof(options));
        _players = new Player[options.Players.Count];
        _v0 = new Vec2[_players.Length];
        for (int i = 0; i < _players.Length; i++)
        {
            PlayerSetup s = options.Players[i];
            int basket = options.Attacks is { } a ? a[s.Team] : s.Team % Court.Baskets.Count;
            _players[i] = new Player(i, s.Team, Court.Baskets[basket], s.Frame ?? BodyFrames.Anchor, s.Start);
        }
        Settings.Lab = options.Lab ?? _players.Length == 1;
        Ball = new Ball(_players[options.BallTo]);
        if (options.Players[options.BallTo].TripleThreat) TripleThreat(_players[options.BallTo]);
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

    /// <summary>The player with the ball in their hands, or null while it is in the air or loose.</summary>
    public Player? Handler => BallFree() ? Ball.Owner : null;

    /// <summary>What the ball is doing: held (or dribbled), shot, passed, or loose.</summary>
    public BallState BallState =>
        Ball.Free is FreeBall f ? (f.Kind == FreeKind.Pass ? BallState.Pass : BallState.Loose) : BallFree() ? BallState.Held : BallState.Shot;

    /// <summary>The team that has the ball, or had it last: the one on offense.</summary>
    public int Possession => Ball.Last.Team;

    /// <summary>
    /// The team whose ball it is: the holder's; while a shot or a pass is in the air, the shooter's or the passer's.
    /// Null once the ball is loose (a miss coming down, a deflection, a ball knocked away), until somebody has it.
    /// </summary>
    public int? TeamWithBall => Ball.Free is { Kind: FreeKind.Loose } ? null : Ball.Last.Team;

    /// <summary>
    /// Is this player on offense? Their team has the ball, or had it last while it is in the air or loose. Everyone
    /// else is on defense. It decides what a player's controls do without the ball (see Step) and how they move.
    /// </summary>
    public bool OnOffense(Player p) => p.Team == Ball.Last.Team;

    /// <summary>
    /// Does somebody have the ball in their hands? Not while a shot is in the air and undecided, a pass is on its way,
    /// or the ball is loose.
    /// </summary>
    bool BallFree() => Ball.Owner is not null && Ball.Free is null && (Ball.Flight is null || (Ball.Flight.Phase == BallPhase.Path && Ball.Flight.Announced));
    bool HasBall(Player p) => Ball.Owner == p && BallFree();

    // Where a player's center can be, in their basket's view: anywhere on the floor, up to their own width from its
    // lines. That includes the baseline and the floor under the backboard, whose bottom edge is 9.5 ft up.
    const double FloorX0 = 0.6, FloorX1 = 49.4, FloorY0 = 0.6;
    double FloorY1 => Court.Length - 0.6;

    /// <summary>
    /// One tick. One input for each player, in the order of Players. Presses and releases are read off the change
    /// since the last tick. What each control does depends on where the ball is:
    ///            with the ball                       on offense without it          on defense
    ///   Move     move, pivot, steer the steps        move                           move
    ///   Cursor   the ball hand; aims a pass          somewhere to face, with Look   the hand; on the body, a hand up at the ball
    ///   Shoot    jump; let go to shoot (or fake)     jump                           jump
    ///   Gather   pick up, or put on the floor        face the ball                  face the ball
    ///   Body     the post stance                     set a screen                   box out, once a shot is up or the ball is loose
    ///   Pass     pass: tap, double tap, hold         call for the ball              swipe at the ball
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
            p.Face = inp.Gather; p.Look = inp.Look;
            p.PassAim = inp.PassAim is Vec2 aim ? p.Basket.DirToLocal(aim) : null;
            if (p == Ball.Owner)
            {
                if (inp.Gather && !p.PrevGather) GatherPressed(p);
                if (inp.Shoot && !p.PrevShoot) TakeOff(p);
                if (!inp.Shoot && p.PrevShoot) ReleaseNow(p);
                if (inp.Pass && !p.PrevPass) PassPressed(p);
                if (!inp.Pass && p.PrevPass) PassReleased(p);
            }
            else
            {
                if (inp.Shoot && !p.PrevShoot) JumpWithoutBall(p);
                if (inp.Pass && !p.PrevPass) { if (OnOffense(p)) CallForBall(p); else Swipe(p); }
            }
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

    // One tick of the world: every body moves (with the ball, in the air after letting it go, or without it), the
    // defenders' hands go where they are put and meet the ball or don't, bodies that have run into each other are
    // sorted out, and then the ball, wherever it is.
    void Update(double dt)
    {
        SimT += dt;
        for (int i = 0; i < _players.Length; i++) _v0[i] = new Vec2(_players[i].Vx, _players[i].Vy);   // for contact: each body's velocity as the tick began
        if (Ball.Owner is Player owner) { Ball.HeldT += dt; PassTick(owner, dt); }
        foreach (Player p in _players)
        {
            p.Stance.Wish = null;                                          // unless set below, what they want is what they are doing
            // A jump with the ball is seen through to the landing by the same code, whether or not the ball is still in the hand.
            if (p == Ball.Owner || p.Up >= 0) MoveWithBall(p, dt);
            else MoveOffBall(p, dt);
        }
        foreach (Player p in _players) MoveHand(p, dt);
        HandsOnBall();
        Contacts(dt);
        foreach (Player p in _players) KeepOnFloor(p);
        TickBall(dt);
        TickFreeBall(dt);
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
            if (HasBall(p)) UpdateDribble(p, dt);
            double sp0 = JsMath.Hypot(p.Vx, p.Vy), top = (p.Drib.Post ? C.POST_SPEED : C.DRIB_SPEED) * p.SpeedK;   // a walk in the post
            double tx = ax * top * am, ty = ay * top * am, dx = tx - p.Vx, dy = ty - p.Vy, dl = JsMath.Hypot(dx, dy);
            p.Stance.Wish = new Vec2(tx, ty);                              // where they want to go, for contact
            // explosive from a stop, tapering near top speed; stopping and cutting are sharper than starting
            bool speedingUp = (ax != 0 || ay != 0) && top * am > sp0 + 0.01;
            double step = (speedingUp ? C.ACC0 * (1 - 0.6 * Num.Clamp(sp0 / top, 0, 1)) : C.DECEL) * p.AccK * dt;
            if (dl <= step || dl < 1e-9) { p.Vx = tx; p.Vy = ty; } else { p.Vx += dx / dl * step; p.Vy += dy / dl * step; }
        }
        if (p.JumpT >= 0) JumpTick(p, dt);                               // caught in the air: the jump it was caught in still has to come down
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
        if (OnOffense(p)) KeepOut(p);                                      // the rim a team attacks; the one it defends is the other view's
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
    // A spot, a direction or an angle kept in one basket's view, as another basket's view has it.
    static Vec2 PointIn(Basket view, Basket from, Vec2 p) => view == from ? p : view.ToLocal(from.ToCourt(p));
    static Vec2 DirIn(Basket view, Basket from, Vec2 d) => view == from ? d : view.DirToLocal(from.DirToCourt(d));
    static double AngleIn(Basket view, Basket from, double a) => view == from ? a : view.AngleToLocal(from.AngleToCourt(a));
    // Another player, as this one's basket's view has them.
    static Vec2 SeenFrom(Player p, Player o) => o.Basket == p.Basket ? new Vec2(o.X, o.Y) : p.Basket.ToLocal(o.Position);
    static Vec2 VelocitySeenFrom(Player p, Player o) => o.Basket == p.Basket ? new Vec2(o.Vx, o.Vy) : p.Basket.DirToLocal(o.Velocity);
    // An opponent as the shot rules read them: where they are, their jump, and the hand where they have put it.
    static DefenderView ViewOf(Player p, Player o)
    {
        Vec2 at = SeenFrom(p, o), v = VelocitySeenFrom(p, o);
        return new DefenderView(at.X, at.Y, v.X, v.Y)
        {
            Hand = o.HandUp, H = o.H, Land = o.Land, Len = o.Len, JumpT = o.JumpT, Stand = o.Stand, ReachD = o.ReachD, JumpD = o.JumpD,
            ReachK = o.ReachK, Arm = o.Arm, Effort = 1, HandSpot = o.Hand.Spot is Vec2 h ? PointIn(p.Basket, o.Basket, h) : null,
        };
    }
    List<DefenderView> Defenders(Player p) => Opponents(p).ConvertAll(o => ViewOf(p, o));
    static ShooterView Shooter(Player p) => new(p.X, p.Y, p.Vx, p.Vy) { ReachD = p.ReachD, ShotJumpD = p.ShotJumpD, H = p.H };

    // The nearest player on the other team within `within` ft, or null: with any number of players, the opponent a
    // player deals with is whoever is nearest.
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
