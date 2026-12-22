// The game: one ball handler against an on-ball defender and a rim protector. All of the rules that used to live in
// the prototype's page are here: movement, dribbling, gathers and pivots, the defenders' AI, shots and their release.
// Nothing in this file touches the page. The page feeds it input, steps it, and draws the state it finds.
//
// A game is one plain object made by create(): no functions, so it can be copied, saved or sent. Copies share only
// the paths of balls already in flight, which are never changed once worked out.
// step(game, input) advances it by one tick of TICK seconds. The same seed and the same inputs always produce the
// same game, which is what replays, tests and networked play all rest on.
//
// Every exported function takes the game first. Inside the module, use(game) points the working names below
// (P, D, shot, ...) at that game's parts, so the rules read as they always have. State that gets replaced, not just
// changed, is reached through g (g.ball, g.last, ...).
//
// Units: feet, seconds, and ms where noted.
const GAME_EXPORTS = (() => {
"use strict";
const NODE = typeof module !== "undefined";
const PHX = NODE ? require("./physics.js") : window.PhysicsLib, LNX = NODE ? require("./launch.js") : window.LaunchLib;
const NZX = NODE ? require("./noise.js") : window.NoiseLib, SIT = NODE ? require("./situation.js") : window.SituationLib;
const FRX = NODE ? require("./frame.js") : window.FrameLib;
if (NODE) Object.assign(NZX.NOISE, require("./calibration.js"));   // in the page, calibration.js applies itself

// ---------- Model constants (inches, feet, ms) ----------
const C = {
  // The jump with the ball, the same for every shot. Pressing the mouse button starts it: LOAD ms with the feet still
  // down while the legs bend, then RISE ms up and RISE ms down. Letting the button go lets the ball go. The top of the
  // jump, IDEAL ms after the press, is where a jumper is let go (for the anchor frame: a body's own is idealMs()).  A floater is let go on the way up, FL_IDEAL ms after
  // it: that is what gets it off before a shot blocker is there. Let go before LOAD and the jump is a pump fake.
  LOAD: 170, RISE: 350, IDEAL: 520, FL_IDEAL: 330,
  KEEP: 0.5, LEAN: 5,            // takeoff: this share of the speed you arrived with is carried into the air, plus up to LEAN ft/s the way WASD is held
  P_STAND: 8.3, P_JUMP: 2.3,     // ft: the handler's standing reach, and how much a full jump adds, for the anchor frame
  D_STAND: 8.2,                  // ft: a defender's hand straight up, standing, for the anchor frame
  SHOT_JUMP_K: 0.37, HAND_JUMP_K: 0.75,   // of every inch of vertical, what a jump shot's release and a contest hand gain from it
  RUN_UP: 7, STAND_LIFT: 0.85,   // a jump from a standstill reaches this share of one taken at RUN_UP ft/s or more
  AIR_LAND: 0.25,                // s to recover after coming down
  // The ball in the air is in the hand, and the cursor is the hand. Within REACH ft of the body the ball is where
  // the cursor is, on a straight arm, so the further out it is held the lower it is. With the cursor FORM_R ft or
  // more away the ball is up in a shooting form instead: FORM_OUT ft toward the cursor, FORM_Z ft up before the jump.
  REACH: 2.2, FORM_R: 3.2, FORM_OUT: 0.7, FORM_Z: 7.65,
  // The ball hand travels; it doesn't jump. On gather steps and in the air the ball goes after the cursor at BALL_V
  // ft/s, never behind the back. On the steps it is held at most HOLD_R ft out, HOLD_Z ft up.
  BALL_V: 14, HOLD_R: 1.8, HOLD_Z: 3.6,
  NEAR0: 4, NEAR1: 8,            // ft from the rim: inside the first a shot is all finish, and beyond the second it is none
  DUNK_Z: 10.15, DUNK_BALL: 0.9, // a dunk: the ball at least this high, and within this of the rim's center
  UNDER_LOW: 2.0, UNDER_HIGH: 1.35,   // ft from the rim's center the hand keeps a ball that is 9 ft up or lower, and one 10 ft up
  KEEP_OUT: 1.0,                 // nobody's center gets closer to the rim's than this
  BUMP_IN: 2, BUMP_REF: 7,       // in of scatter from a body met on the way up, for a meeting that took BUMP_REF ft/s off the shooter (scaled, up to 1.5 times)
  // Bodies meeting (see there). The anchor's mass is MASS; a body's own is its frame's (m). A body on its feet and slower than BRACE_V ft/s is
  // set, and counts as up to BRACE times its mass when something runs into it. Pressed together, each pushes toward
  // where it wants to be with LEG ft/s² of leg drive, or HOLD times that to stay where it is.
  MASS: 1, BRACE: 10, BRACE_V: 2, LEG: 32, HOLD: 1.15,
  BODY: { P: 0.85, R: 1.35 },   // ft: half of how close two bodies' centers can get, for the anchor (r grows with the root of mass); the rim protector covers more
  CHARGE_V: 2, CHARGE_SET: 1.5, RESTRICTED: 4,   // a charge: flying this fast into a defender moving slower than this, who is at least this far from the rim
  KT: 0.09,                      // in of depth bias per ms of post-assist timing error
  PSPEED: 15, PACC: 70,
  DSPEED: 13, DACC: 50, CLOSE_SPEED: 15.5, CLOSE_ACC: 60,
  DRIFT_DEP: 1.0,                // in the release has to make up, per ft/s of speed along the shot line: what moves the release line
  CONTEST_SIG: 6.0,
  PERFECT_MS: 12,
  // dribbling
  STEP_T: 0.2, GATHER_SPEED: 6,   // gather steps
  DROP_LEN: 2.4, DROP_AROUND: 1.25, // a drop step: ft a step, and how far (radians) off the line to the defender the first one has to be to go round them
  ARM: 2.6, SHOULDER: 0.75,       // hands: reach from each shoulder, for the anchor (a body's own is arm, from wingspan)
  DEF_SPEED: 14, DEF_ACC: 60, STEAL_R: 0.55,                               // a player on defense: top speed, acceleration, and how close a hand must get to the ball
  // Facing, on defense (see Facing): the body turns at FACE_TURN rad/s. Within FREE_A of the way it faces it moves at
  // full speed, forward or sliding; straight back it has BACK_K of it. The hand reaches no further round than REACH_A
  // from straight ahead. Set, it braces fully with its chest or back within SQUARE_A of square to whoever it meets,
  // falling to SIDE_K of that side-on. The AI turns and runs once where it is going is RUN_TURN ft away and behind it.
  FACE_TURN: 10, FREE_A: 1.92, BACK_K: 0.8, REACH_A: 2.0, SIDE_K: 0.45, SQUARE_A: 0.7, RUN_TURN: 5,
  // Space off the ball (see Screens and boxing out): a screen or a box-out is a stance WIDE times as wide; boxing out
  // you shuffle at BOX_SPEED of your speed. SCREEN_ROOM: ft past touching that the AI goes round a screener by.
  WIDE: 1.15, BOX_SPEED: 0.45, SCREEN_ROOM: 0.6,
  // The post stance (Space, held, on the dribble): back to the defender, at most POST_SPEED ft/s, the ball bounced
  // POST_TOP ft high and at most POST_REACH ft out, on the far side. The body turns at TURN rad/s, into it and out.
  POST_SPEED: 5.5, POST_TOP: 2.2, POST_REACH: 1.4, TURN: 9,
  // Out of the stance: within HOOK_RANGE ft a jump is a hook (see Post shots); further out, a turnaround jumper, which
  // costs SQUARE_IN in of scatter let go facing straight away, less the squarer it is, and TURN_IN for every half turn.
  HOOK_RANGE: 10, SQUARE_IN: 8, TURN_IN: 1,
  DRIB_SPEED: 13.5, ACC0: 85, DECEL: 95, REACH_MIN: 0.7, REACH_MAX: 2.4,   // explosive from a stop, sharper to stop than to start
  // floaters: lenient timed release, high arc
  FL_KT: 0.07, FL_PERFECT: 20, FL_CONTEST_SIG: 5.0,
  // contact: nothing here is rolled. A foul is a hand or a body that was somewhere it had no right to be
  BODY_R: 0.75, ARM_HIT: 0.3, BOX_GAP: 1.75,   // BOX_GAP: how far in front of the shooter's center a defender boxing out stands       // a hand within this of the handler's center is on their body; within this of their off arm, on the arm
  REACH_V: 4,                       // ft/s: a hand that got there faster than this reached in. A hand that was already there did not
  HAND_OFF: 0.95,                   // the AI keeps its hand at least this far from the handler's center
  LUNGE: 1.2, LUNGE_T: 0.3,         // the AI's step in to go for a ball past its arm's reach: how far past, ft, and the longest it steps before it swipes, s
  REACH_SHORT: 0.25,                // ft: how far short of the ball the AI's swipe aims
  HAND_V: 14, REACH_T: 0.25,        // the AI's reach for the ball: hand speed, and how long it stays out (a swipe, see The defender's hand)
  BAR_R: 0.9, BAR_AI: 2.0, BAR_EXT: 2, SHOVE_D: 0.3, BAR_GRACE: 0.1, VERT_V: 2, OWN_R: 1.1,   // the arm bar (see The arm bar) and verticality (see Contact)
  SWIPE_CD: 0.5, OFF_T: 0.3, OFF_K: 0.6, LOOSE_V: 12,   // after a swipe: the wait before another, how long they are off balance after it, their speed meanwhile; a ball knocked loose leaves the hand this fast
  OPEN_NEAR: 0.1,                   // a ball under the AI's nose needs to have been left open for only this share of the time one at the end of its reach does
  PULLUP_RESPECT: 0.75,             // how far the AI takes a standing handler in range for a shooter, 0 to 1. The same for everyone
  BAR_JUMPER: 3.15 + 15*0.052, BAR_FLOATER: 3.5 + 20*0.055,   // in: the shooter's own share of the scatter, as the readout's bar draws it
  CONTACT_R: 1.9, FOUL_V: 3.5,      // a defender this close to a shooter and still coming at them this fast has run into them
  ARM_FOUL_R: 0.6,                  // a raised hand within this of a shooter's center is on their arms, not the ball (which leaves 0.7 ft out)
  LIVE_GAP: 3.4,                    // the AI stays at least this far off a triple threat: the drive is still there, so it can't crowd the shot
  BITE_R: 3.2,                      // the AI goes up for a jumper only from inside this, where a block is possible; so only there does a fake get it in the air
  EFFORT: 0.7, EFFORT_SD: 0.3, AIM_SD: 0.3,   // a contest: how much of its jump the AI typically gets, give or take this, and how far off the ball's line its hand is, ft
  BITE_FAR: 3.6, JUMP_SD: 60, LATE_JUMP: 60,   // ft: from inside this, seeing a shot, it means to go up once inside BITE_R; ms: how far off its timing is, typically; and past the release it read, it no longer goes up
  SET_V: 0.5, OVER_V: 2,            // rebounding: a player moving this slowly is set; one in the air and coming into them this fast is over their back
  // Passing (see Passing and teammates). The right button: a tap is a chest pass, a second press within WIND makes it a
  // bounce pass, and holding past LOB_T a lob, thrown on the let-go. Every pass but one from the air leaves WIND after the press.
  WIND: 0.2, LOB_T: 0.18, LOB_FULL: 0.7, LOB_LIFT: [3, 10], PASS_RANGE: 18,   // s, s, s; ft over the higher end, at LOB_T and at LOB_FULL; ft a pass aimed by a stick is thrown for with nobody along its line
  CHEST_V: 34, BOUNCE_V: 26, BOUNCE_AT: 2/3, PASS_Z: 4.2, CHEST_Z: 4.0, LOB_Z: 6.0,   // ft/s along the floor; where a bounce pass hits it; ft up
  E_FLOOR: 0.8, PASS_LOCK: 0.4, CATCH_LOW: 0.5,   // a bounce off the floor keeps this much of its speed up; the passer can't have it back this soon; nothing below this is caught
  MAGNET_R: 6,                      // ft: a pass aimed within this of where the teammate will be is pulled toward it (params.passAssist)
  DEFLECT_K: 0.45, DEFLECT_A: 0.9,  // a deflected pass keeps this share of its speed, and goes up to this far (radians) off its line
  PICK_K: 0.7, PICK_T: 0.6,         // a defender catches a pass only this close, as a share of the reach a teammate catches it from, and only
                                    // once this share of a reaction time has passed since it was thrown: before that a ball into them is knocked away
  CALL_T: 1.0,                      // s a call for the ball is heard
  BLIND_V: 6,                       // ft/s: a defender running this fast away from the passer has its back to the ball
};
const HOOP = { x: PHX.PHYS.RIM.x, y: PHX.PHYS.RIM.y };
// Where a player's center can be: anywhere on the half court, up to their own width from its lines. That includes the
// baseline and the floor under the backboard, whose bottom edge is 9.5 ft up.
const FLOOR = { x0: 0.6, x1: 49.4, y0: 0.6, y1: 46.4 };
const TICK = 1/120;                                  // seconds per step
// The rules of a game, for when they are switched on (game.flow.on).
const RULES = {
  SHOT_CLOCK: 14, TARGET: 21,                        // seconds to get a shot off; points that win
  CHECK: { x: 25, y: 31 },                           // where a possession starts: the top of the key, behind the arc
  FT_LINE: 13.75,                                    // the free-throw line, ft from the rim's center
  DEAD_T: 1.5, FT_GAP: 0.9,                          // pause after a whistle, and between free throws, s
  GRACE: 3.0,                                        // the ball can't be taken this soon after a check, or until the handler does something
  CATCH_R: 1.6, CATCH_Z: 8.0,                        // a loose ball is caught inside this reach and below this height, standing (placeholders until frames)
  TOUCH_LOCK: 0.35,                                  // a defender who got a hand to a shot can't also catch it this soon after
  REST_T: 1.5,                                       // a ball left lying this long is whistled dead
  COURT: { x0: 0, x1: 50, y0: 0, y1: 47 },
  LANE: { x0: 17, x1: 33, y1: 19 },                  // the painted lane: 16 ft wide, from the baseline to the free-throw line
  THREE_SEC: 3,                                      // s the ball handler may stay in it (see laneTick)
};

// ---------- State ----------
// fr: the body's frame (see Bodies); len, stand and the rest are worked out from it.
// side, main: whose body it is (see Who is who): side 0 or 1, and the side's own player or its AI teammate.
function makeDef(x, y, side, main) { return { x, y, vx: 0, vy: 0, hand: 0, h: 0, jumpT: -1, jumpAt: null, land: 0, len: 1, stand: C.D_STAND, plan: null, effort: 1, aimOff: 0,
                                             shade: 0, threat: 0, mode: null, upX: 25, upY: 13, upDist: 8, side, main, ...STANCE() }; }
function makeOff(x, y, side, main) { return { x, y, vx: 0, vy: 0, h: 0, jumpT: -1, land: 0, up: -1, v0x: 0, v0y: 0, lift: 1, side, main, ...STANCE() }; }
// facing and stance, on every body from the start (a copy of the game keeps its keys in the same order): fa, the way it
// faces, or null for none of its own (see Facing); a screen or a box-out, and how long it has been set; going round a screen
function STANCE() { return { fa: null, wide: false, boxing: false, screen: false, screenT: 0, scrT: 0, way: 0, swipeT: -1, swipeCd: 0, offT: 0, wantR: 0, bar: false, barL: 0, barPush: 0, barWant: false }; }
function create(opts = {}) {
  const game = {
    tick: 0,                                                 // steps taken
    duo: !!opts.duo,                                         // two players: whoever is not on offense controls the on-ball defender
    // each side's frame (see Bodies), or null for the anchor. Side 0 is the player; with two, each side's body is the
    // ball handler while it has the ball and the on-ball defender while it doesn't. Alone, side 1 is the defender's
    sideFr: [null, null],
    mateFr: [null, null],                                    // each side's AI teammate's frame, in the two against two
    defIn: { u: false, d: false, l: false, r: false, x: 25, y: 20 },   // that defender's keys and cursor this tick
    seed: (opts.seed ?? 1) | 0,                              // the game's random stream
    forced: [],                                              // values the next random rolls will take, for tests
    prev: [{ shot: false, gather: false, pass: false }, { shot: false, gather: false, pass: false }],   // each side's buttons as of the last tick, to see presses and releases
    aiPrev: { shot: false, gather: false, pass: false },     // the AI's, when it has the ball
    // Settings, the same for every player. None of them is a rating: each is the thing itself, in its own units.
    //   tAssist ms, bonus %, aAssist %, drift x       the shot: free timing error, what a perfect release tightens, aim help, how far momentum moves the release line
    //   fadeIn in                                      scatter that moving at 5 ft/s in the air adds to a jumper (a fadeaway's speed)
    //   layupSpeed ft/s                                the speed a layup can be taken at under control, for the anchor (a body's share of top speed scales it)
    //   readMs ms                                      the AI on the ball: how old its picture of the handler is
    //   reachWait s, reachEvery s, gamble              the AI's reach: how long a dribble must have been left open at the end of its reach, the wait before another,
    //                                                  and the share of its chances it goes for (0 to 1)
    //   stepUp %, sag ft, react ms                     the AI's help, its cushion, how late it sees a shot
    params: { tAssist: 15, bonus: 30, aAssist: 40, drift: 0, fadeIn: 2, layupSpeed: 11.4, readMs: 260, reachWait: 1.8, reachEvery: 3, gamble: 0.5, stepUp: 50,
              defOn: true, rimOn: true, sag: 4.5, react: 250,
              mateOn: !!opts.mates, passAssist: 50,          // two against two (see Passing and teammates); pass magnetism, %
              bothEnds: !!opts.bothEnds, aiMs: 30,           // alone: you defend when the other side has the ball, and how far off the AI's release is, ms (see The AI with the ball)
              watch: !!opts.watch },                         // alone: the AI plays every body, and you watch
    // The ball handler. up: s into a jump with the ball, or -1; v0x, v0y: the velocity they arrived with; lift: how
    // much of a full jump this one is. h: how high they are, 0 to 1. jumpT, land: a jump for a loose ball, as for a defender.
    P: makeOff(25, 26, 0, true),
    T: makeOff(41, 23, 0, false),                            // the ball handler's teammate, in the two against two
    D: makeDef(25, 20, 1, true),                             // on-ball defender
    R: makeDef(25, 9.5, 1, false),                           // rim protector; in the two against two, the teammate's defender
    // Passing. pass: the handler's pass being wound up, or null: { t s since the press, held, taps, lob }. call: s left
    // that a call for the ball is heard. ai: what the AI teammate is doing with the ball.
    pass: null, call: 0,
    ref: null,                                               // the last call, and why, in numbers (see What was called): { t, what, why, by: the side that did it }
    ao: aoFresh(),                                           // the AI playing the other side's player with the ball (see The AI with the ball)
    mate: { cut: 0, cd: 0, leg: 0, cx: 0, cy: 0, wx: 0, wy: 0, move: 2.5, spot: 0, tx: 0, ty: 0, sag: 0 },   // move: MATE_MOVE[0]
    trailT: [],                                              // where the teammate has been, for the defender guarding them                   // the AI teammate off the ball: a cut under way, and the wait before another
    offIn: { u: false, d: false, l: false, r: false, x: 25, y: 20 },   // a person's keys and cursor while their teammate has the ball
    mouse: { x: 25, y: 5.25 },                               // the cursor, in court coordinates
    carry: null,                                             // the ball hand on gather steps and in the air: { x, y }, ft from the body's center
    keys: { u: false, d: false, l: false, r: false, post: false },   // movement keys held, and the post stance (Space)
    shot: { state: "idle", kind: "jumper", t: 0, gatherSpeed: 0, vPerpG: 0, gx: 0, gy: 0, note: "", cooldown: 0, finish: false, quick: false, line: 520, avx: 0, avy: 0, bump: 0, barFoul: false },
    ball: null,                                              // the ball in flight, or null while it is in the handler's hands
    drib: { phase: 0, period: 400, side: 1, from: { x: 0.9, y: 0 }, to: { x: 0.9, y: 0 }, len: 0.9,
            top: 3, hold: 0, crossing: false, lastMove: "",
            post: false, faceA: null, spin: 0 },   // the post stance; faceA: the body's facing (radians) while it is not just the rim's; spin: which way it is turning
    // gathered ball: "none" (dribbling), "steps" (gather steps on the move), "pivot" (dead dribble, feet planted)
    hold: { state: "none", step: 0, t: 0, speed: 0, dir: { x: 0, y: -1 }, from: null, to: null, euro: 0, jumpStop: false,
            landedT: 0, center: null, pivot: null, free: null, freeSide: 0, face: { x: 0, y: -1 }, ext: 0, stripT: 0,
            live: false,                                     // a held ball that has not been dribbled yet: the triple threat
            firstFoot: 1, prints: [], stepDir: { x: 0, y: -1 }, stopping: false, fakeT: 0 },
    seen: [],                                                // what the defender has watched the handler do
    simT: 0,
    stats: { fga: 0, fgm: 0, a3: 0, m3: 0, ar: 0, mr: 0, af: 0, mf: 0, fta: 0, ftm: 0, pts: 0, to: 0 },
    theirStats: { fga: 0, fgm: 0, a3: 0, m3: 0, ar: 0, mr: 0, af: 0, mf: 0, fta: 0, ftm: 0, pts: 0, to: 0 },   // the AI's, when you play both ends: stats stay yours
    // The rules: two sides take turns on offense. With on false none of this applies and the ball simply comes back
    // to the handler after every shot, which is the shot lab.
    //   phase     "live", "ft" (free throws), "dead" (whistle blown, t seconds until next happens) or "over"
    //   loose     the ball is up for grabs after a miss or a block; lastTouch says which side touched it last
    //   value, fouled   what the shot in the air is worth, and whether the shooter was fouled
    flow: { on: !!opts.rules, phase: "live", t: 0, next: null, why: "", offense: 0, score: [0, 0], clock: RULES.SHOT_CLOCK,
            loose: false, looseT: 0, looseFrom: null, lastTouch: "o", value: 2, fouled: false, ft: 0, winner: null, grace: 0, lane: 0 },   // looseT: s the ball has been loose; lane: s the handler has been in the lane
    last: null,                                              // how the last shot was resolved
    lastPhys: null,                                          // last simulated shot, for the side-on replay
    lastSeq: 0, statsSeq: 0,                                 // bumped when last or stats change, so the page knows to redraw them
    fx: [], meterFlash: null,                                // floating text, rings and the meter's after-image
    // for the live readout only, never read by the rules: its own random stream, running make-chance estimates,
    // and bank targets already worked out
    view: { seed: ((opts.seed ?? 1) ^ 0x9E3779B9) | 0, est: {}, zs: null },
  };
  if (opts.frames) {
    if (opts.frames.P) game.sideFr[0] = FRX.clampFrame(opts.frames.P);
    if (opts.frames.D) game.sideFr[1] = FRX.clampFrame(opts.frames.D);
    if (opts.frames.R) game.R.fr = FRX.clampFrame(opts.frames.R);
  }
  if (opts.mateFrames) game.mateFr = opts.mateFrames.map(f => f ? FRX.clampFrame(f) : null);
  game.R.rim = !game.params.mateOn;                          // a rim protector, or a man to guard
  if (game.duo && !game.params.mateOn) game.params.rimOn = false;   // one against one: nobody waiting at the rim
  if (game.params.mateOn) game.params.rimOn = true;
  if (game.params.mateOn && !game.flow.on) { use(game); seat(); place({ x: 25, y: 26 }, { x: 25, y: 20 }, { x: 25, y: 9.5 }); }
  if (game.flow.on) { use(game); checkBall(); }
  return game;
}
let g, P, T, D, R, mouse, keys, shot, drib, hold, seen, stats, params;
function use(game) {
  g = game; ({ P, T, D, R, mouse, keys, shot, drib, hold, seen, stats, params } = game);
  fitBodies();
  if (!g.duo && P.side === 1 && game.theirStats) stats = game.theirStats;   // side 1 only has the ball when the AI plays it
}
// Each side's frame onto the body it plays now, and every body's numbers worked out from its frame. One against one,
// the side with the ball is the handler. Two against two every body is someone's all game (side, main), so its frame
// goes with it when the ball does.
// Whether the sides take turns with the ball: online, and alone when you play both ends or watch. Otherwise side 0
// has it every possession, and the score still goes to whichever side's turn it is.
const watching = () => params.watch && !g.duo;
const turns = () => g.duo || params.bothEnds || watching();
function fitBodies() {
  const sides = g.sideFr || [], off = turns() ? g.flow.offense : 0;
  if (params.mateOn) for (const b of [P, T, D, R]) b.fr = (b.main ? sides[b.side] : g.mateFr[b.side]) || null;
  else { P.fr = sides[off] || null; D.fr = sides[1 - off] || null; P.side = off; D.side = 1 - off; }
  fitBody(P); fitBody(D); fitBody(R); if (params.mateOn) fitBody(T);
}
// ---------- Who is who ----------
// Two against two, the four bodies keep their places in the rules: P has the ball (or last had it), T is P's teammate,
// D guards P and R guards T. Each body is someone's all game: side 0 or 1, the side's own player (main) or its AI
// teammate. A person plays their side's main body; alone, that is side 0's, on offense every possession, unless they
// play both ends, when the AI has side 1's on offense and they guard it. Watching, nobody is a person.
// When the teammate takes the ball, the two offensive bodies trade places, and so do the two defenders: everything
// about a body goes with it, so each place keeps the same object (the page holds on to them).
const isHuman = b => !!b.main && (g.duo || b.side === 0) && !b.rim && !watching();
function swapBodies(a, b) {
  const t = { ...a };
  for (const k of Object.keys(a)) delete a[k];
  Object.assign(a, b);
  for (const k of Object.keys(b)) delete b[k];
  Object.assign(b, t);
}
// A side's frame: side 0 is the player's, side 1 the other's (see sideFr). null is the anchor.
function setFrame(side, fr) { g.sideFr[side] = fr ? FRX.clampFrame(fr) : null; use(g); }
// ---------- Bodies ----------
// Each body is a frame, fr: height, wingspan and weight (see sim/frame.js). A body without one is the anchor, which
// plays exactly as the game did before frames, except the rim protector, who is a big. What the rules read of a body
// is worked out from its frame and kept on it as plain numbers:
//   reachD     ft more standing reach than the anchor; every height a hand or a release reaches moves by it
//   stand      a defender's hand straight up, standing, ft
//   len, arm   arm length as a share of the anchor's (a contest's reach), and shoulder to hand, ft
//   jumpD      ft more than the anchor that a hand gains in a jump (contests, blocks, rebounds)
//   shotJumpD  ft more than the anchor that a jump shot's release gains in the air
//   leapD      ft more than the anchor that a finish gains in the air: all of the vertical, where a jump shot uses a share
//   riseMs     ms from leaving the floor to the top of the jump: a jumper's release, later for a taller body
//   speedK, accK, reachK   top speed; acceleration, stopping and cutting; and how far a hand reaches out, as shares
//              of the anchor's. The rim protector's moves and hands were tuned for a big, so its shares are against the
//              Big preset's: by default it plays as it did
//   m, r       mass as a share of the anchor's (contact), and half the body's width, ft, which grows with the root of it
//   bounceK, rhythmK   the dribble's height and how long a bounce takes, as shares of the anchor's
const VERT_A = FRX.verticalIn(FRX.FRAME.ANCHOR);
const frameOf = b => b.fr || (b.rim ? FRX.PRESETS.big : FRX.FRAME.ANCHOR);
function fitBody(b) {
  const k = FRX.body(frameOf(b)), dv = (k.vertical - VERT_A)/12;
  b.reachD = k.dReach; b.stand = C.D_STAND + k.dReach;
  b.len = k.armK; b.arm = SIT.SITU.ARM*k.armK;
  b.jumpD = C.HAND_JUMP_K*dv; b.shotJumpD = C.SHOT_JUMP_K*dv; b.leapD = dv;
  b.riseMs = C.RISE + k.releaseMs;
  const tuned = b.rim ? FRX.body(FRX.PRESETS.big) : null;
  b.speedK = k.speedK/(tuned ? tuned.speedK : 1); b.accK = k.accK/(tuned ? tuned.accK : 1); b.reachK = k.armK/(tuned ? tuned.armK : 1);
  b.m = C.MASS*k.massK; b.r = b.rim ? C.BODY.R : C.BODY.P*Math.sqrt(k.massK);
  b.bounceK = k.bounceK; b.rhythmK = k.rhythmK;
}
// The handler's jump: the top, where a jumper is let go, and when the feet come down, ms after the press.
const idealMs = () => C.LOAD + P.riseMs;
const landMs = () => C.LOAD + 2*P.riseMs;
const defenders = () => { const a = []; if (params.defOn) a.push(D); if (params.rimOn) a.push(R); return a; };
// Seeded random numbers (mulberry32). The live readout draws from its own stream, so looking at the odds never
// changes what happens next.
function nextRandom(o) { o.seed = o.seed + 0x6D2B79F5 | 0; let t = Math.imul(o.seed ^ o.seed >>> 15, 1 | o.seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0)/4294967296; }
let viewing = false;
const rnd = () => viewing ? nextRandom(g.view) : g.forced.length ? g.forced.shift() : nextRandom(g);

function gauss(){ const u1 = Math.max(1e-9, rnd()), u2 = rnd(); return Math.sqrt(-2*Math.log(u1))*Math.cos(2*Math.PI*u2); }
const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

// ---------- Physics shots (milestone 4) ----------
// Jumpers, floaters and layups are launched and simulated against a real rim and backboard.
// What the body is doing in the air does not push the ball anywhere. A shooter makes up for their own motion: toward
// or away from the rim by when they let go, which moves the release line (lineFor), and sideways without being asked.
// Moving is paid for in scatter and in the line moving, not in an error to steer against.
function physNoise(inp, sc, z) { NZX.NOISE.BONUS = params.bonus/100; return NZX.sampleNoise(inp, sc, z || [gauss(), gauss()]); }
function physRates(inp, sc, n, zs) {
  let m = 0, b = 0;
  for (let i = 0; i < n; i++) {
    const L = LNX.buildLaunch({ ...inp, noise: physNoise(inp, sc, zs && zs[i]) });
    if (!L) continue;
    const r = PHX.simulateShot(L, { quick: true, hands: inp.hands || [] });
    if (r.made) m++; if (r.blocked) b++;
  }
  return { make: m/n, block: b/n };
}
// A release used to run 80 simulated shots on the spot to report its odds, which made that one tick a thousand times
// dearer than any other. Now it only takes the random draws those shots would have used and keeps them with what
// went into the shot. lastOdds() runs them when the readout asks. The draws are the same ones, so so are the odds.
// hands: the defenders' hands as numbers (handSpecs), since a game holds no functions.
const oddsLater = (inp, sc, hands, n = 80) => ({ inp: { ...inp, hands }, sc, zs: Array.from({ length: n }, () => [gauss(), gauss()]) });
const oddsCache = new Map();                         // outside any game: the odds follow from the draws, so they can be shared
function lastOdds() {
  const L = g.last;
  if (!L) return null;
  if (!L.odds) return { make: L.chance, block: L.block };
  const key = JSON.stringify([L.odds, params.bonus]);
  let r = oddsCache.get(key);
  if (!r) { if (oddsCache.size > 20) oddsCache.clear(); r = physRates({ ...L.odds.inp, hands: L.odds.inp.hands.map(SIT.handPath) }, L.odds.sc, L.odds.zs.length, L.odds.zs); oddsCache.set(key, r); }
  return r;
}
const handSpecs = () => SIT.handSpecs(P, defenders(), shot.state === "shooting" ? shot.t : null, true);   // every defender's hand is where they put it
const handPaths = () => handSpecs().map(SIT.handPath);
function physOut(sr, layup) {
  if (!sr) return { make: false, big: "Miss", sub: layup ? "Blown layup" : "Airball" };
  const r = sr.res;
  if (r.blocked) return { make: false, big: "Blocked", sub: layup ? "Swatted at the rim" : "Hand on the ball", touched: true };
  if (r.goaltend) return { make: true, big: "Make", sub: "Goaltending" };
  // a tip: a hand got a piece of it, and it carried on off line
  if (r.tipped) return { make: r.made, big: r.made ? "Make" : "Miss", sub: r.made ? "Tipped, and in anyway" : "Tipped", touched: true };
  return { make: r.made, big: r.made ? "Make" : "Miss", sub: layup ? (LAYUP_LABEL[r.label] || r.label) : r.label };
}
const liveZ = reuse => (reuse && g.view.zs) ? g.view.zs : (g.view.zs = Array.from({ length: 14 }, () => [gauss(), gauss()]));
// running estimate: a few simulated shots per refresh. Estimates sharing a refresh share their random draws (zs),
// so the gap between them is the effect of aim and momentum, not noise.
function liveRates(key, inp, sc, zs) {
  const p = physRates(inp, sc, 14, zs), e = g.view.est[key];
  g.view.est[key] = e === undefined ? p : { make: e.make + (p.make - e.make)*0.12, block: e.block + (p.block - e.block)*0.12 };
  return g.view.est[key];
}
const liveChance = (key, inp, sc, zs) => liveRates(key, inp, sc, zs).make;
// hs: the defenders' arms as numbers (handSpecs), to say afterwards whose arm touched the ball
function physShot(inp, sc, hs = []) {
  const L = LNX.buildLaunch({ ...inp, noise: physNoise(inp, sc) });
  if (!L) return null;
  // under the rules a miss stays in play, so follow the ball until it has all but stopped bouncing
  const far = g.flow.on ? { floorBounces: 8, tMax: 8 } : { floorBounces: 2 };
  const res = PHX.simulateShot(L, { ...far, hands: inp.hands || [] }), arm = res.touchBy === null ? null : hs[res.touchBy];
  return { L, res, toucher: arm ? (defenders()[arm.i] === D ? "D" : "R") : null };
}
// when the result is known: through the net, or the first time the ball drops below the rim after its peak
function decideTime(res) {
  if (res.made) return res.madeAt;
  const p = res.path; let apex = 0;
  for (let i = 1; i < p.length; i++) if (p[i].z > p[apex].z) apex = i;
  for (let i = apex + 1; i < p.length; i++) if (p[i].z < 9.2) return p[i].t;
  return p[p.length - 1].t;
}
// A simulated flight is written once and only read after that, so copies of a game share it instead of copying it.
const fixed = new WeakSet();
const keep = res => { fixed.add(res.path); fixed.add(res.contacts); return res; };
// toucher: "D" or "R" if that defender's arm touched the ball, at touchT s into its flight
function startPathBall({ L, res, toucher }) {
  const RR = PHX.PHYS.RIM; keep(res);
  const hit = res.contacts.find(k => k.type === "rim" || k.type === "board" || k.type === "hand");   // the first thing it came off, which everyone can see
  g.ball = { phase: "path", t: 0, path: res.path, made: res.made, decideT: decideTime(res), endT: res.path[res.path.length - 1].t, hitT: hit ? hit.t : null,
           announced: false, relZ: L.pos.z, rimDist: Math.hypot(L.pos.x - RR.x, L.pos.y - RR.y) || 1, toucher, touchT: res.touchT };
  g.lastPhys = { path: res.path, contacts: res.contacts, from: L.pos, made: res.made };
}
// Where a ball on a path is at time t into it, and where it is now.
function pathAt(b, t) {
  let i = 0;
  while (i < b.path.length - 1 && b.path[i + 1].t <= t) i++;
  return b.path[i];
}
const pathPoint = b => pathAt(b, b.t);
// Does the handler have the ball? Not while it is in the air, loose, or dead.
const graceOver = () => !g.flow.on || g.flow.grace <= 0;
const inPlay = () => !g.flow.on || g.flow.phase === "live" || g.flow.phase === "ft";
const ballFree = () => inPlay() && !g.flow.loose && (!g.ball || (g.ball.phase === "path" && g.ball.announced));
const LAYUP_LABEL = { "Swish": "Finished", "Bank": "Kissed off the glass", "In off the rim": "Rolled in", "In and out": "In and out",
  "Front rim": "Short off the front", "Back iron": "Too strong", "Off the side": "Off the side", "Off the glass": "Too strong off the glass", "Airball": "Blown layup" };

// ---------- Geometry ----------
const { frame, isThree } = SIT;
function aimOf(p, f) {
  const ax = mouse.x - p.x, ay = mouse.y - p.y;
  if (Math.hypot(ax, ay) < 0.5) return { theta: 0.5, lat: f.dist*12*Math.tan(0.5) };   // cursor on your own body is not aiming
  const cross = f.u.x*ay - f.u.y*ax, dot = f.u.x*ax + f.u.y*ay;
  const theta = Math.atan2(cross, dot);
  return { theta, lat: f.dist*12*Math.tan(clamp(theta, -0.6, 0.6)) };
}

// ---------- What a jump is taken for ----------
// A jump is read as it starts: a shot from range, a floater or a finish. The AI goes by it: a shot blocker goes up
// for a finish on a timer, and stays down for a floater. For the shooter it settles what is asked of the release:
//   a finish            nothing: no line and no aim, wherever the ball is let go. The cursor is the ball
//   a floater           the quick line, on the way up
//   a shot from range   the top of the jump
// All of it is settled as the feet leave, and nothing about it moves after that.
// What a jump from here would be taken for. Out of the post stance: a hook in close, a turnaround jumper further out.
function shotContext() {
  if (drib.post && hold.state === "none" && frame(P).dist <= C.HOOK_RANGE) return { kind: "layup", note: "Hook shot", hook: true };
  const cx = SIT.shotContext(P, hold);
  return drib.post && cx.kind === "jumper" ? { ...cx, note: "Turnaround" } : cx;
}

// ---------- Jumpers ----------
// Which way an input is held, and how far (m, 0 to 1). The four keys are all the way; a stick sends (mx, my) in court
// coordinates instead, up to 1 long, and how far it is pushed is how fast its player wants to go.
function heldDir(i) {
  if (typeof i.mx === "number" && typeof i.my === "number") {
    const l = Math.hypot(i.mx, i.my);
    return l < 1e-3 ? { x: 0, y: 0, m: 0 } : { x: i.mx/l, y: i.my/l, m: Math.min(1, l) };
  }
  const ax = (i.r ? 1 : 0) - (i.l ? 1 : 0), ay = (i.d ? 1 : 0) - (i.u ? 1 : 0), l = Math.hypot(ax, ay);
  return l ? { x: ax/l, y: ay/l, m: 1 } : { x: 0, y: 0, m: 0 };
}
// An optional part of an input (a stick's): kept when it was sent, gone when it was not, so the keys take over again.
function setStick(to, from, a, b) {
  if (from && typeof from[a] === "number" && typeof from[b] === "number") { to[a] = from[a]; to[b] = from[b]; } else { delete to[a]; delete to[b]; }
}
function inputDir() { const d = heldDir(keys); return d.m ? d : null; }
// ---------- The jump ----------
// One jump for every shot. What you carry into the air is decided at takeoff and nothing changes it after that:
// KEEP of the speed you arrived with, plus up to LEAN ft/s the way WASD is held while the legs load. So holding away
// from the rim from a standstill is a fadeaway, holding toward it off a drive is a runner, and holding against your
// own momentum is a hard stop.
// pullup: a jump read as a jumper off the dribble. With no WASD held as the legs load, that is a pull-up: the plant
// stops you, and nothing is carried into the air. Holding a direction still leans you into a fade or a runner.
function airVelocity(vx, vy, pullup = false) {
  const d = inputDir();
  if (!d && pullup) return { x: 0, y: 0 };
  return { x: vx*C.KEEP + (d ? d.x*C.LEAN*d.m : 0), y: vy*C.KEEP + (d ? d.y*C.LEAN*d.m : 0) };   // a stick half way leans half as hard
}
// The release line, ms after the press. A jump has one, and it stays where it is once the feet have left:
//   the top of the jump, for a set shot
//   quick, on the way up, for a jump off a drive from floater range: what the AI also reads as a floater
// Moving along the shot line would carry the ball long or short, and the release makes up for it: later going away
// from the rim, earlier going at it. The line is placed where that is, so it is always the release that puts the
// depth right. The quick line moves half as far. near: how much of the shot is a finish, which has no timed release.
function lineFor(quick, vx, vy, f, near) {
  const along = (vx*f.u.x + vy*f.u.y)*C.DRIFT_DEP*params.drift/C.KT*(1 - near);
  return quick ? C.FL_IDEAL - Math.round(0.5*along) : idealMs() - Math.round(along);
}
// What a jumper taken with this velocity in the air is called. Going away from the rim is a fade; anything else is drift.
function fadeOf(vx, vy, f) {
  const along = vx*f.u.x + vy*f.u.y, lat = vx*f.r.x + vy*f.r.y;
  if (along > -2) return false;
  return Math.abs(lat) < 0.4*Math.abs(along) ? "back" : lat < 0 ? "left" : "right";
}
// in of scatter from moving through the air at this speed
const airScatter = speed => params.fadeIn*speed/C.LEAN;
const FADE_NAME = { back: "Fadeaway", left: "Side fade left", right: "Side fade right" };
// How far up the jump is, 0 to 1, t ms after the press.
const jumpCurve = (t, rise = P.riseMs) => { const a = t - C.LOAD; return a <= 0 || a >= 2*rise ? 0 : 1 - ((a - rise)/rise)**2; };
// How much of a full jump one taken at this speed is.
const liftAt = v0 => C.STAND_LIFT + (1 - C.STAND_LIFT)*clamp(v0/C.RUN_UP, 0, 1);
// How much of a shot is a finish. A jump that started as a finish is all finish, wherever the ball is let go. Any
// other is by distance: all of it at the rim, none of it from range, and a mix in between.
const nearOf = (finish, dist) => finish ? 1 : 1 - clamp((dist - C.NEAR0)/(C.NEAR1 - C.NEAR0), 0, 1);

// ---------- The ball in the air ----------
// Where the ball is: in the hand, and the hand is where the cursor puts it (see REACH, above). h: how far up the
// jump is, which is now unless something else is asked for.
//   out      ft from the body's center      placed   1 when the cursor has it on a straight arm, 0 in a shooting form
//   side     -1 to 1: how far to the shooter's left or right of their line to the rim it is held
function airBall(h = P.h) {
  const f = frame(P), c = shot.state === "shooting" && g.carry ? carryOffset() : { x: mouse.x - P.x, y: mouse.y - P.y };
  const cx = c.x, cy = c.y, cd = Math.hypot(cx, cy);
  const dir = cd > 0.05 ? { x: cx/cd, y: cy/cd } : f.u;
  const reach = C.REACH*P.len, form = clamp((cd - reach)/(C.FORM_R - reach), 0, 1);   // longer arms hold it further out
  // a finish goes up with everything the body has; a jump shot with a share of it (see Bodies)
  const near = nearOf(shot.state === "shooting" && shot.finish, f.dist), jumpD = P.shotJumpD + (P.leapD - P.shotJumpD)*near;
  const armOut = Math.min(cd, reach), armZ = C.P_STAND - P.arm + Math.sqrt(P.arm*P.arm - armOut*armOut);
  const out = armOut + (C.FORM_OUT - armOut)*form, z = armZ + (C.FORM_Z - armZ)*form + P.reachD + (C.P_JUMP + jumpD)*h;
  let x = P.x + dir.x*out, y = P.y + dir.y*out;
  const side = clamp(((x - P.x)*f.r.x + (y - P.y)*f.r.y)/reach, -1, 1);
  // The hand keeps the ball out from under the rim, where a ball let go has nowhere to go but up into it: the lower
  // the ball, the further out it stays. Once it is high enough to go over the rim, it can.
  if (z < C.DUNK_Z) {
    const need = C.UNDER_LOW - (C.UNDER_LOW - C.UNDER_HIGH)*clamp(z - 9, 0, 1), rx = x - HOOP.x, ry = y - HOOP.y, rd = Math.hypot(rx, ry);
    if (rd < need) { const ax = rd > 0.01 ? rx/rd : -f.u.x, ay = rd > 0.01 ? ry/rd : -f.u.y; x = HOOP.x + ax*need; y = HOOP.y + ay*need; }
  }
  return { x, y, z, out, placed: 1 - form, side };
}
// ---------- The ball hand ----------
// On gather steps and in the air the ball is in a hand that goes after the cursor, in a straight line at BALL_V, so a
// swing from one side to the other takes time and comes across the chest. It does not go behind the back: when the
// straight way would, it goes by the front instead. Front is the way the steps are going, and in the air the way to
// the rim. On the steps the ball is held at most HOLD_R out; in the air, out to where the shooting form begins.
const carryOffset = () => g.carry;
function carryTarget(rmax) {
  const cx = mouse.x - P.x, cy = mouse.y - P.y, cd = Math.hypot(cx, cy), k = cd > rmax ? rmax/cd : 1;
  return { x: cx*k, y: cy*k };
}
// The hand starts where the ball is: a gather picks the dribble up from wherever it was.
function startCarry(x, y) { const o = { x: x - P.x, y: y - P.y }, d = Math.hypot(o.x, o.y), k = d > C.HOLD_R*P.len ? C.HOLD_R*P.len/d : 1; g.carry = { x: o.x*k, y: o.y*k }; }
function moveCarry(dt) {
  const air = shot.state === "shooting", front = air ? frame(P).u : hold.stepDir, k = g.carry;
  let t = carryTarget(air ? C.FORM_R : C.HOLD_R*P.len);
  // where the straight way crosses the line straight back from the body, if it does: behind it, go by the front
  const sideK = -k.x*front.y + k.y*front.x, sideT = -t.x*front.y + t.y*front.x;
  if (sideK*sideT < 0) {
    const u = sideK/(sideK - sideT), fx = k.x + (t.x - k.x)*u, fy = k.y + (t.y - k.y)*u;
    if (fx*front.x + fy*front.y < 0) t = { x: front.x*C.BODY_R, y: front.y*C.BODY_R };
  }
  const mx = t.x - k.x, my = t.y - k.y, ml = Math.hypot(mx, my), go = C.BALL_V*dt;
  if (ml <= go) { k.x = t.x; k.y = t.y; } else { k.x += mx/ml*go; k.y += my/ml*go; }
}

// High and close: the ball over the rim. Then it is not shot, it is put through.
const canDunk = ball => shot.state === "shooting" && ball.z >= C.DUNK_Z && Math.hypot(ball.x - HOOP.x, ball.y - HOOP.y) <= C.DUNK_BALL
                        && !(g.flow.on && g.flow.phase === "ft");
const jumperContest = () => SIT.jumperContest(P, defenders());
const floaterContest = () => SIT.floaterContest(P, defenders());
const cleanLook = (fade, moveSpeed) => SIT.cleanLook(P, defenders(), fade, moveSpeed);

// ---------- A shot ----------
// Everything about a ball let go t ms into the jump, as things stand: the launch (inp), its scatter (sc), and what
// went into them. What a shot is follows from what the jump was taken for (see above) and from how far out it is:
//   a finish        the hand finds the rim, so the cursor is free to place the ball, and timing only matters as a
//                   hang. Let go far from the rim it is a heave, and pays for every foot.
//   from range      the cursor has to aim and the release has to be on the line. On the quick line the ball is
//                   pushed: off sooner, looser, with more arc. On the top line it is set. Close in, a shot that did
//                   not start as a finish is part one, by distance.
// o: { ball (airBall), av (velocity in the air), v0 and vp0 (speed at the jump, and the part of it across the shot
//      line), finish, quick, line, euro, bump, foul }, and, for forecasts: t null means on the line; hangMs; perfect
//      means with no aim error.
function shotAt(t, o) {
  const f = frame(P), near = nearOf(o.finish, f.dist), far = 1 - near, quick = !!o.quick, line = o.line;
  const e = t === null ? 0 : t - line;
  const q = clamp(1 - Math.max(0, Math.abs(e) - (quick ? C.FL_PERFECT : C.PERFECT_MS))/40, 0, 1);
  const eEff = Math.sign(e)*Math.max(0, Math.abs(e) - params.tAssist);
  const form = { jumper: quick ? 0 : far, floater: quick ? far : 0, layup: near };
  const air = Math.hypot(o.av.x, o.av.y), aim = aimOf(P, f), along = o.av.x*f.u.x + o.av.y*f.u.y, assistK = 1 - params.aAssist/100;
  const con = quick ? floaterContest() : jumperContest(), c = con.c*far;   // at the rim a defender is a body and an arm, nothing else
  const clean = cleanLook(false, Math.max(o.v0, air))*form.jumper;
  const hangMs = t === null ? (o.hangMs || 0) : Math.max(0, t - idealMs());            // past the top of the jump is a hang: it costs control
  const fin = SIT.finishScatter({ speed: o.v0, vPerp: o.vp0, side: o.ball.side, hangMs, euro: o.euro || 0, limit: params.layupSpeed*P.speedK, dist: o.finish ? f.dist : 0, hook: o.hook });
  // a turnaround: what is still to turn when it is let go, and the turning already done, cost a jumper touch
  const turnIn = form.jumper*(C.SQUARE_IN*(1 - Math.cos(o.square || 0))/2 + C.TURN_IN*(o.turned || 0)/Math.PI);
  const from = { pos: { x: o.ball.x, y: o.ball.y, z: o.ball.z }, form };
  // every shot goes at the rim: the backboard comes into play only by where the ball goes
  const hs = handSpecs();
  const base = { ...from, player: { x: P.x, y: P.y }, contest: c, hands: hs.map(SIT.handPath) };
  const inp = o.perfect ? base : { ...base, aimTheta: clamp(aim.theta, -0.6, 0.6)*assistK*far, timingMs: eEff*far };
  const sc = { form, dist: f.dist, q, move: o.v0, contest: c, clean, fadeIn: airScatter(air), bump: o.bump ? C.BUMP_IN*Math.min(1.5, o.bump/C.BUMP_REF) : 0, turn: turnIn,
               extra: Math.hypot(fin.parts[1], fin.parts[2])*(o.foul ? 1.15 : 1) };
  // the same scatter by what it comes from, for the readout's bar: touch, placement and hang, movement, the defense
  const own = Math.sqrt((form.jumper*C.BAR_JUMPER**2 + form.floater*C.BAR_FLOATER**2)*(1 - params.bonus/100*q)**2 + near*fin.parts[0]**2);
  const moved = Math.sqrt(form.jumper*(0.0196*o.v0*o.v0 + airScatter(air)**2) + form.floater*0.0064*o.v0*o.v0 + near*fin.parts[2]**2);
  const parts = [own, Math.sqrt(near)*fin.parts[1], moved, Math.hypot((form.jumper*C.CONTEST_SIG + form.floater*C.FL_CONTEST_SIG)*c, sc.bump)];
  return { inp, sc, hs, f, near, far, quick, e, eEff, q, line, form, air, along, aim, assistK, con: { ...con, c }, clean, hangMs, turnIn, hook: !!o.hook,
           sig: { ...NZX.scatterIn(sc), parts, limit: fin.limit } };
}
// How far from facing the rim a shooter out of the post still is, in radians: 0 square to it, π facing straight away.
function squareNow(faceA = shot.faceA) {
  if (faceA === null || faceA === undefined) return 0;
  const f = frame(P), d = Math.atan2(f.u.y, f.u.x) - faceA;
  return Math.abs(Math.atan2(Math.sin(d), Math.cos(d)));
}
// What to call it, afterwards. A name for what was done, and nothing more.
function nameOf(s, dunk, upMs) {
  if (dunk) return "Dunk";
  if (s.near >= 0.5 && s.hook) return "Hook shot";
  if (s.near >= 0.5) {
    const how = P.y < HOOP.y - 0.2 ? "Reverse layup" : s.hangMs > 80 ? "Hanging layup" : upMs < idealMs() - 130 ? "Scoop" : "Layup";
    return how;
  }
  if (s.quick) return "Floater";
  const fade = fadeOf(P.vx, P.vy, s.f);
  if (s.turnIn > 0.3) return fade ? "Turnaround fadeaway" : "Turnaround jumper";
  return fade ? FADE_NAME[fade] : s.along > 4 ? "Runner" : shot.gatherSpeed > 6 ? "Pull-up jumper" : "Jump shot";
}

// ---------- Contact ----------
// A shooting foul is contact, worked out at the release from where the defenders and their arms are:
//   "Arm bar"                an arm bar still on them after they left the floor (see The arm bar)
//   "Ran into the shooter"   a defender right on them and still coming
//   "On the arm"             a raised hand on the shooter's arms that came across onto them, faster than VERT_V, came
//                            down onto them in a jump, or was reached out of the defender's own space (further than
//                            OWN_R from them) over the shooter. Verticality: a hand in the defender's own space, going
//                            straight up or held there, is no foul, even if the shooter jumps into it
// hs: the defenders' arms as numbers (handSpecs). Returns what the foul was, or null; foulWhy also says why, in numbers.
const shotFoul = hs => (foulWhy(hs) || {}).name || null;
function foulWhy(hs) {
  const n = v => v.toFixed(1);
  if (shot.barFoul) return { name: "Arm bar", why: "their arm bar was still on the shooter after the shooter left the floor", by: D.side };
  for (const d of defenders()) {
    const dx = P.x - d.x, dy = P.y - d.y, dist = Math.hypot(dx, dy) || 1, v = (d.vx*dx + d.vy*dy)/dist;
    if (dist <= C.CONTACT_R && v > C.FOUL_V) return { name: "Ran into the shooter", why: `${n(dist)} ft from the shooter and still coming at ${n(v)} ft/s`, by: d.side };
  }
  for (const a of hs) {
    if (a.z0 < 7 && !(a.jumpStart !== null && a.jumpStart <= 0.1)) continue;           // the arm is down
    // A hand that is on the shooter now is a foul unless the shooter is the one who brought them together: a jump
    // carries its momentum, and flying into a hand that was already there is not the hand's doing.
    const dx = P.x - a.hx, dy = P.y - a.hy, dl = Math.hypot(dx, dy) || 1, d = defenders()[a.i];
    const hand = ((d.hvx ?? a.vx)*dx + (d.hvy ?? a.vy)*dy)/dl, shooter = -(P.vx*dx + P.vy*dy)/dl;   // how fast each is closing on the other
    const across = hand > C.VERT_V && hand >= shooter - 0.5, down = d.jumpT >= 0.25;   // coming at them, or coming down on them
    const over = Math.hypot(a.hx - a.sx, a.hy - a.sy) > C.OWN_R*(d.reachK || 1);   // reached out of their own space, over the shooter
    const reach = Math.hypot(a.hx - a.sx, a.hy - a.sy);
    const how = over ? `a hand reached ${reach.toFixed(1)} ft out over the shooter, out of the defender's own space` : across ? `a hand came across onto the shooter's arms at ${hand.toFixed(1)} ft/s` : "a hand came down on the shooter's arms in a jump";
    if (dl < C.ARM_FOUL_R && (across || down || over)) return { name: "On the arm", why: how, by: d.side };
    // and where the hand is carried in the next moment, against where the shooter is now
    if (across) for (const t of [0.05, 0.1]) if (Math.hypot(a.hx + a.vx*t - P.x, a.hy + a.vy*t - P.y) < C.ARM_FOUL_R) return { name: "On the arm", why: `a hand was carried onto the shooter's arms at ${hand.toFixed(1)} ft/s`, by: d.side };
  }
  return null;
}
// What a foul does to a shot's outcome: nothing if it went in (an and-one), free throws if it did not.
function fouledOut(out, foul, value) {
  if (!foul) return out;
  out.foul = foul;
  if (out.make) out.sub = "And one"; else { out.big = "Foul"; out.sub = `${foul}: ${value === 3 ? "three" : "two"} free throws`; }
  return out;
}
// A dunk is carried to the rim and put through it: no arc and no scatter. The only thing that stops it is an arm.
// The ball goes with the hand from where it is to just above the rim; an arm in the way there takes it as it would
// take any ball. If nothing is, it goes down through the rim.
function dunkShot(ball, hs) {
  const RR = PHX.PHYS.RIM, hands = hs.map(SIT.handPath);
  const from = { x: ball.x, y: ball.y, z: ball.z }, top = { x: RR.x, y: RR.y, z: RR.z + 0.75 };
  const far = Math.hypot(top.x - from.x, top.y - from.y, top.z - from.z) || 0.01, T = far/14, vel = { x: (top.x - from.x)/T, y: (top.y - from.y)/T, z: (top.z - from.z)/T };
  const opts = g.flow.on ? { floorBounces: 8, tMax: 8 } : { floorBounces: 2 };
  let L = null, res = null;
  for (let t = 0; t < T && !L; t += 0.004) {
    const c = { x: from.x + vel.x*t, y: from.y + vel.y*t, z: from.z + vel.z*t };
    if (hands.some(h => PHX.armContact(c, h, t))) {                    // met on the way: from here it is a ball hit by an arm
      L = { pos: c, vel };
      res = PHX.simulateShot(L, { ...opts, hands: hands.map(h => ({ r: h.r, at: u => h.at(u + t) })) });
    }
  }
  if (!L) { L = { pos: top, vel: { x: 0, y: 0, z: -12 } }; res = PHX.simulateShot(L, { ...opts, hands: hands.map(h => ({ r: h.r, at: u => h.at(u + T) })) }); }
  const arm = res.touchBy === null ? null : hs[res.touchBy];
  return { L, res, toucher: arm ? (defenders()[arm.i] === D ? "D" : "R") : null };
}

// The button pressed, with the ball: leave the floor. What comes of it is up to where the ball is and when it is let go.
function takeOff() {
  if (shot.state !== "idle" || shot.cooldown > 0 || !ballFree() || P.up >= 0 || P.jumpT >= 0 || P.land > 0) return;
  if (g.ball) g.ball = null;
  const fromSteps = hold.state === "steps" ? hold.euro : 0;
  const cx = shotContext(), f = frame(P), v0 = Math.hypot(P.vx, P.vy);
  Object.assign(shot, { state: "shooting", kind: cx.kind, note: cx.note, t: 0, gatherSpeed: v0, vPerpG: P.vx*f.r.x + P.vy*f.r.y,
    gx: P.x, gy: P.y, finish: cx.kind === "layup", quick: cx.kind === "floater",
    line: lineFor(cx.kind === "floater", P.vx*C.KEEP, P.vy*C.KEEP, f, nearOf(cx.kind === "layup", f.dist)),
    avx: P.vx*C.KEEP, avy: P.vy*C.KEEP, euro: fromSteps, bump: 0, pivoted: hold.state === "pivot",
    hook: !!cx.hook, faceA: drib.faceA, turned: 0, pullup: cx.kind === "jumper" && hold.state === "none" });                 // out of the post: facing away, still to turn to the rim
  if (!g.carry) g.carry = carryTarget(C.FORM_R);                       // off the dribble or a pivot the hand is where the cursor is
  hold.state = "none";   // going up ends the gather
  Object.assign(P, { up: 0, v0x: P.vx, v0y: P.vy, lift: liftAt(v0) });
  D.jumpAt = null; R.jumpAt = null;
  if (cx.kind === "layup") {
    // the AI's shot blockers leave their feet a set time into a finish; the shooter can go early or hang to beat them
    for (const d of defenders()) { if ((g.duo && d === D) || isHuman(d)) continue; d.jumpAt = params.react*0.5 + 130; }
  }
}
// The body through a jump with the ball: the legs load, the feet leave, and it comes down where its momentum takes it.
// The ball may be gone by then. If it isn't, that is travelling.
function jumpMove(dt) {
  if (P.up*1000 < C.LOAD) {
    const v1 = airVelocity(P.v0x, P.v0y, shot.pullup), k = clamp((P.up + dt)*1000/C.LOAD, 0, 1);
    P.vx = P.v0x + (v1.x - P.v0x)*k; P.vy = P.v0y + (v1.y - P.v0y)*k;
    if (shot.state === "shooting") { shot.avx = v1.x; shot.avy = v1.y; }
  }
  P.up += dt;
  P.h = jumpCurve(P.up*1000)*P.lift;
  if (shot.state === "shooting" && shot.faceA !== null && shot.faceA !== undefined) {
    // out of the post: turning in the air to the rim, or for a hook side-on to it, whichever side is nearer
    const f = frame(P), rimA = Math.atan2(f.u.y, f.u.x), wrap = a => Math.atan2(Math.sin(a), Math.cos(a));
    const target = !shot.hook ? rimA : Math.abs(wrap(rimA + Math.PI/2 - shot.faceA)) < Math.abs(wrap(rimA - Math.PI/2 - shot.faceA)) ? rimA + Math.PI/2 : rimA - Math.PI/2;
    const turn = clamp(wrap(target - shot.faceA), -C.TURN*dt, C.TURN*dt);
    shot.faceA += turn; shot.turned += Math.abs(turn);
  }
  if (shot.state === "shooting") {
    // the line is placed while the legs load, as the lean settles what is carried, and does not move once the feet leave
    if (P.up*1000 < C.LOAD) { const f = frame(P); shot.line = lineFor(shot.quick, shot.avx, shot.avy, f, nearOf(shot.finish, f.dist)); }
    shot.t = P.up*1000;
  }
  if (P.up*1000 >= landMs()) {
    Object.assign(P, { up: -1, h: 0, land: C.AIR_LAND });
    if (shot.state === "shooting") travel();
  }
}
function travel() {
  const fl = g.flow;
  shot.state = "idle"; shot.cooldown = 0.5; g.meterFlash = null;
  drib.lastMove = "Travelling: came down with the ball";
  g.fx.push({ kind: "text", text: "Travelling", t: 0, x: P.x, y: P.y });
  if (fl.on && fl.phase === "ft") { recordFreeThrow(false); g.statsSeq++; shotDecided(false, false); return; }
  stats.to++; g.statsSeq++; refCall("Travelling", "came down still holding the ball", P.side);
  if (fl.on) whistle("Travelling", "change");
}

// ---------- Release ----------
// The button let go in the air: the ball leaves the hand, from where the hand is, now.
// Everything about the ball let go now: what went into it (o), the shot (s), and whether it was a foul.
function releaseShot() {
  const fl = g.flow, ft = fl.on && fl.phase === "ft", f = frame(P), ball = airBall();
  const o = { ball, av: { x: P.vx, y: P.vy }, v0: shot.gatherSpeed, vp0: shot.vPerpG, finish: shot.finish, quick: shot.quick, line: shot.line, euro: shot.euro, bump: shot.bump,
              hook: shot.hook, square: squareNow(), turned: shot.turned || 0 };
  const s = shotAt(shot.t, o);
  const fw = ft ? null : foulWhy(s.hs);
  return { ft, f, ball, o, s, foul: fw ? fw.name : null, foulWhy: fw };
}
function letGo() {
  if (releaseHook) releaseHook(g);
  g.flow.lane = 0;                                                   // a shot let go: the lane count starts again                                   // a tool watching releases (the page's shot log) sees the game as it is let go
  const fl = g.flow, r0 = releaseShot(), { ft, f, ball, o, foul } = r0;
  if (r0.foulWhy) refCall(r0.foulWhy.name, r0.foulWhy.why, r0.foulWhy.by);
  const common = { dist: f.dist, ball, upMs: shot.t, speed: shot.gatherSpeed, carried: Math.hypot(P.x - shot.gx, P.y - shot.gy), bump: shot.bump };
  let s = r0.s, res;
  if (canDunk(ball)) {
    res = dunkShot(ball, s.hs);
    const r = res.res, over = defenders().some(d => Math.hypot(d.x - HOOP.x, d.y - HOOP.y) < 3.5);
    const out = r.blocked ? { make: false, big: "Blocked", sub: "Met at the rim", touched: true }
              : r.made ? { make: true, big: "Dunk", sub: over ? "Posterized" : "Throwdown" }
              : { make: false, big: "Miss", sub: r.tipped ? "Tipped" : r.label, touched: r.tipped };
    fouledOut(out, foul, 2);
    record(out.make, 2, false, true);
    fl.value = 2;
    g.last = { ...common, kind: "dunk", name: "Dunk", out, foul, near: 1, hangMs: 0, block: r.blocked ? 1 : 0, chance: r.made ? 1 : 0 };   // nothing was rolled: it went or it didn't
  } else {
    if (foul) s = shotAt(shot.t, { ...o, foul });                      // contact costs a finish a little more
    const kind = s.near >= 0.5 ? "layup" : s.quick ? "floater" : "jumper";
    const three = isThree({ x: shot.gx, y: shot.gy });                 // zone is where you took off, not where you landed
    const odds = oddsLater(s.inp, s.sc, s.hs);                         // blocks are real collisions, so they're in here
    res = physShot(s.inp, s.sc, s.hs);
    const out = fouledOut(physOut(res, kind === "layup"), foul, three ? 3 : 2);
    if (kind === "floater" && out.sub === "Swish") out.sub = "Dropped in soft";
    if (ft) recordFreeThrow(out.make); else record(out.make, three ? 3 : 2, three, kind === "layup", kind === "floater");
    fl.value = three ? 3 : 2;
    g.last = { ...common, kind, name: nameOf(s, false, shot.t), out, foul, odds, three, e: s.e, eEff: s.eEff, q: s.q, quick: s.quick, near: s.near,
               aim: s.aim, con: s.con, sig: s.sig, assistK: s.assistK, fade: s.far > 0.5 && !s.quick && fadeOf(P.vx, P.vy, f),
               air: s.air, airIn: airScatter(s.air), hangMs: s.hangMs, line: s.line, shift: s.line - (s.quick ? C.FL_IDEAL : idealMs()), top: idealMs(),
               rimMode: params.rimOn ? R.mode : "off" };
  }
  fl.fouled = !!foul;
  g.meterFlash = { t: 0.8, at: shot.t, line: s.line, near: s.near, quick: s.quick, e: s.e };
  if (res) startPathBall(res); else launchBall(f, 0.4, 3);
  shot.state = "flight";
  g.lastSeq++; g.statsSeq++;
}

// ---------- The shot log ----------
// A tool can watch releases: the page keeps each as the game was the moment it was let go, to save and work out
// again under other settings (tools/whatif.js). Not part of any game: a game is plain data.
let releaseHook = null;
function setReleaseHook(fn) { releaseHook = fn; }
// A game copied as a ball is let go, worked out again under whatever settings are in force now: the shot as letGo
// builds it, and how often it goes in over n simulated shots. The draws are its own and the same for the same seed, so
// two sets of settings are compared on the same luck, shot for shot. Changes nothing in the game.
function releaseOdds(n = 400, seed = 1) {
  viewing = true;
  try {
    const { f, ball, o, foul } = releaseShot();
    if (canDunk(ball)) return { kind: "dunk", make: 1, dist: f.dist };
    const s = foul ? shotAt(shot.t, { ...o, foul }) : releaseShot().s;
    let a = seed | 0;
    const rand = () => { a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0)/4294967296; };
    const z = () => Math.sqrt(-2*Math.log(rand() || 1e-12))*Math.cos(2*Math.PI*rand());
    const r = physRates(s.inp, s.sc, n, Array.from({ length: n }, () => [z(), z()]));
    return { kind: s.near >= 0.5 ? (o.hook ? "hook" : "layup") : s.quick ? "floater" : "jumper", make: r.make, block: r.block, dist: f.dist,
             three: isThree({ x: shot.gx, y: shot.gy }), e: s.e, q: s.q, line: s.line, c: s.con.c, aim: s.aim.theta, sig: s.sig.lat, near: s.near, foul: !!foul };
  } finally { viewing = false; }
}

function recordFreeThrow(make) { stats.fta++; if (make) { stats.ftm++; stats.pts++; } }
function record(make, value, three, rim, floater = false) {
  stats.fga++; if (three) stats.a3++; if (rim) stats.ar++; if (floater) stats.af++;
  if (make) { stats.fgm++; stats.pts += value; if (three) stats.m3++; if (rim) stats.mr++; if (floater) stats.mf++; }
}
// Canned ball flight for a launch that can't reach its target: it comes up well short and goes out.
function launchBall(f, dur, hmax) {
  const sx = P.x, sy = P.y, sd = drib.side || 1;
  g.ball = { phase: "flight", t: 0, dur, sx, sy, tx: sx + f.r.x*sd*7 + f.u.x*1.5, ty: sy + f.r.y*sd*7 + f.u.y*1.5, hmax, make: false, blocked: true };
}

// ---------- Simulation ----------
// ---------- Dribbling: the cursor is the ball hand ----------
// Nothing is triggered. The ball follows the cursor, the body follows WASD, and the defender reacts to
// what they saw one reaction time ago. "Crossover" and "hesi" are names for what that produces.
// The on-ball defender's hand: where their cursor put it, or where the AI has it (see The defender's hand, below).
function defHand() {
  if (D.hx !== undefined) return { x: D.hx, y: D.hy };
  const tx = P.x - D.x, ty = P.y - D.y, tl = Math.hypot(tx, ty) || 1, reach = Math.min((0.85 + 0.75*D.hand)*D.reachK, Math.max(0.3, tl - C.HAND_OFF));
  return { x: D.x + tx/tl*reach, y: D.y + ty/tl*reach };
}
const tightness = () => drib.hold;   // 1 = ball pulled in tight; follows the cursor continuously

// ---------- The post stance ----------
// Space, held on the dribble, turns the handler's back to the defender (to the rim, with nobody within 8 ft), so the
// body is between them and the ball. The dribble goes low and stays on the far side, out to either hip as the cursor
// says, and the handler moves no faster than a back-down walk. Backing into the defender is pushing (see Bodies
// meeting). Letting go of Space turns them to face up; moving sideways as they let go, the turn goes that way and
// carries them past the defender's shoulder: a spin. The ball comes round with the body.
// The dribble is worked out in the body's frame: facing the rim, as always, except in and out of the stance.
function bodyFrame() {
  const f = frame(P);
  if (drib.faceA === null) return f;
  const u = { x: Math.cos(drib.faceA), y: Math.sin(drib.faceA) };
  return { dist: f.dist, u, r: { x: -u.y, y: u.x } };
}
const rot = (v, a) => ({ x: v.x*Math.cos(a) - v.y*Math.sin(a), y: v.x*Math.sin(a) + v.y*Math.cos(a) });
function postStance(dt) {
  if (!(ballFree() && hold.state === "none" && shot.state === "idle" && P.jumpT < 0)) { Object.assign(drib, { post: false, faceA: null, spin: 0 }); return; }
  const want = keys.post, f = frame(P), rimA = Math.atan2(f.u.y, f.u.x);
  if (want && !drib.post) drib.lastMove = "Post up";
  if (!want && drib.post) { const b = bodyFrame(), lat = P.vx*b.r.x + P.vy*b.r.y; drib.lastMove = Math.abs(lat) > 2 ? "Spin" : "Face up"; }
  drib.post = want;
  if (!want && drib.faceA === null) return;
  if (drib.faceA === null) drib.faceA = rimA;
  const near = params.defOn && Math.hypot(D.x - P.x, D.y - P.y) < 8;
  const target = !want ? rimA : near ? Math.atan2(P.y - D.y, P.x - D.x) : rimA + Math.PI;
  let da = Math.atan2(Math.sin(target - drib.faceA), Math.cos(target - drib.faceA));
  // A half turn could go either way: the way they are moving, or else the way that keeps the ball away from the
  // defender. The ball goes round with the body, so turning the other way would swing it past them: it goes over to the
  // other hand first, across the front, away from them. Once begun the turn goes on that way.
  const cur = bodyFrame(), lat = P.vx*cur.r.x + P.vy*cur.r.y;
  if (!drib.spin && Math.abs(da) > Math.PI - 0.6) {
    const safe = want ? drib.side : -drib.side;                        // into the stance they are in front; out of it, behind
    drib.spin = Math.abs(lat) > 1 ? Math.sign(lat) : safe;
    if (drib.spin !== safe) {
      const mirror = v => { const k = 2*(v.x*cur.u.x + v.y*cur.u.y); return { x: k*cur.u.x - v.x, y: k*cur.u.y - v.y }; };
      drib.from = mirror(drib.from); drib.to = mirror(drib.to); drib.side = -drib.side; drib.crossing = false;
    }
  }
  if (drib.spin && Math.sign(da) !== drib.spin) da += drib.spin*2*Math.PI;
  if (Math.abs(da) < 0.6) drib.spin = 0;
  const turn = clamp(da, -C.TURN*dt, C.TURN*dt);
  drib.faceA += turn;
  drib.from = rot(drib.from, turn); drib.to = rot(drib.to, turn);     // the ball comes round with the body
  if (!want && Math.abs(da - turn) < 1e-6) Object.assign(drib, { faceA: null, spin: 0 });   // facing up again: the rim's frame
}
// What a defender reads as a pull-up: a shooter in range, slowing down, ball held up and tight.
function pullUpThreat() {
  const f = frame(P), sp = Math.hypot(P.vx, P.vy);
  const respect = C.PULLUP_RESPECT;
  const range = f.dist <= 27 ? 1 : clamp(1 - (f.dist - 27)/5, 0, 1);
  const slow = 1 - clamp(sp/(C.DRIB_SPEED*P.speedK), 0, 1);
  return respect*range*slow*(0.35 + 0.65*tightness());
}
function updateDribble(dt) {
  const cd = Math.hypot(mouse.x - P.x, mouse.y - P.y);
  drib.hold += ((1 - clamp((cd - 2)/8, 0, 1)) - drib.hold)*Math.min(1, dt/0.1);   // the hand reacts now, not at the next bounce
  const sf = clamp(Math.hypot(P.vx, P.vy)/(C.DRIB_SPEED*P.speedK), 0, 1), tight = tightness();
  // slow and tight: the ball hangs at the top; in the post, low and quick. A taller body bounces it higher, and slower
  drib.period = (drib.post ? 330 : 430 - 110*sf + 190*tight*(1 - sf))*P.rhythmK;
  drib.top = (drib.post ? C.POST_TOP : 3 + 1.2*tight*(1 - sf))*P.bounceK;
  drib.phase += dt*1000/drib.period;
  if (drib.phase >= 1) { drib.phase -= 1; newBounce(); }
}
function newBounce() {
  const f = bodyFrame();
  const cdx = mouse.x - P.x, cdy = mouse.y - P.y, cd = Math.hypot(cdx, cdy);
  const latC = cdx*f.r.x + cdy*f.r.y, oldSide = drib.side;
  if (Math.abs(latC) > 0.6 && !drib.spin) drib.side = Math.sign(latC);         // deadzone: jitter can't cross you; nor can a turn
  // toward the cursor, but never straight ahead into the defender: at least 30 degrees to the ball side
  let ang = cd > 0.3 ? Math.atan2(latC, cdx*f.u.x + cdy*f.u.y) : drib.side*Math.PI/2;
  ang = drib.side > 0 ? clamp(ang, Math.PI/6, Math.PI - 0.2) : clamp(ang, -(Math.PI - 0.2), -Math.PI/6);
  let len = (C.REACH_MIN + (C.REACH_MAX - C.REACH_MIN)*clamp((cd - 2)/8, 0, 1))*P.len;
  if (drib.post) {                                                     // back to them: from the hip forward, never behind toward them
    ang = drib.side > 0 ? clamp(ang, 0.3, Math.PI/2 + 0.15) : clamp(ang, -(Math.PI/2 + 0.15), -0.3);
    len = Math.min(len, C.POST_REACH);
  }
  const fw = Math.cos(ang)*len, lt = Math.sin(ang)*len;
  drib.from = drib.to;
  drib.to = { x: f.u.x*fw + f.r.x*lt, y: f.u.y*fw + f.r.y*lt };
  { const o = shoulder(f, drib.side), t = reachFrom(o, P.x + drib.to.x, P.y + drib.to.y, P.arm); drib.to = { x: t.x - P.x, y: t.y - P.y }; }
  drib.len = len;
  drib.crossing = drib.side !== oldSide;
  if (drib.crossing) drib.lastMove = "Crossover";
}
// ---------- Hands ----------
// Two hands, each reaching from its own shoulder. The ball hand carries the dribble; on a crossover the ball
// travels between them; the free hand guards the ball against the defender's reach (an arm bar).
const shoulder = (f, s) => ({ x: P.x + f.r.x*C.SHOULDER*s, y: P.y + f.r.y*C.SHOULDER*s });
function reachFrom(o, tx, ty, maxR) {
  let dx = tx - o.x, dy = ty - o.y; const d = Math.hypot(dx, dy);
  if (d > maxR) { dx *= maxR/d; dy *= maxR/d; }
  return { x: o.x + dx, y: o.y + dy };
}
function handPositions() {
  const f = bodyFrame(), s = drib.side;
  if (hold.state !== "none") {                                    // held ball: both hands on it
    const b = heldBallPos();
    return { L: reachFrom(shoulder(f, -1), b.x - f.r.x*0.3, b.y - f.r.y*0.3, P.arm), R: reachFrom(shoulder(f, 1), b.x + f.r.x*0.3, b.y + f.r.y*0.3, P.arm), guard: false };
  }
  const b = dribbleBallPos();
  let ballHand, offHand, guard = false;
  if (drib.crossing && drib.phase < 0.5) {
    // mid-crossover: the receiving hand reaches for the landing spot, the other follows through; nobody guards
    ballHand = reachFrom(shoulder(f, s), P.x + drib.to.x, P.y + drib.to.y, P.arm);
    offHand = reachFrom(shoulder(f, -s), b.x, b.y, P.arm);
  } else {
    ballHand = reachFrom(shoulder(f, s), b.x, b.y, P.arm);
    const o = shoulder(f, -s);
    if (params.defOn && Math.hypot(D.x - P.x, D.y - P.y) < 6) {   // off arm up between the defender's reach and the ball
      const h = defHand(), mx = (h.x + b.x)/2, my = (h.y + b.y)/2;
      offHand = reachFrom(o, mx, my, 1.4*P.len); guard = true;
    } else offHand = { x: o.x + f.u.x*0.6, y: o.y + f.u.y*0.6 };
  }
  return s > 0 ? { R: ballHand, L: offHand, guard } : { L: ballHand, R: offHand, guard };
}
// Does the off arm sit between the defender's hand and the ball? Then a reach mostly hits arm.
function armBarFactor(bx, by) {
  if (hold.state !== "none" || (drib.crossing && drib.phase < 0.5)) return 1;
  const hp = handPositions(); if (!hp.guard) return 1;
  const off = drib.side > 0 ? hp.L : hp.R, h = defHand();
  const sx = bx - h.x, sy = by - h.y, sl = sx*sx + sy*sy || 1;
  const t = clamp(((off.x - h.x)*sx + (off.y - h.y)*sy)/sl, 0, 1);
  const d = Math.hypot(h.x + sx*t - off.x, h.y + sy*t - off.y);
  return d < 0.6 ? 0.4 : 1;
}
function turnover(text, why = "") {
  stats.to++; refCall(text, why, D.side);
  const dx = P.x - D.x, dy = P.y - D.y, dl = Math.hypot(dx, dy) || 1;
  g.ball = { phase: "bounce", t: 0, bx: P.x + drib.to.x, by: P.y + drib.to.y,
           vx: -dx/dl*9, vy: -dy/dl*9 };                                // it goes the way of whoever took it
  g.fx.push({ kind: "text", text: "Stolen", t: 0, x: P.x, y: P.y });
  drib.lastMove = text; shot.cooldown = 1.0; hold.state = "none";
  g.statsSeq++;
  if (g.flow.on) whistle("Stolen", "change");
}
function dribbleBallPos() {
  const ph = drib.phase, top = drib.top, f = bodyFrame();
  const mix = (a, b, t) => ({ x: a.x + (b.x - a.x)*t, y: a.y + (b.y - a.y)*t });
  let o, h;
  if (ph < 0.5) {
    const t = ph/0.5;
    o = mix({ x: drib.from.x*0.75, y: drib.from.y*0.75 }, drib.to, t);
    if (drib.crossing) { const b = Math.sin(Math.PI*t)*0.5; o.x += f.u.x*b; o.y += f.u.y*b; }   // crosses in front of the body
    h = top*(1 - t);
  } else {
    const t = (ph - 0.5)/0.5;
    o = mix(drib.to, { x: drib.to.x*0.75, y: drib.to.y*0.75 }, t); h = top*t;
  }
  return { x: P.x + o.x, y: P.y + o.y, h };
}
// ---------- Gather: a state change, not a move ----------
// Shift changes what the ball is: dribbled to held, and, while the dribble has not been used yet, held to dribbled.
function gather() {
  if (shot.state === "idle" && ballFree() && (hold.state === "pivot" || hold.state === "steps") && hold.live) return startDribble();   // a catch on the move, too
  if (shot.state !== "idle" || !ballFree() || hold.state !== "none" || shot.cooldown > 0) return;
  const sp = Math.hypot(P.vx, P.vy);
  if (drib.post) return dropStep();
  if (sp < C.GATHER_SPEED) { enterPivot(); drib.lastMove = "Gathered: dead dribble"; return; }
  // the ball-side foot steps first, then the other
  Object.assign(hold, { state: "steps", step: 0, t: 0, speed: sp, dir: { x: P.vx/sp, y: P.vy/sp }, euro: 0, jumpStop: false,
                        landedT: 0, firstFoot: drib.side, prints: [], drop: false });
  const b = dribbleBallPos(); startCarry(b.x, b.y);
  drib.lastMove = "Gathered on the move";
  beginStep();
}
function beginStep() { hold.step++; hold.t = 0; hold.from = { x: P.x, y: P.y }; aimStep(); }
// The landing spot follows WASD for the whole step: you steer the foot until it plants.
// Shift in the post stance: a drop step. Two gather steps from a standstill, each a big one: the first swings round the
// defender's hip toward the rim, on the ball's side unless WASD says otherwise, and the second goes on to the rim (or
// where WASD steers it). Going up out of them is a finish, as out of any gather steps.
function dropStep() {
  const f = frame(P), b = bodyFrame(), side = drib.side;
  const ball = { x: b.r.x*side, y: b.r.y*side }, c = Math.cos(C.DROP_AROUND + 0.1), s = Math.sin(C.DROP_AROUND + 0.1);
  const dir = { x: f.u.x*c + ball.x*s, y: f.u.y*c + ball.y*s };
  Object.assign(hold, { state: "steps", step: 0, t: 0, speed: C.DROP_LEN/0.2, dir, euro: 0, jumpStop: false,
                        landedT: 0, firstFoot: side, prints: [], drop: true });
  const bp = dribbleBallPos(); startCarry(bp.x, bp.y);
  drib.lastMove = "Drop step";
  beginStep();
}
// Where a drop step's first step goes: where WASD says, unless that is into the defender, when it goes round them on
// that side (on the ball's, if straight at them).
function dropAround(d) {
  if (!params.defOn) return d;
  const tx = D.x - P.x, ty = D.y - P.y, tl = Math.hypot(tx, ty) || 1, t = { x: tx/tl, y: ty/tl };
  const off = Math.atan2(t.x*d.y - t.y*d.x, t.x*d.x + t.y*d.y);           // signed angle from the line to them
  if (Math.abs(off) >= C.DROP_AROUND) return d;
  const sgn = Math.abs(off) > 0.25 ? Math.sign(off) : Math.sign(t.x*hold.dir.y - t.y*hold.dir.x) || 1, a = (C.DROP_AROUND + 0.1)*sgn;
  return { x: t.x*Math.cos(a) - t.y*Math.sin(a), y: t.x*Math.sin(a) + t.y*Math.cos(a) };
}
function aimStep() {
  let d = inputDir();
  hold.stopping = hold.step === 2 && !d && !hold.drop;                 // nothing held on the second step: two-foot stop
  if (hold.drop && hold.step === 2 && !d) { const f = frame(P); d = f.u; }   // a drop step goes on to the rim
  let dir = d || hold.dir;
  if (hold.drop && hold.step === 1) dir = dropAround(dir);
  const len = hold.stopping ? 0.8 : clamp(hold.speed*0.2, 1.2, 3.0);
  hold.stepDir = dir;
  hold.to = { x: hold.from.x + dir.x*len, y: hold.from.y + dir.y*len };
}
const stepFoot = k => (k === 1 ? 1 : -1)*hold.firstFoot;              // +1 right foot, -1 left foot
const footSpot = (at, dir, foot) => ({ x: at.x - dir.y*0.6*foot, y: at.y + dir.x*0.6*foot });   // feet sit either side of the line of travel
function stepMove(dt) {
  if (hold.t < C.STEP_T) {
    hold.t += dt;
    aimStep();
    const rem = Math.max(0.02, C.STEP_T - hold.t);
    P.vx = (hold.to.x - P.x)/rem; P.vy = (hold.to.y - P.y)/rem;
    if (hold.step === 2 && !hold.drop) {                               // sideways off the first step's line, so far = euro
      hold.euro = Math.abs((P.x - hold.from.x)*(-hold.dir.y) + (P.y - hold.from.y)*hold.dir.x);
    }
    if (hold.t >= C.STEP_T) plantStep();
    return;
  }
  hold.landedT += dt;                                                  // planted on the second step: go up now or stop
  P.vx *= Math.exp(-dt/0.08); P.vy *= Math.exp(-dt/0.08);
  if (hold.landedT > 0.3) { enterPivot(); drib.lastMove = hold.live ? "Stopped on the second step" : "Stopped on the second step: dead dribble"; }
}
function plantStep() {
  if (hold.step === 2 && hold.stopping) {
    hold.prints.push(footSpot(hold.to, hold.dir, stepFoot(2)));
    enterPivot(); drib.lastMove = hold.live ? "Jump stop" : "Jump stop: dead dribble"; return;
  }
  hold.prints.push(footSpot(hold.to, hold.stepDir, stepFoot(hold.step)));
  if (hold.step === 1) {
    const dx = hold.to.x - hold.from.x, dy = hold.to.y - hold.from.y, dl = Math.hypot(dx, dy) || 1;
    hold.dir = { x: dx/dl, y: dy/dl };                                 // the first step is the reference line
    beginStep();
  } else if (hold.euro > 0.8) drib.lastMove = `Euro step: ${hold.euro.toFixed(1)} ft sideways`;
  else if (hold.drop) drib.lastMove = "Drop step";
}
// The button let go while the legs are still loading: the jump is called off. The ball went up and the feet stay
// down, so it was a pump fake. From a dribble or gather steps that picks the ball up; from a pivot the pivot foot
// is still the one it was, and the body is back where it went up from.
function pumpFake() {
  if (shot.state !== "shooting" || P.up*1000 >= C.LOAD) return;
  shot.state = "idle"; P.up = -1; P.h = 0;
  D.jumpAt = null; R.jumpAt = null;
  if (shot.pivoted) { hold.state = "pivot"; P.x = shot.gx; P.y = shot.gy; P.vx = 0; P.vy = 0; }
  else enterPivot();                                                   // rising into a shot picks up the dribble
  hold.fakeT = 0.3; shot.cooldown = 0.15;
  drib.lastMove = "Pump fake";
  g.fx.push({ kind: "text", text: "Pump fake", t: 0, x: P.x, y: P.y });
}
// The triple threat: the ball in both hands with the dribble still to come. Everything a dead dribble allows (shoot,
// fake, pivot, jab with the free foot), plus putting it on the floor. A possession starts here, and so does every
// catch: for now that means an offensive rebound.
function tripleThreat() {
  enterPivot();
  hold.live = true;
  drib.lastMove = "Triple threat";
}
// Out of the triple threat and onto the floor. From here it is a dribble like any other: the next gather kills it.
function startDribble() {
  Object.assign(hold, { state: "none", live: false, pivot: null, free: null, prints: [], fakeT: 0 });
  Object.assign(drib, { phase: 0, crossing: false });
  newBounce(); drib.crossing = false;                                  // the first bounce goes to the hand the cursor is on
  drib.lastMove = "Put it on the floor";
}
function enterPivot() {
  P.vx = 0; P.vy = 0;
  if (drib.faceA !== null) hold.face = bodyFrame().u;                  // out of the post: still facing where they were
  Object.assign(hold, { state: "pivot", center: { x: P.x, y: P.y }, pivot: null, free: null, freeSide: 0, ext: 0, stripT: 0 });
}
function pivotMove(dt) {
  P.vx = 0; P.vy = 0;
  const f = frame(P);
  const cdx = mouse.x - P.x, cdy = mouse.y - P.y, cd = Math.hypot(cdx, cdy);
  if (cd > 0.5) hold.face = { x: cdx/cd, y: cdy/cd };                // the body turns to follow the ball
  const face = hold.face, perp = { x: -face.y, y: face.x };          // perp = the body's right
  const d = inputDir();
  if (!hold.pivot) {
    if (!d) return;
    // the first foot to move is the free foot: the one on the ball's side
    hold.freeSide = (cdx*f.r.x + cdy*f.r.y) >= 0 ? 1 : -1;
    hold.pivot = { x: hold.center.x - perp.x*0.7*hold.freeSide, y: hold.center.y - perp.y*0.7*hold.freeSide };
    hold.free = { x: hold.center.x + perp.x*0.7*hold.freeSide, y: hold.center.y + perp.y*0.7*hold.freeSide };
    drib.lastMove = `Pivot set: ${hold.freeSide > 0 ? "left" : "right"} foot`;
  }
  // free foot reaches in the WASD direction, otherwise returns to stance beside the pivot (which turns with the body)
  const base = { x: hold.pivot.x + perp.x*1.4*hold.freeSide, y: hold.pivot.y + perp.y*1.4*hold.freeSide };
  const tgt = d ? { x: hold.pivot.x + d.x*2.6, y: hold.pivot.y + d.y*2.6 } : base;
  const mx = tgt.x - hold.free.x, my = tgt.y - hold.free.y, ml = Math.hypot(mx, my), stepL = 14*dt;
  if (ml <= stepL) { hold.free.x = tgt.x; hold.free.y = tgt.y; } else { hold.free.x += mx/ml*stepL; hold.free.y += my/ml*stepL; }
  hold.ext = Math.hypot(hold.free.x - base.x, hold.free.y - base.y);
  P.x = (hold.pivot.x + hold.free.x)/2; P.y = (hold.pivot.y + hold.free.y)/2;
}
function heldBallPos() {
  if (hold.state === "steps" && g.carry) return { x: P.x + g.carry.x, y: P.y + g.carry.y, h: C.HOLD_Z };
  return { x: P.x + hold.face.x*0.9, y: P.y + hold.face.y*0.9, h: 3.2 + 6*Math.max(0, hold.fakeT) };
}

// The defender's eyes: a short history of what the ball handler was doing.
function recordSeen() {
  seen.push({ t: g.simT, x: P.x, y: P.y, vx: P.vx, vy: P.vy, side: drib.side, dead: hold.state !== "none" && !hold.live, live: hold.state === "pivot" && hold.live,
              rising: shot.state === "shooting" || hold.fakeT > 0, gone: shot.state === "flight", post: drib.post, ...seenBall(),
              upMs: shot.state === "shooting" && !shot.finish ? shot.t : -1, lineMs: shot.state === "shooting" ? shot.line : 0,   // how far into a jump shot, and its release
              threat: shot.state === "idle" && ballFree() ? pullUpThreat() : 0 });
  while (seen.length > 2 && seen[1].t < g.simT - 0.7) seen.shift();
}
// Where the ball is, and whether a hand could get to it: in the handler's hands, past the first second of a
// possession, and not behind their off arm.
function seenBall() {
  if (shot.state !== "idle" || !ballFree() || !graceOver()) return { bx: P.x, by: P.y, open: false, kind: "none" };
  const b = hold.state === "none" ? dribbleBallPos() : heldBallPos();
  // a ball up over the head in a fake is out of a hand's way. On gather steps it is wherever it is held: the hand
  // that goes for it has to get round the body, which the reach itself checks
  return { bx: b.x, by: b.y, open: !(hold.fakeT > 0) && armBarFactor(b.x, b.y) === 1,
           kind: hold.state !== "none" ? "held" : drib.crossing && drib.phase < 0.5 ? "cross" : "drib" };
}
function perceived(lag) {
  for (let i = seen.length - 1; i >= 0; i--) if (seen[i].t <= g.simT - lag) return seen[i];
  return seen[0];
}
// reaction lag: quicker defenders read sooner, better handlers are harder to read
const defLag = () => clamp(params.readMs/1000, 0.12, 0.4);

// ---------- Facing ----------
// A defender faces one way (fa, radians), and turns at FACE_TURN rad/s, not in the air. The way it faces decides how
// fast it can go (forward and sliding at full speed, backpedalling slower), where its hand can reach (in front), and
// how solid it is when set (square to whoever it meets). A person faces their cursor, or the ball while holding Shift;
// boxing out, away from who they are boxing. The AI watches the handler or the ball, and turns and runs when it has to.
const angDiff = (a, b) => Math.atan2(Math.sin(a - b), Math.cos(a - b));
const angTo = (b, x, y) => Math.atan2(y - b.y, x - b.x);
function faceTick(b, want, dt) {
  if (want === null || want === undefined || Number.isNaN(want)) return;
  if (b.fa === null) { b.fa = want; return; }                          // a fresh start: already facing it
  if (b.jumpT >= 0) return;                                            // no turning in the air
  const st = C.FACE_TURN*dt;
  b.fa = angDiff(b.fa + clamp(angDiff(want, b.fa), -st, st), 0);
}
// how much of its top speed a body has going (vx, vy), for the way it faces
function facingK(b, vx, vy) {
  if (b.fa === null || (Math.abs(vx) < 1e-9 && Math.abs(vy) < 1e-9)) return 1;
  const th = Math.abs(angDiff(Math.atan2(vy, vx), b.fa));
  return th <= C.FREE_A ? 1 : 1 - (1 - C.BACK_K)*(th - C.FREE_A)/(Math.PI - C.FREE_A);
}
// how square a body is to a meeting along (nx, ny): 1 with its chest or back to it, SIDE_K side-on
// (within SQUARE_A of chest-on or back-on is square)
function squareTo(b, nx, ny) {
  if (b.fa === null) return 1;
  const fromSide = Math.abs(Math.abs(angDiff(b.fa, Math.atan2(ny, nx))) - Math.PI/2);   // 0 side-on .. π/2 square
  return fromSide >= Math.PI/2 - C.SQUARE_A ? 1 : C.SIDE_K + (1 - C.SIDE_K)*fromSide/(Math.PI/2 - C.SQUARE_A);
}
// where the ball is: in the handler's hands, or in the air
const ballSpot = () => g.ball && g.ball.path ? pathAt(g.ball, g.ball.t) : P;
// The AI's facing: what it watches, with its hips opened just enough that where it is going stays inside FREE_A, so it
// slides at full speed rather than backpedalling; and once where it is going is RUN_TURN ft away and well behind what
// it watches, it turns and runs. boxing: its back to that body instead.
function aiFace(d, tx, ty, watch, dt, boxing = null) {
  if (boxing) return faceTick(d, angTo(boxing, d.x, d.y), dt);
  const look = angTo(d, watch.x, watch.y), go = angTo(d, tx, ty), far = Math.hypot(tx - d.x, ty - d.y), off = angDiff(go, look);
  if (far > C.RUN_TURN && Math.abs(off) > 2.0) return faceTick(d, go, dt);
  const open = C.FREE_A - 0.05;
  faceTick(d, far > 0.3 && Math.abs(off) > open ? go - Math.sign(off)*open : look, dt);
}

function stepToward(def, tx, ty, maxS, acc, dt) {
  const dx = tx - def.x, dy = ty - def.y, dd = Math.hypot(dx, dy);
  const want = Math.min(maxS*def.speedK*facingK(def, dx, dy)*(def.offT > 0 ? C.OFF_K : 1), dd*4);   // maxS and acc are for the anchor (the rim protector's, for a big): the body scales them; backpedalling is slower
  const wx = dd ? dx/dd*want : 0, wy = dd ? dy/dd*want : 0;
  def.wx = wx; def.wy = wy;                                           // where it wants to go, for contact
  const ex = wx - def.vx, ey = wy - def.vy, el = Math.hypot(ex, ey), st = acc*def.accK*dt;
  if (el <= st || el < 1e-9) { def.vx = wx; def.vy = wy; } else { def.vx += ex/el*st; def.vy += ey/el*st; }
}
function moveDef(def, dt) {
  if (def.jumpT >= 0) { def.vx *= Math.exp(-dt*3); def.vy *= Math.exp(-dt*3); }
  def.x = clamp(def.x + def.vx*dt, FLOOR.x0, FLOOR.x1); def.y = clamp(def.y + def.vy*dt, FLOOR.y0, FLOOR.y1);
}

// ---------- Bodies meeting ----------
// One model wherever two bodies meet: on a drive, on the glass, a shooter flying into someone, two defenders under
// the ball. Nothing about it depends on who has the ball. Along the line between them:
//   impact    coming together, they share their momentum, as a collision that doesn't bounce. A set body (on its feet
//             and nearly still) is planted and counts as up to BRACE times its mass, so a runner is stopped at its
//             back while it barely moves; one still on the move is knocked off its line. In the air nobody is set.
//   pushing   pressed together they move as one, and each pushes toward where it wants to be (its controller's
//             wish: wx, wy) with its legs: LEG, or HOLD times that for a body that wants to stay where it is, because
//             holding ground is easier than taking it. In the air, no legs. Two of a size leaning on each other go
//             nowhere; it takes more mass or strength to move someone who is holding. Wanting to be elsewhere (an AI
//             defender keeping its cushion) is a body's own business: it lets itself be moved.
//   overlap   each is put where its new velocity would have taken it this tick, and anything left over is given
//             back in proportion to the other's planted mass.
// What a meeting means for the rules is read from the collision itself: a shooter meeting a set defender outside the
// restricted area is a charge, and anyone else costs the shot by how hard they were hit; on the glass, coming down
// on someone's back is over the back.
const massOf = b => b.m || C.MASS;
const bodyR = b => (b.r || (b.rim ? C.BODY.R : C.BODY.P))*(b.wide ? C.WIDE : 1);   // a screen or a box-out is a wider stance
const airborne = b => b === P ? (P.up >= 0 && P.up*1000 >= C.LOAD) || P.jumpT >= 0 : b.jumpT >= 0;
const plantedness = (b, v) => airborne(b) || b.offT > 0 ? 0 : clamp(1 - Math.hypot(v.x, v.y)/C.BRACE_V, 0, 1);   // off balance after a swipe: no brace
// v0: each body's velocity as the tick began
function contacts(dt, v0) {
  const bodies = [P, ...(params.mateOn ? [T] : []), ...defenders()];
  for (let i = 0; i < bodies.length; i++) for (let j = i + 1; j < bodies.length; j++) meet(bodies[i], bodies[j], dt, v0);
  for (const b of bodies) { b.x = clamp(b.x, FLOOR.x0, FLOOR.x1); b.y = clamp(b.y, FLOOR.y0, FLOOR.y1); }
  const hx = P.x - HOOP.x, hy = P.y - HOOP.y, hd = Math.hypot(hx, hy);
  if (hd < C.KEEP_OUT) { P.x = HOOP.x + hx/(hd || 1)*C.KEEP_OUT; P.y = HOOP.y + (hd ? hy/hd : 1)*C.KEEP_OUT; }
}
function meet(A, B, dt, v0) {
  const barred = D.bar && ((A === P && B === D) || (A === D && B === P));   // an arm bar holds them at its length
  const sep = barred ? Math.max(bodyR(A) + bodyR(B), D.barL) : bodyR(A) + bodyR(B), dx = B.x - A.x, dy = B.y - A.y, d = Math.hypot(dx, dy);
  if (d >= sep) return;
  const nx = d > 1e-9 ? dx/d : 1, ny = d > 1e-9 ? dy/d : 0;                // from A to B; everything below is along it
  const a0 = v0.get(A), b0 = v0.get(B), along = v => v.x*nx + v.y*ny;
  const u0A = along(a0), u0B = along(b0), wA = A.vx*nx + A.vy*ny, wB = B.vx*nx + B.vy*ny;   // as the tick began; as moved this tick
  const dA = A.wx === undefined ? wA : A.wx*nx + A.wy*ny, dB = B.wx === undefined ? wB : B.wx*nx + B.wy*ny;   // where each wants to go
  const pA = plantedness(A, a0), pB = plantedness(B, b0);
  const mA = massOf(A), mB = massOf(B), MA = mA*(1 + (C.BRACE - 1)*pA*squareTo(A, nx, ny)), MB = mB*(1 + (C.BRACE - 1)*pB*squareTo(B, nx, ny));   // set and square is solid; side-on, less
  // impact
  const closing = u0A > u0B;
  const u = closing ? (MA*u0A + MB*u0B)/(MA + MB) : (mA*u0A + mB*u0B)/(mA + mB);
  let uA = wA, uB = wB;
  if (closing || dA > dB) {
    // pressed together: one velocity. Each body pushes toward its wish as hard as its legs allow, until it is there.
    // Solved for the velocity at the end of the tick, so two pushes that cancel leave the pair where it is, and a push
    // that gets a body to its wish stops there.
    const leg = (b, wish) => airborne(b) ? 0 : C.LEG*(Math.abs(wish) < C.BRACE_V ? C.HOLD : 1);
    const fA = mA*leg(A, dA), fB = mB*leg(B, dB), push = (x, wish, f) => x < wish ? f : x > wish ? -f : 0;
    let lo = Math.min(u, dA, dB) - 1, hi = Math.max(u, dA, dB) + 1;
    for (let i = 0; i < 50; i++) { const mid = (lo + hi)/2; if (mid - u - (push(mid, dA, fA) + push(mid, dB, fB))*dt/(mA + mB) < 0) lo = mid; else hi = mid; }
    uA = uB = (lo + hi)/2;
  }
  A.vx += (uA - wA)*nx; A.vy += (uA - wA)*ny; B.vx += (uB - wB)*nx; B.vy += (uB - wB)*ny;
  A.x += (uA - wA)*dt*nx; A.y += (uA - wA)*dt*ny; B.x += (uB - wB)*dt*nx; B.y += (uB - wB)*dt*ny;
  const left = sep - Math.hypot(B.x - A.x, B.y - A.y);
  if (left > 0) { const k = MB/(MA + MB); A.x -= nx*left*k; A.y -= ny*left*k; B.x += nx*left*(1 - k); B.y += ny*left*(1 - k); }
  // for the rules: how fast each came at the other, and how much the handler was slowed
  const intoA = Math.max(0, u0A), intoB = Math.max(0, -u0B);
  if (A === P) called(B, intoA, intoB, Math.max(0, u0A - uA), closing);
  else if (B === P) called(A, intoB, intoA, Math.max(0, uB - u0B), closing);
}
// What a meeting between the handler and a defender means for the rules.
function called(def, pInto, dInto, hit, closing) {
  if (shot.state === "shooting") {
    // a shooter, going up or in the air: into a set defender outside the restricted area is a charge; anyone else, a bump
    if (closing && pInto > C.CHARGE_V) {
      const set = def.jumpT < 0 && Math.hypot(def.vx, def.vy) < C.CHARGE_SET && Math.hypot(def.x - HOOP.x, def.y - HOOP.y) > C.RESTRICTED;
      if (set && !(D.foulT > 0)) { stats.to++; foulCall("Charge", "change", `into a set defender at ${pInto.toFixed(1)} ft/s, ${Math.hypot(def.x - HOOP.x, def.y - HOOP.y).toFixed(1)} ft from the rim (outside the ${C.RESTRICTED} ft restricted area)`, P); return; }
    }
    if (hit > 0) shot.bump = Math.max(shot.bump || 0, hit);
  } else if (g.flow.loose || (shot.state === "flight" && P.up < 0)) {
    // on the glass: in the air and still coming, onto a player who had the spot
    if (def.jumpT >= 0 && dInto > C.OVER_V && pInto < C.SET_V) foulCall("Over the back", "keep", `in the air, into the back of a player who had the spot, at ${dInto.toFixed(1)} ft/s`, def);
    else if (P.jumpT >= 0 && pInto > C.OVER_V && dInto < C.SET_V) foulCall("Over the back", "change", `in the air, into the back of a player who had the spot, at ${pInto.toFixed(1)} ft/s`, P);
  }
}
function update(dt) {
  // The AI reacts to a miss a reaction time after it sees the ball come off the rim, the glass or a hand, and to an air
  // ball a reaction time after it is loose. From then on it goes where the ball will come down.
  const fl = g.flow, loose = fl.loose, b0 = g.ball, react = params.react/1000;
  const offIron = !!(fl.on && b0 && b0.phase === "path" && b0.hitT !== null && b0.t >= b0.hitT + react);
  const sawLoose = offIron || (loose && fl.looseT >= react);
  if (fl.on && (fl.phase === "dead" || fl.phase === "over")) { deadTick(dt); return; }
  const v0 = new Map([P, D, R, T].map(b => [b, { x: b.vx, y: b.vy }]));   // for contact: what each body adds this tick
  const still = fl.on && fl.phase === "ft";                           // free throws: the defenders stand and watch
  g.simT += dt; recordSeen();
  if (hold.fakeT > 0) hold.fakeT -= dt;
  if (g.call > 0) g.call -= dt;
  passTick(dt);
  const { x: ax, y: ay, m: am } = heldDir(keys);

  if (hold.state === "steps" || shot.state === "shooting") { if (g.carry) moveCarry(dt); } else g.carry = null;   // the ball hand
  postStance(dt);
  P.wx = undefined; P.wy = undefined;                                  // unless set below, what they want is what they are doing
  if (P.up >= 0) { jumpMove(dt);                                      // in a jump with the ball, or coming down from one: no steering
  } else if (hold.state === "steps") { stepMove(dt);
  } else if (hold.state === "pivot") { pivotMove(dt);
  } else {
    if (ballFree()) updateDribble(dt);
    if (P.jumpT >= 0) { P.vx *= Math.exp(-dt*3); P.vy *= Math.exp(-dt*3); }   // no steering in the air
    else {
      const passing = !!(g.ball && g.ball.phase === "pass");
      const sp0 = Math.hypot(P.vx, P.vy), top = (loose || passing ? C.PSPEED : drib.post ? C.POST_SPEED : C.DRIB_SPEED)*P.speedK;   // faster without the ball, chasing it down; a walk in the post
      const tx = ax*top*am, ty = ay*top*am, dx = tx - P.vx, dy = ty - P.vy, dl = Math.hypot(dx, dy);
      P.wx = tx; P.wy = ty;                                            // where they want to go, for contact
      // explosive from a stop, tapering near top speed; stopping and cutting are sharper than starting
      const speedingUp = (ax || ay) && top*am > sp0 + 0.01;
      const step = (speedingUp ? C.ACC0*(1 - 0.6*clamp(sp0/top, 0, 1)) : C.DECEL)*P.accK*dt;
      if (dl <= step || dl < 1e-9) { P.vx = tx; P.vy = ty; } else { P.vx += dx/dl*step; P.vy += dy/dl*step; }
    }
  }
  if (P.jumpT >= 0) {                                                  // a jump for a loose ball: half a second up and down, then a moment to recover
    P.jumpT += dt;
    if (P.jumpT >= 0.5) { P.jumpT = -1; P.h = 0; P.land = 0.45; } else P.h = Math.sin(Math.PI*P.jumpT/0.5);
  }
  if (P.land > 0) P.land -= dt;
  const cap = C.PSPEED*P.speedK;
  const sp = Math.hypot(P.vx, P.vy); if (sp > cap) { P.vx *= cap/sp; P.vy *= cap/sp; }
  P.x = clamp(P.x + P.vx*dt, FLOOR.x0, FLOOR.x1); P.y = clamp(P.y + P.vy*dt, FLOOR.y0, FLOOR.y1);
  { const hx = P.x - HOOP.x, hy = P.y - HOOP.y, hd = Math.hypot(hx, hy);
    if (hd < C.KEEP_OUT) { P.x = HOOP.x + hx/(hd || 1)*C.KEEP_OUT; P.y = HOOP.y + (hd ? hy/hd : 1)*C.KEEP_OUT; } }

  P.screen = false; P.wide = false; P.fa = null;                 // with the ball, Space is the post (see The post stance)
  if (!isHuman(T) || !params.mateOn || still) { T.screen = false; T.wide = false; T.screenT = 0; T.fa = null; }
  if (params.mateOn && !still) {                                       // the teammate, off the ball
    if (isHuman(T)) moveOff(T, g.offIn, dt); else mateAI(dt, sawLoose);
  }
  if (T.jumpT >= 0) offJump(T, dt);
  if (T.land > 0) T.land -= dt;
  // defenders: jumps on finishes
  const shooting = shot.state === "shooting", jumper = shot.kind === "jumper";
  const sawShot = !!(perceived(params.react/1000) || {}).rising;      // they react to the shooting motion they saw
  const reacted = sawShot || shot.state === "flight";
  // The AI goes up for a shot it sees only from where it could block it. Up close it has to respect the shot, so
  // that is also where a fake gets it in the air; from its cushion it keeps its feet, closes out and gets a hand up.
  // Seeing a shot from inside BITE_FAR it means to go up, once inside BITE_R, timed from what it saw so its hand tops
  // out as the ball is let go: it reads the release from the shooter's body, and gets the timing a little wrong, by
  // JUMP_SD ms or so (a plan is that error). A late read is a late jump. A fake, seen as it starts, looks like a
  // release coming soon, so it goes up at once.
  const seenNow = perceived(params.react/1000) || {};
  for (const d of defenders()) {
    const ai = !still && !isHuman(d), free = d.jumpT < 0 && d.land <= 0, dist = Math.hypot(d.x - P.x, d.y - P.y);
    if (!sawShot) d.plan = null;
    else if (!d.sawPrev && ai && seenNow.upMs < 0) {                   // a finish: up at once from close in, all out
      d.plan = null; d.effort = 1; d.aimOff = 0;
      if (free && dist < C.BITE_R) d.jumpT = 0;
    } else if (!d.sawPrev && ai) {
      d.plan = dist < C.BITE_FAR ? gauss()*C.JUMP_SD : null;
      // and how well it gets up and gets a hand there: a contest of a jump shot is never quite the same twice
      d.effort = clamp(C.EFFORT + C.EFFORT_SD*gauss(), 0.3, 1.3); d.aimOff = gauss()*C.AIM_SD;
    }
    if (sawShot && ai && free && d.plan !== null && d.plan !== undefined && dist < C.BITE_R && seenNow.upMs >= 0) {
      const toRelease = seenNow.lineMs - seenNow.upMs - (g.simT - seenNow.t)*1000;
      if (toRelease <= SIT.SITU.JUMP_T*500 + d.plan) { if (toRelease > -C.LATE_JUMP) d.jumpT = 0; d.plan = null; }
    }
    d.sawPrev = sawShot;
  }
  for (const d of defenders()) {
    if (shooting && !jumper && d.jumpAt !== null && shot.t >= d.jumpAt) {
      d.jumpAt = null;
      if (Math.hypot(d.x - P.x, d.y - P.y) < 7 && d.land <= 0 && d.jumpT < 0) d.jumpT = 0;
    }
    if (d.jumpT >= 0) {
      d.jumpT += dt;
      if (d.jumpT >= 0.5) { d.jumpT = -1; d.h = 0; d.land = 0.45; } else d.h = Math.sin(Math.PI*d.jumpT/0.5);
    }
    if (d.land > 0) d.land -= dt;
    swipeTick(d, dt);
  }
  if (params.defOn && !still && isHuman(D)) playerDefender(D, dt);
  else if (params.defOn && !still) {
    const f = frame(P);
    let tx, ty, maxS, acc, boxing = null;
    D.barWant = false;
    if (sawLoose) { const c = readLanding(); tx = c.x; ty = c.y; maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; }   // go and get it
    else if (fl.on && (loose || (perceived(react) || {}).gone)) { const c = boxOut(); tx = c.x; ty = c.y; maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; boxing = P; }
    else if (reacted) { tx = P.x + f.u.x*1.8; ty = P.y + f.u.y*1.8; maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; }
    else if ((perceived(defLag()) || {}).post) {
      // posted up: get behind them, between them and the rim, into their back, and hold. Touching them it feels where
      // they are; off them it goes by where it saw them a reaction time ago, so when they spin out of it, it is still
      // leaning on where they were
      // With its hand on their back, an arm bar, it stands off at the arm's length and feels them through it.
      const touching = D.bar || Math.hypot(D.x - P.x, D.y - P.y) < bodyR(P) + bodyR(D) + 0.15;
      // the hand on their back as they come, the arm bent to where they are, then its feet take it back to the arm's
      // length; it feels them start a shot, and takes the hand off
      D.barWant = P.up < 0 && shot.state === "idle";
      const c = postDefense(touching ? P : perceived(defLag()), D.barWant ? C.BAR_AI - 0.1 : C.BOX_GAP - 0.1); tx = c.x; ty = c.y; maxS = C.DSPEED; acc = C.DACC; D.threat = 0.3;
    } else {
      // act on what they saw `lag` ago, extrapolated forward: a sudden change leaves them guessing wrong
      const lag = defLag(), s0 = perceived(lag) || { x: P.x, y: P.y, vx: 0, vy: 0, side: drib.side, threat: 0 };
      const ex = s0.x + s0.vx*lag*0.8, ey = s0.y + s0.vy*lag*0.8, pf = frame({ x: ex, y: ey });
      const drive = Math.max(0, s0.vx*pf.u.x + s0.vy*pf.u.y);                         // coming at them: give ground
      const cushion = s0.dead ? Math.min(2.0, pf.dist*0.6)                              // dead dribble: no drive threat, crowd them
                              : Math.min(clamp(params.sag - (params.sag - 1.9)*s0.threat + drive*0.12, s0.live ? C.LIVE_GAP : 1.9, params.sag + 2), pf.dist*0.6);
      const shadeT = shot.state === "idle" && ballFree() ? s0.side*0.8 : 0;                // shade toward the ball side they saw
      D.shade += (shadeT - D.shade)*Math.min(1, dt*8);
      D.threat = s0.dead ? 0.8 : s0.threat;
      tx = ex + pf.u.x*cushion + pf.r.x*D.shade; ty = ey + pf.u.y*cushion + pf.r.y*D.shade;
      maxS = C.DSPEED; acc = C.DACC;                                             // the defender's frame scales both (see stepToward)
      // two against two the ball can come to their man from a teammate: a long way off, it runs out at them, hand up
      if (params.mateOn && Math.hypot(tx - D.x, ty - D.y) > 6) { maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; D.threat = Math.max(D.threat, 0.8); }
    }
    if (D.reach && !sawLoose && !reacted) {
      // going for the ball: a step in, if the arm alone won't get there (see The AI's swipe)
      const rx = D.reach.x - D.x, ry = D.reach.y - D.y, rl = Math.hypot(rx, ry) || 1, arm = 1.6*D.reachK*0.85;
      if (rl > arm) { const k = rl - arm + 0.6; tx = D.x + rx/rl*k; ty = D.y + ry/rl*k; maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; }   // past it: a step, not a creep
    }
    const lane = laneRead(D);
    if (lane && !sawLoose) { tx = lane.x; ty = lane.y; maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; }
    D.wide = false; D.boxing = false;
    ({ x: tx, y: ty } = aroundScreen(D, tx, ty, dt));
    aiFace(D, tx, ty, ballFree() || hold.state !== "none" ? perceived(defLag()) || P : ballSpot(), dt, boxing);   // the handler as it saw them a reaction time ago
    if (D.jumpT < 0) stepToward(D, tx, ty, maxS, acc, dt);
    moveDef(D, dt);
    D.hand = clamp(D.hand + clamp((loose ? 0 : reacted ? 1 : D.threat*0.8) - D.hand, -dt/0.15, dt/0.15), 0, 1);
    aiHand(D, dt, true);
    handOnHandler();
  }
  if (params.rimOn && !still && !R.rim) { if (isHuman(R)) playerDefender(R, dt); else manDefense(dt, sawLoose); }
  else if (params.rimOn && !still) {
    // like the on-ball defender, it goes where it saw the handler a reaction time ago, carried on the way they were
    // going: a change of direction, a euro, is a moment old before it knows
    const lagR = defLag(), sR = perceived(lagR) || P, ex = sR.x + sR.vx*lagR*0.8, ey = sR.y + sR.vy*lagR*0.8;
    const hx = ex - HOOP.x, hy = ey - HOOP.y, dP = Math.hypot(hx, hy) || 0.001, nx = hx/dP, ny = hy/dP;
    const isFin = k => k === "layup" || k === "dunk";
    const finishing = (shooting && isFin(shot.kind)) || (shot.state === "flight" && g.last && isFin(g.last.kind));
    // once per drive the big decides: stay home (concede the floater) or step up (concede the lane)
    const drivingIn = -(sR.vx*nx + sR.vy*ny) >= SIT.SITU.DRIVE_SPEED;
    if (!R.mode && dP < 17 && drivingIn) {
      // Help when the on-ball defender is beaten. `beaten` is how far nearer the rim the handler is than their
      // defender; the slider moves the line, from never (0) through level (50) to always (100).
      const beaten = params.defOn ? Math.hypot(D.x - HOOP.x, D.y - HOOP.y) - dP : 99;
      R.mode = params.stepUp >= 100 || (params.stepUp > 0 && beaten > (50 - params.stepUp)/12.5) ? "up" : "home";
      R.upDist = clamp(dP - 4.5, 6, 10); R.upX = HOOP.x + nx*R.upDist; R.upY = HOOP.y + ny*R.upDist;
    }
    if (R.mode && dP > 19 && shot.state === "idle") R.mode = null;
    const homeX = 25, homeY = 8.5;
    let tx = homeX, ty = homeY, maxS = 11;
    if (R.mode === "up" && dP > R.upDist - 0.5) { tx = R.upX; ty = R.upY; maxS = 12; }
    else if (finishing || dP < 16) {
      const k = finishing ? Math.min(3, dP*0.6) : Math.min(4.5, dP*0.45), w = finishing ? 0.75 : 0.6;
      tx = homeX + (HOOP.x + nx*k - homeX)*w; ty = homeY + (HOOP.y + ny*k - homeY)*w;
      maxS = R.mode === "up" ? 8 : finishing ? 12 : 11;   // a big who stepped up has to recover
    }
    if (sawLoose) { const c = readLanding(); tx = c.x; ty = c.y; maxS = 12; }
    else if (loose) { tx = R.x; ty = R.y; }
    R.wide = false; R.boxing = false;
    aiFace(R, tx, ty, ballSpot(), dt);
    if (R.jumpT < 0) stepToward(R, tx, ty, maxS, 40, dt);
    moveDef(R, dt);
    const handUp = shooting && !isFin(shot.kind) && shot.t >= (shot.kind === "floater" ? params.react*0.6 : params.react) && Math.hypot(R.x - P.x, R.y - P.y) < 8;
    R.hand = clamp(R.hand + clamp((handUp ? 1 : 0) - R.hand, -dt/0.15, dt/0.15), 0, 1);
    aiHand(R, dt, false);
  }
  armBar(dt);
  contacts(dt, v0);

  tickBall(dt);
  if (g.ball && g.ball.phase === "pass" && inPlay()) passFlight();
  if (fl.on && inPlay()) {
    if (fl.loose) { if ((fl.looseFrom === "pass" || fl.looseFrom === "steal") && fl.phase === "live") fl.clock -= dt; looseTick(); }
    else if (fl.phase === "live" && shot.state !== "flight") {       // the clock runs until the shot is in the air
      fl.clock -= dt; if (fl.grace > 0) fl.grace -= dt;
      laneTick(dt);
      if (fl.clock <= 0) { fl.clock = 0; g.fx.push({ kind: "text", text: "Shot clock", t: 0 }); refCall("Shot clock violation", `no shot up in ${RULES.SHOT_CLOCK} s`, P.side); whistle("Shot clock violation", "change"); }
    }
  }
}
// The ball in the air, and the timers that run whether or not the ball is live.
function tickBall(dt) {
  if (g.ball && g.ball.phase === "path") {
    g.ball.t += dt;
    if (!g.ball.announced && g.ball.t >= g.ball.decideT) {
      g.ball.announced = true;
      if (g.ball.made) { g.fx.push({ kind: "ring", t: 0 }); g.fx.push({ kind: "text", text: g.last.out.sub === "And one" ? "And one!" : g.last.out.big, t: 0 }); }
      else g.fx.push({ kind: "text", text: g.last.out.big === "Blocked" ? "Blocked" : g.last.out.sub, t: 0 });
      shot.state = "idle"; shot.cooldown = 0.35; R.mode = null;
      if (g.flow.on) shotDecided(g.ball.made, !!g.last.out.touched);
    }
    if (g.ball.t > g.ball.endT + 0.2 && !g.flow.loose) g.ball = null;
  } else if (g.ball) {
    g.ball.t += dt;
    if (g.ball.phase === "flight" && g.ball.t >= g.ball.dur) {
      const made = g.ball.make;
      g.ball.t = 0;
      if (g.ball.blocked) { g.ball.phase = "bounce"; g.ball.bx = g.ball.tx; g.ball.by = g.ball.ty; g.ball.vx = (g.ball.tx - g.ball.sx)*1.2; g.ball.vy = (g.ball.ty - g.ball.sy)*1.2; }
      else if (g.ball.make) { g.ball.phase = "drop"; g.fx.push({ kind: "ring", t: 0 }); g.fx.push({ kind: "text", text: g.last.out.sub === "And one" ? "And one!" : g.last.out.big, t: 0 }); }
      else {
        g.ball.phase = "bounce"; g.ball.bx = g.ball.tx; g.ball.by = g.ball.ty; g.ball.vx = g.ball.u.x*11; g.ball.vy = g.ball.u.y*11;
        g.fx.push({ kind: "text", text: g.last.out.sub, t: 0 });
      }
      shot.state = "idle"; shot.cooldown = 0.35; R.mode = null;   // the big re-reads every possession
      if (g.flow.on && inPlay()) { if (made) shotDecided(true, false); else whistle("Out of bounds", "change"); }   // a made dunk, or a shot that never had a chance
    } else if (g.ball.phase === "bounce") {
      g.ball.bx += g.ball.vx*dt; g.ball.by += g.ball.vy*dt; g.ball.vx *= Math.exp(-dt*1.5); g.ball.vy *= Math.exp(-dt*1.5);
      if (g.ball.t > 0.9) g.ball = null;
    } else if (g.ball.phase === "drop" && g.ball.t > 0.4) g.ball = null;
  }
  if (shot.cooldown > 0) shot.cooldown -= dt;
  if (g.meterFlash) { g.meterFlash.t -= dt; if (g.meterFlash.t <= 0) g.meterFlash = null; }
  g.fx = g.fx.filter(o => (o.t += dt) < 1.1);
}

// ---------- The defender's hand ----------
// Every defender has one hand, at (hx, hy), moving at (hvx, hvy). A player's is where their cursor puts it. The AI's
// rests toward the handler, held off their body, and goes for the ball when it has seen it left open.
// A hand is passive unless it is swiping: a player's right click, or the AI going for the ball. What it meets decides
// what happens, for the AI and a player alike:
//   the ball, with nothing in the way        swiping, a steal; passive, the ball is knocked loose, a live ball
//   the handler's off arm, or their body     swiping, a reach-in foul if the hand was moving into them (one that was
//                                            already there, which the handler ran into, is no foul); passive, nothing,
//                                            and the hand stops at their body
// A swipe lasts REACH_T, and leaves the defender off balance until OFF_T after it: slower (OFF_K), and with no brace.
const swiping = d => d.swipeT >= 0;
function swipe(d) {
  if (swiping(d) || d.swipeCd > 0) return;
  d.swipeT = 0; d.offT = C.REACH_T + C.OFF_T;
}
function swipeTick(d, dt) {
  if (d.offT > 0) d.offT -= dt;
  if (d.swipeCd > 0) d.swipeCd -= dt;
  if (swiping(d) && (d.swipeT += dt) >= C.REACH_T) { d.swipeT = -1; d.swipeCd = C.SWIPE_CD; }
}
function setHand(d, x, y, dt) {
  if (d.fa !== null) {                                                 // only in front: no further round than REACH_A
    const dx = x - d.x, dy = y - d.y, dl = Math.hypot(dx, dy), off = angDiff(Math.atan2(dy, dx), d.fa);
    if (dl > 0.3 && Math.abs(off) > C.REACH_A) { const a = d.fa + Math.sign(off)*C.REACH_A; x = d.x + Math.cos(a)*dl; y = d.y + Math.sin(a)*dl; }
  }
  d.wantR = Math.hypot(x - d.x, y - d.y);                              // how far out the arm is trying to be, before the handler's body stops it
  if (!swiping(d) && shot.state === "idle" && d !== P) {              // a passive hand stops at the handler's body
    const ox = x - P.x, oy = y - P.y, ol = Math.hypot(ox, oy), r = C.BODY_R + 0.05;
    if (ol < r) { const ux = ol > 1e-6 ? ox/ol : (d.x - P.x)/(Math.hypot(d.x - P.x, d.y - P.y) || 1), uy = ol > 1e-6 ? oy/ol : (d.y - P.y)/(Math.hypot(d.x - P.x, d.y - P.y) || 1); x = P.x + ux*r; y = P.y + uy*r; }
  }
  const was = d.hx === undefined ? { x, y } : { x: d.hx, y: d.hy };
  d.hx = x; d.hy = y; d.hvx = (x - was.x)/dt; d.hvy = (y - was.y)/dt;
}
// The AI's hand. reaches: whether this defender goes for the ball (the on-ball defender does; the rim protector doesn't).
function aiHand(d, dt, reaches) {
  const tx = P.x - d.x, ty = P.y - d.y, dist = Math.hypot(tx, ty) || 1;
  const rest = Math.min((0.85 + 0.75*Math.max(d.hand, d.h))*d.reachK, Math.max(0.3, dist - C.HAND_OFF));
  let gx = d.x + tx/dist*rest, gy = d.y + ty/dist*rest;
  if (shot.state === "shooting" && P.up*1000 >= C.LOAD) {
    // A ball in the air: the hand goes to it, as far as the arm reaches, and stops short of the shooter's body.
    const b = airBall(), bx = b.x - d.x, by = b.y - d.y, bd = Math.hypot(bx, by) || 1, r = Math.min((0.85 + 0.75*Math.max(d.hand, d.h))*d.reachK, bd);
    gx = d.x + bx/bd*r - by/bd*(d.aimOff || 0); gy = d.y + by/bd*r + bx/bd*(d.aimOff || 0);
    const ox = gx - P.x, oy = gy - P.y, od = Math.hypot(ox, oy);
    if (od < C.HAND_OFF) { gx = P.x + (od ? ox/od : -tx/dist)*C.HAND_OFF; gy = P.y + (od ? oy/od : -ty/dist)*C.HAND_OFF; }
  }
  if (d.reachCd > 0) d.reachCd -= dt;
  if (reaches && d.reach) {                                            // going for it: the hand is out at the spot for a moment, then comes back
    d.reach.t += dt;
    if (!d.reach.swung) {
      // the step in first, the hand kept back: it follows the ball it sees, and swipes once the arm will get there.
      // Not there by LUNGE_T (or the ball gone up or away), it doesn't swipe, but the step has left it off balance
      const was = perceived(defLag());
      if (was && was.open) Object.assign(d.reach, reachSpot(d, was));
      if (Math.hypot(d.reach.x - d.x, d.reach.y - d.y) <= 1.6*d.reachK) { d.reach.swung = true; d.reach.t = 0; swipe(d); }
      else if (d.reach.t >= C.LUNGE_T || shot.state !== "idle" || !ballFree()) { d.reach = null; d.reachCd = params.reachEvery; d.offT = Math.max(d.offT, C.OFF_T); }
    } else if (d.reach.t >= C.REACH_T) { d.reach = null; d.reachCd = params.reachEvery; }
    if (d.reach && d.reach.swung) { const rx = d.reach.x - d.x, ry = d.reach.y - d.y, rl = Math.hypot(rx, ry) || 1, r = Math.min(rl, 1.6*d.reachK); gx = d.x + rx/rl*r; gy = d.y + ry/rl*r; }
  } else if (reaches && !(d.reachCd > 0) && d.jumpT < 0 && shot.state === "idle" && ballFree() && graceOver()) {
    // It acts on what it saw a reaction time ago: a ball within reach, with neither an arm nor the handler's body
    // in front of it. A crossover in front of it, or a ball held out, it goes for on one look; a dribble left open
    // has to have been left there, for longer the further away it is. Each chance it takes or lets go once
    // (params.gamble). Against a post-up its hand is on their back instead (an arm bar). Then it reaches for where
    // that ball would be now if the handler had done nothing since (reachSpot), stepping in first (LUNGE) if the arm
    // alone won't get there. If they have, the hand finds an arm, their body (a reach-in), or nothing, and the
    // defender is off balance, a step out of place: a handler who sees it goes by (dBit, in The AI with the ball).
    const lag = defLag(), was = perceived(lag), far = was ? Math.hypot(was.bx - d.x, was.by - d.y) : 99;
    let open = !!was && was.open && !was.post && g.simT - was.t <= lag + 0.05 && far <= 1.6*d.reachK + C.STEAL_R + (d === D ? C.LUNGE : 0);
    if (open) {                                                        // is their body on the way to it? Only the path up to a hand's width short of it counts
      const ax = was.bx - d.hx, ay = was.by - d.hy, al = Math.hypot(ax, ay) || 1, k = Math.max(0, 1 - C.STEAL_R/al);
      const t = clamp(((was.x - d.hx)*ax + (was.y - d.hy)*ay)/(al*al), 0, k);
      open = Math.hypot(d.hx + ax*t - was.x, d.hy + ay*t - was.y) >= C.BODY_R + 0.1;
    }
    if (!open) { d.openT = 0; d.gambled = false; }
    else {
      d.openT = (d.openT || 0) + dt;
      const wait = was.kind === "drib" ? params.reachWait*(C.OPEN_NEAR + (1 - C.OPEN_NEAR)*clamp((far - 1)/1.15, 0, 1)) : 0;
      if (!d.gambled && d.openT >= wait) {
        d.gambled = true;                                              // one roll a chance: taken or let go
        if (pick() < params.gamble) {
          d.reach = { t: 0, swung: false, ...reachSpot(d, was) }; d.openT = 0;
          if (Math.hypot(d.reach.x - d.x, d.reach.y - d.y) <= 1.6*d.reachK) { d.reach.swung = true; swipe(d); }   // in reach already: no step
        }
      }
    }
  } else { d.openT = 0; d.gambled = false; if (!reaches) d.reach = null; }   // no longer on the ball: nothing left over
  if (d === D && d.barWant && !d.reach && shot.state === "idle") {    // against a post-up: the hand on their back
    const w = Math.min(C.BAR_AI - C.BODY_R - 0.05, 1.6*d.reachK, Math.max(0.85, dist - C.BODY_R)); gx = d.x + tx/dist*w; gy = d.y + ty/dist*w;
  }
  // the hand travels; it doesn't jump
  const hx = d.hx === undefined ? gx : d.hx, hy = d.hy === undefined ? gy : d.hy, mx = gx - hx, my = gy - hy, ml = Math.hypot(mx, my), go = C.HAND_V*dt;
  setHand(d, ml <= go ? gx : hx + mx/ml*go, ml <= go ? gy : hy + my/ml*go, dt);
}
// Where the AI's hand goes for a ball it saw: where that ball would be now if the handler had done nothing since,
// stopping a little short of it (REACH_SHORT). A hand that meets it there has it; one that went on through would be
// into their body.
function reachSpot(d, was) {
  const bx = was.bx + (P.x - was.x), by = was.by + (P.y - was.y), ux = bx - d.hx, uy = by - d.hy, ul = Math.hypot(ux, uy) || 1, k = Math.min(C.REACH_SHORT, ul);
  return { x: bx - ux/ul*k, y: by - uy/ul*k };
}
// A ball on the far side of the handler's body from the defender, held or dribbled: the arm that would get to it has
// to go through them first.
function shielded(b) {
  const ax = b.x - D.x, ay = b.y - D.y, t = clamp(((P.x - D.x)*ax + (P.y - D.y)*ay)/(ax*ax + ay*ay || 1), 0, 1);
  return Math.hypot(D.x + ax*t - P.x, D.y + ay*t - P.y) < C.BODY_R && Math.hypot(ax, ay) > Math.hypot(P.x - D.x, P.y - D.y);
}
// What the on-ball defender's hand has met this tick.
function handOnHandler() {
  if (D.foulT > 0) D.foulT -= TICK;
  if (shot.state !== "idle" || !ballFree() || !graceOver()) return;
  const b = hold.state === "none" ? dribbleBallPos() : heldBallPos();
  if (Math.hypot(D.hx - b.x, D.hy - b.y) < C.STEAL_R && armBarFactor(b.x, b.y) === 1 && !shielded(b))
    return swiping(D) ? turnover(hold.state === "none" ? "Picked clean" : "Stripped", "a swipe got to the ball with nothing in the way") : knockLoose(D, b);
  if (!swiping(D)) return;                                             // a passive hand fouls nobody
  // what else is there to hit: their body, or the arm they are holding out to guard the ball
  let hit = Math.hypot(D.hx - P.x, D.hy - P.y) < C.BODY_R ? { x: P.x, y: P.y } : null;
  const hp = hit ? null : handPositions();
  if (hp && hp.guard) {
    const o = shoulder(bodyFrame(), -drib.side), off = drib.side > 0 ? hp.L : hp.R, ax = off.x - o.x, ay = off.y - o.y;
    const t = clamp(((D.hx - o.x)*ax + (D.hy - o.y)*ay)/(ax*ax + ay*ay || 1), 0, 1), q = { x: o.x + ax*t, y: o.y + ay*t };
    if (Math.hypot(D.hx - q.x, D.hy - q.y) < C.ARM_HIT) hit = q;
  }
  if (!hit || D.foulT > 0) return;
  const dx = hit.x - D.hx, dy = hit.y - D.hy, dl = Math.hypot(dx, dy) || 1, into = dl < 1e-6 ? Math.hypot(D.hvx, D.hvy) : (D.hvx*dx + D.hvy*dy)/dl;
  if (into > C.REACH_V) foulCall("Reach-in foul", "keep", `a swipe into the handler's ${hit.x === P.x && hit.y === P.y ? "body" : "off arm"} at ${into.toFixed(1)} ft/s`);
}
// ---------- The arm bar ----------
// A passive hand on the back of a posted-up handler is an arm bar: legal. It holds them off at the arm's length, which
// can grow no faster than BAR_EXT, and the hand is down: it is not up to contest. It is a push if the arm straightens
// more than SHOVE_D against them (pressed together, less what it gives back), and a shooting foul if it is still on
// them BAR_GRACE after they leave the floor.
function armBar(dt) {
  const was = D.bar; D.bar = false;
  if (shot.state !== "shooting") shot.barFoul = false;
  if (!params.defOn || swiping(D) || D.hx === undefined || airborne(D)) return;
  const post = drib.post && shot.state === "idle" && ballFree() && hold.state === "none", carried = was && shot.state === "shooting";
  const hx = D.hx - P.x, hy = D.hy - P.y;
  if (!(post || carried) || Math.hypot(hx, hy) > C.BAR_R || hx*(D.x - P.x) + hy*(D.y - P.y) <= 0) return;
  const s = Math.hypot(D.x - P.x, D.y - P.y), want = D.wantR + C.BODY_R + 0.05, body = bodyR(P) + bodyR(D);
  D.bar = true; D.hand = 0;
  const L = was ? clamp(want, body, D.barL + C.BAR_EXT*dt) : clamp(Math.min(want, s), body, want);
  const pushed = was && L > D.barL && s <= D.barL + 0.02;               // straightening the arm while pressed against them
  D.barPush = was ? Math.max(0, D.barPush + (pushed ? L - D.barL : -0.5*dt)) : 0; D.barL = L;
  if (carried && P.up*1000 >= C.LOAD + C.BAR_GRACE*1000) shot.barFoul = true;
  if (post && D.barPush > C.SHOVE_D && !(D.foulT > 0)) foulCall("Push", "keep", `the arm bar straightened ${D.barPush.toFixed(2)} ft against them (${C.SHOVE_D} ft is a push)`);
}
// A passive hand on the ball: it comes off the hand the way the hand met it, and anyone can have it. The clock runs on.
// In the shot lab it bounces away and comes back, as a steal does.
function knockLoose(d, b) {
  const hx = b.x - d.hx, hy = b.y - d.hy, hl = Math.hypot(hx, hy), ux = hl > 1e-6 ? hx/hl : (b.x - d.x)/(Math.hypot(b.x - d.x, b.y - d.y) || 1), uy = hl > 1e-6 ? hy/hl : (b.y - d.y)/(Math.hypot(b.x - d.x, b.y - d.y) || 1);
  g.fx.push({ kind: "text", text: "Knocked loose", t: 0, x: P.x, y: P.y });
  refCall("Knocked loose", `the ${hold.state === "none" ? "dribble" : "ball"} came into a hand that wasn't swiping: a live ball, anyone's`, d.side);
  drib.lastMove = "Knocked loose"; g.statsSeq++; g.pass = null; hold.state = "none"; shot.cooldown = 0.5;
  if (!g.flow.on) { stats.to++; g.ball = { phase: "bounce", t: 0, bx: b.x, by: b.y, vx: ux*C.LOOSE_V + P.vx*0.5, vy: uy*C.LOOSE_V + P.vy*0.5 }; return; }   // lost, and back
  const fl = flyBall({ x: b.x, y: b.y, z: Math.max(b.z || 2, BALL_R) }, { x: ux*C.LOOSE_V + P.vx*0.5, y: uy*C.LOOSE_V + P.vy*0.5, z: 3 }, false);
  fixed.add(fl.pts);
  g.ball = { phase: "path", kind: "tipped", t: 0, path: fl.pts, endT: fl.endT, landT: fl.landT, arriveT: 0, to: null, from: { x: b.x, y: b.y },
             toucher: d === D ? "D" : "R", touchT: 0, announced: true, made: false, hitT: 0, decideT: 0 };
  Object.assign(g.flow, { loose: true, looseT: 0, lastTouch: "d", looseFrom: "steal" });
}
// ---------- What was called ----------
// Every foul, steal, ball knocked loose and violation leaves g.ref: what it was, and why, in the numbers the rule used,
// so a player can see what they did. It changes nothing.
function refCall(what, why, by = null) { g.ref = { t: g.simT, what, why, by }; }
// A foul away from a shot: the whistle, and the ball stays with or goes to whoever was fouled. With the rules off
// it is only called out.
function foulCall(why, next, detail = "", by = D) {
  D.foulT = 1; refCall(why, detail, by.side);
  g.fx.push({ kind: "text", text: "Foul", t: 0, x: P.x, y: P.y });
  drib.lastMove = why; g.statsSeq++;
  if (g.flow.on) whistle(why, next);
}

// ---------- A player on defense ----------
// WASD moves, the cursor is the hand, the mouse button jumps. Pointing the cursor at the ball handler is a hand up, which is
// what a contest reads. How far the cursor is from the body is how far the arm reaches: close in it goes nearly
// straight up, further away it reaches out, and lower. With the cursor on their own body the hand is down.
// The body faces the cursor, or the ball while Shift is held (see Facing). Space once a shot is up is a box-out: wide,
// back to the nearest player on offense, shuffling at BOX_SPEED (see Screens and boxing out).
function playerDefender(D, dt) {
  const i = g.defIn;
  const up = shot.state === "flight" || g.flow.loose;
  const foe = [P, ...(params.mateOn ? [T] : [])].reduce((a, b) => Math.hypot(b.x - D.x, b.y - D.y) < Math.hypot(a.x - D.x, a.y - D.y) ? b : a);
  const box = !!i.post && up;
  D.wide = box; D.boxing = box;
  if (box) faceTick(D, angTo(foe, D.x, D.y), dt);
  else if (i.face) { const b = ballSpot(); faceTick(D, angTo(D, b.x, b.y), dt); }
  else if (Math.hypot(i.x - D.x, i.y - D.y) > 0.6) faceTick(D, angTo(D, i.x, i.y), dt);
  if (D.jumpT < 0) {                                                   // no steering in the air
    const { x: ax, y: ay, m: am } = heldDir(i);
    const top = C.DEF_SPEED*D.speedK*facingK(D, ax, ay)*(box ? C.BOX_SPEED : 1)*(D.offT > 0 ? C.OFF_K : 1)*am, ex = ax*top - D.vx, ey = ay*top - D.vy, el = Math.hypot(ex, ey), st = C.DEF_ACC*D.accK*dt;
    D.wx = ax*top; D.wy = ay*top;
    if (el <= st) { D.vx += ex; D.vy += ey; } else { D.vx += ex/el*st; D.vy += ey/el*st; }
  }
  moveDef(D, dt);
  const cx = i.x - D.x, cy = i.y - D.y, far = Math.hypot(cx, cy), cd = far || 1, out = clamp((far - 1)/2, 0, 1);
  const px = P.x - D.x, py = P.y - D.y, pd = Math.hypot(px, py) || 1;
  D.hand = far < 0.5 ? 0 : Math.max(0, (cx*px + cy*py)/(cd*pd));
  setHand(D, D.x + cx/cd*(0.85 + 0.75*out)*D.reachK, D.y + cy/cd*(0.85 + 0.75*out)*D.reachK, dt);
  if (D === g.D) handOnHandler();
}
function defenderJump(d = D) { if (d.jumpT < 0 && d.land <= 0) d.jumpT = 0; }
function handlerJump() { if (P.jumpT < 0 && P.up < 0 && P.land <= 0 && shot.state !== "shooting") P.jumpT = 0; }


// ---------- Passing ----------
// The right button, with the ball (see Passing and teammates). The pass goes to the cursor, which is where the ball hand
// already is: a tap is a chest pass, a second press before it is gone makes it a bounce pass, and a hold is a lob, the
// higher the longer it is held. In the air it goes at once.
function canPass() { return params.mateOn && (!g.flow.on || g.flow.phase === "live") && ballFree() && P.jumpT < 0; }
function passPress() {
  if (g.pass) { if (!g.pass.held && !g.pass.lob && g.pass.t < C.WIND) g.pass.taps = 2; return; }
  if (!canPass()) return;
  if (shot.state === "shooting") { if (P.up*1000 >= C.LOAD) throwPass("chest", 0); return; }   // a jump pass; while the legs load, nothing
  if (shot.state !== "idle") return;
  g.pass = { t: 0, held: true, taps: 1, lob: false };
}
function passRelease() {
  if (!g.pass) return;
  g.pass.held = false;
  if (g.pass.lob) throwPass("lob", lobLift(g.pass.t));
}
const lobLift = t => C.LOB_LIFT[0] + (C.LOB_LIFT[1] - C.LOB_LIFT[0])*clamp((t - C.LOB_T)/(C.LOB_FULL - C.LOB_T), 0, 1);
// The wind-up: lost if the ball is, called off by going up (a pass fake into a shot).
function passTick(dt) {
  const ps = g.pass;
  if (!ps) return;
  if (!ballFree() || shot.state !== "idle") { g.pass = null; return; }
  ps.t += dt;
  if (ps.held && ps.taps === 1 && ps.t >= C.LOB_T) ps.lob = true;
  if (ps.lob) { if (ps.held && ps.t > 2) throwPass("lob", lobLift(ps.t)); return; }
  if (ps.t >= C.WIND) throwPass(ps.taps > 1 ? "bounce" : "chest", 0);
}
const PASS_NAME = { chest: "Chest pass", bounce: "Bounce pass", lob: "Lob" };
const BALL_R = 0.4, GRAV = 32.2;
// How a pass flies: along the floor at its speed, and up and down as a thrown ball does. kind and lift as for the
// pass; z0, z1: ft up where it leaves and where it is meant to be caught. Returns the launch velocity and the time to get there.
function passLaunch(kind, d, z0, z1, lift) {
  if (kind === "lob") {
    const zA = Math.max(z0, z1) + lift, vz = Math.sqrt(2*GRAV*(zA - z0)), t = vz/GRAV + Math.sqrt(2*(zA - z1)/GRAV);
    return { vh: d/t, vz, t };
  }
  const vh = kind === "bounce" ? C.BOUNCE_V : C.CHEST_V, t1 = (kind === "bounce" ? d*C.BOUNCE_AT : d)/vh, zEnd = kind === "bounce" ? BALL_R : z1;
  return { vh, vz: (zEnd - z0 + GRAV*t1*t1/2)/t1, t: d/vh };
}
// A ball thrown from pos at vel, flown on: off the floor (a bounce pass's one planned bounce keeps its speed along the
// floor), then rolling, until it stops or is well out of bounds. landT: when it first hits the floor unplanned.
function flyBall(pos, vel, planned) {
  const dt = 1/240, p = { ...pos }, v = { ...vel }, pts = [{ t: 0, x: p.x, y: p.y, z: p.z }];
  let t = 0, landT = null, rolling = false, bounces = 0;
  while (t < 5) {
    t += dt;
    if (rolling) {
      const sp = Math.hypot(v.x, v.y), k = sp > 0 ? Math.max(0, 1 - 8*dt/sp) : 0; v.x *= k; v.y *= k;
    } else v.z -= GRAV*dt;
    p.x += v.x*dt; p.y += v.y*dt; p.z += v.z*dt;
    if (!rolling && p.z <= BALL_R && v.z < 0) {
      p.z = BALL_R;
      if (planned && bounces === 0) v.z = -v.z*C.E_FLOOR;
      else { if (landT === null) landT = t; v.z = -v.z*0.55; v.x *= 0.8; v.y *= 0.8; if (v.z < 2) { v.z = 0; rolling = true; } }
      bounces++;
    }
    pts.push({ t, x: p.x, y: p.y, z: p.z });
    if (rolling && Math.hypot(v.x, v.y) < 0.3) break;
    if (p.x < -4 || p.x > 54 || p.y < -4 || p.y > 51) break;
  }
  return { pts, landT: landT === null ? t : landT, endT: t };
}
// Where the pass goes: the cursor, pulled toward where the teammate will be when it gets there if it is aimed near it.
function passTarget(kind, lift, from, z0) {
  const z1 = kind === "lob" ? C.LOB_Z : C.CHEST_Z;
  let tx = mouse.x, ty = mouse.y;
  // A stick aims a pass by its direction (px, py), read now, as the ball leaves: a line, not a spot. With the stick at
  // rest it goes the way the body faces. How far along the line it is thrown for only sets how high it flies, and
  // that is read off the teammate: as far as where they will be along it, or PASS_RANGE with nobody that way.
  if (typeof mouse.px === "number" && typeof mouse.py === "number") {
    const l = Math.hypot(mouse.px, mouse.py), fc = hold.state === "pivot" ? hold.face : hold.state === "steps" && hold.stepDir ? hold.stepDir : bodyFrame().u;
    const ux = l > 1e-3 ? mouse.px/l : fc.x, uy = l > 1e-3 ? mouse.py/l : fc.y;
    const along = (x, y) => (x - from.x)*ux + (y - from.y)*uy;
    const t0 = passLaunch(kind, clamp(along(T.x, T.y), 4, 60), z0, z1, lift).t, ahead = along(T.x + T.vx*t0, T.y + T.vy*t0);
    const d = ahead > 4 ? Math.min(ahead, 60) : C.PASS_RANGE;
    tx = from.x + ux*d; ty = from.y + uy*d;
  }
  const est = passLaunch(kind, Math.max(2, Math.hypot(tx - from.x, ty - from.y)), z0, z1, lift).t;
  const lead = { x: clamp(T.x + T.vx*est, FLOOR.x0, FLOOR.x1), y: clamp(T.y + T.vy*est, FLOOR.y0, FLOOR.y1) };
  if (Math.hypot(lead.x - tx, lead.y - ty) < C.MAGNET_R) { const k = params.passAssist/100; tx += (lead.x - tx)*k; ty += (lead.y - ty)*k; }
  const dx = tx - from.x, dy = ty - from.y, d = Math.hypot(dx, dy);
  if (d < 2) { const f = frame(P), ux = d > 0.01 ? dx/d : f.u.x, uy = d > 0.01 ? dy/d : f.u.y; tx = from.x + ux*2; ty = from.y + uy*2; }
  return { x: tx, y: ty, z: z1 };
}
function throwPass(kind, lift) {
  const air = shot.state === "shooting";
  const b = air ? airBall() : hold.state === "none" ? dribbleBallPos() : heldBallPos();
  const from = { x: b.x, y: b.y, z: air ? b.z : kind === "lob" ? 5.5 : C.PASS_Z };
  const to = passTarget(kind, lift, from, from.z), d = Math.hypot(to.x - from.x, to.y - from.y);
  const L = passLaunch(kind, d, from.z, to.z, lift), ux = (to.x - from.x)/d, uy = (to.y - from.y)/d;
  const fl = flyBall(from, { x: ux*L.vh, y: uy*L.vh, z: L.vz }, kind === "bounce");
  g.ball = { phase: "pass", kind, t: 0, path: fl.pts, endT: fl.endT, landT: fl.landT, arriveT: L.t, to: { x: to.x, y: to.y }, from: { x: from.x, y: from.y }, toucher: null, touchT: 0 };
  fixed.add(fl.pts);
  if (air) { shot.state = "idle"; g.meterFlash = null; }
  shot.cooldown = 0.3;
  Object.assign(hold, { state: "none", live: false, pivot: null, free: null, prints: [], fakeT: 0 });
  Object.assign(drib, { post: false, faceA: null, spin: 0 });
  g.carry = null; g.pass = null; g.flow.lane = 0;
  drib.lastMove = air ? "Jump pass" : PASS_NAME[kind];
  g.fx.push({ kind: "text", text: drib.lastMove, t: 0, x: P.x, y: P.y });
}
// How high a body's hands are now: standing reach, raised by a jump.
const handsAt = b => RULES.CATCH_Z + (b.reachD || 0) + (SIT.SITU.HAND_JUMP + (b.jumpD || 0))*(b.h || 0);
// The ball in the air: it goes to whoever's reach it comes into first, as a loose ball does. A defender's hand on it
// without the body there knocks it loose. A pass that hits the floor untouched is a loose ball.
function passFlight() {
  const b = g.ball, bp = pathPoint(b);
  let best = null;
  for (const body of [T, P, ...defenders()]) {
    if (body === P && (b.t < C.PASS_LOCK || P.up >= 0)) continue;
    if (b.toucher && body === g[b.toucher] && b.t < b.touchT + RULES.TOUCH_LOCK) continue;
    const d = Math.hypot(body.x - bp.x, body.y - bp.y), mate = body === T || body === P;
    if (bp.z <= handsAt(body) && bp.z >= C.CATCH_LOW && d <= RULES.CATCH_R*body.len*(mate ? 1 : C.PICK_K) && (!best || d < best.d)) best = { body, d };
  }
  if (best) {
    if (best.body === T || best.body === P) receive(best.body);
    else if ((b.t < params.react/1000*C.PICK_T || !seesPass(best.body)) && !b.toucher) deflect(best.body, bp, true);   // too quick to catch, or never saw it: off the body or the hands
    else intercept(best.body);
    return;
  }
  if (!b.toucher) for (const d of defenders()) {
    if (d.hx === undefined) continue;
    if (Math.hypot(d.hx - bp.x, d.hy - bp.y) < C.STEAL_R && bp.z >= 1 && bp.z <= handsAt(d)) { deflect(d, bp); return; }
  }
  if (b.t >= b.landT) passLoose(b.toucher ? "d" : "o");
}
// Caught. By the teammate: they have the ball now, so they and the passer trade places, and so do their defenders
// (see Who is who). Standing, a triple threat; on the move, gather steps with the dribble still there.
function receive(body) {
  const bp = pathPoint(g.ball);
  if (body === T) { swapBodies(P, T); swapBodies(D, R); seen.length = 0; g.trailT.length = 0; }
  g.ball = null; g.pass = null; R.mode = null; D.mode = null;
  Object.assign(shot, { state: "idle", cooldown: 0.1 });
  Object.assign(drib, { phase: 0, crossing: false, post: false, faceA: null, spin: 0, hold: 0 });
  Object.assign(g.ao, aoFresh(), { caught: true }); g.aiPrev = { shot: false, gather: false, pass: false };
  const sp = Math.hypot(P.vx, P.vy);
  if (sp < C.GATHER_SPEED || P.jumpT >= 0) { tripleThreat(); drib.lastMove = "Caught"; }
  else {
    Object.assign(hold, { state: "steps", step: 0, t: 0, speed: sp, dir: { x: P.vx/sp, y: P.vy/sp }, euro: 0, jumpStop: false,
                          landedT: 0, firstFoot: 1, prints: [], drop: false, live: true, fakeT: 0 });
    startCarry(bp.x, bp.y); beginStep();
    drib.lastMove = "Caught on the move";
  }
  g.fx.push({ kind: "text", text: drib.lastMove, t: 0, x: P.x, y: P.y });
}
function intercept(def) {
  g.fx.push({ kind: "text", text: "Intercepted", t: 0, x: def.x, y: def.y });
  drib.lastMove = "Intercepted"; stats.to++; g.statsSeq++;
  g.ball = null; shot.cooldown = 0.5;
  if (g.flow.on) whistle("Intercepted", "change");                   // in the shot lab the ball comes back to the passer
}
// A hand on it: it goes on, slower and off its line, and anyone can have it. Nothing is rolled: it goes off away
// from the side the hand met it on, the further the nearer that is to the ball's edge, and up off the fingers.
function deflect(def, bp, body = false) {
  const b = g.ball, p0 = pathAt(g.ball, Math.max(0, b.t - 0.02)), dt = bp.t - p0.t || 0.01;
  const vx = (bp.x - p0.x)/dt, vy = (bp.y - p0.y)/dt, vl = Math.hypot(vx, vy) || 1, k = C.DEFLECT_K;
  const hx = body ? def.x : def.hx, hy = body ? def.y : def.hy, lat = ((hx - bp.x)*-vy + (hy - bp.y)*vx)/vl, a = -C.DEFLECT_A*clamp(lat/C.STEAL_R, -1, 1) || 0.3;
  const vel = { x: (vx*Math.cos(a) - vy*Math.sin(a))*k, y: (vx*Math.sin(a) + vy*Math.cos(a))*k, z: 4 };
  const fl = flyBall({ x: bp.x, y: bp.y, z: Math.max(bp.z, BALL_R) }, vel, false);
  fixed.add(fl.pts);
  g.ball = { phase: "pass", kind: "tipped", t: 0, path: fl.pts, endT: fl.endT, landT: fl.landT, arriveT: 0, to: null, from: { x: bp.x, y: bp.y }, toucher: def === D ? "D" : "R", touchT: 0 };
  g.fx.push({ kind: "text", text: "Deflected", t: 0, x: def.x, y: def.y });
  drib.lastMove = "Deflected";
}
// Nobody caught it: a loose ball, which the rules already know (see looseTick). In the shot lab it comes back.
function passLoose(touch) {
  const b = g.ball;
  if (!g.flow.on) { g.ball = null; drib.lastMove = touch === "d" ? "Deflected" : "Nobody there"; g.fx.push({ kind: "text", text: drib.lastMove, t: 0 }); return; }
  Object.assign(b, { phase: "path", announced: true, made: false, hitT: b.t, decideT: b.t });
  Object.assign(g.flow, { loose: true, looseT: 0, lastTouch: touch, looseFrom: "pass" });
}
// Can a defender see a pass? Not while running away from where it was thrown: their back is to it.
function seesPass(d) {
  const b = g.ball, sp = Math.hypot(d.vx, d.vy);
  return !(b && b.from && sp > C.BLIND_V && (d.vx*(b.from.x - d.x) + d.vy*(b.from.y - d.y)) < 0);
}
// Where an AI defender can get to a pass in the air before it gets there: the first point on its way that the
// defender reaches in time, below their hands. It sees the pass a reaction time after it is thrown.
function laneRead(d) {
  const b = g.ball;
  if (!b || b.phase !== "pass" || b.t < params.react/1000 || !seesPass(d)) return null;
  const sp = C.CLOSE_SPEED*d.speedK*0.8, reach = RULES.CATCH_Z + d.reachD, end = (b.arriveT || 0) + 0.3;
  for (const p of b.path) {
    if (p.t < b.t + 0.05) continue;
    if (p.t > end) break;
    if (p.z > reach || p.z < C.CATCH_LOW) continue;
    if (Math.hypot(p.x - d.x, p.y - d.y) - RULES.CATCH_R*d.len*0.8 <= sp*(p.t - b.t)) return p;
  }
  return null;
}

// ---------- Off the ball ----------
// A jump without the ball: half a second up and down, then a moment to recover.
function offJump(b, dt) {
  b.jumpT += dt;
  if (b.jumpT >= 0.5) { b.jumpT = -1; b.h = 0; b.land = 0.45; } else b.h = Math.sin(Math.PI*b.jumpT/0.5);
}
const keepOffRim = b => { const hx = b.x - HOOP.x, hy = b.y - HOOP.y, hd = Math.hypot(hx, hy); if (hd < C.KEEP_OUT) { b.x = HOOP.x + hx/(hd || 1)*C.KEEP_OUT; b.y = HOOP.y + (hd ? hy/hd : 1)*C.KEEP_OUT; } };
// A person off the ball: WASD moves them at the speed without the ball, as the handler moves.
// Space off the ball is a screen (see Screens and boxing out): planted, wide, facing the cursor, and going nowhere
// until it is let go.
function moveOff(b, i, dt) {
  const screen = !!i.post && b.jumpT < 0 && b.land <= 0;
  b.screenT = screen ? (b.screen ? b.screenT + dt : 0) : 0;
  b.screen = screen; b.wide = screen;
  // Facing, off the ball: the ball while face is held, or the cursor where look says it is one to face (a stick's).
  // It is a defender's facing, with what that costs (see Facing). It starts from the way they were running. With
  // neither they face nothing, and run any way at full speed.
  const far = Math.hypot(i.x - b.x, i.y - b.y) > 0.6, spot = i.face ? ballSpot() : null;
  const want = spot ? angTo(b, spot.x, spot.y) : i.look && far ? angTo(b, i.x, i.y) : null;
  if (screen) { if (far) faceTick(b, angTo(b, i.x, i.y), dt); }
  else if (want === null) b.fa = null;
  else { if (b.fa === null && Math.hypot(b.vx, b.vy) > 1) b.fa = Math.atan2(b.vy, b.vx); faceTick(b, want, dt); }
  if (b.jumpT >= 0) { b.vx *= Math.exp(-dt*3); b.vy *= Math.exp(-dt*3); b.wx = undefined; b.wy = undefined; }
  else {
    let { x: ax, y: ay, m: am } = heldDir(i);
    if (screen) { ax = 0; ay = 0; }
    const top = C.PSPEED*b.speedK*am*(screen ? 1 : facingK(b, ax, ay)), sp0 = Math.hypot(b.vx, b.vy), tx = ax*top, ty = ay*top, dx = tx - b.vx, dy = ty - b.vy, dl = Math.hypot(dx, dy);
    b.wx = tx; b.wy = ty;
    const step = ((ax || ay) && top > sp0 + 0.01 ? C.ACC0*(1 - 0.6*clamp(sp0/top, 0, 1)) : C.DECEL)*b.accK*dt;
    if (dl <= step || dl < 1e-9) { b.vx = tx; b.vy = ty; } else { b.vx += dx/dl*step; b.vy += dy/dl*step; }
  }
  b.x = clamp(b.x + b.vx*dt, FLOOR.x0, FLOOR.x1); b.y = clamp(b.y + b.vy*dt, FLOOR.y0, FLOOR.y1); keepOffRim(b);
}
// The AI teammate without the ball. It spaces to the other side of the floor from the ball, behind the arc, and every
// few seconds moves to another spot there (MATE_SPOTS: the wing, the corner, the slot), at least MATE_ROOM ft from the
// ball. On a drive it drifts to the corner, or, with its defender gone to help, to the dunker spot by the baseline. It
// cuts to the rim when its defender has sagged off to watch the ball. A pass coming its way, it goes to meet.
const MATE_SAG = 6.5, MATE_SAG_T = 0.4;
const MATE_SPOTS = [{ x: 17, y: 17.75 }, { x: 22.5, y: 0.25 }, { x: 8, y: 24 }], MATE_ROOM = 12, MATE_MOVE = [2.5, 4.5];   // ft across from the middle, ft out from the rim
function mateSpot(dt) {
  const m = g.mate, side = Math.abs(P.x - 25) < 4 ? (T.x < 25 ? -1 : 1) : (P.x < 25 ? 1 : -1);
  const fP = frame(P), driving = fP.dist < 16 && -(P.vx*fP.u.x + P.vy*fP.u.y) > 6 && shot.state === "idle";
  if (driving) {
    const helped = Math.hypot(R.x - T.x, R.y - T.y) > 7 && Math.hypot(R.x - P.x, R.y - P.y) < 9;
    return helped ? { x: HOOP.x + side*7, y: HOOP.y + 1 } : { x: 25 + side*22.5, y: 5.5 };   // the dunker spot, or the corner
  }
  m.move -= dt;
  const at = k => ({ x: 25 + side*MATE_SPOTS[k].x, y: HOOP.y + MATE_SPOTS[k].y });
  if (m.move <= 0 || Math.hypot(at(m.spot || 0).x - P.x, at(m.spot || 0).y - P.y) < MATE_ROOM) {
    const options = [0, 1, 2].filter(k => k !== (m.spot || 0) && Math.hypot(at(k).x - P.x, at(k).y - P.y) >= MATE_ROOM);
    if (options.length) m.spot = options[Math.min(options.length - 1, Math.floor(pick()*options.length))];
    m.move = MATE_MOVE[0] + (MATE_MOVE[1] - MATE_MOVE[0])*pick();
  }
  return at(m.spot || 0);
}
function mateAI(dt, sawLoose) {
  const m = g.mate, b = g.ball;
  let tgt;
  // a pass coming: go to meet it, unless it leads them where they are cutting to
  if (b && b.phase === "pass" && b.to && m.cut) {
    const tc = { x: m.leg === 1 ? m.wx : m.cx, y: m.leg === 1 ? m.wy : m.cy };
    if (Math.hypot(b.to.x - tc.x, b.to.y - tc.y) > Math.hypot(T.x - tc.x, T.y - tc.y) + 1) m.cut = 0;
  }
  if (b && b.phase === "pass" && b.to && !m.cut) tgt = b.to;
  else if (sawLoose) tgt = readLanding();
  else if (g.flow.loose) tgt = { x: T.x, y: T.y };
  else {
    if (m.cd > 0) m.cd -= dt;
    // sagged: well off them and over toward the ball, looking at it, for a moment (MATE_SAG ft, MATE_SAG_T s)
    const fT = frame(T), sagged = Math.hypot(R.x - T.x, R.y - T.y) > MATE_SAG && Math.hypot(R.x - P.x, R.y - P.y) < Math.hypot(T.x - P.x, T.y - P.y) - 4;
    m.sag = sagged ? (m.sag || 0) + dt : 0;
    if (!m.cut && !(m.cd > 0) && m.sag >= MATE_SAG_T && fT.dist > 14 && ballFree() && shot.state === "idle") {
      // behind them: down toward the baseline first, then in to the rim
      m.cut = 2.2; m.leg = 1; const k = T.x < 25 ? -1 : 1; m.cx = HOOP.x + k*2.5; m.cy = HOOP.y + 2.5; m.wx = HOOP.x + k*clamp(Math.abs(T.x - 25) - 3, 8, 14); m.wy = HOOP.y + 6;
    }
    if (m.cut) {
      m.cut = Math.max(0, m.cut - dt);
      if (m.leg === 1 && Math.hypot(T.x - m.wx, T.y - m.wy) < 2.5) m.leg = 2;
      tgt = m.leg === 1 ? { x: m.wx, y: m.wy } : { x: m.cx, y: m.cy };
      if (!m.cut || (m.leg === 2 && Math.hypot(T.x - m.cx, T.y - m.cy) < 1)) { m.cut = 0; m.cd = 3.5; }
    }
    else tgt = mateSpot(dt);
  }
  m.tx = tgt.x; m.ty = tgt.y;                                          // where it is going, for whoever passes to it
  if (T.jumpT < 0) stepToward(T, tgt.x, tgt.y, C.PSPEED, C.PACC, dt);
  moveDef(T, dt); keepOffRim(T);
}
// The AI guarding the teammate: between its man and the rim, sagging toward the ball the further away it is. On a
// drive that has beaten the on-ball defender it steps up to help, as the rim protector does, and it goes for any pass
// it can get to first.
function manDefense(dt, sawLoose) {
  // it watches its man as the on-ball defender watches the ball: where they were a reaction time ago, carried on
  const tr = g.trailT; tr.push({ t: g.simT, x: T.x, y: T.y, vx: T.vx, vy: T.vy });
  while (tr.length > 2 && tr[1].t < g.simT - 0.7) tr.shift();
  const lag = defLag(); let s0 = tr[0]; for (let i = tr.length - 1; i >= 0; i--) if (tr[i].t <= g.simT - lag) { s0 = tr[i]; break; }
  const m = { x: s0.x + s0.vx*lag*0.8, y: s0.y + s0.vy*lag*0.8 };
  // A ball in the paint, on the dribble, pulls it further: a stunt, to slow the drive, from which it has to get back
  // when the ball goes out
  const fB = frame(P), paint = ballFree() && hold.state !== "pivot" && shot.state === "idle" ? clamp((13 - fB.dist)/5, 0, 1) : 0;
  const toBall = Math.hypot(P.x - m.x, P.y - m.y), help = Math.max(clamp((toBall - 12)/30, 0, 0.35), 0.5*paint), base = between(m, 3);
  let tx = base.x + (P.x - m.x)*help, ty = base.y + (P.y - m.y)*help, maxS = C.DSPEED, acc = C.DACC;
  const fP = frame(P), dP = fP.dist, drivingIn = -(P.vx*fP.u.x + P.vy*fP.u.y) >= SIT.SITU.DRIVE_SPEED;
  if (!R.mode && dP < 15 && drivingIn && ballFree()) {
    const beaten = params.defOn ? Math.hypot(D.x - HOOP.x, D.y - HOOP.y) - dP : 99;
    if (params.stepUp >= 100 || (params.stepUp > 0 && beaten > (50 - params.stepUp)/12.5)) R.mode = "up";
  }
  if (R.mode && (dP > 19 || !ballFree()) && shot.state === "idle") R.mode = null;
  if (paint > 0 && !R.mode) { maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; }
  if (R.mode === "up") { const k = clamp(dP - 4.5, 4, 10); tx = HOOP.x - fP.u.x*k; ty = HOOP.y - fP.u.y*k; maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; }
  const lane = laneRead(R);
  if (lane) { tx = lane.x; ty = lane.y; maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; }
  if (sawLoose) { const c = readLanding(); tx = c.x; ty = c.y; maxS = C.CLOSE_SPEED; acc = C.CLOSE_ACC; }
  else if (g.flow.loose) { tx = R.x; ty = R.y; }
  R.wide = false; R.boxing = false;
  aiFace(R, tx, ty, ballSpot(), dt);
  if (R.jumpT < 0) stepToward(R, tx, ty, maxS, acc, dt);
  moveDef(R, dt);
  const handUp = shot.state === "shooting" && Math.hypot(R.x - P.x, R.y - P.y) < 8 && shot.t >= params.react;
  R.hand = clamp(R.hand + clamp((handUp ? 1 : 0) - R.hand, -dt/0.15, dt/0.15), 0, 1);
  aiHand(R, dt, false);
}
// Is the way to a spot clear for a pass: no defender within 2.5 ft of the line, past the first few feet of it?
function laneOpen(to) {
  const ax = to.x - P.x, ay = to.y - P.y, al = ax*ax + ay*ay || 1;
  return defenders().every(d => { const t = clamp(((d.x - P.x)*ax + (d.y - P.y)*ay)/al, 0, 1); return Math.hypot(P.x + ax*t - d.x, P.y + ay*t - d.y) > 2.5 || t < 0.08; });
}

// ---------- The AI with the ball ----------
// Alone, playing both ends (params.bothEnds): when the other side has the ball, the AI plays its player and you guard
// them; two against two it plays whoever has the ball, its teammate passing back and forth with it, and watching
// (params.watch) it plays everyone. Your AI teammate with the ball is this too. It plays through the same input a person does: WASD, the cursor as the ball hand, the
// button, Shift and Space. So everything it does is a move you could make, and everything you can do on defense
// works on it. It looks at the floor every THINK s or so and carries on with what it decided in between; that, and a
// release a little off (params.aiMs, ms), is all that keeps it from playing perfectly. What it does:
//   triple threat   a moment to look, then a jumper if left open, a fake if crowded, or the ball goes on the floor
//   size up         a dribble to another spot, the ball on the hand away from you
//   drive           at your shoulder on one side, the ball outside. Past you, to the rim: a layup or a dunk, a floater
//                   over a defender in the way, or a euro round them. Cut off, it crosses over, pulls up or backs out
//   pull-up         a stop and a jumper; a fadeaway with you close, a step back first when you crowd it
//   post            a bigger body gets to the block, backs you down and turns into a hook, a drop step or a turnaround
// With a dead dribble it fakes once if you are close, then shoots. It shoots whatever it has with the clock nearly
// out, and gets out of the lane before three seconds.
// Two against two it passes too (see Two against two with the AI in the design doc): to a call, out of help, to a cut
// that has beaten its man, out of a stopped drive, a swing now and then, and when the ball has stuck.
const AO = {
  THINK: 0.22, LOOK: [0.35, 0.6],      // s between reads; s it looks from a triple threat before doing anything
  ROOM: [3.5, 5, 6.5],                 // ft it wants from the defender to take a jumper: inside 12 ft, mid-range, from three
  RANGE: 26,                           // ft: the furthest it shoots from, unless the clock says otherwise
  CLOCK: 2.5, LANE: 1.9,               // s left on the clock when it shoots what it has; s in the lane before it gets out
  CROSS: 2, DRIVE_T: 2.2,              // crossovers on one drive; s a drive gets before it backs out
  POST_K: 0.45, POST_T: 1.6,           // how readily a bigger body posts up; s it backs down before it turns
};
// own: s this player has had the ball; caught: it came to them by a pass (see Passing and teammates)
function aoFresh() { return { act: null, t: 0, think: 0, side: 1, err: 0, lean: null, rel: 0, cross: 0, fakes: 0, sx: 0, sy: 0, fin: null, look: AO.LOOK[0], why: null, own: 0, caught: false, used: false }; }
// A uniform 0 to 1 from the game's bell curve (the logistic fit to its distribution): the only draws are its.
const pick = () => 1/(1 + Math.exp(-1.702*gauss()));
function aiLeadInput() {
  const a = g.ao, fl = g.flow, f = frame(P);
  const i = { u: false, d: false, l: false, r: false, x: HOOP.x, y: HOOP.y, shot: false, gather: false, post: false, pass: false };
  const go = (dx, dy) => { const l = Math.hypot(dx, dy); if (l < 1e-6) return; dx /= l; dy /= l; i.r = dx > 0.38; i.l = dx < -0.38; i.d = dy > 0.38; i.u = dy < -0.38; };
  const toward = (x, y) => go(x - P.x, y - P.y);
  const hand = (fw, lat) => { i.x = P.x + f.u.x*fw + f.r.x*lat; i.y = P.y + f.u.y*fw + f.r.y*lat; };   // the cursor, in the rim's frame
  // the ball on the dribble, on side s (in the rim's frame) and kept off the defender: within a few feet of them it is
  // carried on the far side of the body from them, as a person would, so a reach finds an arm or the body first
  const keep = s => {
    const dx = P.x - D.x, dy = P.y - D.y, dl = Math.hypot(dx, dy);
    if (!params.defOn || dl > 7 || dl < 1e-6) return hand(1.2, s*2.6);
    const ex = dx/dl, ey = dy/dl, k = (-ey*f.r.x + ex*f.r.y) >= 0 ? 1 : -1, nx = -ey*k, ny = ex*k;   // n: across the line, on the rim frame's right
    i.x = P.x + ex*1.0 + nx*s*2.6; i.y = P.y + ey*1.0 + ny*s*2.6;
  };
  // where the teammate will be when a pass gets there, let go w s from now
  const lead = (w = 0) => {
    const k = w + Math.hypot(T.x - P.x, T.y - P.y)/C.CHEST_V, m = g.mate, x = T.x + T.vx*k, y = T.y + T.vy*k;
    if (!isHuman(T) && Math.hypot(x - T.x, y - T.y) > Math.hypot(m.tx - T.x, m.ty - T.y)) return { x: m.tx, y: m.ty };   // no further than where they are going
    return { x: clamp(x, FLOOR.x0, FLOOR.x1), y: clamp(y, FLOOR.y0, FLOOR.y1) };
  };
  // a tap: a chest pass. Through the wind-up the ball stays where it was, away from the defender; the eyes go to the
  // teammate as it is let go
  const guard = () => {
    if (hold.state === "none") return keep(drib.side);
    const dx = P.x - D.x, dy = P.y - D.y, dl = Math.hypot(dx, dy);
    if (params.defOn && dl > 1e-6) { i.x = P.x + dx/dl*2; i.y = P.y + dy/dl*2; }
  };
  // Will a pass let go w s from now get there? From where the ball is to where the teammate will be, clear of every
  // defender's body and hand by a little more than the reach they would take it from, where each will be (carried on
  // as they are going) when the ball gets past them, on the part of the way before the teammate's hands get to it: a
  // pass past an arm that is up is a pass that gets tipped.
  const through = (w = 0) => {
    const to = lead(w), b = hold.state === "none" ? dribbleBallPos() : heldBallPos(), ax = to.x - b.x, ay = to.y - b.y, al = ax*ax + ay*ay || 1, len = Math.sqrt(al);
    const end = 1 - RULES.CATCH_R*T.len/len;
    const clear = (x, y, room) => { const t = ((x - b.x)*ax + (y - b.y)*ay)/al; return t > end || Math.hypot(b.x + ax*clamp(t, 0, 1) - x, b.y + ay*clamp(t, 0, 1) - y) > room; };
    // where they will be as it goes by, carried on as they are going; and whoever guards the teammate, where they are
    // now and where they will be if they stay with them, as they will
    const off = (d, x, y, room) => {
      const k = Math.min(0.6, w + clamp(((x - b.x)*ax + (y - b.y)*ay)/al, 0, 1)*len/C.CHEST_V);
      return clear(x + d.vx*k, y + d.vy*k, room) && (d !== R || (clear(x, y, room) && clear(x + to.x - T.x, y + to.y - T.y, room)));
    };
    // and never past the face of a defender up close: the line from them to the ball moves too fast to trust
    const dx = D.x - P.x, dy = D.y - P.y, dl = Math.hypot(dx, dy);
    if (params.defOn && dl < 6 && (dx*ax + dy*ay)/(dl*len || 1) > Math.cos(0.5)) return false;
    return defenders().every(d => off(d, d.x, d.y, RULES.CATCH_R*d.len*C.PICK_K + 0.6) && (d.hx === undefined || off(d, d.hx, d.hy, C.STEAL_R + 0.5)));
  };
  const pass = why => { Object.assign(a, { act: "pass", why, t: 0 }); guard(); i.pass = true; return i; };
  const shoot = (why, lean = null) => {                                // up, aimed at the rim, leaning as asked while the legs load
    if (shot.cooldown > 0 || P.land > 0 || P.jumpT >= 0) return i;   // not yet: still coming down, or just caught it
    Object.assign(a, { act: "shoot", lean, why, err: Math.round(gauss()*params.aiMs) });
    i.x = HOOP.x; i.y = HOOP.y; i.shot = true; if (lean) go(lean.x, lean.y); return i;
  };
  // In a jump: let go on the line, or before the feet leave for a fake. A finish has no line: it goes when the hand is
  // over the rim (a dunk), once it is up and in close, or at the top.
  if (shot.state === "shooting") {
    if (a.lean) go(a.lean.x, a.lean.y);
    i.post = drib.post;
    const next = shot.t + TICK*1000;
    if (a.act === "fake") {                                            // and the ball comes down away from the defender
      i.shot = next < a.rel;
      if (!i.shot && params.defOn) { const dd = Math.hypot(D.x - P.x, D.y - P.y) || 1; i.x = P.x + (P.x - D.x)/dd*2; i.y = P.y + (P.y - D.y)/dd*2; }
      return i;
    }
    if (!shot.finish) { i.shot = next < shot.line + a.err; return i; }
    const b = airBall(), over = b.z >= C.DUNK_Z && Math.hypot(b.x - HOOP.x, b.y - HOOP.y) <= C.DUNK_BALL;
    const inside = f.dist <= 2.6 + a.err/100 && Math.hypot(shot.gx - HOOP.x, shot.gy - HOOP.y) > 4;   // come in to the rim from further out
    i.shot = !(shot.t >= C.LOAD + 60 && (over || inside || next >= idealMs() + a.err)); return i;
  }
  // The ball off the rim or loose: go where it will come down, and up for it when it is about to be in reach.
  const b0 = g.ball;
  if (fl.on && b0 && b0.path && P.up < 0 && (fl.loose || (b0.phase === "path" && b0.hitT !== null && b0.t >= b0.hitT + params.react/1000))) {
    const c = fl.loose ? looseTarget() : readLanding(); toward(c.x, c.y);
    if (fl.loose) {
      const soon = pathAt(b0, b0.t + 0.2), top = RULES.CATCH_Z + P.reachD;
      i.shot = Math.hypot(P.x - soon.x, P.y - soon.y) <= RULES.CATCH_R*P.len && soon.z > top && soon.z <= top + (SIT.SITU.HAND_JUMP + P.jumpD)*0.9;
    }
    return i;
  }
  if (!ballFree() || shot.state !== "idle" || P.up >= 0) return i;
  if (fl.on && fl.phase === "ft") { a.t += TICK; return a.t > 0.8 ? shoot("free throw") : i; }
  if (a.act === "pass") {                                              // winding up
    if (g.pass) { if (g.pass.t + TICK >= C.WIND - 1e-9) { const to = lead(); i.x = to.x; i.y = to.y; } else guard(); return i; }
    a.act = null;
  }
  if (a.act === "fake" || a.act === "shoot") { a.act = "held"; a.t = 0; a.think = 0.12; }   // came back down from a fake
  a.t += TICK; a.think -= TICK; a.own += TICK;
  const think = a.think <= 0; if (think) a.think = AO.THINK;
  if (a.act === "fake" && hold.state === "pivot") a.act = "held";
  const def = params.defOn, dd = def ? Math.hypot(D.x - P.x, D.y - P.y) : 99;
  const along = def ? (D.x - P.x)*f.u.x + (D.y - P.y)*f.u.y : -99, lat = def ? (D.x - P.x)*f.r.x + (D.y - P.y)*f.r.y : 0;
  const dAir = def && (D.jumpT >= 0 || D.land > 0);
  const dBit = dAir || (def && D.offT > 0 && dd < 6);                  // in the air, or off balance from a swipe: go by
  const away = Math.abs(lat) > 0.3 ? -Math.sign(lat) : drib.side;    // the side of the body away from the defender
  const three = isThree(P), clock = fl.on ? fl.clock : 99, vAlong = P.vx*f.u.x + P.vy*f.u.y;
  const size = def ? clamp(P.reachD - D.reachD, -1, 1) : 0;           // a taller shooter needs less room
  const room = (f.dist < 12 ? AO.ROOM[0] : three ? AO.ROOM[2] : AO.ROOM[1]) - 1.5*size;
  const closing = def ? Math.max(0, -((D.vx - P.vx)*(P.x - D.x) + (D.vy - P.vy)*(P.y - D.y))/(dd || 1)) : 0;   // ft/s the defender is coming at them
  const open = !def || (dd - 0.45*closing >= room && along > -1.5);
  const inRange = f.dist <= (three ? AO.RANGE : 22) && f.dist >= 8;
  const inFront = def && along > -0.3 && along < 9 && Math.abs(lat) < 3.2;
  const urgent = clock < AO.CLOCK;
  // a person's screen (see Screens and boxing out): their teammate set beside the defender, near enough to use
  // (once a screen: used, it is not used again until it is set again)
  if (!T.screen) a.used = false;
  const screened = params.mateOn && def && isHuman(T) && T.screen && !a.used && T.screenT >= 0.15 && Math.hypot(T.x - P.x, T.y - P.y) < 14 && Math.hypot(T.x - D.x, T.y - D.y) < 8;
  // Two against two, the teammate first. It gives the ball up to whoever calls for it with the way clear; when the
  // teammate's defender comes to help, to the open teammate (a kick-out, or a dump-off); to a cut that has beaten its
  // defender; now and then to a teammate open for a shot when it has nothing itself, or when it has held the ball a
  // while; and with its dribble dead.
  if (params.mateOn && canPass() && !urgent && !(fl.on && fl.phase === "ft")) {
    const fT = frame(T), mOpen = Math.hypot(R.x - T.x, R.y - T.y);
    const helped = Math.hypot(R.x - P.x, R.y - P.y) < 7 && mOpen > 7;  // their man has come to the ball
    // a cutter who has their defender behind them, further from the ball than they are
    const cutter = g.mate.cut > 0 && g.mate.leg === 2 && fT.dist < 13 && Math.hypot(R.x - P.x, R.y - P.y) > Math.hypot(T.x - P.x, T.y - P.y) + 1;
    const steps = hold.state === "steps";
    if (through(C.WIND)) {
      if (g.call > 0 && isHuman(T) && !steps) return pass("called for it");
      if (helped && !(f.dist <= 6 && !inFront)) return pass(f.dist < 14 ? "kick-out" : "help came");
      if (cutter) return pass("to the cutter");
      const cutOff = a.act === "drive" && inFront && along > 0.8 && dd < 5 && f.dist < 16;   // a drive that has been stopped
      if (!steps && think && cutOff && pick() < 0.5) return pass("cut off");
      const looked = hold.state === "pivot" && hold.live && a.act === "held" && a.t >= a.look;   // a look from the triple threat
      if (!steps && think && (a.own > 1.2 || looked) && (mOpen >= 4 || fT.dist >= 18) && fT.dist <= 25 && !(open && inRange) && pick() < (looked ? 0.35 : 0.2)) return pass("swing");
      if (!steps && think && a.own > 4 && clock > 4 && pick() < 0.4) return pass("moving it");
      if (hold.state === "pivot" && !hold.live && a.t > 0.25 && mOpen > 4) return pass("dead dribble");
    }
  }
  // The held ball: from a triple threat, read and go; with the dribble dead, fake once and shoot. Off a catch it is
  // quicker: a shot if it is open, or by a defender running out at it.
  if (hold.state === "pivot") {
    if (def) { i.x = P.x + (P.x - D.x)/(dd || 1)*2; i.y = P.y + (P.y - D.y)/(dd || 1)*2; }   // the ball turned away from the defender
    const clear = !(inFront && along > 0 && dd < 3) || !hold.live;
    if (f.dist <= C.NEAR0 + 1 && P.y > HOOP.y + 1.5 && clear) { if (a.act !== "held") Object.assign(a, { act: "held", t: 0 }); return a.t > 0.12 ? shoot("put-back") : i; }   // in close: straight back up
    if ((P.y <= HOOP.y + 1.5 || (f.dist <= C.NEAR0 + 1 && !clear)) && hold.live) {   // behind the rim, or covered up under it: out in front first
      i.gather = true; Object.assign(a, { act: "size", t: 0, sx: HOOP.x + (P.x >= HOOP.x ? 6 : -6), sy: HOOP.y + 8 }); return i;
    }
    if (hold.live) {
      if (a.act !== "held") Object.assign(a, { act: "held", t: 0, look: a.caught ? 0.12 : AO.LOOK[0] + (AO.LOOK[1] - AO.LOOK[0])*pick() });
      if (urgent && f.dist < 30) return shoot("clock");
      if (dBit && a.t > 0.05) { i.gather = true; Object.assign(a, { act: "drive", t: 0, side: away, cross: 0, fin: null, why: dAir ? null : "past a swipe" }); keep(away); return i; }   // they bit: go by
      if (screened && a.t > 0.1) { a.caught = false; i.gather = true; Object.assign(a, { act: "screen", t: 0, why: "off the screen" }); keep(away); return i; }   // the ball on the floor, to use it
      if (a.t < a.look || !think) return i;
      if (open && inRange && pick() < (a.caught ? 0.85 : 0.7)) return shoot(a.caught ? "catch and shoot" : "open, held");
      if (a.caught && def && closing > 4 && dd < 10 && pick() < 0.8) {   // a closeout coming hard: by it
        a.caught = false; i.gather = true; Object.assign(a, { act: "drive", t: 0, side: away, cross: 0, fin: null, why: "closeout" }); keep(away); return i;
      }
      a.caught = false;
      if (def && dd < C.BITE_R + 0.4 && !dAir && a.fakes < 1 && f.dist >= 9 && f.dist < AO.RANGE && pick() < 0.4) return fake();
      i.gather = true;                                                 // the ball on the floor, to the side it is going
      choose(); if (a.act === "drive") keep(a.side); else keep(away); return i;
    }
    if (a.t < 0.25) return i;
    if (def && dd < 3 && !dAir && a.fakes < 1 && f.dist >= 9 && pick() < 0.6) return fake();
    return shoot("dead dribble");
  }
  function fake() { a.fakes++; Object.assign(a, { act: "fake", lean: null, rel: 70 + 40*pick() }); i.x = HOOP.x; i.y = HOOP.y; i.shot = true; return i; }
  // Gather steps: the first at the rim, the second round whoever is in the way (a euro), then up.
  if (hold.state === "steps") {
    if (a.caught && f.dist > 12) return i;                            // caught on the move, out of range: a jump stop, then read
    let dir = f.u;
    if (hold.step === 2 && a.fin === "euro") { const k = Math.cos(0.8), s = Math.sin(0.8)*a.side; dir = { x: f.u.x*k + f.r.x*s, y: f.u.y*k + f.r.y*s }; }
    hand(0.5, a.side*1.5);
    if (hold.step === 2 && hold.t >= C.STEP_T) return shoot(a.fin === "drop" ? "drop step" : "euro");
    go(dir.x, dir.y); return i;
  }
  // On the dribble. Whatever the plan, some things come first: the clock, and the lane.
  if (urgent && a.act !== "pull" && a.act !== "shoot") Object.assign(a, { act: "pull", t: 0, lean: null });
  if (fl.on && fl.lane > AO.LANE && a.act !== "drive") {
    if (f.dist <= 10) { i.post = drib.post; return shoot("lane"); }
    if (a.act !== "back") Object.assign(a, { act: "back", t: 0 });
  }
  // a screen to use: anything but a shot, a drive that has already got by, or one under way
  if (screened && (!a.act || ["held", "size", "back"].includes(a.act) || (a.act === "drive" && along > 0.5))) Object.assign(a, { act: "screen", t: 0, why: "off the screen" });
  if (!a.act || a.act === "held") choose();
  if (dBit && (a.act === "size" || a.act === "back")) Object.assign(a, { act: "drive", t: 0, side: away, cross: 0, fin: null, why: dAir ? null : "past a swipe" });   // in the air, or reaching: go by
  keep(away);                                                          // the ball on the outside hand, away from the defender
  switch (a.act) {
    case "size": {                                                     // to a spot, then decide again
      toward(a.sx, a.sy);
      if (Math.hypot(a.sx - P.x, a.sy - P.y) < 1.5 || a.t > 1.2) choose();
      else if (think && open && inRange && pick() < 0.3) Object.assign(a, { act: "pull", t: 0, lean: null, why: "open, sizing up" });
      break;
    }
    case "screen": {                                                   // round the screener, on the side away from the defender, then go
      if (!T.screen) { a.act = null; break; }
      const sx = T.x - D.x, sy = T.y - D.y, sl = Math.hypot(sx, sy) || 1, k = bodyR(T) + bodyR(P) + 0.4;
      const wx = T.x + sx/sl*k, wy = T.y + sy/sl*k;                   // just past the screener's far shoulder, with them between you and the defender
      toward(wx, wy);
      const by = Math.hypot(wx - P.x, wy - P.y) < 1.6 || f.dist < frame(T).dist - 1.5;
      if (by || a.t > 1.8) Object.assign(a, { act: "drive", t: 0, side: lat >= 0 ? -1 : 1, cross: 0, fin: null, why: "off the screen", used: true });
      else if (think && open && inRange && a.t > 0.3 && pick() < 0.35) Object.assign(a, { act: "pull", t: 0, lean: null, why: "off the screen", used: true });
      break;
    }
    case "back": {                                                     // back out to the arc and start over
      const k = 22/Math.max(f.dist, 1); toward(HOOP.x + (P.x - HOOP.x)*k, HOOP.y + (P.y - HOOP.y)*k);
      if (a.t > 0.6) { a.act = null; a.t = 0; }
      break;
    }
    case "step": {                                                     // a step back off a defender in your face, then up
      go(P.x - D.x, P.y - D.y);
      if (a.t > 0.28) Object.assign(a, { act: "pull", t: 0, lean: null });
      break;
    }
    case "pull": {                                                     // stop, then up: no keys as the legs load is a pull-up
      if (vAlong < SIT.SITU.DRIVE_SPEED - 0.5 || a.t > 0.3) return shoot(urgent ? "clock" : a.why || "pull-up", def && dd < 3 && f.dist > 10 ? { x: -f.u.x, y: -f.u.y } : null);
      break;
    }
    case "drive": {
      keep(a.side);
      // the shot blocker, where there is one: between the handler and the rim, near it
      const big = params.rimOn && (R.rim || params.mateOn) && Math.hypot(R.x - HOOP.x, R.y - HOOP.y) < 8 && Math.hypot(R.x - P.x, R.y - P.y) < f.dist;
      // two against two, the help waiting at the rim: the ball to the one they left
      if (big && !R.rim && f.dist <= 15 && canPass() && through(C.WIND) && pick() < 0.7) return pass(f.dist <= 8 ? "dump-off" : "help came");
      if (inFront && along > 0.8) toward(D.x + f.r.x*a.side*2.6 + f.u.x*0.8, D.y + f.r.y*a.side*2.6 + f.u.y*0.8);   // at their shoulder
      else toward(HOOP.x + f.r.x*a.side*1.2, HOOP.y + f.r.y*a.side*1.2);
      const blocked = (inFront && along > 0.8 && dd < 5) || big;
      if (vAlong >= SIT.SITU.DRIVE_SPEED) {
        if (f.dist <= 7 && !(inFront && along > 0.8 && dd < 2.5)) return shoot("at the rim");   // a layup, or a dunk
        if (f.dist <= 9 && Math.hypot(P.vx, P.vy) > params.layupSpeed*P.speedK - 0.5) { i.u = i.d = i.l = i.r = false; break; }   // under control first
        if (blocked && f.dist <= 12.5 && f.dist >= 8) {
          if (!a.fin && params.mateOn && canPass() && through(C.WIND) && pick() < 0.5) return pass("kick-out");   // two against two: out, rather than over them
          if (!a.fin) a.fin = Math.hypot(P.vx, P.vy) >= C.GATHER_SPEED + 1 && f.dist >= 9.5 && pick() < 0.4 ? "euro" : "floater";
          if (a.fin === "floater") return shoot("floater");
          if (a.fin === "euro" && f.dist <= 11) { a.side = inFront ? -Math.sign(lat) || a.side : a.side; i.gather = true; return i; }
        }
      }
      if (!think || a.t < 0.35) break;
      if (open && inRange && f.dist <= 21 && pick() < 0.2) { Object.assign(a, { act: "pull", t: 0, lean: null, why: "open, driving" }); break; }
      const stalled = inFront && dd < 2.9 && vAlong < 2.5;
      if (stalled || a.t > AO.DRIVE_T) {
        // cut off: the other way if they have overplayed this one, a jumper if there is room for one, else out and again
        const over = lat*a.side > 0.4;
        if (stalled && over && a.cross < AO.CROSS && pick() < 0.7) Object.assign(a, { side: -a.side, cross: a.cross + 1, t: 0.2 });   // crossover: the ball and the drive go the other way
        else if (f.dist <= 20 && f.dist >= 8 && (dd >= room - 1.5 || pick() < 0.3)) Object.assign(a, { act: dd < 3 ? "step" : "pull", t: 0, lean: null, why: dd < 3 ? "step back" : "cut off" });
        else Object.assign(a, { act: "back", t: 0 });
      }
      break;
    }
    case "post": {
      if (!a.fin) {                                                    // getting to the block
        toward(a.sx, a.sy);
        if (Math.hypot(a.sx - P.x, a.sy - P.y) < 2 || a.t > 1.8) Object.assign(a, { fin: "back", t: 0 });
        break;
      }
      i.post = true;
      if (drib.post) { hand(0.6, away*1.8); toward(HOOP.x, HOOP.y); }   // back down, the ball on the far hip
      if (!think || a.t < 0.5) break;
      if (f.dist <= 8.5 || a.t > AO.POST_T || (def && dd > 4)) {
        if (f.dist <= C.HOOK_RANGE && !inFront) return shoot("post, turned");   // turned them: up from where they are
        if (f.dist <= C.HOOK_RANGE && pick() < 0.35) { a.side = drib.side; a.fin = "drop"; i.gather = true; return i; }   // drop step
        return shoot("post");                                          // a hook in close, a turnaround further out
      }
      break;
    }
  }
  return i;
  // What next, with the ball on the floor or about to be: a jumper if there is room, a post-up for a bigger body,
  // a drive at a shoulder, or another spot to look from.
  function choose() {
    const r = pick(), bigger = def ? clamp((P.reachD - D.reachD)/0.5 + (P.m - D.m)/0.3, -1, 2) : 0;
    const post = bigger > 0.5 && f.dist > 10 ? AO.POST_K : 0.06;
    a.t = 0; a.fin = null; a.cross = 0; a.why = null;
    if (open && inRange && r < 0.4) Object.assign(a, { act: "pull", lean: null, why: "open" });
    else if (def && r >= 0.4 && r < 0.4 + post) {
      const sx = HOOP.x + (P.x >= HOOP.x ? 1 : -1)*8, sy = HOOP.y + 8.5;
      Object.assign(a, { act: "post", sx, sy });
    } else if (r < (params.mateOn ? 0.62 : 0.9) || !def) Object.assign(a, { act: "drive", side: pick() < 0.7 ? away : -away });   // two against two, more often a look first
    else {
      const ang = Math.atan2(P.x - HOOP.x, P.y - HOOP.y) + (pick() - 0.5)*1.4, d = 19 + 4*pick();
      Object.assign(a, { act: "size", sx: clamp(HOOP.x + Math.sin(clamp(ang, -1.3, 1.3))*d, 3, 47), sy: HOOP.y + Math.cos(clamp(ang, -1.3, 1.3))*d });
    }
  }
}

// ---------- Rules: score, shot clock, possessions ----------
// Blow the whistle: play stops for a moment, then `next` happens: "change" (the other side's ball), "keep" (same
// side, from the top), "ft" (free throws) or "over".
// Three seconds. The ball handler may not stay in the lane longer than THREE_SEC with the ball. The count runs while
// they have it in the lane, stops while they are going up (a pump fake does not reset it), and starts again when they
// step out (their center leaves the paint), when a shot is let go, and with every new possession. A move to the
// basket is allowed to finish: driving at the rim, or on gather steps, the call waits, and comes if they stop in there.
function laneTick(dt) {
  const fl = g.flow, L = RULES.LANE;
  if (shot.state === "shooting") return;
  if (!(P.x > L.x0 && P.x < L.x1 && P.y < L.y1) || !ballFree()) { fl.lane = 0; return; }
  fl.lane += dt;
  if (fl.lane < RULES.THREE_SEC) return;
  const f = frame(P);
  if (hold.state === "steps" || (hold.state === "none" && P.vx*f.u.x + P.vy*f.u.y >= SIT.SITU.DRIVE_SPEED)) return;
  stats.to++; g.statsSeq++;
  drib.lastMove = "Three seconds in the lane"; refCall("Three seconds", `${fl.lane.toFixed(1)} s in the lane without driving or gathering`, P.side);
  g.fx.push({ kind: "text", text: "Three seconds", t: 0, x: P.x, y: P.y });
  whistle("Three seconds", "change");
}
function whistle(why, next, pause = RULES.DEAD_T) {
  const fl = g.flow;
  if (!inPlay()) return;
  Object.assign(fl, { phase: "dead", t: pause, why, next, loose: false });
  if (shot.state === "shooting") shot.state = "idle";
  P.vx = 0; P.vy = 0;
}
function addPoints(n) {
  const fl = g.flow;
  fl.score[fl.offense] += n;
  if (fl.score[fl.offense] >= RULES.TARGET) { fl.winner = fl.offense; return true; }
  return false;
}
// A shot's result is known: it went in, or it is coming down off the rim, the glass or a hand.
// blocked: a defender touched it last, whether they blocked it or only tipped it.
function shotDecided(made, blocked) {
  const fl = g.flow;
  if (fl.phase === "ft") {
    const won = made && addPoints(1);
    fl.ft--;
    if (won) whistle("Game", "over");
    else if (fl.ft > 0) whistle(made ? "Good" : "No good", "ft", RULES.FT_GAP);
    else whistle(made ? "Good" : "No good", "change");               // no rebound off the last one yet: the other side takes it
  } else if (made) {
    if (addPoints(fl.value)) whistle("Game", "over");
    else if (fl.fouled) { fl.ft = 1; whistle("And one", "ft"); }
    else whistle("Score", "change");
  } else if (fl.fouled) { fl.ft = fl.value; whistle("Foul", "ft"); }
  else { fl.loose = true; fl.looseT = 0; fl.lastTouch = blocked ? "d" : "o"; fl.looseFrom = "shot"; }
}
// Boxing out the shooter once the ball is gone: on the line from the rim to them, close enough to be in contact, and
// never giving ground toward the rim to do it. Holding the spot is what keeps them off it (see moveDef).
function boxOut() {
  const nx0 = P.x - HOOP.x, ny0 = P.y - HOOP.y, dP = Math.hypot(nx0, ny0) || 1, nx = nx0/dP, ny = ny0/dP;
  const along = (D.x - HOOP.x)*nx + (D.y - HOOP.y)*ny;
  const k = Math.max(2.5, Math.min(along, dP - C.BOX_GAP));
  return { x: HOOP.x + nx*k, y: HOOP.y + ny*k };
}
// A screen in the way (see Screens and boxing out). The AI runs into it like anyone, and sees it a reaction time after
// it touched it: then it goes round, over the top (the side away from the rim) against a handler in range, or under
// (between the screener and the rim) against one further out, and back on its way once past. Its own man's screen
// is not in its way: it stays with them.
function aroundScreen(d, tx, ty, dt) {
  const s = params.mateOn && T.screen && d === D ? T : null;             // the teammate's screen, for the handler's defender
  if (!s) { d.scrT = 0; d.way = 0; return { x: tx, y: ty }; }
  const gap = bodyR(d) + bodyR(s), ds = Math.hypot(d.x - s.x, d.y - s.y);
  if (ds < gap + 0.35) d.scrT = (d.scrT || 0) + dt;
  else if (ds > gap + 2.5) { d.scrT = 0; d.way = 0; }
  if ((d.scrT || 0) < params.react/1000) return { x: tx, y: ty };
  const ax = tx - d.x, ay = ty - d.y, al = Math.hypot(ax, ay) || 1, along = ((s.x - d.x)*ax + (s.y - d.y)*ay)/al;
  const across = Math.abs((s.x - d.x)*ay - (s.y - d.y)*ax)/al;
  if (along < -0.2 || along > al + gap || across > gap + 0.3) return { x: tx, y: ty };   // past it, or it is not in the way
  // across the line from the screener to where it is going: one side away from the rim, the other toward it
  const ux = tx - s.x, uy = ty - s.y, ul = Math.hypot(ux, uy) || 1, nx = -uy/ul, ny = ux/ul;
  if (!d.way) {
    const top = (nx*(s.x - HOOP.x) + ny*(s.y - HOOP.y)) >= 0 ? 1 : -1;
    d.way = frame(P).dist < 25.5 ? top : -top;                         // over the top, or under it
  }
  const k = gap + C.SCREEN_ROOM;
  return { x: s.x + nx*d.way*k + ux/ul*0.5, y: s.y + ny*d.way*k + uy/ul*0.5 };
}
// Where the AI thinks a ball coming off the rim will come down: the flight it saw a reaction time ago, carried on as
// a plain arc to reaching height. It can't know about the next bounce until it sees it, so a ball rattling on the
// rim keeps changing its mind.
function readLanding() {
  const b = g.ball, t = Math.max(0, b.t - params.react/1000), p1 = pathAt(b, t), p0 = pathAt(b, Math.max(0, t - 0.03));
  const dt = p1.t - p0.t || 0.01, vx = (p1.x - p0.x)/dt, vy = (p1.y - p0.y)/dt, vz = (p1.z - p0.z)/dt, G = 32.2, z0 = p1.z - RULES.CATCH_Z;
  // time until it is down to reaching height: the later root of z0 + vz*s - G/2*s² = 0, or a moment on if it already is
  const disc = vz*vz + 2*G*z0, s = z0 > 0 && disc >= 0 ? (vz + Math.sqrt(disc))/G : 0.15;
  return { x: clamp(p1.x + vx*s, FLOOR.x0, FLOOR.x1), y: clamp(p1.y + vy*s, FLOOR.y0, FLOOR.y1) };
}
// Against a post-up: on the line from the rim to the handler, in contact with their back, leaning in a little. Pressed
// together, wanting to be no further back than that is holding ground (see Bodies meeting).
function postDefense(at, gap = C.BOX_GAP - 0.1) {
  const nx0 = at.x - HOOP.x, ny0 = at.y - HOOP.y, dP = Math.hypot(nx0, ny0) || 1, k = Math.max(2.5, dP - gap);
  return { x: HOOP.x + nx0/dP*k, y: HOOP.y + ny0/dP*k };
}
// Where a loose ball can first be caught: the spot it comes down to reaching height, or where it is now.
function looseTarget() {
  const b = g.ball, p = b.path;
  for (let i = 0; i < p.length; i++) if (p[i].t >= b.t && p[i].z <= RULES.CATCH_Z) return p[i];
  return p[p.length - 1];
}
// A loose ball goes to whoever gets a hand to it first. Out of bounds, it goes against the side that touched it last.
function looseTick() {
  const fl = g.flow, b = g.ball, bp = pathPoint(b), K = RULES.COURT;
  const out = bp.x < K.x0 || bp.x > K.x1 || bp.y < K.y0 || bp.y > K.y1;
  if (out || b.t > b.endT + RULES.REST_T) {
    g.fx.push({ kind: "text", text: out ? "Out of bounds" : "Dead ball", t: 0 });
    whistle(out ? "Out of bounds" : "Dead ball", fl.lastTouch === "o" ? "change" : "keep");
    return;
  }
  fl.looseT += TICK;
  // Whoever's reach it comes into first has it: within arm's length of the body, and no higher than their hands,
  // which a jump raises. So of two players under the ball, the one in the air at the right moment takes it first.
  let best = null;
  for (const body of [P, ...(params.mateOn ? [T] : []), ...defenders()]) {
    if (b.toucher && body === g[b.toucher] && b.t < b.touchT + RULES.TOUCH_LOCK) continue;   // they batted it; they haven't got hold of it
    if (body === P && P.up >= 0) continue;                             // still coming down from their own shot
    const reach = RULES.CATCH_Z + body.reachD + (SIT.SITU.HAND_JUMP + body.jumpD)*body.h, d = Math.hypot(body.x - bp.x, body.y - bp.y);
    if (bp.z <= reach && d <= RULES.CATCH_R*body.len && (!best || d < best.d)) best = { body, d };
  }
  // the AI's defenders go up for it when it is about to come within a jump's reach
  for (const body of defenders()) {
    if (isHuman(body) || body.jumpT >= 0 || body.land > 0 || fl.looseT < params.react/1000) continue;
    const soon = pathAt(b, b.t + 0.2);
    const top = RULES.CATCH_Z + body.reachD;
    if (Math.hypot(body.x - soon.x, body.y - soon.y) <= RULES.CATCH_R*body.len && soon.z > top && soon.z <= top + (SIT.SITU.HAND_JUMP + body.jumpD)*0.9) body.jumpT = 0;
  }
  if (!best) return;
  if (best.body === P || best.body === T) {                            // the offense has it back: play on, with a fresh clock after a shot
    if (best.body === T) { swapBodies(P, T); swapBodies(D, R); seen.length = 0; g.trailT.length = 0; }
    const pass = fl.looseFrom === "pass" || fl.looseFrom === "steal";
    fl.loose = false; if (!pass) fl.clock = RULES.SHOT_CLOCK; g.ball = null; shot.cooldown = 0.25; R.mode = null; D.mode = null;
    Object.assign(g.ao, aoFresh()); g.aiPrev = { shot: false, gather: false, pass: false };
    tripleThreat();                                                    // caught, not dribbled: the dribble is still there
    fl.lane = 0;                                                       // a new count, with the ball back
    drib.lastMove = pass ? "Recovered" : "Offensive rebound";
    g.fx.push({ kind: "text", text: drib.lastMove, t: 0, x: P.x, y: P.y });
  } else {
    g.fx.push({ kind: "text", text: "Rebound", t: 0, x: best.body.x, y: best.body.y });
    if (fl.looseFrom === "steal") { stats.to++; refCall("Stolen", "the defense got to the ball it knocked loose", best.body.side); whistle("Stolen", "change"); }
    else whistle(fl.lastTouch === "d" ? "Block recovered" : "Defensive rebound", "change");
  }
}
// Two against two, a new possession: the side with the ball's own player has it, and each defender has their man.
function seat() {
  if (!params.mateOn) return;
  const off = turns() ? g.flow.offense : 0, reset = (o, n) => { for (const k of Object.keys(o)) delete o[k]; Object.assign(o, n); };
  reset(P, makeOff(0, 0, off, true)); reset(T, makeOff(0, 0, off, false));
  reset(D, makeDef(0, 0, 1 - off, true)); reset(R, makeDef(0, 0, 1 - off, false));
  fitBodies();
}
// Where a man defender stands off the ball when play starts: between their man and the rim.
const between = (b, k) => { const dx = HOOP.x - b.x, dy = HOOP.y - b.y, dl = Math.hypot(dx, dy) || 1; return { x: b.x + dx/dl*k, y: b.y + dy/dl*k }; };
// Put everyone in place with the ball in the handler's hands and nothing in progress. t: the teammate's spot, two
// against two; its defender starts between them and the rim, unless r says otherwise.
function place(p, d, r, t = { x: 41, y: 23 }, rFixed = false) {
  if (params.mateOn) {
    Object.assign(T, { x: t.x, y: t.y, vx: 0, vy: 0, h: 0, jumpT: -1, land: 0, up: -1 });
    if (!rFixed) r = between(t, 3.5);
  }
  Object.assign(P, { x: p.x, y: p.y, vx: 0, vy: 0, h: 0, jumpT: -1, land: 0, up: -1 });
  Object.assign(D, { x: d.x, y: d.y, vx: 0, vy: 0, hand: 0, h: 0, jumpT: -1, jumpAt: null, land: 0, shade: 0, threat: 0, sawPrev: false,
                     hx: d.x, hy: d.y + 0.85, hvx: 0, hvy: 0, reach: null, reachCd: 0, openT: 0, gambled: false, foulT: 0 });
  Object.assign(R, { x: r.x, y: r.y, vx: 0, vy: 0, hand: 0, h: 0, jumpT: -1, jumpAt: null, land: 0, mode: null, sawPrev: false,
                     hx: r.x, hy: r.y + 0.85, hvx: 0, hvy: 0, reach: null, reachCd: 0, openT: 0, gambled: false });
  for (const b of [P, T, D, R]) Object.assign(b, STANCE());          // facing is picked up afresh
  Object.assign(shot, { state: "idle", kind: "jumper", t: 0, note: "", cooldown: 0.4, shift: 0 });
  Object.assign(hold, { state: "none", fakeT: 0, prints: [], live: false });
  Object.assign(drib, { phase: 0, side: 1, from: { x: 0.9, y: 0 }, to: { x: 0.9, y: 0 }, len: 0.9, hold: 0, crossing: false });
  g.ball = null; g.meterFlash = null; seen.length = 0; g.carry = null; g.flow.lane = 0;
  g.pass = null; g.call = 0; Object.assign(g.mate, { cut: 0, cd: 0, move: MATE_MOVE[0], spot: 0, tx: T.x, ty: T.y, sag: 0 }); g.trailT.length = 0;
  g.aiPrev = { shot: false, gather: false, pass: false }; Object.assign(g.ao, aoFresh());
}
function checkBall() {
  seat();
  place(RULES.CHECK, { x: RULES.CHECK.x, y: RULES.CHECK.y - params.sag }, { x: 25, y: 8.5 });
  Object.assign(g.flow, { phase: "live", t: 0, next: null, why: "", clock: RULES.SHOT_CLOCK, loose: false, fouled: false, ft: 0, grace: RULES.GRACE });
  tripleThreat();
}
// Free throws: the shooter at the line, the defenders outside the lane, more than 8 ft away so every one is a clean look.
function freeThrows() {
  place({ x: HOOP.x, y: HOOP.y + RULES.FT_LINE }, { x: 19, y: 13 }, { x: 31, y: 13 }, { x: 36, y: 17 }, true);
  Object.assign(g.flow, { phase: "ft", t: 0, next: null, why: "", loose: false, fouled: false });
}
// A dead ball: nobody moves, the ball finishes what it was doing, and when the pause is up the next thing happens.
function deadTick(dt) {
  const fl = g.flow;
  g.simT += dt;
  P.vx = 0; P.vy = 0;
  if (P.up >= 0) jumpMove(dt);                                         // whoever was in the air comes down
  for (const d of [D, R, T]) { d.vx = 0; d.vy = 0; }
  if (T.jumpT >= 0) offJump(T, dt);
  tickBall(dt);
  if (fl.phase !== "dead") return;
  fl.t -= dt;
  if (fl.t > 0) return;
  if (fl.next === "over") { fl.phase = "over"; return; }
  if (fl.next === "ft") { freeThrows(); return; }
  if (fl.next === "change") { fl.offense = 1 - fl.offense; fitBodies(); }
  checkBall();
}
function newGame() {
  resetStats(); g.ref = null;
  Object.assign(g.flow, { offense: 0, score: [0, 0], winner: null, value: 2, lastTouch: "o" }); fitBodies();
  checkBall();
}
// Switching the rules on starts a game. Switching them off goes back to the shot lab, from its usual starting spots.
function setRules(on) {
  g.flow.on = !!on;
  if (on) { newGame(); return; }
  resetStats();                                                         // the shot lab starts clean: no game's stats, last shot or last move
  Object.assign(g.flow, { phase: "live", loose: false, why: "", offense: 0, score: [0, 0], winner: null }); fitBodies();
  seat(); place({ x: 25, y: 26 }, { x: 25, y: 20 }, { x: 25, y: 9.5 }); shot.cooldown = 0;
}

// ---------- Preview: what would a shot from here be? ----------
function previewNow() {
  const f = frame(P), up = shot.state === "shooting", cxNow = up ? null : shotContext(), read = up ? null : cxNow.kind;
  const finish = up ? shot.finish : read === "layup", near = nearOf(finish, f.dist);
  // what the body will be doing in the air: settled once the feet have left, a forecast before that
  const av = up ? { x: shot.avx, y: shot.avy } : airVelocity(P.vx, P.vy, read === "jumper" && hold.state === "none");
  const v0 = up ? shot.gatherSpeed : Math.hypot(P.vx, P.vy);
  const quick = up ? shot.quick : read === "floater", line = up ? shot.line : lineFor(quick, av.x, av.y, f, near);
  const now = airBall(), dunk = up && canDunk(now);
  // the ball as it will be at the top of the jump, until the jump is past it
  const ball = up && shot.t >= idealMs() ? now : airBall(up ? P.lift : liftAt(v0));
  // out of the post: the turn still to come by the line, and all the turning there will have been
  const left = up ? squareNow() : squareNow(drib.faceA), toGo = Math.max(0, (line - (up ? shot.t : 0))/1000);
  const square = up && shot.t >= line ? left : Math.max(0, left - C.TURN*toGo), turned = (up ? shot.turned || 0 : 0) + (left - square);
  const o = { ball, av, v0, vp0: up ? shot.vPerpG : P.vx*f.r.x + P.vy*f.r.y, euro: up ? shot.euro : hold.state === "steps" ? hold.euro : 0,
              bump: up && shot.bump, finish, quick, line, hangMs: up ? Math.max(0, shot.t - idealMs()) : 0,
              hook: up ? shot.hook : !!cxNow.hook, square, turned };
  const s = shotAt(null, o);
  const cx = { kind: dunk ? "dunk" : near >= 0.5 ? "layup" : quick ? "floater" : "jumper", note: "", hook: o.hook, turnaround: s.turnIn > 0.3, clean: s.clean, air: s.air, line,
               shift: line - (quick ? C.FL_IDEAL : idealMs()), top: idealMs(), fade: near < 0.5 && !quick && fadeOf(av.x, av.y, f) };
  const live = { cx, f, con: s.con, sig: s.sig, near, quick, ball: now, three: isThree(up ? { x: shot.gx, y: shot.gy } : P) };
  if (dunk) {
    const met = dunkShot(now, handSpecs()).res;                         // nothing rolled: with the arms where they are now, it goes or it is met
    return { ...live, sig: { lat: 0, dep: 0, parts: [1, 0, 0, 0] }, v1: met.made ? 1 : 0, v2: met.blocked ? 1 : 0, block: met.blocked ? 1 : 0 };
  }
  // the ceiling with perfect input, and the same shot with this aim and what is being carried
  const best = liveRates("a", shotAt(null, { ...o, perfect: true }).inp, s.sc, liveZ()), mine = liveRates("b", s.inp, s.sc, liveZ(true));
  return { ...live, v1: best.make, v2: mine.make, block: mine.block };
}

// The live readout calls this as often as it likes. It reads the game and writes only to game.view.
function preview() { viewing = true; try { return previewNow(); } finally { viewing = false; } }

// ---------- Input ----------
// The button let go during a jump with the ball: in the air the ball goes; while the legs are still loading the jump
// is called off, and that is a pump fake.
function releaseNow() { if (shot.state !== "shooting") return; if (shot.t >= C.LOAD) letGo(); else pumpFake(); }
// One tick. An input is plain data: { u, d, l, r } movement keys held, { x, y } the cursor in court coordinates,
// shot (the mouse button is down), gather (Shift is down), post (Space is down). Presses and releases are read off the change since the
// last tick.
//   shot     pressed: with the ball, leave the floor; without it, go up for a loose ball.
//            let go: in the air, let the ball go; before the feet have left, a pump fake
//   gather   pick the dribble up, or put a ball that has not been dribbled yet on the floor
//   post     held, on the dribble: the post stance, back to the defender (see The post stance)
//   pass     the right button (see Passing): with the ball, a pass; off the ball, a call for it
// A controller's sticks add to that (see A controller): { mx, my } in place of the keys, a direction in court
// coordinates up to 1 long, where how far is how fast; { px, py } the direction a pass is aimed in, read as the ball
// leaves, in place of the cursor's spot; look, that the cursor is somewhere to face when off the ball.
// With one player, pass their input. With two, pass [side 0's input, side 1's input]: the side with the ball plays
// offense and the other controls the on-ball defender, for whom the press is a jump as well. Alone, playing both ends,
// the one input is the defender's while the AI has the ball. Two against two, each
// person plays their own body wherever the ball is, and the AI plays the rest.
function step(input) {
  const fl = g.flow, live = !fl.on || fl.phase === "live", ft = fl.on && fl.phase === "ft";
  const two = Array.isArray(input), ins = two ? input : watching() ? [null, null] : [input, null], side = P.side || 0, mine = ins[side];
  // the ball handler: a person, or their AI teammate when it has the ball
  const human = isHuman(P), off = human ? mine : aiLeadInput();
  keys.u = live && !!off.u; keys.d = live && !!off.d; keys.l = live && !!off.l; keys.r = live && !!off.r; keys.post = live && !!off.post;   // nobody moves at the line or on a dead ball
  mouse.x = off.x; mouse.y = off.y;
  setStick(keys, live ? off : null, "mx", "my"); setStick(mouse, off, "px", "py");   // a stick's movement, and the way its pass is aimed
  const was = human ? g.prev[side] : g.aiPrev, now = { shot: !!off.shot, gather: !!off.gather, pass: !!off.pass };
  // the check-ball grace lasts until the handler does anything: a step, a dribble, a shot or a fake, a pass, the post
  if (live && fl.on && fl.grace > 0 && (heldDir(keys).m || keys.post ||
      (now.shot && !was.shot) || (now.gather && !was.gather) || (now.pass && !was.pass))) fl.grace = 0;
  if (live && now.gather && !was.gather) gather();
  if (now.shot && !was.shot) { if (live && fl.on && !ballFree()) handlerJump(); else if (live || ft) takeOff(); }
  if ((live || ft) && !now.shot && was.shot) releaseNow();
  if (live && now.pass && !was.pass) passPress();
  if (!now.pass && was.pass) passRelease();
  if (human) g.prev[side] = now; else g.aiPrev = now;
  // a person whose teammate has the ball: off the ball. The left button jumps, the right one calls for it
  if (!human && mine) {
    const w = g.prev[side], n = { shot: !!mine.shot, gather: !!mine.gather, pass: !!mine.pass };
    Object.assign(g.offIn, { u: live && !!mine.u, d: live && !!mine.d, l: live && !!mine.l, r: live && !!mine.r, x: mine.x, y: mine.y, post: live && !!mine.post,
                             face: !!mine.gather, look: !!mine.look });   // gather, off the ball: face it; look: the cursor is a way to face
    setStick(g.offIn, live ? mine : null, "mx", "my");
    if (live && n.shot && !w.shot && T.jumpT < 0 && T.land <= 0) T.jumpT = 0;
    if (live && n.pass && !w.pass) { g.call = C.CALL_T; g.fx.push({ kind: "text", text: "Ball!", t: 0, x: T.x, y: T.y }); }
    g.prev[side] = n;
  }
  const def = ins[1 - side];                                          // alone, playing both ends: your input is the defender's while the AI has the ball
  if (def) {
    const dWas = g.prev[1 - side], dNow = { shot: !!def.shot, gather: !!def.gather, pass: !!def.pass };
    Object.assign(g.defIn, { u: live && !!def.u, d: live && !!def.d, l: live && !!def.l, r: live && !!def.r, x: def.x, y: def.y,
                             face: !!def.gather, post: live && !!def.post });   // Shift: face the ball; Space: box out
    setStick(g.defIn, live ? def : null, "mx", "my");
    const mineD = isHuman(D) ? D : params.mateOn && isHuman(R) ? R : null;
    if (mineD && live && dNow.shot && !dWas.shot) defenderJump(mineD);
    if (mineD && live && dNow.pass && !dWas.pass) swipe(mineD);       // the right button: a swipe (see The defender's hand)
    g.prev[1 - side] = dNow;
  }
  g.tick++;
  update(TICK);
}
// For keeping two copies of a game in step: a short fingerprint to compare, a copy to send, and a way to take one in.
function digest() {
  const r = v => Math.round(v*1000), fl = g.flow;
  return [g.tick, g.seed, r(P.x), r(P.y), r(D.x), r(D.y), r(R.x), r(R.y), r(T.x), r(T.y), fl.score[0], fl.score[1], fl.offense, fl.phase, shot.state, stats.fga].join(",");
}
// The copy is made by hand, not through JSON: rolling back takes one every time a guess about the other player
// turns out wrong, many times a second.
function copyOf(v) {
  if (v === null || typeof v !== "object" || fixed.has(v)) return v;
  if (Array.isArray(v)) { const a = new Array(v.length); for (let i = 0; i < v.length; i++) a[i] = copyOf(v[i]); return a; }
  const o = {};
  for (const k in v) { const x = v[k]; if (x !== undefined) o[k] = copyOf(x); }
  return o;
}
function snapshot() {
  const o = {};
  for (const k in g) if (k !== "view" && g[k] !== undefined) o[k] = copyOf(g[k]);
  return o;
}
// Takes a snapshot into this game in place, so anything holding on to its parts (the page does) still sees them.
function load(snap) {
  for (const k of Object.keys(snap)) {
    const a = g[k], b = snap[k];
    if (Array.isArray(a) && Array.isArray(b)) { a.length = 0; a.push(...b); }
    else if (a && b && typeof a === "object" && typeof b === "object" && !Array.isArray(a) && !Array.isArray(b)) { for (const kk of Object.keys(a)) delete a[kk]; Object.assign(a, b); }
    else g[k] = b;
  }
  if (g.ball && g.ball.path) fixed.add(g.ball.path);
  if (g.lastPhys) keep(g.lastPhys);
}
function setDefender(which, on) {
  params[which] = on;
  if (which === "defOn") Object.assign(D, { hand: 0, h: 0, jumpT: -1, land: 0, x: P.x, y: Math.max(5, P.y - 6), vx: 0, vy: 0 });
  else Object.assign(R, { hand: 0, h: 0, jumpT: -1, land: 0, x: 25, y: 9.5, vx: 0, vy: 0, mode: null });
}
// Two against two on or off. Either way it starts again: a new game under the rules, or the lab's starting spots.
function setMates(on) {
  params.mateOn = !!on;
  const reset = (o, n) => { for (const k of Object.keys(o)) delete o[k]; Object.assign(o, n); };
  if (!on) {
    reset(P, makeOff(25, 26, 0, true)); reset(T, makeOff(41, 23, 0, false));
    reset(D, makeDef(25, 20, 1, true)); reset(R, makeDef(25, 9.5, 1, false)); R.rim = true;
  } else { params.rimOn = true; R.rim = false; }
  fitBodies();
  if (g.flow.on) newGame(); else { seat(); place({ x: 25, y: 26 }, { x: 25, y: 20 }, { x: 25, y: 9.5 }); shot.cooldown = 0; }
}
function resetStats() { if (g.theirStats) Object.assign(g.theirStats, { fga: 0, fgm: 0, a3: 0, m3: 0, ar: 0, mr: 0, af: 0, mf: 0, fta: 0, ftm: 0, pts: 0, to: 0 }); Object.assign(g.stats, { fga: 0, fgm: 0, a3: 0, m3: 0, ar: 0, mr: 0, af: 0, mf: 0, fta: 0, ftm: 0, pts: 0, to: 0 }); drib.lastMove = ""; g.last = null; }

// Every export binds the game it was given before running.
// Playing both ends alone, on or off: a new game either way, if the rules are on.
function setBothEnds(on) { params.bothEnds = !!on; fitBodies(); if (g.flow.on) newGame(); }
// Watching: the AI plays every body, yours too (offline only). A new game, if the rules are on.
function setWatch(on) { params.watch = !!on; fitBodies(); if (g.flow.on) newGame(); }
const on = fn => (game, ...args) => { use(game); return fn(...args); };
return {
  C, HOOP, TICK, RULES, FADE_NAME, clamp, frame, footSpot, pathPoint, create,
  step: on(step), preview: on(preview), setDefender: on(setDefender), setMates: on(setMates), setBothEnds: on(setBothEnds), setWatch: on(setWatch), setFrame: on(setFrame), resetStats: on(resetStats), setRules: on(setRules), newGame: on(newGame),
  digest: on(digest), snapshot: on(snapshot), load: on(load), lastOdds: on(lastOdds), releaseOdds: on(releaseOdds), setReleaseHook,
  // read-only helpers for drawing and readouts
  shotContext: on(shotContext), handPositions: on(handPositions), bodyFrame: on(bodyFrame), shoulder: on(shoulder), stepFoot: on(stepFoot),
  dribbleBallPos: on(dribbleBallPos), heldBallPos: on(heldBallPos), ballFree: on(ballFree), tightness: on(tightness), airBall: on(airBall),
  bodyR,                                                               // how close a body's center can come, with its stance (see Bodies meeting)
};
})();
if (typeof module !== "undefined") module.exports = GAME_EXPORTS;
else window.GameLib = GAME_EXPORTS;
