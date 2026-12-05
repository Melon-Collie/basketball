// Facing, screens and boxing out (design doc: "Facing" and "Screens and boxing out"), played from scripted input: a
// defender faces one way and pays for it in speed, reach and contact; Space off the ball sets a screen on offense and
// boxes out on defense once a shot is up; the AI fights round a screen, and comes off one a person sets for it.
//
//   node sim/tests-screen.js
const GM = require("./game.js");

const tests = [];
function stest(name, fn) { tests.push({ name, fn }); }
function check(cond, msg) { if (!cond) throw new Error(msg); }
const RIM = GM.HOOP, C = GM.C;
const IDLE = { u: false, d: false, l: false, r: false, x: RIM.x, y: RIM.y, shot: false };
const ang = (a, b) => Math.abs(Math.atan2(Math.sin(a - b), Math.cos(a - b)));
const speed = b => Math.hypot(b.vx, b.vy);
// Two people, no rules: side 0 has the ball at the top, side 1 guards it with the on-ball defender (its keys are
// the second input). Everyone stands where they are put.
function duo(seed = 3) { const g = GM.create({ seed, duo: true }); GM.setDefender(g, "rimOn", false); return g; }
const put = (b, x, y) => Object.assign(b, { x, y, vx: 0, vy: 0 });
const steps = (g, n, inputs) => { for (let i = 0; i < n; i++) GM.step(g, typeof inputs === "function" ? inputs(i) : inputs); };

stest("A defender faces their cursor, turns at a set rate, and faces the ball while holding Shift", () => {
  const g = duo(); put(g.P, 25, 30); put(g.D, 25, 22);
  steps(g, 30, [IDLE, { ...IDLE, x: 25, y: 40 }]);                    // cursor straight up the floor, past the handler
  check(ang(g.D.fa, Math.PI/2) < 0.05, `facing the cursor: ${g.D.fa.toFixed(2)}`);
  let n = 0; for (; n < 120 && ang(g.D.fa, -Math.PI/2) > 0.05; n++) GM.step(g, [IDLE, { ...IDLE, x: 25, y: 5 }]);   // and then behind them
  const t = n*GM.TICK, want = (Math.PI - 0.05)/C.FACE_TURN;
  check(Math.abs(t - want) < 0.03, `half a turn should take about ${want.toFixed(2)} s: ${t.toFixed(2)}`);
  steps(g, 40, [IDLE, { ...IDLE, x: 10, y: 22, gather: true }]);       // Shift: the ball, whatever the cursor says
  const toBall = Math.atan2(g.P.y - g.D.y, g.P.x - g.D.x);
  check(ang(g.D.fa, toBall) < 0.1, `holding Shift should face the ball: ${g.D.fa.toFixed(2)} against ${toBall.toFixed(2)}`);
  return `half a turn in ${t.toFixed(2)} s; Shift turns them to the ball`;
});

stest("Facing decides speed: forward and sliding at full speed, backpedalling slower", () => {
  const top = keys => {
    const g = duo(); put(g.P, 45, 44); put(g.D, 25, 22);
    steps(g, 90, () => [IDLE, { ...IDLE, ...keys, x: g.D.x, y: g.D.y + 15 }]);   // facing straight up the floor the whole time
    return speed(g.D);
  };
  const fwd = top({ d: true }), side = top({ r: true }), back = top({ u: true });
  check(Math.abs(fwd - side) < 0.1 && Math.abs(fwd - C.DEF_SPEED) < 0.2, `forward and sideways at full speed: ${fwd.toFixed(1)}, ${side.toFixed(1)}`);
  check(Math.abs(back - C.DEF_SPEED*C.BACK_K) < 0.2, `backpedalling at ${C.BACK_K} of it: ${back.toFixed(1)}`);
  return `forward ${fwd.toFixed(1)}, sliding ${side.toFixed(1)}, backpedalling ${back.toFixed(1)} ft/s`;
});

stest("The hand only reaches in front: facing the ball, a cursor behind you leaves it at the edge of what you can reach", () => {
  const g = duo(); put(g.P, 25, 30); put(g.D, 25, 22);
  steps(g, 60, [IDLE, { ...IDLE, x: 25, y: 19, gather: true }]);      // facing the ball, cursor straight behind
  const hand = Math.atan2(g.D.hy - g.D.y, g.D.hx - g.D.x), off = ang(hand, g.D.fa);
  check(Math.abs(off - C.REACH_A) < 0.05, `the hand should stop ${C.REACH_A} rad round: ${off.toFixed(2)}`);
  steps(g, 60, [IDLE, { ...IDLE, x: 25, y: 19 }]);                    // let go of Shift: you turn, and it reaches there
  const hand2 = Math.atan2(g.D.hy - g.D.y, g.D.hx - g.D.x);
  check(ang(hand2, -Math.PI/2) < 0.1, `turned to it, the hand gets there: ${hand2.toFixed(2)}`);
  return `the hand stopped ${off.toFixed(2)} rad round from straight ahead`;
});

stest("Square is solid: a handler running into a set defender moves one side-on further than one facing them", () => {
  const pushed = cursor => {
    const g = duo(); put(g.P, 25, 26); put(g.D, 25, 22);
    steps(g, 40, [IDLE, { ...IDLE, ...cursor }]);                      // set, facing as asked
    const y0 = g.D.y;
    steps(g, 90, [{ ...IDLE, u: true, x: 25, y: 5 }, { ...IDLE, ...cursor }]);
    return y0 - g.D.y;
  };
  const square = pushed({ x: 25, y: 40 }), side = pushed({ x: 40, y: 22 });
  check(side > square + 0.15, `side-on should give more ground: ${side.toFixed(2)} ft against ${square.toFixed(2)}`);
  return `square gave ${square.toFixed(2)} ft, side-on ${side.toFixed(2)} ft`;
});

stest("Space once a shot is up is a box-out: wider, back to the shooter, and only a shuffle", () => {
  const g = duo(); put(g.P, 25, 21); put(g.D, 25, 17);
  steps(g, 30, [IDLE, { ...IDLE, x: 25, y: 30 }]);
  const r0 = GM.bodyR(g.D);
  GM.step(g, [{ ...IDLE, shot: true }, IDLE]); steps(g, 61, [{ ...IDLE, shot: true }, IDLE]); GM.step(g, [IDLE, IDLE]);   // up, and let go at the top
  check(g.shot.state === "flight", `the shot should be up: ${g.shot.state}`);
  steps(g, 40, [IDLE, { ...IDLE, post: true, l: true, x: 25, y: 30 }]);
  const away = Math.atan2(g.D.y - g.P.y, g.D.x - g.P.x);
  check(g.D.boxing && GM.bodyR(g.D) > r0*1.1, `boxing out, wide: ${g.D.boxing}, ${GM.bodyR(g.D).toFixed(2)} against ${r0.toFixed(2)} ft`);
  check(ang(g.D.fa, away) < 0.15, `back to the shooter: facing ${g.D.fa.toFixed(2)}, away from them ${away.toFixed(2)}`);
  check(speed(g.D) <= C.DEF_SPEED*C.BOX_SPEED + 0.1, `a shuffle: ${speed(g.D).toFixed(1)} ft/s`);
  return `${GM.bodyR(g.D).toFixed(2)} ft wide against ${r0.toFixed(2)}, shuffling at ${speed(g.D).toFixed(1)} ft/s`;
});

// Two against two in the shot lab, with your AI teammate on the ball at the top and you beside its defender.
function screenSetup(seed, screen) {
  const g = GM.create({ seed, mates: true }); g.mate.cd = 1e9;
  for (let i = 0; i < 60; i++) GM.step(g, { ...IDLE, x: g.T.x, y: g.T.y });
  for (let i = 0; i < 400 && g.P.main; i++) GM.step(g, { ...IDLE, x: g.T.x, y: g.T.y, pass: i === 0 });   // to your teammate
  check(!g.P.main && g.T.main, "the teammate should have the ball, and you be off it");
  put(g.P, 25, 26); put(g.D, 25, 21.5); put(g.T, 27.4, 21.5); put(g.R, 34, 15);   // you at the defender's left shoulder (from the handler's side)
  Object.assign(g.ao, { act: "size", t: 0, sx: 25, sy: 26, think: 0.3 });
  const me = { ...IDLE, post: screen, x: 27.4, y: 30 };
  // ahead: how much nearer the rim the handler gets than their defender, at the most
  const toRim = b => Math.hypot(b.x - RIM.x, b.y - RIM.y);
  let ahead = -99, used = false, held = 0;
  for (let i = 0; i < 150; i++) {
    GM.step(g, me);
    if (g.ao.why === "off the screen") used = true;
    held = Math.max(held, g.D.scrT);
    ahead = Math.max(ahead, toRim(g.D) - toRim(g.P));
  }
  return { g, ahead, used, held };
}

stest("Space off the ball is a screen: planted, wide, and going nowhere until it is let go", () => {
  const g = GM.create({ seed: 4, mates: true }); g.mate.cd = 1e9;
  for (let i = 0; i < 400 && g.P.main; i++) GM.step(g, { ...IDLE, x: g.T.x, y: g.T.y, pass: i === 0 });
  for (let i = 0; i < 120; i++) GM.step(g, { ...IDLE, x: g.T.x, y: g.T.y });   // the ball caught and settled
  const x0 = g.T.x, y0 = g.T.y;
  steps(g, 60, { ...IDLE, post: true, r: true, x: x0 + 5, y: y0 });
  check(g.T.screen && g.T.wide && Math.hypot(g.T.x - x0, g.T.y - y0) < 0.3, `set and still: ${g.T.screen}, moved ${Math.hypot(g.T.x - x0, g.T.y - y0).toFixed(2)} ft`);
  steps(g, 30, { ...IDLE, r: true, x: x0 + 5, y: y0 });
  check(!g.T.screen && g.T.x > x0 + 1, `let go, they move again: ${(g.T.x - x0).toFixed(1)} ft`);
  return `held for 0.5 s, then ${(g.T.x - x0).toFixed(1)} ft in 0.25 s once let go`;
});

stest("The AI comes off a screen you set, and its defender is held up on you before going round", () => {
  const seeds = [1, 2, 3, 4, 5];
  const on = seeds.map(s => screenSetup(s, true)), off = seeds.map(s => screenSetup(s, false));
  const used = on.filter(r => r.used).length;
  check(used >= 4, `the handler should use the screen: ${used} of ${seeds.length}`);
  const mean = (rs, k) => rs.reduce((s, r) => s + r[k], 0)/rs.length, aOn = mean(on, "ahead"), aOff = mean(off, "ahead");
  check(aOn > aOff + 2, `off a screen the handler should get by their defender: ${aOn.toFixed(1)} ft ahead against ${aOff.toFixed(1)} without`);
  const held = on.filter(r => r.held >= 0.25).length;
  check(held >= 3, `the defender should be held up on the screener a reaction time or more: ${held} of ${seeds.length}`);
  return `used ${used} of ${seeds.length}; the handler got ${aOn.toFixed(1)} ft ahead of their defender with the screen, ${aOff.toFixed(1)} ft without; held up ${held} of ${seeds.length}`;
});

stest("The same seed and the same screens give the same game", () => {
  const a = GM.digest(screenSetup(2, true).g), b = GM.digest(screenSetup(2, true).g);
  check(a === b, `${a}\n${b}`);
  return a.split(",").slice(0, 2).join(", ") + "…";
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
