using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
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

    public static int MaxHealth(RogueRun run) => WizardLevels.Exact(run.School, run.Level).Health;

    /// <summary>"Level 12, health 500 of 600, 40 gold".</summary>
    public static string Standing(RogueRun run) => $"Level {run.Level}, health {run.Health} of {MaxHealth(run)}, {run.Gold} gold";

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
