using System.Text.Json;
using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>
/// The C# game against the JavaScript's, tick for tick: every scenario in Traces/game-*.json is replayed from its
/// inputs on the half court, and everything the script read off the JavaScript game is read off this one and compared.
/// </summary>
public class GameTraceTests
{
    public static IEnumerable<object[]> Scenarios() => GameTrace.All();

    [Theory]
    [MemberData(nameof(Scenarios))]
    public void PlaysAsTheJavaScriptDid(string file, int index, string name)
    {
        JsonElement root = GameTrace.Load(file);
        GameTrace.Scenario sc = GameTrace.Read(file, index);
        Assert.Equal(name, sc.Name);
        string[] dnames = Names(root, "dnames"), fnames = Names(root, "fnames"), snames = Names(root, "snames"), pnames = Names(root, "pnames");
        List<JsonElement>[] d = Columns(sc.Json, "d"), f = Columns(sc.Json, "f"), sl = Columns(sc.Json, "s"), pv = Columns(sc.Json, "p");
        var shots = sc.Json.GetProperty("shots").EnumerateArray().ToDictionary(s => s.GetProperty("tick").GetInt32());
        Game g = sc.NewGame(Court.Half());
        int seen = 0;
        LastShot? last = null;

        void Fail(int tick, string field, string want, string got) =>
            Assert.Fail($"{sc.Name}, tick {tick}, {field}: JavaScript {want}, C# {got}");
        void Number(int tick, string field, JsonElement want, double? got)
        {
            if (want.ValueKind == JsonValueKind.Null) { if (got is not null) Fail(tick, field, "null", $"{got:R}"); return; }
            if (got is not double v) { Fail(tick, field, want.GetRawText(), "null"); return; }
            if (!GameTrace.Same(want.GetDouble(), v)) Fail(tick, field, want.GetRawText(), $"{v:R}");
        }
        void Word(int tick, string field, JsonElement want, object? got)
        {
            if (GameTrace.Word(want) != GameTrace.Word(got)) Fail(tick, field, GameTrace.Word(want), GameTrace.Word(got));
        }

        sc.Play(g, tick =>
        {
            object?[] words = GameTrace.Discrete(g);
            for (int i = 0; i < words.Length; i++) Word(tick, dnames[i], d[i][tick - 1], words[i]);
            if (tick % sc.Stride == 0)
            {
                double?[] nums = GameTrace.Doubles(g);
                for (int i = 0; i < nums.Length; i++) Number(tick, fnames[i], f[i][tick / sc.Stride - 1], nums[i]);
            }
            if (tick % sc.SStride == 0)
            {
                double?[] nums = GameTrace.Slower(g);
                for (int i = 0; i < nums.Length; i++) Number(tick, snames[i], sl[i][tick / sc.SStride - 1], nums[i]);
            }
            if (tick % sc.PStride == 0)
            {
                object?[] p = GameTrace.Preview(g);
                for (int i = 0; i < p.Length; i++)
                {
                    JsonElement want = pv[i][tick / sc.PStride - 1];
                    if (pnames[i] == "limit" && want.ValueKind == JsonValueKind.Null) continue;   // a dunk's readout has no speed limit to show
                    if (p[i] is double v) Number(tick, "preview " + pnames[i], want, v); else Word(tick, "preview " + pnames[i], want, p[i]);
                }
            }
            if (!ReferenceEquals(g.LastShot, last))
            {
                last = g.LastShot;
                if (!shots.TryGetValue(tick, out JsonElement want)) Assert.Fail($"{sc.Name}, tick {tick}: C# let a shot go and the JavaScript did not");
                seen++;
                SameShot(g, tick, want, Number, Word);
            }
            else if (shots.ContainsKey(tick)) Assert.Fail($"{sc.Name}, tick {tick}: the JavaScript let a shot go and C# did not");
        });
        Assert.Equal(sc.Ticks, g.Tick);
        Assert.Equal(shots.Count, seen);
    }

    static void SameShot(Game g, int tick, JsonElement want, Action<int, string, JsonElement, double?> number, Action<int, string, JsonElement, object?> word)
    {
        LastShot l = g.LastShot!;
        void N(string key, double? got) => number(tick, "shot " + key, want.GetProperty(key), got);
        void W(string key, object? got) => word(tick, "shot " + key, want.GetProperty(key), got);
        void At(string key, int i, double? got) => number(tick, $"shot {key}[{i}]", want.GetProperty(key)[i], got);
        bool dunk = l.Kind == ShotType.Dunk;
        W("kind", GameTrace.Type(l.Kind)); W("name", l.Name); W("make", l.Made); W("big", l.Big); W("sub", l.Sub); W("touched", l.Out.Touched); W("three", l.Three);
        N("dist", l.Dist); At("ball", 0, l.Ball.X); At("ball", 1, l.Ball.Y); At("ball", 2, l.Ball.Z);
        N("upMs", l.UpMs); N("speed", l.Speed); N("carried", l.Carried); N("near", l.Near); N("hangMs", l.HangMs);
        N("e", l.E); N("eEff", l.EEff); N("q", l.Q); W("quick", l.Quick); N("line", l.Line); N("shift", l.Shift); N("top", l.Top); N("air", l.Air); N("airIn", l.AirIn);
        At("aim", 0, l.AimTheta); At("aim", 1, l.AimLat); N("c", dunk ? 0 : l.Contest.C); N("assistK", l.AssistK); W("fade", l.Fade);
        if (!dunk)
        {
            ShotSpread s = l.Spread!;
            double[] sig = { s.Lat, s.Dep, s.Own, s.Placement, s.Moved, s.Defense, s.Limit };
            for (int i = 0; i < sig.Length; i++) At("sig", i, sig[i]);
        }
        ShotRates odds = g.LastOdds()!.Value;
        At("odds", 0, odds.Make); At("odds", 1, odds.Block);
        JsonElement fl = want.GetProperty("flight");
        BallFlight? b = g.Ball.Flight;
        if (fl.ValueKind == JsonValueKind.Null) Assert.True(b is null, $"tick {tick}: a ball in the air the JavaScript did not have");
        else
        {
            Assert.True(b is not null, $"tick {tick}: no ball in the air");
            void F(string key, double? got) => number(tick, "flight " + key, fl.GetProperty(key), got);
            word(tick, "flight phase", fl.GetProperty("phase"), GameTrace.Phase(b!.Phase));
            if (b.Phase == BallPhase.Path)
            {
                word(tick, "flight made", fl.GetProperty("made"), b.Made);
                F("decideT", b.DecideT); F("endT", b.EndT); F("hitT", b.HitT); F("relZ", b.RelZ); F("rimDist", b.RimDist);
                word(tick, "flight n", fl.GetProperty("n"), b.Path.Count);
                PathPoint end = b.Path[^1];
                double[] e = { end.T, end.X, end.Y, end.Z };
                for (int i = 0; i < 4; i++) number(tick, $"flight end[{i}]", fl.GetProperty("end")[i], e[i]);
            }
        }
        MeterFlash m = g.Players[0].Flash!;
        At("flash", 0, m.At); At("flash", 1, m.Line); At("flash", 2, m.Near); word(tick, "flash quick", want.GetProperty("flash")[3], m.Quick); At("flash", 4, m.E);
        W("seed", g.Random.State);
    }

    static string[] Names(JsonElement root, string key) => root.GetProperty(key).EnumerateArray().Select(e => e.GetString()!).ToArray();
    static List<JsonElement>[] Columns(JsonElement scenario, string key) => scenario.GetProperty(key).EnumerateArray().Select(GameTrace.Unpack).ToArray();
}
