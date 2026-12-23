namespace Basketball.Sim;

/// <summary>
/// What one player is asking for this tick. It is plain data: a controller, a mouse and keys, an AI or a network
/// packet all end up as one of these, and the game reads nothing else.
/// </summary>
public struct PlayerInput
{
    /// <summary>Which way to move, on the court, and how hard: up to 1 long. A key held is all the way.</summary>
    public Vec2 Move;

    /// <summary>
    /// The cursor: a spot on the court. With the ball it is the ball hand, and at the rim the ball; on defense it is
    /// the hand; from range it is the aim. A mouse puts it where it points. A controller's right stick puts it near
    /// the body, the way the stick is pushed.
    /// </summary>
    public Vec2 Cursor;

    /// <summary>The way a pass is aimed, as a direction on the court, for a stick; null for a pass thrown at the cursor.</summary>
    public Vec2? PassAim;

    /// <summary>The cursor is somewhere to face when off the ball (a stick's is; a mouse's is always somewhere, so it is not).</summary>
    public bool Look;

    /// <summary>Held: jump. Let go in the air: the ball goes. Let go before the feet leave: a pump fake.</summary>
    public bool Shoot;
    /// <summary>Pick the dribble up, or put a ball not yet dribbled on the floor. Without the ball: face it.</summary>
    public bool Gather;
    /// <summary>The body button: post up with the ball, set a screen off it, box out on defense.</summary>
    public bool Body;
    /// <summary>With the ball, pass; off it, call for it; on defense, swipe.</summary>
    public bool Pass;
}
