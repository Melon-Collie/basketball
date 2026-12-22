namespace Basketball.Sim;

/// <summary>
/// The game's random stream: the small seeded generator the JavaScript uses (mulberry32). Its whole state is one
/// number, so a game can be copied or sent with it, and the same seed always gives the same numbers.
/// </summary>
public sealed class GameRandom
{
    /// <summary>The generator's state. It starts as the seed.</summary>
    public int State { get; set; }

    public GameRandom(int seed) { State = seed; }

    /// <summary>The next number, in [0, 1).</summary>
    public double Next()
    {
        unchecked
        {
            State += 0x6D2B79F5;
            uint s = (uint)State;
            uint t = (s ^ (s >> 15)) * (1 | s);
            t = (t + (t ^ (t >> 7)) * (61 | t)) ^ t;
            return (t ^ (t >> 14)) / 4294967296.0;
        }
    }

    /// <summary>One standard normal, from two draws.</summary>
    public double Gauss()
    {
        double u1 = Math.Max(1e-9, Next()), u2 = Next();
        return Math.Sqrt(-2 * JsMath.Log(u1)) * JsMath.Cos(2 * Math.PI * u2);
    }
}
