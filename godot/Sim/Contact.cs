namespace Basketball.Sim;

// Bodies meeting. One model wherever two bodies meet: on a drive, on the glass, a shooter flying into someone, two
// defenders under the ball. Nothing about it depends on who has the ball or which team anyone is on. Along the line
// between them:
//   impact    coming together, they share their momentum, as a collision that doesn't bounce. A set body (on its feet
//             and nearly still) is planted and counts as up to BRACE times its mass, so a runner is stopped at its
//             chest while it barely moves; one still on the move is knocked off its line. In the air nobody is set.
//   pushing   pressed together they move as one, and each pushes toward where it wants to be (its controller's wish)
//             with its legs: LEG, or HOLD times that for a body that wants to stay where it is, because holding
//             ground is easier than taking it. In the air, no legs. Two of a size leaning on each other go nowhere.
//   overlap   each is put where its new velocity would have taken it this tick, and anything left over is given back
//             in proportion to the other's planted mass.
// What a meeting means for the rules would be read from the collision itself. There are no fouls yet: the one thing
// taken from it is how hard a shooter was hit on the way up, which costs the shot (ShotState.Bump).
public sealed partial class Game
{
    static double BodyR(Player b) => b.Radius * (b.Stance.Wide ? C.WIDE : 1);   // a screen or a box-out is a wider stance
    // How set a body is, 0 to 1, from its velocity as the tick began. Off balance after a swipe there is no brace.
    static double Plantedness(Player b, Vec2 v) => b.Airborne || b.Hand.OffT > 0 ? 0 : Num.Clamp(1 - JsMath.Hypot(v.X, v.Y) / C.BRACE_V, 0, 1);

    void Contacts(double dt)
    {
        for (int i = 0; i < _players.Length; i++)
            for (int j = i + 1; j < _players.Length; j++) Meet(_players[i], _players[j], dt);
    }

    // Two bodies, worked out in A's view: B is turned into it, and what happens to B is turned back.
    void Meet(Player A, Player B, double dt)
    {
        double sep = BodyR(A) + BodyR(B);
        Vec2 bAt = SeenFrom(A, B);
        double dx = bAt.X - A.X, dy = bAt.Y - A.Y, d = JsMath.Hypot(dx, dy);
        if (d >= sep) return;
        double nx = d > 1e-9 ? dx / d : 1, ny = d > 1e-9 ? dy / d : 0;     // from A to B; everything below is along it
        Vec2 a0 = _v0[A.Id], b0 = DirIn(A.Basket, B.Basket, _v0[B.Id]), bV = VelocitySeenFrom(A, B);
        double u0A = a0.X * nx + a0.Y * ny, u0B = b0.X * nx + b0.Y * ny, wA = A.Vx * nx + A.Vy * ny, wB = bV.X * nx + bV.Y * ny;   // as the tick began; as moved this tick
        double dA = wA, dB = wB;                                           // where each wants to go
        if (A.Stance.Wish is Vec2 wa) dA = wa.X * nx + wa.Y * ny;
        if (B.Stance.Wish is Vec2 wbOwn) { Vec2 wb = DirIn(A.Basket, B.Basket, wbOwn); dB = wb.X * nx + wb.Y * ny; }
        Vec2 nB = DirIn(B.Basket, A.Basket, new Vec2(nx, ny));             // the same line, as B's view has it
        double pA = Plantedness(A, a0), pB = Plantedness(B, b0);
        double mA = A.Mass, mB = B.Mass;
        double MA = mA * (1 + (C.BRACE - 1) * pA * SquareTo(A, nx, ny)), MB = mB * (1 + (C.BRACE - 1) * pB * SquareTo(B, nB.X, nB.Y));   // set and square is solid; side-on, less
        // impact
        bool closing = u0A > u0B;
        double u = closing ? (MA * u0A + MB * u0B) / (MA + MB) : (mA * u0A + mB * u0B) / (mA + mB);
        double uA = wA, uB = wB;
        if (closing || dA > dB)
        {
            // Pressed together: one velocity. Each body pushes toward its wish as hard as its legs allow, until it is
            // there. Solved for the velocity at the end of the tick, so two pushes that cancel leave the pair where it
            // is, and a push that gets a body to its wish stops there.
            double fA = mA * Leg(A, dA), fB = mB * Leg(B, dB);
            double lo = Math.Min(u, Math.Min(dA, dB)) - 1, hi = Math.Max(u, Math.Max(dA, dB)) + 1;
            for (int i = 0; i < 50; i++)
            {
                double mid = (lo + hi) / 2;
                if (mid - u - (Push(mid, dA, fA) + Push(mid, dB, fB)) * dt / (mA + mB) < 0) lo = mid; else hi = mid;
            }
            uA = uB = (lo + hi) / 2;
        }
        Shift(A, (uA - wA) * nx, (uA - wA) * ny, dt);
        Shift(B, (uB - wB) * nB.X, (uB - wB) * nB.Y, dt);
        Vec2 bNow = SeenFrom(A, B);
        double left = sep - JsMath.Hypot(bNow.X - A.X, bNow.Y - A.Y);
        if (left > 0)
        {
            double k = MB / (MA + MB);
            A.X -= nx * left * k; A.Y -= ny * left * k; B.X += nB.X * left * (1 - k); B.Y += nB.Y * left * (1 - k);
        }
        // For the rules: how much each was slowed by the other.
        Met(A, B, Math.Max(0, u0A - uA));
        Met(B, A, Math.Max(0, uB - u0B));
    }

    static double Leg(Player b, double wish) => b.Airborne ? 0 : C.LEG * (Math.Abs(wish) < C.BRACE_V ? C.HOLD : 1);
    static double Push(double x, double wish, double f) => x < wish ? f : x > wish ? -f : 0;
    static void Shift(Player b, double dvx, double dvy, double dt) { b.Vx += dvx; b.Vy += dvy; b.X += dvx * dt; b.Y += dvy * dt; }

    // What a meeting means for a player. A shooter, going up or in the air, who was slowed by a body pays for it in the
    // shot, by how hard they were hit.
    // Still to come, with fouls: a shooter into a set defender outside the restricted area is a charge; on the glass,
    // coming down onto a player who had the spot is over the back. Both are read from the same numbers, here.
    void Met(Player p, Player other, double hit)
    {
        if (p == Ball.Owner && p.Shot.State == ShotPhase.Shooting && hit > 0) p.Shot.Bump = Math.Max(p.Shot.Bump, hit);
    }
}
