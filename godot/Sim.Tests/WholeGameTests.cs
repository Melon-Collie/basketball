using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>Whole games: the same one twice, the same one turned round, and five against five left to the stand-in brain.</summary>
public class WholeGameTests
{
    // Two against two, scripted for three seconds in the scene (a dribble, a pass to a cutter, a drive and a shot,
    // against a defender who slides, reaches, swipes and jumps), and then left to the stand-in brain.
    static Game TwoOnTwo(Scene s, int seed) => s.New(seed, true, (0, 20, 28), (0, 37, 26), (1, 20.5, 24.6), (1, 34, 22));

    static void Script(Scene s, Game g, int t, PlayerInput[] inputs)
    {
        if (t >= 360) { for (int i = 0; i < inputs.Length; i++) inputs[i] = StandIn.For(g, g.Players[i]); return; }
        Player a = g.Players[0], b = g.Players[1], c = g.Players[2], d = g.Players[3];
        Vec2 pa = s.At(a), pb = s.At(b), pc = s.At(c), pd = s.At(d);
        Vec3 ball = s.Ball(g) ?? new Vec3(pa.X, pa.Y, 3);
        var bxy = new Vec2(ball.X, ball.Y);
        // the first handler: on the floor, a dribble to the right with the ball out wide, then a pass at the cutter
        inputs[0] = g.Handler == a
            ? s.In(pa + new Vec2(3.3, -1.7), t < 70 ? new Vec2(0.9, -0.2) : Vec2.Zero, gather: t >= 5 && t < 8, pass: t >= 70 && t < 73, aim: Scene.Toward(pa, pb + new Vec2(-1.1, -5.3)))
            : s.In(pa + new Vec2(0.2, -4.1), new Vec2(-0.4, 0.7), gather: true, look: t > 200);
        // the cutter: to the rim, and up with the ball once they have it
        bool mine = g.Handler == b || b.Shot.State == ShotPhase.Shooting;
        inputs[1] = mine ? s.In(Scene.Rim0 + new Vec2(0.37, 0.21), new Vec2(-0.25, -1), shoot: b.Shot.State == ShotPhase.Shooting ? b.Shot.T < 430 : Scene.Dist(pb, Scene.Rim0) < 9.3)
                         : s.In(pb, t > 40 ? new Vec2(-0.3, -1) : Vec2.Zero, shoot: g.BallState == BallState.Loose && Scene.Dist(pb, bxy) < 2.1);
        // on the ball: stay in front, point at the ball, swipe now and then; after the pass, chase the ball
        Vec2 front = pa + Scene.Toward(pa, Scene.Rim0) * 2.9;
        inputs[2] = s.In(t % 90 < 50 ? bxy + new Vec2(0.11, 0.07) : pc, Clamp((front - pc) * 0.8 + (g.Handler == a ? Vec2.Zero : Scene.Toward(pc, bxy))), pass: t % 50 >= 45, shoot: t > 150 && t % 100 < 30, body: t > 180);
        // off the ball: between the cutter and the rim, a hand up, up with the shot, and box out
        Vec2 help = pb + Scene.Toward(pb, Scene.Rim0) * 3.7;
        inputs[3] = s.In(pd, Clamp((help - pd) * 0.6), shoot: b.Shot.State == ShotPhase.Shooting && b.Shot.T > 150, gather: t % 60 < 20, body: g.BallState == BallState.Shot);
    }
    static Vec2 Clamp(Vec2 v) { double l = Math.Sqrt(v.X * v.X + v.Y * v.Y); return l > 1 ? v / l : v; }

    // Everything about a game that can be seen, written in the scene.
    static List<double> Seen(Scene s, Game g)
    {
        var all = new List<double> { g.Handler?.Id ?? -1, (int)g.BallState, g.Possession, g.TeamWithBall ?? -1, g.Random.State, g.Effects.Count };
        if (s.Ball(g) is Vec3 b) { all.Add(b.X); all.Add(b.Y); all.Add(b.Z); }
        foreach (Player p in g.Players)
        {
            Vec2 at = s.At(p), v = s.D(p.Velocity);
            var (l, r) = g.Hands(p);
            Vec2 lh = s.P(new Vec2(l.X, l.Y)), rh = s.P(new Vec2(r.X, r.Y));
            double f = g.Facing(p) + (s.Turned ? Math.PI : 0);
            all.AddRange(new[] { at.X, at.Y, v.X, v.Y, p.FeetOffFloor, Math.Cos(f), Math.Sin(f), lh.X, lh.Y, l.Z, rh.X, rh.Y, r.Z, p.HandUp, p.Stats.Fga, p.Stats.Pts, p.Stats.To, (int)p.Hold.State, (int)p.Shot.State });
        }
        return all;
    }
    static string Words(Game g) => string.Join("|", g.Players.Select(p => p.LastMove)) + " / " + string.Join("|", g.Texts.Select(x => x.Text));

    [Fact]
    public void TheSameSeedAndInputsGiveTheSameGame()
    {
        var s = new Scene();
        Game a = TwoOnTwo(s, 7), b = TwoOnTwo(s, 7);
        var ia = new PlayerInput[4]; var ib = new PlayerInput[4];
        var handlers = new HashSet<int>();
        for (int t = 0; t < 3600; t++)
        {
            Script(s, a, t, ia); Script(s, b, t, ib);
            a.Step(ia); b.Step(ib);
            Assert.Equal(Seen(s, a), Seen(s, b));                          // to the last bit
            Assert.Equal(Words(a), Words(b));
            if (a.Handler is Player h) handlers.Add(h.Id);
        }
        Assert.NotNull(a.LastShot);
        Assert.True(handlers.Count >= 3, $"only {handlers.Count} players ever had the ball");
        Game other = TwoOnTwo(s, 8);
        for (int t = 0; t < 3600; t++) { Script(s, other, t, ia); other.Step(ia); }
        Assert.NotEqual(Seen(s, a), Seen(s, other));                       // and another seed is another game
    }

    [Fact]
    public void TheSameGameWithTheTeamsAtTheOtherEndsIsTheGameTurnedRound()
    {
        // Each team's own play is worked out in its own basket's view, and each reads the other through the court, so
        // swapping which basket each team attacks, with every input turned round, has to turn the whole game round.
        Scene s = new(), turned = new(turned: true);
        Game a = TwoOnTwo(s, 7), b = TwoOnTwo(turned, 7);
        Assert.Same(a.Court.Baskets[0], a.Players[0].Basket);
        Assert.Same(b.Court.Baskets[1], b.Players[0].Basket);
        Assert.Same(b.Court.Baskets[0], b.Players[2].Basket);
        var ia = new PlayerInput[4]; var ib = new PlayerInput[4];
        for (int t = 0; t < 3600; t++)
        {
            Script(s, a, t, ia); Script(turned, b, t, ib);
            a.Step(ia); b.Step(ib);
            List<double> sa = Seen(s, a), sb = Seen(turned, b);
            Assert.Equal(sa.Count, sb.Count);
            for (int i = 0; i < sa.Count; i++) Assert.True(Math.Abs(sa[i] - sb[i]) < 1e-9, $"tick {t}, value {i}: {sa[i]:R} one way round, {sb[i]:R} the other. {Words(a)} // {Words(b)}");
            Assert.Equal(Words(a), Words(b));
        }
        Assert.NotNull(a.LastShot);
        Assert.Equal(a.LastShot!.Out, b.LastShot!.Out);
    }

    [Fact]
    public void FiveOnFiveLeftToTheStandInsStaysAGameForAMinute()
    {
        var s = new Scene();
        (double X, double Y)[] spots = { (25, 30), (9, 23), (41, 23), (4, 7), (46, 7) };
        var setup = new List<(int, double, double)>();
        foreach (var (x, y) in spots) setup.Add((0, x, y));
        foreach (var (x, y) in spots) setup.Add((1, x, y - 4));
        Game g = s.New(11, true, setup.ToArray());
        var inputs = new PlayerInput[10];
        var handlers = new HashSet<int>();
        var states = new HashSet<BallState>();
        int possessions = 0, team = g.Possession;
        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
        for (int t = 0; t < 60 * 120; t++)
        {
            for (int i = 0; i < 10; i++) inputs[i] = StandIn.For(g, g.Players[i]);
            g.Step(inputs);
            foreach (Player p in g.Players)
            {
                var (l, r) = g.Hands(p);
                double[] all = { p.Position.X, p.Position.Y, p.Velocity.X, p.Velocity.Y, p.FeetOffFloor, g.Facing(p), l.X, l.Y, l.Z, r.X, r.Y, r.Z };
                Assert.True(all.All(Finite), $"tick {t}, player {p.Id}: {string.Join(", ", all)}");
                Assert.True(p.Position.X >= 0.6 - 1e-9 && p.Position.X <= 49.4 + 1e-9 && p.Position.Y >= 0.6 - 1e-9 && p.Position.Y <= 93.4 + 1e-9, $"tick {t}, player {p.Id} at {p.Position}");
                Assert.True(p.FeetOffFloor >= 0 && p.FeetOffFloor < 4);
            }
            Assert.True(g.BallPosition is not null, $"tick {t}: no ball, {g.BallState}");
            Vec3 b = g.BallPosition!.Value;
            Assert.True(Finite(b.X) && Finite(b.Y) && Finite(b.Z) && b.Z > 0 && b.Z < 30, $"tick {t}: the ball at {b}");
            // on the floor's side of the lines, but for a shot on its way, which may be going long
            double slack = g.BallState == BallState.Shot ? 6 : 1e-9;
            Assert.True(b.X >= -slack && b.X <= 50 + slack && b.Y >= -slack && b.Y <= 94 + slack, $"tick {t}: the ball at {b}, {g.BallState}");
            Assert.Equal(g.Handler is not null, g.BallState == BallState.Held);
            if (g.Handler is Player h) { handlers.Add(h.Id); Assert.True(g.OnOffense(h)); Assert.Equal(h.Team, g.TeamWithBall); }
            states.Add(g.BallState);
            if (g.Possession != team) { possessions++; team = g.Possession; }
        }
        Assert.True(handlers.Count >= 4, $"the ball was in {handlers.Count} players' hands");
        Assert.True(possessions >= 2, $"the ball changed sides {possessions} times");
        Assert.NotNull(g.LastShot);
        Assert.Contains(BallState.Pass, states);
        Assert.Contains(BallState.Shot, states);
    }
}
