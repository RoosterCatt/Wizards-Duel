using System.IO;
using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Item 14: the Roguelike panel of the Stats page. It says "No runs yet." until a solo run has ended, then the numbers of <see cref="RunHistoryStats"/>.
/// Each test has its CONTROL: the same page for a player with none. <c>WD_NEXTRAS_DIR</c> names a folder to write a picture of the page into.</summary>
public sealed class RoguelikeStatsTests
{
    private static RunRecord Run(string school, int arc, int level, bool cleared) => new() { School = school, Arc = arc, Level = level, Cleared = cleared, RowsDone = 5, NodesDone = 5 };

    private static readonly RunRecord[] Runs =
    {
        Run("fire", 1, 30, true), Run("ice", 2, 61, false), Run("fire", 1, 12, false),
    };

    private static Player Duelist(params RunRecord[] runs) =>
        new Player("RoosterCat", DateTime.UtcNow, new[] { new DuelRecord { School = "fire", Result = DuelResult.Won, SideSize = 1, Against = new[] { "ice" }, Rounds = 4 } }) { Runs = runs };

    private static StatsPage Page(Player player)
    {
        var page = new StatsPage(player, SampleContent.StarterPack.Spells);
        Sta.Layout(page, 1280, 720);
        return page;
    }

    /// <summary>The lines under the "Roguelike" heading, each as its words in alphabetical order (a line's name and its number sit on both sides of it).</summary>
    private static string[] Panel(StatsPage page)
    {
        var heading = Sta.Descendants(page).OfType<TextBlock>().Single(t => t.Text == "Roguelike");
        var body = (StackPanel)heading.Parent;
        return body.Children.Cast<UIElement>().Skip(1).Select(c => string.Join(" ", c is TextBlock t ? new[] { t.Text }
            : Sta.Descendants(c).OfType<TextBlock>().Select(x => x.Text).Where(x => x.Length > 0).Order(StringComparer.Ordinal))).ToArray();
    }

    [Fact]
    public void The_panel_says_no_runs_yet_and_then_the_numbers_of_the_runs() => Sta.Run(() =>
    {
        Assert.Equal(new[] { "No runs yet." }, Panel(Page(Duelist())));                                  // CONTROL: a player with duels and no runs

        var lines = Panel(Page(Duelist(Runs)));
        Assert.Equal(new[]
        {
            "3 Runs finished", "1 Runs cleared", "2 Best floor", "61 Best level",
            "2 runs, 1 cleared Fire", "1 run, 0 cleared Ice",
        }.Select(Sorted), lines.Select(Sorted));
        Assert.DoesNotContain("No runs yet.", lines);

        // The last duel and the others are still on the page: the panel is added to them, it replaces nothing.
        var texts = Sta.Descendants(Page(Duelist(Runs))).OfType<TextBlock>().Select(t => t.Text).ToArray();
        Assert.Contains("Your schools", texts);
        Assert.Contains("Records and totals", texts);
        Assert.Contains("Roguelike", texts);
        Assert.True(Array.IndexOf(texts, "Roguelike") > Array.IndexOf(texts, "Records and totals"));
    });

    private static string Sorted(string line) => string.Join(" ", line.Split(' ').Order(StringComparer.Ordinal));

    [Fact]
    public void A_player_with_no_duels_still_has_the_panel_and_a_run_is_no_duel() => Sta.Run(() =>
    {
        var none = new Player("RoosterCat", DateTime.UtcNow, Array.Empty<DuelRecord>());
        var page = Page(none);
        Assert.Equal(new[] { "No runs yet." }, Panel(page));
        Assert.Contains(Sta.Descendants(page).OfType<TextBlock>(), t => t.Text.StartsWith("No duels yet.", StringComparison.Ordinal));

        var onlyRuns = Page(none with { Runs = Runs });
        Assert.Equal(6, Panel(onlyRuns).Length);                                                        // four number lines and two schools
        Assert.Contains(Sta.Descendants(onlyRuns).OfType<TextBlock>(), t => t.Text.StartsWith("No duels yet.", StringComparison.Ordinal));      // runs made no duel
        Assert.Equal(0, none.Stats.All.Duels);
        Assert.Equal(0, (none with { Runs = Runs }).Stats.All.Duels);
    });

    [Fact]
    public void The_panel_words_grow_only_by_the_text_scale_of_the_page_parts() => Sta.Run(() =>
    {
        var page = Page(Duelist());
        var words = Sta.Descendants(page).OfType<TextBlock>().Single(t => t.Text == "No runs yet.");
        Assert.Equal(15 * Theme.TextScale, words.FontSize, 6);
        var heading = Sta.Descendants(page).OfType<TextBlock>().Single(t => t.Text == "Roguelike");
        Assert.Equal(20 * Theme.TextScale, heading.FontSize, 6);                                       // as the heading of every other panel
        Assert.Equal(heading.FontSize, Sta.Descendants(page).OfType<TextBlock>().First(t => t.Text == "Your schools").FontSize, 6);
    });

    [Fact]
    public void Pictures_for_a_look() => Sta.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("WD_NEXTRAS_DIR") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var (name, player) in new[] { ("runs", Duelist(Runs)), ("none", Duelist()) })
        {
            var page = Page(player);
            foreach (var scroll in Sta.Descendants(page).OfType<ScrollViewer>()) scroll.ScrollToEnd();
            Shots.Save(page, 1280, 1000, Path.Combine(folder, $"app-stats-roguelike-{name}_1280x1000.png"));
        }
    });
}
