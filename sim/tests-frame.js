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
