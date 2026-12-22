// A stick's input (design doc: "A controller"): movement by how far it is pushed, a pass aimed by its direction, and
// facing off the ball, played from scripted input.
//
//   node sim/tests-stick.js
const GM = require("./game.js");

const tests = [];
function stest(name, fn) { tests.push({ name, fn }); }
function check(cond, msg) { if (!cond) throw new Error(msg); }
const C = GM.C, TICK = GM.TICK;
const put = (b, x, y) => Object.assign(b, { x, y, vx: 0, vy: 0 });
const speed = b => Math.hypot(b.vx, b.vy);
const run = (g, input, n) => { for (let i = 0; i < n; i++) GM.step(g, typeof input === "function" ? input(i) : input); };

// Alone in the shot lab with the ball on the floor, at the top: no defenders in the way.
function solo() {
  const g = GM.create({ seed: 5 }); GM.setDefender(g, "defOn", false); GM.setDefender(g, "rimOn", false);
  put(g.P, 25, 34);
  if (g.hold.state !== "none") run(g, { x: 27, y: 34, gather: true }, 2);       // out of a triple threat, onto the dribble
  run(g, { x: 27, y: 34 }, 30);
  check(g.hold.state === "none", `should be dribbling: ${g.hold.state}`);
  return g;
}
// Two against two in the shot lab, the teammate standing still unless asked to cut.
const mates = (opts = {}) => { const g = GM.create({ seed: 4, mates: true, ...opts }); g.mate.cd = 1e9; return g; };
// Hold the pass button `hold` ticks with the stick as `stick(i)` says, until the ball has gone. Returns the tick.
function pass(g, stick, hold = 1) {
  for (let i = 0; i < 400; i++) {
    const s = stick(i);
    GM.step(g, { x: g.P.x, y: g.P.y, px: s.x, py: s.y, pass: i < hold });
    if (g.ball && g.ball.phase === "pass") return i;
  }
  return null;
}
const heading = g => { const a = g.ball.path[0], b = g.ball.path[12]; return Math.atan2(b.y - a.y, b.x - a.x); };
const turn = (a, b) => Math.abs(Math.atan2(Math.sin(a - b), Math.cos(a - b)));

stest("A stick all the way is the keys; half way is half the speed, and it goes the way it points, not one of eight", () => {
  const k = solo(), s = solo();
  run(k, { x: 27, y: 34, r: true }, 120); run(s, { x: 27, y: 34, mx: 1, my: 0 }, 120);
  check(k.P.x === s.P.x && k.P.y === s.P.y, `a full stick should match the key exactly: ${k.P.x} against ${s.P.x}`);
  const h = solo(); run(h, { x: 27, y: 34, mx: 0.5, my: 0 }, 180);
  check(Math.abs(speed(h.P) - 0.5*C.DRIB_SPEED*h.P.speedK) < 0.05, `half a stick: ${speed(h.P).toFixed(2)} ft/s`);
  const a = 0.3, d = solo(); run(d, { x: 27, y: 34, mx: Math.cos(a), my: -Math.sin(a) }, 120);
  const went = Math.atan2(-d.P.vy, d.P.vx);
  check(Math.abs(went - a) < 0.01, `pushed at ${a} rad, went at ${went.toFixed(3)}`);
  const o = solo(); run(o, { x: 27, y: 34, mx: 3, my: 0 }, 180);
  check(speed(o.P) <= C.DRIB_SPEED*o.P.speedK + 1e-6, `a stick past 1 is no faster: ${speed(o.P).toFixed(2)} ft/s`);
  return `full ${speed(k.P).toFixed(1)} ft/s, half ${speed(h.P).toFixed(1)}, at ${went.toFixed(2)} rad`;
});

stest("With no stick sent, the keys are what they were; a stick sent and then not leaves nothing behind", () => {
  const g = solo(); run(g, { x: 27, y: 34, mx: 1, my: 0 }, 60);
  run(g, { x: 27, y: 34 }, 120);
  check(speed(g.P) < 0.01 && g.keys.mx === undefined, `it should stop when the stick is gone: ${speed(g.P).toFixed(2)} ft/s`);
  run(g, { x: 27, y: 34, l: true }, 120);
  check(g.P.vx < -C.DRIB_SPEED*g.P.speedK + 0.01, "and the keys move it again");
  return "stopped, then moved by a key";
});

stest("A pass is aimed by the stick as the ball leaves: at the teammate it is caught, wide of them it is a line nobody is on", () => {
  const g = mates(); run(g, { x: g.P.x, y: g.P.y }, 60);
  const toT = () => ({ x: g.T.x - g.P.x, y: g.T.y - g.P.y });
  // pressed with the stick the other way, brought round during the wind-up
  const t = pass(g, i => i < 8 ? { x: -toT().x, y: -toT().y } : toT());
  check(Math.abs(t - Math.round(C.WIND/TICK)) <= 1 && g.ball.kind === "chest", `a chest pass after the wind-up: ${g.ball.kind} at ${t}`);
  const want = Math.atan2(toT().y, toT().x);
  check(turn(heading(g), want) < 0.12, `it should go where the stick was when it left: ${heading(g).toFixed(2)} against ${want.toFixed(2)}`);
  for (let i = 0; i < 300 && g.ball; i++) GM.step(g, { x: g.P.x, y: g.P.y });
  check(g.drib.lastMove.startsWith("Caught"), `expected a catch: ${g.drib.lastMove}`);

  const w = mates(); run(w, { x: w.P.x, y: w.P.y }, 60);
  const a0 = Math.atan2(w.T.y - w.P.y, w.T.x - w.P.x), off = a0 + 2;
  pass(w, () => ({ x: Math.cos(off), y: Math.sin(off) }));
  check(turn(heading(w), off) < 0.02, `aimed at ${off.toFixed(2)}, went at ${heading(w).toFixed(2)}`);
  const far = Math.hypot(w.ball.to.x - w.ball.from.x, w.ball.to.y - w.ball.from.y);
  check(Math.abs(far - C.PASS_RANGE) < 0.5, `with nobody along the line it is thrown for ${C.PASS_RANGE} ft: ${far.toFixed(1)}`);
  for (let i = 0; i < 400 && w.ball; i++) GM.step(w, { x: w.P.x, y: w.P.y });
  check(!w.drib.lastMove.startsWith("Caught"), `nobody should catch it: ${w.drib.lastMove}`);
  return `caught when aimed; ${w.drib.lastMove.toLowerCase()} when 2 rad wide`;
});

stest("A stick at rest passes the way the body faces; a hold is still a lob, thrown as far as the teammate along the line", () => {
  const g = mates(); run(g, { x: g.P.x, y: g.P.y }, 60);
  const f = GM.bodyFrame(g).u;
  pass(g, () => ({ x: 0, y: 0 }));
  check(turn(heading(g), Math.atan2(f.y, f.x)) < 0.02, `it should go the way they face: ${heading(g).toFixed(2)}`);
  const l = mates(); run(l, { x: l.P.x, y: l.P.y }, 60);
  const d = { x: l.T.x - l.P.x, y: l.T.y - l.P.y }, gap = Math.hypot(d.x, d.y);
  pass(l, () => d, 60);
  const top = Math.max(...l.ball.path.map(p => p.z)), far = Math.hypot(l.ball.to.x - l.ball.from.x, l.ball.to.y - l.ball.from.y);
  check(l.ball.kind === "lob" && top > 9, `a lob, high: ${l.ball.kind}, ${top.toFixed(1)} ft`);
  check(Math.abs(far - gap) < 2.5, `thrown for where the teammate is, ${gap.toFixed(1)} ft: ${far.toFixed(1)}`);
  return `a lob ${top.toFixed(1)} ft high, for ${far.toFixed(1)} ft`;
});

// You off the ball: pass to the teammate, who has it from then on.
function offBall() {
  const g = mates({ rules: true }); g.flow.grace = 0;
  run(g, { x: g.T.x, y: g.T.y }, 30);
  for (let i = 0; i < 400 && !(g.T.main && !g.ball); i++) GM.step(g, { x: g.T.x, y: g.T.y, pass: i < 2 });
  check(g.T.main && !g.P.main, "the teammate should have the ball, and you be off it");
  return g;
}
stest("Off the ball, gather turns you to the ball at the defender's rate, and running away from it costs what a backpedal does", () => {
  const free = offBall(), away = g => { const d = Math.hypot(g.T.x - g.P.x, g.T.y - g.P.y); return { mx: (g.T.x - g.P.x)/d, my: (g.T.y - g.P.y)/d }; };
  run(free, i => ({ x: free.T.x, y: free.T.y, ...away(free) }), 90);
  check(free.T.fa === null, "with nothing held there is no facing");
  const vFree = speed(free.T);
  check(Math.abs(vFree - C.PSPEED*free.T.speedK) < 0.3, `and full speed any way: ${vFree.toFixed(1)} ft/s`);

  const g = offBall();
  run(g, i => ({ x: g.T.x, y: g.T.y, ...away(g) }), 60);
  const a0 = Math.atan2(g.T.vy, g.T.vx);
  GM.step(g, { x: g.T.x, y: g.T.y, ...away(g), gather: true });
  check(g.T.fa !== null && turn(g.T.fa, a0) <= C.FACE_TURN*TICK + 1e-6, `the turn starts from the way they were running: ${g.T.fa}`);
  let ticks = 1; const toBall = () => Math.atan2(g.P.y - g.T.y, g.P.x - g.T.x);
  while (turn(g.T.fa, toBall()) > 0.02 && ticks < 200) { GM.step(g, { x: g.T.x, y: g.T.y, ...away(g), gather: true }); ticks++; }
  const took = ticks*TICK;
  check(took > 0.25 && took < 0.4, `about a third of a second for the half turn: ${took.toFixed(2)} s`);
  run(g, i => ({ x: g.T.x, y: g.T.y, ...away(g), gather: true }), 90);
  const vBack = speed(g.T);
  check(Math.abs(vBack - C.BACK_K*C.PSPEED*g.T.speedK) < 0.3, `facing the ball, straight away from it: ${vBack.toFixed(1)} ft/s against ${vFree.toFixed(1)}`);
  run(g, i => ({ x: g.T.x, y: g.T.y }), 5);
  check(g.T.fa === null, "let go, the facing is gone");
  return `turned in ${took.toFixed(2)} s; ${vBack.toFixed(1)} ft/s facing the ball, ${vFree.toFixed(1)} not`;
});

stest("Off the ball, a cursor only turns you where the input says it is one to face (a stick's), and not with the stick at rest", () => {
  const g = offBall(), at = () => ({ x: g.T.x + 6, y: g.T.y });
  run(g, () => at(), 40);
  check(g.T.fa === null, "a mouse's cursor is not a facing");
  run(g, () => ({ ...at(), look: true }), 60);
  check(g.T.fa !== null && turn(g.T.fa, 0) < 0.02, `a stick's is: facing ${g.T.fa}`);
  run(g, () => ({ x: g.T.x, y: g.T.y, look: true }), 3);
  check(g.T.fa === null, "at rest it is not");
  return "faces a stick held over, and nothing when it is at rest";
});

stest("A defender on a stick: half way is half the slide", () => {
  const g = GM.create({ seed: 3, duo: true }); GM.setDefender(g, "rimOn", false);
  put(g.P, 25, 34); put(g.D, 25, 22);
  const idle = { x: g.P.x, y: g.P.y };
  run(g, i => [idle, { x: g.P.x, y: g.P.y, mx: 0.5, my: 0 }], 150);
  const want = 0.5*C.DEF_SPEED*g.D.speedK;
  check(speed(g.D) > 0.75*want && speed(g.D) <= want + 0.05, `half a stick: ${speed(g.D).toFixed(2)} ft/s of ${want.toFixed(2)}`);
  return `${speed(g.D).toFixed(1)} ft/s`;
});

if (require.main === module) {
  let pass = 0;
  for (const t of tests) {
    try { const info = t.fn(); pass++; console.log(`PASS  ${t.name}\n      ${info || ""}`); }
    catch (e) { console.log(`FAIL  ${t.name}\n      ${e.message}`); }
  }
  console.log(`\n${pass}/${tests.length} passed`);
  if (pass < tests.length) process.exitCode = 1;
}
module.exports = { tests };
