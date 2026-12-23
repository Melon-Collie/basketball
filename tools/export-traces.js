// Golden traces for the C# port of the shot simulation (godot/Sim).
// Runs sim/physics.js, launch.js and noise.js over a broad, fixed set of inputs and writes what went in and what
// came out to godot/Sim.Tests/Traces/*.json. The xUnit tests there replay every case through the C# and expect
// the same answers. Nothing here depends on the clock or on Math.random, so running it twice writes the same
// files: run it again whenever the JavaScript simulation changes, and commit what it writes.
//   node tools/export-traces.js
const fs = require("fs"), path = require("path");
const P = require("../sim/physics.js"), L = require("../sim/launch.js"), N = require("../sim/noise.js");
const CALIBRATION = require("../sim/calibration.js");
const { PHYS } = P, R = PHYS.RIM;
const OUT = path.join(__dirname, "..", "godot", "Sim.Tests", "Traces");

// ---------- helpers ----------
// the script's own generator (mulberry32), so the inputs do not depend on anything in the simulation
function rng(seed) { return () => { seed |= 0; seed = seed + 0x6D2B79F5 | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0)/4294967296; }; }
const gauss = r => { const a = Math.max(1e-9, r()), b = r(); return Math.sqrt(-2*Math.log(a))*Math.cos(2*Math.PI*b); };
const deg = d => d*Math.PI/180;
const pick = (r, a) => a[Math.floor(r()*a.length)];
const between = (r, lo, hi) => lo + (hi - lo)*r();
const arr3 = v => [v.x, v.y, v.z], obj3 = a => ({ x: a[0], y: a[1], z: a[2] });
const bits = v => { const b = Buffer.alloc(8); b.writeDoubleBE(v); return b.toString("hex"); };
const KINDS = ["jumper", "floater", "layup"];

function write(name, about, cases) {
  const head = JSON.stringify({ about, count: cases.length });
  const body = cases.map(c => JSON.stringify(c)).join(",\n");
  fs.writeFileSync(path.join(OUT, name), `${head.slice(0, -1)},"cases":[\n${body}\n]}\n`);
  return `${name}: ${cases.length} cases`;
}

// A defender's hand, as numbers, since a function cannot be written to a file. The C# tests build the same hand:
//   p      where the hand is at t = 0            v      its velocity, ft/s (the shoulder moves with it)
//   hold   it stops moving after this many s     until  the arm is gone after this many s (at gives nothing)
//   from   the shoulder at t = 0                 rise, dur   the hand and shoulder go up by rise*sin(pi*min(t, dur)/dur)
//   r      the hand's radius (0: the usual one)
function handFrom(s) {
  const v = s.v || [0, 0, 0];
  return { r: s.r, at: t => {
    if (s.until != null && t > s.until) return null;
    const tt = s.hold != null ? Math.min(t, s.hold) : t;
    const up = s.rise ? s.rise*Math.sin(Math.PI*Math.min(t, s.dur)/s.dur) : 0;
    const H = { x: s.p[0] + v[0]*tt, y: s.p[1] + v[1]*tt, z: s.p[2] + v[2]*tt + up };
    if (s.from) H.from = { x: s.from[0] + v[0]*tt, y: s.from[1] + v[1]*tt, z: s.from[2] + v[2]*tt + up };
    return H;
  } };
}

// ---------- 1. the math functions themselves ----------
// The C# has its own sin, cos and the rest, written to give V8's answers bit for bit. These are checked exactly.
function mathCases() {
  const r = rng(101), out = [];
  for (let i = 0; i < 240; i++) {
    const x = (r()*2 - 1)*[1, 4, 60, 1000][i%4], y = (r()*2 - 1)*(i%5 === 0 ? 0.5 : 30), p = i%7 === 0 ? 1 + (r() - 0.5)*1e-5 : r()*(i%2 ? 20 : 1) + 1e-9;
    const e = i%3 ? x*0.001 : x*0.3;
    out.push({ x: bits(x), y: bits(y), p: bits(p), e: bits(e), sin: bits(Math.sin(x)), cos: bits(Math.cos(x)), tan: bits(Math.tan(x)), atan: bits(Math.atan(y)),
               atan2: bits(Math.atan2(x, y)), exp: bits(Math.exp(e)), log: bits(Math.log(p)), hypot2: bits(Math.hypot(x, y)), hypot3: bits(Math.hypot(x, y, p)), hypot4: bits(Math.hypot(x, y, p, e)) });
  }
  return out;
}

// ---------- 2. whole flights ----------
function spot(dist, angle = 0, height = 9.0) { return { x: R.x + Math.sin(deg(angle))*dist, y: R.y + Math.cos(deg(angle))*dist, z: height }; }
function flightOut(res, every) {
  const p = res.path, sum = [0, 0, 0, 0], sampled = [];
  for (let i = 0; i < p.length; i++) {
    sum[0] += p[i].t; sum[1] += p[i].x; sum[2] += p[i].y; sum[3] += p[i].z;
    if (i%every === 0 || i === p.length - 1) sampled.push([i, p[i].t, p[i].x, p[i].y, p[i].z]);
  }
  return { made: res.made, madeAt: res.madeAt, blocked: res.blocked, tipped: res.tipped, goaltend: res.goaltend, touchT: res.touchT, touchBy: res.touchBy, label: res.label,
           n: p.length, sum, path: sampled, contacts: res.contacts.map(k => [k.type, k.t, k.x, k.y, k.z, k.before, k.after, k.back ? 1 : 0]) };
}
function flight(tag, pos, vel, o = {}) {
  const opts = {};
  if (o.quick) opts.quick = true;
  if (o.tMax != null) opts.tMax = o.tMax;
  if (o.floorBounces != null) opts.floorBounces = o.floorBounces;
  if (o.hands) opts.hands = o.hands.map(handFrom);
  const res = P.simulateShot({ pos, vel }, opts);
  return { tag, pos: arr3(pos), vel: arr3(vel), quick: !!o.quick, tMax: o.tMax ?? null, floorBounces: o.floorBounces ?? null, hands: o.hands || null,
           out: flightOut(res, o.quick ? 40 : 90) };
}
function flightCases() {
  const out = [], r = rng(202);
  const aimed = (from, target, elev, scale, azim) => {
    const v = P.idealSpeed(from, target, deg(elev));
    return v ? P.launchVelocity(from, target, v*scale, deg(elev), deg(azim)) : null;
  };
  const rim = { x: R.x, y: R.y, z: R.z };
  // at the rim from everywhere, a little off: swishes, rim-outs, in-and-outs, front and back iron, airballs
  for (let i = 0; i < 240; i++) {
    const from = spot(between(r, 3, 28), between(r, -80, 80), between(r, 7.5, 10.5)), wild = i%6 === 0;
    const vel = aimed(from, rim, between(r, 40, 62), 1 + (wild ? 0.06 : 0.014)*gauss(r), (wild ? 4 : 1.1)*gauss(r));
    if (!vel) continue;
    const full = i%3 === 0;
    out.push(flight("rim", from, vel, full ? (i%2 ? { floorBounces: 8, tMax: 8 } : {}) : { quick: true }));
  }
  // at the glass: banks, and misses off it
  for (let i = 0; i < 80; i++) {
    const from = spot(between(r, 4, 16), between(r, -70, 70), between(r, 8, 10));
    const target = { x: R.x + between(r, -1.8, 1.8), y: PHYS.BOARD.y + PHYS.BALL_R, z: between(r, 10.2, 12.4) };
    const vel = aimed(from, target, between(r, 44, 58), 1 + 0.02*gauss(r), 1.2*gauss(r));
    if (vel) out.push(flight("glass", from, vel, i%4 === 0 ? { floorBounces: 3, tMax: 6 } : { quick: true }));
  }
  // from behind the backboard, and hard and flat at its back
  for (let i = 0; i < 40; i++) {
    const from = { x: R.x + between(r, -2.5, 2.5), y: PHYS.BOARD.y - between(r, 1, 3.5), z: between(r, 7.5, 10) };
    const vel = i%4 === 3 ? { x: between(r, -4, 4), y: between(r, 20, 40), z: between(r, 4, 12) } : aimed(from, rim, between(r, 50, 70), 1 + 0.03*gauss(r), 2*gauss(r));
    if (vel) out.push(flight("behind", from, vel, i%2 ? { quick: true } : {}));
  }
  // set down on the rim or against the glass: resting, rolling, and coming to a stop
  const full = { tMax: 8, floorBounces: 3 }, still = { x: 0, y: 0, z: 0 };
  for (const off of [-0.01, 0.01, 0, 0.2, -0.3]) out.push(flight("set down", { x: R.x + R.r + off, y: R.y, z: R.z + PHYS.BALL_R + 0.05 }, still, full));
  for (const off of [0.03, 0, -0.2]) out.push(flight("wedged", { x: R.x + off, y: PHYS.BOARD.y + PHYS.BALL_R + 0.01, z: R.z + 0.6 }, still, full));
  for (let i = 0; i < 40; i++) {
    const a = between(r, 0, 2*Math.PI), rad = R.r + between(r, -0.25, 0.25);
    out.push(flight("dropped", { x: R.x + Math.cos(a)*rad, y: R.y + Math.sin(a)*rad, z: R.z + between(r, 0.45, 1.5) },
                    { x: 0.6*gauss(r), y: 0.6*gauss(r), z: between(r, -3, 0.5) }, i%2 ? full : { tMax: between(r, 0.6, 2.5) }));
  }
  // defenders' arms: in the ball's way going up (blocks and tips), and over the rim on the way down (goaltending)
  for (let i = 0; i < 200; i++) {
    const from = spot(between(r, 4, 26), between(r, -70, 70), between(r, 8, 10)), elev = between(r, 42, 58);
    const vel = aimed(from, rim, elev, 1 + 0.01*gauss(r), 0.6*gauss(r));
    if (!vel) continue;
    const hands = [], count = 1 + (i%3 === 0 ? 1 : 0) + (i%10 === 0 ? 1 : 0);
    for (let h = 0; h < count; h++) {
      const kind = (i + h)%5, s = { r: pick(r, [0.35, 0.3, 0.35, 0, 0.45]) };
      if (kind === 4) {
        // near the rim, high: a ball coming down onto it is goaltending, and one hit on the way up is not
        s.p = [R.x + between(r, -1.2, 1.2), R.y + between(r, -0.4, 1.4), between(r, 10.4, 11.6)];
      } else {
        // around where the ball is some way into its flight: square in its way, or just near enough to graze it
        const t = between(r, 0.06, 0.45), d0 = { x: gauss(r), y: gauss(r), z: gauss(r) }, d = P.v3.mul(d0, (kind === 0 ? between(r, 0, 0.4) : between(r, 0.55, 0.8))/P.v3.len(d0));
        s.p = [from.x + vel.x*t + d.x, from.y + vel.y*t + d.y, from.z + vel.z*t - 0.5*PHYS.G*t*t + d.z];
      }
      if (kind === 1 || kind === 3) s.from = [s.p[0] + between(r, -0.6, 0.6), s.p[1] + between(r, -0.6, 0.6), s.p[2] - between(r, 1.2, 2.2)];
      if (kind === 2 || kind === 3) { s.v = [between(r, -6, 6), between(r, -6, 6), between(r, -2, 5)]; s.p = s.p.map((q, j) => q - s.v[j]*0.2); if (s.from) s.from = s.from.map((q, j) => q - s.v[j]*0.2); if (i%2) s.hold = 0.35; }
      if (i%7 === 0) { s.rise = between(r, 0.5, 2.5); s.dur = 0.5; s.p[2] -= s.rise*0.7; if (s.from) s.from[2] -= s.rise*0.7; }
      if (i%9 === 0) s.until = between(r, 0.1, 1.4);
      hands.push(s);
    }
    out.push(flight("arms", from, vel, { hands, ...(i%3 === 0 ? { quick: true } : i%3 === 1 ? { floorBounces: 8, tMax: 8 } : {}) }));
  }
  return out;
}

// the small pieces: bounce, rimContact, armContact
function pieceCases() {
  const out = [], r = rng(303);
  for (let i = 0; i < 80; i++) {
    const vel = { x: 12*gauss(r), y: 12*gauss(r), z: 12*gauss(r) }, n0 = { x: gauss(r), y: gauss(r), z: gauss(r) }, n = P.v3.mul(n0, 1/P.v3.len(n0));
    const e = between(r, 0.1, 0.9), mu = between(r, 0, 0.6);
    out.push({ fn: "bounce", vel: arr3(vel), n: arr3(n), e, mu, out: arr3(P.bounce(vel, n, e, mu)) });
  }
  for (let i = 0; i < 80; i++) {
    const a = between(r, 0, 2*Math.PI), rad = i === 0 ? 0 : R.r + between(r, -0.5, 0.5);
    const c = { x: R.x + Math.cos(a)*rad, y: R.y + Math.sin(a)*rad, z: R.z + between(r, -0.5, 0.5) }, k = P.rimContact(c);
    out.push({ fn: "rimContact", c: arr3(c), out: k && { p: arr3(k.p), n: arr3(k.n), depth: k.depth } });
  }
  for (let i = 0; i < 90; i++) {
    const s = { r: pick(r, [0.35, 0.3, 0]), p: [between(r, 20, 30), between(r, 5, 15), between(r, 8, 11)] };
    if (i%2) s.from = [s.p[0] + between(r, -0.7, 0.7), s.p[1] + between(r, -0.7, 0.7), s.p[2] - between(r, 1, 2.2)];
    if (i%3 === 0) s.v = [between(r, -6, 6), between(r, -6, 6), between(r, -3, 6)];
    if (i%8 === 0) s.until = 0.3;
    if (i%5 === 0) { s.rise = 1.5; s.dur = 0.5; }
    const t = pick(r, [0, 0.001, 0.2, 0.3, 0.301, 0.6]);
    // near the hand or somewhere along the arm, so that a good share of them touch
    const H = handFrom(s).at(t) || obj3(s.p), u = H.from && i%4 === 1 ? r() : 1, q = H.from ? P.v3.add(H.from, P.v3.mul(P.v3.sub(H, H.from), u)) : H;
    const c = { x: q.x + between(r, -0.5, 0.5), y: q.y + between(r, -0.5, 0.5), z: q.z + between(r, -0.5, 0.5) }, k = P.armContact(c, handFrom(s), t);
    out.push({ fn: "armContact", c: arr3(c), hand: s, t, out: k && { p: arr3(k.p), n: arr3(k.n), depth: k.depth, u: k.u, v: arr3(k.v) } });
  }
  for (let i = 0; i < 80; i++) {
    const from = spot(between(r, 0.5, 30), between(r, -90, 90), between(r, 6, 11)), target = { x: R.x + between(r, -2, 2), y: R.y + between(r, -1.5, 1), z: between(r, 9.5, 12.5) };
    const elev = deg(between(r, 5, 85)), az = deg(3*gauss(r)), v = P.idealSpeed(from, target, elev);
    out.push({ fn: "idealSpeed", from: arr3(from), target: arr3(target), elev, az, out: v, vel: arr3(P.launchVelocity(from, target, v || 20, elev, az)) });
  }
  return out;
}

// ---------- 3. launches ----------
function launchInput(c) {
  const inp = { player: { x: c.player[0], y: c.player[1] } };
  if (c.kind) inp.kind = c.kind;
  if (c.form) inp.form = { jumper: c.form[0], floater: c.form[1], layup: c.form[2] };
  if (c.pos) inp.pos = obj3(c.pos);
  if (c.relZ != null) inp.relZ = c.relZ;
  if (c.target) inp.target = obj3(c.target);
  if (c.noise) inp.noise = { dv: c.noise[0], de: c.noise[1], da: c.noise[2] };
  if (c.contest != null) inp.contest = c.contest;
  if (c.timingMs != null) inp.timingMs = c.timingMs;
  if (c.aimTheta != null) inp.aimTheta = c.aimTheta;
  if (c.body) inp.body = { vx: c.body[0], vy: c.body[1] };
  return inp;
}
function launchOut(c) {
  const inp = launchInput(c), B = L.buildLaunch(inp);
  if (!B) return { ...c, out: null, sens: N.sensitivity(inp) };
  const o = L.rimPlaneOffset(B, inp.player), s = N.sensitivity(inp), res = P.simulateShot(B, { quick: true });
  return { ...c, out: { pos: arr3(B.pos), vel: arr3(B.vel), ideal: B.ideal, elev: B.elev, target: arr3(B.target) },
           offset: o && [o.lat, o.dep, o.t], sens: s && [s.latPerRad, s.depPerFrac], made: res.made, label: res.label };
}
function randomForm(r) {
  const w = pick(r, [[1, 0, 0], [0, 1, 0], [0, 0, 1], [0.5, 0, 0.5], [0, 0.5, 0.5], null, null, null]);
  if (w) return w;
  const a = r(), b = r()*(1 - a);
  return [a, b, 1 - a - b];
}
function launchCases() {
  const out = [], r = rng(404);
  // a grid: every kind, from near and far, straight on and from the side, with each input on its own and together
  for (const kind of KINDS) for (const dist of [1.5, 3, 6, 10, 15, 24, 30]) for (const angle of [0, 70]) {
    const player = [R.x + Math.sin(deg(angle))*dist, R.y + Math.cos(deg(angle))*dist];
    const vary = [{}, { aimTheta: deg(2) }, { aimTheta: deg(-5) }, { timingMs: 40 }, { timingMs: -70 }, { contest: 0.5 }, { contest: 1 },
                  { body: [6, 0] }, { body: [-3, 4] }, { aimTheta: deg(1), timingMs: -20, contest: 0.3, body: [2, -5] }];
    for (const v of vary) out.push(launchOut({ kind, player, ...v }));
  }
  // everything at once, at random: mixed forms, the ball leaving from the hand, other targets, noise on top
  for (let i = 0; i < 260; i++) {
    const dist = between(r, 0.3, 32), angle = between(r, -100, 100), c = { player: [R.x + Math.sin(deg(angle))*dist, R.y + Math.cos(deg(angle))*dist] };
    if (i%3 === 0) c.form = randomForm(r); else if (i%3 === 1 || i%2) c.kind = pick(r, KINDS);
    if (i%4 === 0) c.pos = [c.player[0] + between(r, -1.5, 1.5), c.player[1] + between(r, -1.5, 1.5), between(r, 6.5, 11.5)];
    else if (i%4 === 1) c.relZ = between(r, 7, 11);
    if (i%6 === 0) c.target = [R.x + between(r, -1.8, 1.8), PHYS.BOARD.y + PHYS.BALL_R, between(r, 10.1, 12.6)];
    if (i%5 !== 0) c.noise = [0.02*gauss(r), i%2 ? gauss(r) : 0, 1.5*gauss(r)];
    if (i%2) c.contest = r();
    if (i%3 !== 2) c.timingMs = 60*gauss(r);
    if (i%4 !== 3) c.aimTheta = deg(3*gauss(r));
    if (i%5 !== 4) c.body = [6*gauss(r), 6*gauss(r)];
    out.push(launchOut(c));
  }
  // on top of the rim's center, and a target that cannot be reached: no launch
  out.push(launchOut({ kind: "jumper", player: [R.x, R.y] }));
  out.push(launchOut({ kind: "jumper", player: [R.x, R.y + 20], target: [R.x, R.y, 60] }));
  out.push(launchOut({ kind: "layup", player: [R.x, R.y + 1], pos: [R.x, R.y, 9] }));
  return out;
}
// the constants the model sets for itself, and where on the glass to aim
function launchSettingCases() {
  const out = [], r = rng(505);
  out.push({ fn: "constants", K_SPEED: L.LAUNCH.K_SPEED, F_LAT: L.LAUNCH.F_LAT, F_DEP: L.LAUNCH.F_DEP });
  for (const dist of [10, 15, 19.5, 27, 24]) { const c = L.calibrateLaunch(dist); out.push({ fn: "calibrate", dist, ...c.after }); }   // 24 last: the model is left as it was found
  for (let i = 0; i < 36; i++) {
    const dist = between(r, 2, 14), angle = between(r, -75, 75), player = [R.x + Math.sin(deg(angle))*dist, R.y + Math.cos(deg(angle))*dist];
    const c = { fn: "glassTarget", player, kind: KINDS[i%3], aimX: R.x + between(r, -1.5, 1.5), relZ: null, pos: null, form: null }, from = {};
    if (i%4 === 1) from.relZ = c.relZ = between(r, 8, 10.5);
    if (i%4 === 2) { c.pos = [player[0] + between(r, -1, 1), player[1] + between(r, -1, 1), between(r, 8, 10.5)]; c.form = randomForm(r); from.pos = obj3(c.pos); from.form = { jumper: c.form[0], floater: c.form[1], layup: c.form[2] }; }
    const g = L.glassTarget({ x: player[0], y: player[1] }, c.kind, c.aimX, from);
    out.push({ ...c, out: { target: arr3(g.target), works: g.works, range: g.range } });
  }
  return out;
}

// ---------- 4. noise ----------
// The noise settings a case runs under: the calibrated ones, as the game has them, or the ones noise.js starts
// with, and either with another value for BONUS, which the game sets from its own setting.
const NOISE0 = JSON.parse(JSON.stringify(N.NOISE));
function withNoise(cfg, fn) {
  Object.assign(N.NOISE, JSON.parse(JSON.stringify(NOISE0)));
  if (cfg.calibrated) Object.assign(N.NOISE, JSON.parse(JSON.stringify(CALIBRATION)));
  if (cfg.bonus != null) N.NOISE.BONUS = cfg.bonus;
  try { return fn(); } finally { Object.assign(N.NOISE, JSON.parse(JSON.stringify(NOISE0))); }
}
function scatterInput(c) {
  const s = {};
  if (c.kind) s.kind = c.kind;
  if (c.form) s.form = { jumper: c.form[0], floater: c.form[1], layup: c.form[2] };
  for (const k of ["dist", "q", "move", "contest", "clean", "fadeIn", "extra", "bump", "turn"]) if (c[k] != null) s[k] = c[k];
  return s;
}
function randomScatter(r, i, dist) {
  const s = { dist };
  if (i%3 === 0) s.form = randomForm(r); else if (i%3 === 1 || i%2) s.kind = pick(r, KINDS);
  if (i%4) s.q = r();
  if (i%2) s.move = between(r, 0, 14);
  if (i%3) s.contest = r();
  if (i%5 < 3) s.clean = r();
  if (i%7 === 0) s.fadeIn = between(r, 0, 5);
  if (i%6 === 0) s.extra = between(r, 0, 4);
  if (i%8 === 0) s.bump = between(r, 0, 4);
  if (i%9 === 0) s.turn = between(r, 0, 3);
  return s;
}
const randomSettings = (r, i) => ({ calibrated: i%4 !== 3, bonus: i%5 === 0 ? between(r, 0, 0.6) : null });
function noiseCases() {
  const out = [], r = rng(606);
  for (let i = 0; i < 160; i++) {
    const settings = randomSettings(r, i), sc = randomScatter(r, i, between(r, 0.5, 30));
    const o = withNoise(settings, () => N.scatterIn(scatterInput(sc)));
    out.push({ fn: "scatterIn", settings, sc, out: [o.lat, o.dep] });
  }
  for (let i = 0; i < 330; i++) {
    const dist = between(r, 0.8, 30), angle = between(r, -90, 90), inp = { player: [R.x + Math.sin(deg(angle))*dist, R.y + Math.cos(deg(angle))*dist] };
    const sc = randomScatter(r, i, dist), settings = randomSettings(r, i);
    if (sc.form) inp.form = sc.form; else if (sc.kind) inp.kind = sc.kind;
    if (i%4 === 0) inp.pos = [inp.player[0] + between(r, -1, 1), inp.player[1] + between(r, -1, 1), between(r, 7, 11)];
    if (i%4 === 1) inp.relZ = between(r, 7.5, 10.5);
    if (sc.contest != null) inp.contest = sc.contest;
    if (i%3) inp.timingMs = 40*gauss(r);
    if (i%5) inp.aimTheta = deg(2*gauss(r));
    if (i%2) inp.body = [5*gauss(r), 5*gauss(r)];
    if (i%50 === 49) inp.target = [R.x, R.y, 70];           // out of reach: no sensitivities, and so no noise
    // mostly ordinary draws; some far out in the tail, where the caps come in
    const big = i%6 === 0 ? 3 : 1, z = [big*gauss(r), big*gauss(r)];
    const o = withNoise(settings, () => N.sampleNoise(launchInput(inp), scatterInput(sc), z));
    out.push({ fn: "sampleNoise", settings, inp, sc, z, out: [o.dv, o.de, o.da] });
  }
  for (const seed of [1, 7, 99, -5, 2147483647, 123456789]) {
    const g = N.rngN(seed), u = []; for (let i = 0; i < 12; i++) u.push(g());
    const h = N.rngN(seed), z = []; for (let i = 0; i < 12; i++) z.push(N.gaussN(h));
    out.push({ fn: "rng", seed, u, z });
  }
  return out;
}

// ---------- 5. make rates ----------
// physRates in sim/game.js, which is not a module that can be loaded on its own: the same few lines, with the
// normal draws handed in.
function physRates(inp, sc, n, zs) {
  let m = 0, b = 0;
  for (let i = 0; i < n; i++) {
    const B = L.buildLaunch({ ...inp, noise: N.sampleNoise(inp, sc, zs[i]) });
    if (!B) continue;
    const res = P.simulateShot(B, { quick: true, hands: inp.hands || [] });
    if (res.made) m++; if (res.blocked) b++;
  }
  return { make: m/n, block: b/n };
}
// a defender's arm between the shooter and the rim, hand up where the ball goes by
function armInFront(r, player, how) {
  const ux = R.x - player[0], uy = R.y - player[1], ul = Math.hypot(ux, uy) || 1, d = between(r, 1.6, 2.6), side = how*pick(r, [-1, 1]);
  const x = player[0] + ux/ul*d - uy/ul*side, y = player[1] + uy/ul*d + ux/ul*side;
  return { r: 0.35, p: [x, y, between(r, 9.6, 11.2)], from: [x + ux/ul*0.6, y + uy/ul*0.6, 7.6], v: [between(r, -2, 2), between(r, -2, 2), 0], hold: 0.35, until: 1.2, rise: between(r, 0, 1.2), dur: 0.5 };
}
function rateCases() {
  const out = [], r = rng(707);
  for (let i = 0; i < 44; i++) {
    const kind = KINDS[i%3], dist = kind === "layup" ? between(r, 1.5, 5) : kind === "floater" ? between(r, 5, 13) : between(r, 8, 27);
    const settings = randomSettings(r, i), sc = randomScatter(r, i + 1, dist);
    const c = { fn: "makeRate", settings, n: 40, seed: 1 + Math.floor(r()*1e6), situ: { dist, kind, ...sc } };
    if (sc.form) delete c.situ.kind;
    if (i%4 === 1) { const a = between(r, -70, 70); c.situ.player = [R.x + Math.sin(deg(a))*dist, R.y + Math.cos(deg(a))*dist]; }
    if (i%5 === 2) c.situ.relZ = between(r, 8.5, 10);
    if (i%5 === 3) { const p = c.situ.player || [R.x, R.y + dist]; c.situ.pos = [p[0] + between(r, -0.5, 0.5), p[1] - between(r, 0, 0.6), between(r, 8.5, 10)]; }
    if (i%3 === 0) c.situ.timingMs = 25*gauss(r);
    if (i%2) c.situ.hands = [armInFront(r, c.situ.player || [R.x, R.y + dist], i%4 === 1 ? 0.1 : between(r, 0.5, 0.9))];
    const situ = { ...scatterInput(c.situ), dist };
    for (const k of ["relZ", "timingMs"]) if (c.situ[k] != null) situ[k] = c.situ[k];
    if (c.situ.player) situ.player = { x: c.situ.player[0], y: c.situ.player[1] };
    if (c.situ.pos) situ.pos = obj3(c.situ.pos);
    if (c.situ.hands) situ.hands = c.situ.hands.map(handFrom);
    const o = withNoise(settings, () => N.makeRate(situ, c.n, c.seed));
    out.push({ ...c, out: { rate: o.rate, blocks: o.blocks, nearOfMisses: o.nearOfMisses, airballs: o.airballs, labels: o.labels } });
  }
  for (let i = 0; i < 44; i++) {
    const kind = KINDS[i%3], dist = kind === "layup" ? between(r, 1.5, 5) : kind === "floater" ? between(r, 5, 13) : between(r, 8, 27), a = between(r, -70, 70);
    const settings = randomSettings(r, i), sc = randomScatter(r, i + 2, dist), inp = { player: [R.x + Math.sin(deg(a))*dist, R.y + Math.cos(deg(a))*dist] };
    if (sc.form) inp.form = sc.form; else inp.kind = sc.kind = kind;
    if (sc.contest != null) inp.contest = sc.contest;
    if (i%3 === 0) inp.timingMs = 25*gauss(r);
    if (i%4 === 0) inp.aimTheta = deg(gauss(r));
    if (i%5 === 0) inp.body = [3*gauss(r), 3*gauss(r)];
    if (i === 43) inp.target = [R.x, R.y, 70];              // out of reach: nothing is launched, and nothing goes in
    const hands = i%2 ? [armInFront(r, inp.player, i%4 === 1 ? 0.1 : between(r, 0.5, 0.9))] : null, n = 14 + (i%3)*13, zs = [];
    for (let k = 0; k < n; k++) zs.push([gauss(r), gauss(r)]);
    const full = launchInput(inp); if (hands) full.hands = hands.map(handFrom);
    const o = withNoise(settings, () => physRates(full, scatterInput(sc), n, zs));
    out.push({ fn: "rates", settings, inp, sc, hands, n, zs, out: [o.make, o.block] });
  }
  return out;
}

fs.mkdirSync(OUT, { recursive: true });
const flights = flightCases();
const lines = [
  write("math.json", "Math.sin and the rest, as bit patterns (hex of the IEEE double)", mathCases()),
  write("flights.json", "simulateShot: launch and options in, outcome, contacts and a thinned-out path (index, t, x, y, z) out; sum is t, x, y, z added up over the whole path", flights),
  write("pieces.json", "bounce, rimContact, armContact, idealSpeed and launchVelocity", pieceCases()),
  write("launches.json", "buildLaunch, with rimPlaneOffset and sensitivity of the same inputs, and how the launch fared", launchCases()),
  write("launch-settings.json", "the constants calibrateLaunch sets, and glassTarget", launchSettingCases()),
  write("noise.json", "scatterIn, sampleNoise with the z draws given, rngN and gaussN", noiseCases()),
  write("rates.json", "makeRate from a seed, and the game's physRates with the z draws given", rateCases()),
];
if (process.argv.includes("--summary")) {
  const count = {}, bump = k => count[k] = (count[k] || 0) + 1;
  for (const f of flights) {
    bump(f.out.label); if (f.out.tipped) bump(f.out.made ? "(tipped, made)" : "(tipped, missed)");
    if (f.out.contacts.some(k => k[0] === "rim" && k[7] === 0) && f.out.contacts.length) for (const k of new Set(f.out.contacts.map(k => "contact: " + k[0]))) bump(k);
  }
  console.log(Object.entries(count).sort().map(([k, v]) => `  ${k}: ${v}`).join("\n"));
}
console.log(lines.join("\n"));
