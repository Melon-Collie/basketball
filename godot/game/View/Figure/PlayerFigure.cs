using Godot;

namespace Basketball.View.Figure;

/// <summary>What a figure is told each frame. Lengths are in feet and spots are on the court, as the game has them.</summary>
public struct FigureState
{
    public double X, Y, Vx, Vy;        // where the body is on the floor, and how fast it is going
    public double Facing;              // the way the chest points: radians on the floor
    public double Lift;                // how far the feet are off the floor
    public double Height, Arm;         // the body's height; shoulder to hand
    public Vec3F Left, Right;          // where each hand is
    public double Crouch;              // 0 standing tall, 1 as low as the legs load for a jump
    public bool Wide;                  // a wide base: guarding, boxing out, screening
    public (double X, double Y)? PlantLeft, PlantRight;   // a foot the game has put down somewhere (a pivot, a step)
    public Vec3F? LookAt;              // what the head turns to
    public bool OnBall;                // the hands are on the ball, so they are exactly where they are said to be
}

public readonly record struct Vec3F(double X, double Y, double Z);

/// <summary>
/// A player built from plain shapes on a set of joints: hips, spine, head, and two-boned arms and legs. Nothing is
/// keyed by hand. The game says where the body and the hands are; the figure works out the rest: it steps its feet
/// to keep up with the body and holds them still on the floor between steps, bends its knees to reach them, leans
/// into speeding up and slowing down, and reaches its arms to the hands, bending at the elbow.
///
/// The hands are the game's truth (the ball is in them), so the body reaches for the hands and never the other way.
/// </summary>
public partial class PlayerFigure : Node3D
{
    const float Ft = Units.Metre;

    readonly StandardMaterial3D _kit = new() { Roughness = 0.85f }, _shorts = new() { Roughness = 0.85f },
        _skin = new() { AlbedoColor = new Color("B98A66"), Roughness = 0.8f }, _shoe = new() { AlbedoColor = new Color("F2F2F2"), Roughness = 0.6f };
    readonly Dictionary<string, MeshInstance3D> _parts = new();

    public Color Kit { set { _kit.AlbedoColor = value; _shorts.AlbedoColor = value.Darkened(0.35f); } }

    // ---------- The moving state ----------
    struct Foot { public Vector3 At, From, To; public bool Swinging; public float T, Dur; }
    readonly Foot[] _feet = new Foot[2];
    Spring _lean, _pelvis;                    // the body's tilt into its acceleration; the hips' height
    readonly Spring[] _hands = new Spring[2];
    Vector3 _vel;
    float _facing, _headYaw;
    bool _placed, _wasUp;

    public override void _Ready()
    {
        Part("torso", new CapsuleMesh { Radius = 0.5f, Height = 2f, RadialSegments = 12, Rings = 4 }, _kit);
        Part("hips", new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 6 }, _shorts);
        Part("neck", Tube(0.5f, 0.5f), _skin);
        Part("head", new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 14, Rings = 8 }, _skin);
        Part("brow", new BoxMesh { Size = Vector3.One }, _shorts);      // a band across the forehead, so the way the head faces can be read
        foreach (var s in new[] { "L", "R" })
        {
            Part("upper" + s, Tube(0.5f, 0.42f), _kit); Part("fore" + s, Tube(0.42f, 0.34f), _skin);
            Part("shoulder" + s, Ball(), _kit); Part("elbow" + s, Ball(), _skin); Part("hand" + s, Ball(), _skin);
            Part("thigh" + s, Tube(0.5f, 0.4f), _shorts); Part("shin" + s, Tube(0.4f, 0.3f), _skin);
            Part("knee" + s, Ball(), _skin); Part("foot" + s, new BoxMesh { Size = Vector3.One }, _shoe);
        }
    }

    static Mesh Ball() => new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 5 };
    // A tube that is 1 long and 1 across at its wider end, to be stretched between two joints. The first number is at the joint it starts from.
    static Mesh Tube(float start, float end) => new CylinderMesh { TopRadius = end, BottomRadius = start, Height = 1, RadialSegments = 10, Rings = 1 };

    void Part(string name, Mesh mesh, Material material)
    {
        var m = new MeshInstance3D { Mesh = mesh, MaterialOverride = material, TopLevel = true };
        AddChild(m); _parts[name] = m;
    }

    /// <summary>Works out the whole body for this frame and puts every part where it goes.</summary>
    public void Pose(in FigureState s, float dt)
    {
        dt = Mathf.Max(dt, 1e-4f);
        float h = (float)s.Height * Ft;
        // The body's measurements, from its height. A leg is hip to ankle; the arm comes from the game, because reach is the game's.
        float hipH = 0.53f * h, shoulderH = 0.815f * h, thigh = 0.245f * h, shin = 0.245f * h, ankle = 0.04f * h;
        float hipHalf = 0.052f * h, shoulderHalf = 0.118f * h, arm = (float)s.Arm * Ft, upper = arm * 0.5f, fore = arm * 0.5f;
        float limb = 0.04f * h;

        var body = Units.World(s.X, s.Y, 0);
        var vel = Units.World(s.Vx, s.Vy, 0);
        bool first = !_placed || (body - _lastBody).Length() > 6 * Ft;      // just made, or moved somewhere in one go
        _facing = first ? (float)s.Facing : Mathf.LerpAngle(_facing, (float)s.Facing, 1 - Mathf.Exp(-dt / 0.05f));
        Vector3 fwd = new(Mathf.Cos(_facing), 0, Mathf.Sin(_facing)), right = fwd.Cross(Vector3.Up), up = Vector3.Up;
        float speed = vel.Length(), lift = (float)s.Lift * Ft;
        bool inAir = lift > 0.04f * Ft;

        // ---- Lean: the body tips the way it is speeding up, as anything balanced on its feet must ----
        var acc = first ? Vector3.Zero : (vel - _vel) / dt;
        _vel = vel;
        float a = acc.Length(), tip = Mathf.DegToRad(18) * Mathf.Tanh(Mathf.Atan(a / 9.8f) / Mathf.DegToRad(18));
        var leanWant = a > 0.01f && !inAir ? acc / a * tip : Vector3.Zero;
        if (first) _lean.Value = leanWant;
        var lean = _lean.Step(leanWant, 9, dt);

        // ---- Feet ----
        float stanceHalf = (s.Wide ? 0.95f : Mathf.Lerp(0.55f, 0.38f, Mathf.Clamp(speed / (10 * Ft), 0, 1))) * Ft;
        float stepDur = Mathf.Lerp(0.26f, 0.16f, Mathf.Clamp(speed / (15 * Ft), 0, 1));
        for (var i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            ref Foot f = ref _feet[i];
            var planted = i == 0 ? s.PlantLeft : s.PlantRight;
            var home = body + right * (side * stanceHalf);
            if (first) { f.At = home; f.Swinging = false; }
            if (inAir)
            {
                // off the floor the feet hang under the hips, trailing a little behind the way the body is going
                var hang = home - (speed > 0.1f ? vel / speed : Vector3.Zero) * (0.25f * Ft) + up * lift;
                f.At = f.At.Lerp(hang, 1 - Mathf.Exp(-dt / 0.05f)); f.Swinging = false;
                continue;
            }
            if (_wasUp) { f.At = new Vector3(f.At.X, 0, f.At.Z); }
            if (planted is { } spot)
            {
                // the game has this foot down on a spot: it goes there and stays
                var want = Units.World(spot.X, spot.Y, 0);
                if (!f.Swinging && (f.At - want).Length() > 0.15f * Ft) Begin(ref f, want, 0.14f);
                else if (f.Swinging) f.To = want;
            }
            else
            {
                // A foot on the floor stays where it is while the body moves on over it. Once the body has got far
                // enough ahead, and the other foot is down to stand on, it steps: to where the body will be, and a
                // little past, so that it is under the body half way through its time on the floor.
                var way = speed > 0.01f ? vel / speed : Vector3.Zero;
                float stride = 0.3f * Ft + speed * stepDur * 0.55f;                       // how far ahead of the body a foot lands, and how far behind it lifts
                var ahead = home + way * stride;
                ref Foot other = ref _feet[1 - i];
                var off = f.At - home;
                float behind = -off.Dot(way), aside = (off + way * behind).Length();
                bool due = speed > 1.5f * Ft ? behind > stride || aside > 0.6f * Ft : off.Length() > 0.4f * Ft;
                bool otherDown = !other.Swinging || (speed > 9 * Ft && other.T > 0.6f);    // at a run there is a moment with neither foot down
                if (!f.Swinging && otherDown && due) Begin(ref f, ahead, stepDur);
                else if (f.Swinging) f.To = ahead;
            }
            if (f.Swinging)
            {
                f.T += dt / f.Dur;
                float t = Mathf.Min(1, f.T), e = t * t * (3 - 2 * t);
                float high = (0.22f + 0.5f * Mathf.Clamp(speed / (15 * Ft), 0, 1)) * Ft;
                f.At = f.From.Lerp(f.To, e) + up * (high * Mathf.Sin(Mathf.Pi * t));
                if (t >= 1) { f.Swinging = false; f.At = f.To; }
            }
        }
        _wasUp = inAir;
        _lastBody = body; _placed = true;

        // ---- Hips: as high as the stance and the crouch leave them, and never higher than the legs can reach ----
        float sit = (s.Wide ? 0.07f : 0.025f) * h + (float)s.Crouch * 0.09f * h + Mathf.Clamp(speed / (15 * Ft), 0, 1) * 0.02f * h;
        float hipY = hipH - sit;
        float legMax = (thigh + shin) * 0.985f;
        var hipsFlat = body + lean * (hipH * 0.55f);                       // the hips go a little the way of the lean, pivoting about the feet
        if (!inAir)
            for (var i = 0; i < 2; i++)
            {
                var hip = hipsFlat + right * ((i == 0 ? -1 : 1) * hipHalf);
                float flat = new Vector2(_feet[i].At.X - hip.X, _feet[i].At.Z - hip.Z).Length();
                if (!_feet[i].Swinging) hipY = Mathf.Min(hipY, Mathf.Sqrt(Mathf.Max(0.01f, legMax * legMax - flat * flat)) + ankle);
            }
        if (first) _pelvis.Value = new Vector3(0, hipY, 0);
        hipY = _pelvis.Step(new Vector3(0, hipY, 0), 22, dt).Y;
        var pelvis = hipsFlat + up * (hipY + lift);

        // ---- Spine: up from the hips, folded forward with the sit and tipped with the lean ----
        float fold = Mathf.DegToRad(6) + sit / h * 4.2f + Mathf.Clamp(speed / (15 * Ft), 0, 1) * Mathf.DegToRad(7);
        var spine = (up + fwd * Mathf.Tan(Mathf.Min(fold, 0.7f)) + lean * 1.1f).Normalized();
        float trunk = shoulderH - hipH;
        var chest = pelvis + spine * trunk;                                  // between the shoulders
        var neck = chest + spine * (0.035f * h);
        float headR = 0.062f * h;

        // ---- Head: turns to what it is looking at, as far as a neck goes ----
        float yawWant = 0;
        if (s.LookAt is { } look)
        {
            var to = Units.World(look.X, look.Y, look.Z) - neck;
            yawWant = Mathf.Clamp(Mathf.AngleDifference(_facing, Mathf.Atan2(to.Z, to.X)), -1.05f, 1.05f);
        }
        _headYaw = first ? yawWant : Mathf.Lerp(_headYaw, yawWant, 1 - Mathf.Exp(-dt * 10));
        float ha = _facing + _headYaw;
        Vector3 headFwd = new(Mathf.Cos(ha), 0, Mathf.Sin(ha));
        var head = neck + (up * 0.75f + spine * 0.25f).Normalized() * (headR * 1.25f) + headFwd * (headR * 0.2f);

        // ---- Place the trunk ----
        var across = right;
        var front = across.Cross(spine).Normalized();
        Place("torso", new Basis(across * (shoulderHalf * 2.05f), spine * (trunk * 0.55f), front * (0.105f * h)), pelvis + spine * (trunk * 0.52f));
        Place("hips", new Basis(across * (hipHalf * 4.3f), spine * (0.13f * h), front * (0.12f * h)), pelvis + spine * (0.01f * h));
        Segment("neck", chest, head, limb * 1.5f);
        Place("head", Basis.Identity.Scaled(Vector3.One * headR * 2), head);
        Place("brow", new Basis(headFwd.Cross(Vector3.Up) * (headR * 1.5f), up * (headR * 0.35f), headFwd * (headR * 0.5f)), head + headFwd * (headR * 0.75f) + up * (headR * 0.25f));

        // ---- Legs ----
        for (var i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1; string n = i == 0 ? "L" : "R";
            var hip = pelvis + right * (side * hipHalf) - spine * (0.02f * h);
            var footAt = _feet[i].At;
            var ankleAt = footAt + up * ankle;
            var (knee, end) = TwoBoneIk.Solve(hip, ankleAt, thigh, shin, fwd + right * (side * 0.25f));   // knees point forward and a touch out
            Segment("thigh" + n, hip, knee, limb * 2.3f);
            Segment("shin" + n, knee, end, limb * 1.7f);
            Place("knee" + n, Basis.Identity.Scaled(Vector3.One * limb * 1.75f), knee);
            // the shoe points the way the body faces, toes down when the foot is off the floor
            float toe = Mathf.Clamp((end.Y - ankle) / (0.5f * Ft), 0, 1) * 0.6f;
            var along = (fwd - up * toe).Normalized();
            Place("foot" + n, new Basis(along.Cross(Vector3.Up).Normalized() * (0.055f * h), along.Cross(right).Normalized() * -(0.04f * h), along * (0.15f * h)), end - up * (ankle * 0.5f) + along * (0.04f * h));
        }

        // ---- Arms: from the shoulders to where the game has the hands ----
        for (var i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1; string n = i == 0 ? "L" : "R";
            var shoulder = chest + across * (side * shoulderHalf) - spine * (0.01f * h);
            var target = i == 0 ? s.Left : s.Right;
            var want = Units.World(target.X, target.Y, target.Z) - body;
            if (first) _hands[i].Value = want;
            var hand = body + _hands[i].Step(want, s.OnBall ? 400 : 45, dt);
            // a hand further than the arm is long pulls the shoulder toward it a little, as a real reach does
            var toHand = hand - shoulder; float far = toHand.Length();
            if (far > arm * TwoBoneIk.FullReach) shoulder += toHand / far * Mathf.Min(0.2f * Ft, far - arm * TwoBoneIk.FullReach);
            // The elbow points down and out, and a little back. As the hand goes above the shoulder it swings out
            // further, or it would cross in front of the face.
            float above = Mathf.Clamp((hand.Y - shoulder.Y) / (arm * 0.6f), 0, 1);
            var pole = right * (side * (0.4f + 0.55f * above)) - up * (1 - 0.5f * above) - fwd * (0.2f - 0.5f * above);
            var (elbow, end) = TwoBoneIk.Solve(shoulder, hand, upper, fore, pole);
            Segment("upper" + n, shoulder, elbow, limb * 1.75f);
            Segment("fore" + n, elbow, end, limb * 1.5f);
            Place("shoulder" + n, Basis.Identity.Scaled(Vector3.One * limb * 1.9f), shoulder);
            Place("elbow" + n, Basis.Identity.Scaled(Vector3.One * limb * 1.45f), elbow);
            Place("hand" + n, Basis.Identity.Scaled(Vector3.One * limb * 1.6f), end);
        }
    }

    Vector3 _lastBody;

    static void Begin(ref Foot f, Vector3 to, float dur) { f.Swinging = true; f.From = f.At; f.To = to; f.T = 0; f.Dur = dur; }

    void Place(string part, Basis basis, Vector3 at) => _parts[part].GlobalTransform = new Transform3D(basis, at);

    /// <summary>Stretches a tube from one joint to another.</summary>
    void Segment(string part, Vector3 from, Vector3 to, float thick)
    {
        var d = to - from; float len = Mathf.Max(0.005f, d.Length());
        var y = d / len;
        var side = Mathf.Abs(y.Dot(Vector3.Right)) > 0.9f ? Vector3.Forward : Vector3.Right;
        var z = y.Cross(side).Normalized(); var x = z.Cross(y).Normalized();
        // the tube's mesh has its start at the bottom, so its y runs from the first joint to the second
        Place(part, new Basis(x * thick, y * len, z * thick), from + d / 2);
    }
}
