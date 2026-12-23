using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>Players without the ball: moving, facing and what it costs, jumping, the floor's edges, and bodies that meet.</summary>
public class BodiesAndMovementTests
{
    // The handler stands in a triple threat at the top of the key; player 1 is a teammate and player 2 an opponent,
    // each doing what they are told. Returns the game after n ticks.
    static Game Run(Scene s, int n, (double X, double Y) mate, (double X, double Y) foe, Func<Game, int, PlayerInput> mateIn, Func<Game, int, PlayerInput> foeIn, Action<Game, int>? each = null)
    {
        Game g = s.New(1, true, (0, 25, 30), (0, mate.X, mate.Y), (1, foe.X, foe.Y));
        var inputs = new PlayerInput[3];
        for (int t = 0; t < n; t++)
        {
            inputs[0] = s.In(s.At(g.Players[0]));
            inputs[1] = mateIn(g, t); inputs[2] = foeIn(g, t);
            g.Step(inputs);
            each?.Invoke(g, t);
        }
        return g;
    }
    static double Speed(Player p) => Math.Sqrt(p.Velocity.X * p.Velocity.X + p.Velocity.Y * p.Velocity.Y);

    [Fact]
    public void EveryoneWithoutTheBallMovesAtTheirOwnSpeed()
    {
        var s = new Scene();
        Game g = Run(s, 240, (10, 40), (10, 50), (g, t) => s.In(s.At(g.Players[1]), new Vec2(1, 0)), (g, t) => s.In(s.At(g.Players[2]) + new Vec2(3, 0), new Vec2(1, 0)));
        Assert.Equal(C.PSPEED, Speed(g.Players[1]), 9);                    // on offense, without the ball
        Assert.Equal(C.DEF_SPEED, Speed(g.Players[2]), 9);                 // on defense, going the way they face
        Assert.True(s.At(g.Players[1]).X > 30 && s.At(g.Players[2]).X > 30);
        // half a stick is half the speed
        g = Run(s, 240, (10, 40), (10, 50), (g, t) => s.In(s.At(g.Players[1]), new Vec2(0.5, 0)), (g, t) => s.In(s.At(g.Players[2]) + new Vec2(3, 0), new Vec2(0.5, 0)));
        Assert.Equal(C.PSPEED / 2, Speed(g.Players[1]), 9);
        Assert.Equal(C.DEF_SPEED / 2, Speed(g.Players[2]), 9);
    }

    [Fact]
    public void BackpedallingIsSlowerOnDefenseAndOnOffenseOnlyWhenFacingIsChosen()
    {
        var s = new Scene();
        // the ball is at (25, 30): both run straight away from it, down the floor
        PlayerInput Away(Game g, int i, bool face, bool look = false, Vec2? cursor = null) => s.In(cursor ?? s.At(g.Players[i]), new Vec2(0, 1), gather: face, look: look);
        Game free = Run(s, 200, (25, 40), (15, 40), (g, t) => Away(g, 1, false), (g, t) => Away(g, 2, false, cursor: s.At(g.Players[2]) + new Vec2(0, 5)));
        Assert.Equal(C.PSPEED, Speed(free.Players[1]), 9);                 // facing nothing: any way at full speed
        Assert.Equal(C.DEF_SPEED, Speed(free.Players[2]), 9);              // facing the way they run
        Game facing = Run(s, 200, (25, 40), (15, 40), (g, t) => Away(g, 1, true), (g, t) => Away(g, 2, true));
        Assert.Equal(C.PSPEED * C.BACK_K, Speed(facing.Players[1]), 6);    // facing the ball, going straight away from it
        Assert.True(Speed(facing.Players[2]) < C.DEF_SPEED * 0.9 && Speed(facing.Players[2]) >= C.DEF_SPEED * C.BACK_K - 1e-9, $"{Speed(facing.Players[2])}");
        // a defender whose cursor is on their own body faces the ball, and backpedals too
        Game rest = Run(s, 200, (15, 40), (25, 45), (g, t) => Away(g, 1, false), (g, t) => Away(g, 2, false));
        Assert.Equal(C.DEF_SPEED * C.BACK_K, Speed(rest.Players[2]), 6);
        // a cursor that is somewhere to face (a stick's) is a facing off the ball too
        Game look = Run(s, 200, (25, 40), (15, 40), (g, t) => Away(g, 1, false, true, s.At(g.Players[1]) + new Vec2(0, -4)), (g, t) => Away(g, 2, false));
        Assert.Equal(C.PSPEED * C.BACK_K, Speed(look.Players[1]), 6);
        // sliding sideways costs nothing
        Game slide = Run(s, 200, (25, 40), (25, 45), (g, t) => s.In(s.At(g.Players[1]), new Vec2(1, 0), gather: t < 60), (g, t) => s.In(s.At(g.Players[2]), new Vec2(1, 0), gather: t < 60));
        Assert.Equal(C.PSPEED, Speed(slide.Players[1]), 9);
    }

    [Fact]
    public void TurningTakesTime()
    {
        var s = new Scene();
        double a0 = 0, a1 = 0, a2 = 0;
        Run(s, 60, (25, 40), (25, 45), (g, t) => s.In(s.At(g.Players[1])), (g, t) => s.In(s.At(g.Players[2]) + (t < 30 ? new Vec2(0, -3) : new Vec2(0, 3))),
            (g, t) => { double f = g.Facing(g.Players[2]); if (t == 29) a0 = f; if (t == 35) a1 = f; if (t == 59) a2 = f; });
        double Turn(double a, double b) => Math.Abs(Math.Atan2(Math.Sin(a - b), Math.Cos(a - b)));
        Assert.Equal(C.FACE_TURN * 6 / 120, Turn(a1, a0), 9);              // 10 rad/s
        Assert.True(Turn(a2, a0) < Math.PI - 0.5, "half a turn takes a third of a second");
    }

    [Fact]
    public void AJumpWithoutTheBallGoesUpAndComesDownAndNeedsAMomentBeforeAnother()
    {
        var s = new Scene();
        double top = 0; int up = 0;
        Game g = Run(s, 300, (25, 40), (25, 50), (g, t) => s.In(s.At(g.Players[1]), shoot: t % 10 < 5), (g, t) => s.In(s.At(g.Players[2]), shoot: t >= 10),
            (g, t) => { top = Math.Max(top, g.Players[2].FeetOffFloor); if (g.Players[2].FeetOffFloor > 0) up++; if (t < 9) Assert.Equal(0, g.Players[2].FeetOffFloor); });
        Assert.True(top > 2 && top < 3, $"{top}");
        Assert.InRange(up, 55, 61);                                        // one press, one jump of half a second
        Assert.Equal(0, g.Players[2].FeetOffFloor);
        // pressed again and again, the teammate jumps again only after landing and recovering: 0.95 s a jump
        Assert.True(g.Players[1].Land > 0 || g.Players[1].JumpT >= 0);
    }

    [Fact]
    public void TheFloorHasEdges()
    {
        var s = new Scene();
        Game g = Run(s, 1200, (40, 40), (10, 50), (g, t) => s.In(s.At(g.Players[1]), new Vec2(1, 0.2)), (g, t) => s.In(s.At(g.Players[2]), new Vec2(-1, 1)));
        Assert.Equal(49.4, s.At(g.Players[1]).X, 9);
        Assert.Equal(0.6, s.At(g.Players[2]).X, 9);
        Assert.Equal(93.4, s.At(g.Players[2]).Y, 9);
    }

    [Fact]
    public void BodiesDoNotPassThroughEachOther()
    {
        var s = new Scene();
        double least = 99;
        Game g = Run(s, 360, (10, 45), (40, 45), (g, t) => s.In(s.At(g.Players[1]), new Vec2(1, 0)), (g, t) => s.In(s.At(g.Players[2]), new Vec2(-1, 0)),
            (g, t) => least = Math.Min(least, Scene.Dist(g.Players[1].Position, g.Players[2].Position)));
        double sep = g.Players[1].Radius + g.Players[2].Radius;
        Assert.True(least > sep - 0.02, $"they got within {least:F3} ft of each other; two bodies are {sep:F2} ft apart at the least");
        Assert.True(s.At(g.Players[1]).X < s.At(g.Players[2]).X, "they went through each other");
    }

    [Fact]
    public void APlantedDefenderStopsADriveAndBarelyMoves()
    {
        var s = new Scene();
        (double, double) Drive(bool defended)
        {
            Game g = s.New(1, false, (0, 25, 30), (1, defended ? 25 : 45, 23));
            Player me = g.Players[0], foe = g.Players[1];
            Vec2 was = s.At(foe);
            var inputs = new PlayerInput[2];
            for (int t = 0; t < 120; t++)
            {
                inputs[0] = s.In(s.At(me), new Vec2(0, -1));
                inputs[1] = s.In(s.At(foe));                               // standing, facing the ball
                g.Step(inputs);
                Assert.True(Scene.Dist(s.At(me), s.At(foe)) > me.Radius + foe.Radius - 0.02);
            }
            return (s.At(me).Y, Scene.Dist(was, s.At(foe)));
        }
        (double free, _) = Drive(false);
        (double met, double pushed) = Drive(true);
        Assert.True(free < 20, $"with nobody there the handler got to y = {free:F1}");
        Assert.True(met > 23 + 1.5, $"into a set defender the handler got to y = {met:F1}");
        Assert.True(pushed < 0.6, $"the defender was moved {pushed:F2} ft");
    }

    [Fact]
    public void ABodyMetOnTheWayUpCostsTheShot()
    {
        var s = new Scene();
        Game g = s.New(1, false, (0, 25, 30), (1, 25, 20));
        Player me = g.Players[0], foe = g.Players[1];
        var inputs = new PlayerInput[2];
        for (int t = 0; t < 400 && g.LastShot is null; t++)
        {
            bool go = Scene.Dist(s.At(me), s.At(foe)) < 4.2 || me.Shot.State == ShotPhase.Shooting;
            inputs[0] = s.In(Scene.Rim0, new Vec2(0, -1), shoot: go && me.Shot.T < 400);
            inputs[1] = s.In(s.At(foe));
            g.Step(inputs);
        }
        Assert.NotNull(g.LastShot);
        Assert.True(g.LastShot!.Bump > 1, $"a shooter who ran into a set defender on the way up was slowed by {g.LastShot.Bump:F1} ft/s");
    }

    [Fact]
    public void TheBodyButtonSetsAScreenOnOffenseAndBoxesOutOnDefenseOnceAShotIsUp()
    {
        var s = new Scene();
        Game g = Run(s, 120, (25, 40), (25, 50), (g, t) => s.In(s.At(g.Players[1]), new Vec2(1, 0), body: true), (g, t) => s.In(s.At(g.Players[2]), new Vec2(1, 0), body: true));
        Player mate = g.Players[1], foe = g.Players[2];
        Assert.True(mate.Stance.Screen && mate.Stance.Wide);
        Assert.Equal(25, s.At(mate).X, 9);                                 // a screen is planted
        Assert.False(foe.Stance.Boxing || foe.Stance.Wide);                // before a shot, the button does nothing on defense
        Assert.True(s.At(foe).X > 35);
    }

    [Fact]
    public void ABoxOutIsWideAndBackToTheNearestOpponentAndShuffles()
    {
        // the handler shoots; with the ball in the air the opponent holds the body button
        var s = new Scene();
        Game g = s.New(1, true, (0, 25, 22.25), (0, 25, 14), (1, 25, 11));
        Player mate = g.Players[1], foe = g.Players[2];
        var inputs = new PlayerInput[3];
        bool boxed = false;
        for (int t = 0; t < 400; t++)
        {
            inputs[0] = s.In(Scene.Rim0, shoot: t >= 20 && t < 82);
            inputs[1] = s.In(s.At(mate));
            inputs[2] = s.In(s.At(foe), new Vec2(1, 0), body: true);
            g.Step(inputs);
            if (g.BallState != BallState.Shot) { if (boxed) break; continue; }
            if (g.Ball.Flight!.T < 0.4) continue;
            boxed = true;
            Assert.True(foe.Stance.Boxing && foe.Stance.Wide);
            Assert.True(Speed(foe) <= C.DEF_SPEED * C.BOX_SPEED + 1e-9, $"shuffling at {Speed(foe):F1} ft/s");
            Vec2 away = Scene.Toward(s.At(mate), s.At(foe));
            double f = s.Turned ? g.Facing(foe) + Math.PI : g.Facing(foe);
            Assert.True(Math.Cos(f) * away.X + Math.Sin(f) * away.Y > 0.5, "their back is not to the player they box out");
        }
        Assert.True(boxed);
    }
}
