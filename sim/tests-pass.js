// Passing and teammates (design doc: "Passing and teammates"): two against two, played from scripted input.
//
//   node sim/tests-pass.js
const GM = require("./game.js");

const tests = [];
function ptest(name, fn) { tests.push({ name, fn }); }
function check(cond, msg) { if (!cond) throw new Error(msg); }
const RIM = GM.HOOP, C = GM.C;

// A two against two in the shot lab (or under the rules), everyone where they start: you at the top with the ball,
// your teammate on the right wing, each defender between their man and the rim. The teammate doesn't cut unless asked.
const fresh = (opts = {}, cuts = false) => { const g = GM.create({ seed: 4, mates: true, ...opts }); if (!cuts) g.mate.cd = 1e9; return g; };
const settle = (g, at, n = 60) => { for (let i = 0; i < n; i++) GM.step(g, at()); };
const aimT = g => () => ({ x: g.T.x, y: g.T.y });
// Press the right button, hold it `hold` ticks, and keep the cursor where `at` says until the ball has gone.
function pass(g, at, { hold = 1, again = null } = {}) {
  let thrown = null;
  for (let i = 0; i < 400 && thrown === null; i++) {
    const press = i < hold || (again !== null && i >= again && i < again + 2);
    GM.step(g, { ...at(), pass: press });
    if (g.ball && g.ball.phase === "pass") thrown = i;
  }
  return thrown;
}
// Step until something happens to the ball in the air, keeping the cursor on `at`; returns what the last move was.
function flight(g, at, n = 300) {
  for (let i = 0; i < n && g.ball && g.ball.phase === "pass"; i++) GM.step(g, at());
  return g.drib.lastMove;
}
const peak = g => Math.max(...g.ball.path.map(p => p.z));

ptest("A tap is a chest pass: it goes 0.2 s after the press, to the cursor, and whoever catches it trades places with the passer", () => {
  const g = fresh({ rules: true }); settle(g, aimT(g));
  const me = { ...g.P }, mate = { ...g.T }, clock = g.flow.clock;
  const t = pass(g, aimT(g));
  check(Math.abs(t - Math.round(C.WIND/GM.TICK)) <= 1, `thrown ${t} ticks after the press`);
  check(g.ball.kind === "chest" && peak(g) < 6, `a chest pass, flat: ${g.ball.kind}, ${peak(g).toFixed(1)} ft at the top`);
  const caught = flight(g, aimT(g));
  check(caught === "Caught" || caught === "Caught on the move", `expected a catch: ${caught}`);
  // the teammate has it now: the bodies keep their identities and trade places in the rules
  check(!g.P.main && g.T.main && g.P.side === mate.side && Math.hypot(g.T.x - me.x, g.T.y - me.y) < 4, "the teammate should be the handler now, and you the one off the ball");
  check(!g.D.main && g.R.main, "and each defender still guarding their own man");
  check(g.hold.state === "pivot" && g.hold.live, "caught standing: a triple threat");
  check(g.flow.clock < clock - 0.3, `the shot clock keeps running: ${clock.toFixed(2)} to ${g.flow.clock.toFixed(2)}`);
  return `thrown ${t} ticks after the tap; ${caught}`;
});

ptest("Double click is a bounce pass: off the floor on the way and caught; a hold is a lob, higher the longer it is held", () => {
  const b = fresh(); settle(b, aimT(b));
  pass(b, aimT(b), { again: 6 });
  const path = b.ball.path, low = Math.min(...path.filter(p => p.t < b.ball.arriveT).map(p => p.z));
  check(b.ball.kind === "bounce" && low < 0.5, `a bounce pass that hits the floor: ${b.ball.kind}, lowest ${low.toFixed(2)} ft`);
  const caught = flight(b, aimT(b));
  check(caught.startsWith("Caught"), `the bounce pass should be caught: ${caught}`);
  const tops = [30, 84].map(hold => {
    const g = fresh(); settle(g, aimT(g));
    const t = pass(g, aimT(g), { hold });
    check(g.ball.kind === "lob" && t >= hold - 1, `a lob thrown on the let-go: ${g.ball.kind} at ${t}, held ${hold}`);
    return peak(g);
  });
  check(tops[1] > tops[0] + 3 && tops[1] > 12, `held longer, higher: ${tops.map(z => z.toFixed(1)).join(" and ")} ft`);
  return `bounce off the floor at ${low.toFixed(2)} ft; lobs topping out at ${tops.map(z => z.toFixed(1)).join(" and ")} ft`;
});

ptest("Magnetism pulls a pass aimed near the teammate toward them; with it off, it goes exactly where it is aimed", () => {
  const off = [50, 0].map(assist => {
    const g = fresh(); g.params.passAssist = assist; settle(g, aimT(g));
    const at = () => ({ x: g.T.x + 3, y: g.T.y + 2 });                // 3.6 ft off them
    pass(g, at);
    return Math.hypot(g.ball.to.x - g.T.x, g.ball.to.y - g.T.y);
  });
  check(Math.abs(off[0] - 1.8) < 0.3 && Math.abs(off[1] - 3.6) < 0.1, `aimed 3.6 ft off: ${off.map(d => d.toFixed(2)).join(" and ")} ft`);
  return `aimed 3.6 ft off, it goes ${off[0].toFixed(1)} ft off with it, ${off[1].toFixed(1)} ft without`;
});

ptest("A pass into a defender who has time to see it is intercepted; one thrown into them from close is knocked loose", () => {
  // the defender 9 ft off in the lane, standing: plenty of time
  // thrown straight at where the teammate's defender stands, well out
  const far = fresh({ rules: true }); settle(far, aimT(far));
  const spot = { x: far.R.x, y: far.R.y }, at = () => ({ x: spot.x + (spot.x - far.P.x)*0.3, y: spot.y + (spot.y - far.P.y)*0.3 });
  pass(far, at); const what = flight(far, at);
  check(what === "Intercepted" && far.flow.phase === "dead" && far.flow.next === "change", `expected an interception and a change: ${what}, ${far.flow.phase} ${far.flow.next}`);
  // the on-ball defender a step away, straight down the pass's line
  const near = fresh(); settle(near, aimT(near));
  const to = () => ({ x: near.P.x + 16, y: near.P.y - 3 });
  pass(near, to);
  const p0 = near.ball.path[0], on = near.ball.path.find(p => Math.hypot(p.x - p0.x, p.y - p0.y) > 2.6);
  Object.assign(near.D, { x: on.x, y: on.y + 0.4, vx: 0, vy: 0 });
  for (let i = 0; i < 20 && near.ball && near.ball.kind === "chest"; i++) GM.step(near, to());
  const first = near.drib.lastMove;
  check(first === "Deflected", `too quick to catch: ${first}`);
  return `from 9 ft: ${what}; from a step away: ${first}`;
});

ptest("In the air the right button is a jump pass: the ball goes at once, and coming down without it is no travel", () => {
  const g = fresh({ rules: true }); settle(g, aimT(g));
  GM.step(g, { ...aimT(g)(), shot: true });
  for (let i = 0; i < 40; i++) GM.step(g, { ...aimT(g)(), shot: true });   // up past the load
  GM.step(g, { ...aimT(g)(), shot: true, pass: true });
  check(g.ball && g.ball.phase === "pass" && g.drib.lastMove === "Jump pass", `expected a jump pass at once: ${g.drib.lastMove}`);
  for (let i = 0; i < 120; i++) GM.step(g, aimT(g)());
  check(g.stats.to === 0 && g.flow.phase === "live" && g.stats.fga === 0, `no travel, no shot: ${g.drib.lastMove}, ${g.flow.why}`);
  return g.drib.lastMove;
});

ptest("Caught on the move is gather steps with the dribble still there: Shift puts it on the floor", () => {
  const g = fresh({}, true); settle(g, aimT(g));
  // your teammate running at the rim from the wing, their defender left behind under the rim; lead them
  const lead = () => ({ x: g.T.x + g.T.vx*0.5, y: g.T.y + g.T.vy*0.5 });
  g.mate.cut = 0; g.mate.cd = 99;
  let what = "";
  for (let i = 0; i < 200 && !what.startsWith("Caught"); i++) {
    Object.assign(g.T, { vx: -9, vy: -6 });                            // keep them coming
    Object.assign(g.R, { x: RIM.x, y: RIM.y + 3, vx: 0, vy: 0 });
    GM.step(g, { ...lead(), pass: i === 0 });
    if (g.drib.lastMove.startsWith("Caught") || g.drib.lastMove === "Intercepted" || g.drib.lastMove === "Deflected") what = g.drib.lastMove;
  }
  check(what === "Caught on the move" && g.hold.state === "steps" && g.hold.live, `expected a catch on the move: ${what}, ${g.hold.state}`);
  return what;
});

ptest("Off the ball the right button calls for it, and your AI teammate gives it back", () => {
  const g = fresh({ rules: true }); settle(g, aimT(g));
  pass(g, aimT(g)); flight(g, aimT(g));
  check(!g.P.main, "your teammate should have it");
  // you, now T, stand where you are and call
  const me = () => ({ x: g.T.x, y: g.T.y });
  GM.step(g, { ...me(), pass: true });
  check(g.call > 0, "a call should be heard");
  let back = false;
  for (let i = 0; i < 240 && !back; i++) { GM.step(g, me()); back = g.P.main && g.drib.lastMove.startsWith("Caught"); }
  check(back, `it should come back: ${g.drib.lastMove}`);
  return "called, and it came back";
});

ptest("A pass to nobody is a loose ball: the clock keeps running, and out of bounds it goes against the passer", () => {
  const g = fresh({ rules: true }); settle(g, aimT(g));
  const at = () => ({ x: 49.5, y: 40 });                               // toward the far corner of the court, where nobody is
  g.mate.cd = 99;
  pass(g, at);
  const clock = g.flow.clock;
  let looseSeen = false;
  for (let i = 0; i < 600 && g.flow.phase === "live"; i++) { GM.step(g, at()); looseSeen = looseSeen || g.flow.loose || g.flow.why === "Out of bounds"; }
  check(looseSeen && g.flow.phase === "dead", `expected a loose ball, then a whistle: ${g.flow.why}`);
  check(g.flow.why === "Out of bounds" ? g.flow.next === "change" : true, `out of bounds should go against the passer: ${g.flow.next}`);
  check(g.flow.clock < clock, "the clock should have run on the loose pass");
  return `${g.flow.why}, ${g.flow.next}`;
});

ptest("One against one there is nobody to pass to: the right button does nothing", () => {
  const g = GM.create({ seed: 4, rules: true });
  for (let i = 0; i < 60; i++) GM.step(g, { x: 40, y: 20 });
  for (let i = 0; i < 60; i++) GM.step(g, { x: 40, y: 20, pass: i < 2 });
  check(!g.ball && !g.pass, "no pass one against one");
  return "nothing";
});

ptest("Online, each person plays their own body: on defense, the defender guarding their man wherever the ball is", () => {
  const g = GM.create({ seed: 4, rules: true, duo: true, mates: true });
  const idle = (x, y) => ({ x, y }), def = { x: 25, y: 20, l: true };
  for (let i = 0; i < 60; i++) GM.step(g, [{ ...idle(g.T.x, g.T.y) }, idle(25, 20)]);
  check(g.D.main && g.D.side === 1, "side 1's person guards side 0's, who has the ball");
  const x0 = g.D.x; for (let i = 0; i < 30; i++) GM.step(g, [idle(g.T.x, g.T.y), def]);
  check(g.D.x < x0 - 1, "and moves the on-ball defender");
  // the ball to side 0's AI teammate: now side 1's person is guarding off the ball
  let t = 0; for (; t < 200 && g.P.main; t++) GM.step(g, [{ ...idle(g.T.x, g.T.y), pass: t === 0 }, idle(25, 20)]);
  check(!g.P.main && g.R.main && g.R.side === 1, "after the catch, side 1's person is the off-ball defender");
  const r0 = g.R.x; for (let i = 0; i < 30; i++) GM.step(g, [idle(30, 30), def]);
  check(g.R.x < r0 - 1, "and their keys move that body");
  return "D, then R";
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
