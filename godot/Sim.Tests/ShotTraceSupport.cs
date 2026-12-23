using System.Text.Json;
using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>
/// Reading the golden traces that tools/export-traces.js writes from the JavaScript simulation, and comparing
/// what the C# gives with what they hold.
/// </summary>
internal static class ShotTrace
{
    /// <summary>
    /// How far a number may be from the JavaScript's: 1e-9, absolute for small numbers and relative for large.
    /// The port does its arithmetic in the same order with the same math functions, and as the traces stand the
    /// two agree to the last bit (every test passes with this set to 0). The margin is what the port promises.
    /// </summary>
    public const double Tolerance = 1e-9;

    public static List<JsonElement> Cases(string file, string? fn = null)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Traces", file);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        var all = doc.RootElement.GetProperty("cases").EnumerateArray().Select(c => c.Clone()).ToList();
        Assert.Equal(doc.RootElement.GetProperty("count").GetInt32(), all.Count);
        if (fn is not null) all = all.Where(c => c.GetProperty("fn").GetString() == fn).ToList();
        Assert.NotEmpty(all);
        return all;
    }

    public static void Close(double want, double got, string what)
    {
        double margin = Tolerance * Math.Max(1, Math.Max(Math.Abs(want), Math.Abs(got)));
        Assert.True(Math.Abs(want - got) <= margin, $"{what}: the JavaScript gave {want:R}, the C# {got:R}");
    }

    public static void Close(JsonElement want, double got, string what) => Close(want.GetDouble(), got, what);

    public static void Close(JsonElement want, double? got, string what)
    {
        if (want.ValueKind == JsonValueKind.Null) Assert.True(got is null, $"{what}: the JavaScript gave nothing, the C# {got}");
        else { Assert.True(got is not null, $"{what}: the JavaScript gave {want}, the C# nothing"); Close(want.GetDouble(), got!.Value, what); }
    }

    public static void Close(JsonElement want, Vec3 got, string what)
    {
        Close(want[0], got.X, what + ".x"); Close(want[1], got.Y, what + ".y"); Close(want[2], got.Z, what + ".z");
    }

    public static bool Given(this JsonElement e, string name) => e.TryGetProperty(name, out JsonElement v) && v.ValueKind != JsonValueKind.Null;
    public static double Dbl(this JsonElement e, string name, double otherwise = 0) => e.Given(name) ? e.GetProperty(name).GetDouble() : otherwise;
    public static double? DblOrNull(this JsonElement e, string name) => e.Given(name) ? e.GetProperty(name).GetDouble() : null;
    public static Vec3 Vec3Of(this JsonElement a) => new(a[0].GetDouble(), a[1].GetDouble(), a[2].GetDouble());
    public static Vec2 Vec2Of(this JsonElement a) => new(a[0].GetDouble(), a[1].GetDouble());
    public static Vec3? Vec3OrNull(this JsonElement e, string name) => e.Given(name) ? e.GetProperty(name).Vec3Of() : null;
    public static double FromBits(this JsonElement e, string name) => BitConverter.Int64BitsToDouble(Convert.ToInt64(e.GetProperty(name).GetString()!, 16));

    public static ShotKind Kind(string? name) => name switch
    {
        "floater" => ShotKind.Floater,
        "layup" => ShotKind.Layup,
        _ => ShotKind.Jumper,
    };

    public static ShotForm? Form(JsonElement e) =>
        e.Given("form") ? new ShotForm(e.GetProperty("form")[0].GetDouble(), e.GetProperty("form")[1].GetDouble(), e.GetProperty("form")[2].GetDouble()) : null;

    public static string TypeName(ContactType t) => t.ToString().ToLowerInvariant();

    /// <summary>
    /// A defender's hand from the numbers a trace describes it with. The same few lines as handFrom in
    /// tools/export-traces.js, in the same order, so both sides put the hand in the same place.
    /// </summary>
    public static Hand Hand(JsonElement s)
    {
        double r = s.Dbl("r");
        Vec3 p = s.GetProperty("p").Vec3Of(), v = s.Vec3OrNull("v") ?? new Vec3(0, 0, 0);
        Vec3? from = s.Vec3OrNull("from");
        double? hold = s.DblOrNull("hold"), until = s.DblOrNull("until");
        double rise = s.Dbl("rise"), dur = s.Dbl("dur");
        return new Hand(t =>
        {
            if (until is double u && t > u) return null;
            double tt = hold is double h ? Math.Min(t, h) : t;
            double up = rise != 0 ? rise * JsMath.Sin(Math.PI * Math.Min(t, dur) / dur) : 0;
            Vec3? shoulder = from is Vec3 f ? new Vec3(f.X + v.X * tt, f.Y + v.Y * tt, f.Z + v.Z * tt + up) : null;
            return new HandPoint(p.X + v.X * tt, p.Y + v.Y * tt, p.Z + v.Z * tt + up, shoulder);
        }, r);
    }

    public static IReadOnlyList<Hand>? Hands(JsonElement e, string name = "hands") =>
        e.Given(name) ? e.GetProperty(name).EnumerateArray().Select(Hand).ToList() : null;

    public static LaunchInput LaunchInput(JsonElement c) => new()
    {
        Kind = Kind(c.Given("kind") ? c.GetProperty("kind").GetString() : null),
        Form = Form(c),
        Player = c.GetProperty("player").Vec2Of(),
        Pos = c.Vec3OrNull("pos"),
        RelZ = c.DblOrNull("relZ"),
        Target = c.Vec3OrNull("target"),
        Noise = c.Given("noise") ? new LaunchNoise(c.GetProperty("noise")[0].GetDouble(), c.GetProperty("noise")[1].GetDouble(), c.GetProperty("noise")[2].GetDouble()) : null,
        Contest = c.Dbl("contest"),
        TimingMs = c.Dbl("timingMs"),
        AimTheta = c.Dbl("aimTheta"),
        Body = c.Given("body") ? c.GetProperty("body").Vec2Of() : default,
    };

    public static ShotScatter Scatter(JsonElement c) => new()
    {
        Kind = Kind(c.Given("kind") ? c.GetProperty("kind").GetString() : null),
        Form = Form(c),
        Dist = c.Dbl("dist"),
        Q = c.Dbl("q", 1),
        Move = c.Dbl("move"),
        Contest = c.Dbl("contest"),
        Clean = c.Dbl("clean"),
        FadeIn = c.Dbl("fadeIn"),
        Extra = c.Dbl("extra"),
        Bump = c.Dbl("bump"),
        Turn = c.Dbl("turn"),
    };

    /// <summary>The noise settings a case ran under: calibrated or as noise.js starts, and perhaps another bonus.</summary>
    public static NoiseSettings Settings(JsonElement c)
    {
        JsonElement s = c.GetProperty("settings");
        NoiseSettings n = s.GetProperty("calibrated").GetBoolean() ? NoiseSettings.Default.Clone() : new NoiseSettings();
        if (s.Given("bonus")) n.Bonus = s.GetProperty("bonus").GetDouble();
        return n;
    }
}
