using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>What the bazaar of a run alone and the one with others share: the boards of its places and the place of the purple potion. The twin of the WPF <c>BazaarParts</c>.</summary>
internal static class BazaarParts
{
    /// <summary>The places in a row; under them, while the cards are open, their lists (a pool file only). <paramref name="named"/> gets each board as <c>BazaarTab_&lt;name&gt;</c>.</summary>
    public static StackPanel Tabs(BazaarTab tab, bool stash, bool cards, Action<string> choose, Action<string, ActionButton> named, bool narrow = false)
    {
        var rows = new StackPanel();
        void Row(IEnumerable<(string Name, string Label)> boards, double size)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var (name, label) in boards)
            {
                var b = PageParts.Button(label, () => choose(name));
                (b.FontSize, b.Padding, b.Margin) = (size, new Thickness(14, 4, 14, 5), new Thickness(0, 0, 8, 0));
                if (NewLook.On && size > 18) (b.TabColour, b.FontSize, b.Padding, b.Margin) = (PageLook.TabColour(label), narrow ? 19 : 24, new Thickness(PageLook.TabFace + (narrow ? -3 : 6), 9, narrow ? 10 : 18, 10), new Thickness(0, 0, 2, 0));
                b.Picked = name == tab.Shown || name == tab.Place.ToString();
                named($"BazaarTab_{name}", b);
                row.Children.Add(b);
            }
            rows.Children.Add(row);
        }
        Row(BazaarTab.Places(stash, cards).Select(p => (p.ToString(), p.ToString())), 20);
        if (tab.Place == BazaarPlace.Cards && tab.HasLists) Row(BazaarTab.Lists, 16);
        return rows;
    }

    /// <summary>The place of the purple potion: the bottles, what one does and the board that fills an empty one for gold.</summary>
    public static StickerBorder Potions(RogueRun run, Action fill, Action<string, ActionButton> named)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var picture = new CardPicture { Width = 150, Height = 150 * CardArt.FrameHeight / CardArt.FrameWidth, Margin = new Thickness(0, 0, 18, 0) };
        picture.Set(CardArt.For($"rogue.potion.{run.FullBottles}of{run.Bottles}", Palette.SchoolColour(run.School)));
        row.Children.Add(picture);
        var words = new StackPanel { Width = 400, VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(PageParts.Text("Purple potion", 24, Palette.Paper, 4, bold: true));
        words.Children.Add(RunParts.Words(RunWords.FillLead(run), 17, Palette.Paper, 6));
        words.Children.Add(RunParts.Words($"{RunWords.Bottles(run)}.", 18, Palette.Gold, 8));
        var b = PageParts.Button(RunWords.FillButton(RunPotion.FillPrice(run.Level)), fill);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.SetReason(RunWords.WhyNotBuy(run));
        named("BazaarFill", b);
        words.Children.Add(b);
        row.Children.Add(words);
        var board = RunParts.Board(row);
        (board.HorizontalAlignment, board.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
        return board;
    }
}
