// The defender's hand (design doc: "The defender's hand" and "The arm bar"), played from scripted input: a hand is
// passive unless it swipes (right click). Passive, it fouls nobody, stops at the handler's body, knocks loose a ball
// that comes into it, and on a posted-up player's back is an arm bar. A swipe takes the ball clean or fouls, and
// leaves the defender off balance. (Verticality, for shooting fouls, is in tests-rollback.js.)
//
//   node sim/tests-hands.js
const GM = require("./game.js");

const tests = [];
function htest(name, fn) { tests.push({ name, fn }); }
function check(cond, msg) { if (!cond) throw new Error(msg); }
const RIM = GM.HOOP, C = GM.C, TICK = GM.TICK;
const IDLE = { u: false, d: false, l: false, r: false, x: RIM.x, y: RIM.y, shot: false };
const at = (x, y, more = {}) => ({ ...IDLE, x, y, ...more });
const put = (b, x, y) => Object.assign(b, { x, y, vx: 0, vy: 0 }, b.hx !== undefined ? { hx: x, hy: y, hvx: 0, hvy: 0 } : {});   // a hand comes with its body
const speed = b => Math.hypot(b.vx, b.vy);
// Two people under the rules: side 0 has the ball, side 1 guards it.
function duo(seed = 3, rules = true) { const g = GM.create({ seed, duo: true, rules }); GM.setDefender(g, "rimOn", false); g.flow.grace = 0; return g; }

htest("A swipe leaves you off balance, slower, for a moment, and another has to wait", () => {
  const g = duo(); put(g.P, 25, 34); put(g.D, 25, 22);
  for (let i = 0; i < 60; i++) GM.step(g, [IDLE, at(40, 22, { r: true })]);
  const before = speed(g.D);
  GM.step(g, [IDLE, at(40, 22, { r: true, pass: true })]);              // swipe
  let slowest = 99, n = 0;
  for (; n < 120 && g.D.offT > 0; n++) { GM.step(g, [IDLE, at(40, 22, { r: true, pass: n % 2 === 0 })]); if (n > 30) slowest = Math.min(slowest, speed(g.D)); }
  check(Math.abs(n*TICK - (C.REACH_T + C.OFF_T)) < 0.03, `off balance for ${(n*TICK).toFixed(2)} s`);
  check(slowest < before*C.OFF_K + 0.3, `sliding at ${before.toFixed(1)} ft/s, off balance ${slowest.toFixed(1)}`);
  // pressing again during the swipe and its cooldown starts nothing new: only one swipe in that time
  const g2 = duo(); let swipes = 0, was = false;
  for (let i = 0; i < Math.round((C.REACH_T + C.SWIPE_CD - 0.05)/TICK); i++) {
    GM.step(g2, [IDLE, at(25, 30, { pass: i % 2 === 0 })]);
    if (g2.D.swipeT >= 0 && !was) swipes++; was = g2.D.swipeT >= 0;
  }
  check(swipes === 1, `pressing all through the swipe and its cooldown: ${swipes} swipes`);
  return `${before.toFixed(1)} ft/s down to ${slowest.toFixed(1)} for ${(n*TICK).toFixed(2)} s; one swipe per ${(C.REACH_T + C.SWIPE_CD).toFixed(2)} s`;
});

htest("A ball dribbled into a still hand is knocked loose: a live ball, the clock running, anyone's", () => {
  // dribbling on the spot with the ball out in front, against the AI playing 3 ft off: the ball bounces into its hand
  const g = GM.create({ seed: 11, rules: true }); GM.setDefender(g, "rimOn", false); g.params.sag = 3;
  GM.step(g, { ...IDLE, gather: true });
  let first = null, clock = 0;
  for (let i = 0; i < 960 && !first && g.flow.phase === "live"; i++) { GM.step(g, IDLE); if (g.flow.loose) { first = g.drib.lastMove; clock = g.flow.clock; } }
  check(first === "Knocked loose" && g.flow.phase === "live" && g.flow.lastTouch === "d", `"${first}", ${g.flow.phase}, "${g.flow.why}"`);
  for (let i = 0; i < 12 && g.flow.loose; i++) GM.step(g, IDLE);
  check(!g.flow.loose || g.flow.clock < clock - 0.05, `the shot clock runs on: ${clock.toFixed(2)} then ${g.flow.clock.toFixed(2)}`);
  for (let i = 0; i < 600 && g.flow.loose && g.flow.phase === "live"; i++) GM.step(g, IDLE);
  return `knocked loose ${g.simT.toFixed(1)} s in, live, and then: ${g.flow.loose ? "still loose" : g.flow.phase === "dead" ? g.flow.why : g.drib.lastMove}`;
});

// The handler posted up with their back to a player on defense 2 ft behind them, toward the rim.
function posted(seed = 4) {
  const g = duo(seed); put(g.P, 25, 17); put(g.D, 25, 15);
  GM.step(g, [at(27, 19, { gather: true }), at(25, 15)]);
  for (let i = 0; i < 60; i++) GM.step(g, [at(27, 19, { post: true }), at(g.D.x, g.D.y)]);
  check(g.drib.post, "the handler should be posted up");
  return g;
}
htest("A hand on a posted-up player's back is an arm bar: no foul, and it holds them off at the arm's length", () => {
  const free = posted(), bar = posted();
  let fouls = 0, closest = 99, closestFree = 99, on = 0;
  for (let i = 0; i < 240; i++) {
    GM.step(free, [at(27, 19, { post: true, u: true }), at(free.D.x, free.D.y)]);          // backing down, the hand in
    GM.step(bar, [at(27, 19, { post: true, u: true }), at(bar.P.x, bar.P.y)]);             // the cursor on their back
    if (bar.flow.phase !== "live") fouls++;
    if (bar.D.bar) on++;
    closest = Math.min(closest, Math.hypot(bar.P.x - bar.D.x, bar.P.y - bar.D.y)); closestFree = Math.min(closestFree, Math.hypot(free.P.x - free.D.x, free.P.y - free.D.y));
  }
  check(fouls === 0 && bar.flow.phase === "live", `an arm bar is no foul: ${bar.flow.why}`);
  check(on > 200 && bar.D.hand === 0, `the bar should be on most of the time, the hand down: ${on} of 240 ticks, hand ${bar.D.hand}`);
  check(closest > closestFree + 0.2, `held off: ${closest.toFixed(2)} ft at closest with the bar, ${closestFree.toFixed(2)} without`);
  return `on ${on} of 240 ticks; kept ${closest.toFixed(2)} ft off against ${closestFree.toFixed(2)} chest to back`;
});

htest("An arm bar that shoves them is a push, and one still on them as they go up is a shooting foul", () => {
  const shove = posted();
  for (let i = 0; i < 40; i++) GM.step(shove, [at(27, 19, { post: true }), at(shove.P.x, shove.P.y)]);
  for (let i = 0; i < 40 && shove.flow.phase === "live"; i++) GM.step(shove, [at(27, 19, { post: true }), at(shove.P.x, shove.P.y + 2)]);   // pushing through them
  check(shove.flow.why === "Push" && shove.flow.next === "keep", `pushing the arm out through them: ${shove.flow.phase}, "${shove.flow.why}"`);
  // a turnaround out of the post with the bar left on, and with the hand taken off as the shot starts
  const up = off => {
    const g = posted();
    for (let i = 0; i < 40; i++) GM.step(g, [at(27, 19, { post: true }), at(g.P.x, g.P.y)]);
    for (let i = 0; i < 70; i++) GM.step(g, [at(RIM.x, RIM.y, { shot: i < 62, post: true }), off && i > 4 ? at(g.D.x, g.D.y + 0.3) : at(g.P.x, g.P.y)]);
    return g.last;
  };
  const left = up(false), taken = up(true);
  check(left && left.foul === "Arm bar", `the bar left on: ${left && left.foul}`);
  check(taken && !taken.foul, `the hand off as they gather: ${taken && taken.foul}`);
  return `shoved: ${shove.flow.why}; left on through the shot: ${left.foul}; taken off: no foul (${taken.out.big})`;
});

htest("The AI puts an arm bar on a post-up, and takes it off as the shot starts", () => {
  let barred = 0, ticks = 0, fouls = {}, shots = 0;
  for (const seed of [1, 2, 3, 4]) {
    const g = GM.create({ seed, rules: true }); GM.setDefender(g, "rimOn", false); g.flow.grace = 0;
    put(g.P, 25, 17); put(g.D, 25, 15);
    GM.step(g, at(27, 19, { gather: true }));
    for (let i = 0; i < 200; i++) { GM.step(g, at(27, 19, { post: true, u: i < 120 })); if (i > 60) { ticks++; if (g.D.bar) barred++; } }
    for (let i = 0; i < 70; i++) GM.step(g, at(RIM.x, RIM.y, { shot: i < 62, post: true }));
    if (g.last) { shots++; if (g.last.foul) fouls[g.last.foul] = (fouls[g.last.foul] || 0) + 1; }
    if (g.flow.why && /Push|Reach/.test(g.flow.why)) fouls[g.flow.why] = (fouls[g.flow.why] || 0) + 1;
  }
  check(barred > 0.7*ticks, `the AI should have its arm bar on: ${barred} of ${ticks} ticks`);
  check(shots === 4 && !fouls["Arm bar"] && !fouls.Push, `${shots} shots; fouls ${JSON.stringify(fouls)}`);
  return `barred ${Math.round(100*barred/ticks)}% of the post-up; ${shots} shots out of it with no arm bar foul`;
});

htest("The AI against the AI, two on two: no reach-in fouls from a hand at rest", () => {
  const g = GM.create({ seed: 6, rules: true, watch: true }); GM.setMates(g, true);
  let reach = 0, stops = 0, phase = g.flow.phase;
  for (let i = 0; i < 120*60*6; i++) {
    GM.step(g, IDLE);
    if (g.flow.phase !== phase && g.flow.phase === "dead") { stops++; if (g.flow.why === "Reach-in foul") reach++; }
    phase = g.flow.phase;
  }
  check(stops > 20 && reach === 0, `${reach} reach-ins in ${stops} stoppages`);
  return `${stops} stoppages in 6 minutes, ${reach} reach-ins`;
});

htest("The same seed and the same swipes give the same game", () => {
  const run = () => { const g = posted(); for (let i = 0; i < 200; i++) GM.step(g, [at(27, 19, { post: i < 100, u: true }), at(g.P.x, g.P.y, { pass: i % 37 === 0 })]); return GM.digest(g); };
  const a = run(), b = run();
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
