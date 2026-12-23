using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;

// The smoke tests (tests/ArcanaDuel.App.Tests) build the real screens and measure the real card.
[assembly: InternalsVisibleTo("ArcanaDuel.App.Tests")]

namespace ArcanaDuel.App.Ui;

/// <summary>One card face, laid out like a spell card in Wizard101 and drawn by us. A brushed frame in the school's colour; the name across the
/// top; the picture on parchment, with the pip cost on a stone triangle (top left, the school pips it asks for beside it), the school's mark (top right), the accuracy on a disc
/// (bottom left), above it the letter of a card with several versions, the kind of card on a square (bottom right) and, in a bar on the bottom edge, a blue round mark for PvE, a hexagon with the wizard level of the card (empty when
/// it has none) and a red round mark for PvP (a mode the card is not allowed in is dimmed, never crossed out); then parchment with what the card does, short and with signs (the tooltip says it in plain words). A treasure card has a gold frame and says so, and a card with an enchant on it says so too; a card made out of two has a frame in two colours, and one that can be fused says that. A card the player cannot pay for
/// has its colour lowered (no sheet laid over it) and its pip number in red; it can still be read and discarded. Left click picks, right
/// click (or the hover x) discards.</summary>
internal sealed class CardControl : Border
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
    internal const string CannotPay = "#ff5a45";

    public int CardId { get; private set; }

    public event Action<int>? Picked;
    public event Action<int>? DiscardRequested;

    private readonly OutlineText _title = new() { Lines = 2, EdgeWidth = 2.6, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _header;
    private readonly Border _art;
    private readonly CardPicture _picture = new();
    private readonly CardSign _cost = new(CardSignKind.Pips, 46, 42, 22);
    private readonly StackPanel _schoolPips = new() { Orientation = Orientation.Horizontal };
    private readonly CardSign _school = new(CardSignKind.Ring, 35, 35);
    private readonly CardSign _accuracy = new(CardSignKind.Accuracy, 35, 35, 13.5);
    private readonly CardSign _kindSign = new(CardSignKind.Kind, 31, 31);
    private readonly CardSign _pve = new(CardSignKind.PvEMark, 21, 21);
    private readonly CardSign _level = new(CardSignKind.LevelBox, 36, LevelBoxHeight, 12.5);
    private readonly CardSign _pvp = new(CardSignKind.PvPMark, 21, 21);
    private readonly StackPanel _bar = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, BarLift), IsHitTestVisible = false };
    private readonly TextBlock _letterText = Theme.Label("", 14, Theme.Heading, CardStuff.Number, bold: true);
    private readonly Border _letter;
    private readonly Border _words;
    private readonly Grid _body = new() { Margin = new Thickness(2, 5, 2, 5), MinHeight = UsualWords };
    private readonly StackPanel _lines = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _discard;
    private readonly TextBlock _bannerText = Theme.Label("", 12, Theme.Heading, Palette.Ink, bold: true);
    private readonly Border _banner;
    private readonly Border _noMana;
    private readonly SignText _fastPierceText = new() { FontSize = 12, Colour = "#fff4d6" };
    private readonly Border _fastPierce;

    public CardControl()
    {
        Width = CardWidth;
        Height = CardHeight;
        CornerRadius = new CornerRadius(9);
        BorderThickness = new Thickness(Frame);
        SnapsToDevicePixels = true;
        ClipToBounds = !NewLook.On;      // the signs and the spikes of the new look stand out of the card
        Cursor = Cursors.Hand;

        _header = new Border { Child = _title, Height = HeaderHeight, Padding = new Thickness(Side, 0, Side, 1) };

        // The picture with the stone signs on its corners.
        _art = new Border { Child = _picture, BorderThickness = new Thickness(1.8), CornerRadius = new CornerRadius(2) };
        _bannerText.TextWrapping = TextWrapping.NoWrap;
        _banner = new Border
        {
            Child = _bannerText, Padding = new Thickness(8, 0, 8, 1), CornerRadius = new CornerRadius(4),
            BorderBrush = Theme.Brush(CardStuff.Edge), BorderThickness = new Thickness(1.2), Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, -Out - 1),
        };
        // The one reason a card is grey that nothing else on it shows: the cost in red says pips, the mana stands nowhere on the card.
        _noMana = new Border
        {
            Child = Theme.Label(WhyNot.NotEnoughMana, 13, Theme.Heading, "#ffffff", bold: true), Padding = new Thickness(8, 2, 8, 3), CornerRadius = new CornerRadius(4),
            Background = Theme.Brush("#8c1c14"), BorderBrush = Theme.Brush("#ffd9c9"), BorderThickness = new Thickness(1.3), Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
        };
        var picture = new Grid { Margin = new Thickness(Side, 0, Side, Strip), MinHeight = ArtMinHeight };
        void Put(CardSign sign, HorizontalAlignment h, VerticalAlignment v, Thickness margin)
        {
            (sign.HorizontalAlignment, sign.VerticalAlignment, sign.Margin) = (h, v, margin);
            picture.Children.Add(sign);
        }
        picture.Children.Add(_art);
        _letterText.HorizontalAlignment = HorizontalAlignment.Center;
        _letterText.VerticalAlignment = VerticalAlignment.Center;
        _letter = new Border
        {
            Child = _letterText, Width = 23, Height = 23, CornerRadius = new CornerRadius(12), Background = Theme.Brush("#34405c"), BorderBrush = Theme.Brush(CardStuff.Edge), BorderThickness = new Thickness(1.6),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-2, 6, 0, 0), Visibility = Visibility.Collapsed,
        };
        picture.Children.Add(_letter);
        Put(_cost, HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(-Out + 2, -Out + 2, 0, 0));
        (_schoolPips.HorizontalAlignment, _schoolPips.VerticalAlignment, _schoolPips.Margin) = (HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(36, -2, 0, 0));
        picture.Children.Add(_schoolPips);
        Put(_school, HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, -Out, -Out + 3, 0));
        Put(_accuracy, HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(-Out + 3, 0, 0, -Out));
        Put(_kindSign, HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, -Out + 3, -Out));
        picture.Children.Add(_banner);
        picture.Children.Add(_noMana);
        // The bar on the bottom edge: PvE mark, level box, PvP mark (the marks tuck under the box's points).
        foreach (var part in new[] { _pve, _level, _pvp }) { part.VerticalAlignment = VerticalAlignment.Center; _bar.Children.Add(part); }
        _pve.Margin = new Thickness(0, 0, -3, 0);
        _pvp.Margin = new Thickness(-3, 0, 0, 0);
        // Fast PvP's pierce (user, 2026-12-05 night; 2026-12-07: on top of the level box): a box of its own standing on the level box, so it is not read as
        // part of the card. The words keep clear of it (PierceRoom).
        _fastPierce = new Border
        {
            Child = _fastPierceText, Padding = new Thickness(5, 0, 6, 1), CornerRadius = new CornerRadius(4), Background = Theme.Brush("#2c2f4a"),
            BorderBrush = Theme.Brush(Sketch.Rim), BorderThickness = new Thickness(1.3), Visibility = Visibility.Collapsed,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
            Margin = new Thickness(0, 0, 0, LevelBoxHeight + BarLift),
        };

        _body.Children.Add(_lines);
        _words = new Border
        {
            Child = _body, BorderThickness = new Thickness(1.8), CornerRadius = new CornerRadius(2), Margin = new Thickness(Side, 0, Side, 0),
        };

        var content = new Grid();
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BarRow) });
        Grid.SetRow(_header, 0);
        Grid.SetRow(picture, 1);
        Grid.SetRow(_words, 2);
        content.Children.Add(_header);
        content.Children.Add(_words);
        content.Children.Add(picture);          // last: its signs lie over the header and the words

        if (NewLook.On)
        {
            // The new look puts the signs a little further out and draws the frame and the name itself (OnRender).
            (_cost.Margin, _school.Margin, _accuracy.Margin, _kindSign.Margin) = (new Thickness(-11, -2, 0, 0), new Thickness(0, -4.5, -9.5, 0), new Thickness(-9, 0, 0, -11.5), new Thickness(0, 0, -7, -7.5));
            _title.Visibility = Visibility.Hidden;
            _letterText.Visibility = Visibility.Collapsed;
            (_letter.Background, _letter.BorderBrush, _letter.Child) = (null, null, new LookSpot((on, x, y) => CardLook.Letter(on, x, y, _letterText.Text)));
            _banner.BorderBrush = Theme.Brush("#1d0b22");
            _banner.BorderThickness = new Thickness(2);
        }

        _discard = new Button
        {
            Content = "×", Width = 24, Height = 24, FontSize = 16, FontWeight = FontWeights.Bold, Padding = new Thickness(0),
            Foreground = Theme.Paper, Background = Theme.Brush(Palette.Danger), BorderThickness = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 4, 4), Visibility = Visibility.Collapsed, Cursor = Cursors.Hand,
            ToolTip = "Discard this card",
        };
        _discard.Click += (_, e) => { DiscardRequested?.Invoke(CardId); e.Handled = true; };

        var root = new Grid();
        root.Children.Add(content);
        root.Children.Add(_bar);
        root.Children.Add(_fastPierce);
        root.Children.Add(_discard);
        Child = root;

        MouseLeftButtonDown += (_, e) => { Picked?.Invoke(CardId); e.Handled = true; };
        MouseRightButtonDown += (_, e) => { DiscardRequested?.Invoke(CardId); e.Handled = true; };
        MouseEnter += (_, _) => _discard.Visibility = Visibility.Visible;
        MouseLeave += (_, _) => _discard.Visibility = Visibility.Collapsed;
    }

    /// <summary>The faint outline of a hand slot with no card: the same size and the same line width as a card, no words.</summary>
    public static Border EmptySlot() => NewLook.On ? new Border { Width = CardWidth, Height = CardHeight, Background = Brushes.Transparent, Child = new EmptyPlace() } : new Border
    {
        Width = CardWidth, Height = CardHeight, CornerRadius = new CornerRadius(9), Background = Brushes.Transparent,
        BorderBrush = Theme.Brush("#3b7173"), BorderThickness = new Thickness(Frame),
    };

    /// <param name="fits">The card that is picked up goes on this one or together with it.</param>
    public void Update(CardFace face, bool selected, bool fits = false)
    {
        ArgumentNullException.ThrowIfNull(face);
        (CardId, Selected, Fits) = (face.Id, selected, fits);
        bool dim = !face.CanPay;
        bool item = face.IsItem && !face.IsTreasure;           // one plain colour for all of them (user, 2026-12-22)
        string school = Tone(item ? Palette.ItemCard : face.ColourHex, dim);
        string frame = school;      // a treasure card keeps its school and gets a gold border (user, 2026-12-05: Myth ones looked like the rest)
        string paper = Tone("#e0cfa4", dim);
        string ink = dim ? "#454849" : "#2a1b10";
        string number = dim ? "#d9d6b0" : CardStuff.Number;

        Background = item ? Theme.Brush(frame) : face.MakerHex is { } maker && !face.IsTreasure ? CardStuff.PaintedTwo(frame, Tone(maker, dim)) : CardStuff.Painted(frame);
        BorderBrush = selected ? Theme.Brush("#fff07a") : fits ? Theme.Brush("#6dff8f") : face.IsTreasure ? TreasureGold(dim) : Theme.Blend(frame, CardStuff.Shade, 0.72);
        _header.Background = item ? Theme.Brush(Mix(school, CardStuff.Shade, 0.86)) : CardStuff.Painted(Mix(school, CardStuff.Shade, 0.86));
        _art.BorderBrush = _words.BorderBrush = face.IsTreasure ? TreasureGold(dim) : Theme.Blend(frame, CardStuff.Shade, 0.42);
        IsTreasureFrame = face.IsTreasure;

        if (NewLook.On)
        {
            string colour = ArtColours.Fresh(item ? Palette.ItemCard : face.ColourHex);
            _look = new CardLookOf(face.Title, colour, item ? null : face.MakerHex, face.IsTreasure, face.SunDamage, selected, fits, dim, 0);
            (Background, BorderBrush) = (Brushes.Transparent, null);
            _header.Background = null;
            _art.BorderBrush = _words.BorderBrush = null;
            ink = dim ? "#5a4c52" : "#4a1420";
            string schoolMark = face.SchoolId, kind = SignOf(face) is { } own ? "sign." + own : "icon." + face.KindIcon.ToString().ToLowerInvariant();
            _cost.Look = (on, x, y) => CardLook.Pips(on, x, y, face.Cost, dim);
            _school.Look = (on, x, y) => CardLook.School(on, x, y, schoolMark, ArtColours.Fresh(face.ColourHex), dim);
            _accuracy.Look = (on, x, y) => CardLook.Accuracy(on, x, y, AccuracyShort(face.Accuracy), dim);
            _kindSign.Look = (on, x, y) => CardLook.Kind(on, x, y, kind, dim);
            _level.Look = (on, x, y) => CardLook.Modes(on, x, y + 4, face.Standard, _level.Number, face.Advanced, dim);
            InvalidateVisual();
        }

        _title.Text = face.Title;
        _title.FontSize = TitleFontSize(face.Title);
        _title.Foreground = Theme.Brush(dim ? "#dcdcd6" : "#ffffff");

        string artPaper = Mix(Tone("#d6c08c", dim), school, 0.90);
        _art.Background = NewLook.On ? null : CardStuff.Swirl(artPaper, Mix(artPaper, "#6b4a1e", 0.84));
        _picture.Set(Doodles.For(face.SpellId, face.ColourHex, dim, face.Wild));

        _cost.Paint(CardSignKind.Pips, Theme.Brush(CardStuff.StoneDark));
        _cost.Say(face.Cost, dim ? CannotPay : CardStuff.Number);

        _schoolPips.Children.Clear();
        foreach (string pip in face.SchoolPips)
        {
            if (NewLook.On)
            {
                _schoolPips.Children.Add(new LookSpot((on, x, y) => CardLook.School(on, x, y, pip, ArtColours.School(pip) ?? face.ColourHex, dim, 10.5)) { Width = 21, Height = 22 });
                continue;
            }
            var gem = CardBrowser.SchoolMark(pip, 22);
            (gem.Margin, gem.BorderBrush, gem.BorderThickness) = (new Thickness(0, 0, 1, 0), Theme.Brush(dim ? CannotPay : CardStuff.Edge), new Thickness(1.6));
            _schoolPips.Children.Add(gem);
        }

        _school.Paint(CardSignKind.Ring, Theme.Blend(school, CardStuff.Shade, 0.52));
        while (_school.Children.Count > 1) _school.Children.RemoveAt(1);
        var mark = Theme.Blend(school, "#fff6df", 0.22);
        if (!NewLook.On) _school.Children.Add(Palette.IsKnownSchool(face.SchoolId)
            ? new SchoolMarkGlyph(face.SchoolId, mark.Color) { Margin = new Thickness(7.5) }
            : new Border { Margin = new Thickness(11), CornerRadius = new CornerRadius(7), Background = mark });

        _accuracy.Paint(CardSignKind.Accuracy, Theme.Brush(dim ? "#4b5055" : "#34405c"));
        _accuracy.Say(AccuracyShort(face.Accuracy), number);
        _kindSign.Paint(CardSignKind.Kind, Theme.Brush(paper), Theme.Glyph(face.KindIcon), Theme.Brush(dim ? "#4d5152" : DoodlePart.Ink));
        _kindSign.Picture = SignOf(face) is { } sign ? Doodles.Sign(sign, dim) : null;

        // The bar on the bottom edge: where it may be used (a mode it is not allowed in is dimmed, no cross) and the level it asks for (no level: an empty box).
        _pve.Paint(CardSignKind.PvEMark, Theme.Brush(face.Standard ? Tone("#2f6fd0", dim) : MutedDisc), ink: Theme.Brush(face.Standard ? Tone("#e6f0ff", dim) : MutedInk), muted: !face.Standard);
        _pvp.Paint(CardSignKind.PvPMark, Theme.Brush(face.Advanced ? Tone("#b3231b", dim) : MutedDisc), ink: Theme.Brush(face.Advanced ? Tone(CardStuff.StoneLight, dim) : MutedInk), muted: !face.Advanced);
        _level.Paint(CardSignKind.LevelBox, Theme.Brush(dim ? "#4b5055" : "#34405c"));
        _level.Say(face.Level is { } wizardLevel ? wizardLevel.ToString(CultureInfo.InvariantCulture) : "", number);
        _picture.Margin = NewLook.On ? new Thickness(6, 2, 6, -2) : new Thickness(7, 4, 7, 4);

        // A card with versions has its letter on the left of the picture.
        _letterText.Text = face.Letter ?? "";
        _letter.Visibility = face.Letter is null ? Visibility.Collapsed : Visibility.Visible;

        _words.Background = NewLook.On ? null : CardStuff.Parchment(paper);
        _noMana.Visibility = face.TooLittleMana && !face.OnlyForFusing ? Visibility.Visible : Visibility.Collapsed;
        Banner = face.IsTreasure ? "Treasure" : face.EnchantName is not null ? "Enchanted"
            : face.Fuses.Count > 0 ? face.FusesNow ? "Can fuse" : face.OnlyForFusing ? "Only to fuse" : "Fuses later" : face.OnlyForFusing ? "Only to fuse" : face.MakerHex is not null ? face.Versions > 1 ? $"Fusion, {face.Versions} versions" : "Fusion" : face.Versions > 1 ? $"{face.Versions} versions" : face.IsItem ? "Item card" : null;
        _bannerText.Text = Banner ?? "";
        _banner.Background = face.IsTreasure ? Theme.Gold : Theme.Brush(Banner switch { "Can fuse" => "#6dff8f", "Fuses later" or "Only to fuse" => "#ffe27a", _ when face.MakerHex is not null => "#f0d9ff", _ when face.Versions > 1 => "#cfe3ff", "Item card" => Tone("#ffd9ec", dim), _ => Tone("#9fe3c4", dim) });
        _banner.Visibility = Banner is null ? Visibility.Collapsed : Visibility.Visible;
        FastPierce = face.FastPierce > 0 ? $"+{Math.Round(face.FastPierce * 100)}%" : null;
        _fastPierceText.Text = FastPierce is null ? "" : FastPierce + " {pierce}";
        _fastPierceText.Dim = dim;
        _fastPierce.Visibility = FastPierce is null ? Visibility.Collapsed : Visibility.Visible;
        _body.Margin = new Thickness(BodySide, 5, BodySide, FastPierce is null ? 5 : 5 + PierceRoom);      // the words stop above the pierce box
        _lines.Children.Clear();
        foreach (var text in face.Signs) _lines.Children.Add(new SignText { Text = text, Colour = ink, Dim = dim });
        if (face.CopyLimit is not null) _lines.Children.Add(new SignText { Text = face.CopyLimit, Colour = dim ? "#54472f" : "#6e3c00", Dim = dim });
        FitBody();
        // A card with so many words that they do not fit above the pierce box lets the box cover the foot of them instead: the words come first.
        PierceCoversWords = FastPierce is not null && NeededHeight() > CardHeight + 0.5;
        if (PierceCoversWords)
        {
            _body.Margin = new Thickness(BodySide, 5, BodySide, 5);
            FitBody();
        }

        string note = face.OnlyForFusing ? "\nPvP does not allow it. It is here only to be fused and cannot be cast." : face.CanPay ? "" : $"\nNot enough {(face.TooLittleMana ? "mana" : "pips")} to cast this card (you can still discard it).";
        string enchant = face.EnchantName is null ? "" : $"\nWith {face.EnchantName} on it.";
        string itemNote = face.IsItem ? "\nAn item card: your gear brings it. It can not be enchanted." : "";
        string fastNote = face.FastPierce > 0 ? $"\nFast PvP: +{Math.Round(face.FastPierce * 100)}% pierce when it is cast." : "";
        string fuses = string.Concat(face.Fuses.Select(f => "\n" + f)) + (face.MadeOf is null ? "" : $"\n{face.MadeOf}.");
        ToolTip = $"{face.Kind}{enchant}{itemNote}\n{string.Join('\n', face.Lines)}\n\n{(face.SchoolPips.Count > 0 ? char.ToUpperInvariant(face.CostWords[0]) + face.CostWords[1..] + ". " : "")}{face.Accuracy}. {face.Where}{(face.TooHigh ? ", so too high for this wizard" : "")}.{fuses}{fastNote}{note}";
    }

    private CardLookOf _look;

    /// <summary>The panel that holds the cards draws their spikes (<see cref="Spikes"/>), under all of them.</summary>
    internal bool SpikesBelow { get; init; }

    /// <summary>The sun edge, for the panel: with the card's corner at <paramref name="at"/>.</summary>
    internal void Spikes(IBoard on, Vector at)
    {
        if (NewLook.On && _look.Colour is not null) CardLook.Spikes(on, _look.SunDamage, at.X, at.Y, _look.Dim);
    }

    /// <summary>The frame, the edges and the name of the new look. While a piece of it is painted the card is a plain board in its colour.</summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!NewLook.On || _look.Colour is null) return;
        if (CardLook.Frame(new LookBoard(dc, this), _look with { WordsHigh = _words.ActualHeight, SpikesBelow = SpikesBelow })) return;
        dc.DrawRoundedRectangle(Theme.Brush(_look.Colour), DoodlePart.RoundPen("#1d0b22", 3), new Rect(1.5, 1.5, CardWidth - 3, CardHeight - 3), 12, 12);
        dc.DrawRoundedRectangle(Theme.Brush("#fff6dc"), null, new Rect(11, CardHeight - 18 - _words.ActualHeight, CardWidth - 22, _words.ActualHeight), 6, 6);
    }

    /// <summary>The border of a treasure card: gold like metal, dark at its ends so it stands apart from a yellow Myth frame.</summary>
    internal static Brush TreasureGold(bool dim)
    {
        var gold = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        foreach (var (at, hex) in new[] { (0.0, "#5c3d08"), (0.18, "#f7d76a"), (0.35, "#fff6c8"), (0.5, "#c99418"), (0.68, "#ffe58a"), (0.85, "#a8740c"), (1.0, "#4a3006") })
            gold.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(dim ? Mix(hex, "#7a7a72", 0.5) : hex), at));
        gold.Freeze();
        return gold;
    }

    /// <summary>It has the gold border of a treasure card.</summary>
    internal bool IsTreasureFrame { get; private set; }

    internal bool Selected { get; private set; }
    internal bool Fits { get; private set; }
    /// <summary>Fast PvP's pierce in its box at the bottom of the picture ("+20%"), or null.</summary>
    internal string? FastPierce { get; private set; }
    /// <summary>The pierce box lies over the foot of the words (the card has too many to keep clear of it).</summary>
    internal bool PierceCoversWords { get; private set; }

    /// <summary>The word across the bottom of the picture, or null.</summary>
    internal string? Banner { get; private set; }
    internal IEnumerable<SignText> Lines => _lines.Children.Cast<SignText>();
    internal string? Letter => _letter.Visibility == Visibility.Visible ? _letterText.Text : null;
    internal string Title => _title.Text;
    internal double TitleSize => _title.FontSize;
    internal CardSign Cost => _cost;
    internal StackPanel SchoolPips => _schoolPips;
    internal CardSign Accuracy => _accuracy;
    /// <summary>The blue PvE mark of the bar on the bottom edge (dimmed when the card is not allowed in PvE).</summary>
    internal CardSign PveMark => _pve;
    /// <summary>The hexagon with the card's level (no number: the card has none).</summary>
    internal CardSign LevelBox => _level;
    /// <summary>The red PvP mark (dimmed when the card is not allowed in PvP).</summary>
    internal CardSign PvpMark => _pvp;
    /// <summary>The box of Fast PvP's pierce, on top of the level box. Hidden when there is none.</summary>
    internal Border PierceBox => _fastPierce;

    private const string MutedDisc = "#3a342c", MutedInk = "#5c564a";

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
    internal static string AccuracyShort(string accuracy)
    {
        int space = accuracy.IndexOf(' ');
        return space > 0 ? accuracy[..space] : accuracy;
    }

    private static readonly Dictionary<string, double> TitleSizes = new(StringComparer.Ordinal);

    /// <summary>The title on one line as large as it goes (from 16.5 down to 13.5), otherwise on two lines (from 13.5 down to 12).
    /// A name too long even then keeps 12 and is trimmed with an ellipsis.</summary>
    internal static double TitleFontSize(string title)
    {
        if (TitleSizes.TryGetValue(title, out double known)) return known;
        double found = 12;
        for (double size = 16.5; size >= 12; size -= 0.5)
            if (TitleLines(title, size) == 1 ? size >= 13.5 || TitleFits(title, size) : size <= 13.5 && TitleFits(title, size)) { found = size; break; }
        return TitleSizes[title] = found;
    }

    /// <summary>No word wider than the title's place, at most two lines, and those inside the header.</summary>
    internal static bool TitleFits(string title, double size)
    {
        if (title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(w => OneLine(w, size) > TitleWidth - 4)) return false;
        int lines = TitleLines(title, size);
        return lines <= 2 && lines * size * 1.12 <= HeaderHeight;
    }

    private static double OneLine(string text, double size) => OutlineText.Format(text, size, 0, 1).Width;

    private static int TitleLines(string title, double size) => OneLine(title, size) <= TitleWidth - 4 ? 1
        : (int)Math.Round(OutlineText.Format(title, size, TitleWidth, 9).Height / (size * 1.12));

    /// <summary>One line for each thing the card does, as large as that goes. When it does not go, lines are broken, and the letters step
    /// down until all fit under the picture's minimum height.</summary>
    private void FitBody()
    {
        // The new look leaves free paper beside the words; the few cards with the most words take that too.
        if (!FitBody(BodySide) && BodySide > 2) FitBody(2);
    }

    private bool FitBody(double side)
    {
        _body.Margin = new Thickness(side, _body.Margin.Top, side, _body.Margin.Bottom);
        // Large letters as long as every line stays in one piece and the picture keeps its usual size.
        double room = CardWidth - 2 * Frame - 2 * Side - 2 * 1.8 - 2 * side;
        foreach (double size in new[] { 19, 18, 17, 16, 15, 14.5 })
        {
            foreach (SignText line in _lines.Children) line.FontSize = size;
            if (_lines.Children.Cast<SignText>().All(l => l.LineCount(room) == 1 && l.WidestLine(room) <= room)
                && _lines.Children.Cast<SignText>().Sum(l => l.HeightIn(room)) <= UsualWords + 4) return true;
        }
        foreach (double size in new[] { 18, 17, 16, 15, 14, 13, 12 })
        {
            foreach (SignText line in _lines.Children) line.FontSize = size;
            // A new text size only marks the line itself: the panels around it would answer with their old height.
            _lines.InvalidateMeasure();
            _body.InvalidateMeasure();
            _words.InvalidateMeasure();
            if (NeededHeight() <= CardHeight && _body.DesiredSize.Height <= (size > 16 ? UsualWords + 14 : MostWords) && _lines.Children.Cast<SignText>().All(l => l.WidestLine(room) <= room)) return true;
        }
        return false;
    }

    /// <summary>The height this card needs for its words with the smallest picture; at most <see cref="CardHeight"/>
    /// when nothing is cut off.</summary>
    internal double NeededHeight()
    {
        _words.Measure(new Size(CardWidth - 2 * Frame, double.PositiveInfinity));
        return 2 * Frame + HeaderHeight + ArtMinHeight + Strip + _words.DesiredSize.Height + BarRow;
    }

    // ---- colour ----

    /// <summary>The colour of a card that cannot be paid for: less colour, a little darker. Never a sheet laid over it.</summary>
    private static string Tone(string hex, bool dim)
    {
        if (!dim) return hex;
        var c = (Color)ColorConverter.ConvertFromString(hex);
        double grey = 0.30 * c.R + 0.59 * c.G + 0.11 * c.B;
        byte Pull(byte v) => (byte)Math.Clamp(Math.Round((v * 0.32 + grey * 0.68) * 0.9), 0, 255);
        return $"#{Pull(c.R):x2}{Pull(c.G):x2}{Pull(c.B):x2}";
    }

    private static string Mix(string hex, string onto, double amount)
    {
        var a = (Color)ColorConverter.ConvertFromString(hex);
        var b = (Color)ColorConverter.ConvertFromString(onto);
        byte M(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        return $"#{M(a.R, b.R):x2}{M(a.G, b.G):x2}{M(a.B, b.B):x2}";
    }
}
