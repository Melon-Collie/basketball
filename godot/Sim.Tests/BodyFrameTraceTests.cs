using System.Text.Json;
using Xunit;
using static Basketball.Sim.Tests.BodiesTrace;

namespace Basketball.Sim.Tests;

/// <summary>BodyFrame.cs against what sim/frame.js answered (Traces/bodies-frames.json).</summary>
public class BodyFrameTraceTests
{
    static readonly JsonElement Trace = Load("bodies-frames.json");

    // a field the JavaScript frame did not have is NaN here, which ClampFrame takes as "not said"
    static BodyFrame Frame(JsonElement f) => new(Field(f[0]), Field(f[1]), Field(f[2]));
    static double Field(JsonElement v) => v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN;
    static BodyFrame Whole(JsonElement f) => new(f.At(0), f.At(1), f.At(2));

    static void SameLimits(JsonElement want, BodyFrameLimits got, string what)
    {
        Assert.True(want.GetProperty("h").At(0) == got.HMin && want.GetProperty("h").At(1) == got.HMax, $"{what}: height limits");
        Assert.True(want.GetProperty("w").At(0) == got.WMin && want.GetProperty("w").At(1) == got.WMax, $"{what}: wingspan limits {got}");
        Assert.True(want.GetProperty("lb").At(0) == got.LbMin && want.GetProperty("lb").At(1) == got.LbMax, $"{what}: weight limits {got}");
    }

    [Fact]
    public void ConstantsAndPresetsAreTheJavaScripts()
    {
        JsonElement k = Trace.GetProperty("constants").GetProperty("FRAME"), a = k.GetProperty("ANCHOR");
        Assert.Equal(new BodyFrame(a.Num("h"), a.Num("w"), a.Num("lb")), BodyFrames.Anchor);
        Assert.Equal(BodyFrames.HMin, k.GetProperty("H").At(0)); Assert.Equal(BodyFrames.HMax, k.GetProperty("H").At(1));
        Assert.Equal(BodyFrames.WOverMin, k.GetProperty("W_OVER").At(0)); Assert.Equal(BodyFrames.WOverMax, k.GetProperty("W_OVER").At(1));
        Assert.Equal(BodyFrames.LbMin, k.GetProperty("LB").At(0)); Assert.Equal(BodyFrames.LbMax, k.GetProperty("LB").At(1));
        Assert.Equal(BodyFrames.LeanUnder, k.Num("LEAN_UNDER")); Assert.Equal(BodyFrames.LeanOver, k.Num("LEAN_OVER"));
        Assert.Equal(BodyFrames.ReleaseMsPerIn, k.Num("RELEASE_MS_PER_IN"));
        Assert.Equal(BodyFrames.SpeedPerIn, k.Num("SPEED_PER_IN")); Assert.Equal(BodyFrames.SpeedPerLb, k.Num("SPEED_PER_LB"));
        Assert.Equal(BodyFrames.AccPerIn, k.Num("ACC_PER_IN")); Assert.Equal(BodyFrames.AccPerLb, k.Num("ACC_PER_LB"));

        var presets = Trace.GetProperty("constants").GetProperty("PRESETS").EnumerateObject().ToList();
        Assert.Equal(presets.Count, BodyFrames.Presets.Count);
        for (int i = 0; i < presets.Count; i++)
        {
            JsonElement p = presets[i].Value;
            Assert.Equal(presets[i].Name, BodyFrames.Presets[i].Key);
            Assert.Equal(new BodyPreset(p.GetProperty("name").GetString()!, new BodyFrame(p.Num("h"), p.Num("w"), p.Num("lb"))), BodyFrames.Presets[i].Value);
        }
    }

    [Fact]
    public void FramesClampAndDeriveAsTheJavaScriptDoes()
    {
        int n = 0;
        foreach (JsonElement c in Trace.GetProperty("cases").EnumerateArray())
        {
            string what = $"frame {n++} {c.GetProperty("f").GetRawText()}";
            BodyFrame given = Frame(c.GetProperty("f")), clamped = BodyFrames.ClampFrame(given);
            Assert.True(Whole(c.GetProperty("clamp")) == clamped, $"{what}: clamped to {clamped}");
            SameLimits(c.GetProperty("limits"), BodyFrames.FrameLimits(clamped.H), what);

            JsonElement d = c.GetProperty("derived");
            BodyTraits got = BodyFrames.Derive(given);
            Assert.True(Whole(d.GetProperty("frame")) == got.Frame, $"{what}: derived frame {got.Frame}");
            Close(d.GetProperty("reach"), got.Reach, what + " reach");
            Close(d.GetProperty("vertical"), got.Vertical, what + " vertical");
            Close(d.GetProperty("lean"), got.Lean, what + " lean");
            Close(d.GetProperty("dReach"), got.DReach, what + " dReach");
            Close(d.GetProperty("jumpK"), got.JumpK, what + " jumpK");
            Close(d.GetProperty("releaseMs"), got.ReleaseMs, what + " releaseMs");
            Close(d.GetProperty("armK"), got.ArmK, what + " armK");
            Close(d.GetProperty("bounceK"), got.BounceK, what + " bounceK");
            Close(d.GetProperty("rhythmK"), got.RhythmK, what + " rhythmK");
            Close(d.GetProperty("speedK"), got.SpeedK, what + " speedK");
            Close(d.GetProperty("accK"), got.AccK, what + " accK");
            Close(d.GetProperty("massK"), got.MassK, what + " massK");
            // the remembered answer is the worked-out one, the first time and after
            Assert.Equal(got, BodyFrames.Body(given));
            Assert.Equal(got, BodyFrames.Body(given));

            Assert.Equal(c.GetProperty("describe").GetString(), BodyFrames.Describe(clamped));
            Assert.Equal(c.GetProperty("feetIn")[0].GetString(), BodyFrames.FeetIn(clamped.H));
            Assert.Equal(c.GetProperty("feetIn")[1].GetString(), BodyFrames.FeetIn(clamped.W));

            JsonElement raw = c.GetProperty("raw");
            if (raw.ValueKind != JsonValueKind.Object) continue;
            Close(raw.GetProperty("lean"), BodyFrames.LeanLb(given.H), what + " lean as given");
            Close(raw.GetProperty("reach"), BodyFrames.ReachIn(given), what + " reach as given");
            Close(raw.GetProperty("vertical"), BodyFrames.VerticalIn(given), what + " vertical as given");
            SameLimits(raw.GetProperty("limits"), BodyFrames.FrameLimits(given.H), what + " as given");
            Assert.Equal(raw.GetProperty("describe").GetString(), BodyFrames.Describe(given));
        }
        Assert.True(n > 200, "the trace is short");
    }

    [Fact]
    public void FeetAndInchesReadAsTheJavaScripts()
    {
        foreach (JsonElement c in Trace.GetProperty("feetIn").EnumerateArray())
            Assert.Equal(c.GetProperty("s").GetString(), BodyFrames.FeetIn(c.Num("v")));
    }

    [Fact]
    public void TheAnchorIsTheGameAsItWas()
    {
        BodyTraits a = BodyFrames.Body();
        Assert.Equal(BodyFrames.Derive(BodyFrames.Anchor), a);
        Assert.Equal(0, a.DReach); Assert.Equal(0, a.ReleaseMs);
        Assert.Equal(1, a.JumpK); Assert.Equal(1, a.ArmK); Assert.Equal(1, a.BounceK); Assert.Equal(1, a.RhythmK);
        Assert.Equal(1, a.SpeedK); Assert.Equal(1, a.AccK); Assert.Equal(1, a.MassK);
    }
}
