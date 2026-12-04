// Tests for frames: the anchor is the game as it was, and every relationship between a body and a mechanic moves the
// right way.
const FR = require("./frame.js");

const frameTests = [];
function ftest(name, fn) { frameTests.push({ name, fn }); }
function check(cond, msg) { if (!cond) throw new Error(msg); }

ftest("The anchor frame changes nothing: every offset is zero and every share is one", () => {
  const a = FR.derive(FR.FRAME.ANCHOR);
  for (const k of ["dReach", "releaseMs"]) check(a[k] === 0, `${k} is ${a[k]}`);
  for (const k of ["jumpK", "armK", "bounceK", "rhythmK", "speedK", "accK", "massK"]) check(a[k] === 1, `${k} is ${a[k]}`);
  check(Math.abs(a.reach - 103.74) < 0.01 && Math.abs(a.vertical - 31.44) < 0.01, `reach ${a.reach.toFixed(2)} in, vertical ${a.vertical.toFixed(2)} in`);
  check(FR.body(null) === FR.body(null) && FR.body(null).massK === 1, "no frame is the anchor, and it is kept");
  return `reach ${FR.feetIn(a.reach)} (${a.reach.toFixed(1)} in), vertical ${a.vertical.toFixed(1)} in, lean ${a.lean.toFixed(0)} lb`;
});

ftest("Taller: more reach and a later release; longer arms: more reach and arm; heavier: less vertical and speed, more mass", () => {
  const A = FR.FRAME.ANCHOR, d = f => FR.derive({ ...A, ...f });
  const tall = d({ h: 84, w: 87 }), long = d({ w: 86 }), heavy = d({ lb: 250 }), light = d({ lb: 190 });
  check(tall.dReach > 0.5 && tall.releaseMs === 56 && tall.bounceK > 1 && tall.speedK < 1, `7'0": ${JSON.stringify(tall)}`);
  check(long.dReach > 0.25 && long.armK > 1.06 && long.releaseMs === 0, `+8 in of wingspan (the most at 6'5"): reach +${(long.dReach*12).toFixed(1)} in, arm ×${long.armK.toFixed(3)}`);
  check(heavy.jumpK < 0.9 && heavy.speedK < 0.9 && heavy.massK > 1.18 && light.jumpK > 1 && light.speedK > 1, `250 lb: vertical ×${heavy.jumpK.toFixed(2)}, speed ×${heavy.speedK.toFixed(2)}; 190 lb: ×${light.jumpK.toFixed(2)}, ×${light.speedK.toFixed(2)}`);
  return `7'0": release +${tall.releaseMs} ms, reach +${(tall.dReach*12).toFixed(1)} in; 250 lb: vertical ${heavy.vertical.toFixed(1)} in, speed ×${heavy.speedK.toFixed(2)}`;
});

ftest("Frames stay inside their ranges: wingspan and weight are limited by height", () => {
  const f = FR.clampFrame({ h: 100, w: 140, lb: 400 });
  check(f.h === 88 && f.w === 96 && f.lb === 290, `clamped to ${JSON.stringify(f)}`);
  const g = FR.clampFrame({ h: 60, w: 40, lb: 100 });
  const lim = FR.frameLimits(69);
  check(g.h === 69 && g.w === 67 && g.lb === lim.lb[0] && lim.lb[0] >= 160, `clamped to ${JSON.stringify(g)}, limits ${JSON.stringify(lim)}`);
  const v = FR.derive({ h: 88, w: 96, lb: 290 }), s = FR.derive({ h: 69, w: 67, lb: lim.lb[0] });
  check(v.vertical >= 22 && s.vertical <= 38, `verticals ${v.vertical.toFixed(1)} and ${s.vertical.toFixed(1)} in`);
  return `6'0" can weigh ${FR.frameLimits(72).lb.join(" to ")} lb; 7'0", ${FR.frameLimits(84).lb.join(" to ")} lb`;
});

ftest("The archetypes: the guard is quickest and leaps highest, the big reaches highest and weighs most", () => {
  const P = FR.PRESETS, g = FR.derive(P.guard), w = FR.derive(P.wing), l = FR.derive(P.long), b = FR.derive(P.big);
  check(w.massK === 1 && w.speedK === 1, "the wing is the anchor");
  check(g.speedK > w.speedK && w.speedK > b.speedK && g.vertical > b.vertical, `speed ×${g.speedK.toFixed(2)} / ×${w.speedK.toFixed(2)} / ×${b.speedK.toFixed(2)}, vertical ${g.vertical.toFixed(0)} / ${b.vertical.toFixed(0)} in`);
  check(b.reach > l.reach && l.reach > w.reach && w.reach > g.reach && b.massK > l.massK, "reach and mass in order");
  check(g.releaseMs < 0 && b.releaseMs > 0, `release ${g.releaseMs} and ${b.releaseMs} ms`);
  return ["guard", "wing", "long", "big"].map(k => { const d = FR.derive(P[k]); return `${P[k].name}: reach ${FR.feetIn(d.reach)}, vertical ${d.vertical.toFixed(0)} in, speed ×${d.speedK.toFixed(2)}`; }).join("; ");
});

// ---------- In the game ----------
const GM = require("./game.js");
const RIM = GM.HOOP, AIM = { x: RIM.x, y: RIM.y };
// A standing jumper from the start spot with the on-ball defender set `gap` ft in front, let go `ms` after the press
// (or on the shooter's own line). Returns the shot's line, its contest and make chance as let go, and the game.
function faceUp(frames, { gap = 3, ms = null, seed = 5 } = {}) {
  const g = GM.create({ seed, frames });
  GM.setDefender(g, "rimOn", false);
  for (let i = 0; i < 60; i++) GM.step(g, AIM);
  Object.assign(g.D, { x: g.P.x, y: g.P.y - gap, vx: 0, vy: 0 });
  GM.step(g, { ...AIM, shot: true });
  let odds = null;
  for (let i = 1; i < 200 && g.shot.state === "shooting"; i++) {
    const at = ms === null ? g.shot.line : ms;
    if (g.shot.t + GM.TICK*1000 > at) { odds = GM.releaseOdds(g); GM.step(g, AIM); break; }
    GM.step(g, { ...AIM, shot: true });
  }
  return { line: g.shot.line ?? g.last.line, odds, g };
}

ftest("In the game an anchor is the game as it was, and the rim protector is a big", () => {
  const g = GM.create({ seed: 1 }), a = GM.create({ seed: 1, frames: { P: FR.FRAME.ANCHOR, D: FR.FRAME.ANCHOR } });
  GM.step(g, AIM); GM.step(a, AIM);
  for (const x of [g, a]) {
    check(x.P.riseMs === GM.C.RISE && x.P.reachD === 0 && x.P.shotJumpD === 0, `handler ${JSON.stringify(x.P)}`);
    check(x.D.stand === 8.2 && x.D.len === 1 && x.D.arm === 2.6 && x.D.jumpD === 0, `defender ${JSON.stringify(x.D)}`);
  }
  const big = FR.derive(FR.PRESETS.big);
  check(Math.abs(g.R.stand - (8.2 + big.dReach)) < 1e-9 && g.R.len === big.armK && g.R.jumpD < 0, `rim protector ${JSON.stringify(g.R)}`);
  return `rim protector: hand up at ${g.R.stand.toFixed(2)} ft standing, ${(g.R.stand + 2.2 + g.R.jumpD).toFixed(2)} ft at the top of a jump, length ${g.R.len.toFixed(2)}×`;
});

ftest("A taller shooter's release line is later, and the anchor's line is early for them", () => {
  const P = FR.PRESETS, guard = faceUp({ P: P.guard }, { gap: 12 }), wing = faceUp({ P: P.wing }, { gap: 12 }), big = faceUp({ P: P.big }, { gap: 12 });
  check(wing.line === GM.C.IDEAL && guard.line === GM.C.IDEAL - 40 && big.line === GM.C.IDEAL + 56, `lines ${guard.line} / ${wing.line} / ${big.line} ms`);
  const early = faceUp({ P: P.big }, { gap: 12, ms: GM.C.IDEAL });
  check(early.g.last.e < -GM.C.PERFECT_MS - 20 && Math.abs(big.g.last.e) <= GM.C.PERFECT_MS, `the big let go ${Math.round(early.g.last.e)} ms off at 520, ${Math.round(big.g.last.e)} ms on their own line`);
  return `release lines ${guard.line}, ${wing.line} and ${big.line} ms; the big at 520 ms is ${-Math.round(early.g.last.e)} ms early`;
});

ftest("A defender in your face: a big shoots over a guard, and a guard shooting over a big is buried", () => {
  const P = FR.PRESETS, c = (s, d) => faceUp({ P: P[s], D: P[d] }).odds;
  const bg = c("big", "guard"), ww = c("wing", "wing"), gb = c("guard", "big"), gg = c("guard", "guard"), bb = c("big", "big");
  const plain = faceUp({}).odds;
  check(Math.abs(ww.c - plain.c) < 1e-12 && ww.make === plain.make, `two anchors ${ww.c} against the game as it was ${plain.c}`);
  check(bg.c < gg.c && bg.c < ww.c && gb.c > ww.c && gb.c > bb.c, `contests: big over guard ${bg.c.toFixed(2)}, guards ${gg.c.toFixed(2)}, anchors ${ww.c.toFixed(2)}, bigs ${bb.c.toFixed(2)}, guard over big ${gb.c.toFixed(2)}`);
  check(bg.make > ww.make && ww.make > gb.make, `makes ${bg.make}, ${ww.make}, ${gb.make}`);
  return `from 3 ft, contest (make): big over guard ${bg.c.toFixed(2)} (${Math.round(bg.make*100)}%), anchors ${ww.c.toFixed(2)} (${Math.round(ww.make*100)}%), guard over big ${gb.c.toFixed(2)} (${Math.round(gb.make*100)}%)`;
});

ftest("Off the dribble: a guard gets going sooner and bounces it lower and quicker; a big is slower, heavier and wider", () => {
  const go = fr => {
    const g = GM.create({ seed: 3, frames: { P: fr, D: fr } }); GM.setDefender(g, "rimOn", false); GM.setDefender(g, "defOn", false);
    for (let i = 0; i < 30; i++) GM.step(g, AIM);
    const y0 = g.P.y; let n = 0, top = 0;
    while (y0 - g.P.y < 15 && n < 600) { GM.step(g, { ...AIM, u: true }); n++; top = Math.max(top, Math.hypot(g.P.vx, g.P.vy)); }
    return { s: n*GM.TICK, top, bounce: g.drib.top, period: g.drib.period, m: g.P.m, r: g.P.r, dTop: GM.C.DSPEED*g.D.speedK };
  };
  const P = FR.PRESETS, gd = go(P.guard), w = go(P.wing), b = go(P.big), plain = go(null);
  check(w.s === plain.s && w.top === plain.top && w.period === plain.period && w.m === 1 && w.r === GM.C.BODY.P, "the anchor moves as before");
  check(gd.s < w.s && w.s < b.s && gd.top > w.top && w.top > b.top, `15 ft in ${gd.s.toFixed(2)} / ${w.s.toFixed(2)} / ${b.s.toFixed(2)} s`);
  check(gd.bounce < w.bounce && w.bounce < b.bounce && gd.period < w.period && w.period < b.period, "the dribble's height and rhythm follow height");
  check(b.m > w.m && w.m > gd.m && b.r > w.r && w.r > gd.r && gd.dTop > b.dTop, "mass, width, and a defender's speed follow the body");
  return `15 ft from a stop: guard ${gd.s.toFixed(2)} s, wing ${w.s.toFixed(2)} s, big ${b.s.toFixed(2)} s (tops ${gd.top.toFixed(1)}, ${w.top.toFixed(1)}, ${b.top.toFixed(1)} ft/s); bounce ${gd.bounce.toFixed(2)} / ${b.bounce.toFixed(2)} ft every ${Math.round(gd.period)} / ${Math.round(b.period)} ms`;
});

ftest("Dunks are the body's: on the move the anchor and the big get the ball over the rim, and the guard can't", () => {
  const attempt = fr => {
    const g = GM.create({ seed: 4, frames: { P: fr } }); GM.setDefender(g, "rimOn", false); GM.setDefender(g, "defOn", false);
    const TOWARD = { ...AIM, u: true }, out = () => Math.hypot(RIM.x - g.P.x, RIM.y - g.P.y);
    for (let i = 0; i < 30; i++) GM.step(g, AIM);
    for (let i = 0; i < 600 && out() > 7; i++) GM.step(g, TOWARD);
    GM.step(g, { ...TOWARD, shot: true });
    for (let i = 1, n = Math.round((GM.C.LOAD + g.P.riseMs)/1000/GM.TICK); i < n; i++) GM.step(g, { ...TOWARD, shot: true });
    GM.step(g, TOWARD);
    return g.last.kind;
  };
  const P = FR.PRESETS, kinds = ["guard", "wing", "long", "big"].map(k => attempt(P[k]));
  check(kinds.join() === "layup,dunk,dunk,dunk", `from a drive: ${kinds.join(", ")}`);
  return `driving in and going up from 7 ft: guard ${kinds[0]}, anchor ${kinds[1]}, long wing ${kinds[2]}, big ${kinds[3]}`;
});

ftest("Blocks: tight contests between two of a size are blocked about 1 in 10; a big blocks a guard far more than the other way", () => {
  // the defender 2.2 to 3.4 ft off, straight in front or to either side, from 15 and 20 ft, over a few seeds
  const rate = (s, d) => {
    let n = 0, b = 0;
    for (const dist of [2.2, 2.6, 3.0, 3.4]) for (const ang of [-0.5, 0, 0.5]) for (const at of [15, 20]) for (let seed = 1; seed <= 3; seed++) {
      const g = GM.create({ seed, frames: { P: FR.PRESETS[s], D: FR.PRESETS[d] } }); GM.setDefender(g, "rimOn", false);
      Object.assign(g.P, { x: RIM.x, y: RIM.y + at, vx: 0, vy: 0 });
      for (let i = 0; i < 60; i++) GM.step(g, AIM);
      Object.assign(g.D, { x: g.P.x + Math.sin(ang)*dist, y: g.P.y - Math.cos(ang)*dist, vx: 0, vy: 0 });
      GM.step(g, { ...AIM, shot: true });
      for (let i = 1; i < 200 && g.shot.state === "shooting"; i++) {
        if (g.shot.t + GM.TICK*1000 > g.shot.line) { n++; b += GM.releaseOdds(g, 100).block; break; }
        GM.step(g, { ...AIM, shot: true });
      }
    }
    return b/n;
  };
  const ww = rate("wing", "wing"), gb = rate("guard", "big"), bg = rate("big", "guard");
  check(ww > 0.03 && ww < 0.2, `two anchors: ${Math.round(ww*100)}% blocked`);
  check(gb > 3*ww && bg < ww, `a big on a guard ${Math.round(gb*100)}%, a guard on a big ${Math.round(bg*100)}%`);
  return `blocked: ${Math.round(ww*100)}% between two anchors, ${Math.round(gb*100)}% of a guard by a big, ${Math.round(bg*100)}% of a big by a guard`;
});

if (require.main === module) {
  let pass = 0;
  for (const t of frameTests) {
    try { const info = t.fn(); pass++; console.log(`PASS  ${t.name}\n      ${info || ""}`); }
    catch (e) { console.log(`FAIL  ${t.name}\n      ${e.message}`); }
  }
  console.log(`\n${pass}/${frameTests.length} passed`);
  if (pass < frameTests.length) process.exitCode = 1;
}
module.exports = { frameTests };
