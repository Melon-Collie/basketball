using System.Text.Json;
using Xunit;

namespace Basketball.Sim.Tests;

/// <summary>JsMath gives the JavaScript engine's answers bit for bit.</summary>
public class MathParityTests
{
    [Fact]
    public void EveryMathFunctionMatchesToTheLastBit()
    {
        foreach (JsonElement c in ShotTrace.Cases("math.json"))
        {
            double x = c.FromBits("x"), y = c.FromBits("y"), p = c.FromBits("p"), e = c.FromBits("e");
            void Same(string name, double got) =>
                Assert.True(BitConverter.DoubleToInt64Bits(c.FromBits(name)) == BitConverter.DoubleToInt64Bits(got), $"{name} at x={x:R} y={y:R} p={p:R} e={e:R}: want {c.FromBits(name):R}, got {got:R}");
            Same("sin", JsMath.Sin(x));
            Same("cos", JsMath.Cos(x));
            Same("tan", JsMath.Tan(x));
            Same("atan", JsMath.Atan(y));
            Same("atan2", JsMath.Atan2(x, y));
            Same("exp", JsMath.Exp(e));
            Same("log", JsMath.Log(p));
            Same("hypot2", JsMath.Hypot(x, y));
            Same("hypot3", JsMath.Hypot(x, y, p));
            Same("hypot4", JsMath.Hypot(x, y, p, e));
        }
    }
}
