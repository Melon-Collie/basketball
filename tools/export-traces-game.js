// Golden traces of the game itself, for the C# port (godot/Sim/Game.cs and its parts) to be checked against, tick for
// tick: node tools/export-traces-game.js
//
// Every scenario is a shot-lab game (no rules, both defenders off, no teammate) played from a script. The scripts are
// written against the running JavaScript game (press when the handler is 6 ft out, hold until the top of the jump),
// but what is kept is only the inputs they came to, as plain segments, and what the game did with them. The C# tests
// replay the segments and compare.
//
// A scenario:
//   seed, frame [h, w, lb] or null, params (settings changed from the defaults), start [x, y], triple (start in the
//   triple threat), keys (the JavaScript was fed keys, not a stick: the same direction, all the way)
//   segs     [n, mx, my, rel, x0, y0, x1, y1, bits]: for n ticks, move (mx, my); the cursor goes in a straight line
//            from (x0, y0) to (x1, y1), reaching it on the last tick, on the court (rel 0) or from the handler's
//            center as the tick begins (rel 1); bits 1 shoot, 2 gather, 4 body (the post stance)
//   d        what is read every tick: one run-length list [value, count, value, count ...] for each name in "dnames"
//   f        what is read every `stride` ticks (ticks stride, 2*stride ...), likewise for "fnames"
//   s        what is read every `sstride` ticks, for "snames"
//   p        the preview, every `pstride` ticks, for "pnames"
//   shots    every release: the tick, the game's summary of it (g.last), the ball's flight, the meter's after-image
// Run twice, it writes the same files. STRIDE=1 node tools/export-traces-game.js <dir> writes every tick, for
// finding the first tick two games part on.
"use strict";
const fs = require("fs"), path = require("path");
const GM = require("../sim/game.js"), FRX = require("../sim/frame.js"), NZX = require("../sim/noise.js");
const OUT = process.argv[2] || path.join(__dirname, "..", "godot", "Sim.Tests", "Traces");
const FORCE_STRIDE = process.env.STRIDE ? +process.env.STRIDE : 0;
const C = GM.C, HOOP = GM.HOOP, BALL_R = 0.39;

// ---------- What is read off a game ----------
// As prototype/camera-test.html works them out for drawing.
function ballAt(G) {
  const s = G.shot;
  if (s.state === "shooting") { const b = GM.airBall(G); return { x: b.x, y: b.y, z: b.z }; }
  if (s.state === "idle" && GM.ballFree(G)) {
    const b = G.hold.state === "none" ? GM.dribbleBallPos(G) : GM.heldBallPos(G);
    return { x: b.x, y: b.y, z: Math.max(BALL_R, b.h) };
  }
  const B = G.ball;
  if (B && B.path) { const p = GM.pathPoint(B); return { x: p.x, y: p.y, z: Math.max(BALL_R, p.z) }; }
  if (B && B.phase === "bounce") return { x: B.bx, y: B.by, z: BALL_R + 3*Math.abs(Math.sin(B.t*7))*(1 - B.t) };
  if (B && B.phase === "drop") return { x: HOOP.x, y: HOOP.y, z: Math.max(BALL_R, 10 - B.t*20) };
  return null;
}
function facing(G) {
  const h = G.hold;
  let v = null;
  if (G.shot.state === "idle" && GM.ballFree(G)) v = h.state === "pivot" ? h.face : h.state === "steps" ? h.stepDir : GM.bodyFrame(G).u;
  else if (G.shot.state === "shooting") v = GM.bodyFrame(G).u;
  return v ? Math.atan2(v.y, v.x) : null;
}
function meter(G) {
  const sh = G.shot, P = G.P, up = sh.state === "shooting", flash = G.meterFlash;
  if (!(up || flash)) return null;
  const near = up ? (sh.finish ? 1 : 1 - GM.clamp((GM.frame(P).dist - C.NEAR0)/(C.NEAR1 - C.NEAR0), 0, 1)) : flash.near;
  return { line: up ? sh.line : flash.line, near, t: up ? sh.t : flash.at, fade: up ? 1 : Math.min(1, flash.t/0.3), e: up ? 0 : flash.e };
}
const DNAMES = ["hold", "step", "shot", "kind", "finish", "quick", "note", "side", "crossing", "post", "spin", "lastMove", "ball", "fx", "stats", "seed",
  "live", "freeSide", "firstFoot", "prints", "stopping", "inAir", "landing", "carrying", "flash"];
function discrete(G) {
  const { hold, shot, drib, P, stats: s } = G, B = G.ball;
  return [hold.state, hold.step, shot.state, shot.kind, !!shot.finish, !!shot.quick, shot.note, drib.side, !!drib.crossing, !!drib.post, drib.spin, drib.lastMove,
    B ? B.phase + (B.announced ? "+" : "") : "", G.fx.map(o => o.kind === "ring" ? "(ring)" : o.text + (o.x !== undefined ? "@" : "")).join("|"),
    [s.fga, s.fgm, s.a3, s.m3, s.ar, s.mr, s.af, s.mf, s.pts, s.to].join(","), G.seed,
    !!hold.live, hold.freeSide, hold.firstFoot, hold.prints.length, !!hold.stopping, P.up >= 0, P.land > 0, !!G.carry, !!G.meterFlash];
}
const FNAMES = ["x", "y", "vx", "vy", "h", "up", "shotT", "line", "avx", "avy", "turned", "shotFace", "fromX", "fromY", "toX", "toY", "faceA", "carryX", "carryY",
  "holdT", "speed", "euro", "ext", "landedT", "fakeT", "dirX", "dirY", "stepX", "stepY", "holdToX", "holdToY", "faceX", "faceY", "pivX", "pivY", "freeX", "freeY"];
function doubles(G) {
  const { hold, shot, drib, P } = G, n = v => v === undefined ? null : v;
  return [P.x, P.y, P.vx, P.vy, P.h, P.up, shot.t, shot.line, shot.avx, shot.avy, n(shot.turned) || 0, n(shot.faceA),
    drib.from.x, drib.from.y, drib.to.x, drib.to.y, drib.faceA, G.carry ? G.carry.x : null, G.carry ? G.carry.y : null,
    hold.t, hold.speed, hold.euro, hold.ext, hold.landedT, hold.fakeT, hold.dir.x, hold.dir.y, hold.stepDir.x, hold.stepDir.y,
    hold.to ? hold.to.x : 0, hold.to ? hold.to.y : 0, hold.face.x, hold.face.y,
    hold.pivot ? hold.pivot.x : null, hold.pivot ? hold.pivot.y : null, hold.free ? hold.free.x : null, hold.free ? hold.free.y : null];
}
// The rest change every tick for long stretches (a ball in flight, a dribble) and follow from the above, so they are read less often.
const SNAMES = ["land", "lift", "cool", "phase", "period", "top", "tight", "ballX", "ballY", "ballZ", "handLX", "handLY", "handRX", "handRY", "facing",
  "mLine", "mNear", "mT", "mFade", "mE", "fxAge", "simT"];
function slower(G) {
  const { shot, drib, P } = G, b = ballAt(G), m = meter(G), withBall = shot.state === "idle" && GM.ballFree(G), hp = withBall ? GM.handPositions(G) : null;
  return [P.land, P.lift, shot.cooldown, drib.phase, drib.period, drib.top, drib.hold,
    b ? b.x : null, b ? b.y : null, b ? b.z : null, hp ? hp.L.x : null, hp ? hp.L.y : null, hp ? hp.R.x : null, hp ? hp.R.y : null, facing(G),
    m ? m.line : null, m ? m.near : null, m ? m.t : null, m ? m.fade : null, m ? m.e : null, G.fx.length ? G.fx[0].t : null, G.simT];
}
const PNAMES = ["kind", "hook", "turnaround", "near", "quick", "line", "shift", "fade", "clean", "air", "three", "dist", "c", "lat", "dep", "own", "placement", "moved", "defense", "limit"];
function preview(G) {
  const v = GM.preview(G), cx = v.cx;
  return [cx.kind, !!cx.hook, !!cx.turnaround, v.near, !!v.quick, cx.line, cx.shift, cx.fade ? GM.FADE_NAME[cx.fade] : "", cx.clean, cx.air, !!v.three, v.f.dist, v.con.c,
    v.sig.lat, v.sig.dep, ...v.sig.parts, v.sig.limit === undefined ? null : v.sig.limit];
}
function shotOf(G) {
  const L = G.last, B = G.ball, F = G.meterFlash, odds = GM.lastOdds(G), dunk = L.kind === "dunk";
  const last = B && B.path ? B.path[B.path.length - 1] : null;
  return {
    kind: L.kind, name: L.name, make: L.out.make, big: L.out.big, sub: L.out.sub, touched: !!L.out.touched, three: !!L.three,
    dist: L.dist, ball: [L.ball.x, L.ball.y, L.ball.z], upMs: L.upMs, speed: L.speed, carried: L.carried, near: L.near, hangMs: L.hangMs,
    e: dunk ? 0 : L.e, eEff: dunk ? 0 : L.eEff, q: dunk ? 0 : L.q, quick: !!L.quick, line: dunk ? 0 : L.line, shift: dunk ? 0 : L.shift, top: dunk ? 0 : L.top,
    air: dunk ? 0 : L.air, airIn: dunk ? 0 : L.airIn, aim: dunk ? [0, 0] : [L.aim.theta, L.aim.lat], c: dunk ? 0 : L.con.c, assistK: dunk ? 0 : L.assistK,
    sig: dunk ? null : [L.sig.lat, L.sig.dep, ...L.sig.parts, L.sig.limit], fade: L.fade ? GM.FADE_NAME[L.fade] : "",
    odds: [odds.make, odds.block],
    flight: B ? { phase: B.phase, made: !!B.made, decideT: B.decideT === undefined ? null : B.decideT, endT: B.endT === undefined ? null : B.endT, hitT: B.hitT === undefined ? null : B.hitT,
                  relZ: B.relZ === undefined ? null : B.relZ, rimDist: B.rimDist === undefined ? null : B.rimDist, n: B.path ? B.path.length : 0, end: last ? [last.t, last.x, last.y, last.z] : null } : null,
    flash: [F.at, F.line, F.near, !!F.quick, F.e], seed: G.seed,
  };
}
function rle(list) {
  const out = [];
  for (const v of list) {
    if (out.length && out[out.length - 2] === v) out[out.length - 1]++; else out.push(v, 1);
  }
  return out;
}

// ---------- Playing a scenario ----------
const RIM = [HOOP.x, HOOP.y];
const coverage = { moves: new Map(), names: new Map(), subs: new Map(), kinds: new Map(), ball: new Map() };
const bump = (m, k) => m.set(k, (m.get(k) || 0) + 1);
// o: { seed, frame, params, start, triple, keys, stride, pstride }. play(b) drives it:
//   b.go(n, i)          n ticks of input i
//   b.until(test, i, max)   input i until test(g) is true (checked before each tick), at most max ticks
//   b.g                 the game, to look at
// An input i: { m: [mx, my], at: [x, y] | sweep: [x0, y0, x1, y1] | rel: [ox, oy] | relSweep: [ox0, oy0, ox1, oy1], s, g, p }
function scenario(name, o, play) {
  const g = GM.create({ seed: o.seed === undefined ? 1 : o.seed, frames: o.frame ? { P: { h: o.frame[0], w: o.frame[1], lb: o.frame[2] } } : undefined });
  GM.setDefender(g, "defOn", false); GM.setDefender(g, "rimOn", false);
  Object.assign(g.params, o.params || {});
  // What a perfect release tightens lives in the noise module, which every game in the process shares, and a game
  // writes its own setting there only when it next draws a shot's noise. Until then a readout would use whatever
  // the last game left. Here each game starts with its own, which is what the C# game always has.
  NZX.NOISE.BONUS = g.params.bonus/100;
  const start = o.start || [25, 26];
  g.P.x = start[0]; g.P.y = start[1];
  if (o.triple) {                                                      // as the game's own tripleThreat() leaves it
    Object.assign(g.hold, { state: "pivot", center: { x: g.P.x, y: g.P.y }, pivot: null, free: null, freeSide: 0, ext: 0, stripT: 0, live: true });
    g.drib.lastMove = "Triple threat";
  }
  const stride = FORCE_STRIDE || o.stride || 3, sstride = FORCE_STRIDE || o.sstride || 4*(o.stride || 3), pstride = o.pstride || 12;
  const segs = [], d = DNAMES.map(() => []), f = FNAMES.map(() => []), sl = SNAMES.map(() => []), p = PNAMES.map(() => []), shots = [];
  let ticks = 0, seq = g.lastSeq;
  function tick(seg, k) {
    const [n, mx, my, rel, x0, y0, x1, y1, bits] = seg, t = (k + 1)/n;
    let x = x0 + (x1 - x0)*t, y = y0 + (y1 - y0)*t;
    if (rel) { x = g.P.x + x; y = g.P.y + y; }
    const inp = { x, y, shot: !!(bits & 1), gather: !!(bits & 2), post: !!(bits & 4) };
    if (o.keys) { inp.l = mx < 0; inp.r = mx > 0; inp.u = my < 0; inp.d = my > 0; } else { inp.mx = mx; inp.my = my; }
    GM.step(g, inp);
    ticks++;
    discrete(g).forEach((v, i) => d[i].push(v));
    if (ticks % stride === 0) doubles(g).forEach((v, i) => f[i].push(v));
    if (ticks % sstride === 0) slower(g).forEach((v, i) => sl[i].push(v));
    if (ticks % pstride === 0) preview(g).forEach((v, i) => p[i].push(v));
    if (g.lastSeq !== seq) {
      seq = g.lastSeq; const s = shotOf(g); shots.push({ tick: ticks, ...s });
      bump(coverage.names, s.name); bump(coverage.subs, `${s.kind}: ${s.big} / ${s.sub}`); bump(coverage.ball, s.flight ? s.flight.phase : "none");
    }
    bump(coverage.moves, g.drib.lastMove.replace(/[0-9.]+ ft/, "N ft"));
  }
  function segOf(n, i) {
    const m = i.m || [0, 0], bits = (i.s ? 1 : 0) | (i.g ? 2 : 0) | (i.p ? 4 : 0);
    if (o.keys && m.some(v => v !== 0 && Math.abs(v) !== 1)) throw new Error(`${name}: keys are all the way`);
    const c = i.sweep ? [0, ...i.sweep] : i.relSweep ? [1, ...i.relSweep] : i.rel ? [1, ...i.rel, ...i.rel] : i.at ? [0, ...i.at, ...i.at] : [0, ...RIM, ...RIM];
    return [n, m[0], m[1], ...c, bits];
  }
  const b = {
    g,
    go(n, i = {}) { if (n <= 0) return; const seg = segOf(n, i); segs.push(seg); for (let k = 0; k < n; k++) tick(seg, k); },
    until(test, i = {}, max = 600) {
      // one tick at a time, then folded into one segment: only for inputs whose cursor does not sweep
      if (i.sweep || i.relSweep) throw new Error("until() takes a fixed cursor");
      let n = 0; const one = segOf(1, i);
      while (n < max && !test(g)) { tick(one, 0); n++; }
      if (n) segs.push([n, ...one.slice(1)]);
      return n;
    },
  };
  play(b);
  return { name, seed: o.seed === undefined ? 1 : o.seed, frame: o.frame || null, params: o.params || {}, start, triple: !!o.triple, keys: !!o.keys, stride, sstride, pstride, ticks,
           segs, d: d.map(rle), f: f.map(rle), s: sl.map(rle), p: p.map(rle), shots };
}

// ---------- Scripts ----------
const distOf = g => Math.hypot(g.P.x - HOOP.x, g.P.y - HOOP.y), speedOf = g => Math.hypot(g.P.vx, g.P.vy);
const ready = g => g.shot.state === "idle" && g.shot.cooldown <= 0 && GM.ballFree(g) && g.P.up < 0 && g.P.land <= 0;
// press and hold the shot button for n ticks, then let go; then wait for the ball to come back
function shoot(b, n, i = {}, after = {}) { b.go(n, { ...i, s: 1 }); b.go(1, after.m || after.at || after.rel ? after : { ...i, ...after, s: 0 }); }
function back(b, i = {}) { b.until(ready, i, 500); }
const toward = (g, x, y) => { const dx = x - g.P.x, dy = y - g.P.y, l = Math.hypot(dx, dy) || 1; return [dx/l, dy/l]; };
// a small seeded generator for the scripts' own choices
function rng(seed) { let a = seed | 0; return () => { a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0)/4294967296; }; }
const S = Math.SQRT1_2, DIRS = [[0, -1], [S, -S], [1, 0], [S, S], [0, 1], [-S, S], [-1, 0], [-S, -S]], KEYS = [[0, -1], [1, -1], [1, 0], [1, 1], [0, 1], [-1, 1], [-1, 0], [-1, -1]];

const groups = {};
const add = (group, name, o, play) => { (groups[group] = groups[group] || []).push(scenario(`${group}/${name}`, o, play)); };

// --- jumpers: standing, on and off the line, aim, range ---
add("jumpers", "standing: perfect, early, late, very late, travelling", { seed: 11 }, b => {
  b.go(30);
  for (const n of [62, 50, 75, 63, 40, 90, 22, 103]) { shoot(b, n); back(b); b.go(20); }
  b.go(10, { s: 1 }); b.go(1); b.go(30);                                // let go while the legs load: a pump fake
  shoot(b, 62); back(b);
  b.go(130, { s: 1 }); b.go(60);                                       // never let go: travelling
  shoot(b, 61); back(b);
});
add("jumpers", "aim: cursor off the rim, on the body, behind", { seed: 12 }, b => {
  for (const at of [[27, 5.25], [22, 5.25], [31, 8], [25, 40], [10, 26], [25, 26.2], [25.3, 25.8]]) { b.go(15, { at }); shoot(b, 62, { at }); back(b, { at }); }
  for (const rel of [[0.5, -2.5], [-0.4, -1], [2, -4], [-3, -3], [0.1, 0.1]]) { b.go(15, { rel }); shoot(b, 63, { rel }); back(b, { rel }); }
  b.go(10); b.go(62, { s: 1, sweep: [25, 5.25, 40, 10] }); b.go(1, { at: [40, 10] }); back(b);   // the cursor moving through the jump
});
for (const [i, start] of [[25, 30.5], [25, 28.9], [2.6, 5], [3.2, 5], [47.4, 12], [45, 14.5], [8, 22], [25, 12], [25, 10.5], [33, 6], [25, 44], [20, 5.5], [25, 2]].entries())
  add("jumpers", `from spot ${i} (${start})`, { seed: 20 + i, start }, b => {
    b.go(12); shoot(b, 62); back(b); shoot(b, 58); back(b); shoot(b, 66, { rel: [0.3, -3] }); back(b);
  });
add("jumpers", "the line moves with momentum (drift 1): fades, runners, pull-ups", { seed: 40, params: { drift: 1 }, start: [25, 34] }, b => {
  for (const m of [[0, 1], [0, -1], [1, 0], [-S, S], [S, S], [0.4, 0.3], [0, 0.5]]) {
    b.go(20);
    b.go(62, { s: 1, m }); b.until(g => Math.abs(g.shot.t - g.shot.line) < 5 || g.shot.t > 800, { s: 1, m }, 40); b.go(1, { m }); back(b);
    b.until(g => Math.hypot(g.P.x - 25, g.P.y - 34) < 0.4, { m: toward(b.g, 25, 34).map(v => v*0.4) }, 300); b.go(30);
  }
  for (const hold of [50, 62, 70]) {                                    // off the dribble, on the move
    b.until(g => g.P.y > 40, { m: [0, 1] }, 200); b.go(20);
    b.until(g => g.P.y < 33, { m: [0, -1] }, 200); shoot(b, hold); back(b);                  // pull-up: nothing held
    b.until(g => g.P.y > 40, { m: [0, 1] }, 200); b.go(20);
    b.until(g => g.P.y < 34, { m: [0, -1] }, 200); shoot(b, hold, { m: [0, -1] }); back(b);  // runner: held toward the rim
  }
});
add("jumpers", "fades and runners without drift; analog leans", { seed: 41, start: [28, 27] }, b => {
  for (const m of [[0, 1], [1, 0.2], [-1, 0.3], [S, S], [-S, S], [0.2, 0.9], [0, -1], [0, 0.35], [-0.5, 0]]) {
    b.go(15); shoot(b, 62, { m }, { s: 0 }); back(b);
    b.until(g => Math.hypot(g.P.x - 28, g.P.y - 27) < 0.5, { m: toward(b.g, 28, 27).map(v => v*0.5) }, 300); b.go(25);
  }
  b.until(g => g.P.x > 40, { m: [1, 0] }, 200); shoot(b, 62, { m: [1, 0] }); back(b);          // drifting sideways
  b.until(g => g.P.x < 30, { m: [-1, 0] }, 200); shoot(b, 64); back(b);                        // pull-up going sideways
});
add("jumpers", "back to back: the button held again as the ball comes back", { seed: 42, start: [25, 20] }, b => {
  for (let k = 0; k < 6; k++) { b.until(g => g.shot.state === "shooting", { s: (b.g.tick % 2) ? 1 : 0 }, 2); b.until(g => g.shot.state === "shooting", { s: 1 }, 400); b.go(61, { s: 1 }); b.go(1); b.go(3, { s: 1 }); b.go(2); }
  back(b);
});

// --- floaters, layups, dunks: off the drive ---
for (const [i, [at, hold]] of [[14, 40], [13, 40], [12, 30], [11, 46], [10, 40], [9, 52], [8, 39], [7.5, 40], [12.5, 24], [10.5, 70]].entries())
  add("drives", `floater ${i}: up at ${at} ft, held ${hold}`, { seed: 60 + i, start: [25 + (i % 3 - 1)*6, 30] }, b => {
    b.go(8);
    b.until(g => distOf(g) <= at, { m: toward(b.g, 25, 5.25) }, 300);
    shoot(b, hold, i % 2 ? { m: toward(b.g, 25, 5.25) } : {}); back(b); b.go(20);
  });
add("drives", "floaters with the line moving (drift 1.5)", { seed: 75, params: { drift: 1.5 }, start: [25, 32] }, b => {
  for (const [at, hold, lean] of [[13, 40, 1], [11, 36, 0], [9, 44, -1], [12, 33, 1]]) {
    b.until(g => g.P.y > 31, { m: [0, 1] }, 300); b.go(15);
    b.until(g => distOf(g) <= at, { m: [0, -1] }, 300);
    shoot(b, hold, { m: [0, -lean] }); back(b);
  }
});
const SPOTS = [[0, 0], [0.8, 0], [-0.8, 0], [0, 1.2], [1.5, 1.5], [-1.5, 0.5], [2.5, 0], [-3, -1], [0, -2], [4, 3]];
for (const [i, off] of SPOTS.entries())
  add("drives", `layup ${i}: the ball placed ${off} off the rim`, { seed: 80 + i, start: [25 + (i % 5 - 2)*5, 27] }, b => {
    const at = [25 + off[0], 5.25 + off[1]], hold = [45, 60, 30, 75, 52, 90, 62, 38, 68, 25][i];
    b.go(5);
    b.until(g => distOf(g) <= 6.2 - (i % 3), { m: toward(b.g, 25, 5.25), at }, 300);
    shoot(b, hold, { at, m: i % 2 ? toward(b.g, 25, 5.25) : [0, 0] }); back(b); b.go(15);
    // and again from where that left them, the cursor on the hand's side
    b.until(g => distOf(g) >= 15, { m: [0, 1] }, 300); b.go(10);
    b.until(g => distOf(g) <= 5.5, { m: toward(b.g, 25, 5.25), rel: [off[0], -1.5] }, 300);
    shoot(b, 100 - hold, { rel: [off[0], -1.5 + off[1]] }); back(b);
  });
add("drives", "along the baseline: reverse layups", { seed: 95, start: [8, 3] }, b => {
  b.until(g => g.P.x >= 19.5, { m: [1, 0] }, 300); shoot(b, 50, { at: [26.5, 4.5], m: [1, 0] }); back(b);
  b.until(g => g.P.x >= 42, { m: [1, 0] }, 300); b.go(20);
  b.until(g => g.P.x <= 30.5, { m: [-1, -0.05] }, 300); shoot(b, 58, { at: [23.6, 4.6], m: [-1, 0] }); back(b);
  b.until(g => g.P.x <= 12, { m: [-1, 0] }, 300); b.go(20);
  b.until(g => g.P.x >= 20.5, { m: [1, -0.1] }, 300); shoot(b, 66, { rel: [1.5, 1], m: [1, 0] }); back(b);
});
for (const [i, [press, hold, cur]] of [[5.2, 60, [25, 5.25]], [4.6, 62, [25, 5.25]], [5.8, 66, [25, 5.4]], [4.2, 56, [25.3, 5.25]], [5.0, 70, [24.8, 5.6]], [3.6, 62, [25, 5.25]], [6.5, 62, [25, 5.25]], [5.2, 48, [25, 5.25]]].entries())
  add("drives", `dunk attempt ${i}: up at ${press} ft, held ${hold}`, { seed: 100 + i, start: [25 + (i % 3 - 1)*4, 26] }, b => {
    b.go(4);
    b.until(g => distOf(g) <= press, { m: toward(b.g, 25, 5.25), at: cur }, 300);
    shoot(b, hold, { at: cur, m: i % 2 ? [0, 0] : toward(b.g, 25, 5.25) }); back(b); b.go(10);
  });
add("drives", "hanging and scooping at the rim", { seed: 110 }, b => {
  for (const hold of [22, 30, 46, 74, 80, 95, 103]) {
    b.until(g => distOf(g) >= 16, { m: [0, 1] }, 300); b.go(12);
    b.until(g => distOf(g) <= 6, { m: [0, -1], rel: [1, -1] }, 300);
    shoot(b, hold, { rel: [1.2, -1.6] }); back(b);
  }
});

// --- the dribble ---
add("dribble", "crossovers, hang dribbles, tight and loose", { seed: 120 }, b => {
  b.go(60, { rel: [2, -1] }); b.go(60, { rel: [-2, -1] }); b.go(90, { relSweep: [-2, -1, 2.5, -0.5] }); b.go(90, { relSweep: [2.5, -0.5, -2.5, 0.5] });
  b.go(120, { rel: [0.3, -0.2] });                                     // in tight: it hangs
  b.go(120, { rel: [9, -3] });                                         // way out: loose and quick
  b.go(100, { relSweep: [9, -3, -9, -3] });
  b.go(80, { rel: [0, 3] }); b.go(80, { rel: [-1, 4] });               // behind them
  b.go(60, { rel: [0.4, -3] }); b.go(60, { rel: [-0.5, -3] });         // inside the deadzone: no cross
  b.go(200, { sweep: [10, 20, 40, 30] });
});
add("dribble", "on the move: crossing over at speed, hesitations, stops and cuts", { seed: 121, start: [25, 40] }, b => {
  b.go(50, { m: [0, -1], rel: [2, -2] }); b.go(40, { m: [0, -1], rel: [-2, -2] }); b.go(25, { rel: [-2, -2] });
  b.go(18, { m: [0, -0.2], rel: [-0.5, -0.5] }); b.go(45, { m: [0.6, -0.8], rel: [2, -2] });   // hesi, then go
  b.go(30, { m: [-1, 0], relSweep: [2, -2, -2, -1] }); b.go(30, { m: [1, 0], relSweep: [-2, -1, 2, -1] });
  b.go(60, { m: [0, 1], rel: [1, 1] }); b.go(10); b.go(50, { m: [-S, -S], rel: [-2, -1] });
  for (const m of [[0.2, 0], [0.5, 0.5], [0, -0.75], [-0.9, 0.1], [0.05, 0.05], [0.0005, 0], [1, 1], [-2, 0]]) b.go(35, { m, rel: [m[0]*3 + 0.5, -2] });
  b.go(40);
});
add("dribble", "keys: eight directions, stops and reversals", { seed: 122, keys: true, start: [25, 24] }, b => {
  for (const m of KEYS) { b.go(40, { m, rel: [m[0]*2, m[1]*2 - 0.5] }); b.go(12); }
  for (const m of KEYS) { b.go(25, { m }); b.go(25, { m: [-m[0], -m[1]] }); }
  b.until(g => distOf(g) <= 16, { m: toward(b.g, 25, 5.25).map(Math.round) }, 300); shoot(b, 62); back(b);
  b.until(g => distOf(g) <= 6, { m: [0, -1] }, 300); shoot(b, 55, { m: [0, -1] }); back(b);
});
add("dribble", "the floor's edges and under the rim", { seed: 123, start: [6, 40] }, b => {
  b.go(140, { m: [-1, 0.3], rel: [-2, 0] }); b.go(160, { m: [0.2, 1] }); b.go(60, { m: [-1, 1] });      // into the corner at the half-court end
  b.until(g => g.P.x >= 49.3, { m: [1, 0] }, 600); b.go(30, { m: [1, 0] });
  b.until(g => g.P.y <= 0.7, { m: [0.3, -1] }, 600); b.go(40, { m: [1, -1] });
  b.until(g => g.P.x <= 25.05, { m: [-1, -1] }, 600);                    // along the baseline to under the backboard
  b.go(80, { m: [0, 1] });                                             // up into the rim's keep-out
  b.go(40, { m: [0.3, 1] }); b.go(40, { m: [-1, 0.2] }); b.go(30);
  b.until(g => g.P.y >= 9, { m: [0, 1] }, 200); b.go(90, { m: [0, -1] }); b.go(60, { m: [0.05, -1] });   // into it from the front
  shoot(b, 40, { rel: [0, -1] }); back(b);                             // going up right under it
  b.go(30, { m: [1, 0] }); shoot(b, 62, { rel: [-1, 0] }); back(b);
});

// --- gathers, steps, pivots ---
add("gather", "standing gathers: dead dribble, pivots either foot, step-throughs, fakes", { seed: 130, start: [25, 13] }, b => {
  b.go(20); b.go(2, { g: 1 }); b.go(30);
  b.go(40, { m: [1, 0] }); b.go(20); b.go(40, { m: [0, -1] }); b.go(30, { m: [-1, 0] }); b.go(25);   // jab, back, step through
  b.go(60, { m: [0, -1], rel: [-1, -2] }); b.go(40, { relSweep: [-1, -2, 2, 1] });
  b.go(8, { s: 1 }); b.go(40); b.go(15, { s: 1 }); b.go(30);                                      // fakes from the pivot
  b.go(40, { m: [0, -1] });
  shoot(b, 62, { m: [0, -1] }); back(b);
});
add("gather", "a step-through finish, and a set shot from the pivot", { seed: 131, start: [25, 12.2] }, b => {
  b.go(10, { rel: [1, -1] }); b.go(2, { g: 1, rel: [1, -1] });
  b.until(g => g.hold.ext > 1.3, { m: [0, -1], rel: [1, -1] }, 100); b.go(6, { m: [0, -1], rel: [1, -1] });
  shoot(b, 50, { at: [25.5, 5.5], m: [0, -1] }); back(b);
  b.until(g => distOf(g) > 15, { m: [0.3, 1] }, 200); b.go(12); b.go(2, { g: 1 }); b.go(20, { m: [1, 0] }); b.go(20);
  shoot(b, 62); back(b);
  b.go(2, { g: 1 }); b.go(10); b.go(2, { g: 1 }); b.go(20, { m: [0, 1] });                          // a dead ball stays dead
});
for (const [i, [d1, d2, wait, up]] of [[[0, -1], [0, -1], 0, 45], [[0, -1], [1, 0], 0, 50], [[0, -1], [-1, -0.2], 4, 40], [[0, -1], null, 0, 0], [[0.5, -1], [0.5, -1], 40, 0], [[-0.6, -1], [0.9, -0.3], 0, 62], [null, null, 0, 0], [[1, 0], [-1, -1], 12, 35]].entries())
  add("gather", `steps ${i}: ${JSON.stringify(d1)} then ${JSON.stringify(d2)}`, { seed: 140 + i, start: [25 + (i % 3 - 1)*5, 27] }, b => {
    b.go(6);
    b.until(g => distOf(g) <= 11.5 - (i % 2), { m: toward(b.g, 25, 5.25), rel: [i % 2 ? 1.5 : -1.5, -1.5] }, 300);
    const dir = d => d ? { m: d } : {};
    b.go(1, { g: 1, ...dir(d1) });
    b.until(g => g.hold.step === 2 || g.hold.state !== "steps", { ...dir(d1), relSweep: undefined, rel: [i % 2 ? -1.5 : 1.5, -1] }, 60);
    b.until(g => g.hold.state !== "steps" || g.hold.t >= C.STEP_T, { ...dir(d2), rel: [1, -2] }, 60);
    b.go(wait, dir(d2));
    if (up) { shoot(b, up, { at: [25 + (i % 2 ? 1 : -1), 5.6] }); back(b); } else b.go(70, { rel: [0, -2] });
    b.go(2, { g: 1 }); b.go(20, { m: [1, 0] }); b.go(8, { s: 1 }); b.go(30);
  });
add("gather", "steps with the ball hand swung across; a fake out of the steps; travelling out of them", { seed: 150, start: [25, 28] }, b => {
  b.until(g => distOf(g) <= 13, { m: [0, -1], rel: [2, -1] }, 300);
  b.go(1, { g: 1, m: [0, -1], rel: [2, -1] }); b.go(20, { m: [0, -1], relSweep: [2, -1, -2, 1] }); b.go(20, { m: [0.6, -0.8], relSweep: [-2, 1, 0, 3] });
  b.go(9, { s: 1 }); b.go(50);                                         // a fake out of the steps
  shoot(b, 70, { m: [0, -1] }); back(b);
  b.until(g => distOf(g) >= 20, { m: [0, 1] }, 300); b.go(10);
  b.until(g => distOf(g) <= 12, { m: [0, -1] }, 300); b.go(1, { g: 1, m: [0, -1] }); b.go(30, { m: [-1, -1], rel: [0, 4] });
  b.go(125, { s: 1, at: [25, 5.25] }); b.go(50);                       // up out of the steps and never let go
});
add("gather", "from the triple threat: pivot, jab, a fake, then put it on the floor", { seed: 151, triple: true, start: [30, 22] }, b => {
  b.go(20, { rel: [1, -1] }); b.go(30, { m: [1, 0], rel: [1, -1] }); b.go(20, { rel: [-1, -1] }); b.go(8, { s: 1 }); b.go(40);
  b.go(2, { g: 1, rel: [-1.5, -1] }); b.go(50, { m: [-1, -1], rel: [-1.5, -1] }); b.go(40, { m: [0, -1], rel: [1.5, -1] });
  b.go(1, { g: 1, m: [0, -1] }); b.go(60, { m: [0, -1] }); b.go(2, { g: 1 }); b.go(30, { m: [0, 1] });
  shoot(b, 55); back(b);
});
add("gather", "from the triple threat: a set shot, then a drive", { seed: 152, triple: true, start: [18, 20] }, b => {
  b.go(10); shoot(b, 62); back(b);                                      // the ball comes back to a dribble
  b.go(40, { m: [0.4, -1] });
});

// --- the post ---
add("post", "post up, back down, face up, spin", { seed: 160, start: [25, 16] }, b => {
  b.go(10); b.go(50, { p: 1 }); b.go(50, { p: 1, m: [0, -1], rel: [1.5, 0] }); b.go(30, { p: 1, m: [0, -1], rel: [-1.5, 0] });
  b.go(40);                                                            // face up
  b.go(40, { p: 1 }); b.go(25, { p: 1, m: [1, 0] }); b.go(50, { m: [1, 0] });                    // spin out of it
  b.go(40, { p: 1, rel: [-1, 1] }); b.go(25, { p: 1, m: [-1, 0] }); b.go(6, { m: [-1, 0] }); b.go(10, { p: 1, m: [-1, 0] }); b.go(60, { m: [0, -1] });   // back into it mid-turn
  b.go(8, { p: 1 }); b.go(8); b.go(8, { p: 1 }); b.go(40);
});
for (const [i, [start, hold, m]] of [[[25, 12], 50, [0, 0]], [[29, 10], 62, [0, 0]], [[21, 9], 40, [-1, 0]], [[25, 14.5], 70, [0, 1]], [[30, 12], 30, [0.5, -0.5]]].entries())
  add("post", `hook ${i} from ${start}`, { seed: 170 + i, start }, b => {
    b.go(45, { p: 1, rel: [i % 2 ? 1.5 : -1.5, 0.5] }); b.go(20, { p: 1, m, rel: [1, 1] });
    shoot(b, hold, { p: 1, m, at: [25 + (i % 2 ? 0.5 : -0.5), 5.5] }); back(b); b.go(20);
  });
for (const [i, [start, hold, m, drift]] of [[[25, 19], 62, [0, 0], 0], [[30, 20], 66, [0, 1], 0], [[18, 18], 58, [-1, 0.5], 1], [[25, 17], 80, [0, 0], 0], [[25, 21], 30, [0, 0.6], 1]].entries())
  add("post", `turnaround ${i} from ${start}`, { seed: 180 + i, start, params: { drift } }, b => {
    b.go(40 - i*6, { p: 1 }); b.go(15, { p: 1, m });
    shoot(b, hold, { p: 1, m }); back(b); b.go(20);
  });
for (const [i, [start, m1, m2, up]] of [[[25, 11], null, null, 45], [[28, 10], [1, -0.3], null, 55], [[22, 10.5], [-1, -1], [0, -1], 62], [[25, 12], [0, 1], [1, 0], 0], [[27, 9], null, [-1, 0], 38]].entries())
  add("post", `drop step ${i} from ${start}`, { seed: 190 + i, start }, b => {
    const dir = d => d ? { m: d } : {};
    b.go(45, { p: 1, rel: [i % 2 ? -1.5 : 1.5, 1] });
    b.go(1, { p: 1, g: 1, ...dir(m1) });
    b.until(g => g.hold.step === 2 || g.hold.state !== "steps", dir(m1), 60);
    b.until(g => g.hold.state !== "steps" || g.hold.t >= C.STEP_T, dir(m2), 60);
    if (up) { shoot(b, up, { at: [25.4, 5.4] }); back(b); } else b.go(80);
    b.go(20);
  });
add("post", "a fake out of the post, and a gather that is not a drop step", { seed: 199, start: [25, 13] }, b => {
  b.go(40, { p: 1 }); b.go(8, { p: 1, s: 1 }); b.go(40, { p: 1 }); shoot(b, 55, { p: 1 }); back(b);
  b.go(30, { p: 1 }); b.go(30); b.go(2, { g: 1 }); b.go(30);
});

// --- other bodies ---
for (const [i, [frame, start]] of [[[72, 74, 180], [25, 27]], [[84, 89, 255], [25, 24]], [[80, 86, 220], [31, 26]], [[69, 67, 160], [20, 25]], [[88, 96, 290], [25, 22]]].entries())
  add("bodies", `frame ${frame}`, { seed: 200 + i, frame, start, params: i % 2 ? { drift: 1 } : {} }, b => {
    const top = Math.round((C.LOAD + C.RISE + FRX.body({ h: frame[0], w: frame[1], lb: frame[2] }).releaseMs)*0.12);   // ticks to the top of this body's jump
    b.go(20, { rel: [1.5, -1] }); shoot(b, top); back(b); shoot(b, top + 12, { m: [0, 1] }); back(b);
    b.go(50, { relSweep: [2, -1, -2, -1] });
    b.until(g => distOf(g) <= 12, { m: toward(b.g, 25, 5.25) }, 300); shoot(b, 40); back(b);
    b.until(g => distOf(g) >= 18, { m: [0, 1] }, 300); b.go(10);
    b.until(g => distOf(g) <= 5.2, { m: toward(b.g, 25, 5.25) }, 300); shoot(b, top, { at: [25, 5.25], m: [0, -1] }); back(b);
    b.until(g => distOf(g) >= 18, { m: [0.3, 1] }, 300); b.go(10);
    b.until(g => distOf(g) <= 11, { m: toward(b.g, 25, 5.25) }, 300); b.go(1, { g: 1, m: [0, -1] }); b.go(30, { m: [1, -0.5] }); shoot(b, 50, { rel: [1, -1] }); back(b);
    b.until(g => distOf(g) >= 9, { m: [0, 1] }, 300);
    b.go(50, { p: 1 }); shoot(b, top - 6, { p: 1 }); back(b);
    b.go(2, { g: 1 }); b.go(30, { m: [1, 0] }); b.go(140, { s: 1 }); b.go(40);
  });

// --- random sessions: whatever a seeded generator comes up with ---
for (let k = 0; k < 14; k++)
  add("random", `session ${k}`, { seed: 300 + k, stride: 8, pstride: 30, keys: k % 4 === 3, start: [8 + (k*7) % 34, 12 + (k*5) % 28], triple: k % 5 === 2,
                                params: k % 3 === 1 ? { drift: 1, tAssist: 8, aAssist: 20, bonus: 45, fadeIn: 3, layupSpeed: 10 } : {}, frame: k === 6 ? [82, 88, 240] : k === 9 ? [71, 72, 175] : null }, b => {
    const r = rng(9000 + k), g = b.g, keys = k % 4 === 3;
    const pick = list => list[Math.floor(r()*list.length)];
    let total = 0;
    while (total < 2600) {
      const n = 4 + Math.floor(r()*r()*70), i = {};
      const mv = r();
      if (mv < 0.3) i.m = toward(g, 25 + (r() - 0.5)*6, 5.25 + r()*4);
      else if (mv < 0.6) i.m = pick(DIRS);
      else if (mv < 0.8) { const a = r()*2*Math.PI, l = r()*1.2; i.m = [Math.cos(a)*l, Math.sin(a)*l]; }
      if (keys && i.m) i.m = i.m.map(v => Math.abs(v) < 0.38 ? 0 : Math.sign(v));
      const cu = r(), a = r()*2*Math.PI, l = r() < 0.5 ? r()*3 : r()*10;
      if (cu < 0.3) i.rel = [Math.cos(a)*l, Math.sin(a)*l];
      else if (cu < 0.5) i.relSweep = [Math.cos(a)*l, Math.sin(a)*l, (r() - 0.5)*6, (r() - 0.7)*5];
      else if (cu < 0.6) i.at = [5 + r()*40, r()*40];
      else if (cu < 0.7) i.sweep = [25 + (r() - 0.5)*8, 5.25 + (r() - 0.3)*6, 25 + (r() - 0.5)*8, 5.25 + (r() - 0.3)*6];
      else if (cu < 0.85) i.at = [25 + (r() - 0.5)*2, 5.25 + (r() - 0.5)*2];
      const what = r();
      if (what < 0.26) {                                                // a jump: held somewhere around a release
        const hold = pick([8, 15, 30, 40, 40, 50, 58, 62, 62, 64, 70, 80, 110]) + Math.floor(r()*5);
        b.go(hold, { ...i, s: 1 }); b.go(n, i); total += hold + n;
      } else if (what < 0.36) { b.go(1 + Math.floor(r()*3), { ...i, g: 1 }); b.go(n, i); total += n + 2; }
      else if (what < 0.46) { b.go(n, { ...i, p: 1 }); total += n; if (r() < 0.4) { b.go(1, { ...i, p: 1, g: 1 }); b.go(20, i); total += 21; } }
      else { b.go(n, i); total += n; }
    }
  });

// ---------- Writing ----------
fs.mkdirSync(OUT, { recursive: true });
let bytes = 0, count = 0, ticks = 0, shots = 0;
for (const [group, list] of Object.entries(groups)) {
  const text = JSON.stringify({ dnames: DNAMES, fnames: FNAMES, snames: SNAMES, pnames: PNAMES, scenarios: list });
  fs.writeFileSync(path.join(OUT, `game-${group}.json`), text + "\n");
  bytes += text.length; count += list.length;
  for (const s of list) { ticks += s.ticks; shots += s.shots.length; }
  console.log(`game-${group}.json  ${list.length} scenarios, ${list.reduce((a, s) => a + s.ticks, 0)} ticks, ${(text.length/1024).toFixed(0)} KB`);
}
console.log(`${count} scenarios, ${ticks} ticks, ${shots} shots, ${(bytes/1048576).toFixed(2)} MB`);
const show = m => [...m].sort((a, b) => a[0] < b[0] ? -1 : 1).map(([k, v]) => `    ${k}  x${v}`).join("\n");
console.log("moves:\n" + show(coverage.moves)); console.log("shots:\n" + show(coverage.names)); console.log("outcomes:\n" + show(coverage.subs)); console.log("flights:\n" + show(coverage.ball));
