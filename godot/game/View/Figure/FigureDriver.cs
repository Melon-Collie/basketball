using Basketball.Sim;

namespace Basketball.View.Figure;

/// <summary>Reads a player out of the game and tells their figure what to do. The only place the figure meets the game.</summary>
public static class FigureDriver
{
    public static FigureState Read(Game game, Player p, BallView? ball = null)
    {
        var (left, right) = game.Hands(p);
        // hands on a ball that is being carried across go with it
        if (ball is not null && game.Handler == p) { left += ball.Offset; right += ball.Offset; }
        double facing = game.Facing(p);
        var s = new FigureState
        {
            X = p.Position.X, Y = p.Position.Y, Vx = p.Velocity.X, Vy = p.Velocity.Y, Facing = facing, Lift = p.FeetOffFloor,
            Height = p.Height, Arm = p.Arm, Left = new(left.X, left.Y, left.Z), Right = new(right.X, right.Y, right.Z),
            OnBall = game.Handler == p,
            Wide = p.Stance.Wide || p.Stance.Boxing || (!game.OnOffense(p) && game.BallState == BallState.Held),
            LookAt = game.BallPosition is { } b && game.Handler != p ? new Vec3F(b.X, b.Y, b.Z) : new Vec3F(p.Basket.Rim.X, p.Basket.Rim.Y, 10),
        };
        // The legs load before a jump: down through the first part of it, and up again as the feet leave.
        if (p.Shot.State == ShotPhase.Shooting && p.Shot.T < C.LOAD) s.Crouch = Math.Sin(Math.PI * Math.Min(1, p.Shot.T / C.LOAD) * 0.5);
        else if (p.Land > 0) s.Crouch = Math.Min(1, p.Land / 0.25) * 0.6;          // and give on the way back down
        // A pivot: the game knows where both feet are. Which is the left is whichever is on the left of the way the body faces.
        if (game.Handler == p && p.Hold.State == HoldState.Pivot && p.Hold.Pivot is { } pv && p.Hold.Free is { } fr)
        {
            Vec2 a = p.Basket.ToCourt(pv), b2 = p.Basket.ToCourt(fr);
            double rx = -Math.Sin(facing), ry = Math.Cos(facing);
            bool aRight = (a.X - p.Position.X) * rx + (a.Y - p.Position.Y) * ry > (b2.X - p.Position.X) * rx + (b2.Y - p.Position.Y) * ry;
            s.PlantRight = aRight ? (a.X, a.Y) : (b2.X, b2.Y);
            s.PlantLeft = aRight ? (b2.X, b2.Y) : (a.X, a.Y);
        }
        return s;
    }
}
