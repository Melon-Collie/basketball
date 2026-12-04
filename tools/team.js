// Two against two with the AI playing every body (watch mode): whole games under the rules, and what the possessions
// looked like. The numbers say whether it moves the ball and the bodies; the oddities are the things a person watching
// would call weird, counted, with the first few times each happened so you can go and look.
//
//   node tools/team.js [possessions, default 200] [--seed n] [--frames guard,big,guard,big] [--why] [--odd]
//                                                  (side 0's handler and mate, then side 1's)
//
// Oddities (all while the ball is live and in someone's hands):
//   bunched      the two on offense within 6 ft of each other for 1.5 s
//   lost man     a defender 15 ft or more from the one they guard for 2 s
//   statue       the handler not moving for 3 s
//   frozen mate  the teammate off the ball not moving for 4 s
//   ping-pong    the ball passed straight back within 1.5 s of the catch
//   clock        a shot clock violation
//
// A possession runs until the ball goes to the other side: a foul that gives it back (a reach-in) starts it again from
// the top, inside the same possession. "whistles" counts every stoppage.
const GM = require('../sim/game.js');
const FR = require('../sim/frame.js');
const RIM = GM.HOOP;
const IDLE = { u: false, d: false, l: false, r: false, x: RIM.x, y: RIM.y, shot: false };

function play(n, { seed = 5, frames } = {}) {
  const g = GM.create({ seed, rules: true, watch: true, frames });
  GM.setMates(g, true);
  const t = { poss: 0, pts: [0, 0], n: [0, 0], len: 0, passes: 0, passWhy: {}, shots: {}, made: {}, whys: {}, ends: {},
              assisted: 0, fga: 0, helps: 0, odd: {}, oddAt: {}, fate: {} };
  const timers = { bunched: 0, lost: 0, statue: 0, frozen: 0 }, fired = {};
  const odd = (k, extra = '') => { t.odd[k] = (t.odd[k] || 0) + 1; (t.oddAt[k] = t.oddAt[k] || []).length < 4 && t.oddAt[k].push(`t=${g.simT.toFixed(1)}${extra}`); };
  let thrown = null, seen = g.lastSeq, start = 0, live = false, poss = false, phase = g.flow.phase, side = 0, before = 0, passing = false, catchT = -9, lastPasser = null, lastFrom = null, helpUp = false;
  for (let tick = 0; t.poss < n && tick < 6e6; tick++) {
    GM.step(g, IDLE);
    const f = g.flow, P = g.P, T = g.T, D = g.D, R = g.R;
    // a possession runs until the ball changes sides; a foul that gives it back is a new start, not a new possession
    if (!poss && f.phase === 'live') { poss = true; start = g.simT; side = P.side; before = f.score[side]; }
    if (!live && f.phase === 'live') { live = true; catchT = -9; lastFrom = null; }
    // passes: thrown, and caught by the one they were thrown to
    const inPass = !!(g.ball && g.ball.phase === 'pass' && g.ball.kind !== 'tipped');
    if (inPass && !passing) {
      t.passes++; const w = g.ao.why || 'a person'; t.passWhy[w] = (t.passWhy[w] || 0) + 1; thrown = w;
      if (lastFrom && g.simT - catchT < 1.5 && Math.hypot(g.ball.to.x - lastFrom.x, g.ball.to.y - lastFrom.y) < 8) odd('ping-pong');
      lastPasser = { x: P.x, y: P.y };
    }
    if (passing && !inPass && !g.ball && f.phase === 'live' && !f.loose) { catchT = g.simT; lastFrom = lastPasser; }
    // what became of it: caught, or tipped (deflected), picked off (intercepted), or never got there
    if (thrown && !inPass && /^(Caught|Deflected|Intercepted)/.test(g.drib.lastMove) || thrown && !inPass && f.loose) {
      const how = /^Caught/.test(g.drib.lastMove) ? 'caught' : /^Intercepted/.test(g.drib.lastMove) ? 'intercepted' : /^Deflected/.test(g.drib.lastMove) ? 'tipped' : 'loose';
      const o = t.fate[thrown] = t.fate[thrown] || {}; o[how] = (o[how] || 0) + 1; thrown = null;
    }
    passing = inPass;
    if (R.mode === 'up' && !helpUp) t.helps++;
    helpUp = R.mode === 'up';
    if (g.lastSeq !== seen) {
      seen = g.lastSeq;
      if (g.last && f.phase !== 'ft') {
        const k = g.last.kind === 'jumper' ? (g.last.three ? 'three' : 'jumper') : g.last.kind, name = g.last.name === 'Hook shot' ? 'hook' : k;
        t.fga++; t.shots[name] = (t.shots[name] || 0) + 1; if (g.last.out.make) t.made[name] = (t.made[name] || 0) + 1;
        const w = `${name}: ${g.ao.why}`; t.whys[w] = (t.whys[w] || 0) + 1;
        if (g.simT - catchT < 3) t.assisted++;
      }
    }
    // oddities, while someone has the ball and it is live
    const held = live && f.phase === 'live' && !f.loose && !g.ball && g.shot.state === 'idle';
    const tick1 = (k, on, limit, name, extra) => {
      timers[k] = held && on ? timers[k] + GM.TICK : 0;
      if (timers[k] >= limit && !fired[k]) { fired[k] = true; odd(name, extra ? extra() : ''); }
      if (!timers[k]) fired[k] = false;
    };
    const dist = (a, b) => Math.hypot(a.x - b.x, a.y - b.y), still = b => Math.hypot(b.vx, b.vy) < 0.5;
    tick1('bunched', dist(P, T) < 6, 1.5, 'bunched', () => ` at (${P.x.toFixed(0)},${P.y.toFixed(0)})`);
    tick1('lost', dist(D, P) >= 15 || dist(R, T) >= 15, 2, 'lost man', () => dist(D, P) >= 15 ? ' (on the ball)' : ` (off it, ${dist(R, T).toFixed(0)} ft)`);
    tick1('statue', still(P) && g.hold.state !== 'pivot', 3, 'statue');
    tick1('frozen', still(T), 4, 'frozen mate', () => ` at (${T.x.toFixed(0)},${T.y.toFixed(0)})`);
    if (f.phase !== phase && (f.phase === 'dead' || f.phase === 'over')) {   // a whistle
      live = false;
      const why = f.phase === 'over' ? 'Score' : f.why; t.ends[why] = (t.ends[why] || 0) + 1;
      if (why === 'Shot clock violation') odd('clock');
      if (poss && (f.phase === 'over' || f.next === 'change' || f.next === 'over')) {
        poss = false; t.poss++; t.n[side]++; t.len += g.simT - start; t.pts[side] += f.score[side] - before;
      }
    }
    phase = f.phase;
    if (f.phase === 'over') GM.newGame(g);
  }
  return t;
}

module.exports = { play };
if (require.main === module) {
  const args = process.argv.slice(2), n = +args.find(a => /^\d+$/.test(a)) || 200;
  const si = args.indexOf('--seed'), seed = si >= 0 ? +args[si + 1] : 5;
  const fi = args.indexOf('--frames'), fr = fi >= 0 ? args[fi + 1].split(',').map(k => FR.PRESETS[k]) : null;
  const t = play(n, { seed, frames: fr ? { P: fr[0], T: fr[1], D: fr[2], R: fr[3] } : undefined });
  const pct = (a, b) => b ? `${Math.round(100*a/b)}%` : '–', list = o => Object.entries(o).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v}`).join(', ');
  console.log(`${t.poss} possessions, ${(t.len/t.poss).toFixed(1)} s each; points a possession ${((t.pts[0] + t.pts[1])/t.poss).toFixed(2)} (side 0 ${(t.pts[0]/t.n[0]).toFixed(2)}, side 1 ${(t.pts[1]/t.n[1]).toFixed(2)})`);
  console.log(`passes: ${(t.passes/t.poss).toFixed(2)} a possession (${list(t.passWhy)})`);
  console.log(`       ${Object.entries(t.fate).map(([k, o]) => `${k}: ${Object.entries(o).map(([h, v]) => `${v} ${h}`).join(', ')}`).join('; ')}`);
  console.log(`shots: ${Object.entries(t.shots).sort((a, b) => b[1] - a[1]).map(([k, v]) => `${k} ${v} (${pct(t.made[k] || 0, v)})`).join(', ')}; ${pct(t.assisted, t.fga)} within 3 s of a catch`);
  console.log(`help: the other defender stepped up ${t.helps} times`);
  console.log(`whistles: ${list(t.ends)}`);
  console.log(`oddities: ${list(t.odd) || 'none'}`);
  if (args.includes('--odd')) for (const [k, v] of Object.entries(t.oddAt)) console.log(`  ${k}: ${v.join('; ')}`);
  if (args.includes('--why')) console.log(`why: ${list(t.whys)}`);
}
