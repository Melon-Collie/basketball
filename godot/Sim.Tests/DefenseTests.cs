using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>A player on defense: the hand, the swipe, the jump, and what they do to a dribble and to a shot.</summary>
public class DefenseTests
{
    // The handler on the dribble 20 ft out, straight on, and a defender 2.5 ft in front of them. The handler puts the
    // ball where `ballAt` says (the cursor, from their center); the defender points at the ball, and swipes from
    // tick `at` on (or never, with at < 0). What became of the ball, within a second and a half.
    static string Reach(int at, Vec2 ballAt, bool post, bool swipe)
    {
        var s = new Scene();
        Game g = s.New(2, false, (0, 25, 25), (1, 25, 22.5));
        Player me = g.Players[0], foe = g.Players[1];
        var inputs = new PlayerInput[2];
        for (int t = 0; t < 180; t++)
        {
            Vec3 b = s.Ball(g)!.Value;
            inputs[0] = s.In(s.At(me) + ballAt, body: post);
            inputs[1] = s.In(new Vec2(b.X, b.Y), pass: swipe && at >= 0 && t >= at && (t - at) % 100 < 5);
            g.Step(inputs);
            if (g.Handler == foe) return "steal";
            if (g.BallState == BallState.Loose) return "loose";
        }
        return "kept";
    }

    static int Count(string what, Vec2 ballAt, bool post, bool swipe)
    {
        int n = 0;
        for (int at = 60; at < 120; at += 2) if (Reach(at, ballAt, post, swipe) == what) n++;
        return n;
    }

    [Fact]
    public void ASwipeTakesAnExposedDribbleAndNotATightOrAShieldedOne()
    {
        // 30 swipes, each begun at a different moment of the dribble
        var open = new Vec2(4, -6);                                        // out in front, toward the defender
        int exposed = Count("steal", open, false, true), tight = Count("steal", Vec2.Zero, false, true), shielded = Count("steal", open, true, true);
        Assert.True(exposed >= 8, $"an exposed dribble was taken {exposed} times in 30");
        Assert.True(tight == 0, $"a tight dribble was taken {tight} times in 30");
        Assert.True(shielded == 0, $"a dribble behind the body was taken {shielded} times in 30");
        Assert.Equal(0, Count("loose", Vec2.Zero, false, true) + Count("loose", open, true, true));
    }

    [Fact]
    public void APassiveHandOnTheBallKnocksItLoose()
    {
        // the same hand, there but not swiping: the ball comes off it, and is anyone's
        Assert.Equal("loose", Reach(-1, new Vec2(4, -6), false, false));
        Assert.Equal("kept", Reach(-1, Vec2.Zero, false, false));
    }

    [Fact]
    public void ASwipeLeavesTheDefenderOffBalance()
    {
        var s = new Scene();
        Game g = s.New(2, false, (0, 25, 25), (1, 25, 15));
        Player foe = g.Players[1];
        var inputs = new PlayerInput[2];
        for (int t = 0; t < 80; t++)
        {
            inputs[0] = s.In(s.At(g.Players[0])); inputs[1] = s.In(s.At(foe) + new Vec2(0, 3), new Vec2(1, 0), pass: t >= 30 && t < 33); g.Step(inputs);
            if (t == 40) Assert.True(foe.Hand.Swiping);
        }
        Assert.False(foe.Hand.Swiping);                                    // the swipe is over, and they are still off balance
        Assert.True(foe.Hand.OffT > 0);
        double v = Math.Abs(foe.Velocity.X);
        Assert.True(v < C.DEF_SPEED * C.OFF_K + 1e-9, $"off balance at {v:F1} ft/s");
        for (int t = 0; t < 120; t++) { inputs[1] = s.In(s.At(foe) + new Vec2(0, 3), new Vec2(1, 0)); g.Step(inputs); }
        Assert.False(foe.Hand.Swiping);
        Assert.Equal(C.DEF_SPEED, Math.Abs(foe.Velocity.X), 9);
    }

    // A jump shot from 17 ft, let go on the line, with a defender doing what `foe` says (or nobody there).
    static LastShot Jumper(int seed, Func<Scene, Game, int, PlayerInput>? foe)
    {
        var s = new Scene();
        Game g = foe is null ? s.New(seed, true, (0, 25, 22.25), (1, 25, 60)) : s.New(seed, true, (0, 25, 22.25), (1, 25, 19.75));
        Player me = g.Players[0];
        var inputs = new PlayerInput[2];
        for (int t = 0; g.LastShot is null; t++)
        {
            inputs[0] = s.In(Scene.Rim0, shoot: t >= 20 && t < 20 + 62);
            inputs[1] = foe?.Invoke(s, g, t) ?? s.In(s.At(g.Players[1]));
            g.Step(inputs);
            Assert.True(t < 200);
        }
        return g.LastShot!;
    }

    [Fact]
    public void AHandInTheShootersFaceLowersTheMakeRateAndAJumpCanBlock()
    {
        int n = 150, open = 0, hand = 0, jump = 0, blocks = 0;
        double c = 0;
        for (int seed = 1; seed <= n; seed++)
        {
            if (Jumper(seed, null).Made) open++;
            LastShot h = Jumper(seed, (s, g, t) => s.In(s.At(g.Players[1])));            // the cursor on the body: a hand up
            if (h.Made) hand++;
            c += h.Contest.C;
            LastShot j = Jumper(seed, (s, g, t) => s.In(s.At(g.Players[1]), shoot: t >= 20 + 34));   // and up just before the ball goes
            if (j.Made) jump++;
            if (j.Big == "Blocked") blocks++;
        }
        Assert.True(open > 0.4 * n, $"wide open: {open} of {n}");
        Assert.True(hand < open - 0.1 * n, $"a hand up: {hand} of {n}, against {open} wide open (contest {c / n:F2})");
        Assert.True(jump < open - 0.1 * n, $"a hand up and a jump: {jump} of {n}, against {open} wide open");
        Assert.True(blocks > 0, "a defender 2.5 ft away who goes up just before the ball does never blocked one");
    }

    [Fact]
    public void AHandDownContestsLessThanAHandUp()
    {
        LastShot up = Jumper(1, (s, g, t) => s.In(s.At(g.Players[1])));
        LastShot down = Jumper(1, (s, g, t) => s.In(s.At(g.Players[1]) + new Vec2(0, -3)));   // pointing away from the shooter
        Assert.True(up.Contest.C > down.Contest.C + 0.1, $"{up.Contest.C} against {down.Contest.C}");
    }

    [Fact]
    public void AHandAtRestDoesNotStripTheBall()
    {
        // 2.5 ft from a triple threat with the stick at rest: the hand is up in their face, and the ball stays theirs
        var s = new Scene();
        Game g = s.New(1, true, (0, 25, 22.25), (1, 25, 19.75));
        Player me = g.Players[0], foe = g.Players[1];
        var inputs = new PlayerInput[2];
        for (int t = 0; t < 240; t++) { inputs[0] = s.In(Scene.Rim0); inputs[1] = s.In(s.At(foe)); g.Step(inputs); Assert.Same(me, g.Handler); }
        Assert.True(foe.Hand.Resting);
        Assert.Equal(1, foe.HandUp, 9);
    }

    [Fact]
    public void ABlockedShotIsALiveBallAndTheBlockerIsNamed()
    {
        for (int seed = 1; seed <= 300; seed++)
        {
            var s = new Scene();
            Game g = s.New(seed, true, (0, 25, 22.25), (1, 25, 19.75));
            Player me = g.Players[0], foe = g.Players[1];
            var inputs = new PlayerInput[2];
            for (int t = 0; t < 20 + 62 + 2; t++) { inputs[0] = s.In(Scene.Rim0, shoot: t >= 20 && t < 20 + 62); inputs[1] = s.In(s.At(foe), shoot: t >= 20 + 34); g.Step(inputs); }
            if (g.LastShot!.Big != "Blocked") continue;
            for (int t = 0; t < 60 && g.BallState == BallState.Shot; t++) { inputs[0] = s.In(Scene.Rim0); inputs[1] = s.In(s.At(foe)); g.Step(inputs); }
            Assert.Equal(BallState.Loose, g.BallState);
            Assert.Equal("Block", foe.LastMove);
            Assert.Contains(g.Texts, x => x.Text == "Block");
            Assert.Null(g.TeamWithBall);
            return;
        }
        Assert.Fail("no shot was blocked in 300");
    }
}
