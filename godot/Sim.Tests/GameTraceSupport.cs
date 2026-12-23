using System.Globalization;
using System.Text.Json;

namespace Basketball.Sim.Tests;

/// <summary>
/// Reading the traces of whole games that tools/export-traces-game.js writes from the JavaScript (game-*.json), and
/// playing their inputs through the C# game. The format is described at the top of that script.
/// </summary>
internal static class GameTrace
{
    public static readonly string[] Files = { "game-jumpers.json", "game-drives.json", "game-dribble.json", "game-gather.json", "game-post.json", "game-bodies.json", "game-random.json" };

    /// <summary>
    /// How far a number may be from the JavaScript's, absolutely or as a share of it. As written, the port agrees
    /// with every trace to the last bit (set this to 0 and they still pass); the room is so that a change which
    /// reorders a sum is told apart from one that changes the game.
    /// </summary>
    public const double Tolerance = 1e-9;

    // GAME_TRACES names another folder of traces: one written with STRIDE=1, to find the first tick a game parts on.
    static string Dir => Environment.GetEnvironmentVariable("GAME_TRACES") is { Length: > 0 } d ? d : Path.Combine(AppContext.BaseDirectory, "Traces");

    static readonly Dictionary<string, JsonElement> Loaded = new();
    public static JsonElement Load(string file)
    {
        lock (Loaded)
        {
            if (!Loaded.TryGetValue(file, out JsonElement e))
            {
                using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Dir, file)));
                Loaded[file] = e = doc.RootElement.Clone();
            }
            return e;
        }
    }

    public static IEnumerable<object[]> All()
    {
        foreach (string file in Files)
        {
            int i = 0;
            foreach (JsonElement s in Load(file).GetProperty("scenarios").EnumerateArray()) yield return new object[] { file, i++, s.GetProperty("name").GetString()! };
        }
    }

    /// <summary>One segment of input: see the script.</summary>
    public readonly record struct Seg(int N, double Mx, double My, bool Rel, double X0, double Y0, double X1, double Y1, int Bits);

    public sealed class Scenario
    {
        public required string Name;
        public required JsonElement Json;
        public int Seed, Stride, SStride, PStride, Ticks;
        public BodyFrame? Frame;
        public Vec2 Start;
        public bool Triple, Keys;
        public required List<Seg> Segs;

        /// <summary>The settings the scenario changed, written over a game's.</summary>
        public void Apply(Settings s)
        {
            foreach (JsonProperty p in Json.GetProperty("params").EnumerateObject())
            {
                double v = p.Value.GetDouble();
                switch (p.Name)
                {
                    case "drift": s.Drift = v; break;
                    case "tAssist": s.TAssist = v; break;
                    case "aAssist": s.AAssist = v; break;
                    case "bonus": s.Bonus = v; break;
                    case "fadeIn": s.FadeIn = v; break;
                    case "layupSpeed": s.LayupSpeed = v; break;
                    default: throw new InvalidOperationException($"{Name}: no setting {p.Name}");
                }
            }
        }

        /// <summary>The same game the JavaScript played, on this court, with the handler (team 0) attacking this basket.</summary>
        public Game NewGame(Court court, int basket = 0, IEnumerable<PlayerSetup>? others = null)
        {
            Basket b = court.Baskets[basket];
            var players = new List<PlayerSetup> { new(0, b.ToCourt(Start), Frame) { TripleThreat = Triple } };
            if (others is not null) players.AddRange(others);
            var attacks = new int[Math.Max(2, players.Max(p => p.Team) + 1)];
            Array.Fill(attacks, basket);
            var g = new Game(new GameOptions { Seed = Seed, Court = court, Players = players, Attacks = attacks });
            Apply(g.Settings);
            return g;
        }

        /// <summary>
        /// Every tick's input for the handler, as their own basket sees it (which on the half court is the court).
        /// A cursor given from the handler's center is placed from where `me` is as the tick begins.
        /// </summary>
        public IEnumerable<(Vec2 Move, Func<Vec2, Vec2> Cursor, bool Shoot, bool Gather, bool Body)> Inputs()
        {
            foreach (Seg s in Segs)
            {
                Vec2 move = new(s.Mx, s.My);
                if (Keys && (s.Mx != 0 || s.My != 0)) { double l = JsMath.Hypot(s.Mx, s.My); move = new Vec2(s.Mx / l, s.My / l); }   // a key held: that way, all the way
                for (int k = 0; k < s.N; k++)
                {
                    double t = (k + 1) / (double)s.N, x = s.X0 + (s.X1 - s.X0) * t, y = s.Y0 + (s.Y1 - s.Y0) * t;
                    yield return (move, s.Rel ? me => new Vec2(me.X + x, me.Y + y) : _ => new Vec2(x, y), (s.Bits & 1) != 0, (s.Bits & 2) != 0, (s.Bits & 4) != 0);
                }
            }
        }

        /// <summary>
        /// Play the whole scenario for player 0 of each game, whose inputs are turned into the court's view through
        /// their basket; any other players get no input. The games are stepped together, and after(tick) is called
        /// once each tick has been stepped in all of them.
        /// </summary>
        public void Play(Action<int> after, params Game[] games) => Play(after, Vec2.Zero, games);

        /// <summary>The same, with every cursor moved by `nudge`.</summary>
        public void Play(Action<int> after, Vec2 nudge, params Game[] games)
        {
            var inputs = games.Select(g => new PlayerInput[g.Players.Count]).ToArray();
            int tick = 0;
            foreach (var (move, cursor, shoot, gather, body) in Inputs())
            {
                for (int i = 0; i < games.Length; i++)
                {
                    Player me = games[i].Players[0];
                    Basket b = me.Basket;
                    inputs[i][0] = new PlayerInput { Move = b.DirToCourt(move), Cursor = b.ToCourt(cursor(me.Local) + nudge), Shoot = shoot, Gather = gather, Body = body };
                    games[i].Step(inputs[i]);
                }
                after(++tick);
            }
        }
        public void Play(Game g, Action<int> after) => Play(after, g);
    }

    public static Scenario Read(string file, int index)
    {
        JsonElement s = Load(file).GetProperty("scenarios")[index];
        JsonElement fr = s.GetProperty("frame"), st = s.GetProperty("start");
        return new Scenario
        {
            Name = s.GetProperty("name").GetString()!, Json = s, Seed = s.GetProperty("seed").GetInt32(), Stride = s.GetProperty("stride").GetInt32(),
            SStride = s.GetProperty("sstride").GetInt32(), PStride = s.GetProperty("pstride").GetInt32(), Ticks = s.GetProperty("ticks").GetInt32(),
            Frame = fr.ValueKind == JsonValueKind.Array ? new BodyFrame(fr[0].GetDouble(), fr[1].GetDouble(), fr[2].GetDouble()) : null,
            Start = new Vec2(st[0].GetDouble(), st[1].GetDouble()), Triple = s.GetProperty("triple").GetBoolean(), Keys = s.GetProperty("keys").GetBoolean(),
            Segs = s.GetProperty("segs").EnumerateArray().Select(a => new Seg(a[0].GetInt32(), a[1].GetDouble(), a[2].GetDouble(), a[3].GetInt32() != 0,
                a[4].GetDouble(), a[5].GetDouble(), a[6].GetDouble(), a[7].GetDouble(), a[8].GetInt32())).ToList(),
        };
    }

    /// <summary>A run-length list [value, count, value, count ...] written out in full.</summary>
    public static List<JsonElement> Unpack(JsonElement runs)
    {
        var list = new List<JsonElement>();
        for (int i = 0; i < runs.GetArrayLength(); i += 2) { JsonElement v = runs[i]; for (int n = runs[i + 1].GetInt32(); n > 0; n--) list.Add(v); }
        return list;
    }

    /// <summary>A value as the JavaScript would write it, for comparing what is not a measurement: words, counts, yes and no.</summary>
    public static string Word(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString()!, JsonValueKind.True => "true", JsonValueKind.False => "false", JsonValueKind.Null => "null", _ => e.GetRawText(),
    };
    public static string Word(object? v) => v switch
    {
        null => "null", bool b => b ? "true" : "false", string s => s, int i => i.ToString(CultureInfo.InvariantCulture),
        _ => throw new InvalidOperationException($"not a word: {v}"),
    };

    public static bool Same(double want, double got)
    {
        if (want == got) return true;
        double err = Math.Abs(want - got);
        return err <= Tolerance || err <= Tolerance * Math.Max(Math.Abs(want), Math.Abs(got));
    }

    // ---------- What is read off a game: the same things, in the same order, as the script reads off the JavaScript's ----------

    public static string Kind(ShotKind k) => k switch { ShotKind.Floater => "floater", ShotKind.Layup => "layup", _ => "jumper" };
    public static string Type(ShotType k) => k switch { ShotType.Floater => "floater", ShotType.Layup => "layup", ShotType.Dunk => "dunk", _ => "jumper" };
    public static string Phase(BallPhase p) => p switch { BallPhase.Path => "path", BallPhase.Flight => "flight", BallPhase.Bounce => "bounce", _ => "drop" };

    public static object?[] Discrete(Game g)
    {
        Player p = g.Players[0];
        Gather hold = p.Hold; ShotState shot = p.Shot; Dribble drib = p.Drib; ShotStats s = p.Stats;
        BallFlight? b = g.Ball.Flight;
        return new object?[]
        {
            hold.State switch { HoldState.Steps => "steps", HoldState.Pivot => "pivot", _ => "none" }, hold.Step,
            shot.State switch { ShotPhase.Shooting => "shooting", ShotPhase.Flight => "flight", _ => "idle" }, Kind(shot.Kind), shot.Finish, shot.Quick, shot.Note,
            drib.Side, drib.Crossing, drib.Post, drib.Spin, p.LastMove,
            b is null ? "" : Phase(b.Phase) + (b.Announced ? "+" : ""),
            string.Join("|", g.Effects.Select(o => o.Kind == FxKind.Ring ? "(ring)" : o.Text + (o.At is null ? "" : "@"))),
            string.Join(",", new[] { s.Fga, s.Fgm, s.A3, s.M3, s.Ar, s.Mr, s.Af, s.Mf, s.Pts, s.To }), g.Random.State,
            hold.Live, hold.FreeSide, hold.FirstFoot, hold.Prints.Count, hold.Stopping, p.Up >= 0, p.Land > 0, p.Carry is not null, p.Flash is not null,
        };
    }

    public static double?[] Doubles(Game g)
    {
        Player p = g.Players[0];
        Gather hold = p.Hold; ShotState shot = p.Shot; Dribble drib = p.Drib;
        return new double?[]
        {
            p.Local.X, p.Local.Y, p.LocalVelocity.X, p.LocalVelocity.Y, p.H, p.Up, shot.T, shot.Line, shot.Avx, shot.Avy, shot.Turned, shot.FaceA,
            drib.From.X, drib.From.Y, drib.To.X, drib.To.Y, drib.FaceA, p.Carry?.X, p.Carry?.Y,
            hold.T, hold.Speed, hold.Euro, hold.Ext, hold.LandedT, hold.FakeT, hold.Dir.X, hold.Dir.Y, hold.StepDir.X, hold.StepDir.Y, hold.To.X, hold.To.Y, hold.Face.X, hold.Face.Y,
            hold.Pivot?.X, hold.Pivot?.Y, hold.Free?.X, hold.Free?.Y,
        };
    }

    public static double?[] Slower(Game g)
    {
        Player p = g.Players[0];
        ShotState shot = p.Shot; Dribble drib = p.Drib;
        Vec3? ball = g.BallPosition;
        if (g.Ball.Flight is { Phase: BallPhase.Flight }) ball = null;     // the page the JavaScript's reading is taken from does not draw a canned flight
        MeterReading? m = g.Meter(p);
        bool withBall = shot.State == ShotPhase.Idle && g.Handler == p;
        (Vec3 L, Vec3 R)? hands = withBall ? g.Hands(p) : null;
        double? facing = withBall || shot.State == ShotPhase.Shooting ? g.Facing(p) : null;
        return new double?[]
        {
            p.Land, p.Lift, shot.Cooldown, drib.Phase, drib.Period, drib.Top, drib.Hold,
            ball?.X, ball?.Y, ball?.Z, hands?.L.X, hands?.L.Y, hands?.R.X, hands?.R.Y, facing,
            m?.Line, m?.Near, m?.T, m?.Fade, m?.Error, g.Effects.Count > 0 ? g.Effects[0].Age : null, g.SimT,
        };
    }

    public static object?[] Preview(Game g)
    {
        ShotPreview v = g.Preview(g.Players[0]);
        return new object?[]
        {
            Type(v.Kind), v.Hook, v.Turnaround, v.Near, v.Quick, v.Line, v.Shift, v.Fade, v.Clean, v.Air, v.Three, v.Dist, v.Contest.C,
            v.Spread.Lat, v.Spread.Dep, v.Spread.Own, v.Spread.Placement, v.Spread.Moved, v.Spread.Defense, v.Spread.Limit,
        };
    }
}
