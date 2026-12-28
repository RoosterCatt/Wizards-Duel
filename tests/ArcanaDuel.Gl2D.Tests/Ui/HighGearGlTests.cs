using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The twin of the WPF <c>HighGearScreenTests</c> (0.8.4.4, task 4.3): the words of the pieces of levels 55 to 180 fit the smallest window in the OpenGL game too.</summary>
[Collection("GlSounds")]
public sealed class HighGearGlTests
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static readonly ContentPack Pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
    private static readonly Gear[] Wordy = Pack.Gear.Where(g => g.Level > 50).OrderByDescending(g => GearTipLayout.RowCount(g, Pack)).ThenBy(g => g.Id, StringComparer.Ordinal).Take(4).ToArray();

    private static void Show(Element page, string name)
    {
        var host = new UiHost(Fonts) { Root = page };
        var pixels = Draw2DSurface.RenderRgba(W, H, c => { host.Layout(W, H); host.Render(c); });
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder) ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, $"gl-{name}.png"), pixels, W, H);
    }

    private static RogueRun Dressed(string set, int level) => Runs.New(7, "fire", 2, Pack) with
    {
        Level = level, Gold = 5000, GearWorn = RunGear.Slots.Select(s => $"custom.gear.fire-{s}-{set}-l{level}").ToArray(),
    };

    [Fact]
    public void The_popup_of_the_pieces_with_the_most_words_fits_the_smallest_window()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var tips = Wordy.Select(g => RunParts.GearTipCard(g, Pack, double.PositiveInfinity)).ToArray();
        foreach (var tip in tips) row.Children.Add(tip);
        Show(row, "popups");
        foreach (var (g, tip) in Wordy.Zip(tips)) Assert.True(HoverTip.OnScreen(tip).Height <= GearTipLayout.MaxHeight(H), $"{g.Id} needs {HoverTip.OnScreen(tip).Height:0}");
    }

    [Fact]
    public void The_compare_panel_of_the_backpack_shows_every_line()
    {
        // The two pieces of one slot, at most ten levels apart, with the most lines between them.
        var (worn, bag) = (from a in Pack.Gear.Where(g => g.Level > 50 && g.School == "fire")
                           from b in Pack.Gear.Where(g => g.Level > 50 && g.School == "fire" && g.Slot == a.Slot && g.Id != a.Id && Math.Abs(g.Level - a.Level) <= 10)
                           select (a, b)).OrderByDescending(p => GearText.Compare(p.a, p.b).Count + p.b.ItemCards.Count).ThenBy(p => p.a.Id + p.b.Id, StringComparer.Ordinal).First();
        var run = Dressed("c", 180);
        run = run with { GearWorn = run.GearWorn.Where(id => Pack.GearById(id).Slot != worn.Slot).Append(worn.Id).ToArray(), GearBag = new[] { bag.Id, "custom.gear.fire-hat-d-l175", "custom.gear.fire-ring-d-l175", "custom.gear.fire-deck-d-l175" } };
        var popup = new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack);
        popup.Select(bag.Id);
        Show(popup, "backpack-compare");
        if (Seen.New)          // a panel of its own on the page: every line is in its list, and the list goes on under its foot
        {
            var list = Seen.Parts(popup).OfType<ScrollViewer>().Where(v => !Seen.Parts(v).OfType<PaperButton>().Any()).MaxBy(v => HoverTip.OnScreen(v).Y)!;          // the one under the pieces of the bag
            var said = Seen.Words(popup).ToArray();
            foreach (var c in GearText.Compare(worn, bag)) { Assert.Contains(c.Label, said); Assert.Contains($"{c.BeforeText} to {c.AfterText}", said); }
            foreach (string card in GearText.Cards(bag, Pack)) Assert.Contains($"Item card: {card}", said);
            Assert.True(HoverTip.OnScreen(list).Bottom <= 720);
            Assert.True(list.VisualChildren.Sum(c => c.DesiredSize.Height) > list.RenderBounds.Height, $"{worn.Id} against {bag.Id}");
            return;
        }
        // More lines than the window has room for: the panel ends inside the board and scrolls to its last line.
        var last = Texts(popup).Last(t => t.Text == popup.CompareLines[^1]);
        var box = (ScrollViewer)last.Parent!.Parent!;
        double bottom = HoverTip.OnScreen(box).Bottom;
        Assert.True(bottom <= 655, $"the panel ends at {bottom:0}");
        Assert.True(popup.CompareLines.Count > 20 && last.RenderBounds.Bottom > box.RenderBounds.Bottom, $"{worn.Id} against {bag.Id}");
        box.OnMouseWheel(new MouseWheelEventArgs(new Point(0, 0), -100));
        Show(popup, "backpack-compare-end");
        Assert.InRange(last.RenderBounds.Bottom, 0, box.RenderBounds.Bottom + 1);
        Assert.Null(box.HitTest(new Point(box.RenderBounds.X + 20, box.RenderBounds.Y - 30)));       // the lines scrolled out of sight do not take the clicks of the bag above
    }

    private static IEnumerable<TextBlock> Texts(Element e) => (e is TextBlock t ? new[] { t } : Array.Empty<TextBlock>()).Concat(e.VisualChildren.SelectMany(Texts));

    [Fact]
    public void Pictures_of_the_pages_at_level_180()
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 }) return;
        var run = Dressed("c", 180);
        Show(new BackpackPopup(run, PlaySpeed.Normal, BackpackPopup.Tab.Stats, Pack), "backpack-stats");
        Show(new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Bazaar, 180, Array.Empty<int>()), Pack), "bazaar");
        foreach (int floor in new[] { 2, 5 }) Show(new BackpackPopup(Runs.New(7, "fire", floor, Pack), PlaySpeed.Normal, BackpackPopup.Tab.Gear, Pack), $"start-floor{floor}");
    }
}
