namespace Basketball.Sim;

/// <summary>
/// One basket and the way of looking at the floor from it. Everything about shooting was worked out for a single
/// basket: the rim 5.25 ft in from a baseline at y = 0, on the middle of a floor 50 ft across. That is this basket's
/// own view ("local"). The near basket's view is the court's; the far basket's is the court turned half way round,
/// so the same rules and the same physics serve both ends.
/// </summary>
public sealed class Basket
{
    /// <summary>The rim's center in a basket's own view, in feet, and how high it is.</summary>
    public static readonly Vec2 LocalRim = new(25, 5.25);
    public const double RimHeight = 10.0;

    readonly double _width, _length;

    internal Basket(int index, bool far, double width, double length) { Index = index; Far = far; _width = width; _length = length; }

    public int Index { get; }
    /// <summary>True for the basket at the far end, whose view is the court's turned round.</summary>
    public bool Far { get; }

    /// <summary>The rim's center on the court.</summary>
    public Vec2 Rim => ToCourt(LocalRim);

    /// <summary>A spot on the court, as this basket sees it.</summary>
    public Vec2 ToLocal(Vec2 court) => Far ? new Vec2(_width - court.X, _length - court.Y) : court;
    /// <summary>A spot in this basket's view, on the court. Turning half way round twice is no turn, so it is the same sum.</summary>
    public Vec2 ToCourt(Vec2 local) => ToLocal(local);
    /// <summary>A direction or a velocity on the court, as this basket sees it.</summary>
    public Vec2 DirToLocal(Vec2 court) => Far ? new Vec2(-court.X, -court.Y) : court;
    public Vec2 DirToCourt(Vec2 local) => DirToLocal(local);
    /// <summary>An angle on the floor (radians, from +x toward +y), as this basket sees it.</summary>
    public double AngleToLocal(double court) => Far ? court + Math.PI : court;
    public double AngleToCourt(double local) => AngleToLocal(local);
}

/// <summary>
/// The floor: how big it is and where its baskets are. Half is the floor the prototype was played on, one basket and
/// the court's own view; Full is a whole court with a basket at each end.
/// </summary>
public sealed class Court
{
    public const double Width = 50;

    Court(double length, int baskets)
    {
        Length = length;
        var list = new Basket[baskets];
        for (var i = 0; i < baskets; i++) list[i] = new Basket(i, i == 1, Width, length);
        Baskets = list;
    }

    /// <summary>Feet from one baseline to the other end of the floor in play.</summary>
    public double Length { get; }
    public IReadOnlyList<Basket> Baskets { get; }

    /// <summary>One basket, and 47 ft of floor in front of it.</summary>
    public static Court Half() => new(47, 1);
    /// <summary>A whole court, 94 ft, with a basket at each end.</summary>
    public static Court Full() => new(94, 2);
}
