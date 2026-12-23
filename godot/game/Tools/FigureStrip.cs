using Basketball.Sim;
using Basketball.View;
using Basketball.View.Figure;
using Godot;

namespace Basketball.Tools;

/// <summary>
/// Renders a figure in motion as a sheet of frames, so a movement can be looked at without playing the game: a
/// held pose cannot show a stride. Each scenario is a short script of inputs played through the real game; the sheet
/// is eight moments across and three views down (three-quarter front, side, behind).
///
///   tools/render-strip.sh [names...]      writes godot/.preview/strips/&lt;name&gt;.png
///
/// It needs a real window to draw in (under xvfb where there is no screen): --headless draws nothing.
/// </summary>
public partial class FigureStrip : Node3D
{
    const int Frames = 8, Views = 3;
    const float Dt = 1f / 120;

    /// <summary>One movement to render: who is in the game, which player is watched, the input at each tick, and which ticks to show.</summary>
    record Scenario(string Name, int Players, int Watch, int Warm, int Every, Func<Game, Player, int, PlayerInput> Input);

    static readonly Scenario[] All =
    {
        new("stand", 1, 0, 60, 12, (g, p, t) => new PlayerInput { Cursor = p.Position + new Vec2(4, 0) }),
        new("run", 1, 0, 70, 5, (g, p, t) => new PlayerInput { Move = new Vec2(0.25, -1), Cursor = p.Position + new Vec2(6, 0) }),
        new("start-stop", 1, 0, 20, 10, (g, p, t) => new PlayerInput { Move = t < 55 ? new Vec2(1, 0) : default, Cursor = p.Position + new Vec2(0, -5) }),
        new("jumper", 1, 0, 40, 10, (g, p, t) => new PlayerInput { Cursor = Up(g, p) ? p.Basket.Rim : p.Position, Shoot = t >= 45 && t < 45 + 62 }),
        new("floater", 1, 0, 118, 9, (g, p, t) => new PlayerInput { Move = new Vec2(0, -1), Cursor = Up(g, p) ? p.Basket.Rim : p.Position + new Vec2(6, 0), Shoot = t >= 120 && t < 120 + 45 }),
        new("layup", 1, 0, 163, 9, (g, p, t) => new PlayerInput { Move = new Vec2(0, -1), Cursor = Up(g, p) ? p.Position + new Vec2(-3, -1) : p.Position + new Vec2(6, 0), Shoot = t >= 165 && t < 165 + 60 }),
        new("pivot", 1, 0, 30, 12, (g, p, t) => new PlayerInput { Gather = t is >= 10 and < 14, Move = t > 40 ? new Vec2(Math.Cos(t / 30.0), Math.Sin(t / 30.0)) : default, Cursor = p.Position + new Vec2(3 * Math.Cos(t / 30.0), -3) }),
        new("slide", 2, 1, 30, 6, (g, p, t) => new PlayerInput { Move = new Vec2(t % 160 < 80 ? 1 : -1, 0), Cursor = p.Position }),
        new("contest", 2, 1, 20, 8, (g, p, t) => new PlayerInput { Cursor = p.Position, Shoot = t is >= 30 and < 40 }),
    };

    static bool Up(Game g, Player p) => g.Meter(p) is { Up: true };

    readonly List<Scenario> _todo = new();
    readonly List<Image> _images = new();
    Game _game = null!;
    readonly List<PlayerFigure> _figures = new();
    MeshInstance3D _ball = null!;
    BallView _ballView = new();
    Camera3D _camera = null!;
    int _index, _frame, _view, _tick, _tile = 300, _wait;
    bool _grab;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        foreach (var a in args) if (a.StartsWith("--tile=")) _tile = int.Parse(a[7..]);
        var names = args.Where(a => !a.StartsWith("--")).ToList();
        _todo.AddRange(All.Where(s => names.Count == 0 || names.Contains(s.Name)));
        GetWindow().Size = new Vector2I(_tile, _tile);
        AddChild(new DirectionalLight3D { Rotation = new Vector3(Mathf.DegToRad(-42), Mathf.DegToRad(35), 0), LightEnergy = 1.1f, ShadowEnabled = true });
        AddChild(new DirectionalLight3D { Rotation = new Vector3(Mathf.DegToRad(-15), Mathf.DegToRad(-140), 0), LightEnergy = 0.4f });
        AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0.10f, 0.11f, 0.14f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.3f,
        } });
        AddChild(new CourtView());
        AddChild(new HoopView());
        _ball = new MeshInstance3D { Mesh = new SphereMesh { Radius = Units.M(0.39), Height = Units.M(0.78) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("D9661F") } };
        AddChild(_ball);
        _camera = new Camera3D { Fov = 38 };
        AddChild(_camera);
        if (_todo.Count == 0) { GD.Print("no such scenario; there are: ", string.Join(", ", All.Select(s => s.Name))); GetTree().Quit(); return; }
        Begin();
    }

    void Begin()
    {
        foreach (var f in _figures) f.QueueFree();
        _figures.Clear(); _images.Clear(); _ballView = new(); _frame = 0; _view = 0; _tick = 0;
        var sc = _todo[_index];
        var setups = new List<PlayerSetup> { new(0, new Vec2(25, 26), null) };
        if (sc.Players > 1) setups.Add(new PlayerSetup(1, new Vec2(25, 22), null));
        _game = new Game(new GameOptions { Seed = 3, Court = Court.Full(), Players = setups });
        Color[] kits = { new("E8792B"), new("7B5CC4") };
        foreach (var p in _game.Players) { var f = new PlayerFigure { Kit = kits[p.Team] }; AddChild(f); _figures.Add(f); }
        Play(sc.Warm);
    }

    /// <summary>Plays the game on so many ticks, moving the figures at every one, as they would be on screen.</summary>
    void Play(int ticks)
    {
        var sc = _todo[_index];
        Span<PlayerInput> inputs = stackalloc PlayerInput[_game.Players.Count];
        for (var k = 0; k < ticks; k++)
        {
            inputs.Clear();
            inputs[sc.Watch] = sc.Input(_game, _game.Players[sc.Watch], _tick);
            _game.Step(inputs);
            _tick++;
            _ballView.Tick(_game, Dt);
            for (var i = 0; i < _figures.Count; i++) _figures[i].Pose(FigureDriver.Read(_game, _game.Players[i], _ballView), Dt);
        }
        if (_ballView.Drawn(_game) is { } b) _ball.Position = Units.World(b.X, b.Y, b.Z);
    }

    public override void _Process(double delta)
    {
        if (_index >= _todo.Count) return;
        if (_wait > 0) { _wait--; return; }
        // what can be read back is the frame last shown, so a picture is taken the frame after the camera moved
        if (_grab) { _grab = false; _images.Add(GetViewport().GetTexture().GetImage()); }
        var sc = _todo[_index];
        if (_view == 0)
        {
            if (_frame >= Frames) { Save(); _index++; if (_index >= _todo.Count) GetTree().Quit(); else Begin(); return; }
            if (_frame > 0) Play(sc.Every);
            _frame++;
        }
        var p = _game.Players[sc.Watch];
        float a = (float)_game.Facing(p) + new[] { 0.6f, Mathf.Pi / 2, Mathf.Pi }[_view];
        var at = Units.World(p.Position.X, p.Position.Y, 3.6 + p.FeetOffFloor * 0.6);
        _camera.Position = at + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * Units.M(15) + Vector3.Up * Units.M(1.5);
        _camera.LookAt(at, Vector3.Up);
        _view = (_view + 1) % Views;
        _grab = true; _wait = 1;
    }

    void Save()
    {
        var sheet = Image.CreateEmpty(_tile * Frames, _tile * Views, false, Image.Format.Rgba8);
        for (var i = 0; i < _images.Count; i++)
        {
            var img = _images[i]; img.Convert(Image.Format.Rgba8);
            sheet.BlitRect(img, new Rect2I(0, 0, _tile, _tile), new Vector2I(i / Views * _tile, i % Views * _tile));
        }
        string dir = ProjectSettings.GlobalizePath("res://").TrimEnd('/') + "/../.preview/strips";
        DirAccess.MakeDirRecursiveAbsolute(dir);
        sheet.SavePng($"{dir}/{_todo[_index].Name}.png");
        GD.Print($"wrote {_todo[_index].Name}.png");
    }
}
