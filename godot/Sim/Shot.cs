namespace Basketball.Sim;

/// <summary>What a shot turned out to be. A dunk is not shot: it is put through.</summary>
public enum ShotType { Jumper, Floater, Layup, Dunk }

/// <summary>How a shot came out, in words: Big is the headline (Make, Miss, Dunk, Blocked), Sub what kind of one.</summary>
public sealed record ShotOutcome(bool Make, string Big, string Sub, bool Touched = false);

/// <summary>The scatter of a shot at the rim, in inches, and what it is made of for a readout's bar: touch, placement and hang, movement, the defense.</summary>
public sealed record ShotSpread(double Lat, double Dep, double Own, double Placement, double Moved, double Defense, double Limit);

/// <summary>
/// How the last shot was resolved: everything that went into it and what came of it.
/// </summary>
public sealed record LastShot
{
    public required Player Shooter { get; init; }
    public required ShotOutcome Out { get; init; }
    public bool Made => Out.Make;
    public string Big => Out.Big;
    public string Sub => Out.Sub;
    public required ShotType Kind { get; init; }
    /// <summary>What to call it: Jump shot, Pull-up jumper, Fadeaway, Floater, Layup, Scoop, Dunk and so on.</summary>
    public required string Name { get; init; }
    public bool Three { get; init; }
    /// <summary>ft from the rim, and where the ball was let go, on the court.</summary>
    public double Dist { get; init; }
    public Vec3 Ball { get; init; }
    /// <summary>ms into the jump the ball was let go; ft/s at the jump; ft carried through the air by then.</summary>
    public double UpMs { get; init; }
    public double Speed { get; init; }
    public double Carried { get; init; }
    public double Bump { get; init; }
    /// <summary>ms off the release line (negative is early), and what is left of that after the free timing error.</summary>
    public double E { get; init; }
    public double EEff { get; init; }
    /// <summary>Release quality, 0 to 1: 1 inside the perfect window.</summary>
    public double Q { get; init; }
    public bool Quick { get; init; }
    /// <summary>How much of the shot was a finish, 0 to 1.</summary>
    public double Near { get; init; }
    /// <summary>The aim: radians the cursor was off the rim, and what that is in inches at the rim.</summary>
    public double AimTheta { get; init; }
    public double AimLat { get; init; }
    public Contest Contest { get; init; } = Sim.Contest.None;
    public ShotSpread? Spread { get; init; }
    public double AssistK { get; init; }
    /// <summary>"Fadeaway", "Side fade left", "Side fade right", or empty.</summary>
    public string Fade { get; init; } = "";
    /// <summary>ft/s through the air, and the inches of scatter that cost.</summary>
    public double Air { get; init; }
    public double AirIn { get; init; }
    public double HangMs { get; init; }
    /// <summary>The release line, how far momentum had moved it, and the top of the jump, ms.</summary>
    public double Line { get; init; }
    public double Shift { get; init; }
    public double Top { get; init; }
    /// <summary>For a dunk, where nothing is rolled: whether it was met, and whether it went.</summary>
    public double Block { get; init; }
    public double Chance { get; init; }
    internal Game.Odds? Odds { get; init; }
}

/// <summary>What a jump from here would be, as things stand: for a readout, and for a meter before the ball is let go.</summary>
public sealed record ShotPreview(
    ShotType Kind, bool Hook, bool Turnaround, double Near, bool Quick, double Line, double Shift, double Top, string Fade,
    double Clean, double Air, bool Three, double Dist, Contest Contest, ShotSpread Spread, Vec3 Ball);

public sealed partial class Game
{
    // ---------- Geometry ----------
    internal readonly record struct Aim(double Theta, double Lat);

    static Aim AimOf(Player p, ShotLine f)
    {
        double ax = p.Mouse.X - p.X, ay = p.Mouse.Y - p.Y;
        if (JsMath.Hypot(ax, ay) < 0.5) return new Aim(0.5, f.Dist * 12 * JsMath.Tan(0.5));   // cursor on your own body is not aiming
        double cross = f.U.X * ay - f.U.Y * ax, dot = f.U.X * ax + f.U.Y * ay;
        double theta = JsMath.Atan2(cross, dot);
        return new Aim(theta, f.Dist * 12 * JsMath.Tan(Num.Clamp(theta, -0.6, 0.6)));
    }

    // The game's own noise settings: the calibrated ones, with what a perfect release tightens taken from Settings.
    NoiseSettings Noise() { _noise.Bonus = Settings.Bonus / 100; return _noise; }

    // Every defender's arm, as numbers, as things stand.
    List<HandSpec> HandSpecs(Player p) =>
        Situation.HandSpecs(new Vec2(p.X, p.Y), Defenders(p), p.Shot.State == ShotPhase.Shooting ? p.Shot.T : null, allOwn: true);

    // ---------- A shot ----------
    // Everything about a ball let go t ms into the jump, as things stand: the launch (Inp), its scatter (Sc), and what
    // went into them. What a shot is follows from what the jump was taken for and from how far out it is:
    //   a finish        the hand finds the rim, so the cursor is free to place the ball, and timing only matters as a
    //                   hang. Let go far from the rim it is a heave, and pays for every foot.
    //   from range      the cursor has to aim and the release has to be on the line. On the quick line the ball is
    //                   pushed: off sooner, looser, with more arc. On the top line it is set. Close in, a shot that
    //                   did not start as a finish is part one, by distance.
    internal sealed record ShotAsk
    {
        public AirBallSpot Ball;
        /// <summary>Velocity in the air; speed at the jump, and the part of it across the shot line.</summary>
        public Vec2 Av;
        public double V0, Vp0;
        public bool Finish, Quick, Hook;
        public double Line, Euro, Bump, Square, Turned;
        /// <summary>For forecasts: the hang to assume, and whether to leave out the aim and timing errors.</summary>
        public double HangMs;
        public bool Perfect { get; init; }
        /// <summary>Contact on the shot costs a finish a little more.</summary>
        public bool Foul { get; init; }
    }

    internal sealed record ShotCalc(
        LaunchInput Inp, ShotScatter Sc, List<HandSpec> Hs, List<Hand> Hands, ShotLine F, double Near, double Far, bool Quick, double E, double EEff, double Q,
        double Line, ShotForm Form, double Air, double Along, Aim Aim, double AssistK, Contest Con, double Clean, double HangMs, double TurnIn, bool Hook,
        ShotSpread Sig);

    // t: ms into the jump, or null for "on the line".
    ShotCalc ShotAt(Player p, double? t, ShotAsk o)
    {
        ShotLine f = FrameOf(p);
        double near = NearOf(o.Finish, f.Dist), far = 1 - near;
        bool quick = o.Quick;
        double line = o.Line;
        double e = t is double at ? at - line : 0;
        double q = Num.Clamp(1 - Math.Max(0, Math.Abs(e) - (quick ? C.FL_PERFECT : C.PERFECT_MS)) / 40, 0, 1);
        double eEff = Math.Sign(e) * Math.Max(0, Math.Abs(e) - Settings.TAssist);
        var form = new ShotForm(quick ? 0 : far, quick ? far : 0, near);
        double air = JsMath.Hypot(o.Av.X, o.Av.Y);
        Aim aim = AimOf(p, f);
        double along = o.Av.X * f.U.X + o.Av.Y * f.U.Y, assistK = 1 - Settings.AAssist / 100;
        ShooterView me = Shooter(p);
        List<DefenderView> defs = Defenders(p);
        Contest con = quick ? Situation.FloaterContest(me, defs, Rim) : Situation.JumperContest(me, defs, Rim);
        double c = con.C * far;                                            // at the rim a defender is a body and an arm, nothing else
        double clean = Situation.CleanLook(me, defs, false, Math.Max(o.V0, air)) * form.Jumper;
        double hangMs = t is double at2 ? Math.Max(0, at2 - IdealMs(p)) : o.HangMs;   // past the top of the jump is a hang: it costs control
        FinishCost fin = Situation.FinishScatter(new FinishInput(o.V0, o.Vp0, o.Ball.Side, Settings.LayupSpeed * p.SpeedK, hangMs, o.Euro, o.Finish ? f.Dist : 0, o.Hook));
        // a turnaround: what is still to turn when it is let go, and the turning already done, cost a jumper touch
        double turnIn = form.Jumper * (C.SQUARE_IN * (1 - JsMath.Cos(o.Square)) / 2 + C.TURN_IN * o.Turned / Math.PI);
        // every shot goes at the rim: the backboard comes into play only by where the ball goes
        List<HandSpec> hs = HandSpecs(p);
        var inp = new LaunchInput { Pos = new Vec3(o.Ball.X, o.Ball.Y, o.Ball.Z), Form = form, Player = new Vec2(p.X, p.Y), Contest = c };
        if (!o.Perfect) inp = inp with { AimTheta = Num.Clamp(aim.Theta, -0.6, 0.6) * assistK * far, TimingMs = eEff * far };
        double bump = o.Bump != 0 ? C.BUMP_IN * Math.Min(1.5, o.Bump / C.BUMP_REF) : 0;
        var sc = new ShotScatter
        {
            Form = form, Dist = f.Dist, Q = q, Move = o.V0, Contest = c, Clean = clean, FadeIn = AirScatter(air), Bump = bump, Turn = turnIn,
            Extra = JsMath.Hypot(fin.HandlingPart, fin.SpeedPart) * (o.Foul ? 1.15 : 1),
        };
        // the same scatter by what it comes from, for the readout's bar: touch, placement and hang, movement, the defense
        double tight = 1 - Settings.Bonus / 100 * q, airIn = AirScatter(air);
        double own = Math.Sqrt((form.Jumper * (C.BAR_JUMPER * C.BAR_JUMPER) + form.Floater * (C.BAR_FLOATER * C.BAR_FLOATER)) * (tight * tight) + near * (fin.FloorPart * fin.FloorPart));
        double moved = Math.Sqrt(form.Jumper * (0.0196 * o.V0 * o.V0 + airIn * airIn) + form.Floater * 0.0064 * o.V0 * o.V0 + near * (fin.SpeedPart * fin.SpeedPart));
        RimScatter spread = NoiseModel.ScatterIn(sc, Noise());
        var sig = new ShotSpread(spread.Lat, spread.Dep, own, Math.Sqrt(near) * fin.HandlingPart, moved,
            JsMath.Hypot((form.Jumper * C.CONTEST_SIG + form.Floater * C.FL_CONTEST_SIG) * c, bump), fin.Limit);
        return new ShotCalc(inp, sc, hs, hs.ConvertAll(Situation.HandPath), f, near, far, quick, e, eEff, q, line, form, air, along, aim, assistK,
            con with { C = c }, clean, hangMs, turnIn, o.Hook, sig);
    }

    // How far from facing the rim a shooter out of the post still is, in radians: 0 square to it, π facing straight away.
    static double SquareNow(Player p, double? faceA)
    {
        if (faceA is not double a) return 0;
        ShotLine f = FrameOf(p);
        double d = JsMath.Atan2(f.U.Y, f.U.X) - a;
        return Math.Abs(JsMath.Atan2(JsMath.Sin(d), JsMath.Cos(d)));
    }

    // What to call it, afterwards. A name for what was done, and nothing more.
    static string NameOf(Player p, ShotCalc s, double upMs)
    {
        if (s.Near >= 0.5 && s.Hook) return "Hook shot";
        if (s.Near >= 0.5)
            return p.Y < Rim.Y - 0.2 ? "Reverse layup" : s.HangMs > 80 ? "Hanging layup" : upMs < IdealMs(p) - 130 ? "Scoop" : "Layup";
        if (s.Quick) return "Floater";
        Fade fade = FadeOf(p.Vx, p.Vy, s.F);
        if (s.TurnIn > 0.3) return fade != Fade.None ? "Turnaround fadeaway" : "Turnaround jumper";
        return fade != Fade.None ? FadeName(fade) : s.Along > 4 ? "Runner" : p.Shot.GatherSpeed > 6 ? "Pull-up jumper" : "Jump shot";
    }

    // ---------- Physics shots ----------
    // Jumpers, floaters and layups are launched and simulated against a real rim and backboard.
    // What the body is doing in the air does not push the ball anywhere. A shooter makes up for their own motion:
    // toward or away from the rim by when they let go, which moves the release line (LineFor), and sideways without
    // being asked. Moving is paid for in scatter and in the line moving, not in an error to steer against.
    internal sealed record Flown(Launch L, ShotResult Res, Player? Toucher);

    // The random draws for the odds of a release, kept with what went into the shot. LastOdds runs them when asked.
    internal sealed record Odds(LaunchInput Inp, ShotScatter Sc, List<Hand> Hands, (double Zl, double Zd)[] Zs);

    Odds OddsLater(ShotCalc s, int n = 80)
    {
        var zs = new (double, double)[n];
        for (int i = 0; i < n; i++) { double zl = Random.Gauss(), zd = Random.Gauss(); zs[i] = (zl, zd); }
        return new Odds(s.Inp, s.Sc, s.Hands, zs);
    }

    /// <summary>
    /// How often the last shot goes in, and how often it is blocked, over the simulated shots whose draws were taken
    /// as it was let go. Dear (80 flights), so it is worked out only when asked for. Null before any shot.
    /// </summary>
    public ShotRates? LastOdds()
    {
        if (Last is not LastShot l) return null;
        if (l.Odds is not Odds o) return new ShotRates(l.Chance, l.Block);
        return _lastRates ??= NoiseModel.Rates(o.Inp, o.Sc, o.Zs.Length, o.Zs, o.Hands, Noise());
    }
    ShotRates? _lastRates;

    // How far a shot's flight is followed, past these arms.
    ShotOptions Follow(List<Hand> hands) =>
        Settings.Lab ? new ShotOptions { FloorBounces = 2, Hands = hands } : new ShotOptions { FloorBounces = 8, TMax = 8, Hands = hands };

    Flown? PhysShot(Player p, ShotCalc s)
    {
        double zl = Random.Gauss(), zd = Random.Gauss();
        LaunchNoise noise = NoiseModel.SampleNoise(s.Inp, s.Sc, zl, zd, Noise());
        BuiltLaunch? L = LaunchModel.BuildLaunch(s.Inp with { Noise = noise });
        if (L is null) return null;
        // In the lab the ball is followed for two bounces. In a game a miss stays in play, and is followed until it has all but stopped bouncing.
        ShotResult res = Physics.SimulateShot(L, Follow(s.Hands));
        return new Flown(L, res, Toucher(p, res, s.Hs));
    }

    Player? Toucher(Player p, ShotResult res, List<HandSpec> hs) => res.TouchBy is int i ? Opponents(p)[hs[i].I] : null;

    static readonly Dictionary<string, string> LayupLabel = new()
    {
        ["Swish"] = "Finished", ["Bank"] = "Kissed off the glass", ["In off the rim"] = "Rolled in", ["In and out"] = "In and out",
        ["Front rim"] = "Short off the front", ["Back iron"] = "Too strong", ["Off the side"] = "Off the side", ["Off the glass"] = "Too strong off the glass",
        ["Airball"] = "Blown layup",
    };

    static ShotOutcome PhysOut(Flown? sr, bool layup)
    {
        if (sr is null) return new ShotOutcome(false, "Miss", layup ? "Blown layup" : "Airball");
        ShotResult r = sr.Res;
        if (r.Blocked) return new ShotOutcome(false, "Blocked", layup ? "Swatted at the rim" : "Hand on the ball", true);
        if (r.Goaltend) return new ShotOutcome(true, "Make", "Goaltending");
        // a tip: a hand got a piece of it, and it carried on off line
        if (r.Tipped) return new ShotOutcome(r.Made, r.Made ? "Make" : "Miss", r.Made ? "Tipped, and in anyway" : "Tipped", true);
        return new ShotOutcome(r.Made, r.Made ? "Make" : "Miss", layup ? LayupLabel.GetValueOrDefault(r.Label, r.Label) : r.Label);
    }

    // A dunk is carried to the rim and put through it: no arc and no scatter. The only thing that stops it is an arm.
    // The ball goes with the hand from where it is to just above the rim; an arm in the way there takes it as it would
    // take any ball. If nothing is, it goes down through the rim.
    Flown DunkShot(Player p, AirBallSpot ball, List<HandSpec> hs)
    {
        List<Hand> hands = hs.ConvertAll(Situation.HandPath);
        Vec3 from = new(ball.X, ball.Y, ball.Z), top = new(Physics.Rim.X, Physics.Rim.Y, Physics.Rim.Z + 0.75);
        double far = JsMath.Hypot(top.X - from.X, top.Y - from.Y, top.Z - from.Z);
        if (far == 0) far = 0.01;
        double T = far / 14;
        var vel = new Vec3((top.X - from.X) / T, (top.Y - from.Y) / T, (top.Z - from.Z) / T);
        Launch? L = null;
        ShotResult? res = null;
        List<Hand> Later(double by) => hands.ConvertAll(h => new Hand(u => h.At(u + by), h.R));
        for (double t = 0; t < T && L is null; t += 0.004)
        {
            var c = new Vec3(from.X + vel.X * t, from.Y + vel.Y * t, from.Z + vel.Z * t);
            bool met = false;
            foreach (Hand h in hands) if (Physics.ArmContact(c, h, t) is not null) { met = true; break; }
            if (met)
            {                                                              // met on the way: from here it is a ball hit by an arm
                L = new Launch(c, vel);
                res = Physics.SimulateShot(L, Follow(Later(t)));
            }
        }
        if (L is null) { L = new Launch(top, new Vec3(0, 0, -12)); res = Physics.SimulateShot(L, Follow(Later(T))); }
        return new Flown(L, res!, Toucher(p, res!, hs));
    }

    // ---------- Release ----------
    // The button let go during a jump with the ball: in the air the ball goes; while the legs are still loading the
    // jump is called off, and that is a pump fake.
    void ReleaseNow(Player p)
    {
        if (p.Shot.State != ShotPhase.Shooting) return;
        if (p.Shot.T >= C.LOAD) LetGo(p); else PumpFake(p);
    }

    // What a ball let go now is asked: where the hand is, and what the jump carried.
    static ShotAsk AskNow(Player p, AirBallSpot ball)
    {
        ShotState shot = p.Shot;
        return new ShotAsk
        {
            Ball = ball, Av = new Vec2(p.Vx, p.Vy), V0 = shot.GatherSpeed, Vp0 = shot.VPerpG, Finish = shot.Finish, Quick = shot.Quick, Line = shot.Line,
            Euro = shot.Euro, Bump = shot.Bump, Hook = shot.Hook, Square = SquareNow(p, shot.FaceA), Turned = shot.Turned,
        };
    }

    // The button let go in the air: the ball leaves the hand, from where the hand is, now.
    void LetGo(Player p)
    {
        ShotState shot = p.Shot;
        ShotLine f = FrameOf(p);
        AirBallSpot ball = AirBall(p);
        ShotCalc s = ShotAt(p, shot.T, AskNow(p, ball));
        // Contact on the shot (a shooting foul) is read here, from where the defenders and their arms are, once fouls are in.
        Vec2 at = p.Basket.ToCourt(new Vec2(ball.X, ball.Y));
        double carried = JsMath.Hypot(p.X - shot.Gx, p.Y - shot.Gy);
        Flown? res;
        _lastRates = null;
        if (CanDunk(p, ball))
        {
            res = DunkShot(p, ball, s.Hs);
            ShotResult r = res.Res;
            bool over = false;
            foreach (Player d in Opponents(p)) { Vec2 da = SeenFrom(p, d); if (JsMath.Hypot(da.X - Rim.X, da.Y - Rim.Y) < 3.5) over = true; }
            ShotOutcome o = r.Blocked ? new ShotOutcome(false, "Blocked", "Met at the rim", true)
                          : r.Made ? new ShotOutcome(true, "Dunk", over ? "Posterized" : "Throwdown")
                          : new ShotOutcome(false, "Miss", r.Tipped ? "Tipped" : r.Label, r.Tipped);
            Record(p, o.Make, 2, false, true);
            Last = new LastShot
            {
                Shooter = p, Out = o, Kind = ShotType.Dunk, Name = "Dunk", Dist = f.Dist, Ball = new Vec3(at.X, at.Y, ball.Z), UpMs = shot.T, Speed = shot.GatherSpeed,
                Carried = carried, Bump = shot.Bump, Near = 1, HangMs = 0, Block = r.Blocked ? 1 : 0, Chance = r.Made ? 1 : 0,   // nothing was rolled: it went or it didn't
            };
        }
        else
        {
            ShotType kind = s.Near >= 0.5 ? ShotType.Layup : s.Quick ? ShotType.Floater : ShotType.Jumper;
            bool three = Situation.IsThree(new Vec2(shot.Gx, shot.Gy), Rim);   // zone is where you took off, not where you landed
            Odds odds = OddsLater(s);                                       // blocks are real collisions, so they're in here
            res = PhysShot(p, s);
            ShotOutcome o = PhysOut(res, kind == ShotType.Layup);
            if (kind == ShotType.Floater && o.Sub == "Swish") o = o with { Sub = "Dropped in soft" };
            Record(p, o.Make, three ? 3 : 2, three, kind == ShotType.Layup, kind == ShotType.Floater);
            Fade fade = s.Far > 0.5 && !s.Quick ? FadeOf(p.Vx, p.Vy, f) : Fade.None;
            Last = new LastShot
            {
                Shooter = p, Out = o, Kind = kind, Name = NameOf(p, s, shot.T), Dist = f.Dist, Ball = new Vec3(at.X, at.Y, ball.Z), UpMs = shot.T, Speed = shot.GatherSpeed,
                Carried = carried, Bump = shot.Bump, Odds = odds, Three = three, E = s.E, EEff = s.EEff, Q = s.Q, Quick = s.Quick, Near = s.Near,
                AimTheta = s.Aim.Theta, AimLat = s.Aim.Lat, Contest = s.Con, Spread = s.Sig, AssistK = s.AssistK, Fade = FadeName(fade),
                Air = s.Air, AirIn = AirScatter(s.Air), HangMs = s.HangMs, Line = s.Line, Shift = s.Line - (s.Quick ? C.FL_IDEAL : IdealMs(p)), Top = IdealMs(p),
            };
        }
        p.Flash = new MeterFlash(shot.T, s.Line, s.Near, s.Quick, s.E) { T = 0.8 };
        if (res is not null) StartPathBall(p, res); else LaunchBall(p, f, 0.4, 3);
        shot.State = ShotPhase.Flight;
        p.Passing = null;
        if (!Settings.Lab) { Ball.Owner = null; p.Carry = null; }         // out of their hands, and nobody's until somebody gets it (in the lab it stays theirs)
    }

    static void Record(Player p, bool make, int value, bool three, bool rim, bool floater = false)
    {
        ShotStats st = p.Stats;
        st.Fga++; if (three) st.A3++; if (rim) st.Ar++; if (floater) st.Af++;
        if (make) { st.Fgm++; st.Pts += value; if (three) st.M3++; if (rim) st.Mr++; if (floater) st.Mf++; }
    }

    /// <summary>How the last shot was resolved, or null before any.</summary>
    public LastShot? Last { get; private set; }

    // ---------- Preview: what would a shot from here be? ----------
    /// <summary>
    /// What a jump by this player would be as things stand, or, in the air, what the ball let go on the line would
    /// be. It reads the game and changes nothing. (The JavaScript's readout also estimates the make chance from here,
    /// from a random stream of its own; that part is not here.)
    /// </summary>
    public ShotPreview Preview(Player p)
    {
        ShotState shot = p.Shot;
        Gather hold = p.Hold;
        ShotLine f = FrameOf(p);
        bool up = shot.State == ShotPhase.Shooting;
        JumpRead cxNow = up ? default : ShotContext(p);
        bool finish = up ? shot.Finish : cxNow.Kind == ShotKind.Layup;
        double near = NearOf(finish, f.Dist);
        // what the body will be doing in the air: settled once the feet have left, a forecast before that
        Vec2 av = up ? new Vec2(shot.Avx, shot.Avy) : AirVelocity(p, p.Vx, p.Vy, cxNow.Kind == ShotKind.Jumper && hold.State == HoldState.None);
        double v0 = up ? shot.GatherSpeed : JsMath.Hypot(p.Vx, p.Vy);
        bool quick = up ? shot.Quick : cxNow.Kind == ShotKind.Floater;
        double line = up ? shot.Line : LineFor(p, quick, av.X, av.Y, f, near);
        AirBallSpot now = AirBall(p);
        bool dunk = up && CanDunk(p, now);
        // the ball as it will be at the top of the jump, until the jump is past it
        AirBallSpot ball = up && shot.T >= IdealMs(p) ? now : AirBall(p, up ? p.Lift : LiftAt(v0));
        // out of the post: the turn still to come by the line, and all the turning there will have been
        double left = up ? SquareNow(p, shot.FaceA) : SquareNow(p, p.Drib.FaceA), toGo = Math.Max(0, (line - (up ? shot.T : 0)) / 1000);
        double square = up && shot.T >= line ? left : Math.Max(0, left - C.TURN * toGo), turned = (up ? shot.Turned : 0) + (left - square);
        var o = new ShotAsk
        {
            Ball = ball, Av = av, V0 = v0, Vp0 = up ? shot.VPerpG : p.Vx * f.R.X + p.Vy * f.R.Y, Euro = up ? shot.Euro : hold.State == HoldState.Steps ? hold.Euro : 0,
            Bump = up ? shot.Bump : 0, Finish = finish, Quick = quick, Line = line, HangMs = up ? Math.Max(0, shot.T - IdealMs(p)) : 0,
            Hook = up ? shot.Hook : cxNow.Hook, Square = square, Turned = turned,
        };
        ShotCalc s = ShotAt(p, null, o);
        Fade fade = near < 0.5 && !quick ? FadeOf(av.X, av.Y, f) : Fade.None;
        Vec2 at = p.Basket.ToCourt(new Vec2(now.X, now.Y));
        return new ShotPreview(
            dunk ? ShotType.Dunk : near >= 0.5 ? ShotType.Layup : quick ? ShotType.Floater : ShotType.Jumper, o.Hook, s.TurnIn > 0.3, near, quick, line,
            line - (quick ? C.FL_IDEAL : IdealMs(p)), IdealMs(p), FadeName(fade), s.Clean, s.Air, Situation.IsThree(up ? new Vec2(shot.Gx, shot.Gy) : new Vec2(p.X, p.Y), Rim),
            f.Dist, s.Con, dunk ? s.Sig with { Lat = 0, Dep = 0, Own = 1, Placement = 0, Moved = 0, Defense = 0 } : s.Sig, new Vec3(at.X, at.Y, now.Z));
    }
}
