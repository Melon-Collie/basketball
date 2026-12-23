using Basketball.Input;
using Basketball.Sim;
using Basketball.View;
using Godot;

namespace Basketball;

/// <summary>
/// The game on screen. It owns one simulated game, turns what the controller (or the mouse and keys) is doing into
/// that game's input 120 times a second, and each frame draws where everything is. Nothing about how basketball
/// works is in here: that is all in the sim.
/// </summary>
public partial class GameView : Node3D
{
    // How far from the body a full push of the right stick puts the cursor, in feet: with the ball on the floor
    // (where the ball is out furthest, and fastest, at 10), and in the air on a finish (past where it goes up into a
    // shooting form).
    const double HandRange = 10, AirRange = 3.6;

    static readonly Color[] Kits = { new("E8792B"), new("7B5CC4") };

    Game _game = null!;
    readonly List<PlayerView> _figures = new();
    readonly PadReader _pad = new();
    MeshInstance3D _ball = null!;
    CameraRig _camera = null!;
    MeterHud _meter = null!;
    TextHud _texts = null!;
    Label _info = null!;
    int _me;                    // the player this screen controls
    bool _padInUse;             // whichever of the controller and the mouse and keys was used last is the one read
    Vector2 _mouseSeen;
    int _seed = 1;

    public override void _Ready()
    {
        AddChild(new CourtView());
        AddChild(new HoopView());
        AddChild(new HoopView { FarEnd = true });
        AddChild(new DirectionalLight3D { Rotation = new Vector3(Mathf.DegToRad(-58), Mathf.DegToRad(28), 0), ShadowEnabled = true, LightEnergy = 0.9f });
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("10161D"),
                AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("DDE6F0"), AmbientLightEnergy = 0.35f,
                TonemapMode = Godot.Environment.ToneMapper.Filmic,
            },
        });
        _ball = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = Units.M(0.39), Height = Units.M(0.78) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("D9661F"), Roughness = 0.7f },
        };
        AddChild(_ball);
        _camera = new CameraRig();
        AddChild(_camera);
        var hud = new CanvasLayer();
        AddChild(hud);
        _meter = new MeterHud(); hud.AddChild(_meter);
        _texts = new TextHud(); hud.AddChild(_texts);
        _info = new Label { Position = new Vector2(16, 12) };
        _info.AddThemeFontSizeOverride("font_size", 15);
        _info.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.7f));
        _info.AddThemeConstantOverride("outline_size", 4);
        hud.AddChild(_info);
        NewGame();
        var args = OS.GetCmdlineUserArgs();
        _demo = args.Contains("--demo");
        _demoKind = args.FirstOrDefault(a => a is "layup" or "floater") ?? "";
    }

    /// <summary>A fresh game: for now one player alone with the ball, shooting at the near basket.</summary>
    void NewGame()
    {
        foreach (var f in _figures) f.QueueFree();
        _figures.Clear();
        _game = new Game(new GameOptions { Seed = _seed++, Court = Court.Full(), Players = new[] { new PlayerSetup(0, new Vec2(25, 26), null) } });
        foreach (var p in _game.Players)
        {
            var f = new PlayerView { Kit = Kits[p.Team % Kits.Length] };
            AddChild(f); _figures.Add(f);
        }
        _me = 0;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        // the mouse and keys take over when they are really used, and the controller when it is
        if (e is InputEventKey { Pressed: true } or InputEventMouseButton { Pressed: true }) _padInUse = false;
        if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.N) NewGame();
            if (key.Keycode == Key.C) NextCamera();
            if (key.Keycode == Key.Escape) GetTree().Quit();
        }
        if (e is InputEventJoypadMotion motion && Math.Abs(motion.AxisValue) > 0.5f) _pad.Device = motion.Device;
        if (e is InputEventJoypadButton { Pressed: true } button)
        {
            _pad.Device = button.Device;                             // the controller in use is the one a button was pressed on
            if (button.ButtonIndex == JoyButton.Start) NewGame();
            if (button.ButtonIndex == JoyButton.Y) NextCamera();
        }
    }

    void NextCamera() => _camera.View = _camera.View == CameraRig.Mode.Tilted ? CameraRig.Mode.Behind : CameraRig.Mode.Tilted;

    public override void _PhysicsProcess(double delta)
    {
        _pad.Poll();
        if (_pad.Connected && (_pad.Left.Length() > 0.4f || _pad.Right.Length() > 0.4f || _pad.Shoot || _pad.Pass || _pad.Gather || _pad.Body)) _padInUse = true;
        var mouse = GetViewport().GetMousePosition();
        if (mouse.DistanceTo(_mouseSeen) > 3) { if (_mouseSeen != Vector2.Zero) _padInUse = false; _mouseSeen = mouse; }

        Span<PlayerInput> inputs = stackalloc PlayerInput[_game.Players.Count];
        inputs[_me] = _demo ? Demo() : _padInUse ? FromPad() : FromMouseAndKeys();
        _game.Step(inputs);
    }

    /// <summary>A stick, which reports x to the right and y down the screen, as a direction on the court.</summary>
    Vec2 OnCourt(Vector2 stick)
    {
        var (fx, fy) = _camera.Forward; var (rx, ry) = _camera.Right;
        return new Vec2(rx * stick.X - fx * stick.Y, ry * stick.X - fy * stick.Y);
    }

    /// <summary>
    /// The controller's input. The right stick is made into a cursor, a spot near the body, because a cursor is what
    /// the game reads a hand from. From range the cursor goes on the rim: a jumper is timed, not aimed.
    /// </summary>
    PlayerInput FromPad()
    {
        var me = _game.Players[_me];
        Vec2 move = OnCourt(_pad.Left), hand = OnCourt(_pad.Right), rim = me.Basket.Rim;
        Vec2 cursor;
        if (_game.Meter(me) is { Up: true } m)
            cursor = m.Near >= 1 && hand.Length > 0 ? me.Position + hand * AirRange : rim;   // a finish: the stick is the ball; at rest it goes up at the rim
        else cursor = me.Position + hand * HandRange;                                         // the ball hand: at rest the ball is in tight
        return new PlayerInput { Move = move, Cursor = cursor, PassAim = hand, Look = hand.Length > 0, Shoot = _pad.Shoot, Gather = _pad.Gather, Body = _pad.Body, Pass = _pad.Pass };
    }

    /// <summary>The mouse and keys, as the prototype had them: WASD in the camera's directions, the cursor where the mouse points on the floor.</summary>
    PlayerInput FromMouseAndKeys()
    {
        var keys = new Vector2((Godot.Input.IsKeyPressed(Key.D) ? 1 : 0) - (Godot.Input.IsKeyPressed(Key.A) ? 1 : 0), (Godot.Input.IsKeyPressed(Key.S) ? 1 : 0) - (Godot.Input.IsKeyPressed(Key.W) ? 1 : 0));
        var move = OnCourt(keys); if (move.Length > 0) move /= move.Length;
        var me = _game.Players[_me];
        var cursor = me.Position;
        Vector3 from = _camera.ProjectRayOrigin(_mouseSeen), dir = _camera.ProjectRayNormal(_mouseSeen);
        if (dir.Y < -1e-4f) { var hit = from + dir * (-from.Y / dir.Y); cursor = new Vec2(hit.X / Units.Metre, hit.Z / Units.Metre); }
        return new PlayerInput
        {
            Move = move, Cursor = cursor,
            Shoot = Godot.Input.IsMouseButtonPressed(MouseButton.Left), Pass = Godot.Input.IsMouseButtonPressed(MouseButton.Right),
            Gather = Godot.Input.IsKeyPressed(Key.Shift), Body = Godot.Input.IsKeyPressed(Key.Space),
        };
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var me = _game.Players[_me];
        _camera.Follow(me.Position.X, me.Position.Y, me.Basket.Rim.X, me.Basket.Rim.Y, dt);
        for (var i = 0; i < _figures.Count; i++)
        {
            var p = _game.Players[i];
            var (left, right) = _game.Hands(p);
            _figures[i].Pose(p.Position.X, p.Position.Y, p.FeetOffFloor, _game.Facing(p), p.Height, 1, p.Arm, (left.X, left.Y, left.Z), (right.X, right.Y, right.Z), dt);
        }
        _ball.Visible = _game.BallPosition is not null;
        if (_game.BallPosition is { } b) _ball.Position = Units.World(b.X, b.Y, Math.Max(0.39, b.Z));

        MeterHud.Reading? reading = null;
        if (_game.Meter(me) is { } r)
            reading = new MeterHud.Reading { Up = r.Up, Line = r.Line, Perfect = r.Perfect, Assist = r.Assist, Near = r.Near, Load = r.Load, Top = r.Top, Max = r.Max, T = r.T, Error = r.Error, Fade = r.Fade };
        _meter.Show(reading, _camera.UnprojectPosition(Units.World(me.Position.X, me.Position.Y, 4.5)));
        _texts.Show(_game.Texts.Select(t => (t.Text, (float)t.Age, _camera.UnprojectPosition(t.At is { } at ? Units.World(at.X, at.Y, 8.5) : Units.World(me.Basket.Rim.X, me.Basket.Rim.Y, 13)))).ToList());

        string device = _padInUse ? $"Controller: {Godot.Input.GetJoyName(_pad.Device)}" : _pad.Connected ? "Mouse and keys (a controller is connected: use it to switch)" : "Mouse and keys (no controller found)";
        string last = _game.LastShot is { } s ? $"{s.Big}: {s.Sub}" : "";
        _info.Text = $"{device}\n" +
                     (_padInUse ? "Left stick move · Right stick ball hand · RT jump, let go to shoot · LB dribble / gather · LT post · Y camera · Start new game"
                                : "WASD move · Mouse ball hand and aim · Left button jump, let go to shoot · Shift dribble / gather · Space post · C camera · N new game") +
                     $"\n{_game.LastMove}   {last}";
    }

    // ---------- A scripted run, for looking at the game from a script ----------
    // `-- --demo` plays a fixed few seconds with no one at the controls (a dribble toward the rim with the ball held
    // out to the right, then a jump shot let go at the top), saves pictures along the way and quits.
    bool _demo;
    static readonly int[] DemoPictures = { 110, 205, 250, 330 };
    string _demoKind = "";

    PlayerInput Demo()
    {
        var me = _game.Players[_me];
        int t = _game.Tick;
        if (DemoPictures.Contains(t)) Picture(t);
        if (t > DemoPictures[^1] + 20) GetTree().Quit();
        var rim = me.Basket.Rim;
        bool up = _game.Meter(me) is { Up: true };
        switch (_demoKind)
        {
            case "layup":   // run at the rim and go up off the drive with the ball taken out to the left of the screen
                if (t < 165) return new PlayerInput { Move = new Vec2(0, -1), Cursor = me.Position + new Vec2(6, 0) };
                return new PlayerInput { Move = new Vec2(0, -1), Cursor = up ? me.Position + new Vec2(-3, -1) : me.Position, Shoot = t < 165 + 75 };
            case "floater": // the same run, gone up from further out
                if (t < 120) return new PlayerInput { Move = new Vec2(0, -1), Cursor = me.Position + new Vec2(6, 0) };
                return new PlayerInput { Move = new Vec2(0, -1), Cursor = up ? rim : me.Position, Shoot = t < 120 + 90 };
        }
        if (t < 150) return new PlayerInput { Move = new Vec2(0, -0.6), Cursor = me.Position + new Vec2(6, 0) };
        return new PlayerInput { Cursor = up ? rim : me.Position, Shoot = t >= 170 && t < 170 + 62 };
    }

    void Picture(int tick)
    {
        RenderingServer.FramePostDraw += Save;
        void Save()
        {
            RenderingServer.FramePostDraw -= Save;
            GetViewport().GetTexture().GetImage().SavePng($"user://demo-{_demoKind}{tick}.png");
            GD.Print($"tick {tick}: {_game.Players[_me].Shot.Kind} fin {_game.Players[_me].Shot.Finish} q {_game.Players[_me].Shot.Quick} {_game.Players[_me].Shot.State} | {_game.LastMove} | {(_game.LastShot is { } s ? $"{s.Big}: {s.Sub}, {s.E:0} ms off" : "no shot yet")} | at {_game.Players[_me].Position}");
        }
    }
}

/// <summary>The game's floating words (Pump fake, Swish, Travelling), drawn over the scene where they happened, rising as they fade.</summary>
public partial class TextHud : Control
{
    List<(string Text, float Age, Vector2 At)> _items = new();

    public TextHud() { MouseFilter = MouseFilterEnum.Ignore; SetAnchorsPreset(LayoutPreset.FullRect); }

    public void Show(List<(string Text, float Age, Vector2 At)> items) { _items = items; QueueRedraw(); }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        foreach (var (text, age, at) in _items)
        {
            float a = Mathf.Clamp(1 - age / 1.1f, 0, 1);
            var size = font.GetStringSize(text, HorizontalAlignment.Left, -1, 22);
            var p = new Vector2(at.X - size.X / 2, at.Y - age * 14);
            DrawStringOutline(font, p, text, HorizontalAlignment.Left, -1, 22, 5, new Color(0, 0, 0, 0.55f * a));
            DrawString(font, p, text, HorizontalAlignment.Left, -1, 22, new Color(1, 1, 1, a));
        }
    }
}
