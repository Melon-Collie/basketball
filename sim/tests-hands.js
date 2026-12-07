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
  // (one that never goes for the ball: the dribble ends the check-ball grace at once, and a swipe would get there first)
  const g = GM.create({ seed: 11, rules: true }); GM.setDefender(g, "rimOn", false); g.params.sag = 3; g.params.gamble = 0;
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

htest("The AI against the AI, two on two: it goes for the ball, some of it comes off, and only a swipe fouls", () => {
  let goes = 0, swipes = 0, took = 0, reach = 0, atRest = 0, stops = 0;
  for (const seed of [6, 7]) {
    const g = GM.create({ seed, rules: true, watch: true }); GM.setMates(g, true);
    let phase = g.flow.phase, was = false, ref = g.ref, going = false;
    for (let i = 0; i < 120*60*6; i++) {
      GM.step(g, IDLE);
      if (g.D.reach && !going) goes++; going = !!g.D.reach;
      if (g.D.swipeT >= 0 && !was) swipes++; was = g.D.swipeT >= 0;
      if (g.ref !== ref && g.ref && /Stripped|Picked clean|Knocked loose/.test(g.ref.what)) took++; ref = g.ref;
      if (g.flow.phase !== phase && g.flow.phase === "dead") { stops++; if (g.flow.why === "Reach-in foul") { reach++; if (!(g.D.swipeT >= 0)) atRest++; } }
      phase = g.flow.phase;
    }
  }
  check(goes >= 10 && swipes >= 6 && took >= 3, `went for it ${goes} times, ${swipes} swipes, ${took} came off`);
  check(atRest === 0, `${atRest} of ${reach} reach-ins from a hand that wasn't swiping`);
  check(reach < swipes/3, `${reach} reach-ins from ${swipes} swipes`);
  return `12 minutes: went for it ${goes} times, ${swipes} swipes; the ball taken or knocked loose ${took} times, ${reach} reach-ins (all mid-swipe) in ${stops} stoppages`;
});

// The ball held in a triple threat 3.4 ft from the AI, which is a step past its arm's reach. gamble: the share of its
// chances it goes for.
function heldOut(gamble) {
  const g = GM.create({ seed: 2, rules: true }); GM.setDefender(g, "rimOn", false); g.flow.grace = 0; g.params.gamble = gamble;
  put(g.P, 25, 25); put(g.D, 25, 21.6); Object.assign(g.D, { hx: 25, hy: 22.45 });
  GM.step(g, at(25, 20));
  return g;
}
htest("The AI steps in and swipes at a ball held out in front of it; one ripped away as it comes leaves it beaten", () => {
  // held out at it: it steps in, keeps its hand back, and swipes once the arm will get there
  const take = heldOut(1), leave = heldOut(0), gap0 = Math.hypot(take.P.x - take.D.x, take.P.y - take.D.y);
  let gap = 99, swung = -1;
  for (let i = 0; i < 180 && take.flow.phase === "live"; i++) {
    GM.step(take, at(take.D.x, take.D.y)); GM.step(leave, at(leave.D.x, leave.D.y));
    if (take.D.swipeT >= 0 && swung < 0) { swung = i; gap = Math.hypot(take.P.x - take.D.x, take.P.y - take.D.y); }
  }
  check(swung >= 0 && gap < gap0 - 0.4 && take.ref && take.ref.what === "Stripped", `stepped from ${gap0.toFixed(2)} to ${gap.toFixed(2)} ft, then: ${take.ref && take.ref.what}`);
  check(leave.D.swipeT < 0 && !leave.ref && leave.hold.state === "pivot", `at gamble 0 it lets it be: ${leave.ref && leave.ref.what}`);
  // ripped away as it steps in, and a drive past it: against the same drive with the AI staying home
  const rimGap = g => Math.hypot(g.D.x - RIM.x, g.D.y - RIM.y) - Math.hypot(g.P.x - RIM.x, g.P.y - RIM.y);
  const drive = gamble => {
    const g = heldOut(gamble);
    for (let i = 0; i < 10; i++) GM.step(g, at(g.D.x, g.D.y));            // it starts its step in
    GM.step(g, at(25, 30)); for (let i = 0; i < 6; i++) GM.step(g, at(30, 30));
    GM.step(g, at(30, 30, { gather: true }));
    let past = -99, swiped = false;
    for (let i = 0; i < 120; i++) { GM.step(g, at(30, 22, i < 50 ? { r: true, u: true } : { u: true })); swiped = swiped || g.D.swipeT >= 0; past = Math.max(past, rimGap(g)); }
    check(!g.ref, `nothing should have come of it: ${g.ref && g.ref.what}`);
    return { past, swiped };
  };
  const whiff = drive(1), home = drive(0);
  check(whiff.swiped && !home.swiped && whiff.past > 0 && whiff.past > home.past + 1, `nearer the rim than the defender: ${whiff.past.toFixed(2)} ft past a swipe, ${home.past.toFixed(2)} against it staying home`);
  return `stepped in from ${gap0.toFixed(1)} to ${gap.toFixed(1)} ft and stripped it; ripped away and driven: ${whiff.past.toFixed(1)} ft past it, against ${home.past.toFixed(1)} with it staying home`;
});

htest("Every call says why: what was called, on whom, and the numbers behind it", () => {
  const shove = posted();
  for (let i = 0; i < 40; i++) GM.step(shove, [at(27, 19, { post: true }), at(shove.P.x, shove.P.y)]);
  for (let i = 0; i < 40 && shove.flow.phase === "live"; i++) GM.step(shove, [at(27, 19, { post: true }), at(shove.P.x, shove.P.y + 2)]);
  const r1 = shove.ref;
  check(r1 && r1.what === "Push" && r1.by === shove.D.side && /straightened \d+\.\d+ ft/.test(r1.why), `push: ${JSON.stringify(r1)}`);
  // a turnaround with the bar left on: the shooting foul says which kind
  const up = posted();
  for (let i = 0; i < 40; i++) GM.step(up, [at(27, 19, { post: true }), at(up.P.x, up.P.y)]);
  for (let i = 0; i < 70; i++) GM.step(up, [at(RIM.x, RIM.y, { shot: i < 62, post: true }), at(up.P.x, up.P.y)]);
  const r2 = up.ref;
  check(r2 && r2.what === "Arm bar" && r2.why.length > 10, `arm bar: ${JSON.stringify(r2)}`);
  // a ball knocked loose by a still hand
  const g = GM.create({ seed: 11, rules: true }); GM.setDefender(g, "rimOn", false); g.params.sag = 3; g.params.gamble = 0;
  GM.step(g, { ...IDLE, gather: true });
  for (let i = 0; i < 960 && !g.flow.loose && g.flow.phase === "live"; i++) GM.step(g, IDLE);
  const r3 = g.ref;
  check(r3 && r3.what === "Knocked loose" && /wasn't swiping/.test(r3.why), `knocked loose: ${JSON.stringify(r3)}`);
  // a new game clears it
  check(GM.create({ seed: 1 }).ref === null, "a new game starts with no call");
  return [r1, r2, r3].map(r => `${r.what}: ${r.why}`).join(" | ");
});

htest("At the check the ball is safe for the grace, or until the handler does something", () => {
  // the AI always goes for an open ball (gamble 1), from close: standing still with it, it can't be had for 3 s; a step,
  // a dribble, a fake or a pass ends the grace at once
  const fresh = () => { const g = GM.create({ seed: 5, rules: true }); GM.setDefender(g, "rimOn", false); g.params.gamble = 1; g.params.sag = 1.5; return g; };
  const still = fresh(); let lost = -1;
  for (let i = 0; i < 6*120 && lost < 0; i++) { GM.step(still, IDLE); if (still.flow.phase !== "live" || still.flow.loose) lost = still.simT; }
  check(lost < 0 || lost > GM.RULES.GRACE, `standing still, lost ${lost.toFixed(2)} s in, inside the ${GM.RULES.GRACE} s grace`);
  const acts = { step: { l: true }, dribble: { gather: true }, fake: { shot: true }, post: { post: true } }, ended = [];
  for (const [name, inp] of Object.entries(acts)) {
    const g = fresh();
    for (let i = 0; i < 30; i++) GM.step(g, IDLE);
    check(g.flow.grace > 0, `${name}: the grace should still be on before anything is done`);
    GM.step(g, { ...IDLE, ...inp });
    check(g.flow.grace <= 0, `${name}: the grace should end, ${g.flow.grace.toFixed(2)} s left`);
    ended.push(name);
  }
  return `standing still: ${lost < 0 ? "kept it for 6 s" : `lost ${lost.toFixed(1)} s in`}; ended by ${ended.join(", ")}`;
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
