using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A <see cref="Border"/> that can be filled with a baked <see cref="CardMaterial"/> (the card's painted frame, parchment and swirl), with the
/// corners of the material cut round as a WPF border cuts its background, and whose edge may be a gradient (a treasure card's gold). The toolkit's own
/// <see cref="Border"/> draws a gradient edge as one flat colour; this draws it as a ring that is filled with the gradient.
/// </summary>
public class MaterialBorder : Border
{
    private static readonly Dictionary<(double W, double H, double T, double R), Geometry> Rings = new();

    /// <summary>What is painted behind the child, under <see cref="Border.Background"/>. Null for none.</summary>
    public CardMaterial? Fill { get; set; }

    /// <summary>How the material covers the border's box.</summary>
    public Stretch FillStretch { get; set; } = Stretch.Fill;

    protected override bool HitSelf(Point p) => (Fill is not null || Background is not null || BorderBrush is not null) && RenderBounds.Contains(p);

    public override void OnRender(DrawingContext dc)
    {
        double radius = CornerRadius.Max;
        Fill?.Draw(dc, RenderBounds, radius, FillStretch);
        if (Background is not null) dc.DrawRoundedRectangle(Background, null, RenderBounds, radius, radius);
        double t = BorderThickness.Left;
        if (BorderBrush is null || t <= 0) return;
        if (BorderBrush is GradientBrush)
        {
            dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
            dc.DrawGeometry(BorderBrush, null, Ring(RenderBounds.Width, RenderBounds.Height, t, radius));
            dc.Pop();
        }
        else
        {
            // WPF borders draw inside the bounds: a stroke on the rectangle inset by half the thickness.
            var inner = RenderBounds.Deflate(new Thickness(t / 2));
            double r = Math.Max(0, radius - t / 2);
            dc.DrawRoundedRectangle(null, new Pen(BorderBrush, t), inner, r, r);
        }
    }

    /// <summary>The ring between a rounded rectangle and the one inside it (even-odd), so a gradient can fill it.</summary>
    private static Geometry Ring(double w, double h, double t, double radius)
    {
        lock (Rings)
        {
            if (Rings.TryGetValue((w, h, t, radius), out var done)) return done;
            var p = new PathGeometry();
            Rounded(p, 0, 0, w, h, radius);
            Rounded(p, t, t, Math.Max(0, w - 2 * t), Math.Max(0, h - 2 * t), Math.Max(0, radius - t));
            return Rings[(w, h, t, radius)] = new Geometry(p) { FillRule = FillRule.EvenOdd };
        }
    }

    private static void Rounded(PathGeometry p, double x, double y, double w, double h, double r)
    {
        r = Math.Min(r, Math.Min(w, h) / 2);
        if (r <= 0)
        {
            p.MoveTo(x, y).LineTo(x + w, y).LineTo(x + w, y + h).LineTo(x, y + h).Close();
            return;
        }
        p.MoveTo(x + r, y).LineTo(x + w - r, y).ArcTo(r, r, 0, false, true, x + w, y + r)
         .LineTo(x + w, y + h - r).ArcTo(r, r, 0, false, true, x + w - r, y + h)
         .LineTo(x + r, y + h).ArcTo(r, r, 0, false, true, x, y + h - r)
         .LineTo(x, y + r).ArcTo(r, r, 0, false, true, x + r, y).Close();
    }
}

/// <summary>One card face, laid out like a spell card in Wizard101 and drawn by us. A brushed frame in the school's colour; the name across the
/// top; the picture on parchment, with the pip cost on a stone triangle (top left, the school pips it asks for beside it), the school's mark (top right), the accuracy on a disc
/// (bottom left), above it the letter of a card with several versions, the kind of card on a square (bottom right) and, in a bar on the bottom edge, a blue round mark for PvE, a hexagon with the wizard level of the card (empty when
/// it has none) and a red round mark for PvP (a mode the card is not allowed in is dimmed, never crossed out); then parchment with what the card does, short and with signs (the tooltip says it in plain words). A treasure card has a gold frame and says so, and a card with an enchant on it says so too; a card made out of two has a frame in two colours, and one that can be fused says that. A card the player cannot pay for
/// has its colour lowered (no sheet laid over it) and its pip number in red; it can still be read and discarded. Left click picks, right
/// click (or the hover x) discards. The GL twin of the WPF <c>CardControl</c>, laid out by the same grids and margins.
/// <para>After <see cref="Update"/> the tree needs a new layout (<see cref="UiHost.InvalidateLayout"/>, or a call of <c>Layout</c>): the sizes of the words are worked out in Update, but the places are not.</para></summary>
public sealed class CardControl : MaterialBorder
{
    public const double CardWidth = 176;
    public const double CardHeight = 264;
    private const double Frame = 4;
    private const double Side = 5;              // painted frame beside the picture and the words
    private const double HeaderHeight = 31;
    private const double ArtMinHeight = 70;     // the signs on each side fit under each other (the bar on the bottom edge took the room of the rest)
    private const double Strip = 7;             // painted frame between the picture and the words
    private const double UsualWords = 62;       // three lines: most cards have pictures of one size
    private const double MostWords = 100;       // rather smaller letters than a smaller picture than this leaves
    private const double Out = 7;               // how far the signs stand out over the picture's edge
    private const double BarRow = 14;           // room under the words for the bar on the bottom edge (it stands up over the words' frame a little)
    private const double LevelBoxHeight = 24;   // the hexagon: the tallest part of the bar, the pierce box stands on its top
    private const double BarLift = -3;          // the bar stands this far out over the card's bottom frame
    private static double BodySide => NewLook.On ? 6 : 2;       // free paper beside the words
    private const double PierceRoom = 21;       // the words keep this much clear for the pierce box above the level box

    /// <summary>The widest a title may be.</summary>
    public const double TitleWidth = CardWidth - 2 * Frame - 2 * Side;

    /// <summary>The pip number of a card that cannot be paid for.</summary>
    public const string CannotPay = "#ff5a45";

    private const string Rim = "#d9b558";       // Sketch.Rim

    public int CardId { get; private set; }

    public event Action<int>? Picked;
    public event Action<int>? DiscardRequested;

    private readonly OutlineText title = new() { Lines = 2, EdgeWidth = 2.6, VerticalAlignment = VerticalAlignment.Center };
    private static readonly Brush Clear = new SolidColorBrush(Color.Transparent);
    private readonly MaterialBorder header;
    private readonly MaterialBorder art;
    private readonly CardPicture picture = new();
    private readonly CardSign cost = new(CardSignKind.Pips, 46, 42, 22);
    private readonly StackPanel schoolPips = new() { Orientation = Orientation.Horizontal };
    private readonly CardSign school = new(CardSignKind.Ring, 35, 35);
    private readonly CardSign accuracy = new(CardSignKind.Accuracy, 35, 35, 13.5);
    private readonly CardSign kindSign = new(CardSignKind.Kind, 31, 31);
    private readonly CardSign pve = new(CardSignKind.PvEMark, 21, 21);
    private readonly CardSign level = new(CardSignKind.LevelBox, 36, LevelBoxHeight, 12.5);
    private readonly CardSign pvp = new(CardSignKind.PvPMark, 21, 21);
    private readonly StackPanel bar = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, BarLift), IsHitTestVisible = false };
    private readonly TextBlock letterText = Label("", 14, CardStuff.Number);
    private readonly Border letter;
    private readonly MaterialBorder words;
    // A one-child Border, not a Grid as in the WPF card: the toolkit's Grid counts a star row as no height, so it would not grow with the words.
    private readonly Border body = new() { Margin = new Thickness(2, 5, 2, 5), MinHeight = UsualWords };
    private readonly StackPanel lines = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly DiscardButton discard = new();
    private readonly TextBlock bannerText = Label("", 12, Palette.Ink);
    private readonly Border banner;
    private readonly Border noMana;
    private readonly SignText fastPierceText = new() { FontSize = 12, Colour = "#fff4d6" };
    private readonly Border fastPierce;

    private static TextBlock Label(string text, double size, string colour) =>
        new() { Text = text, FontSize = size, FontWeight = FontWeight.Bold, Foreground = GlTheme.Brush(colour) };

    public CardControl()
    {
        Width = CardWidth;
        Height = CardHeight;
        CornerRadius = new CornerRadius(9);
        BorderThickness = new Thickness(Frame);

        header = new MaterialBorder { Child = title, Height = HeaderHeight, Padding = new Thickness(Side, 0, Side, 1) };

        // The picture with the stone signs on its corners.
        art = new MaterialBorder { Child = picture, BorderThickness = new Thickness(1.8), CornerRadius = new CornerRadius(2), FillStretch = Stretch.UniformToFill };
        banner = new Border
        {
            Child = bannerText, Padding = new Thickness(8, 0, 8, 1), CornerRadius = new CornerRadius(4),
            BorderBrush = GlTheme.Brush(CardStuff.Edge), BorderThickness = new Thickness(1.2), Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -Out - 1),
        };
        // The one reason a card is grey that nothing else on it shows: the cost in red says pips, the mana stands nowhere on the card.
        noMana = new Border
        {
            Child = Label(WhyNot.NotEnoughMana, 13, "#ffffff"), Padding = new Thickness(8, 2, 8, 3), CornerRadius = new CornerRadius(4),
            Background = GlTheme.Brush("#8c1c14"), BorderBrush = GlTheme.Brush("#ffd9c9"), BorderThickness = new Thickness(1.3), Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
        };
        var pictureGrid = new Grid { Margin = new Thickness(Side, 0, Side, Strip), MinHeight = ArtMinHeight };
        void Put(CardSign sign, HorizontalAlignment h, VerticalAlignment v, Thickness margin)
        {
            (sign.HorizontalAlignment, sign.VerticalAlignment, sign.Margin) = (h, v, margin);
            pictureGrid.Children.Add(sign);
        }
        pictureGrid.Children.Add(art);
        letterText.HorizontalAlignment = HorizontalAlignment.Center;
        letterText.VerticalAlignment = VerticalAlignment.Center;
        letter = new Border
        {
            Child = letterText, Width = 23, Height = 23, CornerRadius = new CornerRadius(12), Background = GlTheme.Brush("#34405c"), BorderBrush = GlTheme.Brush(CardStuff.Edge), BorderThickness = new Thickness(1.6),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-2, 6, 0, 0), Visibility = Visibility.Collapsed,
        };
        pictureGrid.Children.Add(letter);
        Put(cost, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(-Out + 2, -Out + 2, 0, 0));
        (schoolPips.HorizontalAlignment, schoolPips.VerticalAlignment, schoolPips.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(36, -2, 0, 0));
        pictureGrid.Children.Add(schoolPips);
        Put(school, HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, -Out, -Out + 3, 0));
        Put(accuracy, HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(-Out + 3, 0, 0, -Out));
        Put(kindSign, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, -Out + 3, -Out));
        pictureGrid.Children.Add(banner);
        pictureGrid.Children.Add(noMana);
        // The bar on the bottom edge: PvE mark, level box, PvP mark (the marks tuck under the box's points).
        foreach (var part in new[] { pve, level, pvp }) { part.VerticalAlignment = VerticalAlignment.Center; bar.Children.Add(part); }
        pve.Margin = new Thickness(0, 0, -3, 0);
        pvp.Margin = new Thickness(-3, 0, 0, 0);
        // Fast PvP's pierce (user, 2026-12-05 night; 2026-12-07: on top of the level box): a box of its own standing on the level box, so it is not read as
        // part of the card. The words keep clear of it (PierceRoom).
        fastPierce = new Border
        {
            Child = fastPierceText, Padding = new Thickness(5, 0, 6, 1), CornerRadius = new CornerRadius(4), Background = GlTheme.Brush("#2c2f4a"),
            BorderBrush = GlTheme.Brush(Rim), BorderThickness = new Thickness(1.3), Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
            Margin = new Thickness(0, 0, 0, LevelBoxHeight + BarLift),
        };

        body.Child = lines;
        words = new MaterialBorder
        {
            Child = body, BorderThickness = new Thickness(1.8), CornerRadius = new CornerRadius(2), Margin = new Thickness(Side, 0, Side, 0),
        };

        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        content.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        content.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        content.RowDefinitions.Add(new RowDefinition(new GridLength(BarRow)));
        Grid.SetRow(header, 0);
        Grid.SetRow(pictureGrid, 1);
        Grid.SetRow(words, 2);
        content.Children.Add(header);
        content.Children.Add(words);
        content.Children.Add(pictureGrid);          // last: its signs lie over the header and the words

        if (NewLook.On)
        {
            // The new look puts the signs a little further out and draws the frame and the name itself (OnRender).
            (cost.Margin, school.Margin, accuracy.Margin, kindSign.Margin) = (new Thickness(-11, -2, 0, 0), new Thickness(0, -4.5, -9.5, 0), new Thickness(-9, 0, 0, -11.5), new Thickness(0, 0, -7, -7.5));
            title.Visibility = Visibility.Hidden;
            letter.Background = letter.BorderBrush = null;
            letter.Child = new LookSpot((on, x, y) => CardLook.Letter(on, x, y, letterText.Text));
            banner.BorderBrush = GlTheme.Brush("#1d0b22");
            banner.BorderThickness = new Thickness(2);
        }

        discard.HorizontalAlignment = HorizontalAlignment.Right;
        discard.VerticalAlignment = VerticalAlignment.Bottom;
        discard.Margin = new Thickness(0, 0, 4, 4);
        discard.Clicked += () => DiscardRequested?.Invoke(CardId);

        var root = new Grid();
        root.Children.Add(content);
        root.Children.Add(bar);
        root.Children.Add(fastPierce);
        root.Children.Add(discard);
        Child = root;
    }

    /// <summary>The card clips what stands out of its box (the signs, the banner), as the WPF card does.</summary>
    public override Rect? ClipToBounds => NewLook.On ? null : RenderBounds;      // the signs and the spikes of the new look stand out of the card

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button == MouseButton.Left) Picked?.Invoke(CardId);
        else if (e.Button == MouseButton.Right) DiscardRequested?.Invoke(CardId);
        else return;
        e.Handled = true;
    }

    public override void OnMouseEnter(MouseEventArgs e) => discard.Shown = true;
    public override void OnMouseLeave(MouseEventArgs e) => discard.Shown = false;

    /// <summary>The faint outline of a hand slot with no card: the same size and the same line width as a card, no words.</summary>
    public static Border EmptySlot() => NewLook.On ? new() { Width = CardWidth, Height = CardHeight, Background = new SolidColorBrush(Color.Transparent), Child = new EmptyPlace() } : new()
    {
        Width = CardWidth, Height = CardHeight, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Color.Transparent),
        BorderBrush = GlTheme.Brush("#3b7173"), BorderThickness = new Thickness(Frame),
    };

    /// <param name="face">What the card shows.</param>
    /// <param name="selected">The card is picked up.</param>
    /// <param name="fits">The card that is picked up goes on this one or together with it.</param>
    public void Update(CardFace face, bool selected, bool fits = false)
    {
        ArgumentNullException.ThrowIfNull(face);
        (CardId, Selected, Fits) = (face.Id, selected, fits);
        bool dim = !face.CanPay;
        bool item = face.IsItem && !face.IsTreasure;           // one plain colour for all of them (user, 2026-12-22)
        string schoolColour = Tone(item ? Palette.ItemCard : face.ColourHex, dim);
        string frame = schoolColour;      // a treasure card keeps its school and gets a gold border (user, 2026-12-05: Myth ones looked like the rest)
        string paper = Tone("#e0cfa4", dim);
        string ink = dim ? "#454849" : "#2a1b10";
        string number = dim ? "#d9d6b0" : CardStuff.Number;

        Background = item ? GlTheme.Brush(frame) : Clear;
        Fill = item ? null : face.MakerHex is { } maker && !face.IsTreasure ? CardStuff.PaintedTwo(frame, Tone(maker, dim)) : CardStuff.Painted(frame);
        BorderBrush = selected ? GlTheme.Brush("#fff07a") : fits ? GlTheme.Brush("#6dff8f") : face.IsTreasure ? TreasureGold(dim) : GlTheme.Blend(frame, CardStuff.Shade, 0.72);
        header.Background = item ? GlTheme.Brush(Mix(schoolColour, CardStuff.Shade, 0.86)) : null;
        header.Fill = item ? null : CardStuff.Painted(Mix(schoolColour, CardStuff.Shade, 0.86));
        art.BorderBrush = words.BorderBrush = face.IsTreasure ? TreasureGold(dim) : GlTheme.Blend(frame, CardStuff.Shade, 0.42);
        IsTreasureFrame = face.IsTreasure;

        if (NewLook.On)
        {
            string colour = ArtColours.Fresh(item ? Palette.ItemCard : face.ColourHex);
            look = new CardLookOf(face.Title, colour, item ? null : face.MakerHex, face.IsTreasure, face.SunDamage, selected, fits, dim, 0);
            Background = Clear;
            (Fill, header.Fill) = (null, null);
            BorderBrush = header.Background = art.BorderBrush = words.BorderBrush = null;
            ink = dim ? "#5a4c52" : "#4a1420";
            string schoolMark = face.SchoolId, kind = SignOf(face) is { } own ? "sign." + own : "icon." + face.KindIcon.ToString().ToLowerInvariant();
            cost.Look = (on, x, y) => CardLook.Pips(on, x, y, face.Cost, dim);
            school.Look = (on, x, y) => CardLook.School(on, x, y, schoolMark, ArtColours.Fresh(face.ColourHex), dim);
            accuracy.Look = (on, x, y) => CardLook.Accuracy(on, x, y, AccuracyShort(face.Accuracy), dim);
            kindSign.Look = (on, x, y) => CardLook.Kind(on, x, y, kind, dim);
            level.Look = (on, x, y) => CardLook.Modes(on, x, y + 4, face.Standard, level.Number, face.Advanced, dim);
        }

        title.Text = face.Title;
        title.FontSize = TitleFontSize(face.Title);
        title.Foreground = GlTheme.Brush(dim ? "#dcdcd6" : "#ffffff");

        string artPaper = Mix(Tone("#d6c08c", dim), schoolColour, 0.90);
        art.Fill = NewLook.On ? null : CardStuff.Swirl(artPaper, Mix(artPaper, "#6b4a1e", 0.84));
        picture.Set(CardArt.For(face.SpellId, face.ColourHex, dim, face.Wild));

        cost.Paint(CardSignKind.Pips, GlTheme.Brush(CardStuff.StoneDark));
        cost.Say(face.Cost, dim ? CannotPay : CardStuff.Number);

        schoolPips.Children.Clear();
        foreach (string pip in face.SchoolPips)
        {
            if (NewLook.On)
            {
                schoolPips.Children.Add(new LookSpot((on, x, y) => CardLook.School(on, x, y, pip, ArtColours.School(pip) ?? face.ColourHex, dim, 10.5)) { Width = 21, Height = 22 });
                continue;
            }
            var gem = SchoolMarkGlyph.Badge(pip, 22);
            (gem.Margin, gem.BorderBrush, gem.BorderThickness) = (new Thickness(0, 0, 1, 0), GlTheme.Brush(dim ? CannotPay : CardStuff.Edge), new Thickness(1.6));
            schoolPips.Children.Add(gem);
        }

        school.Paint(CardSignKind.Ring, GlTheme.Blend(schoolColour, CardStuff.Shade, 0.52));
        var mark = GlTheme.Blend(schoolColour, "#fff6df", 0.22);
        school.Overlay = NewLook.On ? null : Palette.IsKnownSchool(face.SchoolId)
            ? new SchoolMarkGlyph(face.SchoolId, mark.Color) { Margin = new Thickness(7.5) }
            : new Border { Margin = new Thickness(11), CornerRadius = new CornerRadius(7), Background = mark };

        accuracy.Paint(CardSignKind.Accuracy, GlTheme.Brush(dim ? "#4b5055" : "#34405c"));
        accuracy.Say(AccuracyShort(face.Accuracy), number);
        kindSign.Paint(CardSignKind.Kind, GlTheme.Brush(paper), GlTheme.Glyph(face.KindIcon), GlTheme.Brush(dim ? "#4d5152" : DoodleRender.Ink));
        kindSign.Picture = SignOf(face) is { } sign ? CardArt.Sign(sign, dim) : null;

        // The bar on the bottom edge: where it may be used (a mode it is not allowed in is dimmed, no cross) and the level it asks for (no level: an empty box).
        pve.Paint(CardSignKind.PvEMark, GlTheme.Brush(face.Standard ? Tone("#2f6fd0", dim) : MutedDisc), ink: GlTheme.Brush(face.Standard ? Tone("#e6f0ff", dim) : MutedInk), muted: !face.Standard);
        pvp.Paint(CardSignKind.PvPMark, GlTheme.Brush(face.Advanced ? Tone("#b3231b", dim) : MutedDisc), ink: GlTheme.Brush(face.Advanced ? Tone(CardStuff.StoneLight, dim) : MutedInk), muted: !face.Advanced);
        level.Paint(CardSignKind.LevelBox, GlTheme.Brush(dim ? "#4b5055" : "#34405c"));
        level.Say(face.Level is { } wizardLevel ? wizardLevel.ToString(CultureInfo.InvariantCulture) : "", number);
        picture.Margin = NewLook.On ? new Thickness(6, 2, 6, -2) : new Thickness(7, 4, 7, 4);

        // A card with versions has its letter on the left of the picture.
        letterText.Text = face.Letter ?? "";
        letter.Visibility = face.Letter is null ? Visibility.Collapsed : Visibility.Visible;

        words.Fill = NewLook.On ? null : CardStuff.Parchment(paper);
        noMana.Visibility = face.TooLittleMana && !face.OnlyForFusing ? Visibility.Visible : Visibility.Collapsed;
        Banner = face.IsTreasure ? "Treasure" : face.EnchantName is not null ? "Enchanted"
            : face.Fuses.Count > 0 ? face.FusesNow ? "Can fuse" : face.OnlyForFusing ? "Only to fuse" : "Fuses later" : face.OnlyForFusing ? "Only to fuse" : face.MakerHex is not null ? face.Versions > 1 ? $"Fusion, {face.Versions} versions" : "Fusion" : face.Versions > 1 ? $"{face.Versions} versions" : face.IsItem ? "Item card" : null;
        bannerText.Text = Banner ?? "";
        banner.Background = face.IsTreasure ? GlTheme.Gold : GlTheme.Brush(Banner switch { "Can fuse" => "#6dff8f", "Fuses later" or "Only to fuse" => "#ffe27a", _ when face.MakerHex is not null => "#f0d9ff", _ when face.Versions > 1 => "#cfe3ff", "Item card" => Tone("#ffd9ec", dim), _ => Tone("#9fe3c4", dim) });
        banner.Visibility = Banner is null ? Visibility.Collapsed : Visibility.Visible;
        FastPierce = face.FastPierce > 0 ? $"+{Math.Round(face.FastPierce * 100)}%" : null;
        fastPierceText.Text = FastPierce is null ? "" : FastPierce + " {pierce}";
        fastPierceText.Dim = dim;
        fastPierce.Visibility = FastPierce is null ? Visibility.Collapsed : Visibility.Visible;
        body.Margin = new Thickness(BodySide, 5, BodySide, FastPierce is null ? 5 : 5 + PierceRoom);      // the words stop above the pierce box
        lines.Children.Clear();
        foreach (var text in face.Signs) lines.Children.Add(new SignText { Text = text, Colour = ink, Dim = dim });
        if (face.CopyLimit is not null) lines.Children.Add(new SignText { Text = face.CopyLimit, Colour = dim ? "#54472f" : "#6e3c00", Dim = dim });
        FitBody();
        // A card with so many words that they do not fit above the pierce box lets the box cover the foot of them instead: the words come first.
        PierceCoversWords = FastPierce is not null && NeededHeight() > CardHeight + 0.5;
        if (PierceCoversWords)
        {
            body.Margin = new Thickness(BodySide, 5, BodySide, 5);
            FitBody();
        }

        string note = face.OnlyForFusing ? "\nPvP does not allow it. It is here only to be fused and cannot be cast." : face.CanPay ? "" : $"\nNot enough {(face.TooLittleMana ? "mana" : "pips")} to cast this card (you can still discard it).";
        string enchant = face.EnchantName is null ? "" : $"\nWith {face.EnchantName} on it.";
        string itemNote = face.IsItem ? "\nAn item card: your gear brings it. It can not be enchanted." : "";
        string fastNote = face.FastPierce > 0 ? $"\nFast PvP: +{Math.Round(face.FastPierce * 100)}% pierce when it is cast." : "";
        string fuses = string.Concat(face.Fuses.Select(f => "\n" + f)) + (face.MadeOf is null ? "" : $"\n{face.MadeOf}.");
        ToolTip = $"{face.Kind}{enchant}{itemNote}\n{string.Join('\n', face.Lines)}\n\n{(face.SchoolPips.Count > 0 ? char.ToUpperInvariant(face.CostWords[0]) + face.CostWords[1..] + ". " : "")}{face.Accuracy}. {face.Where}{(face.TooHigh ? ", so too high for this wizard" : "")}.{fuses}{fastNote}{note}";
    }

    private const string MutedDisc = "#3a342c", MutedInk = "#5c564a";

    private CardLookOf look;

    /// <summary>The panel that holds the cards draws their spikes (<see cref="Spikes"/>), under all of them.</summary>
    internal bool SpikesBelow { get; init; }

    /// <summary>The sun edge, for the panel.</summary>
    internal void Spikes(DrawingContext dc)
    {
        if (NewLook.On && look.Colour is not null) CardLook.Spikes(new LookBoard(dc, RenderBounds), look.SunDamage, 0, 0, look.Dim);
    }

    /// <summary>The frame, the edges and the name of the new look. While a piece of it is painted the card is a plain board in its colour.</summary>
    public override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!NewLook.On || look.Colour is null) return;
        double high = words.RenderBounds.Height;
        if (CardLook.Frame(new LookBoard(dc, RenderBounds), look with { WordsHigh = high, SpikesBelow = SpikesBelow })) return;
        dc.DrawRoundedRectangle(GlTheme.Brush(look.Colour), CardShapes.RoundPen("#1d0b22", 3), new Rect(RenderBounds.X + 1.5, RenderBounds.Y + 1.5, CardWidth - 3, CardHeight - 3), 12, 12);
        dc.DrawRoundedRectangle(GlTheme.Brush("#fff6dc"), null, new Rect(RenderBounds.X + 11, RenderBounds.Y + CardHeight - 18 - high, CardWidth - 22, high), 6, 6);
    }

    private static readonly Dictionary<bool, Brush> Golds = new();

    /// <summary>The border of a treasure card: gold like metal, dark at its ends so it stands apart from a yellow Myth frame.</summary>
    public static Brush TreasureGold(bool dim)
    {
        lock (Golds)
        {
            if (Golds.TryGetValue(dim, out var done)) return done;
            var gold = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
            foreach (var (at, hex) in new[] { (0.0, "#5c3d08"), (0.18, "#f7d76a"), (0.35, "#fff6c8"), (0.5, "#c99418"), (0.68, "#ffe58a"), (0.85, "#a8740c"), (1.0, "#4a3006") })
                gold.GradientStops.Add(new GradientStop(Color.Parse(dim ? Mix(hex, "#7a7a72", 0.5) : hex), at));
            return Golds[dim] = gold;
        }
    }

    /// <summary>It has the gold border of a treasure card.</summary>
    public bool IsTreasureFrame { get; private set; }

    public bool Selected { get; private set; }
    public bool Fits { get; private set; }

    /// <summary>Fast PvP's pierce in its box at the bottom of the picture ("+20%"), or null.</summary>
    public string? FastPierce { get; private set; }

    /// <summary>The pierce box lies over the foot of the words (the card has too many to keep clear of it).</summary>
    public bool PierceCoversWords { get; private set; }

    /// <summary>The word across the bottom of the picture, or null.</summary>
    public string? Banner { get; private set; }
    public IEnumerable<SignText> Lines => lines.Children.Cast<SignText>();
    public string? Letter => letter.Visibility == Visibility.Visible ? letterText.Text : null;
    public string Title => title.Text;
    public double TitleSize => title.FontSize;
    public CardSign Cost => cost;
    public StackPanel SchoolPips => schoolPips;
    public CardSign School => school;
    public CardSign Accuracy => accuracy;
    /// <summary>The blue PvE mark of the bar on the bottom edge (dimmed when the card is not allowed in PvE).</summary>
    public CardSign PveMark => pve;
    /// <summary>The hexagon with the card's level (no number: the card has none).</summary>
    public CardSign LevelBox => level;
    /// <summary>The red PvP mark (dimmed when the card is not allowed in PvP).</summary>
    public CardSign PvpMark => pvp;
    /// <summary>The box of Fast PvP's pierce, on top of the level box. Hidden when there is none.</summary>
    public Border PierceBox => fastPierce;
    public CardSign KindSign => kindSign;
    public CardPicture Picture => picture;

    // ---- the pieces ----

    /// <summary>The sign for what kind of card it is, the same as in the words. Null: there is none, a plain glyph stands there.</summary>
    private static string? SignOf(CardFace face) => face.KindIcon switch
    {
        IconKind.Damage => "damage",
        IconKind.DamageOverTime => "dot",
        IconKind.Heal => "heal",
        IconKind.HealOverTime => "hot",
        IconKind.Blade => "blade",
        IconKind.Weakness => "weakness",
        IconKind.Shield => "shield",
        IconKind.Trap => "trap",
        IconKind.Charm => "charm",
        IconKind.Aura => face.Signs[0].Contains("{badaura}", StringComparison.Ordinal) ? "badaura" : "aura",
        IconKind.Global => "global",
        IconKind.Stun => "stun",
        IconKind.StunBlock => "stunblock",
        IconKind.Absorb => "absorb",
        IconKind.Pips => "pip",
        IconKind.Enchant => "card",
        IconKind.Minion => "minion",
        IconKind.Shadow => face.Signs[0].Contains("{form}", StringComparison.Ordinal) ? "form" : "pact",
        _ => null,
    };

    /// <summary>"100% accuracy" becomes "100%".</summary>
    public static string AccuracyShort(string accuracy)
    {
        int space = accuracy.IndexOf(' ');
        return space > 0 ? accuracy[..space] : accuracy;
    }

    private static readonly Dictionary<string, double> TitleSizes = new(StringComparer.Ordinal);

    /// <summary>The title on one line as large as it goes (from 16.5 down to 13.5), otherwise on two lines (from 13.5 down to 12).
    /// A name too long even then keeps 12 and is trimmed with an ellipsis.</summary>
    public static double TitleFontSize(string title)
    {
        lock (TitleSizes)
        {
            if (TitleSizes.TryGetValue(title, out double known)) return known;
            double found = 12;
            for (double size = 16.5; size >= 12; size -= 0.5)
                if (TitleLines(title, size) == 1 ? size >= 13.5 || TitleFits(title, size) : size <= 13.5 && TitleFits(title, size)) { found = size; break; }
            return TitleSizes[title] = found;
        }
    }

    /// <summary>No word wider than the title's place, at most two lines, and those inside the header.</summary>
    public static bool TitleFits(string title, double size)
    {
        if (title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => CardLetters.Measure(w, size) > TitleWidth - 4)) return false;
        int count = TitleLines(title, size);
        return count <= 2 && count * size * CardLetters.LineSpacing <= HeaderHeight;
    }

    private static int TitleLines(string title, double size) => CardLetters.Measure(title, size) <= TitleWidth - 4 ? 1
        : CardLetters.Lay(title, size, TitleWidth, 9).LineCount;

    /// <summary>One line for each thing the card does, as large as that goes. When it does not go, lines are broken, and the letters step
    /// down until all fit under the picture's minimum height.</summary>
    private void FitBody()
    {
        // The new look leaves free paper beside the words; the few cards with the most words take that too.
        if (!FitBody(BodySide) && BodySide > 2) FitBody(2);
    }

    private bool FitBody(double side)
    {
        body.Margin = new Thickness(side, body.Margin.Top, side, body.Margin.Bottom);
        // Large letters as long as every line stays in one piece and the picture keeps its usual size.
        double room = CardWidth - 2 * Frame - 2 * Side - 2 * 1.8 - 2 * side;
        var all = lines.Children.Cast<SignText>().ToList();
        foreach (double size in new[] { 19, 18, 17, 16, 15, 14.5 })
        {
            foreach (var line in all) line.FontSize = size;
            if (all.All(l => l.LineCount(room) == 1 && l.WidestLine(room) <= room) && all.Sum(l => l.HeightIn(room)) <= UsualWords + 4) return true;
        }
        foreach (double size in new[] { 18, 17, 16, 15, 14, 13, 12 })
        {
            foreach (var line in all) line.FontSize = size;
            if (NeededHeight() <= CardHeight && body.DesiredSize.Height <= (size > 16 ? UsualWords + 14 : MostWords) && all.All(l => l.WidestLine(room) <= room)) return true;
        }
        return false;
    }

    /// <summary>The height this card needs for its words with the smallest picture; at most <see cref="CardHeight"/>
    /// when nothing is cut off.</summary>
    public double NeededHeight()
    {
        words.Measure(new Size(CardWidth - 2 * Frame, double.PositiveInfinity));
        return 2 * Frame + HeaderHeight + ArtMinHeight + Strip + words.DesiredSize.Height + BarRow;
    }

    // ---- colour ----

    /// <summary>The colour of a card that cannot be paid for: less colour, a little darker. Never a sheet laid over it.</summary>
    public static string Tone(string hex, bool dim)
    {
        if (!dim) return hex;
        var c = Color.Parse(hex);
        double grey = 0.30 * c.R + 0.59 * c.G + 0.11 * c.B;
        byte Pull(byte v) => (byte)Math.Clamp(Math.Round((v * 0.32 + grey * 0.68) * 0.9), 0, 255);
        return $"#{Pull(c.R):x2}{Pull(c.G):x2}{Pull(c.B):x2}";
    }

    private static string Mix(string hex, string onto, double amount)
    {
        var a = Color.Parse(hex);
        var b = Color.Parse(onto);
        byte M(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        return $"#{M(a.R, b.R):x2}{M(a.G, b.G):x2}{M(a.B, b.B):x2}";
    }

    /// <summary>The red x at the bottom right of a card while the mouse is on it: discards the card.</summary>
    private sealed class DiscardButton : Element
    {
        private bool shown;

        public DiscardButton()
        {
            Width = 24;
            Height = 24;
            IsHitTestVisible = false;
            ToolTip = "Discard this card";          // as the WPF button
        }

        public event Action? Clicked;

        /// <summary>It is drawn and takes the mouse only while shown (so no new layout is needed when it comes and goes).</summary>
        public bool Shown { get => shown; set { shown = value; IsHitTestVisible = value; } }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            Clicked?.Invoke();
            e.Handled = true;
        }

        public override void OnRender(DrawingContext dc)
        {
            if (!shown) return;
            dc.DrawRectangle(GlTheme.Brush(Palette.Danger), null, RenderBounds);
            var atlas = dc.Fonts.Atlas(true, 16);
            var (w, h) = atlas.Measure("×", kern: true);
            dc.DrawText("×", true, 16, GlTheme.Paper, new Point(RenderBounds.X + (RenderBounds.Width - w) / 2, RenderBounds.Y + (RenderBounds.Height - h) / 2));
        }
    }
}
