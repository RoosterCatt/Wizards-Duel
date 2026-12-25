using System;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A box to type one line in, as WPF's <c>TextBox</c> (no selection): it takes keyboard focus on a click, types what the window sends as text (any alphabet; a letter outside the
/// basic plane arrives as two halves and is put in as one), moves the caret with Left/Right and a click, deletes with Backspace and Delete, raises <see cref="Submitted"/> on Enter, scrolls
/// sideways to keep the caret in sight, and shows a <see cref="Hint"/> while it is empty. The caret blinks while the box has focus. It draws only the text, the hint and the
/// caret: put it in a <see cref="StickerBorder"/> for the strip of parchment (see <see cref="Sketch.Field"/>).
/// <para>The window's <see cref="Key"/> has no Home or End (question AQ), so those are not here; Delete is.</para>
/// </summary>
public sealed class TextBox : Element
{
    private static UiFonts? sharedFonts;
    private const double BlinkSeconds = 0.53;

    private string text = "";
    private int caret;
    private double scroll;
    private bool caretOn = true;
    private char pendingHigh;
    private DispatcherTimer? blink;

    public TextBox() { Focusable = true; }

    /// <summary>The text. Setting it moves the caret to stay within it and raises <see cref="TextChanged"/> when it changed.</summary>
    public string Text
    {
        get => text;
        set
        {
            value ??= "";
            if (MaxLength > 0 && value.Length > MaxLength) value = value[..MaxLength];
            if (value == text) return;
            text = value;
            caret = Math.Min(caret, text.Length);
            scroll = 0;
            TextChanged?.Invoke();
        }
    }

    /// <summary>The caret's place: 0 before the first letter, <c>Text.Length</c> after the last.</summary>
    public int CaretIndex
    {
        get => caret;
        set { caret = Math.Clamp(value, 0, text.Length); Wake(); }
    }

    /// <summary>The most letters (UTF-16 units) the box takes; 0 for no limit.</summary>
    public int MaxLength { get; set; }

    public bool IsReadOnly { get; set; }

    public double FontSize { get; set; } = 20;
    public bool Bold { get; set; }
    public Brush Foreground { get; set; } = GlTheme.Brush(Sketch.ParchmentInk);
    public Brush CaretBrush { get; set; } = GlTheme.Brush(Sketch.ParchmentInk);

    /// <summary>The grey words shown while the box is empty; null for none.</summary>
    public string? Hint { get; set; }
    public Brush HintBrush { get; set; } = GlTheme.Brush("#8a7350");

    public Thickness Padding { get; set; } = new(8, 0, 8, 0);

    /// <summary>The fonts to measure and draw with. Defaults to the host's, else a shared Lato.</summary>
    public IFontProvider? FontProvider { get; set; }

    /// <summary>Raised when <see cref="Text"/> changes, by typing or by setting it.</summary>
    public event Action? TextChanged;

    /// <summary>Raised on Enter.</summary>
    public event Action? Submitted;

    /// <summary>True while the caret is drawn: the box has focus and the blink is on.</summary>
    public bool CaretVisible => IsFocused && caretOn;

    private IFontProvider Fonts => FontProvider ?? OwnerHost?.Fonts ?? (sharedFonts ??= UiFonts.Lato());
    private GlyphAtlas Atlas => Fonts.Atlas(Bold, FontSize);
    private double WidthOf(string s) => s.Length == 0 ? 0 : Atlas.Measure(s, kern: true).Width;

    // ---------------------------------------------------------------- layout and drawing

    protected override Size MeasureOverride(Size available)
    {
        double w = Math.Max(WidthOf(text), WidthOf(Hint ?? "")) + Padding.Horizontal + 2;
        return new Size(Math.Min(w, double.IsInfinity(available.Width) ? w : available.Width), Atlas.LineHeight + Padding.Vertical);
    }

    private Rect Inner => RenderBounds.Deflate(Padding);

    public override void OnRender(DrawingContext dc)
    {
        var inner = Inner;
        if (inner.Width <= 0 || inner.Height <= 0) return;
        var atlas = Atlas;
        double line = atlas.LineHeight;
        double y = inner.Y + (inner.Height - line) / 2;

        double caretX = WidthOf(text[..caret]);
        if (caretX - scroll > inner.Width - 2) scroll = caretX - inner.Width + 2;     // keep the caret in sight
        if (caretX - scroll < 0) scroll = caretX;
        if (WidthOf(text) <= inner.Width) scroll = 0;

        dc.PushClip(new Rect(inner.X - Padding.Left + 1, RenderBounds.Y, inner.Width + Padding.Left + Padding.Right - 2, RenderBounds.Height));
        if (text.Length == 0 && !string.IsNullOrEmpty(Hint))
            dc.DrawText(Hint, bold: false, Math.Max(8, FontSize - 2), HintBrush, new Point(inner.X + 3, inner.Y + (inner.Height - Fonts.Atlas(false, Math.Max(8, FontSize - 2)).LineHeight) / 2));
        if (text.Length > 0) dc.DrawText(text, Bold, FontSize, Foreground, new Point(inner.X - scroll, y));
        if (CaretVisible) dc.DrawRectangle(CaretBrush, null, new Rect(inner.X - scroll + caretX, y + line * 0.08, 1.6, line * 0.84));
        dc.Pop();
    }

    // ---------------------------------------------------------------- input

    private void Wake()
    {
        caretOn = true;
        blink?.Start();       // typing or moving shows the caret and the blink starts again
    }

    public override void OnGotFocus()
    {
        caretOn = true;
        if (blink is null)
        {
            blink = new DispatcherTimer { Interval = TimeSpan.FromSeconds(BlinkSeconds) };
            blink.Tick += () => caretOn = !caretOn;
        }
        OwnerHost?.Run(blink);
    }

    public override void OnLostFocus()
    {
        blink?.Stop();
        caretOn = false;
        pendingHigh = '\0';
    }

    public override void OnTextInput(TextInputEventArgs e)
    {
        if (IsReadOnly) return;
        char c = e.Char;
        if (char.IsHighSurrogate(c)) { pendingHigh = c; e.Handled = true; return; }       // the first half of a letter outside the basic plane: wait for the other
        string add;
        if (char.IsLowSurrogate(c))
        {
            if (pendingHigh == '\0') return;
            add = new string(new[] { pendingHigh, c });
        }
        else add = c.ToString();
        pendingHigh = '\0';
        if (MaxLength > 0 && text.Length + add.Length > MaxLength) { e.Handled = true; return; }
        text = text.Insert(caret, add);
        caret += add.Length;
        Wake();
        TextChanged?.Invoke();
        e.Handled = true;
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        pendingHigh = '\0';
        switch (e.Key)
        {
            case Key.Backspace when !IsReadOnly:
                if (caret > 0)
                {
                    int from = Before(caret);
                    text = text.Remove(from, caret - from);
                    caret = from;
                    TextChanged?.Invoke();
                }
                Wake();
                e.Handled = true;
                break;
            case Key.Delete when !IsReadOnly:
                if (caret < text.Length)
                {
                    text = text.Remove(caret, After(caret) - caret);
                    TextChanged?.Invoke();
                }
                Wake();
                e.Handled = true;
                break;
            case Key.Left:
                caret = Before(caret);
                Wake();
                e.Handled = true;
                break;
            case Key.Right:
                caret = After(caret);
                Wake();
                e.Handled = true;
                break;
            case Key.Enter:
                Submitted?.Invoke();
                e.Handled = true;
                break;
        }
    }

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        Focus();
        caret = IndexAt(PartScale.Local(this, e.Position).X - Inner.X + scroll);
        Wake();
        e.Handled = true;
    }

    protected override bool HitSelf(Point p) => RenderBounds.Contains(p);

    /// <summary>The caret place nearest to a distance from the start of the text.</summary>
    private int IndexAt(double x)
    {
        int i = 0;
        double prev = 0;
        while (i < text.Length)
        {
            int next = After(i);
            double w = WidthOf(text[..next]);
            if (x < (prev + w) / 2) return i;
            prev = w;
            i = next;
        }
        return text.Length;
    }

    // A letter outside the basic plane is two units: the caret steps over both.
    private int Before(int i) => i <= 0 ? 0 : i >= 2 && char.IsLowSurrogate(text[i - 1]) && char.IsHighSurrogate(text[i - 2]) ? i - 2 : i - 1;
    private int After(int i) => i >= text.Length ? text.Length : i + 1 < text.Length && char.IsHighSurrogate(text[i]) && char.IsLowSurrogate(text[i + 1]) ? i + 2 : i + 1;
}
