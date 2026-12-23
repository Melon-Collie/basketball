using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>Passing: a ball aimed and thrown, and whoever's hands it comes to.</summary>
public class PassingTests
{
    // The handler in a triple threat on the left wing, a teammate 15 ft to their right, and two opponents somewhere.
    static Game TwoOnTwo(Scene s, (double X, double Y) d1, (double X, double Y) d2, int seed = 3) =>
        s.New(seed, true, (0, 20, 25), (0, 35, 25), (1, d1.X, d1.Y), (1, d2.X, d2.Y));

    // Everybody stands with their cursor on themselves, except what `mine` says for the handler on the first ticks.
    static void Step(Scene s, Game g, int tick, Func<int, PlayerInput?> first, Func<Player, PlayerInput?>? other = null)
    {
        var inputs = new PlayerInput[g.Players.Count];
        for (int i = 0; i < inputs.Length; i++) inputs[i] = (i == 0 ? first(tick) : other?.Invoke(g.Players[i])) ?? s.In(s.At(g.Players[i]));
        g.Step(inputs);
    }

    [Fact]
    public void APassAimedAtATeammateIsCaught()
    {
        var s = new Scene();
        Game g = TwoOnTwo(s, (10, 10), (40, 10));
        Player me = g.Players[0], mate = g.Players[1];
        Assert.Same(me, g.Handler);
        bool inAir = false;
        for (int t = 0; t < 240 && g.Handler != mate; t++)
        {
            Step(s, g, t, k => s.In(s.At(me), pass: k < 3, aim: new Vec2(1, 0)));
            if (g.BallState == BallState.Pass) { inAir = true; Assert.Null(g.Handler); Assert.Equal(0, g.TeamWithBall); }
            if (t < 20) Assert.Same(me, g.Handler);                         // the wind-up: 0.2 s before it leaves
        }
        Assert.True(inAir, "the ball was never in the air");
        Assert.Same(mate, g.Handler);
        Assert.Equal(BallState.Held, g.BallState);
        Assert.Equal(HoldState.Pivot, mate.Hold.State);                    // caught standing: a triple threat
        Assert.True(mate.Hold.Live);
        Assert.Equal("Caught", mate.LastMove);
        Assert.Equal("Chest pass", me.LastMove);
        Assert.True(g.OnOffense(me) && g.OnOffense(mate) && !g.OnOffense(g.Players[2]));
    }

    [Fact]
    public void APassAtTheCursorGoesWhereTheCursorIs()
    {
        var s = new Scene();
        Game g = TwoOnTwo(s, (10, 10), (40, 10));
        Player me = g.Players[0], mate = g.Players[1];
        for (int t = 0; t < 240 && g.Handler != mate; t++) Step(s, g, t, k => s.In(s.At(mate), pass: k < 3));
        Assert.Same(mate, g.Handler);
    }

    [Fact]
    public void ACatchOnTheMoveIsGatherStepsWithTheDribbleStillThere()
    {
        var s = new Scene();
        Game g = TwoOnTwo(s, (10, 40), (40, 40));
        Player me = g.Players[0], mate = g.Players[1];
        for (int t = 0; t < 240 && g.Handler != mate; t++)
            Step(s, g, t, k => s.In(s.At(me), pass: k >= 40 && k < 43, aim: Scene.Toward(s.At(me), s.At(mate) + new Vec2(0, -6.5))), p => p == mate ? s.In(s.At(mate), move: new Vec2(0, -1)) : null);
        Assert.Same(mate, g.Handler);
        Assert.Equal(HoldState.Steps, mate.Hold.State);
        Assert.True(mate.Hold.Live);
        Assert.Equal("Caught on the move", mate.LastMove);
    }

    [Fact]
    public void APassAimedAtNobodyGoesAboutPassRangeAndIsLooseAndCanBePickedUp()
    {
        var s = new Scene();
        Game g = s.New(3, true, (0, 40, 30), (0, 40, 45), (1, 10, 10), (1, 40, 10));
        Player me = g.Players[0], mate = g.Players[1];
        Vec2 from = s.At(me);
        double landed = -1;
        for (int t = 0; t < 600 && g.Handler is null || t < 30; t++)
        {
            Step(s, g, t, k => s.In(s.At(me), pass: k < 3, aim: new Vec2(-1, 0)),
                p => p == mate && g.BallState == BallState.Loose && s.Ball(g) is Vec3 b ? s.In(s.At(mate), move: Scene.Toward(s.At(mate), new Vec2(b.X, b.Y))) : null);
            if (landed < 0 && g.BallState == BallState.Loose) { Vec3 b = s.Ball(g)!.Value; landed = Scene.Dist(from, new Vec2(b.X, b.Y)); Assert.Null(g.TeamWithBall); Assert.Equal(0, g.Possession); }
        }
        Assert.True(landed >= C.PASS_RANGE && landed < C.PASS_RANGE + 12, $"it came down {landed:F1} ft away");
        Assert.Same(mate, g.Handler);
        Assert.Equal("Recovered", mate.LastMove);
    }

    [Fact]
    public void ADefenderInTheLaneInterceptsOrDeflects()
    {
        var s = new Scene();
        Game g = TwoOnTwo(s, (28, 25), (40, 10));
        Player me = g.Players[0], mate = g.Players[1], thief = g.Players[2];
        for (int t = 0; t < 240 && g.Handler != thief && g.BallState != BallState.Loose; t++)
            Step(s, g, t, k => s.In(s.At(me), pass: k < 3, aim: new Vec2(1, 0)));
        Assert.NotSame(mate, g.Handler);
        Assert.True(g.Handler == thief || thief.LastMove == "Deflection", $"{g.BallState}, {thief.LastMove}");
        Assert.Same(thief, g.Handler);                                     // 8 ft away, facing it, with time to see it: caught
        Assert.Equal("Intercepted", thief.LastMove);
        Assert.True(g.OnOffense(thief) && !g.OnOffense(me));
        Assert.Equal(1, g.TeamWithBall);
        Assert.NotSame(me.Basket, thief.Basket);                           // and they attack the other basket
        Assert.Equal(1, me.Stats.To);
    }

    [Fact]
    public void APassThrownStraightIntoADefenderComesOffThem()
    {
        // 3 ft away the ball is on them before they can catch it: it comes off the body, and is anyone's.
        var s = new Scene();
        Game g = TwoOnTwo(s, (23.2, 25), (40, 10));
        Player me = g.Players[0], foe = g.Players[2];
        for (int t = 0; t < 60 && g.BallState != BallState.Loose; t++) Step(s, g, t, k => s.In(s.At(me), pass: k < 3, aim: new Vec2(1, 0)));
        Assert.Equal(BallState.Loose, g.BallState);
        Assert.Equal("Deflection", foe.LastMove);
        Assert.Null(g.Handler);
    }

    [Fact]
    public void AHandInTheLaneDeflectsAPassTheBodyCannotReach()
    {
        // The defender stands nearly 2 ft off the pass's line, out of a body's reach of it, and reaches a hand into it.
        var s = new Scene();
        Game g = TwoOnTwo(s, (28, 26.2), (40, 10));
        Player me = g.Players[0], mate = g.Players[1], foe = g.Players[2];
        for (int t = 0; t < 240 && g.Handler is null || t < 30; t++)
            Step(s, g, t, k => s.In(s.At(me), pass: k < 3, aim: new Vec2(1, 0)), p => p == foe ? s.In(s.At(foe) + new Vec2(0, -3)) : null);
        Assert.Equal("Deflection", foe.LastMove);
        Assert.Equal("Deflected", me.LastMove);
    }

    [Fact]
    public void AHeldButtonIsALobOverADefender()
    {
        var s = new Scene();
        Game g = TwoOnTwo(s, (28, 25), (40, 10));
        Player me = g.Players[0], mate = g.Players[1];
        double top = 0;
        for (int t = 0; t < 400 && g.Handler != mate; t++)
        {
            Step(s, g, t, k => s.In(s.At(me), pass: k < 60, aim: new Vec2(1, 0)));
            if (g.BallState == BallState.Pass) top = Math.Max(top, g.BallPosition!.Value.Z);
        }
        Assert.Same(mate, g.Handler);                                      // over the defender who picks off a chest pass
        Assert.Equal("Lob", me.LastMove);
        Assert.True(top > 9, $"a lob held for half a second went {top:F1} ft up");
    }

    [Fact]
    public void ASecondTapIsABouncePass()
    {
        var s = new Scene();
        Game g = TwoOnTwo(s, (10, 10), (40, 10));
        Player me = g.Players[0], mate = g.Players[1];
        double low = 99;
        for (int t = 0; t < 400 && g.Handler != mate; t++)
        {
            Step(s, g, t, k => s.In(s.At(me), pass: k < 3 || (k >= 8 && k < 11), aim: new Vec2(1, 0)));
            if (g.BallState == BallState.Pass) low = Math.Min(low, g.BallPosition!.Value.Z);
        }
        Assert.Equal("Bounce pass", me.LastMove);
        Assert.Same(mate, g.Handler);
        Assert.True(low < 0.5, $"it never got lower than {low:F2} ft");
    }

    [Fact]
    public void AlonePassingIsAllowedAndTheBallCanBeFetched()
    {
        // one player, the shot lab: a pass is still a pass, at nobody, and the passer can go and get it
        var g = new Game(new GameOptions { Players = new[] { new PlayerSetup(0, new Vec2(25, 30)) { TripleThreat = true } } });
        Player me = g.Players[0];
        var input = new PlayerInput[1];
        for (int t = 0; t < 900 && (g.Handler is null || t < 30); t++)
        {
            Vec2 to = g.BallPosition is Vec3 b ? new Vec2(b.X, b.Y) : me.Position;
            input[0] = new PlayerInput { Cursor = me.Position, Pass = t < 3, PassAim = new Vec2(1, 0), Move = g.BallState == BallState.Loose ? Scene.Toward(me.Position, to) : Vec2.Zero };
            g.Step(input);
        }
        Assert.Same(me, g.Handler);
        Assert.Equal("Recovered", me.LastMove);
    }

    [Fact]
    public void APassOutOfTheAirGoesAtOnce()
    {
        // up for a shot, and the pass button instead: no wind-up, and the passer comes down without the ball (no travel)
        var s = new Scene();
        Game g = TwoOnTwo(s, (10, 10), (40, 10));
        Player me = g.Players[0], mate = g.Players[1];
        int thrown = -1;
        for (int t = 0; t < 300 && g.Handler != mate; t++)
        {
            Step(s, g, t, k => s.In(Scene.Rim0, shoot: k >= 10, pass: k >= 50 && k < 53, aim: new Vec2(1, 0)));
            if (thrown < 0 && g.BallState == BallState.Pass) thrown = t;
        }
        Assert.Equal(50, thrown);
        Assert.Equal("Jump pass", me.LastMove);
        Assert.Same(mate, g.Handler);
        Assert.Equal(0, me.Stats.Fga + me.Stats.To);
        Assert.Null(g.LastCall);
    }

    [Fact]
    public void GoingUpCallsOffAPassBeingWoundUp()
    {
        var s = new Scene();
        Game g = TwoOnTwo(s, (10, 10), (40, 10));
        Player me = g.Players[0];
        for (int t = 0; t < 40; t++)
        {
            Step(s, g, t, k => s.In(Scene.Rim0, shoot: k >= 10, pass: k >= 5 && k < 8, aim: new Vec2(1, 0)));
            if (t == 7) Assert.NotNull(me.Passing);
            Assert.NotEqual(BallState.Pass, g.BallState);
        }
        Assert.Null(me.Passing);
        Assert.Equal(ShotPhase.Shooting, me.Shot.State);
    }
}
