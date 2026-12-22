using System.Text.Json;
using Xunit;
using static Basketball.Sim.Tests.BodiesTrace;

namespace Basketball.Sim.Tests;

/// <summary>Situation.cs against what sim/situation.js answered (Traces/situation-*.json).</summary>
public class SituationTraceTests
{
    static readonly Vec2 Rim = Situation.Rim;

    static ShooterView Shooter(JsonElement p) => new(p.Num("x"), p.Num("y"), p.Num("vx", 0), p.Num("vy", 0))
    {
        ReachD = p.Num("reachD", 0), ShotJumpD = p.Num("shotJumpD", 0), H = p.Num("h", 0),
    };

    static void SameContest(JsonElement want, Contest got, string what)
    {
        Close(want.GetProperty("c"), got.C, what + " c");
        Close(want.GetProperty("cos"), got.Cos, what + " cos");
        Close(want.GetProperty("d"), got.D, what + " d");
        Close(want.GetProperty("speed"), got.Speed, what + " speed");
        Close(want.GetProperty("lat"), got.Lat, what + " lat");
    }

    [Fact]
    public void ConstantsAreTheJavaScripts()
    {
        JsonElement k = Load("situation-geometry.json").GetProperty("constants"), s = k.GetProperty("SITU");
        Assert.Equal(k.GetProperty("RIM").Num("x"), Rim.X); Assert.Equal(k.GetProperty("RIM").Num("y"), Rim.Y);
        var mine = new Dictionary<string, double>
        {
            ["DRIVE_SPEED"] = Situ.DriveSpeed, ["CLOSE_RANGE"] = Situ.CloseRange, ["LAYUP_RANGE"] = Situ.LayupRange,
            ["STEPS_LAYUP_RANGE"] = Situ.StepsLayupRange, ["DUNK_RANGE"] = Situ.DunkRange, ["FLOATER_RANGE"] = Situ.FloaterRange,
            ["DUNK_SPEED"] = Situ.DunkSpeed, ["STEP_THROUGH_EXT"] = Situ.StepThroughExt, ["STEP_THROUGH_RANGE"] = Situ.StepThroughRange,
            ["HAND_RANGE"] = Situ.HandRange, ["HAND_R"] = Situ.HandR, ["HAND_LOW"] = Situ.HandLow, ["HAND_JUMP"] = Situ.HandJump,
            ["JUMP_T"] = Situ.JumpT, ["ARM"] = Situ.Arm, ["OVER_FT"] = Situ.OverFt, ["ARM_FOR"] = Situ.ArmFor,
            ["FINISH_FLOOR"] = Situ.FinishFloor, ["FINISH_NEAR"] = Situ.FinishNear, ["FINISH_FAR_IN"] = Situ.FinishFarIn,
            ["HOOK_NEAR"] = Situ.HookNear, ["HOOK_FAR_IN"] = Situ.HookFarIn, ["HOOK_SIDE"] = Situ.HookSide,
        };
        int n = 0;
        foreach (JsonProperty p in s.EnumerateObject())
        {
            n++;
            if (p.Name == "OVER_K") { Assert.Equal(Situ.OverKMin, p.Value.At(0)); Assert.Equal(Situ.OverKMax, p.Value.At(1)); continue; }
            Assert.True(mine.ContainsKey(p.Name), $"SITU.{p.Name} has no constant here");
            Assert.True(p.Value.GetDouble() == mine[p.Name], $"SITU.{p.Name}: JavaScript {p.Value.GetDouble():R}, C# {mine[p.Name]:R}");
        }
        Assert.Equal(mine.Count + 1, n);
    }

    [Fact]
    public void TheShotLineAndTheThreePointLine()
    {
        int n = 0, threes = 0;
        foreach (JsonElement c in Load("situation-geometry.json").GetProperty("cases").EnumerateArray())
        {
            string what = $"spot {n++} {c.GetProperty("p").GetRawText()}";
            var p = new Vec2(c.GetProperty("p").At(0), c.GetProperty("p").At(1));
            ShotLine f = Situation.Frame(p, Rim);
            Close(c.GetProperty("dist"), f.Dist, what + " dist");
            Close(c.GetProperty("u")[0], f.U.X, what + " u.x"); Close(c.GetProperty("u")[1], f.U.Y, what + " u.y");
            Close(c.GetProperty("r")[0], f.R.X, what + " r.x"); Close(c.GetProperty("r")[1], f.R.Y, what + " r.y");
            Assert.Equal(f, Situation.Frame(new ShooterView(p.X, p.Y, 3, -2), Rim));
            bool three = c.GetProperty("three").GetBoolean();
            Assert.True(three == Situation.IsThree(p, Rim), $"{what}: three should be {three}");
            if (three) threes++;
        }
        Assert.True(n > 200 && threes > 30 && threes < n - 30, "the trace is short or one-sided");
    }

    [Fact]
    public void TheRimIsWhereItIsSaidToBe()
    {
        // the same floor slid 10 ft across: the same answers about the same spots, slid with it
        var rim = new Vec2(Rim.X + 10, Rim.Y);
        foreach (JsonElement c in Load("situation-geometry.json").GetProperty("cases").EnumerateArray().Take(120))
        {
            var p = new Vec2(c.GetProperty("p").At(0), c.GetProperty("p").At(1));
            var slid = new Vec2(p.X + 10, p.Y);
            Assert.Equal(Situation.Frame(p, Rim).Dist, Situation.Frame(slid, rim).Dist, 9);
            // right on a line, the sum to get there can fall either side of it
            if (Math.Abs(Math.Abs(p.X - Rim.X) - 22) > 1e-6 && Math.Abs((p - Rim).Length - 23.75) > 1e-6)
                Assert.Equal(Situation.IsThree(p, Rim), Situation.IsThree(slid, rim));
        }
    }

    [Fact]
    public void WhatAJumpFromHereWouldBe()
    {
        var seen = new HashSet<string>();
        int n = 0;
        foreach (JsonElement c in Load("situation-context.json").GetProperty("cases").EnumerateArray())
        {
            JsonElement pj = c.GetProperty("p"), h = c.GetProperty("hold");
            var p = new ShooterView(pj.At(0), pj.At(1), pj.At(2), pj.At(3));
            HoldState state = h.GetProperty("state").GetString() switch { "steps" => HoldState.Steps, "pivot" => HoldState.Pivot, "none" => HoldState.None, var s => throw new Exception(s) };
            Vec2? pivot = h.TryGetProperty("pivot", out JsonElement pv) && pv.ValueKind == JsonValueKind.Object ? new Vec2(pv.Num("x"), pv.Num("y")) : null;
            Vec2 free = h.TryGetProperty("free", out JsonElement fr) && fr.ValueKind == JsonValueKind.Object ? new Vec2(fr.Num("x"), fr.Num("y")) : default;
            ShotRead got = Situation.ShotContext(p, new HoldView(state, pivot, free, h.Num("ext", 0)), Rim);
            string want = c.GetProperty("kind").GetString()!, note = c.GetProperty("note").GetString()!;
            Assert.True(want == got.Kind.ToString().ToLowerInvariant() && note == got.Note, $"context {n} {c.GetRawText()}: C# says {got}");
            seen.Add($"{state}/{got.Kind}/{note}");
            n++;
        }
        // every way through the rule is in the trace
        foreach (string way in new[] { "None/Layup/", "None/Floater/", "None/Jumper/", "Steps/Layup/", "Steps/Floater/", "Steps/Jumper/",
                                       "Pivot/Layup/", "Pivot/Layup/Step-through finish", "Pivot/Jumper/" })
            Assert.Contains(way, seen);
        Assert.Equal(9, seen.Count);
    }

    [Fact]
    public void ContestsAndCleanLooks()
    {
        JsonElement trace = Load("situation-contests.json");
        int n = 0, contested = 0, clean = 0;
        foreach (JsonElement c in trace.GetProperty("cases").EnumerateArray())
        {
            string what = $"contest {n++}";
            ShooterView p = Shooter(c.GetProperty("p"));
            List<DefenderView> defs = Defenders(c.GetProperty("defs"));
            ShotLine f = Situation.Frame(p, Rim);
            for (int i = 0; i < defs.Count; i++)
            {
                Close(c.GetProperty("overK")[i], Situation.OverK(p, defs[i]), $"{what} overK {i}");
                SameContest(c.GetProperty("jumperOne")[i], Situation.JumperContestOne(p, f, defs[i]), $"{what} jumper, defender {i}:");
                SameContest(c.GetProperty("floaterOne")[i], Situation.FloaterContestOne(p, f, defs[i]), $"{what} floater, defender {i}:");
            }
            Contest jumper = Situation.JumperContest(p, defs, Rim);
            SameContest(c.GetProperty("jumper"), jumper, what + " jumper:");
            SameContest(c.GetProperty("floater"), Situation.FloaterContest(p, defs, Rim), what + " floater:");
            double look = Situation.CleanLook(p, defs, c.GetProperty("fade").GetBoolean(), c.Num("moveSpeed"));
            Close(c.GetProperty("clean"), look, what + " clean look");
            if (jumper.C > 0) contested++;
            if (look > 0) clean++;
        }
        Assert.True(n > 150 && contested > 50 && clean > 15, "the trace is short or one-sided");

        n = 0;
        foreach (JsonElement c in trace.GetProperty("combine").EnumerateArray())
        {
            var list = c.GetProperty("list").EnumerateArray().Select(x => new Contest(x.Num("c"), x.Num("cos"), x.Num("d"), x.Num("speed"), x.Num("lat"))).ToList();
            SameContest(c.GetProperty("out"), Situation.Combine(list), $"combine {n++}:");
        }
        Assert.True(n > 30, "the trace is short");
    }

    [Fact]
    public void WhatAFinishPaysFor()
    {
        int n = 0, hooks = 0;
        foreach (JsonElement c in Load("situation-finish.json").GetProperty("cases").EnumerateArray())
        {
            string what = $"finish {n++} {c.GetProperty("s").GetRawText()}";
            JsonElement s = c.GetProperty("s");
            bool hook = s.TryGetProperty("hook", out JsonElement hk) && hk.GetBoolean();
            FinishCost got = Situation.FinishScatter(new FinishInput(s.Num("speed"), s.Num("vPerp"), s.Num("side"), s.Num("limit"),
                HangMs: s.Num("hangMs", 0), Euro: s.Num("euro", 0), Dist: s.Num("dist", 0), Hook: hook));
            Close(c.GetProperty("lat"), got.Lat, what + " lat");
            Close(c.GetProperty("dep"), got.Dep, what + " dep");
            Close(c.GetProperty("parts")[0], got.FloorPart, what + " floor");
            Close(c.GetProperty("parts")[1], got.HandlingPart, what + " handling");
            Close(c.GetProperty("parts")[2], got.SpeedPart, what + " speed");
            Close(c.GetProperty("limit"), got.Limit, what + " limit");
            if (hook) hooks++;
        }
        Assert.True(n > 300 && hooks > 50, "the trace is short or one-sided");
    }

    static void SameHandPoint(JsonElement want, HandPoint? got, string what)
    {
        if (want.ValueKind == JsonValueKind.Null) { Assert.True(got is null, $"{what}: the arm should be gone"); return; }
        Assert.True(got is not null, $"{what}: the arm should be there");
        HandPoint h = got!.Value;
        Assert.True(h.From is not null, $"{what}: no shoulder");
        Vec3 from = h.From!.Value;
        Close(want[0], h.X, what + " x"); Close(want[1], h.Y, what + " y"); Close(want[2], h.Z, what + " z");
        Close(want[3], from.X, what + " from.x"); Close(want[4], from.Y, what + " from.y"); Close(want[5], from.Z, what + " from.z");
    }

    [Fact]
    public void WhereTheDefendersHandsAre()
    {
        JsonElement trace = Load("situation-hands.json");
        int n = 0, arms = 0, jumps = 0, gone = 0, owned = 0;
        foreach (JsonElement c in trace.GetProperty("cases").EnumerateArray())
        {
            string what = $"hands {n++}";
            var p = new Vec2(c.GetProperty("p").At(0), c.GetProperty("p").At(1));
            List<DefenderView> defs = Defenders(c.GetProperty("defs"));
            double? shotT = c.NumOrNull("shotT");
            JsonElement own = c.GetProperty("own");
            bool allOwn = own.ValueKind == JsonValueKind.True;
            int one = own.ValueKind == JsonValueKind.Number ? own.GetInt32() : -1;
            if (allOwn || one >= 0) owned++;

            List<HandSpec> specs = Situation.HandSpecs(p, defs, shotT, allOwn, one);
            List<Hand> paths = Situation.HandPaths(p, defs, shotT, allOwn, one);
            JsonElement want = c.GetProperty("specs");
            Assert.True(want.GetArrayLength() == specs.Count && specs.Count == paths.Count, $"{what}: {specs.Count} arms, JavaScript {want.GetArrayLength()}");
            for (int i = 0; i < specs.Count; i++)
            {
                JsonElement w = want[i];
                HandSpec s = specs[i];
                string arm = $"{what} arm {i}";
                Assert.True(w.GetProperty("i").GetInt32() == s.I, $"{arm}: which defender");
                Close(w.GetProperty("r"), s.R, arm + " r"); Close(w.GetProperty("hx"), s.Hx, arm + " hx"); Close(w.GetProperty("hy"), s.Hy, arm + " hy");
                Close(w.GetProperty("vx"), s.Vx, arm + " vx"); Close(w.GetProperty("vy"), s.Vy, arm + " vy"); Close(w.GetProperty("z0"), s.Z0, arm + " z0");
                Close(w.GetProperty("sx"), s.Sx, arm + " sx"); Close(w.GetProperty("sy"), s.Sy, arm + " sy"); Close(w.GetProperty("sz"), s.Sz, arm + " sz");
                Close(w.GetProperty("jh"), s.Jh, arm + " jh");
                double? js = w.NumOrNull("jumpStart");
                Assert.True(js.HasValue == s.JumpStart.HasValue, $"{arm}: jumpStart {s.JumpStart}, JavaScript {js}");
                if (js is double j) { Close(j, s.JumpStart!.Value, arm + " jumpStart"); jumps++; }
                arms++;

                Assert.Equal(s.R, paths[i].R);
                JsonElement times = c.GetProperty("times"), at = c.GetProperty("paths")[i];
                for (int k = 0; k < times.GetArrayLength(); k++)
                {
                    SameHandPoint(at[k], paths[i].At(times.At(k)), $"{arm} at {times.At(k)} s");
                    if (at[k].ValueKind == JsonValueKind.Null) gone++;
                }
            }
        }
        Assert.True(n > 100 && arms > 100 && jumps > 40 && gone > 40 && owned > 40, "the trace is short or one-sided");

        // a spec with no jump height given jumps as the anchor does
        n = 0;
        foreach (JsonElement c in trace.GetProperty("bare").EnumerateArray())
        {
            JsonElement s = c.GetProperty("spec");
            Hand hand = Situation.HandPath(new HandSpec(s.Num("r"), s.Num("hx"), s.Num("hy"), s.Num("vx"), s.Num("vy"), s.Num("z0"), s.NumOrNull("jumpStart"),
                s.Num("sx"), s.Num("sy"), s.Num("sz")));
            Assert.Equal(s.Num("r"), hand.R);
            for (int k = 0; k < c.GetProperty("times").GetArrayLength(); k++)
                SameHandPoint(c.GetProperty("at")[k], hand.At(c.GetProperty("times").At(k)), $"bare path {n} at {c.GetProperty("times").At(k)} s");
            n++;
        }
        Assert.True(n > 20, "the trace is short");
    }
}
