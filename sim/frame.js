// Frames: a player is a body, three numbers (height, wingspan, weight), and everything a body decides follows from
// them. No ratings: two players differ in what their bodies let them get away with, never in hidden accuracy.
//
// Everything here is relative to the anchor frame (6'5", 80 in wingspan, 210 lb), which reproduces the game as it was
// before frames: the anchor's derived values are the constants the game already had, so a game of anchors plays
// exactly as before. Other frames move each value by how their body differs from the anchor's.
// Pure functions of plain numbers, so they can be tested and measured without the game.
// Units: inches and pounds in a frame; feet, ms and ratios out.

const FRAME = {
  ANCHOR: { h: 77, w: 80, lb: 210 },
  H: [69, 88],                    // 5'9" to 7'4"
  W_OVER: [-2, 8],                // wingspan, from 2 in shorter than height to 8 in longer
  LB: [160, 290],                 // and within LEAN_UNDER below to LEAN_OVER above the lean weight for the height
  LEAN_UNDER: 25, LEAN_OVER: 80,
  RELEASE_MS_PER_IN: 8,           // a jumper's release, later for every inch of height
  SPEED_PER_IN: 0.006, SPEED_PER_LB: 0.003,   // top speed lost per inch of height and per pound over lean, as a share
  ACC_PER_IN: 0.01, ACC_PER_LB: 0.004,        // acceleration, stopping and cutting likewise
};
// Ready-made bodies: the four the balance checks use, and the rim protector, who is always a big.
const PRESETS = {
  guard: { name: "Small guard", h: 72, w: 74, lb: 180 },
  wing:  { name: "Wing", h: 77, w: 80, lb: 210 },
  long:  { name: "Long wing", h: 80, w: 86, lb: 220 },
  big:   { name: "Big", h: 84, w: 89, lb: 255 },
};

const clampF = (v, a, b) => Math.max(a, Math.min(b, v));
const leanLb = h => 2.9*h - 18;                                    // the weight a body of this height carries lean
const reachIn = f => 0.62*f.h + 0.70*f.w;                          // standing reach, both arms straight up
const verticalIn = f => clampF(32 - 0.12*(f.lb - leanLb(f.h)) - 0.15*(f.h - 77), 22, 38);

// A frame inside the ranges: height first, then wingspan and weight within what that height allows.
function clampFrame(f) {
  const h = Math.round(clampF(+f.h || FRAME.ANCHOR.h, FRAME.H[0], FRAME.H[1]));
  const w = Math.round(clampF(+f.w || h + 3, h + FRAME.W_OVER[0], h + FRAME.W_OVER[1]));
  const lean = leanLb(h);
  const lb = Math.round(clampF(+f.lb || lean, Math.max(FRAME.LB[0], lean - FRAME.LEAN_UNDER), Math.min(FRAME.LB[1], lean + FRAME.LEAN_OVER)));
  return { h, w, lb };
}
// The limits a slider for this frame should offer: wingspan and weight depend on height.
function frameLimits(h) {
  const lean = leanLb(h);
  return { h: FRAME.H, w: [h + FRAME.W_OVER[0], h + FRAME.W_OVER[1]],
           lb: [Math.max(FRAME.LB[0], Math.round(lean - FRAME.LEAN_UNDER)), Math.min(FRAME.LB[1], Math.round(lean + FRAME.LEAN_OVER))] };
}

// What a body is: the numbers a person reads (reach, vertical, lean), and how far each mechanic sits from the anchor's.
//   reach, vertical   in: standing reach and vertical leap
//   dReach            ft more standing reach than the anchor (every reach height in the game moves by this)
//   jumpK             vertical, as a share of the anchor's (every jump height scales by it)
//   releaseMs         ms later than the anchor's jumper release (the top of the jump moves by this)
//   armK              arm length, as a share of the anchor's, from wingspan (reach for the ball, dribble, steal, block)
//   bounceK, rhythmK  dribble height (about waist height, so height), and how much slower its rhythm is (√ of that)
//   speedK, accK      top speed, and acceleration, stopping and cutting, as shares of the anchor's
//   massK             mass, as a share of the anchor's: contact
function derive(frame) {
  const f = clampFrame(frame), A = FRAME.ANCHOR;
  const over = Math.max(0, f.lb - leanLb(f.h)), overA = Math.max(0, A.lb - leanLb(A.h));   // carrying less than lean is no quicker
  const reach = reachIn(f), vertical = verticalIn(f);
  return {
    frame: f, reach, vertical, lean: leanLb(f.h),
    dReach: (reach - reachIn(A))/12,
    jumpK: vertical/verticalIn(A),
    releaseMs: FRAME.RELEASE_MS_PER_IN*(f.h - A.h),
    armK: f.w/A.w,
    bounceK: f.h/A.h, rhythmK: Math.sqrt(f.h/A.h),
    speedK: 1 - FRAME.SPEED_PER_IN*(f.h - A.h) - FRAME.SPEED_PER_LB*(over - overA),
    accK: 1 - FRAME.ACC_PER_IN*(f.h - A.h) - FRAME.ACC_PER_LB*(over - overA),
    massK: f.lb/A.lb,
  };
}
// derive() for the same three numbers again and again (every tick, for every body): kept, not worked out each time.
const known = new Map();
function body(frame) {
  const key = frame ? `${frame.h}|${frame.w}|${frame.lb}` : "anchor";
  let d = known.get(key);
  if (!d) { if (known.size > 64) known.clear(); d = derive(frame || FRAME.ANCHOR); known.set(key, d); }
  return d;
}
// For people: 6'5", +3 in, 210 lb.
const feetIn = inches => `${Math.floor(inches/12)}'${Math.round(inches % 12)}"`;
const describe = f => `${feetIn(f.h)}, ${f.w - f.h >= 0 ? "+" : "−"}${Math.abs(f.w - f.h)} in wingspan, ${f.lb} lb`;

const FRAME_EXPORTS = { FRAME, PRESETS, clampFrame, frameLimits, derive, body, leanLb, reachIn, verticalIn, feetIn, describe };
if (typeof module !== "undefined") module.exports = FRAME_EXPORTS;
else window.FrameLib = FRAME_EXPORTS;
