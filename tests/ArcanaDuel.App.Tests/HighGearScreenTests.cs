using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>0.8.4.4, task 4.3: the pieces of levels 55 to 180 say more than any before them. Their popup must fit the smallest window, and so must the backpack's compare panel.
/// With WIZARDSDUEL_LOOK set to a folder the pages are saved there for a look.</summary>
public sealed class HighGearScreenTests
{
    private static readonly ContentPack Pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
    private static readonly Gear[] Wordy = Pack.Gear.Where(g => g.Level > 50).OrderByDescending(g => GearTipLayout.RowCount(g, Pack)).ThenBy(g => g.Id, StringComparer.Ordinal).Take(4).ToArray();

    private static void Look(FrameworkElement page, string name)
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder) Shots.Save(page, 1280, 720, Path.Combine(folder, $"wpf-{name}.png"));
    }

    private static Run Dressed(string set, int level) => Runs.New(7, "fire", 2, Pack) with
    {
        Level = level, Gold = 5000, GearWorn = RunGear.Slots.Select(s => $"custom.gear.fire-{s}-{set}-l{level}").ToArray(),
    };

    [Fact]
    public void The_popup_of_the_pieces_with_the_most_words_fits_the_smallest_window() => Sta.Run(() =>
    {
        var row = new UniformGrid { Rows = 1, Background = Sketch.Felt, VerticalAlignment = VerticalAlignment.Center };
        foreach (var g in Wordy)
        {
            var tip = RunParts.GearTipCard(g, Pack, double.PositiveInfinity);
            tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(tip.DesiredSize.Height <= GearTipLayout.MaxHeight(720), $"{g.Id} needs {tip.DesiredSize.Height:0}");
            row.Children.Add(tip);
        }
        Look(row, "popups");
    });

    /// <summary>The two pieces of one slot, at most ten levels apart, with the most lines between them.</summary>
    internal static (Gear Worn, Gear Bag) MostChanges() =>
        (from a in Pack.Gear.Where(g => g.Level > 50 && g.School == "fire")
         from b in Pack.Gear.Where(g => g.Level > 50 && g.School == "fire" && g.Slot == a.Slot && g.Id != a.Id && Math.Abs(g.Level - a.Level) <= 10)
         select (a, b)).OrderByDescending(p => GearText.Compare(p.a, p.b).Count + p.b.ItemCards.Count).ThenBy(p => p.a.Id + p.b.Id, StringComparer.Ordinal).First();

    [Fact]
    public void The_compare_panel_of_the_backpack_shows_every_line() => Sta.Run(() =>
    {
        var (worn, bag) = MostChanges();
        var run = Dressed("c", 180);
        run = run with { GearWorn = run.GearWorn.Where(id => Pack.GearById(id).Slot != worn.Slot).Append(worn.Id).ToArray(), GearBag = new[] { bag.Id, "custom.gear.fire-hat-d-l175", "custom.gear.fire-ring-d-l175", "custom.gear.fire-deck-d-l175" } };
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        popup.Select(bag.Id);
        Sta.Layout(popup, 1280, 720);
        Look(popup, "backpack-compare");
        // More lines than the window has room for: the panel ends inside the board and scrolls to its last line.
        if (ArcanaDuel.Art.NewLook.On)          // a panel of its own on the page: every line is in its list, and the list goes on under its foot
        {
            var list = Sta.Descendants(popup).OfType<ScrollViewer>().Where(v => !Sta.Descendants(v).OfType<PaperButton>().Any()).MaxBy(v => Sta.Box(popup, v).Top)!;          // the one under the pieces of the bag
            var said = Sta.Words(popup).ToArray();
            foreach (var c in GearText.Compare(worn, bag)) { Assert.Contains(c.Label, said); Assert.Contains($"{c.BeforeText} to {c.AfterText}", said); }
            foreach (string card in GearText.Cards(bag, Pack)) Assert.Contains($"Item card: {card}", said);
            Assert.True(Sta.Box(popup, list).Bottom <= 720);
            Assert.True(list.ScrollableHeight > 0, $"{worn.Id} against {bag.Id}");
            return;
        }
        var last = Sta.Descendants(popup).OfType<TextBlock>().Last(t => t.Text == popup.CompareLines[^1]);
        var box = Sta.Descendants(popup).OfType<ScrollViewer>().Single(v => Sta.Descendants(v).Contains(last));
        double Bottom(FrameworkElement e) => e.TransformToAncestor(popup).TransformBounds(new Rect(e.RenderSize)).Bottom;
        Assert.True(Bottom(box) <= 655, $"the panel ends at {Bottom(box):0}");       // the board's inside ends at 674, the note under the panel has a line
        Assert.True(popup.CompareLines.Count > 20 && Bottom(last) > Bottom(box), $"{worn.Id} against {bag.Id}");
        box.ScrollToEnd();
        Sta.Layout(popup, 1280, 720);
        Assert.InRange(Bottom(last), 0, Bottom(box) + 1);
    });

    [Fact]
    public void Pictures_of_the_pages_at_level_180() => Sta.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 }) return;
        var run = Dressed("c", 180);
        Look(new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Stats, Pack), "backpack-stats");
        Look(new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Bazaar, 180, Array.Empty<int>()), Pack), "bazaar");
        var chest = new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Treasure, 180, Array.Empty<int>()), Pack);
        Sta.Layout(chest, 1280, 720);
        Sta.Descendants(chest).OfType<FrameworkElement>().Single(b => AutomationProperties.GetAutomationId(b) == "ChestOpen").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Look(chest, "chest");
        foreach (int floor in new[] { 2, 5 }) Look(new BackpackPopup(Runs.New(7, "fire", floor, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack), $"start-floor{floor}");
    });
}
