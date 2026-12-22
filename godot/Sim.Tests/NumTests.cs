using Xunit;

namespace Basketball.Sim.Tests;

public class NumTests
{
    [Fact]
    public void ClampHoldsAValueBetweenItsBounds()
    {
        Assert.Equal(1, Num.Clamp(3, 0, 1));
        Assert.Equal(0, Num.Clamp(-3, 0, 1));
        Assert.Equal(0.5, Num.Clamp(0.5, 0, 1));
    }
}
