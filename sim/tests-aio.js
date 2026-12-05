// The AI with the ball (design doc: "The AI with the ball"): alone, one against one, you play both ends, and when the
// other side has the ball the AI plays it against you. The defenders here are tools/aio.js's scripted ones, standing in
// for a person.
//
//   node sim/tests-aio.js
const GM = require("./game.js");
const FR = require("./frame.js");
const AIO = require("../tools/aio.js");

const tests = [];
function atest(name, fn) { tests.push({ name, fn }); }
function check(cond, msg) { if (!cond) throw new Error(msg); }
const RIM = GM.HOOP, IDLE = { u: false, d: false, l: false, r: false, x: RIM.x, y: RIM.y, shot: false };
// Hold the ball at the top until the shot clock runs out: the other side's ball.
function theirBall(g) {
  for (let i = 0; i < 4000 && !(g.flow.offense === 1 && g.flow.phase === "live"); i++) GM.step(g, IDLE);
  return g;
}
const count = (o, re) => Object.entries(o).filter(([k]) => re.test(k)).reduce((s, [, v]) => s + v, 0);
const all = o => Object.values(o).reduce((s, v) => s + v, 0);

atest("Playing both ends, the other side's ball is the AI's: it plays their body, and you guard it with yours", () => {
  const g = theirBall(GM.create({ seed: 3, rules: true, bothEnds: true, frames: { P: FR.PRESETS.guard, D: FR.PRESETS.big } }));
  check(g.P.side === 1 && g.D.side === 0, `the handler should be side 1's: ${g.P.side}, the defender side 0's: ${g.D.side}`);
  check(g.P.fr.h === FR.PRESETS.big.h && g.D.fr.h === FR.PRESETS.guard.h, `each body keeps its frame: handler ${g.P.fr.h} in, defender ${g.D.fr.h} in`);
  const x0 = g.D.x;
  for (let i = 0; i < 24; i++) GM.step(g, { ...IDLE, r: true });
  check(g.D.x > x0 + 1, `your keys move the defender: ${x0.toFixed(1)} to ${g.D.x.toFixed(1)}`);
  GM.step(g, { ...IDLE, shot: true });
  check(g.D.jumpT >= 0, "your button is the defender's jump");
  return `side 1's big has the ball, your guard moved ${(g.D.x - x0).toFixed(1)} ft and went up`;
});

atest("Off by default: side 0 has the ball every possession, as before", () => {
  const g = theirBall(GM.create({ seed: 3, rules: true }));
  check(g.P.side === 0, `the handler should still be yours: side ${g.P.side}`);
  const x0 = g.P.x;
  for (let i = 0; i < 60; i++) GM.step(g, { ...IDLE, gather: i < 2, r: i > 3 });
  check(g.P.x > x0 + 1, `your keys still move the handler: ${x0.toFixed(1)} to ${g.P.x.toFixed(1)}`);
  return "side 1's possession, played by you";
});

atest("Left alone, it scores, and it never runs out the clock", () => {
  const t = AIO.play("none", 40);
  check(t.pts/t.poss > 1.6, `${(t.pts/t.poss).toFixed(2)} points a possession`);
  check(!t.why["Shot clock violation"], `shot clock violations: ${t.why["Shot clock violation"]}`);
  return `${(t.pts/t.poss).toFixed(2)} points a possession, ${(t.t/t.poss).toFixed(1)} s each`;
});

atest("Guarded, every possession ends in a shot or a turnover inside the clock: no travelling, no three seconds", () => {
  const out = [];
  for (const kind of ["soft", "solid", "pressure"]) {
    const t = AIO.play(kind, 40), shots = all(t.shots);
    for (const bad of ["Shot clock violation", "Travelling", "Three seconds"]) check(!t.why[bad], `${kind}: ${bad} ${t.why[bad]}`);
    check(shots >= 0.7*t.poss, `${kind}: ${shots} shots in ${t.poss} possessions`);
    out.push(`${kind} ${(t.pts/t.poss).toFixed(2)}`);
  }
  return `points a possession: ${out.join(", ")}`;
});

atest("It reads the room it has: open threes against a sagging defender, none from the check against one in its face", () => {
  const soft = AIO.play("soft", 40), tight = AIO.play("pressure", 40);
  const open = count(soft.whys, /^three: open/), crowded = count(tight.whys, /^three: open, held/);
  check(open >= 8, `against a soft defender it should take open threes: ${open}`);
  check(crowded === 0, `against pressure it should not shoot from the check: ${crowded}`);
  return `${open} open threes against 7 ft of room, ${crowded} against 2.5 ft`;
});

atest("Its body decides its game: a big on a guard posts up, a guard on a big goes by them", () => {
  const big = AIO.play("solid", 50, { P: FR.PRESETS.guard, D: FR.PRESETS.big }), guard = AIO.play("solid", 50, { P: FR.PRESETS.big, D: FR.PRESETS.guard });
  const post = count(big.whys, /: (post|drop step)/), bigShots = all(big.shots), drives = count(guard.whys, /: (at the rim|euro|floater)/), guardShots = all(guard.shots);
  // (20%: before passive hands, the scripted defender's hand fouled the post-up about once a possession, and every
  // reach-in gave the big another start to post up from)
  check(post >= 0.2*bigShots, `the big should post up: ${post} of ${bigShots} shots`);
  check(count(guard.whys, /: post/) <= 0.06*guardShots && drives >= 0.6*guardShots, `the guard should drive, and post up rarely if ever: ${drives} of ${guardShots} shots, post ${count(guard.whys, /: post/)}`);
  return `big: ${post} of ${bigShots} shots out of the post; guard: ${drives} of ${guardShots} off drives`;
});

atest("The same seed and the same defending give the same game", () => {
  const run = () => {
    const g = theirBall(GM.create({ seed: 9, rules: true, bothEnds: true })), d = AIO.defender("solid");
    for (let i = 0; i < 3000; i++) GM.step(g, g.flow.offense === 1 ? d(g) : IDLE);
    return GM.digest(g);
  };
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
