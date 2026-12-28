using ArcanaDuel.App.Logic;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A button of the game, the Gl2D twin of the WPF <c>ActionButton</c>: deep red wood with a gold rim, drawn as a doodle sticker (a cream edge, a pen line
/// and a hard shadow round it), the words in our cut letters (<see cref="Lettering"/>). The one to press has a wider rim. When it cannot be used it dims and
/// its tooltip says why (<see cref="SetReason"/>). The toolkit's <see cref="Button"/> is sealed, so this is an element of its own with the same
/// <see cref="Click"/> event.
/// </summary>
public class ActionButton : Element
{
    /// <summary>The state the button is drawn in when no mouse is about: for sheets and tests. <see cref="ButtonPreview.None"/> follows the real mouse.</summary>
    public enum ButtonPreview { None, Hover, Pressed }

    private static readonly Pen EdgePen = new(ChromeKit.Clear(ChromeKit.Edge, 1), 2.4), InkPen = new(ChromeKit.Clear(ChromeKit.Pen, 1), 2.2),
        InnerPen = new(GlTheme.Brush("#2a0a0a"), 1.2);
    private static readonly SolidColorBrush ShadowBrush = new(Color.FromArgb(0x78, 0x08, 0x12, 0x14));

    private static readonly LinearGradientBrush Wood = Across("#7d1a2c", "#a3253b", "#7a1829"), WoodOver = Across("#932035", "#bf3048", "#8f1e33"),
        WoodDim = Across("#43101a", "#561622", "#43101a"), WoodDimOver = Across("#5a1621", "#71202e", "#5a1621");

    private readonly bool board, primary;
    private bool picked = true, toggle, pressed;
    private string text;

    public ActionButton(string text, bool primary = false) : this(text, primary, board: true) { }

    /// <param name="board">False for a button that draws itself (the boards of a duel) or a plain one.</param>
    protected ActionButton(string text, bool primary, bool board)
    {
        (this.text, this.primary, this.board) = (text ?? "", primary, board);
        Margin = new Thickness(0, 0, 8, 0);
        Focusable = true;
        Padding = new Thickness(14, 6, 14, 7);
        FontSize = 16;
    }

    public event Action? Click;

    public virtual string Text { get => text; set => text = value ?? ""; }

    public bool IsEnabled { get; set; } = true;

    public double FontSize { get; set; }

    public Thickness Padding { get; set; }

    /// <summary>Draw it as if the mouse were over it or down on it (sheets and tests); none for the real mouse.</summary>
    public ButtonPreview Preview { get; set; }

    /// <summary>Enables or disables the button; a non-null reason dims it and shows the reason on hover.</summary>
    public virtual void SetReason(string? reason)
    {
        IsEnabled = reason is null;
        Opacity = reason is null ? 1.0 : 0.5;
        ToolTip = reason;
    }

    /// <summary>In a row of boards that is a choice: true for the picked one (bright), false for the others (darker wood).</summary>
    public bool Picked
    {
        get => picked;
        set { (picked, toggle) = (value, true); }
    }

    /// <summary>True while the mouse is down on it (or <see cref="Preview"/> says so).</summary>
    protected bool IsPressed => pressed || Preview == ButtonPreview.Pressed;

    /// <summary>True while the mouse is over it and it can be used (or <see cref="Preview"/> says so).</summary>
    protected bool IsOver => IsEnabled && (IsMouseOver || Preview != ButtonPreview.None);

    /// <summary>True for a button that draws what stands on its board itself.</summary>
    protected virtual bool OwnFace => false;

    private Lettering Letters => Lettering.Of(text, FontSize * 0.74, 1.15);

    protected override Size MeasureOverride(Size available)
    {
        var l = Letters;
        double w = (l.IsEmpty ? 0 : l.Width + 3) + Padding.Horizontal, h = (l.IsEmpty ? 0 : l.Height + 3) + Padding.Vertical;
        return board ? new Size(w + 7, h + 8) : new Size(w, h);        // the board leaves room for the sticker edge and the shadow
    }

    public override void OnRender(DrawingContext dc)
    {
        var b = RenderBounds;
        if (b.Width <= 0 || b.Height <= 0) return;
        if (board) DrawBoard(dc, b); else DrawPlain(dc, b);
    }

    /// <summary>New look: it is a tab of a page, in this colour.</summary>
    internal string? TabColour { get; set; }

    private void DrawBoard(DrawingContext dc, Rect b)
    {
        if (NewLook.On)
        {
            bool chosen = toggle && picked;
            var on = new LookBoard(dc, b);
            if (TabColour is { } tab)
            {
                DuelLook.Tab(on, b.Width, b.Height, tab, picked, IsOver);
                double high = FontSize * .74;
                on.Words(text, Padding.Left + (b.Width - Padding.Horizontal) / 2, (b.Height - high) / 2 + 1, high, DuelLook.OnTab(picked, IsOver));
                return;
            }
            DuelLook.Button(on, "", b.Width - 1, b.Height - 2, PageLook.Button(picked, chosen), true, IsOver || chosen, IsPressed, 0);
            if (text.Length == 0 || OwnFace) return;
            double size = FontSize * .74, wide = Math.Max(1, on.Wide(text, size));
            size *= Math.Min(1.12, Math.Min(Letters.Width, b.Width - 12) / wide);
            on.Words(text, (b.Width - 1 + Padding.Left - Padding.Right) / 2, (b.Height - 2 - size) / 2 + (IsPressed ? 1.5 : 0), size, PageLook.OnButton(chosen, IsOver));
            return;
        }
        var r = new Rect(b.X + 3, b.Y + 3, Math.Max(0, b.Width - 7), Math.Max(0, b.Height - 8));       // the template's margin (3, 3, 4, 5)
        const double corner = 4;
        double t = primary ? 3 : 2.4;
        bool over = IsOver;
        if (r.Width > 4 && r.Height > 4)
        {
            var edge = new Rect(r.X - 3.4, r.Y - 3.4, r.Width + 6.8, r.Height + 6.8);
            dc.DrawRoundedRectangle(ShadowBrush, null, new Rect(edge.X + 2.6, edge.Y + 3.4, edge.Width, edge.Height), corner + 3.4, corner + 3.4);
            dc.DrawRoundedRectangle(null, EdgePen, edge, corner + 3.4, corner + 3.4);
            dc.DrawRoundedRectangle(null, InkPen, new Rect(r.X - 1.1, r.Y - 1.1, r.Width + 2.2, r.Height + 2.2), corner + 1.1, corner + 1.1);
        }
        var (wood, rim, letters) = Look(picked, over);
        if (toggle && picked) letters = GlTheme.Brush(ChromeKit.Heading);
        dc.DrawRoundedRectangle(wood, null, r, corner, corner);
        dc.DrawRoundedRectangle(null, new Pen(rim, t), new Rect(r.X + t / 2, r.Y + t / 2, r.Width - t, r.Height - t), Math.Max(0, corner - t / 2), Math.Max(0, corner - t / 2));
        if (r.Width > 8 && r.Height > 8)
            dc.DrawRoundedRectangle(null, InnerPen, new Rect(r.X + t + 0.6, r.Y + t + 0.6, r.Width - 2 * t - 1.2, r.Height - 2 * t - 1.2), Math.Max(0, corner - t), Math.Max(0, corner - t));

        var l = Letters;
        if (l.IsEmpty || OwnFace) return;
        var inner = new Rect(r.X + t + Padding.Left, r.Y + t + Padding.Top, r.Width - 2 * t - Padding.Horizontal, r.Height - 2 * t - Padding.Vertical);
        double x = inner.X + (inner.Width - (l.Width + 3)) / 2 + 1.5, y = inner.Y + (inner.Height - (l.Height + 3)) / 2 + 1.5;
        var ink = GlTheme.Brush(ChromeKit.LetterEdge);
        l.Draw(dc, x + 0.55, y + 1.5, ink, ink, 2.2);        // the hard shadow of the letters (direction 290, depth 1.6)
        l.Draw(dc, x, y, letters, ink, 2.2);
    }

    private void DrawPlain(DrawingContext dc, Rect b)
    {
        double bt = primary ? 0 : 1.4;
        dc.DrawRoundedRectangle(primary ? GlTheme.Gold : GlTheme.Brush("#2f6162"), null, b, 7, 7);
        if (bt > 0) dc.DrawRoundedRectangle(null, new Pen(GlTheme.Brush("#3a6e6f"), bt), b.Deflate(new Thickness(bt / 2)), 7 - bt / 2, 7 - bt / 2);
        var fore = primary ? GlTheme.Ink : GlTheme.Paper;
        double w = dc.Fonts.Atlas(true, FontSize).Measure(text, kern: true).Width;
        dc.DrawText(text, true, FontSize, fore, new Point(b.X + (b.Width - w) / 2, b.Y + Padding.Top));
    }

    /// <summary>How a board looks: bright (an action, or the picked one of a row) or dim (a choice not picked), and under the mouse.</summary>
    private static (Brush Wood, SolidColorBrush Rim, SolidColorBrush Letters) Look(bool bright, bool over) => bright
        ? (over ? WoodOver : Wood, GlTheme.Brush(over ? ChromeKit.RimOver : ChromeKit.Rim), GlTheme.Brush(over ? ChromeKit.LettersOver : ChromeKit.Letters))
        : (over ? WoodDimOver : WoodDim, GlTheme.Brush(over ? ChromeKit.Rim : ChromeKit.RimDim), GlTheme.Brush(over ? ChromeKit.LettersOver : ChromeKit.LettersDim));

    private static LinearGradientBrush Across(string a, string b, string c) => ChromeKit.Across(a, b, c, new Point(0, 0.1), new Point(1, 0.9), 0.45);

    protected override bool HitSelf(Point p) => RenderBounds.Contains(p);

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        pressed = IsEnabled;
        Focus();
        e.Handled = true;
    }

    public override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        if (pressed && IsMouseOver && IsEnabled) Click?.Invoke();
        pressed = false;
        e.Handled = true;
    }

    public override void OnMouseLeave(MouseEventArgs e) => pressed = false;

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space && IsEnabled) { Click?.Invoke(); e.Handled = true; }
    }
}
