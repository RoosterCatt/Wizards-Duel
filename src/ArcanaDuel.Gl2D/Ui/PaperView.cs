using System;
using System.Collections.Generic;
using System.Linq;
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
    private bool inside;

    private PaperView() => canvas.Children.Add(new Back(this));

    /// <summary>The boards of the page by their WPF automation ids.</summary>
    public Dictionary<string, ActionButton> Buttons { get; } = new();
    /// <summary>The places and cards of the page that can be clicked, by the same ids.</summary>
    public Dictionary<string, Action> Clicks { get; } = new();
    /// <summary>All places and cards of the page with an id, those with nothing to click too.</summary>
    public Dictionary<string, Element> Spots { get; } = new();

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

    /// <summary>What is drawn. <see cref="Words"/>: all words of the page, for the tests; a list inside has said its own to the page around it.</summary>
    internal sealed class Back : Element
    {
        private readonly PaperView page;
        public Back(PaperView page) => (this.page, IsHitTestVisible) = (page, false);
        public PaperView Page => page;
        public bool IsList => page.inside;
        public IReadOnlyList<string> Words => page.inside ? Array.Empty<string>() : page.Said;
        public IReadOnlyList<string> WordsIn(Element part) => page.SaidIn(Canvas.GetLeft(part), Canvas.GetTop(part), part.Width, part.Height);
        public IReadOnlyList<string> PiecesIn(Element part) => page.PiecesIn(Canvas.GetLeft(part), Canvas.GetTop(part), part.Width, part.Height);
        /// <summary>Whether a place is the chosen one of its row; null for a place that is not one of a row.</summary>
        public bool? IsOn(Element part)
        {
            string? id = page.Spots.FirstOrDefault(s => s.Value == part).Key;
            foreach (var (place, on) in page.ChosenPlaces) if (page.Name(place) == id) return on;
            return null;
        }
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
        var scaled = new PartScale(card, PartScale.Fixed(k));
        if (id is not null) Spots[id] = scaled;
        At(scaled, x - w / 2, y - CardControl.CardHeight * k / 2);
    }

    public override void Put(object part, double x, double y, double w = double.NaN, double h = double.NaN, double scale = 1)
    {
        var e = (Element)part;
        if (!double.IsNaN(w)) e.Width = w;
        if (!double.IsNaN(h)) e.Height = h;
        e.HorizontalAlignment = HorizontalAlignment.Left;
        e.VerticalAlignment = VerticalAlignment.Top;
        var under = w >= W && h >= H ? new Layer { Child = e, Background = PaperGround } : new Border { Child = e, Background = PaperGround };
        At(scale == 1 ? under : new PartScale(under, PartScale.Fixed(scale)), x, y);
    }

    /// <summary>A part as large as the paper is a page over the page: its boards and places take the clicks, between them what lies under it does (in WPF an empty panel lets a click through by itself).</summary>
    private sealed class Layer : Border
    {
        public override Element? HitTest(Point p) => base.HitTest(p) is { } hit and not (Layer or Grid or Canvas or PartScale) ? hit : null;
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

    protected override void AddCog(double x, double y, double w, double h)
    {
        var b = new PaperButton("", 28, Purple, false, null) { Width = w, Height = h, ToolTip = "Settings: sound, music, speed and the Sandbox options. F1 does the same.", IsCog = true };
        b.Click += () => PageParts.OpenSettings(b);
        Buttons["Cog"] = b;
        At(b, x, y);
    }

    private PaperSpot Spotted(string id, double x, double y, double w, double h, Action? click)
    {
        var spot = new PaperSpot(click) { Width = w, Height = h };
        Spots[Name(id)] = spot;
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
        var list = new PaperView { Lists = Lists, inside = true };
        double high = fill(list);
        (list.canvas.Width, list.canvas.Height) = (w - 22, Math.Max(high, 1));
        list.canvas.HorizontalAlignment = HorizontalAlignment.Left;
        list.canvas.VerticalAlignment = VerticalAlignment.Top;
        Said.AddRange(list.Said);
        foreach (var (id, b) in list.Buttons) Buttons[id] = b;
        foreach (var (id, c) in list.Clicks) Clicks[id] = c;
        foreach (var (id, s) in list.Spots) Spots[id] = s;
        var scroll = new ScrollViewer { Width = w, Height = h, BarWidth = 18, Content = list.canvas, ClipHitTest = true };
        if (at > 0) scroll.ScrollToVerticalOffset(at);
        if (moved is not null) scroll.Scrolled += moved;
        At(scroll, x, y);
    }

    /// <summary>What is said in a place of a page, for a test.</summary>
    internal static IReadOnlyList<string> WordsOn(Element spot) => ((Back)((Canvas)spot.Parent!).Children[0]).WordsIn(spot);

    /// <summary>The first list that can be scrolled below a part, for a test.</summary>
    internal static ScrollViewer? ListIn(Element root) => root as ScrollViewer ?? root.VisualChildren.Select(ListIn).FirstOrDefault(l => l is not null);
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

    /// <summary>Whether it is the chosen one of its row; null for a place that is not one of a row.</summary>
    public bool? On => Parent is Canvas { Children: [PaperView.Back paper, ..] } ? paper.IsOn(this) : null;
    /// <summary>A click on it does something.</summary>
    public bool Works => click is not null;
    /// <summary>Does what a click on it does, for a test.</summary>
    internal void Tap() => click?.Invoke();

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

    /// <summary>The board of the settings: a cog, no words.</summary>
    public bool IsCog { get; init; }

    /// <summary>The one that is chosen, or the open tab.</summary>
    public bool On => openTab ?? chosen;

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
        if (IsCog) PageLook.Cog(new LookBoard(dc, b), b.Width, b.Height, IsOver, IsEnabled && IsPressed);
        else if (b.Width > 8 && b.Height > 8) PageLook.Board(new LookBoard(dc, b), Text, b.Width, b.Height, letters, colour, IsEnabled, IsOver, IsEnabled && IsPressed, chosen, openTab);
    }
}
