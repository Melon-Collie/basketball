using Godot;

namespace Basketball.Input;

/// <summary>
/// One controller, read raw: both sticks with their dead middle taken out, and the four buttons the game has. Both
/// thumbs stay on the sticks, so the buttons are the triggers and bumpers.
///   RT  jump and shoot      RB  pass (on defense: swipe; off the ball: call for it)
///   LB  gather or dribble (without the ball: face it)      LT  post up, screen, box out
/// </summary>
public sealed class PadReader
{
    const float Dead = 0.18f;

    public int Device;
    public Vector2 Left, Right;          // each up to 1 long; x to the right, y down the screen, as the stick reports
    public bool Shoot, Pass, Gather, Body;
    public bool Connected;

    bool _rtDown, _rtArmed = true;
    float _rtPeak;

    public void Poll()
    {
        var pads = Godot.Input.GetConnectedJoypads();
        if (!pads.Contains(Device) && pads.Count > 0) Device = pads[0];   // the one in use is whichever was last touched; failing that, the first there is
        Connected = pads.Contains(Device);
        if (!Connected) { Left = Right = Vector2.Zero; Shoot = Pass = Gather = Body = false; return; }
        Left = Stick(JoyAxis.LeftX, JoyAxis.LeftY);
        Right = Stick(JoyAxis.RightX, JoyAxis.RightY);
        Shoot = Trigger(Godot.Input.GetJoyAxis(Device, JoyAxis.TriggerRight));
        Pass = Godot.Input.IsJoyButtonPressed(Device, JoyButton.RightShoulder);
        Gather = Godot.Input.IsJoyButtonPressed(Device, JoyButton.LeftShoulder);
        Body = Godot.Input.GetJoyAxis(Device, JoyAxis.TriggerLeft) > 0.5f;
    }

    /// <summary>A stick with its dead middle taken out: nothing inside it, then 0 to 1 from there to the edge.</summary>
    Vector2 Stick(JoyAxis x, JoyAxis y)
    {
        var v = new Vector2(Godot.Input.GetJoyAxis(Device, x), Godot.Input.GetJoyAxis(Device, y));
        float l = v.Length();
        return l < Dead ? Vector2.Zero : v / l * Mathf.Min(1, (l - Dead) / (1 - Dead));
    }

    /// <summary>
    /// A trigger as a button. It is down past half way, and up again as soon as it has come a quarter of the way back
    /// from as far as it was pulled: waiting for it to come all the way out would make every release late.
    /// </summary>
    bool Trigger(float v)
    {
        if (!_rtDown)
        {
            if (v < 0.3f) _rtArmed = true;
            if (_rtArmed && v > 0.5f) { _rtDown = true; _rtArmed = false; _rtPeak = v; }
        }
        else
        {
            _rtPeak = Mathf.Max(_rtPeak, v);
            if (v < 0.25f || v < _rtPeak - 0.25f) _rtDown = false;
        }
        return _rtDown;
    }
}
