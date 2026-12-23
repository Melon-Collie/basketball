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

    // A shooter at the top of the key, a teammate on the wing, and an opponent standing in the shooter's face. It is
    // the shot lab (the ball comes back to the shooter), with more than one player in it.
    static Game Three(Court court, int[]? attacks)
    {
        Basket b = court.Baskets[0];
        return new Game(new GameOptions
        {
            Seed = 5, Court = court, Attacks = attacks, Lab = true,
            Players = new[] { new PlayerSetup(0, b.ToCourt(new Vec2(25, 22))), new PlayerSetup(0, b.ToCourt(new Vec2(41, 23))), new PlayerSetup(1, b.ToCourt(new Vec2(25, 19.5)), BodyFrames.Big.Frame) },
        });
    }

    // Dribble a little, post up, take a jump shot, and wait for it to come down. The opponent stands where they are,
    // with a hand up at the ball (the cursor on their own body) or down (the cursor pointed away from it).
    static LastShot Play(Game g, bool handUp)
    {
        Player me = g.Players[0], mate = g.Players[1], foe = g.Players[2];
        Vec2 mateWas = mate.Position, foeWas = foe.Position;
        var inputs = new PlayerInput[3];
        int tick = 0;
        void Run(int n, Vec2 move, bool shoot = false, bool body = false)
        {
            for (int i = 0; i < n; i++)
            {
                inputs[0] = new PlayerInput { Move = move, Cursor = me.Basket.Rim, Shoot = shoot, Body = body };
                inputs[1] = new PlayerInput { Cursor = mate.Position, Gather = i % 5 == 0 };   // the gather button is not theirs to gather with, without the ball
                inputs[2] = new PlayerInput { Cursor = handUp ? foe.Position : foe.Position + (foe.Position - me.Position) };
                g.Step(inputs);
                AllFinite(g, ++tick);
                Assert.Equal(mateWas, mate.Position);                      // nobody moves who was not asked to
                Assert.Equal(foeWas, foe.Position);
                Assert.Equal(HoldState.None, mate.Hold.State);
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
    public void ThreePlayersAndAHandInTheShootersFace()
    {
        LastShot down = Play(Three(Court.Half(), null), handUp: false), up = Play(Three(Court.Half(), null), handUp: true);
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
        LastShot half = Play(Three(Court.Half(), null), handUp: true), full = Play(Three(Court.Full(), new[] { 0, 1 }), handUp: true);
        Assert.True(Math.Abs(half.Contest.C - full.Contest.C) < 1e-9, $"{half.Contest} against {full.Contest}");
        Assert.True(Math.Abs(half.Contest.D - full.Contest.D) < 1e-9);
        Assert.Equal(half.Out, full.Out);
    }

    [Fact]
    public void AGameNeedsOneInputForEachPlayer()
    {
        Game g = Three(Court.Half(), null);
        Assert.Throws<ArgumentException>(() => g.Step(new PlayerInput[1]));
    }

    [Fact]
    public void TheSameSeedAndInputsGiveTheSameGame()
    {
        LastShot a = Play(Three(Court.Half(), null), handUp: true), b = Play(Three(Court.Half(), null), handUp: true);
        Assert.Equal(a.Out, b.Out); Assert.Equal(a.E, b.E); Assert.Equal(a.Ball, b.Ball);
    }
}
