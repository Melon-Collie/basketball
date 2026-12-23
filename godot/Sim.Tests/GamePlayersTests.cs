using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>Nothing in the game assumes how many players there are, or which of them has the ball.</summary>
public class GamePlayersTests
{
    static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);
    static void AllFinite(Game g, int tick)
    {
        foreach (Player p in g.Players)
        {
            var (l, r) = g.Hands(p);
            double[] all = { p.Position.X, p.Position.Y, p.Velocity.X, p.Velocity.Y, p.FeetOffFloor, g.Facing(p), l.X, l.Y, l.Z, r.X, r.Y, r.Z };
            Assert.True(all.All(Finite), $"tick {tick}, player {p.Id}: {string.Join(", ", all)}");
        }
        if (g.BallPosition is Vec3 b) Assert.True(Finite(b.X) && Finite(b.Y) && Finite(b.Z), $"tick {tick}: the ball at {b}");
    }

    // A shooter at the top of the key, a teammate on the wing, and an opponent standing in the shooter's face.
    static Game Three(Court court, int[]? attacks, double handUp)
    {
        Basket b = court.Baskets[0];
        var g = new Game(new GameOptions
        {
            Seed = 5, Court = court, Attacks = attacks,
            Players = new[] { new PlayerSetup(0, b.ToCourt(new Vec2(25, 22))), new PlayerSetup(0, b.ToCourt(new Vec2(41, 23))), new PlayerSetup(1, b.ToCourt(new Vec2(25, 19.5)), BodyFrames.Big.Frame) },
        });
        g.Players[2].HandUp = handUp;
        return g;
    }

    // Dribble a little, post up, take a jump shot, and wait for it to come down.
    static LastShot Play(Game g)
    {
        Player me = g.Players[0];
        Vec2[] others = { g.Players[1].Position, g.Players[2].Position };
        var inputs = new PlayerInput[3];
        int tick = 0;
        void Run(int n, Vec2 move, bool shoot = false, bool body = false)
        {
            for (int i = 0; i < n; i++)
            {
                inputs[0] = new PlayerInput { Move = move, Cursor = me.Basket.Rim, Shoot = shoot, Body = body };
                inputs[1] = new PlayerInput { Move = new Vec2(1, 0), Shoot = i % 7 == 0, Gather = i % 5 == 0 };   // asked for, and not theirs to do without the ball
                g.Step(inputs);
                AllFinite(g, ++tick);
                Assert.Equal(others[0], g.Players[1].Position);
                Assert.Equal(others[1], g.Players[2].Position);
            }
        }
        Vec2 start = me.Position;
        Run(30, me.Basket.DirToCourt(new Vec2(1, 0)));
        Assert.NotEqual(start, me.Position);
        Run(40, Vec2.Zero, body: true);
        Run(30, Vec2.Zero);
        Assert.Same(me, g.Handler);
        Run(62, Vec2.Zero, shoot: true);
        Assert.NotNull(g.Meter(me));
        Assert.Null(g.Meter(g.Players[1]));
        Run(1, Vec2.Zero);
        Assert.Null(g.Handler);                                            // the ball is in the air
        LastShot last = g.LastShot!;
        Assert.Same(me, last.Shooter);
        Run(400, Vec2.Zero);
        Assert.Same(me, g.Handler);                                        // and back
        Assert.Equal(1, me.Stats.Fga);
        Assert.Equal(0, g.Players[1].Stats.Fga + g.Players[2].Stats.Fga);
        return last;
    }

    [Fact]
    public void ThreePlayersAndOnlyTheHandlerMoves()
    {
        LastShot down = Play(Three(Court.Half(), null, handUp: 0)), up = Play(Three(Court.Half(), null, handUp: 1));
        Assert.Equal(ShotType.Jumper, down.Kind);
        Assert.True(down.Contest.C > 0, $"an opponent in the shooter's face contests: {down.Contest}");
        Assert.True(up.Contest.C > down.Contest.C, $"a hand up contests more: {up.Contest.C} against {down.Contest.C}");
        Assert.True(up.Contest.D < 4);
    }

    [Fact]
    public void AnOpponentAttackingTheOtherBasketIsSeenWhereTheyStand()
    {
        // On a full court the two teams attack opposite baskets, so each keeps its own view of the floor. The shot is
        // contested just the same as when both attack the one basket of a half court.
        LastShot half = Play(Three(Court.Half(), null, handUp: 1)), full = Play(Three(Court.Full(), new[] { 0, 1 }, handUp: 1));
        Assert.True(Math.Abs(half.Contest.C - full.Contest.C) < 1e-9, $"{half.Contest} against {full.Contest}");
        Assert.True(Math.Abs(half.Contest.D - full.Contest.D) < 1e-9);
        Assert.Equal(half.Out, full.Out);
    }

    [Fact]
    public void AGameNeedsOneInputForEachPlayer()
    {
        Game g = Three(Court.Half(), null, 0);
        Assert.Throws<ArgumentException>(() => g.Step(new PlayerInput[1]));
    }

    [Fact]
    public void TheSameSeedAndInputsGiveTheSameGame()
    {
        LastShot a = Play(Three(Court.Half(), null, 1)), b = Play(Three(Court.Half(), null, 1));
        Assert.Equal(a.Out, b.Out); Assert.Equal(a.E, b.E); Assert.Equal(a.Ball, b.Ball);
    }
}
