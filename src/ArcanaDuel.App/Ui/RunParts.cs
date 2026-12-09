using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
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
    public static void Rows(Grid page, UIElement head, UIElement body)
    {
        page.Background = Sketch.Felt;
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

    public static int MaxHealth(Run run) => WizardLevels.Exact(run.School, run.Level).Health;

    /// <summary>"Level 12, health 500 of 600, 40 gold".</summary>
    public static string Standing(Run run) => $"Level {run.Level}, health {run.Health} of {MaxHealth(run)}, {run.Gold} gold";

    public static TextBlock Words(string text, double size = 17, string colour = Palette.Paper, double bottom = 8) =>
        PageParts.Text(text, size, colour, bottom).With(t => t.TextWrapping = TextWrapping.Wrap);
}
