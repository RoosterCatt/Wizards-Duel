using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Item 14: the Gl2D twin of the WPF <c>RoguelikeStatsTests</c>. The Roguelike panel of the Stats page says "No runs yet." until a solo run has ended, then the numbers
/// of <see cref="RunHistoryStats"/>. Each test has its CONTROL: the same page for a player with none. <c>WD_NEXTRAS_DIR</c> names a folder to write a picture of the page into.
/// Laid out and drawn off screen only; Gl2D tests run serial.</summary>
public sealed class RoguelikeStatsGlTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();

    private static RunRecord Run(string school, int arc, int level, bool cleared) => new() { School = school, Arc = arc, Level = level, Cleared = cleared, RowsDone = 5, NodesDone = 5 };

    private static readonly RunRecord[] Runs =
    {
        Run("fire", 1, 30, true), Run("ice", 2, 61, false), Run("fire", 1, 12, false),
    };

    private static Player Duelist(params RunRecord[] runs) =>
        new Player("RoosterCat", DateTime.UtcNow, new[] { new DuelRecord { School = "fire", Result = DuelResult.Won, SideSize = 1, Against = new[] { "ice" }, Rounds = 4 } }) { Runs = runs };

    private static StatsPage Page(Player player, int w = 1280, int h = 720)
    {
        var page = new StatsPage(player, SampleContent.StarterPack.Spells);
        var host = new UiHost(Fonts) { Root = page };
        Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });
        return page;
    }

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static string Sorted(string line) => string.Join(" ", line.Split(' ').Order(StringComparer.Ordinal));

    /// <summary>All words of the stats; in the new look those of its second leaf, which has every number (a player without duels has one leaf).</summary>
    private static List<string> EveryNumber(StatsPage page)
    {
        if (Seen.New && Seen.Part(page, "StatsAll") is { } all)
        {
            all.Tap();
            var host = new UiHost(Fonts) { Root = page };
            Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });
        }
        return Seen.Words(page).ToList();
    }

    /// <summary>The lines under the "Roguelike" heading, each as its words in alphabetical order (a line's name and its number sit on both sides of it).</summary>
    private static string[] Panel(StatsPage page)
    {
        if (Seen.New)
        {
            // The words of the panel are drawn one after the other: the heading, then each line's name and its number.
            var said = EveryNumber(page).Where(w => w.Length > 0).SkipWhile(w => w != "Roguelike").Skip(1).ToArray();
            Assert.True(said.Length > 0, "nothing is said after Roguelike");
            if (said[0] == "No runs yet.") return new[] { Sorted(said[0]) };
            string[] names = { "Runs finished", "Runs cleared", "Best floor", "Best level", "Fire", "Ice" };
            return Enumerable.Range(0, said.Length / 2).Select(i => (Name: said[2 * i], Number: said[2 * i + 1])).TakeWhile(l => names.Contains(l.Name)).Select(l => Sorted($"{l.Number} {l.Name}")).ToArray();
        }
        var heading = Walk(page).OfType<TextBlock>().Single(t => t.Text == "Roguelike");
        var body = (StackPanel)heading.Parent!;
        return body.Children.Skip(1).Select(c => c is TextBlock t ? Sorted(t.Text)
            : Sorted(string.Join(" ", Seen.Words(c).Where(x => x.Length > 0)))).ToArray();
    }

    [Fact]
    public void The_panel_says_no_runs_yet_and_then_the_numbers_of_the_runs()
    {
        Assert.Equal(new[] { Sorted("No runs yet.") }, Panel(Page(Duelist())));                          // CONTROL: a player with duels and no runs

        var lines = Panel(Page(Duelist(Runs)));
        Assert.Equal(new[]
        {
            "3 Runs finished", "1 Runs cleared", "2 Best floor", "61 Best level",
            "2 runs, 1 cleared Fire", "1 run, 0 cleared Ice",
        }.Select(Sorted), lines);
        Assert.DoesNotContain(lines, l => l.Contains("No", StringComparison.Ordinal) && l.Contains("yet.", StringComparison.Ordinal));

        // The other panels are still there: the Roguelike one is added after them.
        var texts = EveryNumber(Page(Duelist(Runs)));
        string records = Seen.New ? "Your schools" : "Records and totals";          // there the records are on the first leaf
        Assert.Contains("Your schools", texts);
        Assert.Contains(records, texts);
        Assert.True(texts.IndexOf("Roguelike") > texts.IndexOf(records));
    }

    [Fact]
    public void A_player_with_no_duels_still_has_the_panel_and_a_run_is_no_duel()
    {
        var none = new Player("RoosterCat", DateTime.UtcNow, Array.Empty<DuelRecord>());
        var page = Page(none);
        Assert.Equal(new[] { Sorted("No runs yet.") }, Panel(page));
        Assert.Contains(Seen.Words(page), t => t.StartsWith("No duels yet.", StringComparison.Ordinal));

        var onlyRuns = Page(none with { Runs = Runs });
        Assert.Equal(6, Panel(onlyRuns).Length);                                                        // four number lines and two schools
        Assert.Contains(Seen.Words(onlyRuns), t => t.StartsWith("No duels yet.", StringComparison.Ordinal));      // runs made no duel
        Assert.Equal(0, (none with { Runs = Runs }).Stats.All.Duels);
    }

    [Fact]
    public void The_panel_words_grow_only_by_the_text_scale_of_the_page_parts()
    {
        using var look = Seen.OldLook();          // the sizes of its page parts
        var page = Page(Duelist());
        var words = Walk(page).OfType<TextBlock>().Single(t => t.Text == "No runs yet.");
        Assert.Equal(15 * PageParts.TextScale, words.FontSize, 6);
        var heading = Walk(page).OfType<TextBlock>().Single(t => t.Text == "Roguelike");
        Assert.Equal(20 * PageParts.TextScale, heading.FontSize, 6);                                   // as the heading of every other panel
        Assert.Equal(heading.FontSize, Walk(page).OfType<TextBlock>().First(t => t.Text == "Your schools").FontSize, 6);
    }

    [Fact]
    public void Pictures_for_a_look()
    {
        if (Environment.GetEnvironmentVariable("WD_NEXTRAS_DIR") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var (name, player) in new[] { ("runs", Duelist(Runs)), ("none", Duelist()) })
        {
            var page = Page(player, 1280, 1000);
            var img = ChromeSheet.Render(page, 1280, 1000);
            ArcanaDuel.Render.Png.PngWriter.WriteFile(Path.Combine(folder, $"gl-stats-roguelike-{name}_1280x1000.png"), img, 1280, 1000);
        }
    }
}
