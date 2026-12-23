// Mirrors sim/frame.js: same rules, same constants, and the same order of arithmetic, so the numbers agree with it.
//
// Frames: a player is a body, three numbers (height, wingspan, weight), and everything a body decides follows from
// them. No ratings: two players differ in what their bodies let them get away with, never in hidden accuracy.
//
// Everything here is relative to the anchor frame (6'5", 80 in wingspan, 210 lb), which reproduces the game as it was
// before frames: the anchor's derived values are the constants the game already had, so a game of anchors plays
// exactly as before. Other frames move each value by how their body differs from the anchor's.
// Pure functions of plain numbers, so they can be tested and measured without the game.
// Units: inches and pounds in a frame; feet, ms and ratios out.
//
// The type is BodyFrame, not Frame, because the shot rules (Situation.cs) have a "frame" of their own: the shot line.
using System.Globalization;

namespace Basketball.Sim;

/// <summary>
/// A body: height and wingspan in inches, weight in pounds. As given it can be anything (a slider's value, a field
/// left at 0 or NaN for "not said"); <see cref="BodyFrames.ClampFrame"/> makes it whole numbers inside the ranges.
/// </summary>
public readonly record struct BodyFrame(double H, double W, double Lb);

/// <summary>A ready-made body, and what to call it.</summary>
public readonly record struct BodyPreset(string Name, BodyFrame Frame);

/// <summary>The limits a slider for a frame should offer. Wingspan and weight depend on height.</summary>
public readonly record struct BodyFrameLimits(double HMin, double HMax, double WMin, double WMax, double LbMin, double LbMax);

/// <summary>
/// What a body is: the numbers a person reads (reach, vertical, lean), and how far each mechanic sits from the anchor's.
/// </summary>
/// <param name="Frame">The frame these follow from, inside the ranges.</param>
/// <param name="Reach">in: standing reach, both arms straight up.</param>
/// <param name="Vertical">in: vertical leap.</param>
/// <param name="Lean">lb: the weight a body of this height carries lean.</param>
/// <param name="DReach">ft more standing reach than the anchor (every reach height in the game moves by this).</param>
/// <param name="JumpK">Vertical, as a share of the anchor's (every jump height scales by it).</param>
/// <param name="ReleaseMs">ms later than the anchor's jumper release (the top of the jump moves by this).</param>
/// <param name="ArmK">Arm length, as a share of the anchor's, from wingspan (reach for the ball, dribble, steal, block).</param>
/// <param name="BounceK">Dribble height, as a share of the anchor's (about waist height, so height).</param>
/// <param name="RhythmK">How much slower the dribble's rhythm is (the square root of BounceK).</param>
/// <param name="SpeedK">Top speed, as a share of the anchor's.</param>
/// <param name="AccK">Acceleration, stopping and cutting, as a share of the anchor's.</param>
/// <param name="MassK">Mass, as a share of the anchor's: contact.</param>
public readonly record struct BodyTraits(
    BodyFrame Frame, double Reach, double Vertical, double Lean,
    double DReach, double JumpK, double ReleaseMs, double ArmK, double BounceK, double RhythmK,
    double SpeedK, double AccK, double MassK);

/// <summary>The ranges a frame lives in, the ready-made bodies, and everything derived from a frame.</summary>
public static class BodyFrames
{
    /// <summary>The body the game was tuned around. Its derived values are all 0 or 1.</summary>
    public static readonly BodyFrame Anchor = new(77, 80, 210);

    /// <summary>Height, in: 5'9" to 7'4".</summary>
    public const double HMin = 69, HMax = 88;
    /// <summary>Wingspan, from 2 in shorter than height to 8 in longer.</summary>
    public const double WOverMin = -2, WOverMax = 8;
    /// <summary>Weight, lb, and within LeanUnder below to LeanOver above the lean weight for the height.</summary>
    public const double LbMin = 160, LbMax = 290;
    public const double LeanUnder = 25, LeanOver = 80;
    /// <summary>A jumper's release, later for every inch of height.</summary>
    public const double ReleaseMsPerIn = 8;
    /// <summary>Top speed lost per inch of height and per pound over lean, as a share.</summary>
    public const double SpeedPerIn = 0.006, SpeedPerLb = 0.003;
    /// <summary>Acceleration, stopping and cutting likewise.</summary>
    public const double AccPerIn = 0.01, AccPerLb = 0.004;

    // Ready-made bodies: the four the balance checks use, and the rim protector, who is always a big.
    public static readonly BodyPreset Guard = new("Small guard", new BodyFrame(72, 74, 180));
    public static readonly BodyPreset Wing = new("Wing", new BodyFrame(77, 80, 210));
    public static readonly BodyPreset Long = new("Long wing", new BodyFrame(80, 86, 220));
    public static readonly BodyPreset Big = new("Big", new BodyFrame(84, 89, 255));
    /// <summary>The ready-made bodies by the keys the JavaScript gives them, in its order.</summary>
    public static readonly IReadOnlyList<KeyValuePair<string, BodyPreset>> Presets = new KeyValuePair<string, BodyPreset>[]
    {
        new("guard", Guard), new("wing", Wing), new("long", Long), new("big", Big),
    };

    /// <summary>The weight a body of this height carries lean.</summary>
    public static double LeanLb(double h) => 2.9 * h - 18;
    /// <summary>Standing reach, in, both arms straight up.</summary>
    public static double ReachIn(BodyFrame f) => 0.62 * f.H + 0.70 * f.W;
    /// <summary>Vertical leap, in: less for every pound over lean and every inch of height.</summary>
    public static double VerticalIn(BodyFrame f) => Num.Clamp(32 - 0.12 * (f.Lb - LeanLb(f.H)) - 0.15 * (f.H - 77), 22, 38);

    // A value not given (0 or NaN, which is what the JavaScript's `+v || fallback` lets through) is the fallback.
    static double Or(double v, double fallback) => v == 0 || double.IsNaN(v) ? fallback : v;
    // JavaScript's Math.round: to the nearest whole number, halves going up.
    static double Round(double v) => Math.Floor(v + 0.5);

    /// <summary>A frame inside the ranges: height first, then wingspan and weight within what that height allows.</summary>
    public static BodyFrame ClampFrame(BodyFrame f)
    {
        double h = Round(Num.Clamp(Or(f.H, Anchor.H), HMin, HMax));
        double w = Round(Num.Clamp(Or(f.W, h + 3), h + WOverMin, h + WOverMax));
        double lean = LeanLb(h);
        double lb = Round(Num.Clamp(Or(f.Lb, lean), Math.Max(LbMin, lean - LeanUnder), Math.Min(LbMax, lean + LeanOver)));
        return new BodyFrame(h, w, lb);
    }

    /// <summary>The limits a slider for this frame should offer: wingspan and weight depend on height.</summary>
    public static BodyFrameLimits FrameLimits(double h)
    {
        double lean = LeanLb(h);
        return new BodyFrameLimits(HMin, HMax, h + WOverMin, h + WOverMax,
            Math.Max(LbMin, Round(lean - LeanUnder)), Math.Min(LbMax, Round(lean + LeanOver)));
    }

    /// <summary>Everything that follows from a frame. The frame is brought inside the ranges first.</summary>
    public static BodyTraits Derive(BodyFrame frame)
    {
        BodyFrame f = ClampFrame(frame), a = Anchor;
        // carrying less than lean is no quicker
        double over = Math.Max(0, f.Lb - LeanLb(f.H)), overA = Math.Max(0, a.Lb - LeanLb(a.H));
        double reach = ReachIn(f), vertical = VerticalIn(f);
        return new BodyTraits(
            Frame: f, Reach: reach, Vertical: vertical, Lean: LeanLb(f.H),
            DReach: (reach - ReachIn(a)) / 12,
            JumpK: vertical / VerticalIn(a),
            ReleaseMs: ReleaseMsPerIn * (f.H - a.H),
            ArmK: f.W / a.W,
            BounceK: f.H / a.H, RhythmK: Math.Sqrt(f.H / a.H),
            SpeedK: 1 - SpeedPerIn * (f.H - a.H) - SpeedPerLb * (over - overA),
            AccK: 1 - AccPerIn * (f.H - a.H) - AccPerLb * (over - overA),
            MassK: f.Lb / a.Lb);
    }

    // Derive() for the same three numbers again and again (every tick, for every body): kept, not worked out each time.
    static readonly Dictionary<BodyFrame, BodyTraits> Known = new();

    /// <summary>What <see cref="Derive"/> gives for this frame, remembered. No frame at all is the anchor.</summary>
    public static BodyTraits Body(BodyFrame? frame = null)
    {
        BodyFrame key = frame ?? Anchor;
        lock (Known)
        {
            if (!Known.TryGetValue(key, out BodyTraits d))
            {
                if (Known.Count > 64) Known.Clear();
                d = Derive(key);
                Known[key] = d;
            }
            return d;
        }
    }

    // A number as JavaScript writes it into a string, for the sizes a frame has.
    static string Str(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Inches as feet and inches: 77 is 6'5".</summary>
    public static string FeetIn(double inches) => $"{Str(Math.Floor(inches / 12))}'{Str(Round(inches % 12))}\"";

    /// <summary>For people: 6'5", +3 in wingspan, 210 lb.</summary>
    public static string Describe(BodyFrame f) =>
        $"{FeetIn(f.H)}, {(f.W - f.H >= 0 ? "+" : "−")}{Str(Math.Abs(f.W - f.H))} in wingspan, {Str(f.Lb)} lb";
}
