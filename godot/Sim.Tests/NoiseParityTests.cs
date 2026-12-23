using System.Text.Json;
using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>Scatter, launch noise and make rates come out as the JavaScript's, given the same random draws.</summary>
public class NoiseParityTests
{
    [Fact]
    public void ScatterMatches()
    {
        foreach (JsonElement c in ShotTrace.Cases("noise.json", "scatterIn"))
        {
            RimScatter s = NoiseModel.ScatterIn(ShotTrace.Scatter(c.GetProperty("sc")), ShotTrace.Settings(c));
            ShotTrace.Close(c.GetProperty("out")[0], s.Lat, "scatter lat " + c.GetProperty("sc"));
            ShotTrace.Close(c.GetProperty("out")[1], s.Dep, "scatter dep " + c.GetProperty("sc"));
        }
    }

    [Fact]
    public void SampledNoiseMatches()
    {
        int nothing = 0;
        foreach (JsonElement c in ShotTrace.Cases("noise.json", "sampleNoise"))
        {
            JsonElement z = c.GetProperty("z"), o = c.GetProperty("out");
            LaunchNoise n = NoiseModel.SampleNoise(ShotTrace.LaunchInput(c.GetProperty("inp")), ShotTrace.Scatter(c.GetProperty("sc")), z[0].GetDouble(), z[1].GetDouble(), ShotTrace.Settings(c));
            string what = c.GetProperty("inp").GetRawText();
            ShotTrace.Close(o[0], n.Dv, what + ": dv"); ShotTrace.Close(o[1], n.De, what + ": de"); ShotTrace.Close(o[2], n.Da, what + ": da");
            if (n == new LaunchNoise(0, 0, 0)) nothing++;
        }
        Assert.True(nothing > 0, "the traces should hold a launch with no path, which gets no noise");
    }

    [Fact]
    public void TheSeededGeneratorMatches()
    {
        foreach (JsonElement c in ShotTrace.Cases("noise.json", "rng"))
        {
            int seed = c.GetProperty("seed").GetInt32();
            Func<double> u = NoiseModel.Rng(seed), g = NoiseModel.Rng(seed);
            // uniform draws are whole numbers over 2^32, so they are the same or they are wrong
            foreach (JsonElement want in c.GetProperty("u").EnumerateArray()) Assert.Equal(want.GetDouble(), u());
            foreach (JsonElement want in c.GetProperty("z").EnumerateArray()) ShotTrace.Close(want, NoiseModel.Gauss(g), $"gauss, seed {seed}");
        }
    }

    private static ShotSituation Situation(JsonElement s) => new()
    {
        Player = s.Given("player") ? s.GetProperty("player").Vec2Of() : null,
        Dist = s.Dbl("dist"),
        Kind = ShotTrace.Kind(s.Given("kind") ? s.GetProperty("kind").GetString() : null),
        Form = ShotTrace.Form(s),
        Pos = s.Vec3OrNull("pos"),
        RelZ = s.DblOrNull("relZ"),
        Contest = s.Dbl("contest"),
        TimingMs = s.Dbl("timingMs"),
        Q = s.Dbl("q", 1),
        Move = s.Dbl("move"),
        Clean = s.Dbl("clean"),
        FadeIn = s.Dbl("fadeIn"),
        Extra = s.Dbl("extra"),
        Bump = s.Dbl("bump"),
        Turn = s.Dbl("turn"),
        Hands = ShotTrace.Hands(s),
    };

    [Fact]
    public void MakeRatesFromASeedMatch()
    {
        foreach (JsonElement c in ShotTrace.Cases("rates.json", "makeRate"))
        {
            ShotSituation situ = Situation(c.GetProperty("situ"));
            int n = c.GetProperty("n").GetInt32(), seed = c.GetProperty("seed").GetInt32();
            MakeRateResult r = NoiseModel.MakeRate(situ, n, seed, ShotTrace.Settings(c));
            JsonElement o = c.GetProperty("out");
            string what = c.GetProperty("situ").GetRawText();
            // these are counts over n, so they match exactly or a shot went another way
            Assert.True(o.GetProperty("rate").GetDouble() == r.Rate, $"{what}: rate {o.GetProperty("rate")} became {r.Rate}");
            Assert.True(o.GetProperty("blocks").GetDouble() == r.Blocks, $"{what}: blocks {o.GetProperty("blocks")} became {r.Blocks}");
            Assert.True(o.GetProperty("nearOfMisses").GetDouble() == r.NearOfMisses, $"{what}: nearOfMisses {o.GetProperty("nearOfMisses")} became {r.NearOfMisses}");
            Assert.Equal(o.GetProperty("airballs").GetInt32(), r.Airballs);
            var labels = o.GetProperty("labels").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32());
            Assert.Equal(labels.OrderBy(p => p.Key), r.Labels.OrderBy(p => p.Key));

            // the same numbers handed in one at a time give the same answer as the seed
            var source = new Mulberry32(seed);
            Assert.Equal(r.Rate, NoiseModel.MakeRate(situ, n, source.Next, ShotTrace.Settings(c)).Rate);
        }
    }

    [Fact]
    public void RatesFromGivenDrawsMatch()
    {
        foreach (JsonElement c in ShotTrace.Cases("rates.json", "rates"))
        {
            var zs = c.GetProperty("zs").EnumerateArray().Select(z => (z[0].GetDouble(), z[1].GetDouble())).ToList();
            ShotRates r = NoiseModel.Rates(ShotTrace.LaunchInput(c.GetProperty("inp")), ShotTrace.Scatter(c.GetProperty("sc")), c.GetProperty("n").GetInt32(), zs,
                ShotTrace.Hands(c), ShotTrace.Settings(c));
            string what = c.GetProperty("inp").GetRawText();
            Assert.True(c.GetProperty("out")[0].GetDouble() == r.Make, $"{what}: make {c.GetProperty("out")[0]} became {r.Make}");
            Assert.True(c.GetProperty("out")[1].GetDouble() == r.Block, $"{what}: block {c.GetProperty("out")[1]} became {r.Block}");
        }
    }

    [Fact]
    public void TheDefaultSettingsAreTheCalibratedOnes()
    {
        NoiseSettings d = NoiseSettings.Default, plain = new();
        Assert.Equal(Calibration.Mult, d.Mult);
        Assert.Equal(Calibration.ContestIn, d.ContestIn);
        Assert.Equal(Calibration.ContestTailIn, d.ContestTailIn);
        Assert.Equal(new PerKind(1, 1, 1), plain.Mult);
        // a copy can be changed without changing what it was copied from
        NoiseSettings copy = d.Clone();
        copy.Bonus = 0.5;
        Assert.Equal(0.30, d.Bonus);
    }
}
