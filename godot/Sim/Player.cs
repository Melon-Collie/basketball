namespace Basketball.Sim;

/// <summary>Where a jump with the ball has got to: not in one, in the air with the ball, or the ball gone and not yet decided.</summary>
public enum ShotPhase { Idle, Shooting, Flight }

/// <summary>
/// The dribble: the cursor is the ball hand. Offsets (From, To) are from the body's center, in the view of the basket
/// the player attacks.
/// </summary>
public sealed class Dribble
{
    /// <summary>How far through a bounce, 0 to 1: down to the floor in the first half, back up in the second.</summary>
    public double Phase { get; internal set; }
    /// <summary>ms a bounce takes.</summary>
    public double Period { get; internal set; } = 400;
    /// <summary>Which hand: +1 the right, -1 the left.</summary>
    public int Side { get; internal set; } = 1;
    /// <summary>Where this bounce came from and where it lands.</summary>
    public Vec2 From { get; internal set; } = new(0.9, 0);
    public Vec2 To { get; internal set; } = new(0.9, 0);
    public double Len { get; internal set; } = 0.9;
    /// <summary>ft: how high the ball comes back up.</summary>
    public double Top { get; internal set; } = 3;
    /// <summary>Tightness: 1 is the ball pulled in tight. It follows the cursor continuously.</summary>
    public double Hold { get; internal set; }
    /// <summary>This bounce goes from one hand to the other.</summary>
    public bool Crossing { get; internal set; }
    /// <summary>In the post stance.</summary>
    public bool Post { get; internal set; }
    /// <summary>The body's facing (radians) while it is not just the rim's: in and out of the post stance.</summary>
    public double? FaceA { get; internal set; }
    /// <summary>Which way a turn in or out of the stance is going, or 0.</summary>
    public int Spin { get; internal set; }
}

/// <summary>
/// The gathered ball: on gather steps, or held with the feet planted (a pivot). Spots are in the view of the basket
/// the player attacks.
/// </summary>
public sealed class Gather
{
    /// <summary>None (dribbling), Steps (gather steps on the move) or Pivot (feet planted).</summary>
    public HoldState State { get; internal set; }
    public int Step { get; internal set; }
    public double T { get; internal set; }
    public double Speed { get; internal set; }
    /// <summary>The line the steps are measured against: the way of travel, then the first step's.</summary>
    public Vec2 Dir { get; internal set; } = new(0, -1);
    public Vec2 From { get; internal set; }
    public Vec2 To { get; internal set; }
    /// <summary>ft sideways off the first step's line: a euro step.</summary>
    public double Euro { get; internal set; }
    public bool JumpStop { get; internal set; }
    public double LandedT { get; internal set; }
    public Vec2 Center { get; internal set; }
    /// <summary>The pivot foot and the free foot, once a foot has moved.</summary>
    public Vec2? Pivot { get; internal set; }
    public Vec2? Free { get; internal set; }
    public int FreeSide { get; internal set; }
    /// <summary>The way the body faces while the ball is held.</summary>
    public Vec2 Face { get; internal set; } = new(0, -1);
    /// <summary>ft the free foot is out from its stance.</summary>
    public double Ext { get; internal set; }
    public double StripT { get; internal set; }
    /// <summary>A held ball that has not been dribbled yet: the triple threat.</summary>
    public bool Live { get; internal set; }
    public int FirstFoot { get; internal set; } = 1;
    /// <summary>Where the gather steps' feet came down.</summary>
    public List<Vec2> Prints { get; } = new();
    public Vec2 StepDir { get; internal set; } = new(0, -1);
    /// <summary>Nothing held on the second step: a two-foot stop.</summary>
    public bool Stopping { get; internal set; }
    /// <summary>s left of a pump fake's ball over the head.</summary>
    public double FakeT { get; internal set; }
    /// <summary>These steps are a drop step out of the post.</summary>
    public bool Drop { get; internal set; }
}

/// <summary>A jump with the ball: what it was read as when the feet left, and how far into it.</summary>
public sealed class ShotState
{
    public ShotPhase State { get; internal set; }
    public ShotKind Kind { get; internal set; }
    /// <summary>ms since the press.</summary>
    public double T { get; internal set; }
    /// <summary>ft/s at the jump, and the part of it across the shot line.</summary>
    public double GatherSpeed { get; internal set; }
    public double VPerpG { get; internal set; }
    /// <summary>Where the jump was taken from.</summary>
    public double Gx { get; internal set; }
    public double Gy { get; internal set; }
    public string Note { get; internal set; } = "";
    /// <summary>s before another jump can start.</summary>
    public double Cooldown { get; internal set; }
    public bool Finish { get; internal set; }
    public bool Quick { get; internal set; }
    /// <summary>The release line, ms after the press.</summary>
    public double Line { get; internal set; } = 520;
    /// <summary>The velocity carried through the air.</summary>
    public double Avx { get; internal set; }
    public double Avy { get; internal set; }
    /// <summary>ft/s a body met on the way up took off the shooter.</summary>
    public double Bump { get; internal set; }
    public double Euro { get; internal set; }
    /// <summary>Taken from a pivot, so a fake goes back to it.</summary>
    public bool Pivoted { get; internal set; }
    public bool Hook { get; internal set; }
    /// <summary>Out of the post: the way the body faces, turning to the rim in the air.</summary>
    public double? FaceA { get; internal set; }
    public double Turned { get; internal set; }
    /// <summary>Read as a jumper off the dribble: with nothing held as the legs load, the plant stops the body.</summary>
    public bool Pullup { get; internal set; }
}

/// <summary>
/// How a body stands when it does not have the ball: the way it faces, if it faces any way of its own, and whether it
/// is set wide in a screen or a box-out. Angles are in the view of the basket the player attacks.
/// </summary>
public sealed class Stance
{
    /// <summary>The way the body faces (radians), or null for none of its own: then it runs any way at full speed.</summary>
    public double? Facing { get; internal set; }
    /// <summary>A screen or a box-out: a wider body.</summary>
    public bool Wide { get; internal set; }
    /// <summary>Boxing out: back to the nearest opponent, shuffling.</summary>
    public bool Boxing { get; internal set; }
    /// <summary>Setting a screen: planted until the body button is let go, and for how long it has been (s).</summary>
    public bool Screen { get; internal set; }
    public double ScreenT { get; internal set; }
    /// <summary>The velocity the player is asking for this tick, for when bodies meet; null when it is just what they are doing.</summary>
    internal Vec2? Wish;
}

/// <summary>
/// A defender's hand: where it is on the floor plan (in the view of the basket the player attacks), and the swipe.
/// A hand is passive unless it is swiping. A swipe lasts C.REACH_T and leaves its player off balance for a while.
/// </summary>
public sealed class HandState
{
    /// <summary>Where the hand is, or null while the player's team has the ball.</summary>
    public Vec2? Spot { get; internal set; }
    /// <summary>How the hand is moving, ft/s.</summary>
    public Vec2 Velocity { get; internal set; }
    /// <summary>
    /// The hand is where it rests, up at the ball, because the cursor is on the body: it was not put anywhere. A hand
    /// at rest does not touch a ball that is held or dribbled, unless it swipes: a reach is a choice.
    /// </summary>
    public bool Resting { get; internal set; }
    /// <summary>How far out the arm is trying to be, before a body stops it.</summary>
    internal double WantR;
    /// <summary>s into a swipe, or -1.</summary>
    public double SwipeT { get; internal set; } = -1;
    /// <summary>s before another swipe.</summary>
    public double SwipeCd { get; internal set; }
    /// <summary>s left off balance after a swipe: slower, and with no brace.</summary>
    public double OffT { get; internal set; }
    public bool Swiping => SwipeT >= 0;
}

/// <summary>A pass being wound up: the ball leaves C.WIND after the press, or, held into a lob, when the button is let go.</summary>
public sealed class PassWindup
{
    /// <summary>s since the press.</summary>
    public double T { get; internal set; }
    public bool Held { get; internal set; } = true;
    /// <summary>2 after a second press: a bounce pass.</summary>
    public int Taps { get; internal set; } = 1;
    public bool Lob { get; internal set; }
}

/// <summary>A player's shooting, counted.</summary>
public sealed class ShotStats
{
    public int Fga { get; internal set; }
    public int Fgm { get; internal set; }
    public int A3 { get; internal set; }
    public int M3 { get; internal set; }
    /// <summary>At the rim.</summary>
    public int Ar { get; internal set; }
    public int Mr { get; internal set; }
    /// <summary>Floaters.</summary>
    public int Af { get; internal set; }
    public int Mf { get; internal set; }
    public int Pts { get; internal set; }
    /// <summary>Turnovers.</summary>
    public int To { get; internal set; }
}

/// <summary>The meter's after-image: where the ball was let go against the line, fading out.</summary>
public sealed record MeterFlash(double At, double Line, double Near, bool Quick, double E)
{
    /// <summary>s left.</summary>
    public double T { get; internal set; }
}

/// <summary>
/// One player: a body, where it is, and everything it is doing with the ball when it has it. Nothing here is a role:
/// the handler is whoever has the ball, and a player without it simply has that state idle.
/// A player's own state is kept in the view of the basket their team attacks (Basket.ToLocal), which is the one view
/// all the shooting rules were worked out in. Position and Velocity are on the court.
/// </summary>
public sealed class Player
{
    internal Player(int id, int team, Basket basket, BodyFrame frame, Vec2 start)
    {
        Id = id; Team = team; Basket = basket;
        Frame = BodyFrames.ClampFrame(frame);
        Vec2 at = basket.ToLocal(start);
        X = at.X; Y = at.Y;
        Mouse = Basket.LocalRim;
        Fit();
    }

    public int Id { get; }
    public int Team { get; }
    /// <summary>The basket this player's team attacks.</summary>
    public Basket Basket { get; }
    /// <summary>The body: height, wingspan, weight.</summary>
    public BodyFrame Frame { get; }

    // ---------- The body, worked out from its frame ----------
    /// <summary>ft more standing reach than the anchor; every height a hand or a release reaches moves by it.</summary>
    public double ReachD { get; private set; }
    /// <summary>A hand straight up, standing, ft.</summary>
    public double Stand { get; private set; }
    /// <summary>Arm length as a share of the anchor's, and shoulder to hand in ft.</summary>
    public double Len { get; private set; }
    public double Arm { get; private set; }
    /// <summary>ft more than the anchor that a hand gains in a jump; that a jump shot's release gains; that a finish gains.</summary>
    public double JumpD { get; private set; }
    public double ShotJumpD { get; private set; }
    public double LeapD { get; private set; }
    /// <summary>ms from leaving the floor to the top of the jump: a jumper's release, later for a taller body.</summary>
    public double RiseMs { get; private set; }
    /// <summary>Top speed; acceleration, stopping and cutting; how far a hand reaches out: shares of the anchor's.</summary>
    public double SpeedK { get; private set; }
    public double AccK { get; private set; }
    public double ReachK { get; private set; }
    /// <summary>Mass as a share of the anchor's, and half the body's width, ft.</summary>
    public double Mass { get; private set; }
    public double Radius { get; private set; }
    /// <summary>The dribble's height and how long a bounce takes, as shares of the anchor's.</summary>
    public double BounceK { get; private set; }
    public double RhythmK { get; private set; }
    /// <summary>ft tall.</summary>
    public double Height => Frame.H / 12;

    static readonly double VertA = BodyFrames.VerticalIn(BodyFrames.Anchor);

    void Fit()
    {
        BodyTraits k = BodyFrames.Body(Frame);
        double dv = (k.Vertical - VertA) / 12;
        ReachD = k.DReach; Stand = C.D_STAND + k.DReach;
        Len = k.ArmK; Arm = Situ.Arm * k.ArmK;
        JumpD = C.HAND_JUMP_K * dv; ShotJumpD = C.SHOT_JUMP_K * dv; LeapD = dv;
        RiseMs = C.RISE + k.ReleaseMs;
        SpeedK = k.SpeedK; AccK = k.AccK; ReachK = k.ArmK;
        Mass = C.MASS * k.MassK; Radius = C.BODY_P * Math.Sqrt(k.MassK);
        BounceK = k.BounceK; RhythmK = k.RhythmK;
    }

    // ---------- Where it is, in its basket's view ----------
    internal double X, Y, Vx, Vy;
    /// <summary>How far up a jump is, 0 to 1.</summary>
    public double H { get; internal set; }
    /// <summary>s into a jump with the ball, or -1.</summary>
    public double Up { get; internal set; } = -1;
    /// <summary>The velocity the jump was arrived at with, and how much of a full jump it is.</summary>
    internal double V0x, V0y;
    public double Lift { get; internal set; } = 1;
    /// <summary>s left recovering from a landing.</summary>
    public double Land { get; internal set; }
    /// <summary>s into a jump without the ball (to contest, block or rebound), or -1.</summary>
    public double JumpT { get; internal set; } = -1;
    /// <summary>0 to 1, how far a hand is up to contest. On defense the cursor drives it (see Defense.cs); with the ball it is 0.</summary>
    public double HandUp { get; internal set; }

    /// <summary>Where the player is in the view of the basket they attack, and how they are moving there.</summary>
    public Vec2 Local => new(X, Y);
    public Vec2 LocalVelocity => new(Vx, Vy);
    /// <summary>Where the player is on the court, and how they are moving.</summary>
    public Vec2 Position => Basket.ToCourt(new Vec2(X, Y));
    public Vec2 Velocity => Basket.DirToCourt(new Vec2(Vx, Vy));
    /// <summary>ft the feet are off the floor, in any jump: with the ball or without it.</summary>
    public double FeetOffFloor => H * (C.P_JUMP + JumpD);
    /// <summary>In the air: past the loading of a jump with the ball, or anywhere in one without it.</summary>
    public bool Airborne => (Up >= 0 && Up * 1000 >= C.LOAD) || JumpT >= 0;
    /// <summary>How high the hands reach now, to catch a ball: standing reach, raised by a jump.</summary>
    public double CatchHeight => C.CATCH_Z + ReachD + (Situ.HandJump + JumpD) * H;

    // ---------- Without the ball ----------
    public Stance Stance { get; } = new();
    public HandState Hand { get; } = new();

    // ---------- With the ball ----------
    public Dribble Drib { get; } = new();
    public Gather Hold { get; } = new();
    public ShotState Shot { get; } = new();
    /// <summary>The ball hand on gather steps and in the air: ft from the body's center. Null when the ball is not carried.</summary>
    public Vec2? Carry { get; internal set; }
    public ShotStats Stats { get; } = new();
    public MeterFlash? Flash { get; internal set; }
    /// <summary>A pass being wound up, or null.</summary>
    public PassWindup? Passing { get; internal set; }
    /// <summary>A name for the last thing done: with the ball, or to it ("Steal", "Block", "Deflection", "Rebound").</summary>
    public string LastMove { get; internal set; } = "";

    // ---------- This tick's input, in the basket's view, and last tick's buttons ----------
    /// <summary>Which way the stick is held (a unit vector, or nothing) and how far, 0 to 1.</summary>
    internal Vec2 Dir;
    internal double DirM;
    internal bool Post;
    internal Vec2 Mouse;
    /// <summary>The gather button held (off the ball: face it); the cursor is somewhere to face; the way a pass is aimed, or null for at the cursor.</summary>
    internal bool Face, Look;
    internal Vec2? PassAim;
    internal bool PrevShoot, PrevGather, PrevPass;
}
