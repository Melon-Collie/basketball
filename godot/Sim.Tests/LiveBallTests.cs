using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>The ball when nobody has it: off a miss it is anyone's, and whoever gets it is on offense. And the placeholder for a made basket.</summary>
public class LiveBallTests
{
    // A jump shot from 17 ft by player 0, with players 1 (a teammate, out on the wing) and 2 (an opponent, under the
    // basket) on the floor. Once the ball is loose, `chaser` goes and gets it, jumping for it when it is overhead.
    // Returns the game when somebody has the ball again, or null if the shot was not what was asked for.
    static (Scene, Game)? Shot(int seed, bool wantMake, int chaser)
    {
        var s = new Scene();
        Game g = chaser == 2 ? s.New(seed, true, (0, 25, 22.25), (0, 42, 20), (1, 25, 9)) : s.New(seed, true, (0, 25, 22.25), (0, 42, 20), (1, 5, 45));
        var inputs = new PlayerInput[3];
        bool wasLoose = false;
        for (int t = 0; t < 1500; t++)
        {
            for (int i = 0; i < 3; i++) inputs[i] = s.In(s.At(g.Players[i]));
            inputs[0] = s.In(Scene.Rim0, shoot: t >= 20 && t < 20 + 62);
            if (g.BallState == BallState.Loose && s.Ball(g) is Vec3 b)
            {
                wasLoose = true;
                Player c = g.Players[chaser];
                Vec2 at = s.At(c), to = new(b.X, b.Y);
                inputs[chaser] = s.In(at, Scene.Dist(at, to) > 0.3 ? Scene.Toward(at, to) : Vec2.Zero, shoot: Scene.Dist(at, to) < 1.6 && b.Z > 8 && b.Z < 10.5);
            }
            g.Step(inputs);
            Assert.NotNull(g.BallPosition);
            if (g.LastShot is LastShot l)
            {
                if (l.Made != wantMake) return null;
                if (g.Handler is not null) { Assert.Equal(!wantMake, wasLoose); return (s, g); }
            }
        }
        Assert.Fail($"seed {seed}: nobody got the ball");
        return null;
    }

    static (Scene, Game) First(bool wantMake, int chaser)
    {
        for (int seed = 1; seed < 60; seed++) if (Shot(seed, wantMake, chaser) is { } r) return r;
        throw new InvalidOperationException("no such shot in 60 seeds");
    }

    [Fact]
    public void AMissIsLiveAndTheOtherTeamReboundingItIsOnOffenseTheOtherWay()
    {
        (Scene _, Game g) = First(false, chaser: 2);
        Player me = g.Players[0], foe = g.Players[2];
        Assert.Same(foe, g.Handler);
        Assert.Equal("Rebound", foe.LastMove);
        Assert.True(g.OnOffense(foe) && !g.OnOffense(me) && !g.OnOffense(g.Players[1]));
        Assert.Equal(1, g.Possession);
        Assert.Equal(1, g.TeamWithBall);
        Assert.NotSame(me.Basket, foe.Basket);                             // they attack the other basket
        Assert.Equal(BallState.Held, g.BallState);
        Assert.True(foe.Hold.Live && foe.Hold.State != HoldState.None);    // caught, with the dribble still there
        Assert.Equal(1, me.Stats.Fga);
        Assert.Equal(0, me.Stats.Fgm);
    }

    [Fact]
    public void AMissGoesToWhoeverGetsThereAndATeammatesIsAnOffensiveRebound()
    {
        (Scene _, Game g) = First(false, chaser: 1);
        Player mate = g.Players[1];
        Assert.Same(mate, g.Handler);
        Assert.Equal("Offensive rebound", mate.LastMove);
        Assert.Equal(0, g.Possession);
        Assert.True(!g.OnOffense(g.Players[2]));
    }

    [Fact]
    public void TheShooterCanGetTheirOwnMiss()
    {
        (Scene _, Game g) = First(false, chaser: 0);
        Assert.Same(g.Players[0], g.Handler);
        Assert.Equal("Offensive rebound", g.Players[0].LastMove);
    }

    [Fact]
    public void AfterAMakeThePlaceholderHandsTheBallToTheOtherTeamUnderThatBasket()
    {
        (Scene s, Game g) = First(true, chaser: 1);
        Player me = g.Players[0], foe = g.Players[2];
        Assert.Same(foe, g.Handler);
        Assert.Equal("Inbound", foe.LastMove);
        Assert.Equal(1, g.Possession);
        Assert.True(g.OnOffense(foe));
        Assert.Equal(HoldState.Pivot, foe.Hold.State);
        Assert.True(foe.Hold.Live);
        Vec2 at = s.At(foe);
        Assert.True(Scene.Dist(at, Scene.Rim0) < 6 && at.Y > 0.6 && at.Y < 5, $"handed the ball at {at}");
        Assert.True(me.Stats.Pts >= 2);
    }

    [Fact]
    public void WithOnePlayerItIsStillTheShotLabAndTheBallComesBack()
    {
        var g = new Game(new GameOptions { Seed = 4, Players = new[] { new PlayerSetup(0, new Vec2(25, 22.25)) { TripleThreat = true } } });
        Assert.True(g.Settings.Lab);
        Player me = g.Players[0];
        var input = new PlayerInput[1];
        for (int t = 0; t < 500; t++)
        {
            input[0] = new PlayerInput { Cursor = me.Basket.Rim, Shoot = t >= 20 && t < 82 };
            g.Step(input);
            Assert.NotEqual(BallState.Loose, g.BallState);
            Assert.Same(me, g.Ball.Owner);
        }
        Assert.NotNull(g.LastShot);
        Assert.Same(me, g.Handler);
        Game many = new Scene().New(1, true, (0, 25, 25), (1, 25, 20));
        Assert.False(many.Settings.Lab);
    }

    [Fact]
    public void TheBallStartsWithWhoeverBallToSays()
    {
        var s = new Scene();
        Game g = s.New(1, true, 2, null, (0, 25, 25), (0, 35, 25), (1, 25, 60));
        Assert.Same(g.Players[2], g.Handler);
        Assert.Equal(1, g.Possession);
        Assert.True(g.OnOffense(g.Players[2]) && !g.OnOffense(g.Players[0]));
        Assert.Equal(HoldState.Pivot, g.Players[2].Hold.State);
    }
}
