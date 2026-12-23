namespace Basketball.Sim;

/// <summary>
/// Settings, the same for every player (the params of sim/game.js, with its defaults). None of them is a rating:
/// each is the thing itself, in its own units.
/// </summary>
public sealed class Settings
{
    /// <summary>
    /// The shot lab: no live ball off a shot. The ball comes back to the shooter once the shot is decided, whatever it
    /// did, and its flight is followed only for two bounces. A game with one player starts as the lab; a game with
    /// more does not (GameOptions.Lab says otherwise).
    /// </summary>
    public bool Lab;
    /// <summary>ms of timing error that cost nothing.</summary>
    public double TAssist = 15;
    /// <summary>%: how much a perfect release tightens the shooter's own scatter.</summary>
    public double Bonus = 30;
    /// <summary>%: aim help. This share of the cursor's angle off the rim is taken away.</summary>
    public double AAssist = 40;
    /// <summary>How far momentum along the shot line moves the release line, as a multiple.</summary>
    public double Drift = 0;
    /// <summary>in of scatter that moving at 5 ft/s in the air adds to a jumper (a fadeaway's speed).</summary>
    public double FadeIn = 2;
    /// <summary>ft/s: the speed a layup can be taken at under control, for the anchor (a body's share of top speed scales it).</summary>
    public double LayupSpeed = 11.4;

    // The defenders' AI, which is not here yet, reads most of these. React is also how soon after a pass is thrown an
    // opponent can catch it rather than only get in its way; PassAssist is used as it says.
    /// <summary>ms: how old the on-ball AI's picture of the handler is.</summary>
    public double ReadMs = 260;
    /// <summary>The AI's reach: how long a dribble must have been left open (s), the wait before another (s), and the share of its chances it goes for.</summary>
    public double ReachWait = 1.8, ReachEvery = 3, Gamble = 0.5;
    /// <summary>The AI's help (%), its cushion (ft), and how late it sees a shot (ms).</summary>
    public double StepUp = 50, Sag = 4.5, React = 250;
    /// <summary>%: how hard a pass is pulled toward the teammate.</summary>
    public double PassAssist = 50;
    /// <summary>ms: how far off the AI's own release is.</summary>
    public double AiMs = 30;
}
