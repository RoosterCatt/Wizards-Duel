using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>What the bazaar of a run alone and the one with others share (user, playtest of 0.8.4.4): the boards of its places and the place of the purple potion.</summary>
internal static class BazaarParts
{
    /// <summary>The places in a row; under them, while the cards are open, their lists (a pool file only). Each board is <c>BazaarTab_&lt;name&gt;</c>.</summary>
    public static StackPanel Tabs(BazaarTab tab, bool stash, bool cards, Action<string> choose, bool narrow = false)
    {
        var rows = new StackPanel();
        StackPanel Row(IEnumerable<(string Name, string Label)> boards, double size)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var (name, label) in boards)
            {
                var b = PageParts.Button(label, $"BazaarTab_{name}", () => choose(name));
                (b.FontSize, b.Padding, b.Margin) = (size, new Thickness(14, 4, 14, 5), new Thickness(0, 0, 8, 0));
                if (NewLook.On && size > 18) (b.TabColour, b.FontSize, b.Padding, b.Margin) = (PageLook.TabColour(label), narrow ? 19 : 24, new Thickness(PageLook.TabFace + (narrow ? -3 : 6), 9, narrow ? 10 : 18, 10), new Thickness(0, 0, 2, 0));
                b.Picked = name == tab.Shown || name == tab.Place.ToString();
                row.Children.Add(b);
            }
            rows.Children.Add(row);
            return row;
        }
        Row(BazaarTab.Places(stash, cards).Select(p => (p.ToString(), p.ToString())), 20);
        if (tab.Place == BazaarPlace.Cards && tab.HasLists) Row(BazaarTab.Lists, 16);
        return rows;
    }

    /// <summary>The place of the purple potion: the bottles, what one does and the button that fills an empty one for gold.</summary>
    public static StickerBorder Potions(Run run, Action fill)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var picture = new CardPicture { Width = 150, Height = 150 * Doodles.FrameHeight / Doodles.FrameWidth, Margin = new Thickness(0, 0, 18, 0) };
        picture.Set(Doodles.For($"rogue.potion.{run.FullBottles}of{run.Bottles}", Palette.SchoolColour(run.School)));
        row.Children.Add(picture);
        var words = new StackPanel { Width = 400, VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(PageParts.Text("Purple potion", 24, Palette.Paper, 4, bold: true));
        words.Children.Add(RunParts.Words(RunWords.FillLead(run), 17, Palette.Paper, 6));
        words.Children.Add(RunParts.Words($"{RunWords.Bottles(run)}.", 18, Palette.Gold, 8));
        var b = PageParts.Button(RunWords.FillButton(RunPotion.FillPrice(run.Level)), "BazaarFill", fill);
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.SetReason(RunWords.WhyNotBuy(run));
        words.Children.Add(b);
        row.Children.Add(words);
        return RunParts.Board(row).With(x => (x.HorizontalAlignment, x.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top));
    }
}
