using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Whether something lies on paper, for the new look: the nearest box round it says so (<see cref="PageLook"/>), and words choose their ink by it. The Gl2D twin of the WPF <c>Ground</c>; the
/// screen is drawn anew every frame, so it is simply looked up.
/// </summary>
internal static class Ground
{
    private static readonly Dictionary<Color, string> Names = new();

    /// <summary>A colour as <c>#aarrggbb</c>.</summary>
    public static string Hex(Color c)
    {
        lock (Names) return Names.TryGetValue(c, out var name) ? name : Names[c] = $"#{c.A:x2}{c.R:x2}{c.G:x2}{c.B:x2}";
    }

    /// <summary>Whether what is in this box lies on paper; null when the box is see-through and what is round it counts.</summary>
    private static bool? Under(Border box) => box.Background switch
    {
        null => null,
        OnPaperBrush => true,
        SolidColorBrush { Color.A: < 16 } => null,
        SolidColorBrush s when box.Exact => PageLook.Between(Hex(s.Color), "#ffffff") < 3.2,
        SolidColorBrush s => PageLook.Box(Hex(s.Color), false).Kind == BoxKind.Sheet,
        var other => ReferenceEquals(other, Sketch.Sheet),
    };

    /// <summary>Whether something in <paramref name="parent"/> lies on paper.</summary>
    public static bool IsPaper(Element? parent)
    {
        for (var p = parent; p is not null; p = p.Parent)
            if (p is ActionButton) return false;
            else if (p is Border b && Under(b) is { } paper) return paper;
        return false;
    }

    /// <summary>The place a page stands in, or null.</summary>
    public static Place? PlaceOf(Element? on)
    {
        for (var p = on; p is not null; p = p.Parent) if (p is Border { Background: PlaceBrush b }) return b.Place;
        return null;
    }
}

/// <summary>The desk in a colour as the background of a page.</summary>
internal sealed class DeskBrush(string colour) : PaintBrush
{
    public override void Paint(DrawingContext dc, Rect area)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        dc.PushClip(area);
        PageLook.DeskOf(new LookBoard(dc, area), area.Width, area.Height, colour);
        dc.Pop();
    }
}

/// <summary>What a page stands on in the new look; the old look has its felt.</summary>
internal static class LookPage
{
    private static readonly Dictionary<PageGround, Brush> Brushes = new();

    public static Brush Of(PageGround ground)
    {
        if (!NewLook.On) return Sketch.Felt;
        if (Brushes.TryGetValue(ground, out var kept)) return kept;
        return Brushes[ground] = ground.Place is { } place ? new PlaceBrush(place, PageGrounds.Head) : new DeskBrush(ground.Desk);
    }
}

/// <summary>A bar of the new look: ink all round, and as much of the colour as there is.</summary>
internal sealed class LookBar(double share, string colour) : Element
{
    protected override Size MeasureOverride(Size available) => new(0, 0);
    public override void OnRender(DrawingContext dc) => PaperLook.Bar(new LookBoard(dc, RenderBounds), 0, 0, RenderBounds.Width, RenderBounds.Height, share, colour);
}

/// <summary>The picture of a place as the background of a page, whatever its size. It is read beside the screen; until then the desk is there.</summary>
internal sealed class PlaceBrush(Place place, double header = 0) : PaintBrush
{
    private static readonly Dictionary<string, Task<Picture>> Pictures = new();
    public Place Place => place;

    private static readonly LinearGradientBrush Dark = MakeDark();

    private static LinearGradientBrush MakeDark()
    {
        var g = new LinearGradientBrush(new Point(0.5, 0), new Point(0.5, 1));
        g.GradientStops.Add(new GradientStop(Color.Parse("#d01c1230"), 0));
        g.GradientStops.Add(new GradientStop(Color.Parse("#b01c1230"), .7));
        g.GradientStops.Add(new GradientStop(Color.Parse("#001c1230"), 1));
        return g;
    }

    /// <summary>The picture of a place, or null while it is read.</summary>
    internal static Picture? PictureOf(Place place, bool wait)
    {
        var read = Read(place);
        if (wait) Task.WaitAny(read);
        return read.IsCompletedSuccessfully ? read.Result : null;
    }

    private static Task<Picture> Read(Place place)
    {
        lock (Pictures)
        {
            if (Pictures.TryGetValue(place.Id, out var known)) return known;
            if (Pictures.Count >= 3) Pictures.Clear();      // 8 MB each
            return Pictures[place.Id] = Task.Run(() =>
            {
                using var file = place.Open();
                var (w, h, pixels) = Jpeg.Read(file);
                return new Picture(w, h, pixels, 1, 0, 0);
            });
        }
    }

    public override void Paint(DrawingContext dc, Rect area)
    {
        if (area.Width <= 0 || area.Height <= 0) return;
        var read = Read(place);
        Task.WaitAny(read);      // the first frame of a page in it is the right one; a picture that can not be read is the table
        dc.PushClip(area);
        if (read.IsCompletedSuccessfully)
        {
            var picture = read.Result;
            double k = Math.Max(area.Width / picture.Width, area.Height / picture.Height), w = picture.Width * k, h = picture.Height * k;
            dc.DrawImage(PaintedArt.TextureOf(dc, picture), new Rect(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        }
        else PageLook.DeskOf(new LookBoard(dc, area), area.Width, area.Height, place.Felt);
        if (header > 0) dc.DrawRectangle(Dark, null, new Rect(area.X, area.Y, area.Width, header));
        dc.Pop();
    }
}

/// <summary>A small sheet of paper round a part that lay on the bare felt before; it is there as long as the part is.</summary>
internal sealed class Slip : StickerBorder
{
    private readonly bool lifted;

    private Slip(Element part, string colour, Thickness padding, bool lifted)
    {
        this.lifted = lifted;
        (Child, Background, Padding, CornerRadius) = (part, GlTheme.Brush(colour), padding, new CornerRadius(8));
        HorizontalAlignment = part.HorizontalAlignment is HorizontalAlignment.Stretch ? HorizontalAlignment.Left : part.HorizontalAlignment;
        VerticalAlignment = part.VerticalAlignment;
    }

    /// <summary>In the new look the part on a sheet of paper, in the old look the part itself.</summary>
    public static Element Of(Element part, string colour, Thickness padding, bool lifted = false) => NewLook.On ? new Slip(part, colour, padding, lifted) : part;

    protected override bool Lifted => lifted;

    private bool Empty => Child is not { Visibility: Visibility.Visible };

    protected override Size MeasureOverride(Size available) => Empty ? new Size(0, 0) : base.MeasureOverride(available);

    public override void OnRender(DrawingContext dc)
    {
        if (!Empty) base.OnRender(dc);
    }
}
