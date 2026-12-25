using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>The parts the pages of a roguelike run share: the head of a page, a card at a size, an event's drawing and the words for a run's standing.
/// Nothing here decides anything about a run.</summary>
internal static class RunParts
{
    /// <summary>The head of a page: Back (when <paramref name="back"/> is given), Menu and the title.</summary>
    public static StackPanel Head(string title, Action? back)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8), MinHeight = 44 };
        if (back is not null)
        {
            var b = PageParts.Button("Back", "Back", back);
            b.Margin = new Thickness(0, 0, 18, 0);
            b.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(b);
        }
        head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(PageParts.Text(title, 28, Palette.Paper, bold: true).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        return head;
    }

    /// <summary>The page's rows: the head, then the rest.</summary>
    public static void Rows(Grid page, UIElement head, UIElement body, PageGround? ground = null)
    {
        page.Background = Sketch.Felt;
        if (ground is { } on) LookPage.Lay(page, on);
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.Children.Add(head);
        Grid.SetRow(body, 1);
        page.Children.Add(body);
    }

    /// <summary>A framed board with content, as the panels of the modes page.</summary>
    public static StickerBorder Board(UIElement content, Thickness? margin = null) => new()
    {
        Child = content, Padding = new Thickness(16, 10, 16, 12), Margin = margin ?? new Thickness(8), CornerRadius = new CornerRadius(12),
        Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
    };

    /// <summary>A card of the game at <paramref name="scale"/> of its natural size (its place in the layout shrinks with it).</summary>
    public static CardControl Card(Spell spell, int level, double scale)
    {
        var card = new CardControl { Margin = new Thickness(4), LayoutTransform = new ScaleTransform(scale, scale), HorizontalAlignment = HorizontalAlignment.Center };
        card.Update(DisplayModels.Face(new CardView(0, spell, false, true), level), selected: false);
        return card;
    }

    /// <summary>[P4.2] The picture of a piece of gear, <paramref name="width"/> wide (the 120 x 90 frame of the card pictures): its look is made from its id, slot and school
    /// (<see cref="GearPictures.PartsOf"/>) and drawn by <see cref="Doodles.GearFor"/>. Its automation id is <c>GearPicture_&lt;id&gt;</c>. Its frame has the colour of the kind (<see cref="Palette.TierColour"/>). Every place a piece of gear shows uses this.</summary>
    public static CardPicture GearIcon(Gear piece, double width)
    {
        var picture = new CardPicture { Width = width, Height = width * Doodles.FrameHeight / Doodles.FrameWidth, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Rim = Theme.Brush(Palette.TierColour(piece.Tier)) };
        picture.Set(Doodles.GearFor(GearPictures.PartsOf(piece)));
        System.Windows.Automation.AutomationProperties.SetAutomationId(picture, $"GearPicture_{piece.Id}");
        return picture;
    }

    /// <summary>A piece of gear as a small board: its name, slot, level and school, its stats (at most <paramref name="lines"/> lines, then "and N more"), the deck line and item
    /// cards of the piece, and <paramref name="button"/> under them when there is one (Buy, Take). The words come from <see cref="GearText"/>.</summary>
    public static StickerBorder GearTile(Gear piece, ContentPack pack, ActionButton? button, int lines = 5, double width = 214, double text = 1, bool tip = false, Gear? against = null, string? caption = null)
    {
        var stack = new StackPanel();
        // [P4.2] The picture stands beside the name. The tiles of the bazaar and of a dungeon's prize (one or two lines, a button) have no height to spare, and a narrower name wraps to another line: their picture stands beside the button.
        bool compact = lines <= 2 && button is not null;
        if (caption is not null) stack.Children.Add(PageParts.Text(caption, 14 * text, Palette.Gold, 3, bold: true));
        var name = PageParts.Text(tip ? GearTipLayout.TipName(piece.Name) : piece.Name, 16 * text, Palette.Paper, 1, bold: true).With(t => t.TextWrapping = TextWrapping.Wrap);
        if (compact) stack.Children.Add(name);
        else
        {
            var head = new DockPanel();
            head.Children.Add(GearIcon(piece, 58 * text));
            name.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(name);
            stack.Children.Add(head);
        }
        string school = piece.SchoolOnly ? $"{Palette.SchoolName(piece.School)} only" : "any school";
        stack.Children.Add(PageParts.Text($"{(tip ? GearText.KindAndSlot(piece) : GearText.SlotName(piece.Slot))}, level {piece.Level}, {school}", 13 * text, PageParts.Quiet, 3));
        var rows = against is null ? GearText.Stats(piece).Select(s => ($"{s.Label} {s.Text}", Palette.Paper)).ToList()
            : GearText.Against(against, piece).Select(l => (l.Text, l.Way > 0 ? PageParts.Good : l.Way < 0 ? PageParts.Bad : Palette.Paper)).ToList();
        if ((against is null || piece.Slot != "deck") && GearText.DeckLine(piece) is { } deck) rows.Add((deck, Palette.Paper));
        rows.AddRange(GearText.Cards(piece, pack).Select(c => ($"Item card: {c}", Palette.Paper)));
        foreach (var (row, colour) in rows.Take(lines)) stack.Children.Add(PageParts.Text(row, 13 * text, colour, 1).With(t => t.TextWrapping = TextWrapping.Wrap));
        if (rows.Count > lines) stack.Children.Add(PageParts.Text($"and {rows.Count - lines} more", 12 * text, PageParts.Quiet, 1));
        if (button is not null)
        {
            button.HorizontalAlignment = HorizontalAlignment.Center;
            button.Margin = new Thickness(0, 6, 0, 0);
            if (compact)
            {
                var foot = new DockPanel();
                foot.Children.Add(GearIcon(piece, 40 * text).With(p => p.Margin = new Thickness(0, 6, 6, 0)));
                foot.Children.Add(button);
                stack.Children.Add(foot);
            }
            else stack.Children.Add(button);
        }
        var tile = new StickerBorder
        {
            Child = stack, Width = width, Padding = new Thickness(9, 7, 9, 7), Margin = new Thickness(4), CornerRadius = new CornerRadius(10),
            Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush(Palette.TierColour(piece.Tier)), BorderThickness = new Thickness(3),
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(tile, $"Gear_{piece.Id}");
        return tile;
    }

    /// <summary>[U1] Shows all of a piece's words (every stat, the deck line, every item card: the tile cuts them at a few lines) while the mouse rests on <paramref name="on"/>. The words are
    /// the same <see cref="GearTile"/> lines, with no button. Its automation id is <c>GearTip_&lt;id&gt;</c>, so it is never taken for the tile on the page.
    /// <para>[item 5] The tip stands beside the item (on the right, else on the left: <see cref="GearTipLayout.Place"/>), so it is never over the pointer, and when it opens it is cut to the screen's
    /// height with "and N more" (<see cref="FitGearTip"/>) and a long name ends in an ellipsis. A piece that fits (every one of the starter pack on a window of the game's size) says every word.</para>
    /// <para>[user, playtest of 0.8.4.4] With <paramref name="worn"/> (<see cref="RunGear.WornFor"/>) the tip shows both pieces side by side for as long as Shift is held.</para></summary>
    public static void GearTip(FrameworkElement on, Gear piece, ContentPack pack, Gear? worn = null)
    {
        var tip = new ToolTip
        {
            Content = GearTipCard(piece, pack, double.PositiveInfinity, worn), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = false,
            Placement = System.Windows.Controls.Primitives.PlacementMode.Custom,
            CustomPopupPlacementCallback = (popup, target, _) => GearTipPlacement(on, popup, target),
        };
        on.ToolTip = tip;
        on.ToolTipOpening += (_, _) => FitGearTip(on, tip, piece, pack, worn);
        ToolTipService.SetInitialShowDelay(on, 250);
        ToolTipService.SetShowDuration(on, int.MaxValue);
        ToolTipService.SetPlacement(on, System.Windows.Controls.Primitives.PlacementMode.Custom);
        if (worn is null) return;
        Window? listens = null;
        void Shift(object sender, KeyEventArgs e) { if (tip.IsOpen && !e.IsRepeat && e.Key is (Key.LeftShift or Key.RightShift)) FitGearTip(on, tip, piece, pack, worn); }
        tip.Opened += (_, _) =>
        {
            if ((listens = Window.GetWindow(on)) is null) return;
            listens.PreviewKeyDown += Shift;
            listens.PreviewKeyUp += Shift;
        };
        tip.Closed += (_, _) =>
        {
            if (listens is null) return;
            listens.PreviewKeyDown -= Shift;
            listens.PreviewKeyUp -= Shift;
            listens = null;
        };
    }

    /// <summary>Whether Shift is held, for a test; null = the keyboard.</summary>
    internal static Func<bool>? ShiftDown { get; set; }

    private static bool Shifted => ShiftDown?.Invoke() ?? (Keyboard.Modifiers & ModifierKeys.Shift) != 0;

    /// <summary>The piece and the worn one side by side: what is better in green, what is worse in red. Both are cut at the same line when the screen is too low.</summary>
    private static StackPanel GearPairCard(Gear piece, Gear worn, ContentPack pack, double maxHeight)
    {
        for (int lines = Math.Max(GearText.Against(worn, piece).Count + GearText.Cards(piece, pack).Count, GearTipLayout.RowCount(worn, pack)) + 1; ; lines--)
        {
            var both = new StackPanel { Orientation = Orientation.Horizontal };
            var mine = GearTile(worn, pack, null, lines, width: 250, tip: true, caption: GearText.YouWear);
            System.Windows.Automation.AutomationProperties.SetAutomationId(mine, $"GearTipWorn_{worn.Id}");
            var other = GearTile(piece, pack, null, lines, width: 250, tip: true, against: worn, caption: GearText.ThisOne);
            System.Windows.Automation.AutomationProperties.SetAutomationId(other, $"GearTip_{piece.Id}");
            both.Children.Add(other);
            both.Children.Add(mine);
            if (lines <= 0 || double.IsInfinity(maxHeight)) return both;
            both.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (both.DesiredSize.Height <= maxHeight) return both;
        }
    }

    /// <summary>[item 5] The tip's board: every line of the piece, or as many as fit <paramref name="maxHeight"/> (the rest as "and N more"). The name is <see cref="GearTipLayout.TipName"/>.</summary>
    internal static FrameworkElement GearTipCard(Gear piece, ContentPack pack, double maxHeight, Gear? worn = null)
    {
        if (worn is null) return GearOneCard(piece, pack, maxHeight);
        if (Shifted) return GearPairCard(piece, worn, pack, maxHeight);
        var card = GearOneCard(piece, pack, maxHeight - 19 * Theme.TextScale);
        ((StackPanel)card.Child).Children.Add(PageParts.Text(GearText.HoldShift, 13, Palette.Gold, 0).With(t => t.Margin = new Thickness(0, 3, 0, 0)));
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
            ((StackPanel)with.Child).Children.Add(shown);
            with.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (double.IsInfinity(maxHeight) || with.DesiredSize.Height <= maxHeight) {
                System.Windows.Automation.AutomationProperties.SetAutomationId(with, $"GearTip_{piece.Id}");
                return with;
            }
        }
        StickerBorder card;
        for (int lines = rows; ; lines--)
        {
            card = GearTile(piece, pack, null, lines: lines, width: 300, tip: true);
            if (lines <= 0 || double.IsInfinity(maxHeight)) break;
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (card.DesiredSize.Height <= maxHeight) break;
        }
        System.Windows.Automation.AutomationProperties.SetAutomationId(card, $"GearTip_{piece.Id}");
        return card;
    }

    /// <summary>[item 5] What the tip says when it opens: the piece cut (with "and N more") to the room the window and screen leave.</summary>
    internal static void FitGearTip(FrameworkElement on, ToolTip tip, Gear piece, ContentPack pack, Gear? worn = null) =>
        tip.Content = GearTipCard(piece, pack, GearTipLayout.MaxHeight(GearTipBounds(on).Height), worn);

    /// <summary>[item 5] The room a tip may use, in the screen's device-independent units: the window <paramref name="on"/> is in, cut to the screen (the whole screen when it is in no window).</summary>
    internal static Rect GearTipBounds(FrameworkElement on)
    {
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (Window.GetWindow(on)?.Content is not FrameworkElement body || PresentationSource.FromVisual(body) is not { CompositionTarget: { } ct }) return screen;
        var at = ct.TransformFromDevice.Transform(body.PointToScreen(new Point(0, 0)));
        var room = Rect.Intersect(new Rect(at, new Size(body.ActualWidth, body.ActualHeight)), screen);
        return room.IsEmpty ? screen : room;
    }

    /// <summary>[item 5] The tip's place, relative to the item (the way WPF asks): <see cref="GearTipLayout.Place"/> with the item at the origin and the room <see cref="GearTipBounds"/> found.</summary>
    internal static System.Windows.Controls.Primitives.CustomPopupPlacement[] GearTipPlacement(FrameworkElement on, Size popup, Size target)
    {
        var room = GearTipBounds(on);
        var origin = PresentationSource.FromVisual(on) is { CompositionTarget: { } ct } ? ct.TransformFromDevice.Transform(on.PointToScreen(new Point(0, 0))) : new Point(room.X, room.Y);
        var (x, y) = GearTipLayout.Place(0, 0, target.Width, target.Height, popup.Width, popup.Height, room.X - origin.X, room.Y - origin.Y, room.Width, room.Height);
        return new[] { new System.Windows.Controls.Primitives.CustomPopupPlacement(new Point(x, y), System.Windows.Controls.Primitives.PopupPrimaryAxis.None) };
    }

    // ---- the stage of an event page (C7): one framed board, laid out at a fixed size and scaled to the window ----

    /// <summary>[ours] The size the board of an event page is laid out at. <see cref="Stage"/> scales it to the room of the window (up to <see cref="MostScale"/> times, down to fit).</summary>
    public const double StageWidth = 1200, StageHeight = 620;

    /// <summary>[ours] The most a stage grows on a big window.</summary>
    public const double MostScale = 1.7;

    /// <summary>The framed board of an event page with <paramref name="content"/> in it, in a box that scales it as large as the room allows (the words, pictures and buttons together).</summary>
    public static Viewbox Stage(UIElement content, double width = StageWidth, double height = StageHeight)
    {
        var board = new StickerBorder
        {
            Child = content, Width = width, Height = height, Padding = new Thickness(26, 20, 26, 22), CornerRadius = new CornerRadius(14),
            Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
        return new Viewbox
        {
            Child = board, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.Both, MaxWidth = width * MostScale, MaxHeight = height * MostScale,
            Margin = new Thickness(12), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
    }

    /// <summary>[user 2026-12-22] The bottles of the purple potion as one button, full ones first: a click drinks one (<see cref="RunPotion"/>). Dark when a click would do nothing; under the mouse it says why.</summary>
    public static ActionButton Potion(Run run, ContentPack? pack, Action drink, double width = 56)
    {
        var cards = pack ?? SampleContent.StarterPack;
        var picture = new CardPicture { Width = width, Height = width * Doodles.FrameHeight / Doodles.FrameWidth };
        picture.Set(Doodles.For($"rogue.potion.{run.FullBottles}of{run.Bottles}", Palette.SchoolColour(run.School)));
        var b = new ActionButton("") { Content = picture, Padding = new Thickness(3, 0, 3, 0), Margin = new Thickness(0), IsEnabled = RunPotion.WhyNot(run, cards) is null, ToolTip = RunWords.PotionTip(run, cards) };
        b.Picked = b.IsEnabled;
        ToolTipService.SetShowOnDisabled(b, true);
        System.Windows.Automation.AutomationProperties.SetAutomationId(b, "Potion");
        System.Windows.Automation.AutomationProperties.SetName(b, RunWords.PotionTip(run, cards));
        b.Click += (_, _) => drink();
        return b;
    }

    /// <summary>Health and mana with the bottles on their right; the block gets no higher for them.</summary>
    public static UIElement Beside(UIElement lines, ActionButton? potion)
    {
        if (potion is null) return lines;
        var both = new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        both.Children.Add(lines);
        Grid.SetColumn(potion, 1);
        (potion.HorizontalAlignment, potion.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Bottom);
        both.Children.Add(potion);
        return both;
    }

    /// <summary>A bar of the new look: ink all round, and as much of the colour as there is.</summary>
    public static Grid LookBar(double width, double height, double share, string colour)
    {
        var bar = new Grid { Width = width, Height = height, Margin = new Thickness(0, 0, 0, 4), HorizontalAlignment = HorizontalAlignment.Left };
        bar.Children.Add(new InkBar(share, colour));
        return bar;
    }

    internal sealed class InkBar(double share, string colour) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            if (ActualWidth > 4 && ActualHeight > 2) ArcanaDuel.Art.Look.PaperLook.Bar(new LookBoard(dc, this), 0, 0, ActualWidth, ActualHeight, share, colour);
        }
    }

    /// <summary>The wizard's standing as a block: level, a health bar, health, mana (<see cref="RunWords"/>) and gold.</summary>
    public static StackPanel Wizard(Run run, double width, string mana, ActionButton? potion = null)
    {
        int max = MaxHealth(run);
        var stack = new StackPanel { Width = width, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(PageParts.Text($"Your {Palette.SchoolName(run.School)} wizard", 17, PageParts.Quiet, 2));
        stack.Children.Add(PageParts.Text($"Level {run.Level}", 26, Palette.Paper, 4, bold: true));
        var bar = new Grid { Height = 14, Margin = new Thickness(0, 0, 0, 4) };
        bar.Children.Add(new Border { Background = Theme.Brush(Palette.FeltDeep), BorderBrush = Theme.Brush(Sketch.RimDull), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(7) });
        bar.Children.Add(new Border
        {
            Background = Theme.Brush("#5fae5a"), CornerRadius = new CornerRadius(7), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(1.5),
            Width = Math.Max(0, (width - 3) * Math.Clamp(max <= 0 ? 0 : (double)run.Health / max, 0, 1)),
        });
        if (NewLook.On)
        {
            bar = LookBar(width, 14, max <= 0 ? 0 : (double)run.Health / max, PageGrounds.Health);
            if (PageGrounds.Share(mana) is { } left) stack.Children.Add(LookBar(width, 14, left, PageGrounds.Mana));
            stack.Children.Insert(2, bar);
        }
        else stack.Children.Add(bar);
        var lines = new StackPanel();
        lines.Children.Add(PageParts.Text($"Health {run.Health} of {max}", 19, Palette.Paper, 2));
        if (mana.Length > 0) lines.Children.Add(PageParts.Text(mana, 19, Palette.Paper, 2));
        lines.Children.Add(PageParts.Text($"{run.Gold} gold", 21, Palette.Gold, 0, bold: true));
        stack.Children.Add(Beside(lines, potion));
        return stack;
    }

    /// <summary>The usual event board: the event's drawing large on the left with the wizard under it, and on the right the <paramref name="title"/>, a <paramref name="lead"/> line,
    /// the <paramref name="content"/> (in the middle) and the <paramref name="actions"/> (at the bottom).</summary>
    public static Viewbox Standard(Run? run, ContentPack? pack, EventKind kind, string title, string? lead, UIElement content, UIElement? actions = null, string? school = null, bool dim = false, VerticalAlignment place = VerticalAlignment.Center, ActionButton? potion = null)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(390) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 28, 0) };
        left.Children.Add(Picture(kind, run?.School ?? school ?? "fire", 360, dim).With(p => { p.HorizontalAlignment = HorizontalAlignment.Center; p.Margin = new Thickness(0, 0, 0, 20); }));
        if (run is not null) left.Children.Add(Wizard(run, 330, Mana(run, pack), potion));
        grid.Children.Add(left);

        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var head = new StackPanel();
        head.Children.Add(PageParts.Text(title, 34, Palette.Paper, 6, bold: true).With(t => t.TextWrapping = TextWrapping.Wrap));
        if (lead is not null) head.Children.Add(Words(lead, 21, Palette.Paper, 10)); else head.Margin = new Thickness(0, 0, 0, 14);
        right.Children.Add(head);
        if (content is FrameworkElement fe) fe.VerticalAlignment = place;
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

    /// <summary>The big button of an event board (Fight, Continue, Open the chest).</summary>
    public static ActionButton Big(string text, string id, Action click, bool primary = true)
    {
        var b = PageParts.Button(text, id, click, primary);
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
    public static StickerBorder FoeTile(FightSeatInfo seat, double width, string tag, string id, bool slim = false)
    {
        double pw = slim ? 64 : width - 28, ph = pw * Doodles.FrameHeight / Doodles.FrameWidth;
        var stack = new StackPanel();
        UIElement picture;
        string? drawing = seat.CharacterId is { } character ? new[] { RunFoes.DrawingOf(character, seat.Looks), character }.FirstOrDefault(Doodles.Has) : null;
        if (drawing is null && !slim && Doodles.HasFigure($"wizard.{seat.School}.stand")) drawing = $"wizard.{seat.School}.stand";
        if (drawing is not null)
            picture = new CardPicture { Width = pw, Height = ph }.With(p => p.Set(Doodles.For(drawing, Palette.SchoolColour(seat.School))));
        else
            picture = new Grid { Width = pw, Height = ph, Children = { CardBrowser.SchoolMark(seat.School, ph * 0.86).With(m => { m.Margin = new Thickness(0); m.HorizontalAlignment = HorizontalAlignment.Center; }) } };
        string name = NameOf(seat);
        string tagColour = tag is "Elite" or "Miniboss" or "Boss" ? Palette.Gold : PageParts.Quiet;
        UIElement inside = stack;
        if (slim)
        {
            // Beside each other: the picture, then the name, and the level with the tag under it.
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            words.Children.Add(PageParts.Text(name, 18, Palette.Paper, 0, bold: true).With(t => { t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = width - pw - 36; }));
            words.Children.Add(PageParts.Text($"Level {seat.Level}", 16, tagColour, 0));
            inside = new StackPanel { Orientation = Orientation.Horizontal, Children = { picture, words } };
        }
        else
        {
            stack.Children.Add(picture);
            stack.Children.Add(PageParts.Text(name, 18, Palette.Paper, 1, bold: true).With(t => { t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 6, 0, 1); }));
            stack.Children.Add(PageParts.Text($"Level {seat.Level}", 17, Palette.Paper, 0).With(t => t.TextAlignment = TextAlignment.Center));
            stack.Children.Add(PageParts.Text(tag, 15, tagColour, 0).With(t => t.TextAlignment = TextAlignment.Center));
        }
        var tile = new StickerBorder
        {
            Child = inside, Width = width, Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(5), CornerRadius = new CornerRadius(10),
            Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(tile, id);
        System.Windows.Automation.AutomationProperties.SetName(tile, name);
        return tile;
    }

    /// <summary>Who is in a fight: the player's side (the player and any computer teammates, when there are some) and the enemies, as boards in rows.</summary>
    public static StackPanel Seats(Run run, IReadOnlyList<FightSeatInfo> mates, IReadOnlyList<FightSeatInfo> foes, double soloWidth = 280)
    {
        double width = foes.Count > 3 ? 168 : foes.Count == 1 ? soloWidth : foes.Count == 2 ? 214 : 200;
        double mateWidth = mates.Count > 2 && mates.All(m => m.Name is null) ? 178 : 238;        // four a side stand in one row: a second row has no room above the enemies (the name of a person needs the wide tile; their page scrolls)
        var stack = new StackPanel();
        if (mates.Count > 0)
        {
            stack.Children.Add(PageParts.Text("Your side", 19, Palette.Paper, 2, bold: true));
            var side = new WrapPanel();
            side.Children.Add(FoeTile(new FightSeatInfo(run.School, run.Level, "You", null, null, false), mateWidth, "your wizard", "Mate_You", slim: true));
            for (int i = 0; i < mates.Count; i++) side.Children.Add(FoeTile(mates[i], mateWidth, "teammate", $"Mate_{i}", slim: true));
            stack.Children.Add(side);
        }
        stack.Children.Add(PageParts.Text(foes.Count == 1 ? "Your enemy" : "Your enemies", 19, Palette.Paper, 2, bold: true).With(t => { if (mates.Count > 0) t.Margin = new Thickness(0, 8, 0, 2); }));
        var row = new WrapPanel();
        for (int i = 0; i < foes.Count; i++) row.Children.Add(FoeTile(foes[i], width, TagOf(foes[i]), $"Foe_{i}"));
        stack.Children.Add(row);
        return stack;
    }

    public static string KindName(EventKind kind) => kind switch
    {
        EventKind.Duel => "Duel", EventKind.PvPDuel => "PvP duel", EventKind.Mystery => "Mystery", EventKind.Bazaar => "Bazaar",
        EventKind.Dungeon => "Dungeon", EventKind.Campfire => "Campfire", EventKind.Treasure => "Chest", _ => "Boss",
    };

    private static string DoodleOf(EventKind kind) => kind switch
    {
        EventKind.Duel => "rogue.duel", EventKind.PvPDuel => "rogue.pvp", EventKind.Mystery => "rogue.mystery", EventKind.Bazaar => "rogue.bazaar",
        EventKind.Dungeon => "rogue.dungeon", EventKind.Campfire => "rogue.campfire", EventKind.Treasure => "rogue.chest", _ => "rogue.boss",
    };

    /// <summary>The drawing of an event kind, in the school's colour, <paramref name="size"/> wide.</summary>
    public static CardPicture Picture(EventKind kind, string school, double size, bool dim = false)
    {
        var picture = new CardPicture { Width = size, Height = size * Doodles.FrameHeight / Doodles.FrameWidth };
        picture.Set(Doodles.For(DoodleOf(kind), Palette.SchoolColour(school), dim));
        return picture;
    }

    public static int MaxHealth(Run run) => RunGear.MaxHealth(run);

    /// <summary>[U38] The "Equip" tick box of a gear page (chest, dungeon prize, bazaar): ticked as <paramref name="on"/> says (the "Equip new gear" setting), and <paramref name="changed"/> hears each tick
    /// and untick. It only decides, for this page's pieces, whether a gained piece is put on (<see cref="RunGear.Gain"/>) or goes to the bag: it never touches the setting. Automation id <c>EquipGear</c>.</summary>
    public static CheckBox EquipTick(bool on, Action<bool> changed)
    {
        var box = new CheckBox
        {
            Content = PageParts.Text("Equip", 17, Palette.Paper, 0, bold: true), IsChecked = on,
            VerticalContentAlignment = VerticalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            ToolTip = "Put the piece you take on at once, when you can wear it and it is the same level or higher than the piece you wear there. Off: it goes to your bag.",
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, "EquipGear");
        box.Checked += (_, _) => changed(true);
        box.Unchecked += (_, _) => changed(false);
        return Sketch.Ticked(box);
    }

    /// <summary>"Level 12, health 500 of 600, mana 80 of 120, 40 gold".</summary>
    public static string Standing(Run run, ContentPack? pack) => $"Level {run.Level}, health {run.Health} of {MaxHealth(run)}, {SmallMana(run, pack)}{run.Gold} gold";

    /// <summary>"Mana 80 of 120"; without a pack the gear of the card file counts.</summary>
    public static string Mana(Run run, ContentPack? pack) => RunWords.Mana(run, pack ?? SampleContent.StarterPack);
    /// <summary>The same in the middle of a line.</summary>
    /// <summary>"mana 80 of 120, " in a list; "" in a run without mana.</summary>
    public static string SmallMana(Run run, ContentPack? pack) => run.ManaOff ? "" : $"m{Mana(run, pack)[1..]}, ";

    public static TextBlock Words(string text, double size = 17, string colour = Palette.Paper, double bottom = 8) =>
        PageParts.Text(text, size, colour, bottom).With(t => t.TextWrapping = TextWrapping.Wrap);
}
