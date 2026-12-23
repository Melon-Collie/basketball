namespace Basketball.Sim.Tests;

/// <summary>
/// Games with several players, set up and scripted in one "scene": the floor as team 0's basket sees it when team 0
/// attacks the near basket. Turned, the same scene is laid out the other way round on the court (team 0 attacking the
/// far basket and team 1 the near one), which has to be the same game turned round.
/// </summary>
internal sealed class Scene
{
    public readonly Court Court = Court.Full();
    public readonly bool Turned;
    public Scene(bool turned = false) { Turned = turned; }

    /// <summary>A spot or a direction of the scene, on the court, and back.</summary>
    public Vec2 P(Vec2 s) => Turned ? new Vec2(Court.Width - s.X, Court.Length - s.Y) : s;
    public Vec2 P(double x, double y) => P(new Vec2(x, y));
    public Vec2 D(Vec2 d) => Turned ? new Vec2(-d.X, -d.Y) : d;
    public Vec2 D(double x, double y) => D(new Vec2(x, y));
    /// <summary>The rim team 0 attacks, and the one team 1 attacks, in the scene.</summary>
    public static readonly Vec2 Rim0 = new(25, 5.25), Rim1 = new(25, 94 - 5.25);

    /// <summary>A game with these players: (team, where in the scene). The first has the ball, in a triple threat if asked.</summary>
    public Game New(int seed, bool triple, params (int Team, double X, double Y)[] players) => New(seed, triple, 0, null, players);
    public Game New(int seed, bool triple, int ballTo, BodyFrame?[]? frames, params (int Team, double X, double Y)[] players)
    {
        var list = new List<PlayerSetup>();
        for (int i = 0; i < players.Length; i++)
            list.Add(new PlayerSetup(players[i].Team, P(players[i].X, players[i].Y), frames?[i]) { TripleThreat = triple && i == ballTo });
        return new Game(new GameOptions { Seed = seed, Court = Court, Players = list, Attacks = Turned ? new[] { 1, 0 } : new[] { 0, 1 }, BallTo = ballTo });
    }

    /// <summary>An input written in the scene, as the court has it.</summary>
    public PlayerInput In(Vec2 cursor, Vec2 move = default, bool shoot = false, bool gather = false, bool body = false, bool pass = false, Vec2? aim = null, bool look = false) =>
        new() { Cursor = P(cursor), Move = D(move), Shoot = shoot, Gather = gather, Body = body, Pass = pass, PassAim = aim is Vec2 a ? D(a) : null, Look = look };

    /// <summary>Where a player is, in the scene.</summary>
    public Vec2 At(Player p) => P(p.Position);
    public Vec3? Ball(Game g) => g.BallPosition is Vec3 b ? new Vec3(P(new Vec2(b.X, b.Y)).X, P(new Vec2(b.X, b.Y)).Y, b.Z) : null;

    public static double Dist(Vec2 a, Vec2 b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    public static Vec2 Toward(Vec2 from, Vec2 to) { double d = Dist(from, to); return d < 1e-9 ? Vec2.Zero : new Vec2((to.X - from.X) / d, (to.Y - from.Y) / d); }
}
