using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>
/// What the shot model is meant to do, as sim/tests.js and sim/tests-launch.js check it: the same launches, the
/// same expectations.
/// </summary>
public class ShotBehaviourTests
{
    private static readonly Vec3 Rim = Physics.Rim.Center;
    private static double Deg(double d) => d * Math.PI / 180;

    // a shooter `dist` ft from the rim center, `angle` degrees off straight-on (positive = to the right of the lane)
    private static Vec3 Spot(double dist, double angle = 0, double height = 9.0) =>
        new(Rim.X + JsMath.Sin(Deg(angle)) * dist, Rim.Y + JsMath.Cos(Deg(angle)) * dist, height);

    private static Launch Aimed(Vec3 from, Vec3 target, double elev = 48, double speedScale = 1, double azim = 0)
    {
        double v = Physics.IdealSpeed(from, target, Deg(elev))!.Value;
        return new Launch(from, Physics.LaunchVelocity(from, target, v * speedScale, Deg(elev), Deg(azim)));
    }

    private static ShotResult Shot(Vec3 from, Vec3 target, double elev = 48, double speedScale = 1, double azim = 0) =>
        Physics.SimulateShot(Aimed(from, target, elev, speedScale, azim), new ShotOptions { Quick = true });

    private static double Along(Contact first, Vec3 from) =>
        ((first.X - Rim.X) * (Rim.X - from.X) + (first.Y - Rim.Y) * (Rim.Y - from.Y)) / JsMath.Hypot(Rim.X - from.X, Rim.Y - from.Y) / Physics.Rim.R;

    private static Hand Fixed(double x, double y, double z, double r, Vec3? from = null) => new(_ => new HandPoint(x, y, z, from), r);

    [Theory]
    [InlineData(15)]
    [InlineData(24)]
    public void APerfectLaunchAtTheRimCenterIsAMakeWithNoContacts(double dist)
    {
        ShotResult r = Shot(Spot(dist), Rim);
        Assert.True(r.Made);
        Assert.Equal("Swish", r.Label);
    }

    [Fact]
    public void TooSlowHitsTheFrontRimTooFastTheBackIronAndFarTooSlowIsAnAirball()
    {
        Vec3 from = Spot(24);
        foreach (double s in new[] { 0.98, 0.99 })
        {
            Contact? first = Shot(from, Rim, speedScale: s).Contacts.FirstOrDefault(k => k.Type != ContactType.Floor);
            Assert.True(first is not null && first.Type == ContactType.Rim && Along(first, from) < -0.3, $"{s}: first contact not the front rim");
        }
        foreach (double s in new[] { 1.015, 1.02 })
        {
            Contact? first = Shot(from, Rim, speedScale: s).Contacts.FirstOrDefault(k => k.Type != ContactType.Floor);
            Assert.True(first is not null && (first.Type == ContactType.Board || Along(first, from) > 0.3), $"{s}: first contact not the back of the rim");
        }
        Assert.Equal("Airball", Shot(from, Rim, speedScale: 0.95).Label);
    }

    [Fact]
    public void TheBackboardHasABack()
    {
        // from under the baseline side of the board, at the rim: the board is in the way
        var from = new Vec3(Rim.X, Physics.Board.Y - 2.5, 9.0);
        ShotResult r = Shot(from, Rim, elev: 60);
        Assert.False(r.Made);
        Assert.True(r.Contacts[0].Type == ContactType.Board && r.Contacts[0].Back);
        Assert.Equal("Off the back of the backboard", r.Label);
        Assert.All(r.Path, q => Assert.True(q.Y < Physics.Board.Y - Physics.Board.Thick - Physics.BallR + 0.02 || q.Z < Physics.Board.Z0 || q.Z > Physics.Board.Z1
                                            || q.X < Physics.Board.X0 || q.X > Physics.Board.X1, "the ball got through the glass"));
        // faster and flatter, to be sure it cannot tunnel through
        ShotResult hard = Physics.SimulateShot(new Launch(from, new Vec3(0, 38, 9)), new ShotOptions { Quick = true });
        Assert.True(hard.Contacts[0].Back && hard.Path[^1].Y < Physics.Board.Y);
        // from the corner on the baseline the board is not in the way, and the front face is as it was
        Assert.True(Shot(new Vec3(Rim.X + 20, 1.5, 9.0), Rim).Made);
        ShotResult bank = Shot(Spot(8, 45), new Vec3(Rim.X + 1.2, Physics.Board.Y + Physics.BallR, 11.2));
        Assert.True(bank.Contacts[0].Type == ContactType.Board && !bank.Contacts[0].Back);
    }

    [Fact]
    public void SmallSidewaysErrorsProduceSomeRimContactsThatFallOut()
    {
        Vec3 from = Spot(20);
        Func<double> r = NoiseModel.Rng(11);
        int inAndOut = 0;
        for (int i = 0; i < 400; i++)
        {
            double scale = 1 + 0.01 * NoiseModel.Gauss(r), azim = 1.2 * NoiseModel.Gauss(r);
            if (Shot(from, Rim, speedScale: scale, azim: azim).Label == "In and out") inAndOut++;
        }
        Assert.True(inAndOut > 0, "no in-and-outs in 400 shots");
    }

    [Fact]
    public void TheSameLaunchProducesTheIdenticalPath()
    {
        ShotResult a = Shot(Spot(22, 20), Rim, speedScale: 1.01, azim: 0.7), b = Shot(Spot(22, 20), Rim, speedScale: 1.01, azim: 0.7);
        Assert.Equal(a.Path, b.Path);
        Assert.Equal(a.Label, b.Label);
    }

    [Fact]
    public void NoBounceEverGainsSpeed()
    {
        Func<double> r = NoiseModel.Rng(3);
        for (int i = 0; i < 300; i++)
        {
            Vec3 from = Spot(8 + 18 * r(), -60 + 120 * r());
            double scale = 1 + 0.04 * NoiseModel.Gauss(r), azim = 2 * NoiseModel.Gauss(r), elev = 40 + 20 * r();
            foreach (Contact k in Shot(from, Rim, elev, scale, azim).Contacts)
                Assert.True(k.After <= k.Before + 1e-6, $"{k.Type} contact gained speed: {k.Before} to {k.After}");
        }
    }

    [Fact]
    public void NothingComesToRestOnTheRim()
    {
        var full = new ShotOptions { TMax = 8, FloorBounces = 3 };
        // when the ball was last up at the rim's height, and where it finished
        (double Last, PathPoint End) SetDown(Vec3 pos)
        {
            ShotResult res = Physics.SimulateShot(new Launch(pos, Vec3.Zero), full);
            var high = res.Path.Where(q => q.Z > Physics.Rim.Z - 0.2).ToList();
            return (high.Count > 0 ? high[^1].T : 0, res.Path[^1]);
        }
        // lowered onto the top of the ring, a hair to one side of dead center
        foreach (double off in new[] { -0.01, 0.01 })
        {
            var r = SetDown(new Vec3(Physics.Rim.X + Physics.Rim.R + off, Physics.Rim.Y, Physics.Rim.Z + Physics.BallR + 0.05));
            Assert.True(r.Last < 2 && r.End.Z < 2, $"set down on the ring's top it was still up there at {r.Last} s");
        }
        // dropped into the gap behind the rim, touching the glass, just off the middle
        var w = SetDown(new Vec3(Physics.Rim.X + 0.03, Physics.Board.Y + Physics.BallR + 0.01, Physics.Rim.Z + 0.6));
        Assert.True(w.Last < 4 && w.End.Z < 2, $"wedged behind the rim it was still up there at {w.Last} s");
    }

    // a 15 ft shot, and where the ball is 0.12 s after release
    private static (Launch L, double T, Vec3 At) FifteenFooter()
    {
        Launch L = Aimed(Spot(15), Rim);
        const double t = 0.12;
        return (L, t, new Vec3(L.Pos.X + L.Vel.X * t, L.Pos.Y + L.Vel.Y * t, L.Pos.Z + L.Vel.Z * t - 0.5 * Physics.G * t * t));
    }

    [Fact]
    public void AHandInTheBallsPathOnTheWayUpBlocksIt()
    {
        var (L, _, p) = FifteenFooter();
        ShotResult res = Physics.SimulateShot(L, new ShotOptions { Hands = new[] { Fixed(p.X, p.Y, p.Z, 0.35) } });
        Assert.True(res.Label == "Blocked" && !res.Made);
        // a hand that stays low misses the ball
        var low = Fixed(p.X, p.Y, 8.0, 0.35);
        Assert.True(Physics.SimulateShot(L, new ShotOptions { Hands = new[] { low } }).Made);
    }

    [Fact]
    public void AnArmIsSolidFromShoulderToHand()
    {
        var (L, t, p) = FifteenFooter();
        // the hand is well above where the ball passes
        ShotResult handOnly = Physics.SimulateShot(L, new ShotOptions { Hands = new[] { Fixed(p.X, p.Y, p.Z + 1.2, 0.3) } });
        ShotResult withArm = Physics.SimulateShot(L, new ShotOptions { Hands = new[] { Fixed(p.X, p.Y, p.Z + 1.2, 0.3, new Vec3(p.X, p.Y - 0.3, p.Z - 1.4)) } });
        Assert.True(handOnly.Made && !handOnly.Tipped);
        Assert.True(withArm.Blocked && !withArm.Made && withArm.TouchBy == 0 && Math.Abs(withArm.TouchT!.Value - t) < 0.05);
    }

    [Fact]
    public void ALightTouchIsATip()
    {
        var (L, _, p) = FifteenFooter();
        // a hand to the side of the ball's path, overlapping it by `into` ft
        ShotResult Beside(double into) => Physics.SimulateShot(L, new ShotOptions { Hands = new[] { Fixed(p.X + Physics.BallR + 0.3 - into, p.Y, p.Z, 0.3) } });
        ShotResult graze = Beside(0.06), square = Beside(0.5), miss = Beside(-0.05);
        Contact Pace(ShotResult r) => r.Contacts.First(k => k.Type == ContactType.Hand);
        Assert.True(!miss.Tipped && !miss.Blocked && miss.Made);
        Assert.True(graze.Tipped && !graze.Blocked && Pace(graze).After > 0.8 * Pace(graze).Before);
        Assert.True(square.Blocked && !square.Made && Pace(square).After < 0.8 * Pace(square).Before);
        Assert.Equal(graze.Path, Beside(0.06).Path);
    }

    [Fact]
    public void TouchingTheBallOnItsWayDownOverTheRimIsGoaltending()
    {
        ShotResult res = Physics.SimulateShot(Aimed(Spot(15), Rim, speedScale: 0.99), new ShotOptions { Hands = new[] { Fixed(Rim.X, Rim.Y + 0.9, 10.9, 0.35) } });
        Assert.True(res.Label == "Goaltending" && res.Made && res.Goaltend);
    }

    // ---------- the launch model: continuity with the old one ----------

    private static bool Near(double got, double want, double tolFrac, double tolAbs = 0.3) => Math.Abs(got - want) <= Math.Max(Math.Abs(want) * tolFrac, tolAbs);

    private static (double Lat, double Dep) Offsets(double dist, LaunchInput inp)
    {
        var player = new Vec2(Rim.X, Rim.Y + dist);
        RimPlaneOffset b = LaunchModel.RimPlaneOffset(LaunchModel.BuildLaunch(new LaunchInput { Player = player })!, player)!.Value;
        RimPlaneOffset o = LaunchModel.RimPlaneOffset(LaunchModel.BuildLaunch(inp with { Player = player })!, player)!.Value;
        return (o.Lat - b.Lat, o.Dep - b.Dep);
    }

    private static (double Lat, double Dep) Old(double dist, LaunchInput inp)
    {
        LaunchSettings s = LaunchSettings.Default;
        return (dist * 12 * Math.Tan(inp.AimTheta) + s.OldDriftLat * inp.Body.X, s.OldKt * inp.TimingMs + s.OldDriftDep * -inp.Body.Y);
    }

    public static TheoryData<string, LaunchInput> Inputs => new()
    {
        { "aim 1° right", new LaunchInput { AimTheta = Math.PI / 180 } },
        { "aim 2° left", new LaunchInput { AimTheta = -2 * Math.PI / 180 } },
        { "30 ms late", new LaunchInput { TimingMs = 30 } },
        { "50 ms early", new LaunchInput { TimingMs = -50 } },
        { "drifting right at 4 ft/s", new LaunchInput { Body = new Vec2(4, 0) } },
        { "moving toward the rim at 3 ft/s", new LaunchInput { Body = new Vec2(0, -3) } },
        { "fading away at 3 ft/s", new LaunchInput { Body = new Vec2(0, 3) } },
        { "combined", new LaunchInput { AimTheta = Math.PI / 180, TimingMs = 20, Body = new Vec2(-3, 0) } },
    };

    [Theory]
    [MemberData(nameof(Inputs))]
    public void At24FtEveryInputLandsWithinTenPercentOfTheOldModel(string name, LaunchInput inp)
    {
        var p = Offsets(24, inp);
        var o = Old(24, inp);
        Assert.True(Near(p.Lat, o.Lat, 0.1) && Near(p.Dep, o.Dep, 0.1), $"{name}: physics {p.Lat:F1}/{p.Dep:F1} in vs the old model {o.Lat:F1}/{o.Dep:F1} in");
    }

    [Theory]
    [InlineData(15)]
    [InlineData(10)]
    public void CloserInAimStillMatches(double dist)
    {
        var inp = new LaunchInput { AimTheta = Math.PI / 180 };
        Assert.True(Near(Offsets(dist, inp).Lat, Old(dist, inp).Lat, 0.1));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(15)]
    [InlineData(24)]
    public void PerfectInputsStillSwishThroughTheFullSimulation(double dist)
    {
        BuiltLaunch L = LaunchModel.BuildLaunch(new LaunchInput { Player = new Vec2(Rim.X, Rim.Y + dist) })!;
        Assert.True(Physics.SimulateShot(L, new ShotOptions { Quick = true }).Made);
    }

    [Fact]
    public void ABallCanLeaveFromWhereverTheHandIsAndAShotCanBePartOneKindAndPartAnother()
    {
        var player = new Vec2(Rim.X, Rim.Y + 3);
        var pos = new Vec3(Rim.X + 1.6, Rim.Y + 2.4, 9.1);
        BuiltLaunch placed = LaunchModel.BuildLaunch(new LaunchInput { Kind = ShotKind.Layup, Player = player, Pos = pos })!;
        Assert.Equal(pos, placed.Pos);
        Assert.True(Physics.SimulateShot(placed, new ShotOptions { Quick = true }).Made, "a perfect layup from out to the side should go in");
        // all of one kind is that kind; half and half is in between
        var p15 = new Vec2(Rim.X, Rim.Y + 6);
        double Speed(LaunchInput inp) => Physics.Len(LaunchModel.BuildLaunch(inp with { Player = p15 })!.Vel);
        double j = Speed(new LaunchInput { Form = new ShotForm(1, 0, 0) }), f = Speed(new LaunchInput { Form = new ShotForm(0, 0, 1) });
        double mix = Speed(new LaunchInput { Form = new ShotForm(0.5, 0, 0.5) });
        Assert.Equal(Speed(new LaunchInput { Kind = ShotKind.Jumper }), j);
        Assert.Equal(Speed(new LaunchInput { Kind = ShotKind.Layup }), f);
        Assert.True(mix > Math.Min(j, f) && mix < Math.Max(j, f));
        // scatter mixes the same way, by variance, and a bump adds to any of it
        var sc = new ShotScatter { Dist = 6, Q = 1, Move = 4, Contest = 0, Extra = 1 };
        double a = NoiseModel.ScatterIn(sc with { Kind = ShotKind.Jumper }).Lat, b = NoiseModel.ScatterIn(sc with { Kind = ShotKind.Layup }).Lat;
        double m = NoiseModel.ScatterIn(sc with { Form = new ShotForm(0.5, 0, 0.5) }).Lat;
        Assert.True(Math.Abs(m - Math.Sqrt((a * a + b * b) / 2)) < 1e-9);
        Assert.True(NoiseModel.ScatterIn(sc with { Kind = ShotKind.Layup, Bump = 2 }).Lat > b);
    }
}
