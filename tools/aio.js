// The AI with the ball, one against one, against scripted defenders standing in for a person. Plays whole games under
// the rules with you playing both ends; on your own possessions you hold the ball until the shot clock runs out, so
// only the AI's possessions count. Reports what it did with them.
//
//   node tools/aio.js [possessions per defender, default 120] [--frames guard,big]   (the AI's body, then the defender's)
//
// The defenders read the handler as they were REACT s ago, like a person, and put their hand at the ball.
//   soft       sags 7 ft off, between the handler and the rim, never jumps (past the 6.5 ft it wants for a three)
//   solid      3.5 ft off, contests every shot it sees from within 5 ft
//   pressure   2.5 ft off, jumps at fakes too, and reaches for the ball every so often
//   none       no on-ball defender at all
const GM = require('../sim/game.js');
const FR = require('../sim/frame.js');
const RIM = GM.HOOP;

const REACT = 0.22;
function defender(kind) {
  const hist = [];
  let jumpCd = 0, reachT = 0;
  return g => {
    const P = g.P, D = g.D;
    const last = hist[hist.length - 1];
    if (last && Math.hypot(last.x - P.x, last.y - P.y) > 3) hist.length = 0;   // a check: the ball somewhere new
    hist.push({ t: g.simT, x: P.x, y: P.y, vx: P.vx, vy: P.vy, up: g.shot.state === 'shooting' || g.hold.fakeT > 0 });
    while (hist.length > 2 && hist[1].t < g.simT - REACT) hist.shift();
    if (g.flow.loose && g.ball && g.ball.path) {               // a loose ball: go and get it
      const b = GM.pathPoint(g.ball), mx = b.x - D.x, my = b.y - D.y, ml = Math.hypot(mx, my);
      const i = { u: false, d: false, l: false, r: false, x: b.x, y: b.y, shot: ml < 2 && b.z > 8.5 && b.z < 11 };
      if (ml > 0.3) { i.r = mx/ml > 0.38; i.l = mx/ml < -0.38; i.d = my/ml > 0.38; i.u = my/ml < -0.38; }
      return i;
    }
    const s = hist[0], gap = kind === 'soft' ? 7 : kind === 'solid' ? 3.5 : 2.5;
    const ex = s.x + s.vx*REACT, ey = s.y + s.vy*REACT, dx = RIM.x - ex, dy = RIM.y - ey, dl = Math.hypot(dx, dy) || 1;
    const k = Math.min(gap, dl*0.6), tx = ex + dx/dl*k, ty = ey + dy/dl*k;
    const mx = tx - D.x, my = ty - D.y, ml = Math.hypot(mx, my);
    // the hand up at the handler, never into their body: the cursor short of them, so the arm reaches no further
    const dist0 = Math.hypot(P.x - D.x, P.y - D.y) || 1, c = Math.max(0.6, Math.min(3, dist0 - 1.5));
    const i = { u: false, d: false, l: false, r: false, x: D.x + (P.x - D.x)/dist0*c, y: D.y + (P.y - D.y)/dist0*c, shot: false };
    if (ml > 0.4) { i.r = mx/ml > 0.38; i.l = mx/ml < -0.38; i.d = my/ml > 0.38; i.u = my/ml < -0.38; }
    const dist = Math.hypot(P.x - D.x, P.y - D.y);
    if (jumpCd > 0) jumpCd -= GM.TICK;
    if (kind !== 'soft' && s.up && dist < (kind === 'pressure' ? 4.5 : 5) && jumpCd <= 0) { i.shot = true; jumpCd = 1.2; }
    if (kind === 'pressure' && g.shot.state === 'idle') {
      reachT += GM.TICK;
      if (reachT > 2.5 && dist < 3.5) {                      // a swipe at the ball for a moment (right click as it starts)
        const b = g.hold.state === 'none' ? GM.dribbleBallPos(g) : GM.heldBallPos(g); i.x = b.x; i.y = b.y; i.pass = reachT < 2.5 + 2*GM.TICK;
        if (reachT > 2.8) reachT = 0;
      }
    }
    return i;
  };
}

function play(kind, n, frames, seed = 11) {
  const g = GM.create({ seed, rules: true, bothEnds: true, frames });
  GM.setDefender(g, 'rimOn', false);
  if (kind === 'none') GM.setDefender(g, 'defOn', false);
  let dIn = defender(kind); const idle = { u: false, d: false, l: false, r: false, x: RIM.x, y: RIM.y, shot: false };
  const tally = { poss: 0, pts: 0, shots: {}, made: {}, why: {}, t: 0, fakes: 0, moves: {}, whys: {} };
  let seen = g.lastSeq, start = 0, mine = false, before = 0, lastMove = '';
  for (let tick = 0; tally.poss < n && tick < 4e6; tick++) {
    const ai = g.flow.offense === 1 && g.flow.phase !== 'over';
    if (ai && !mine && g.flow.phase === 'live') { mine = true; start = g.simT; before = g.flow.score[1]; dIn = defender(kind); }   // a fresh pair of eyes
    GM.step(g, ai ? dIn(g) : idle);
    if (g.drib.lastMove !== lastMove) { lastMove = g.drib.lastMove; if (ai) tally.moves[lastMove.replace(/:.*/, '')] = (tally.moves[lastMove.replace(/:.*/, '')] || 0) + 1; }
    if (g.lastSeq !== seen) {
      seen = g.lastSeq;
      if (ai && g.last && g.flow.phase !== 'ft') {
        const k = g.last.kind === 'jumper' ? (g.last.three ? 'three' : 'jumper') : g.last.kind;
        const name = g.last.name === 'Hook shot' ? 'hook' : k;
        tally.shots[name] = (tally.shots[name] || 0) + 1; if (g.last.out.make) tally.made[name] = (tally.made[name] || 0) + 1;
        const w = `${name}: ${g.ao.why}`; tally.whys[w] = (tally.whys[w] || 0) + 1;
      }
    }
    if (mine && g.flow.phase === 'dead' && g.flow.next === 'change' || mine && g.flow.phase === 'over') {
      mine = false; tally.poss++; tally.t += g.simT - start; tally.pts += g.flow.score[1] - before;
      const why = g.flow.phase === 'over' ? 'Score' : g.flow.why;
      tally.why[why] = (tally.why[why] || 0) + 1;
    }
    if (g.flow.phase === 'over') GM.newGame(g);
  }
  return tally;
}

module.exports = { defender, play };
if (require.main === module) {
  const args = process.argv.slice(2), n = +args.find(a => /^\d+$/.test(a)) || 120;
  const fi = args.indexOf('--frames'), fr = fi >= 0 ? args[fi + 1].split(',') : null;
  const frames = fr ? { P: FR.PRESETS[fr[1]], D: FR.PRESETS[fr[0]] } : undefined;   // side 0 is yours (the defender), side 1 the AI's
  const pct = (a, b) => b ? `${Math.round(100*a/b)}%` : '–';
  for (const kind of ['none', 'soft', 'solid', 'pressure']) {
    const t = play(kind, n, frames);
    const shots = Object.entries(t.shots).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v} (${pct(t.made[k] || 0, v)})`).join(', ');
    const why = Object.entries(t.why).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ');
    console.log(`${kind.padEnd(8)} ${(t.pts/t.poss).toFixed(2)} pts a possession, ${(t.t/t.poss).toFixed(1)} s each`);
    console.log(`         shots: ${shots}`);
    console.log(`         ends:  ${why}`);
    if (args.includes('--why')) console.log(`         why:   ${Object.entries(t.whys).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ')}`);
    if (args.includes('--moves')) console.log(`         moves: ${Object.entries(t.moves).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ')}`);
  }
}
