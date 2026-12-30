using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>A <see cref="Paper"/> in the window: the drawing at the back, the real parts on it, all made as large as the window allows.</summary>
internal sealed class PaperView : Paper
{
    private readonly Canvas _canvas = new() { Width = W, Height = H };
    private bool _inside;

    public PaperView() => _canvas.Children.Add(new Back(this));

    /// <summary>The whole of a page: everything on it goes, the paper comes. It can be called again when the page shows something else.</summary>
    public static void Fill(Grid page, PageGround ground, Action<Paper> fill)
    {
        page.Children.Clear();
        page.RowDefinitions.Clear();
        LookPage.Lay(page, ground);
        page.Children.Add(Of(fill));
    }

    /// <summary>The page, as large as the room it gets.</summary>
    /// <param name="lists">Where the lists of the page stand, kept by a page that is drawn again.</param>
    public static Viewbox Of(Action<Paper> fill, ListPlaces? lists = null)
    {
        var made = new PaperView { Lists = lists ?? new() };
        fill(made);
        return new Viewbox { Stretch = Stretch.Uniform, Focusable = false, Child = made._canvas };
    }

    /// <summary>What is drawn. <see cref="Words"/>: all words of the page, for the tests; a list inside has said its own to the page around it.</summary>
    internal sealed class Back : FrameworkElement
    {
        private readonly PaperView _page;
        public Back(PaperView page) => (_page, IsHitTestVisible) = (page, false);
        public IReadOnlyList<string> Words => _page._inside ? Array.Empty<string>() : _page.Said;
        public IReadOnlyList<string> WordsIn(FrameworkElement part) => _page.SaidIn(Canvas.GetLeft(part), Canvas.GetTop(part), part.Width, part.Height);
        public IReadOnlyList<string> PiecesIn(FrameworkElement part) => _page.PiecesIn(Canvas.GetLeft(part), Canvas.GetTop(part), part.Width, part.Height);
        public IReadOnlyList<string> Pieces => _page.PiecesIn(double.MinValue / 4, double.MinValue / 4, double.MaxValue / 2, double.MaxValue / 2);
        public bool? IsOn(string id) => _page.ChosenPlaces.Where(c => c.Id == id).Select(c => (bool?)c.On).FirstOrDefault();
        protected override Size MeasureOverride(Size available) => new(0, 0);
        protected override void OnRender(DrawingContext dc) => _page.Paint(new LookBoard(dc, this));
    }

    protected override double TextWide(string text, double size, bool bold) => new LookBoard(null!, null).TextWide(text, size, bold);

    private void At(FrameworkElement part, double x, double y)
    {
        Canvas.SetLeft(part, x);
        Canvas.SetTop(part, y);
        _canvas.Children.Add(part);
    }

    protected override void AddButton(string id, string text, double x, double y, double w, double h, double letters, string colour, bool chosen, Action click, string? whyNot, string? tip)
    {
        var b = new PaperButton(text, letters, colour, chosen, null) { Width = w, Height = h };
        AutomationProperties.SetAutomationId(b, Name(id));
        b.SetReason(whyNot);
        if (whyNot is null) b.ToolTip = tip;
        b.Click += (_, _) => click();
        At(b, x, y);
    }

    protected override void AddTab(string id, string text, double x, double y, double w, double h, string colour, bool open, Action click)
    {
        var b = new PaperButton(text, open ? 31 : 27, colour, open, open) { Width = w, Height = h };
        AutomationProperties.SetAutomationId(b, id);
        b.Click += (_, _) => click();
        At(b, x, y);
    }

    public override void Card(Spell spell, int level, double x, double y, double w, bool dim = false, bool chosen = false, string? id = null, Action? click = null, string? tip = null)
    {
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(0, spell, false, !dim), level), selected: chosen);
        double k = w / CardControl.CardWidth;
        card.LayoutTransform = new ScaleTransform(k, k);
        if (id is not null) AutomationProperties.SetAutomationId(card, id);
        if (tip is not null) card.ToolTip = tip;
        if (click is not null) card.Picked += _ => click(); else card.Cursor = null;
        At(card, x - w / 2, y - CardControl.CardHeight * k / 2);
    }

    public override void Put(object part, double x, double y, double w = double.NaN, double h = double.NaN, double scale = 1)
    {
        var e = (FrameworkElement)part;
        if (e.Parent is Panel was) was.Children.Remove(e);          // the part stays when the page is built again
        if (!double.IsNaN(w)) e.Width = w;
        if (!double.IsNaN(h)) e.Height = h;
        if (scale != 1) e.LayoutTransform = new ScaleTransform(scale, scale);
        e.HorizontalAlignment = HorizontalAlignment.Left;
        e.VerticalAlignment = VerticalAlignment.Top;
        Ground.SetPaper(e, true);
        At(e, x, y);
    }

    protected override void AddMenu(double x, double y, double w, double h)
    {
        var b = new PaperButton("Menu", 28, Red, false, null) { Width = w, Height = h, ToolTip = "Back to the main screen. Esc does the same." };
        AutomationProperties.SetAutomationId(b, "Menu");
        b.Click += (_, _) => PageParts.GoToMenu(b);
        At(b, x, y);
    }

    protected override void AddCog(double x, double y, double w, double h)
    {
        var b = new PaperButton("", 28, Purple, false, null) { Width = w, Height = h, ToolTip = "Settings: sound, music, speed and the Sandbox options. F1 does the same.", IsCog = true };
        AutomationProperties.SetAutomationId(b, "Cog");
        AutomationProperties.SetName(b, "Settings");
        b.Click += (_, _) => PageParts.OpenSettings(b);
        At(b, x, y);
    }

    private PaperSpot Spotted(string id, double x, double y, double w, double h, Action? click)
    {
        var spot = new PaperSpot { Width = w, Height = h, Focusable = click is not null };
        AutomationProperties.SetAutomationId(spot, Name(id));
        if (click is not null) spot.Click += (_, _) => click(); else spot.Cursor = null;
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
        var inside = new PaperView { Lists = Lists, _inside = true };
        double high = fill(inside);
        (inside._canvas.Width, inside._canvas.Height) = (w - 22, Math.Max(high, 1));
        inside._canvas.HorizontalAlignment = HorizontalAlignment.Left;
        inside._canvas.VerticalAlignment = VerticalAlignment.Top;
        Said.AddRange(inside.Said);
        var scroll = new ScrollViewer
        {
            Width = w, Height = h, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = inside._canvas,
            Resources = { [typeof(System.Windows.Controls.Primitives.ScrollBar)] = CardBrowser.BarStyle() },
        };
        if (at > 0) scroll.Loaded += (_, _) => scroll.ScrollToVerticalOffset(at);
        if (moved is not null) scroll.ScrollChanged += (_, e) => { if (scroll.IsLoaded && e.VerticalChange != 0) moved(scroll.VerticalOffset); };
        At(scroll, x, y);
    }
}

/// <summary>A place of a page that can be clicked; what is seen there is drawn under it.</summary>
internal sealed class PaperSpot : Button
{
    public PaperSpot()
    {
        Cursor = Cursors.Hand;
        FocusVisualStyle = null;
        var clear = new FrameworkElementFactory(typeof(Border));
        clear.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        Template = new ControlTemplate(typeof(PaperSpot)) { VisualTree = clear };
    }

    /// <summary>Whether it is the chosen one of its row; null for a place that is not one of a row.</summary>
    public bool? On => Parent is Canvas { Children: [PaperView.Back paper, ..] } ? paper.IsOn(AutomationProperties.GetAutomationId(this)) : null;
}

/// <summary>A board of a page with a size of its own, or one of its tabs.</summary>
internal sealed class PaperButton : ActionButton
{
    private readonly Face _face;

    public PaperButton(string text, double letters, string colour, bool chosen, bool? openTab) : base(text, false, board: false)
    {
        Content = _face = new Face(text, letters, colour, chosen, openTab);
        AutomationProperties.SetName(this, text);
        Text = text;
        Padding = new Thickness(0);
        Margin = new Thickness(0);
        BorderThickness = new Thickness(0);
        Background = Brushes.Transparent;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        Template = Stretched();
        ToolTipService.SetShowOnDisabled(this, true);
        IsEnabledChanged += (_, _) => _face.InvalidateVisual();
        Picked = chosen || openTab is null;
        On = openTab ?? chosen;
    }

    public string Text { get; }

    /// <summary>The board of the settings: a cog, no words.</summary>
    public bool IsCog { get; init; }

    /// <summary>The one that is chosen, or the open tab.</summary>
    public bool On { get; }

    /// <summary>The board says by itself that it is off.</summary>
    public override void SetReason(string? reason)
    {
        base.SetReason(reason);
        Opacity = 1;
    }

    private static ControlTemplate Stretched() => new(typeof(PaperButton)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };

    protected override void OnMouseEnter(MouseEventArgs e) { base.OnMouseEnter(e); _face.InvalidateVisual(); }
    protected override void OnMouseLeave(MouseEventArgs e) { base.OnMouseLeave(e); _face.InvalidateVisual(); }
    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e) { base.OnIsPressedChanged(e); _face.InvalidateVisual(); }

    private sealed class Face(string text, double letters, string colour, bool chosen, bool? openTab) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 8 || h <= 8) return;
            var button = (PaperButton)((FrameworkElement)VisualTreeHelper.GetParent(this)).TemplatedParent;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            bool over = button.IsEnabled && button.IsMouseOver;
            if (button.IsCog) PageLook.Cog(new LookBoard(dc, this), w, h, over, button.IsEnabled && button.IsPressed);
            else PageLook.Board(new LookBoard(dc, this), text, w, h, letters, colour, button.IsEnabled, over, button.IsEnabled && button.IsPressed, chosen, openTab);
        }
    }
}
