using Godot;

namespace Basketball.View;

/// <summary>
/// The floor and its lines, built from the court's measurements rather than drawn as art: a full court, 50 ft across
/// and 94 ft long, with a basket at each end. Lines are thin strips laid just above the wood.
/// </summary>
public partial class CourtView : Node3D
{
    public const double Width = 50, Length = 94;
    const double RimFromBaseline = 5.25, LineWidth = 2.0 / 12, Lift = 0.01;

    static readonly Color Wood = new("C99A62"), Paint = new("3E5F86"), Line = new("FFFFFF"), Apron = new("2A2620");

    public override void _Ready()
    {
        AddChild(Slab(-20, -20, Width + 20, Length + 20, -0.02, Apron));
        AddChild(Slab(0, 0, Width, Length, 0, Wood));
        var lines = new SurfaceTool();
        lines.Begin(Mesh.PrimitiveType.Triangles);
        // the boundary, and the line across the middle with its circle
        Box(lines, 0, 0, Width, Length);
        Strip(lines, 0, Length / 2, Width, Length / 2);
        Arc(lines, Width / 2, Length / 2, 6, 0, Mathf.Tau);
        for (var end = 0; end < 2; end++)
        {
            // each end is drawn as the near one and turned round for the far one
            double Y(double y) => end == 0 ? y : Length - y;
            double X(double x) => end == 0 ? x : Width - x;
            double turn = end == 0 ? 0 : Mathf.Pi;
            AddChild(Slab(Math.Min(X(17), X(33)), Math.Min(Y(0), Y(19)), Math.Max(X(17), X(33)), Math.Max(Y(0), Y(19)), Lift / 2, Paint));
            Strip(lines, X(17), Y(0), X(17), Y(19)); Strip(lines, X(33), Y(0), X(33), Y(19)); Strip(lines, X(17), Y(19), X(33), Y(19));
            Arc(lines, X(25), Y(19), 6, turn, turn + Mathf.Pi);                              // the free-throw circle, the half outside the lane
            Arc(lines, X(25), Y(RimFromBaseline), 4, turn, turn + Mathf.Pi);                // the restricted area
            // the three-point line: straight in the corners, 22 ft out, then the arc at 23.75 ft
            double cornerY = RimFromBaseline + Math.Sqrt(23.75 * 23.75 - 22 * 22), a = Math.Atan2(cornerY - RimFromBaseline, 22);
            Strip(lines, X(3), Y(0), X(3), Y(cornerY)); Strip(lines, X(47), Y(0), X(47), Y(cornerY));
            Arc(lines, X(25), Y(RimFromBaseline), 23.75, turn + a, turn + Mathf.Pi - a);
        }
        var mesh = new MeshInstance3D { Mesh = lines.Commit(), MaterialOverride = Flat(Line) };
        AddChild(mesh);
    }

    static StandardMaterial3D Flat(Color c) => new() { AlbedoColor = c, Roughness = 0.6f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };

    static MeshInstance3D Slab(double x0, double y0, double x1, double y1, double z, Color c)
    {
        var plane = new PlaneMesh { Size = new Vector2(Units.M(x1 - x0), Units.M(y1 - y0)) };
        return new MeshInstance3D { Mesh = plane, MaterialOverride = Flat(c), Position = Units.World((x0 + x1) / 2, (y0 + y1) / 2, z) };
    }

    static void Box(SurfaceTool st, double x0, double y0, double x1, double y1)
    {
        Strip(st, x0, y0, x1, y0); Strip(st, x1, y0, x1, y1); Strip(st, x1, y1, x0, y1); Strip(st, x0, y1, x0, y0);
    }

    /// <summary>A line on the floor from one spot to another, as a flat strip.</summary>
    static void Strip(SurfaceTool st, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay, l = Math.Sqrt(dx * dx + dy * dy);
        if (l < 1e-6) return;
        double nx = -dy / l * LineWidth / 2, ny = dx / l * LineWidth / 2, ex = dx / l * LineWidth / 2, ey = dy / l * LineWidth / 2;   // squared-off ends, so corners meet
        Vector3 a = Units.World(ax - ex + nx, ay - ey + ny, Lift), b = Units.World(bx + ex + nx, by + ey + ny, Lift);
        Vector3 c = Units.World(bx + ex - nx, by + ey - ny, Lift), d = Units.World(ax - ex - nx, ay - ey - ny, Lift);
        foreach (var v in new[] { a, b, c, a, c, d }) { st.SetNormal(Vector3.Up); st.AddVertex(v); }
    }

    /// <summary>Part of a circle on the floor, from one angle round to another, as short strips.</summary>
    static void Arc(SurfaceTool st, double cx, double cy, double r, double from, double to)
    {
        int n = Math.Max(8, (int)Math.Ceiling(Math.Abs(to - from) * r / 0.6));
        for (var i = 0; i < n; i++)
        {
            double a0 = from + (to - from) * i / n, a1 = from + (to - from) * (i + 1) / n;
            Strip(st, cx + Math.Cos(a0) * r, cy + Math.Sin(a0) * r, cx + Math.Cos(a1) * r, cy + Math.Sin(a1) * r);
        }
    }
}
