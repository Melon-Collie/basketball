// Golden traces for the C# ports of sim/frame.js (godot/Sim/BodyFrame.cs) and sim/situation.js (godot/Sim/Situation.cs).
// Runs every exported function over a broad, seeded set of inputs and writes what the JavaScript answered, so the
// C# tests can hold the port to the same numbers. No dependencies, no clock, no Math.random: two runs write the
// same files.
//   node tools/export-traces-bodies.js
// writes godot/Sim.Tests/Traces/bodies-*.json and situation-*.json.
const fs = require("fs"), path = require("path");
const FR = require("../sim/frame.js"), SIT = require("../sim/situation.js");
const OUT = path.join(__dirname, "..", "godot", "Sim.Tests", "Traces");
const RIM = { x: 25, y: 5.25 };

// mulberry32: a small seeded generator, one per file so adding cases to one file leaves the others as they were
function rng(seed) {
  let a = seed >>> 0;
  const next = () => { a = (a + 0x6D2B79F5) >>> 0; let t = a; t = Math.imul(t ^ (t >>> 15), t | 1); t ^= t + Math.imul(t ^ (t >>> 7), t | 61); return ((t ^ (t >>> 14)) >>> 0)/4294967296; };
  const R = {
    next,
    // inputs are kept to a few decimals: the files stay small and the cases readable, and it costs no coverage
    range: (lo, hi, dp = 3) => { const k = Math.pow(10, dp); return Math.round((lo + (hi - lo)*next())*k)/k; },
    int: (lo, hi) => lo + Math.floor(next()*(hi - lo + 1)),
    pick: list => list[Math.floor(next()*list.length)],
    chance: p => next() < p,
  };
  return R;
}
function write(name, data) {
  const file = path.join(OUT, name), text = JSON.stringify(data);
  if (/NaN|Infinity/.test(text)) throw new Error(`${name}: a value JSON cannot carry`);
  fs.writeFileSync(file, text + "\n");
  return `${name}: ${data.cases ? data.cases.length : Object.values(data).reduce((n, v) => n + (Array.isArray(v) ? v.length : 0), 0)} cases, ${(text.length/1024).toFixed(0)} KB`;
}
const finite = o => JSON.parse(JSON.stringify(o, (k, v) => typeof v === "number" && !Number.isFinite(v) ? (() => { throw new Error("not finite: " + k); })() : v));

// ---------- frames ----------
function frames() {
  const R = rng(0xB0D1E5), cases = [];
  const add = f => {
    // a field left out is null here, and missing (undefined) to the JavaScript
    const raw = {}; for (const k of ["h", "w", "lb"]) if (f[k] !== null && f[k] !== undefined) raw[k] = f[k];
    const c = FR.clampFrame(raw), d = FR.derive(raw), lim = FR.frameLimits(c.h), b = FR.body(raw);
    if (JSON.stringify(b) !== JSON.stringify(d)) throw new Error("body() and derive() disagree");
    const whole = raw.h !== undefined && raw.w !== undefined && raw.lb !== undefined;
    cases.push(finite({
      f: [f.h ?? null, f.w ?? null, f.lb ?? null],
      clamp: [c.h, c.w, c.lb],
      limits: { h: lim.h, w: lim.w, lb: lim.lb },
      derived: { frame: [d.frame.h, d.frame.w, d.frame.lb], reach: d.reach, vertical: d.vertical, lean: d.lean, dReach: d.dReach, jumpK: d.jumpK,
                 releaseMs: d.releaseMs, armK: d.armK, bounceK: d.bounceK, rhythmK: d.rhythmK, speedK: d.speedK, accK: d.accK, massK: d.massK },
      // the plain measures and the words, of the frame as given (only a whole frame has them) and as clamped
      raw: whole ? { lean: FR.leanLb(raw.h), reach: FR.reachIn(raw), vertical: FR.verticalIn(raw), limits: FR.frameLimits(raw.h), describe: FR.describe(raw) } : null,
      describe: FR.describe(c), feetIn: [FR.feetIn(c.h), FR.feetIn(c.w)],
    }));
  };
  add(FR.FRAME.ANCHOR);
  for (const k of Object.keys(FR.PRESETS)) add(FR.PRESETS[k]);
  // every height, at the ends and the middle of what it allows
  for (let h = FR.FRAME.H[0]; h <= FR.FRAME.H[1]; h++) {
    const lim = FR.frameLimits(h);
    add({ h, w: lim.w[0], lb: lim.lb[0] }); add({ h, w: lim.w[1], lb: lim.lb[1] });
  }
  // inside the ranges
  for (let i = 0; i < 70; i++) { const h = R.int(69, 88); add({ h, w: h + R.int(-2, 8), lb: R.int(160, 290) }); }
  // outside them, and not whole numbers: clampFrame brings them in and rounds them
  for (let i = 0; i < 80; i++) add({ h: R.range(55, 100, 2), w: R.range(55, 110, 2), lb: R.range(100, 360, 1) });
  // halves, which round up
  for (let i = 0; i < 20; i++) { const h = R.int(69, 87) + 0.5; add({ h, w: h + R.int(-2, 7) + 0.5, lb: R.int(170, 280) + 0.5 }); }
  // fields missing or zero: the anchor's height, 3 in of wingspan over it, the lean weight
  for (const h of [null, 0, 72, 84, 60, 95]) for (const w of [null, 0, 70, 90]) for (const lb of [null, 0, 150, 300]) if (h === null || h === 0 || w === null || w === 0 || lb === null || lb === 0) add({ h, w, lb });
  return write("bodies-frames.json", {
    constants: { FRAME: FR.FRAME, PRESETS: FR.PRESETS },
    feetIn: [0, 5, 11.4, 11.5, 12, 69, 71.5, 77, 80.49, 83.5, 88, 95.9].map(v => ({ v, s: FR.feetIn(v) })),
    cases,
  });
}

// ---------- situation: makers ----------
// a spot somewhere on the half court, or near the rim, or right on one of the lines the rules turn on
function spot(R) {
  const how = R.next();
  if (how < 0.5) return { x: R.range(0, 50), y: R.range(0, 47) };
  const a = R.range(0, Math.PI, 4), d = how < 0.8 ? R.range(0, 16) : R.pick([4, 7, 8, 9, 12, 14, 23.75, 3.999, 4.001, 6.999, 7.001, 11.999, 12.001, 13.999, 14.001]);
  return { x: RIM.x + Math.cos(a)*d, y: RIM.y + Math.sin(a)*d };
}
function shooter(R, body = true) {
  const p = spot(R), still = R.chance(0.2);
  p.vx = still ? 0 : R.range(-16, 16); p.vy = still ? 0 : R.range(-16, 16);
  if (body && R.chance(0.6)) { p.reachD = R.range(-0.8, 0.9); p.shotJumpD = R.range(-0.5, 0.6); p.h = R.chance(0.3) ? R.pick([0, 1]) : R.range(0, 1); }
  return p;
}
function defender(R, p, near) {
  const a = R.range(0, 2*Math.PI, 4), d = near ? R.range(0, 8.5) : R.range(0, 30);
  const d0 = R.chance(0.04) ? 0 : d;                                   // now and then standing on the shooter's own spot
  const def = {
    x: p.x + Math.cos(a)*d0, y: p.y + Math.sin(a)*d0,
    vx: R.chance(0.25) ? 0 : R.range(-14, 14), vy: R.chance(0.25) ? 0 : R.range(-14, 14),
    hand: R.chance(0.4) ? R.pick([0, 1]) : R.range(0, 1),
    h: R.chance(0.5) ? 0 : R.range(0, 1),
    land: R.chance(0.75) ? 0 : R.range(0.01, 0.4),
    len: R.chance(0.4) ? 1 : R.range(0.85, 1.2),
    jumpT: R.chance(0.65) ? -1 : R.range(0, 0.5),
    jumpAt: R.chance(0.6) ? null : R.range(0, 900, 1),
    stand: R.chance(0.3) ? 8.2 : R.range(7.2, 9.6),
  };
  if (R.chance(0.6)) { def.reachD = R.range(-0.8, 1.1); def.jumpD = R.range(-0.6, 0.6); }
  if (R.chance(0.5)) def.arm = R.range(2.2, 3.1);
  if (R.chance(0.3)) def.reachK = R.range(0.85, 1.2);
  if (R.chance(0.3)) def.effort = R.pick([0, 0.5, 0.75, 1, R.range(0, 1)]);
  // where they have put their own hand: usually within an arm of them, sometimes further than an arm goes, sometimes on themselves
  if (R.chance(0.6)) { const ha = R.range(0, 2*Math.PI, 4), hr = R.pick([0, R.range(0, 2.4), R.range(0, 2.4), R.range(2.4, 5)]); def.hx = def.x + Math.cos(ha)*hr; def.hy = def.y + Math.sin(ha)*hr; }
  return def;
}
const defenders = (R, p, n) => Array.from({ length: n }, () => defender(R, p, R.chance(0.8)));

// ---------- situation: geometry ----------
function geometry() {
  const R = rng(0x6E0), cases = [];
  const add = p => { const f = SIT.frame(p); cases.push(finite({ p: [p.x, p.y], dist: f.dist, u: [f.u.x, f.u.y], r: [f.r.x, f.r.y], three: SIT.isThree(p) })); };
  add({ x: RIM.x, y: RIM.y });                                         // on the rim itself: the distance is never nothing
  // the corners' line (22 ft either side, up to y = 14.2) and the arc (23.75 ft), on and either side of them
  for (const x of [3, 2.999, 3.001, 47, 46.999, 47.001, 25, 0, 50]) for (const y of [0, 5.25, 14.2, 14.199, 14.201, 30]) add({ x, y });
  for (let i = 0; i < 60; i++) { const a = R.range(0.1, Math.PI - 0.1, 4), d = R.pick([23.75, 23.7, 23.8, 23.749, 23.751, 22, 24.5]); add({ x: RIM.x + Math.cos(a)*d, y: RIM.y + Math.sin(a)*d }); }
  for (let i = 0; i < 220; i++) add(spot(R));
  return write("situation-geometry.json", { constants: { SITU: SIT.SITU, RIM }, cases });
}

// ---------- situation: context ----------
function context() {
  const R = rng(0xC0 + 7), cases = [];
  const add = (p, hold) => { const c = SIT.shotContext(p, hold); cases.push(finite({ p: [p.x, p.y, p.vx, p.vy], hold, kind: c.kind, note: c.note })); };
  // a shooter `dist` ft straight out, moving `toward` ft/s at the rim
  const at = (dist, toward = 0, side = 0) => ({ x: RIM.x, y: RIM.y + dist, vx: side, vy: -toward });
  // the table's rows and the lines between them, for each way of holding the ball
  for (const dist of [0, 2, 3.99, 4, 4.01, 6.99, 7, 7.01, 8, 8.01, 9, 11.99, 12, 12.01, 13.99, 14, 14.01, 20])
    for (const toward of [0, 3.99, 4, 10, -6]) {
      add(at(dist, toward), { state: "none" }); add(at(dist, toward), { state: "steps" });
      add(at(dist, toward), { state: "pivot", pivot: null, free: null, ext: 0 });
      const p = at(dist, toward);
      for (const ext of [1.2, 1.21]) for (const fy of [-2, 2]) add(p, { state: "pivot", pivot: { x: p.x, y: p.y }, free: { x: p.x, y: p.y + fy }, ext });
    }
  for (let i = 0; i < 400; i++) {
    const p = shooter(R, false), how = R.next();
    if (how < 0.3) add(p, { state: "none" });
    else if (how < 0.5) add(p, { state: "steps" });
    else if (how < 0.58) add(p, { state: "pivot", pivot: null, free: null, ext: R.range(0, 2.5) });
    else {
      // the free foot anywhere round the pivot, now and then on it; the angle from the rim's line decides a step-through at cos 0.5
      const pivot = { x: p.x + R.range(-1, 1), y: p.y + R.range(-1, 1) }, a = R.range(0, 2*Math.PI, 4), l = R.chance(0.08) ? 0 : R.range(0.2, 3.5);
      add(p, { state: "pivot", pivot, free: { x: pivot.x + Math.cos(a)*l, y: pivot.y + Math.sin(a)*l }, ext: R.chance(0.3) ? R.pick([1.2, 1.19, 1.21]) : R.range(0, 3) });
    }
  }
  return write("situation-context.json", { cases });
}

// ---------- situation: contests ----------
const contestOut = c => ({ c: c.c, cos: c.cos, d: c.d, speed: c.speed, lat: c.lat });
function contests() {
  const R = rng(0xC0A7E57), cases = [];
  const add = (p, defs, fade, moveSpeed) => {
    const f = SIT.frame(p);
    cases.push(finite({
      p, defs, fade, moveSpeed,
      overK: defs.map(d => SIT.overK(p, d)),
      jumperOne: defs.map(d => contestOut(SIT.jumperContestOne(p, f, d))), floaterOne: defs.map(d => contestOut(SIT.floaterContestOne(p, f, d))),
      jumper: contestOut(SIT.jumperContest(p, defs)), floater: contestOut(SIT.floaterContest(p, defs)),
      clean: SIT.cleanLook(p, defs, fade, moveSpeed),
    }));
  };
  for (let i = 0; i < 190; i++) {
    const p = shooter(R), n = R.pick([0, 1, 1, 1, 2, 2, 2, 3]);
    // mostly close enough to matter (a contest is nothing past 5 ft, a clean look everything past 8)
    const defs = Array.from({ length: n }, () => defender(R, p, R.chance(0.85)));
    add(p, defs, R.chance(0.15), R.chance(0.3) ? R.pick([0, 1, 3, 3.5]) : R.range(0, 6));
  }
  // two defenders who contest exactly alike: the first is the one kept
  for (let i = 0; i < 10; i++) { const p = shooter(R), d = defender(R, p, true); add(p, [d, { ...d }], false, 0); }
  // combine on its own, over made-up contests, some of them equal and some of them nothing
  const combine = [];
  for (let i = 0; i < 60; i++) {
    const list = Array.from({ length: R.int(0, 4) }, () => ({ c: R.pick([0, 0, 1, 0.5, R.range(0, 1), R.range(0, 1)]), cos: R.range(-1, 1), d: R.range(0, 8), speed: R.range(0, 15), lat: 0 }));
    combine.push(finite({ list, out: contestOut(SIT.combine(list)) }));
  }
  return write("situation-contests.json", { cases, combine });
}

// ---------- situation: finishing ----------
function finish() {
  const R = rng(0xF1 + 0x415), cases = [];
  const add = s => { const o = SIT.finishScatter(s); cases.push(finite({ s, lat: o.lat, dep: o.dep, parts: o.parts, limit: o.limit })); };
  // the least there is: at the limit, held on the line, let go at once
  add({ speed: 10, vPerp: 0, side: 0, limit: 14 });
  add({ speed: 20, vPerp: 9, side: -1, limit: 14, hangMs: 300, euro: 1, dist: 9, hook: true });
  for (let i = 0; i < 400; i++) {
    const s = { speed: R.range(0, 24), vPerp: R.chance(0.15) ? 0 : R.range(-12, 12), side: R.chance(0.3) ? R.pick([-1, 0, 1]) : R.range(-1, 1), limit: R.range(9, 18) };
    // the rest are left out as often as not, as the game leaves them out
    if (R.chance(0.6)) s.hangMs = R.chance(0.3) ? 0 : R.range(0, 600, 0);
    if (R.chance(0.5)) s.euro = R.pick([0, 1, R.range(0, 1)]);
    if (R.chance(0.7)) s.dist = R.chance(0.2) ? R.pick([0, 4, 6, 3.99, 6.01]) : R.range(0, 14);
    if (R.chance(0.6)) s.hook = R.chance(0.6);
    add(s);
  }
  return write("situation-finish.json", { cases });
}

// ---------- situation: hands ----------
// the times a path is asked for: before the release, through the 0.35 s the hand is carried, to the 0.6 s the arm is there, and past it
const TIMES = [-0.2, 0, 0.05, 0.13, 0.25, 0.35, 0.36, 0.45, 0.5, 0.6, 0.6001, 0.8];
const atOut = a => a === null ? null : [a.x, a.y, a.z, a.from.x, a.from.y, a.from.z];
function hands() {
  const R = rng(0x4A9D5), cases = [];
  const add = (p, defs, shotT, own) => {
    // own: null (everyone reaches for the shooter), true (every hand is where its defender put it), or which defender's is
    const ownArg = own === null || own === true ? own : defs[own];
    const specs = SIT.handSpecs(p, defs, shotT, ownArg), paths = SIT.handPaths(p, defs, shotT, ownArg);
    if (own === null && JSON.stringify(SIT.handSpecs(p, defs, shotT)) !== JSON.stringify(specs)) throw new Error("own left out is not own null");
    const times = [...TIMES.filter(() => R.chance(0.5)), R.range(-0.1, 0.7, 4)];
    cases.push(finite({
      p: [p.x, p.y], defs, shotT, own, specs, times,
      paths: paths.map((h, i) => { if (h.r !== specs[i].r) throw new Error("path radius"); return times.map(t => atOut(h.at(t))); }),
    }));
  };
  for (let i = 0; i < 120; i++) {
    const p = spot(R), n = R.pick([0, 1, 1, 2, 2, 3]), defs = defenders(R, p, n);
    const shotT = R.chance(0.35) ? null : R.range(0, 800, 1);
    const own = n === 0 || R.chance(0.3) ? R.pick([null, true]) : R.chance(0.5) ? true : R.int(0, n - 1);
    add(p, defs, shotT, own);
  }
  // exactly at the range a hand counts from, and just either side
  for (const d of [6.999, 7, 7.001]) { const p = { x: 25, y: 20 }; add(p, [{ x: 25, y: 20 - d, vx: 1, vy: -2, hand: 1, h: 0, land: 0, len: 1, jumpT: -1, jumpAt: 300, stand: 8.2 }], 100, null); }
  // a path from a spec with no jump height given: the anchor's
  const bare = [];
  for (let i = 0; i < 30; i++) {
    const spec = { r: 0.3, hx: R.range(0, 50), hy: R.range(0, 47), vx: R.range(-10, 10), vy: R.range(-10, 10), z0: R.range(6, 10), jumpStart: R.pick([null, 0, R.range(-0.5, 0), R.range(0, 0.6)]), sx: R.range(0, 50), sy: R.range(0, 47), sz: R.range(5, 7) };
    const h = SIT.handPath(spec);
    bare.push(finite({ spec, times: TIMES, at: TIMES.map(t => atOut(h.at(t))) }));
  }
  return write("situation-hands.json", { cases, bare });
}

fs.mkdirSync(OUT, { recursive: true });
for (const line of [frames(), geometry(), context(), contests(), finish(), hands()]) console.log(line);
