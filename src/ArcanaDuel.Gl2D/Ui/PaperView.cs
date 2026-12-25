using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A <see cref="Paper"/> on the GL screen: the drawing at the back, the real parts on it, all made as large as the window allows. The Gl2D twin of the WPF <c>PaperView</c>.</summary>
internal sealed class PaperView : Paper
{
    private readonly Canvas canvas = new() { Width = W, Height = H };

    private PaperView() => canvas.Children.Add(new Back(this));

    /// <summary>The boards of the page by their WPF automation ids.</summary>
    public Dictionary<string, ActionButton> Buttons { get; } = new();
    /// <summary>The places and cards of the page that can be clicked, by the same ids.</summary>
    public Dictionary<string, Action> Clicks { get; } = new();

    /// <summary>The whole of a page: everything on it goes, the paper comes. It can be called again when the page shows something else.</summary>
    public static PaperView Fill(ScreenPage page, Grid body, PageGround ground, Action<Paper> fill)
    {
        body.Children.Clear();
        body.RowDefinitions.Clear();
        page.Background = LookPage.Of(ground);
        body.Children.Add(Of(fill, out var made));
        page.OwnerHost?.InvalidateLayout();
        return made;
    }

    /// <summary>The page, as large as the room it gets.</summary>
    public static Element Of(Action<Paper> fill) => Of(fill, out _);

    /// <param name="lists">Where the lists of the page stand, kept by a page that is drawn again.</param>
    public static Element Of(Action<Paper> fill, out PaperView made, ListPlaces? lists = null)
    {
        made = new PaperView { Lists = lists ?? new() };
        fill(made);
        return new PartScale(made.canvas, (room, natural) => Math.Min(Ratio(room.Width, natural.Width), Ratio(room.Height, natural.Height))) { Centre = true };
    }

    private static double Ratio(double room, double size) => double.IsInfinity(room) ? 1 : room / size;

    private sealed class Back : Element
    {
        private readonly PaperView page;
        public Back(PaperView page) => (this.page, IsHitTestVisible) = (page, false);
        public override void OnRender(DrawingContext dc) => page.Paint(new LookBoard(dc, new Rect(RenderBounds.X, RenderBounds.Y, 0, 0)));
    }

    private static UiFonts? fonts;
    protected override double TextWide(string text, double size, bool bold) => (fonts ??= UiFonts.Lato()).Atlas(bold, size).Measure(text, kern: true).Width;

    private void At(Element part, double x, double y)
    {
        Canvas.SetLeft(part, x);
        Canvas.SetTop(part, y);
        canvas.Children.Add(part);
    }

    protected override void AddButton(string id, string text, double x, double y, double w, double h, double letters, string colour, bool chosen, Action click, string? whyNot, string? tip)
    {
        var b = new PaperButton(text, letters, colour, chosen, null) { Width = w, Height = h };
        b.SetReason(whyNot);
        if (whyNot is null) b.ToolTip = tip;
        b.Click += click;
        Buttons[Name(id)] = b;
        At(b, x, y);
    }

    protected override void AddTab(string id, string text, double x, double y, double w, double h, string colour, bool open, Action click)
    {
        var b = new PaperButton(text, open ? 31 : 27, colour, open, open) { Width = w, Height = h };
        b.Click += click;
        Buttons[id] = b;
        At(b, x, y);
    }

    public override void Card(Spell spell, int level, double x, double y, double w, bool dim = false, bool chosen = false, string? id = null, Action? click = null, string? tip = null)
    {
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(0, spell, false, !dim), level), selected: chosen);
        if (tip is not null) card.ToolTip = tip;
        if (click is not null) card.Picked += _ => click();
        if (id is not null && click is not null) Clicks[id] = click;
        double k = w / CardControl.CardWidth;
        At(new PartScale(card, PartScale.Fixed(k)), x - w / 2, y - CardControl.CardHeight * k / 2);
    }

    public override void Put(object part, double x, double y, double w = double.NaN, double h = double.NaN, double scale = 1)
    {
        var e = (Element)part;
        if (!double.IsNaN(w)) e.Width = w;
        if (!double.IsNaN(h)) e.Height = h;
        e.HorizontalAlignment = HorizontalAlignment.Left;
        e.VerticalAlignment = VerticalAlignment.Top;
        var under = new Border { Child = e, Background = PaperGround };
        At(scale == 1 ? under : new PartScale(under, PartScale.Fixed(scale)), x, y);
    }

    /// <summary>Says to the words in a part that they lie on paper, and is not seen.</summary>
    private static readonly Brush PaperGround = new OnPaperBrush();

    protected override void AddMenu(double x, double y, double w, double h)
    {
        var b = new PaperButton("Menu", 28, Red, false, null) { Width = w, Height = h, ToolTip = "Back to the main screen. Esc does the same." };
        b.Click += () => PageParts.GoToMenu(b);
        Buttons["Menu"] = b;
        At(b, x, y);
    }

    private PaperSpot Spotted(string id, double x, double y, double w, double h, Action? click)
    {
        var spot = new PaperSpot(click) { Width = w, Height = h };
        if (click is not null) Clicks[Name(id)] = click;
        At(spot, x, y);
        return spot;
    }

    public override void Spot(string id, double x, double y, double w, double h, Action? click, object? tip = null) => Spotted(id, x, y, w, h, click).ToolTip = tip;

    public override void GearSpot(string id, Gear piece, ContentPack pack, Gear? worn, double x, double y, double w, double h, Action? click = null) =>
        RunParts.GearTip(Spotted(id, x, y, w, h, click), piece, pack, worn);

    public override void CardSpot(string id, Spell spell, int level, double x, double y, double w, double h, Action? click = null) =>
        CardBrowser.ShowCardOnHover(Spotted(id, x, y, w, h, click), spell, level);

    public override void Scroll(double x, double y, double w, double h, Func<Paper, double> fill, double at = 0, Action<double>? moved = null)
    {
        var inside = new PaperView { Lists = Lists };
        double high = fill(inside);
        (inside.canvas.Width, inside.canvas.Height) = (w - 22, Math.Max(high, 1));
        inside.canvas.HorizontalAlignment = HorizontalAlignment.Left;
        inside.canvas.VerticalAlignment = VerticalAlignment.Top;
        Said.AddRange(inside.Said);
        foreach (var (id, b) in inside.Buttons) Buttons[id] = b;
        foreach (var (id, c) in inside.Clicks) Clicks[id] = c;
        var scroll = new ScrollViewer { Width = w, Height = h, BarWidth = 18, Content = inside.canvas, ClipHitTest = true };
        if (at > 0) scroll.ScrollToVerticalOffset(at);
        if (moved is not null) scroll.Scrolled += moved;
        At(scroll, x, y);
    }
}

/// <summary>Nothing to see, but what lies on it takes the ink for paper.</summary>
internal sealed class OnPaperBrush : PaintBrush
{
    public override void Paint(DrawingContext dc, Rect area) { }
}

/// <summary>A place of a page that can be clicked; what is seen there is drawn under it.</summary>
internal sealed class PaperSpot(Action? click) : Element
{
    private bool pressed;

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left || click is null) return;
        pressed = e.Handled = true;
    }

    public override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left || !pressed) return;
        pressed = false;
        e.Handled = true;
        if (IsMouseOver) click?.Invoke();
    }

    public override void OnMouseLeave(MouseEventArgs e) => pressed = false;
}

/// <summary>A board of a page with a size of its own, or one of its tabs.</summary>
internal sealed class PaperButton : ActionButton
{
    private readonly string colour;
    private readonly double letters;
    private readonly bool chosen;
    private readonly bool? openTab;

    public PaperButton(string text, double letters, string colour, bool chosen, bool? openTab) : base(text, false, board: false)
    {
        (this.colour, this.letters, this.chosen, this.openTab) = (colour, letters, chosen, openTab);
        Margin = Padding = new Thickness(0);
        Picked = chosen || openTab is null;
    }

    /// <summary>The board says by itself that it is off.</summary>
    public override void SetReason(string? reason)
    {
        base.SetReason(reason);
        Opacity = 1;
    }

    protected override Size MeasureOverride(Size available) => new(Width, Height);

    public override void OnRender(DrawingContext dc)
    {
        var b = RenderBounds;
        if (b.Width > 8 && b.Height > 8) PageLook.Board(new LookBoard(dc, b), Text, b.Width, b.Height, letters, colour, IsEnabled, IsOver, IsEnabled && IsPressed, chosen, openTab);
    }
}
