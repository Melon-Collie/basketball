using Godot;

namespace Basketball.View;

/// <summary>
/// The shot meter, drawn flat over the scene beside the shooter. It is one meter because it is one jump whatever the
/// shot: it fills from the press until the feet come down. Away from the rim it has the release line and the window
/// either side of it; at the rim that fades out and what is left is the top of the jump and, past it, the hang.
/// After the ball is let go it stays a moment, with a mark where that was and how far off the line.
/// </summary>
public partial class MeterHud : Control
{
    /// <summary>Everything the meter shows, in ms from the press unless it says otherwise.</summary>
    public struct Reading
    {
        public bool Up;              // in the air with the ball; false: the after-image of a release
        public double Line;          // the release line
        public double Perfect;       // half the perfect window
        public double Assist;        // free timing error either side of that
        public double Near;          // how much of the shot is a finish, 0 to 1
        public double Load, Top, Max; // feet leave; the top of the jump; feet back down
        public double T;             // now, or when the ball was let go
        public double Error;         // let go this many ms off the line
        public double Fade;          // the after-image: 1 fresh, 0 gone
    }

    static readonly Color Make = new("3DBE82"), Miss = new("EE6474"), Back = new(0.055f, 0.08f, 0.105f, 0.8f);

    Reading? _r;
    Vector2 _at;

    public MeterHud()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>What to show, beside this spot on the screen; null for nothing.</summary>
    public void Show(Reading? r, Vector2 screen) { _r = r; _at = screen; QueueRedraw(); }

    public override void _Draw()
    {
        if (_r is not { } r) return;
        const float mh = 150, mw = 18;
        float far = (float)(1 - r.Near), alpha = r.Up ? 1 : (float)Math.Min(1, r.Fade);
        var size = GetViewportRect().Size;
        float mx = Mathf.Clamp(_at.X + 70, 8, size.X - mw - 8), top = Mathf.Clamp(_at.Y - mh * 0.6f, 8, size.Y - mh - 8);
        float Y(double t) => top + mh * (1 - (float)(Math.Clamp(t, 0, r.Max) / r.Max));
        Color A(Color c, float a) => new(c.R, c.G, c.B, c.A * a * alpha);
        double mark = r.Near >= 0.5 ? r.Top : r.Line, dz = r.Assist + r.Perfect;

        DrawRect(new Rect2(mx, top, mw, mh), A(Back, 1));
        DrawRect(new Rect2(mx, Y(r.Load), mw, top + mh - Y(r.Load)), A(Colors.White, 0.16f));           // the legs loading: nothing to let go yet
        DrawRect(new Rect2(mx, Y(r.Line + dz), mw, Y(r.Line - dz) - Y(r.Line + dz)), A(Make, 0.35f * far));
        DrawRect(new Rect2(mx, Y(r.Line + r.Perfect), mw, Y(r.Line - r.Perfect) - Y(r.Line + r.Perfect)), A(Make, far));
        double white = r.Near >= 0.5 ? Math.Min(r.T, r.Top) : r.T;
        DrawRect(new Rect2(mx + mw * 0.2f, Y(white), mw * 0.6f, top + mh - Y(white)), A(Colors.White, 0.85f));
        if (r.Near >= 0.5 && r.T > r.Top)                                                                 // at the rim, past the top is a hang
            DrawRect(new Rect2(mx + mw * 0.2f, Y(r.T), mw * 0.6f, Y(r.Top) - Y(r.T)), A(Miss, 1));
        DrawLine(new Vector2(mx - 5, Y(mark)), new Vector2(mx + mw + 5, Y(mark)), A(Colors.White, 1), 1.5f);
        if (r.Up) return;

        bool good = Math.Abs(r.Error) <= dz;
        var c = far < 0.5f ? Colors.White : good ? Make : Miss;
        DrawRect(new Rect2(mx - 6, Y(r.T) - 2, mw + 12, 4), A(c, 1));
        if (far < 0.5f) return;
        // how far off the let-go was: what a trigger or a bumper is being judged on
        int ms = (int)Math.Round(r.Error);
        string text = Math.Abs(r.Error) <= r.Perfect ? "Perfect" : $"{Math.Abs(ms)} ms {(ms < 0 ? "early" : "late")}";
        var font = ThemeDB.FallbackFont;
        var at = new Vector2(mx + mw + 12, Y(r.T) + 5);
        DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, 16, 4, A(new Color(0, 0, 0, 0.6f), 1));
        DrawString(font, at, text, HorizontalAlignment.Left, -1, 16, A(c, 1));
    }
}
