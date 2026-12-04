// The archetype matrix: the four preset bodies against each other in the situations the balance checks name (see Balance
// checks in docs/shot-model-design.md). Rows are the player with the ball, columns the on-ball defender. Everything is
// played by the real rules, tick by tick, with scripted input and the AI on defense, and the make chances are worked
// out over the same 400 simulated draws, so two cells differ only by the bodies.
//
//   node tools/frames.js
//
// What has to hold: no row or column dominates. Clean threes about the same for everyone; the guard's quicker release
// beats a closeout more often than the big's; the big shoots over a small defender in their face; blocks about 1 in 12
// between two anchors, more for a big on a guard; the guard gets by the big off the dribble and the big holds position.
const GM = require('../sim/game.js');
const FR = require('../sim/frame.js');

const RIM = GM.HOOP, AIM = { x: RIM.x, y: RIM.y }, KEYS = ['guard', 'wing', 'long', 'big'], P = FR.PRESETS;
const out = g => Math.hypot(RIM.x - g.P.x, RIM.y - g.P.y);
const ticks = s => Math.round(s/GM.TICK);

function game(shooter, defender, { seed = 5, rim = false, def = true } = {}) {
  const g = GM.create({ seed, frames: { P: P[shooter], D: defender ? P[defender] : null } });
  GM.setDefender(g, 'rimOn', rim); if (!def) GM.setDefender(g, 'defOn', false);
  return g;
}
// Up from a standstill, let go on the shooter's own line. The odds are read as it is let go.
function rise(g, at = AIM) {
  GM.step(g, { ...at, shot: true });
  for (let i = 1; i < 200 && g.shot.state === 'shooting'; i++) {
    if (g.shot.t + GM.TICK*1000 > g.shot.line) { const o = GM.releaseOdds(g); GM.step(g, at); return o; }
    GM.step(g, { ...at, shot: true });
  }
  return null;
}
const settle = (g, s = 0.5) => { for (let i = 0; i < ticks(s); i++) GM.step(g, AIM); };
const place = (g, d) => Object.assign(g.P, { x: RIM.x, y: RIM.y + d, vx: 0, vy: 0 });

// Alone at the top of the key, 24 ft.
function clean(s) { const g = game(s, null, { def: false }); place(g, 24); settle(g); return rise(g); }
// The defender 8 ft off at the shot, closing out once it sees it.
function closeout(s, d) {
  const g = game(s, d); place(g, 23); settle(g, 0.1);
  Object.assign(g.D, { x: RIM.x, y: RIM.y + 15, vx: 0, vy: 0 });
  return rise(g);
}
// The defender set 2.5 ft in front, close enough to go up for it.
function inFace(s, d) {
  const g = game(s, d); place(g, 17); settle(g);
  Object.assign(g.D, { x: RIM.x, y: RIM.y + 14.5, vx: 0, vy: 0 });
  return rise(g);
}
// From the top: a jab step right, then a hard drive at the rim going left. How far ahead of the defender the handler
// is, along the way to the rim, 1.2 s after going (negative: the defender is still in front).
function drive(s, d) {
  const g = game(s, d); place(g, 24); settle(g, 1);
  for (let i = 0; i < ticks(0.35); i++) GM.step(g, { ...AIM, r: true, u: true });
  for (let i = 0; i < ticks(1.2); i++) GM.step(g, { x: RIM.x - 3, y: RIM.y, u: true, l: i < ticks(0.4) });
  return Math.hypot(g.D.x - RIM.x, g.D.y - RIM.y) - out(g) - (g.stats.to ? 99 : 0);
}
// Posted up at 15 ft with the defender on their back, then two seconds of backing in: ft gained.
function backDown(s, d) {
  const g = game(s, d, { seed: 7 });
  settle(g, 0.5);
  for (let i = 0; i < 480 && out(g) > 15; i++) GM.step(g, { ...AIM, u: true });
  for (let i = 0; i < 400 && out(g) > 15; i++) GM.step(g, { x: g.P.x + 2.5, y: g.P.y, u: true, post: out(g) < 21 });
  for (let i = 0; i < 150; i++) GM.step(g, { ...AIM, post: true });
  for (let i = 0; i < 120 && Math.hypot(g.D.x - g.P.x, g.D.y - g.P.y) > g.P.r + g.D.r + 0.01; i++) GM.step(g, { ...AIM, post: true, u: true });
  const d0 = out(g);
  for (let i = 0; i < ticks(2); i++) GM.step(g, { ...AIM, post: true, u: true });
  return d0 - out(g);
}
// Tight contests, for blocks: the defender 2.2 to 3.4 ft off, straight in front or to either side, from 15 and 20 ft,
// over a few seeds (the AI's jump timing is a little off each time). The share of them blocked.
function blocks(s, d) {
  let n = 0, b = 0;
  for (const dist of [2.2, 2.6, 3.0, 3.4]) for (const ang of [-0.5, 0, 0.5]) for (const at of [15, 20]) for (let seed = 1; seed <= 3; seed++) {
    const g = game(s, d, { seed }); place(g, at); settle(g);
    Object.assign(g.D, { x: g.P.x + Math.sin(ang)*dist, y: g.P.y - Math.cos(ang)*dist, vx: 0, vy: 0 });
    const o = rise(g); n++; b += o.block;
  }
  return b/n;
}
// Driving in and going up from 7 ft, nobody there: does the ball get over the rim?
function dunk(s) {
  const g = game(s, null, { def: false }); settle(g, 0.25);
  for (let i = 0; i < 600 && out(g) > 7; i++) GM.step(g, { ...AIM, u: true });
  GM.step(g, { ...AIM, u: true, shot: true });
  for (let i = 1, n = Math.round((GM.C.LOAD + g.P.riseMs)/1000/GM.TICK); i < n; i++) GM.step(g, { ...AIM, u: true, shot: true });
  GM.step(g, { ...AIM, u: true });
  return g.last.kind === 'dunk';
}

const pct = x => `${Math.round(x*100)}%`;
const name = k => P[k].name.padEnd(12);
function table(title, cell, note = '') {
  console.log(`\n${title}${note ? `  (${note})` : ''}`);
  console.log(`${'with the ball'.padEnd(12)}${KEYS.map(k => P[k].name.padStart(13)).join('')}`);
  for (const s of KEYS) console.log(`${name(s)}${KEYS.map(d => cell(s, d).padStart(13)).join('')}`);
}

const t0 = Date.now();
console.log('The archetypes: ' + KEYS.map(k => `${P[k].name} ${FR.describe(P[k])}`).join('; '));
console.log(`\nClean three, a perfect release from 24 ft: ${KEYS.map(k => `${P[k].name} ${pct(clean(k).make)}`).join(', ')}`);
console.log(`Going up on a drive from 7 ft: ${KEYS.map(k => `${P[k].name} ${dunk(k) ? 'dunks' : 'can\'t dunk'}`).join(', ')}`);
const memo = new Map(), once = (fn, s, d) => { const k = `${fn.name}|${s}|${d}`; if (!memo.has(k)) memo.set(k, fn(s, d)); return memo.get(k); };
table('Closeout: three from 23 ft, the defender 8 ft off and closing', (s, d) => { const o = once(closeout, s, d); return `${pct(o.make)} c ${o.c.toFixed(2)}`; }, 'make chance, contest');
table('A hand in the face: 17 ft, the defender set 2.5 ft off', (s, d) => { const o = once(inFace, s, d); return `${pct(o.make)} c ${o.c.toFixed(2)}`; }, 'make chance, contest');
table('Blocked, of tight contests', (s, d) => pct(once(blocks, s, d)), 'the defender 2.2 to 3.4 ft off, at three angles, from 15 and 20 ft');
table('A drive from the top', (s, d) => { const v = once(drive, s, d); return v < -50 ? 'lost it' : `${v >= 0 ? '+' : ''}${v.toFixed(1)} ft`; }, 'ft ahead of the defender after 1.2 s');
table('Backing down from 15 ft', (s, d) => `${once(backDown, s, d).toFixed(1)} ft`, 'ft gained in 2 s');
console.log(`\nWorked out in ${((Date.now() - t0)/1000).toFixed(1)} s.`);
