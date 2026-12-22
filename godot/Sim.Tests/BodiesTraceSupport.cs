using System.Text.Json;
using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>
/// Reading the golden traces that tools/export-traces-bodies.js writes from the JavaScript (bodies-*.json and
/// situation-*.json), and comparing numbers with them.
/// </summary>
internal static class BodiesTrace
{
    /// <summary>
    /// How far a number may be from the JavaScript's, absolutely or as a share of it. Everything but the contests
    /// is in fact the same to the last bit; a contest raises a number to the power 1.5, and V8's Math.pow and
    /// .NET's can differ in the last digit.
    /// </summary>
    public const double Tolerance = 1e-9;

    public static JsonElement Load(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Traces", name);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.Clone();
    }

    public static void Close(double want, double got, string what)
    {
        if (want == got) return;
        double err = Math.Abs(want - got);
        Assert.True(err <= Tolerance || err <= Tolerance * Math.Abs(want), $"{what}: JavaScript {want:R}, C# {got:R}");
    }

    public static void Close(JsonElement want, double got, string what) => Close(want.GetDouble(), got, what);

    /// <summary>A number the JavaScript object may not have had: missing or null is the fallback.</summary>
    public static double Num(this JsonElement e, string key, double fallback) =>
        e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : fallback;
    public static double Num(this JsonElement e, string key) => e.GetProperty(key).GetDouble();
    public static double? NumOrNull(this JsonElement e, string key) =>
        e.TryGetProperty(key, out JsonElement v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    public static double At(this JsonElement e, int i) => e[i].GetDouble();

    public static DefenderView Defender(JsonElement d) => new(d.Num("x"), d.Num("y"), d.Num("vx"), d.Num("vy"))
    {
        Hand = d.Num("hand"), H = d.Num("h"), Land = d.Num("land"), Len = d.Num("len"), JumpT = d.Num("jumpT"), JumpAt = d.NumOrNull("jumpAt"),
        Stand = d.Num("stand"), ReachD = d.Num("reachD", 0), JumpD = d.Num("jumpD", 0), ReachK = d.Num("reachK", 1), Arm = d.Num("arm", Situ.Arm),
        Effort = d.Num("effort", 1),
        HandSpot = d.NumOrNull("hx") is double hx ? new Vec2(hx, d.Num("hy")) : null,
    };

    public static List<DefenderView> Defenders(JsonElement list) => list.EnumerateArray().Select(Defender).ToList();
}
