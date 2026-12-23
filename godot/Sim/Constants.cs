namespace Basketball.Sim;

/// <summary>
/// The model's constants (the C object in sim/game.js), under the names the design document uses.
/// Units: inches, feet, ms and seconds, as noted.
/// </summary>
public static class C
{
    // The jump with the ball, the same for every shot. Pressing the button starts it: LOAD ms with the feet still
    // down while the legs bend, then RISE ms up and RISE ms down. Letting the button go lets the ball go. The top of
    // the jump, IDEAL ms after the press, is where a jumper is let go (for the anchor frame: a body's own is
    // Game.IdealMs). A floater is let go on the way up, FL_IDEAL ms after it: that is what gets it off before a shot
    // blocker is there. Let go before LOAD and the jump is a pump fake.
    public const double LOAD = 170, RISE = 350, IDEAL = 520, FL_IDEAL = 330;
    /// <summary>Takeoff: this share of the speed you arrived with is carried into the air, plus up to LEAN ft/s the way the stick is held.</summary>
    public const double KEEP = 0.5, LEAN = 5;
    /// <summary>ft: the handler's standing reach, and how much a full jump adds, for the anchor frame.</summary>
    public const double P_STAND = 8.3, P_JUMP = 2.3;
    /// <summary>ft: a defender's hand straight up, standing, for the anchor frame.</summary>
    public const double D_STAND = 8.2;
    /// <summary>Of every inch of vertical, what a jump shot's release and a contest hand gain from it.</summary>
    public const double SHOT_JUMP_K = 0.37, HAND_JUMP_K = 0.75;
    /// <summary>A jump from a standstill reaches STAND_LIFT of one taken at RUN_UP ft/s or more.</summary>
    public const double RUN_UP = 7, STAND_LIFT = 0.85;
    /// <summary>s to recover after coming down.</summary>
    public const double AIR_LAND = 0.25;

    // The ball in the air is in the hand, and the cursor is the hand. Within REACH ft of the body the ball is where
    // the cursor is, on a straight arm, so the further out it is held the lower it is. With the cursor FORM_R ft or
    // more away the ball is up in a shooting form instead: FORM_OUT ft toward the cursor, FORM_Z ft up before the jump.
    public const double REACH = 2.2, FORM_R = 3.2, FORM_OUT = 0.7, FORM_Z = 7.65;
    // The ball hand travels; it doesn't jump. On gather steps and in the air the ball goes after the cursor at BALL_V
    // ft/s, never behind the back. On the steps it is held at most HOLD_R ft out, HOLD_Z ft up.
    public const double BALL_V = 14, HOLD_R = 1.8, HOLD_Z = 3.6;
    /// <summary>ft from the rim: inside the first a shot is all finish, and beyond the second it is none.</summary>
    public const double NEAR0 = 4, NEAR1 = 8;
    /// <summary>A dunk: the ball at least this high, and within this of the rim's center.</summary>
    public const double DUNK_Z = 10.15, DUNK_BALL = 0.9;
    /// <summary>ft from the rim's center the hand keeps a ball that is 9 ft up or lower, and one 10 ft up.</summary>
    public const double UNDER_LOW = 2.0, UNDER_HIGH = 1.35;
    /// <summary>Nobody's center gets closer to the rim's than this.</summary>
    public const double KEEP_OUT = 1.0;
    /// <summary>in of scatter from a body met on the way up, for a meeting that took BUMP_REF ft/s off the shooter (scaled, up to 1.5 times).</summary>
    public const double BUMP_IN = 2, BUMP_REF = 7;
    /// <summary>The anchor's mass, and half of how close two bodies' centers can get, ft, for the anchor.</summary>
    public const double MASS = 1, BODY_P = 0.85;
    /// <summary>in of depth bias per ms of post-assist timing error.</summary>
    public const double KT = 0.09;
    /// <summary>ft/s: nobody moves faster than this, whatever they are doing.</summary>
    public const double PSPEED = 15;
    /// <summary>in the release has to make up, per ft/s of speed along the shot line: what moves the release line.</summary>
    public const double DRIFT_DEP = 1.0;
    public const double CONTEST_SIG = 6.0;
    public const double PERFECT_MS = 12;

    // dribbling
    /// <summary>Gather steps: s a step, and the speed a gather needs to be one on the move.</summary>
    public const double STEP_T = 0.2, GATHER_SPEED = 6;
    /// <summary>A drop step: ft a step, and how far (radians) off the line to the defender the first one has to be to go round them.</summary>
    public const double DROP_LEN = 2.4, DROP_AROUND = 1.25;
    /// <summary>Hands: reach from each shoulder, for the anchor (a body's own is its Arm, from wingspan).</summary>
    public const double ARM = 2.6, SHOULDER = 0.75;
    // The post stance (the body button, held, on the dribble): back to the defender, at most POST_SPEED ft/s, the ball
    // bounced POST_TOP ft high and at most POST_REACH ft out, on the far side. The body turns at TURN rad/s, into it and out.
    public const double POST_SPEED = 5.5, POST_TOP = 2.2, POST_REACH = 1.4, TURN = 9;
    // Out of the stance: within HOOK_RANGE ft a jump is a hook; further out, a turnaround jumper, which costs
    // SQUARE_IN in of scatter let go facing straight away, less the squarer it is, and TURN_IN for every half turn.
    public const double HOOK_RANGE = 10, SQUARE_IN = 8, TURN_IN = 1;
    /// <summary>Explosive from a stop, sharper to stop than to start.</summary>
    public const double DRIB_SPEED = 13.5, ACC0 = 85, DECEL = 95, REACH_MIN = 0.7, REACH_MAX = 2.4;
    /// <summary>Floaters: a lenient timed release, a high arc.</summary>
    public const double FL_KT = 0.07, FL_PERFECT = 20, FL_CONTEST_SIG = 5.0;
    /// <summary>Half a body's width where the ball hand must go round it, ft.</summary>
    public const double BODY_R = 0.75;
    /// <summary>A defender's resting hand is kept at least this far from the handler's center.</summary>
    public const double HAND_OFF = 0.95;
    /// <summary>in: the shooter's own share of the scatter, as the readout's bar draws it.</summary>
    public const double BAR_JUMPER = 3.15 + 15 * 0.052, BAR_FLOATER = 3.5 + 20 * 0.055;

    // ---------- Without the ball, defense, bodies, passing ----------
    /// <summary>A player on defense: top speed (ft/s), acceleration (ft/s²), and how close a hand must get to the ball (ft).</summary>
    public const double DEF_SPEED = 14, DEF_ACC = 60, STEAL_R = 0.55;
    // Facing: the body turns at FACE_TURN rad/s. Within FREE_A of the way it faces it moves at full speed, forward or
    // sliding; straight back it has BACK_K of it. The hand reaches no further round than REACH_A from straight ahead.
    // Set, it braces fully with its chest or back within SQUARE_A of square to whoever it meets, falling to SIDE_K of
    // that side-on.
    public const double FACE_TURN = 10, FREE_A = 1.92, BACK_K = 0.8, REACH_A = 2.0, SIDE_K = 0.45, SQUARE_A = 0.7;
    /// <summary>A screen or a box-out is a stance WIDE times as wide; boxing out you shuffle at BOX_SPEED of your speed.</summary>
    public const double WIDE = 1.15, BOX_SPEED = 0.45;
    // Bodies meeting. A body on its feet and slower than BRACE_V ft/s is set, and counts as up to BRACE times its mass
    // when something runs into it. Pressed together, each pushes toward where it wants to be with LEG ft/s² of leg
    // drive, or HOLD times that to stay where it is.
    public const double BRACE = 10, BRACE_V = 2, LEG = 32, HOLD = 1.15;
    /// <summary>A swipe: how long the hand is out (s), the wait before another, how long they are off balance after it, and their speed meanwhile.</summary>
    public const double REACH_T = 0.25, SWIPE_CD = 0.5, OFF_T = 0.3, OFF_K = 0.6;
    /// <summary>ft/s: a ball knocked loose leaves the hand this fast.</summary>
    public const double LOOSE_V = 12;
    // Passing. A tap is a chest pass, a second press within WIND makes it a bounce pass, and holding past LOB_T a lob,
    // thrown on the let-go: LOB_LIFT0 ft over the higher end at LOB_T, up to LOB_LIFT1 at LOB_FULL. Every pass but one
    // from the air leaves WIND after the press. PASS_RANGE: ft a pass aimed by direction is thrown for with nobody
    // along its line.
    public const double WIND = 0.2, LOB_T = 0.18, LOB_FULL = 0.7, LOB_LIFT0 = 3, LOB_LIFT1 = 10, PASS_RANGE = 18;
    /// <summary>ft/s along the floor; where a bounce pass hits it, as a share of the way; ft up where a pass leaves and is meant to be caught.</summary>
    public const double CHEST_V = 34, BOUNCE_V = 26, BOUNCE_AT = 2.0 / 3, PASS_Z = 4.2, CHEST_Z = 4.0, LOB_Z = 6.0;
    /// <summary>A planned bounce keeps this much of its speed up; the passer can't have it back this soon (s); nothing below this is caught (ft).</summary>
    public const double E_FLOOR = 0.8, PASS_LOCK = 0.4, CATCH_LOW = 0.5;
    /// <summary>ft: a pass aimed within this of where a teammate will be is pulled toward it (Settings.PassAssist).</summary>
    public const double MAGNET_R = 6;
    /// <summary>A deflected pass keeps this share of its speed, and goes up to this far (radians) off its line.</summary>
    public const double DEFLECT_K = 0.45, DEFLECT_A = 0.9;
    // An opponent catches a pass only this close, as a share of the reach a teammate catches it from, and only once
    // this share of a reaction time has passed since it was thrown: before that a ball into them is knocked away.
    public const double PICK_K = 0.7, PICK_T = 0.6;
    /// <summary>ft/s: a player running this fast away from the passer has their back to the ball.</summary>
    public const double BLIND_V = 6;
    /// <summary>A ball in the air is caught inside this reach (ft, for the anchor's arms) and below this height, standing.</summary>
    public const double CATCH_R = 1.6, CATCH_Z = 8.0;
    /// <summary>s: a player who got a hand to the ball can't also catch it this soon after.</summary>
    public const double TOUCH_LOCK = 0.35;
    /// <summary>A jump without the ball: s up and down, and s to recover after it.</summary>
    public const double JUMP_T = 0.5, JUMP_LAND = 0.45;
}
