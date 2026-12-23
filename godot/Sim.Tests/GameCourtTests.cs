using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>
/// The same game at either end of a full court. Everything a player does with the ball is worked out in the view of
/// the basket they attack, so a scenario played at the far basket, with its inputs turned round, has to be the half
/// court's game turned round; and at the near basket it is the half court's game, with more floor behind it.
/// </summary>
public class GameCourtTests
{
    public static IEnumerable<object[]> Scenarios() => GameTrace.All();

    static string Words(Game g) => string.Join(" ; ", GameTrace.Discrete(g).Select(GameTrace.Word));

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void TheFarBasketIsTheHalfCourtTurnedRound(string file, int index, string name)
    {
        GameTrace.Scenario sc = GameTrace.Read(file, index);
        Court full = Court.Full();
        Game half = sc.NewGame(Court.Half()), far = sc.NewGame(full, basket: 1);
        Basket there = full.Baskets[1];
        Player a = half.Players[0], b = far.Players[0];
        Assert.Same(there, b.Basket);
        Assert.True(there.Far);

        void Near(int tick, string what, double want, double got) =>
            Assert.True(GameTrace.Same(want, got), $"{name}, tick {tick}, {what}: half court turned round {want:R}, far basket {got:R}");
        void Spot(int tick, string what, Vec2 onHalf, Vec2 onFull)
        {
            Vec2 want = there.ToCourt(onHalf);
            Near(tick, what + " x", want.X, onFull.X); Near(tick, what + " y", want.Y, onFull.Y);
        }

        // Turning a spot round and back (50 - (50 - x)) can move it by a last bit. That is nothing, except where a rule
        // asks which side of a line the cursor is on and the script put it exactly on the line (straight ahead of the
        // handler, say). So every cursor is moved a little off any such line, the same in both games.
        var nudge = new Vec2(0.0137, 0.0071);
        // The far basket's own view has the whole court behind it, where the half court stops at its line: a scenario
        // that gets there is two different games from then on, and is compared up to then.
        bool parted = false;
        int compared = 0;
        sc.Play(tick =>
        {
            if (parted || Math.Max(a.Local.Y, b.Local.Y) > 46.3) { parted = true; return; }
            compared++;
            // everything that is not a measurement is the same, the random stream included
            string wa = Words(half), wb = Words(far);
            Assert.True(wa == wb, $"{name}, tick {tick}: half court [{wa}], far basket [{wb}]");
            Spot(tick, "position", a.Position, b.Position);
            Vec2 v = there.DirToCourt(a.Velocity);
            Near(tick, "velocity x", v.X, b.Velocity.X); Near(tick, "velocity y", v.Y, b.Velocity.Y);
            Near(tick, "feet off the floor", a.FeetOffFloor, b.FeetOffFloor);
            Assert.Equal(half.BallPosition is null, far.BallPosition is null);
            if (half.BallPosition is Vec3 ba && far.BallPosition is Vec3 bb) { Spot(tick, "ball", new Vec2(ba.X, ba.Y), new Vec2(bb.X, bb.Y)); Near(tick, "ball z", ba.Z, bb.Z); }
            var (la, ra) = half.Hands(a);
            var (lb, rb) = far.Hands(b);
            Spot(tick, "left hand", new Vec2(la.X, la.Y), new Vec2(lb.X, lb.Y)); Near(tick, "left hand z", la.Z, lb.Z);
            Spot(tick, "right hand", new Vec2(ra.X, ra.Y), new Vec2(rb.X, rb.Y)); Near(tick, "right hand z", ra.Z, rb.Z);
            double turn = far.Facing(b) - half.Facing(a) - Math.PI;
            Near(tick, "facing", 0, Math.Atan2(Math.Sin(turn), Math.Cos(turn)));
            MeterReading? ma = half.Meter(a), mb = far.Meter(b);
            Assert.Equal(ma is null, mb is null);
            if (ma is MeterReading x && mb is MeterReading y)
            {
                Assert.Equal(x.Up, y.Up); Assert.Equal(x.Quick, y.Quick);
                Near(tick, "meter line", x.Line, y.Line); Near(tick, "meter near", x.Near, y.Near); Near(tick, "meter time", x.T, y.T);
                Near(tick, "meter error", x.Error, y.Error); Near(tick, "meter fade", x.Fade, y.Fade);
            }
            if (half.LastShot is LastShot sa && far.LastShot is LastShot sb)
            {
                Assert.Equal(sa.Out, sb.Out); Assert.Equal(sa.Name, sb.Name); Assert.Equal(sa.Three, sb.Three);
                Near(tick, "shot error", sa.E, sb.E); Near(tick, "shot distance", sa.Dist, sb.Dist);
                Spot(tick, "shot from", new Vec2(sa.Ball.X, sa.Ball.Y), new Vec2(sb.Ball.X, sb.Ball.Y));
            }
            var ta = half.Texts.ToList(); var tb = far.Texts.ToList();
            for (int i = 0; i < ta.Count; i++) if (ta[i].At is Vec2 at) Spot(tick, "text", at, tb[i].At!.Value);
        }, nudge, half, far);
        Assert.Equal(sc.Ticks, far.Tick);
        Assert.True(compared > 100, $"{name}: only {compared} ticks before the half-court line");
    }

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void TheNearBasketIsTheHalfCourtWithMoreFloor(string file, int index, string name)
    {
        GameTrace.Scenario sc = GameTrace.Read(file, index);
        Game half = sc.NewGame(Court.Half()), near = sc.NewGame(Court.Full(), basket: 0);
        Player a = half.Players[0], b = near.Players[0];
        Assert.False(b.Basket.Far);
        // The half court ends at its far line and the full court does not: once a scenario gets there the two are
        // different games, so they are compared up to then. Short of it they are the same to the last bit.
        bool parted = false;
        int compared = 0;
        sc.Play(tick =>
        {
            if (parted || Math.Max(a.Position.Y, b.Position.Y) > 46.3) { parted = true; return; }
            compared++;
            string wa = Words(half), wb = Words(near);
            Assert.True(wa == wb, $"{name}, tick {tick}: half court [{wa}], full court [{wb}]");
            Assert.True(a.Position == b.Position && a.Velocity == b.Velocity, $"{name}, tick {tick}: half court {a.Position}, full court {b.Position}");
            Assert.Equal(half.BallPosition, near.BallPosition);
            Assert.Equal(half.Hands(a), near.Hands(b));
            Assert.Equal(half.Facing(a), near.Facing(b));
        }, half, near);
        Assert.True(compared > 100, $"{name}: only {compared} ticks before the half-court line");
    }

    [Fact]
    public void TheFullCourtHasFloorPastTheHalfCourtLine()
    {
        var one = new[] { new PlayerSetup(0, new Vec2(25, 40)) };
        Game half = new(new GameOptions { Court = Court.Half(), Players = one }), full = new(new GameOptions { Court = Court.Full(), Players = one });
        var input = new[] { new PlayerInput { Move = new Vec2(0, 1), Cursor = new Vec2(25, 60) } };
        for (int i = 0; i < 1200; i++) { half.Step(input); full.Step(input); }
        Assert.Equal(46.4, half.Players[0].Position.Y);
        Assert.Equal(93.4, full.Players[0].Position.Y, 12);
    }
}
