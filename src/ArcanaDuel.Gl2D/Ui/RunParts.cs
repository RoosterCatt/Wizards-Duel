using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The parts the pages of a roguelike run share: the head of a page, a card at a size, an event's drawing and the words for a run's standing. The Gl2D twin of the WPF
/// <c>RunParts</c>. Nothing here decides anything about a run. (The toolkit's own <see cref="Run"/> is a piece of text, so a run of the game is a <c>RogueRun</c> in this file.)</summary>
internal static class RunParts
{
    /// <summary>The head of a page: Back (when <paramref name="back"/> is given), Menu and the title.</summary>
    public static StackPanel Head(string title, Action? back)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8), MinHeight = 44 };
        if (back is not null)
        {
            var b = PageParts.Button("Back", back);
            b.Margin = new Thickness(0, 0, 18, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(b);
        }
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(menu);
        var heading = PageParts.Heading(title, 28);
        heading.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(heading);
        return head;
    }

    /// <summary>The page's rows: the head, then the rest (the page is a <see cref="ScreenPage"/>, so its <c>Body</c> is the grid).</summary>
    public static void Rows(Grid page, Element head, Element body)
    {
        page.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        page.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        page.Children.Add(head);
        Grid.SetRow(body, 1);
        page.Children.Add(body);
    }

    /// <summary>A framed board with content, as the panels of the modes page.</summary>
    public static StickerBorder Board(Element content, Thickness? margin = null) => new()
    {
        Child = content, Padding = new Thickness(16, 10, 16, 12), Margin = margin ?? new Thickness(8), CornerRadius = new CornerRadius(12),
        Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
    };

    /// <summary>A card of the game at <paramref name="scale"/> of its natural size (its place in the layout shrinks with it). It only shows: no click, no discard cross on it.</summary>
    /// <summary>Elements in centred rows of at most <paramref name="perRow"/>, one under the other. A <see cref="WrapPanel"/> measured for one row can be arranged in a width that wraps its last element
    /// under the others (and the element below the panel then lands on it); rows made by hand never do. (MEASURED on the pack reward.)</summary>
    public static StackPanel Rows(IEnumerable<Element> items, int perRow)
    {
        var rows = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        StackPanel? row = null;
        int n = 0;
        foreach (var item in items)
        {
            if (n++ % perRow == 0) rows.Children.Add(row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center });
            row!.Children.Add(item);
        }
        return rows;
    }

    public static Element Card(Spell spell, int level, double scale)
    {
        var card = new CardControl { IsHitTestVisible = false };
        card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
        return new PartScale(card, PartScale.Fixed(scale)) { Margin = new Thickness(4), HorizontalAlignment = HorizontalAlignment.Center };
    }

    /// <summary>[P4.2] The picture of a piece of gear, <paramref name="width"/> wide (the 120 x 90 frame of the card pictures): its look is made from its id, slot and school
    /// (<see cref="GearPictures.PartsOf"/>) and drawn by <see cref="CardArt.GearFor"/>. Its frame has the colour of the kind (<see cref="Palette.TierColour"/>). Every place a piece of gear shows uses this. The twin of the WPF <c>RunParts.GearIcon</c>.</summary>
    public static CardPicture GearIcon(Gear piece, double width)
    {
        var picture = new CardPicture { Width = width, Height = width * CardArt.FrameHeight / CardArt.FrameWidth, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Rim = GlTheme.Brush(Palette.TierColour(piece.Tier)) };
        picture.Set(CardArt.GearFor(GearPictures.PartsOf(piece)));
        return picture;
    }

    /// <summary>A piece of gear as a small board: its name, slot, level and school, its stats (at most <paramref name="lines"/> lines, then "and N more"), the deck line and item
    /// cards of the piece, and <paramref name="button"/> under them when there is one (Buy, Take). The words come from <see cref="GearText"/>. The twin of the WPF <c>RunParts.GearTile</c>.</summary>
    public static StickerBorder GearTile(Gear piece, ContentPack pack, ActionButton? button, int lines = 5, double width = 214, double text = 1, bool tip = false, Gear? against = null, string? caption = null)
    {
        var stack = new StackPanel();
        // [P4.2] The picture stands beside the name. The tiles of the bazaar and of a dungeon's prize (one or two lines, a button) have no height to spare, and a narrower name wraps to another line: their picture stands beside the button.
        bool compact = lines <= 2 && button is not null;
        if (caption is not null) stack.Children.Add(PageParts.Text(caption, 14 * text, Palette.Gold, 3, bold: true));
        var name = PageParts.Text(tip ? GearTipLayout.TipName(piece.Name) : piece.Name, 16 * text, Palette.Paper, 1, bold: true);
        name.TextWrapping = TextWrapping.Wrap;
        if (compact) stack.Children.Add(name);
        else
        {
            name.VerticalAlignment = VerticalAlignment.Center;
            var head = new DockPanel();
            head.Children.Add(GearIcon(piece, 58 * text));
            head.Children.Add(name);
            stack.Children.Add(head);
        }
        string school = piece.SchoolOnly ? $"{Palette.SchoolName(piece.School)} only" : "any school";
        stack.Children.Add(PageParts.Text($"{(tip ? GearText.KindAndSlot(piece) : GearText.SlotName(piece.Slot))}, level {piece.Level}, {school}", 13 * text, PageParts.Quiet, 3));
        var rows = against is null ? GearText.Stats(piece).Select(s => ($"{s.Label} {s.Text}", Palette.Paper)).ToList()
            : GearText.Against(against, piece).Select(l => (l.Text, l.Way > 0 ? PageParts.Good : l.Way < 0 ? PageParts.Bad : Palette.Paper)).ToList();
        if ((against is null || piece.Slot != "deck") && GearText.DeckLine(piece) is { } deck) rows.Add((deck, Palette.Paper));
        rows.AddRange(GearText.Cards(piece, pack).Select(c => ($"Item card: {c}", Palette.Paper)));
        foreach (var (row, colour) in rows.Take(lines))
        {
            var line = PageParts.Text(row, 13 * text, colour, 1);
            line.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(line);
        }
        if (rows.Count > lines) stack.Children.Add(PageParts.Text($"and {rows.Count - lines} more", 12 * text, PageParts.Quiet, 1));
        if (button is not null)
        {
            button.HorizontalAlignment = HorizontalAlignment.Center;
            button.Margin = new Thickness(0, 6, 0, 0);
            if (compact)
            {
                var foot = new DockPanel();
                var icon = GearIcon(piece, 40 * text);
                icon.Margin = new Thickness(0, 6, 6, 0);
                foot.Children.Add(icon);
                foot.Children.Add(button);
                stack.Children.Add(foot);
            }
            else stack.Children.Add(button);
        }
        return new StickerBorder
        {
            Child = stack, Width = width, Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(4), CornerRadius = new CornerRadius(10),
            Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Palette.TierColour(piece.Tier)), BorderThickness = new Thickness(3),
        };
    }

    /// <summary>[U1] Shows all of a piece's words (every stat, the deck line, every item card: the tile cuts them at a few lines) while the mouse rests on <paramref name="on"/>. The words are
    /// the same <see cref="GearTile"/> lines, with no button; the tip is only made when it is wanted. The twin of the WPF <c>RunParts.GearTip</c>.
    /// <para>[item 5] It stands beside the item (<see cref="HoverTip.Side.Beside"/>), so it is never over the pointer, and it is cut to the screen's height with "and N more" when it is made
    /// (<see cref="GearTipCard"/>); a long name ends in an ellipsis. A piece that fits says every word.</para>
    /// <para>[user, playtest of 0.8.4.4] With <paramref name="worn"/> (<see cref="RunGear.WornFor"/>) the tip shows both pieces side by side for as long as Shift is held.</para></summary>
    public static void GearTip(Element on, Gear piece, ContentPack pack, Gear? worn = null)
    {
        bool Shifted() => on.OwnerHost?.ShiftHeld == true;
        on.ToolTip = new HoverTip(250, () => GearTipCard(piece, pack, on.OwnerHost?.Root is { } root ? GearTipLayout.MaxHeight(root.RenderBounds.Height) : double.PositiveInfinity, worn, Shifted()),
            HoverTip.Side.Beside, () => HoverTip.OnScreen(on), worn is null ? null : Shifted);
    }

    /// <summary>The piece and the worn one side by side: what is better in green, what is worse in red. Both are cut at the same line when the screen is too low.</summary>
    private static StackPanel GearPairCard(Gear piece, Gear worn, ContentPack pack, double maxHeight)
    {
        for (int lines = Math.Max(GearText.Against(worn, piece).Count + GearText.Cards(piece, pack).Count, GearTipLayout.RowCount(worn, pack)) + 1; ; lines--)
        {
            var both = new StackPanel { Orientation = Orientation.Horizontal };
            both.Children.Add(GearTile(piece, pack, null, lines, width: 250, tip: true, against: worn, caption: GearText.ThisOne));
            both.Children.Add(GearTile(worn, pack, null, lines, width: 250, tip: true, caption: GearText.YouWear));
            if (lines <= 0 || double.IsInfinity(maxHeight)) return both;
            both.Measure(new Size(10000, 10000));
            if (both.DesiredSize.Height <= maxHeight) return both;
        }
    }

    /// <summary>[item 5] The tip's board: every line of the piece, or as many as fit <paramref name="maxHeight"/> (the rest as "and N more"). The twin of the WPF <c>RunParts.GearTipCard</c>.</summary>
    internal static Element GearTipCard(Gear piece, ContentPack pack, double maxHeight, Gear? worn = null, bool shifted = false)
    {
        if (worn is null) return GearOneCard(piece, pack, maxHeight);
        if (shifted) return GearPairCard(piece, worn, pack, maxHeight);
        var card = GearOneCard(piece, pack, maxHeight - 19 * PageParts.TextScale);
        var hint = PageParts.Text(GearText.HoldShift, 13, Palette.Gold, 0);
        hint.Margin = new Thickness(0, 3, 0, 0);
        ((StackPanel)card.Child!).Children.Add(hint);
        return card;
    }

    private static StickerBorder GearOneCard(Gear piece, ContentPack pack, double maxHeight)
    {
        int rows = GearTipLayout.RowCount(piece, pack);
        // The cards the piece gives, drawn under its words where there is room for them (playtest of 0.8.4.4: a name alone says nothing). The words come first.
        if (piece.ItemCards.Count > 0)
        {
            var with = GearTile(piece, pack, null, lines: rows, width: 300, tip: true);
            var shown = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            foreach (var given in piece.ItemCards) shown.Children.Add(Card(pack.Spell(given.SpellId), piece.Level, 0.55));
            ((StackPanel)with.Child!).Children.Add(shown);
            with.Measure(new Size(10000, 10000));
            if (double.IsInfinity(maxHeight) || with.DesiredSize.Height <= maxHeight) return with;
        }
        StickerBorder card;
        for (int lines = rows; ; lines--)
        {
            card = GearTile(piece, pack, null, lines: lines, width: 300, tip: true);
            if (lines <= 0 || double.IsInfinity(maxHeight)) break;
            card.Measure(new Size(10000, 10000));
            if (card.DesiredSize.Height <= maxHeight) break;
        }
        return card;
    }

    // ---- the stage of an event page (C7): one framed board, laid out at a fixed size and scaled to the window ----

    /// <summary>[ours] The size the board of an event page is laid out at. <see cref="Stage"/> scales it to the room of the window (up to <see cref="MostScale"/> times, down to fit).</summary>
    public const double StageWidth = 1200, StageHeight = 620;

    /// <summary>[ours] The most a stage grows on a big window.</summary>
    public const double MostScale = 1.7;

    /// <summary>The framed board of an event page with <paramref name="content"/> in it, in a box that scales it as large as the room allows (the words, pictures and buttons together).
    /// The twin of the WPF <c>Stage</c> (a Viewbox there; <see cref="PartScale"/> here, which also maps the mouse back).</summary>
    public static PartScale Stage(Element content, double width = StageWidth, double height = StageHeight)
    {
        var board = new StickerBorder
        {
            Child = content, Width = width, Height = height, Padding = new Thickness(26, 20, 26, 22), CornerRadius = new CornerRadius(14),
            Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
        return new PartScale(board, (room, natural) => Math.Clamp(Math.Min(Ratio(room.Width, natural.Width), Ratio(room.Height, natural.Height)), 0.3, MostScale))
            { Margin = new Thickness(12), Centre = true };
    }

    private static double Ratio(double room, double size) => size <= 0 || double.IsInfinity(room) ? double.PositiveInfinity : room / size;

    /// <summary>[user 2026-12-22] The bottles of the purple potion as one button, full ones first: a click drinks one (<see cref="RunPotion"/>). Dark when a click would do nothing; under the mouse it says why.</summary>
    public static ActionButton Potion(RogueRun run, ContentPack? pack, Action drink, double width = 56)
    {
        var cards = pack ?? SampleContent.StarterPack;
        var picture = new CardPicture { Width = width, Height = width * CardArt.FrameHeight / CardArt.FrameWidth };
        picture.Set(CardArt.For($"rogue.potion.{run.FullBottles}of{run.Bottles}", Palette.SchoolColour(run.School)));
        var b = new PictureButton(picture) { Padding = new Thickness(3, 0, 3, 0), Margin = new Thickness(0), IsEnabled = RunPotion.WhyNot(run, cards) is null, ToolTip = RunWords.PotionTip(run, cards) };
        b.Picked = b.IsEnabled;
        b.Click += drink;
        return b;
    }

    /// <summary>Health and mana with the bottles on their right; the block gets no higher for them.</summary>
    public static Element Beside(Element lines, ActionButton? potion)
    {
        if (potion is null) return lines;
        var both = new Grid();
        both.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        both.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        both.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        both.Children.Add(lines);
        Grid.SetColumn(potion, 1);
        (potion.HorizontalAlignment, potion.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Bottom);
        both.Children.Add(potion);
        return both;
    }

    /// <summary>The wizard's standing as a block: level, a health bar, health, mana (<see cref="RunWords"/>) and gold.</summary>
    public static StackPanel Wizard(RogueRun run, double width, string mana, ActionButton? potion = null)
    {
        int max = MaxHealth(run);
        var stack = new StackPanel { Width = width, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(PageParts.Text($"Your {Palette.SchoolName(run.School)} wizard", 17, PageParts.Quiet, 2));
        stack.Children.Add(PageParts.Text($"Level {run.Level}", 26, Palette.Paper, 4, bold: true));
        var bar = new Grid { Height = 14, Margin = new Thickness(0, 0, 0, 4) };
        bar.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        bar.Children.Add(new Border { Height = 14, Background = GlTheme.Brush(Palette.FeltDeep), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(7) });
        bar.Children.Add(new Border
        {
            Height = 14, Background = GlTheme.Brush("#5fae5a"), CornerRadius = new CornerRadius(7), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1.5),
            Width = Math.Max(0, (width - 3) * Math.Clamp(max <= 0 ? 0 : (double)run.Health / max, 0, 1)),
        });
        stack.Children.Add(NewLook.On ? new LookBar(max <= 0 ? 0 : (double)run.Health / max, PageGrounds.Health) { Width = width, Height = 14, Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left } : bar);
        if (NewLook.On && PageGrounds.Share(mana) is { } left) stack.Children.Add(new LookBar(left, PageGrounds.Mana) { Width = width, Height = 14, Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left });
        var lines = new StackPanel();
        lines.Children.Add(PageParts.Text($"Health {run.Health} of {max}", 19, Palette.Paper, 2));
        if (mana.Length > 0) lines.Children.Add(PageParts.Text(mana, 19, Palette.Paper, 2));
        lines.Children.Add(PageParts.Text($"{run.Gold} gold", 21, Palette.Gold, 0, bold: true));
        stack.Children.Add(Beside(lines, potion));
        return stack;
    }

    /// <summary>The usual event board: the event's drawing large on the left with the wizard under it (when <paramref name="run"/> is given), and on the right the
    /// <paramref name="title"/>, a <paramref name="lead"/> line, the <paramref name="content"/> and the <paramref name="actions"/> (at the bottom).</summary>
    public static PartScale Standard(RogueRun? run, ContentPack? pack, EventKind kind, string title, string? lead, Element content, Element? actions = null, string? school = null, bool dim = false,
        VerticalAlignment place = VerticalAlignment.Center, ActionButton? potion = null)
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(390)));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 28, 0) };
        var picture = Picture(kind, run?.School ?? school ?? "fire", 360, dim);
        (picture.HorizontalAlignment, picture.Margin) = (HorizontalAlignment.Center, new Thickness(0, 0, 0, 20));
        left.Children.Add(picture);
        if (run is not null) left.Children.Add(Wizard(run, 330, Mana(run, pack), potion));
        grid.Children.Add(left);

        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        right.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        right.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var head = new StackPanel();
        head.Children.Add(PageParts.Text(title, 34, Palette.Paper, 6, bold: true));
        if (lead is not null) head.Children.Add(Words(lead, 21, Palette.Paper, 10)); else head.Margin = new Thickness(0, 0, 0, 14);
        right.Children.Add(head);
        content.VerticalAlignment = place;
        Grid.SetRow(content, 1);
        right.Children.Add(content);
        if (actions is not null)
        {
            Grid.SetRow(actions, 2);
            right.Children.Add(actions);
        }
        Grid.SetColumn(right, 1);
        grid.Children.Add(right);
        return Stage(grid);
    }

    /// <summary>The big board of an event page (Fight, Continue, Open the chest).</summary>
    public static ActionButton Big(string text, Action click, bool primary = true)
    {
        var b = PageParts.Button(text, click, primary);
        b.FontSize = 22;
        b.Padding = new Thickness(30, 9, 30, 11);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.Margin = new Thickness(0, 6, 14, 0);
        return b;
    }

    /// <summary>What a fight's wizard is called on a tag: the kind of a character, else elite or regular.</summary>
    public static string TagOf(FightSeatInfo seat) => seat.Kind switch
    {
        RoguelikeKind.Boss => "Boss", RoguelikeKind.Miniboss => "Miniboss", RoguelikeKind.Elite => "Elite", RoguelikeKind.Regular => "Regular", _ => seat.Elite ? "Elite" : "Regular",
    };

    /// <summary>The name a fight's wizard is shown under: the character's own, else "Fire wizard".</summary>
    public static string NameOf(FightSeatInfo seat) => seat.Name ?? $"{Palette.SchoolName(seat.School)} wizard";

    /// <summary>One wizard of a fight as a small board: its picture (the character's own drawing, else the mark of its school), name, level and tag.</summary>
    public static StickerBorder FoeTile(FightSeatInfo seat, double width, string tag, bool slim = false)
    {
        double pw = slim ? 64 : width - 28, ph = pw * CardArt.FrameHeight / CardArt.FrameWidth;
        Element picture;
        string? drawing = seat.CharacterId is { } character ? new[] { RunFoes.DrawingOf(character, seat.Looks), character }.FirstOrDefault(CardArt.Has) : null;
        if (drawing is null && !slim && PaintedArt.Has($"wizard.{seat.School}.stand")) drawing = $"wizard.{seat.School}.stand";
        if (drawing is not null)
        {
            var drawn = new CardPicture { Width = pw, Height = ph };
            drawn.Set(CardArt.For(drawing, Palette.SchoolColour(seat.School)));
            picture = drawn;
        }
        else
        {
            var mark = CardBrowser.SchoolMark(seat.School, ph * 0.86);
            (mark.Margin, mark.HorizontalAlignment) = (new Thickness(0), HorizontalAlignment.Center);
            var frame = new Grid { Width = pw, Height = ph };
            frame.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
            frame.Children.Add(mark);
            picture = frame;
        }
        string name = NameOf(seat);
        string tagColour = tag is "Elite" or "Miniboss" or "Boss" ? Palette.Gold : PageParts.Quiet;
        Element inside;
        if (slim)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            var named = PageParts.Text(name, 18, Palette.Paper, 0, bold: true);
            (named.TextWrapping, named.MaxWidth) = (TextWrapping.Wrap, width - pw - 36);
            words.Children.Add(named);
            words.Children.Add(PageParts.Text($"Level {seat.Level}", 16, tagColour, 0));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(picture);
            row.Children.Add(words);
            inside = row;
        }
        else
        {
            var stack = new StackPanel();
            stack.Children.Add(picture);
            var nameText = PageParts.Text(name, 18, Palette.Paper, 1, bold: true);
            (nameText.TextWrapping, nameText.CentreLines) = (TextWrapping.Wrap, true);
            nameText.Margin = new Thickness(0, 6, 0, 1);
            nameText.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(nameText);
            foreach (var (text, size, colour) in new[] { ($"Level {seat.Level}", 17.0, Palette.Paper), (tag, 15.0, tagColour) })
            {
                var line = PageParts.Text(text, size, colour, 0);
                line.HorizontalAlignment = HorizontalAlignment.Center;
                stack.Children.Add(line);
            }
            inside = stack;
        }
        return new StickerBorder
        {
            Child = inside, Width = width, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(5), CornerRadius = new CornerRadius(10),
            Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
    }

    /// <summary>Who is in a fight: the player's side (the player and any computer teammates, when there are some) and the enemies, as boards in rows. <paramref name="tiles"/> gets each
    /// tile under its name (<c>Foe_0</c>, <c>Mate_You</c>, <c>Mate_0</c> ... as the WPF automation ids).</summary>
    public static StackPanel Seats(RogueRun run, IReadOnlyList<FightSeatInfo> mates, IReadOnlyList<FightSeatInfo> foes, IDictionary<string, Element> tiles, double soloWidth = 280)
    {
        double width = foes.Count > 3 ? 168 : foes.Count == 1 ? soloWidth : foes.Count == 2 ? 214 : 200;
        double mateWidth = mates.Count > 2 && mates.All(m => m.Name is null) ? 178 : 238;        // four a side stand in one row: a second row has no room above the enemies (the name of a person needs the wide tile; their page scrolls)
        var stack = new StackPanel();
        if (mates.Count > 0)
        {
            stack.Children.Add(PageParts.Text("Your side", 19, Palette.Paper, 2, bold: true));
            var side = new WrapPanel();
            var you = FoeTile(new FightSeatInfo(run.School, run.Level, "You", null, null, false), mateWidth, "your wizard", slim: true);
            tiles["Mate_You"] = you;
            side.Children.Add(you);
            for (int i = 0; i < mates.Count; i++)
            {
                var tile = FoeTile(mates[i], mateWidth, "teammate", slim: true);
                tiles[$"Mate_{i}"] = tile;
                side.Children.Add(tile);
            }
            stack.Children.Add(side);
        }
        var heading = PageParts.Text(foes.Count == 1 ? "Your enemy" : "Your enemies", 19, Palette.Paper, 2, bold: true);
        if (mates.Count > 0) heading.Margin = new Thickness(0, 8, 0, 2);
        stack.Children.Add(heading);
        var row = new WrapPanel();
        for (int i = 0; i < foes.Count; i++)
        {
            var tile = FoeTile(foes[i], width, TagOf(foes[i]));
            tiles[$"Foe_{i}"] = tile;
            row.Children.Add(tile);
        }
        stack.Children.Add(row);
        return stack;
    }

    public static string KindName(EventKind kind) => kind switch
    {
        EventKind.Duel => "Duel", EventKind.PvPDuel => "PvP duel", EventKind.Mystery => "Mystery", EventKind.Bazaar => "Bazaar",
        EventKind.Dungeon => "Dungeon", EventKind.Campfire => "Campfire", EventKind.Treasure => "Chest", _ => "Boss",
    };

    /// <summary>The id of the drawing of an event kind in the card file (the <c>rogue.*</c> doodles are shared with the WPF game).</summary>
    internal static string DoodleOf(EventKind kind) => kind switch
    {
        EventKind.Duel => "rogue.duel", EventKind.PvPDuel => "rogue.pvp", EventKind.Mystery => "rogue.mystery", EventKind.Bazaar => "rogue.bazaar",
        EventKind.Dungeon => "rogue.dungeon", EventKind.Campfire => "rogue.campfire", EventKind.Treasure => "rogue.chest", _ => "rogue.boss",
    };

    /// <summary>The drawing of an event kind, in the school's colour, <paramref name="size"/> wide.</summary>
    public static CardPicture Picture(EventKind kind, string school, double size, bool dim = false)
    {
        var picture = new CardPicture { Width = size, Height = size * CardArt.FrameHeight / CardArt.FrameWidth };
        picture.Set(CardArt.For(DoodleOf(kind), Palette.SchoolColour(school), dim));
        return picture;
    }

    /// <summary>The most health the wizard has: the level's own and what the worn gear adds (<see cref="RunGear.MaxHealth"/>, C7).</summary>
    public static int MaxHealth(RogueRun run) => RunGear.MaxHealth(run);

    /// <summary>[U38] The "Equip" tick box of a gear page (chest, dungeon prize, bazaar): ticked as <paramref name="on"/> says (the "Equip new gear" setting), and <paramref name="changed"/> hears each tick
    /// and untick. It only decides, for this page's pieces, whether a gained piece is put on (<see cref="RunGear.Gain"/>) or goes to the bag: it never touches the setting. The twin of the WPF
    /// <c>RunParts.EquipTick</c>; the words are paper-coloured because the box sits on the felt.</summary>
    public static Sketch.OptionBox EquipTick(bool on, Action<bool> changed)
    {
        var box = new Sketch.OptionBox("Equip", Palette.Paper) { Margin = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsOn = on };
        box.Changed += changed;
        return box;
    }

    /// <summary>"Level 12, health 500 of 600, mana 80 of 120, 40 gold".</summary>
    public static string Standing(RogueRun run, ContentPack? pack) => $"Level {run.Level}, health {run.Health} of {MaxHealth(run)}, {SmallMana(run, pack)}{run.Gold} gold";

    /// <summary>"Mana 80 of 120"; without a pack the gear of the card file counts.</summary>
    public static string Mana(RogueRun run, ContentPack? pack) => RunWords.Mana(run, pack ?? SampleContent.StarterPack);
    /// <summary>The same in the middle of a line.</summary>
    /// <summary>"mana 80 of 120, " in a list; "" in a run without mana.</summary>
    public static string SmallMana(RogueRun run, ContentPack? pack) => run.ManaOff ? "" : $"m{Mana(run, pack)[1..]}, ";

    public static TextBlock Words(string text, double size = 17, string colour = Palette.Paper, double bottom = 8) => PageParts.Text(text, size, colour, bottom);

    /// <summary>The scale of a part that may only shrink: to the room it is given, both ways (a Viewbox that is DownOnly). The same rule as the modes page's.</summary>
    public static double Fit(Size natural, Size room)
    {
        double k = 1;
        if (!double.IsInfinity(room.Width) && natural.Width > room.Width) k = room.Width / natural.Width;
        if (!double.IsInfinity(room.Height) && natural.Height > room.Height) k = Math.Min(k, room.Height / natural.Height);
        return Math.Max(0.1, k);
    }
}
