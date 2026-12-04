// Two against two with the AI (design doc: "Two against two with the AI"): offline, playing both ends, the other
// side's pair is the AI's and you guard your own man; watching, the AI plays all four. The numbers come from
// tools/team.js, which plays whole games with the AI on every body.
//
//   node sim/tests-team.js
const GM = require("./game.js");
const TEAM = require("../tools/team.js");

const tests = [];
function ttest(name, fn) { tests.push({ name, fn }); }
function check(cond, msg) { if (!cond) throw new Error(msg); }
const RIM = GM.HOOP, IDLE = { u: false, d: false, l: false, r: false, x: RIM.x, y: RIM.y, shot: false };
const all = o => Object.values(o).reduce((s, v) => s + v, 0);
let games = null;                                                     // played once, read by several tests
const played = () => games || (games = TEAM.play(160));

ttest("Playing both ends two against two, the other side's pair is the AI's, and you guard your own man", () => {
  const g = GM.create({ seed: 3, rules: true, bothEnds: true });
  GM.setMates(g, true);
  for (let i = 0; i < 4000 && !(g.flow.offense === 1 && g.flow.phase === "live"); i++) GM.step(g, IDLE);   // yours: hold it out
  check(g.P.side === 1 && g.T.side === 1, `side 1 should have the ball and the teammate: ${g.P.side}, ${g.T.side}`);
  const mine = [g.D, g.R].find(b => b.main && b.side === 0);
  check(mine, "one of the defenders should be your player");
  const x0 = mine.x;
  for (let i = 0; i < 24; i++) GM.step(g, { ...IDLE, r: true });
  check(mine.x > x0 + 1, `your keys move your defender: ${x0.toFixed(1)} to ${mine.x.toFixed(1)}`);
  return `you guard side 1's ${mine === g.D ? "handler" : "other player"}, and moved ${(mine.x - x0).toFixed(1)} ft`;
});

ttest("Watching, the AI plays every body: your input does nothing, and the game goes on", () => {
  const g = GM.create({ seed: 3, rules: true, watch: true });
  GM.setMates(g, true);
  const run = input => { const h = GM.create({ seed: 3, rules: true, watch: true }); GM.setMates(h, true); for (let i = 0; i < 2400; i++) GM.step(h, input); return GM.digest(h); };
  check(run(IDLE) === run({ ...IDLE, r: true, shot: true, pass: true, x: 5, y: 40 }), "the same game whatever you press");
  for (let i = 0; i < 120*60; i++) GM.step(g, IDLE);
  check(g.flow.score[0] + g.flow.score[1] > 0, `a minute in, someone should have scored: ${g.flow.score.join("-")}`);
  return `a minute: ${g.flow.score.join(" to ")}`;
});

ttest("The ball moves: passes, nearly all of them caught, and shots off the catch", () => {
  const t = played(), fates = Object.values(t.fate).reduce((s, o) => { for (const [k, v] of Object.entries(o)) s[k] = (s[k] || 0) + v; return s; }, {});
  const caught = fates.caught || 0, thrown = all(fates);
  check(t.passes >= 0.3*t.poss, `passes: ${t.passes} in ${t.poss} possessions`);
  check(caught >= 0.85*thrown, `caught: ${caught} of ${thrown} (${JSON.stringify(fates)})`);
  check(t.assisted >= 0.15*t.fga, `shots within 3 s of a catch: ${t.assisted} of ${t.fga}`);
  for (const w of ["swing", "kick-out"]) check(t.passWhy[w] > 0, `no ${w} passes: ${JSON.stringify(t.passWhy)}`);
  return `${(t.passes/t.poss).toFixed(2)} passes a possession, ${caught} of ${thrown} caught; ${t.assisted} of ${t.fga} shots off a catch`;
});

ttest("Every possession ends in a shot or a turnover inside the clock, and nobody does anything odd for long", () => {
  const t = played(), shots = all(t.shots);
  for (const bad of ["Shot clock violation", "Travelling", "Three seconds"]) check(!t.ends[bad], `${bad}: ${t.ends[bad]}`);
  check(shots >= 0.75*t.poss, `${shots} shots in ${t.poss} possessions`);
  const odd = all(t.odd);
  check(odd <= 0.05*t.poss, `oddities: ${JSON.stringify(t.odd)}`);
  const ppp = (t.pts[0] + t.pts[1])/t.poss;
  check(ppp > 0.5 && ppp < 1.5, `points a possession: ${ppp.toFixed(2)}`);
  return `${ppp.toFixed(2)} points a possession, ${(t.len/t.poss).toFixed(1)} s each; oddities ${odd}`;
});

ttest("The teammate moves without the ball: it relocates, and drifts or dives on a drive", () => {
  const g = GM.create({ seed: 8, rules: true, watch: true });
  GM.setMates(g, true);
  const spots = new Set();
  for (let i = 0; i < 120*40; i++) {
    GM.step(g, IDLE);
    if (g.flow.phase === "live" && !g.flow.loose && !g.ball) spots.add(`${Math.round(g.T.x/6)},${Math.round(g.T.y/6)}`);
  }
  check(spots.size >= 12, `the teammate should be seen all over the floor: ${spots.size} 6 ft squares`);
  return `${spots.size} different 6 ft squares in 40 s`;
});

ttest("Help comes and goes back: the teammate's defender leaves them for a drive, and is back on them when the ball comes", () => {
  const t = played();
  check((t.passWhy["kick-out"] || 0) + (t.passWhy["dump-off"] || 0) + (t.passWhy["help came"] || 0) > 0.05*t.poss, `passes out of help: ${JSON.stringify(t.passWhy)}`);
  check(!t.odd["lost man"], `a defender lost their man: ${t.odd["lost man"]}`);
  return `kick-outs ${t.passWhy["kick-out"] || 0}, dump-offs ${t.passWhy["dump-off"] || 0}, help came ${t.passWhy["help came"] || 0}`;
});

ttest("The same seed gives the same game", () => {
  const run = () => { const g = GM.create({ seed: 9, rules: true, watch: true }); GM.setMates(g, true); for (let i = 0; i < 6000; i++) GM.step(g, IDLE); return GM.digest(g); };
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
