using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>0.8.4.4, task 4.4: the dungeon prize with the gear of the pool file (long names, many lines) has every Take button inside the smallest window, alone and in co-op.
/// With WIZARDSDUEL_LOOK set to a folder the pages are saved there for a look.</summary>
public sealed class DungeonPrizeRoomTests
{
    private static readonly ContentPack Pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;

    private static void Look(FrameworkElement page, string name)
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is { Length: > 0 } folder) Shots.Save(page, 1280, 720, Path.Combine(folder, $"wpf-{name}.png"));
    }

    private static Run Wizard(string school, int level, int seed) => Runs.New(seed, school, 2, Pack) with { Level = level };
    private static MapNode Node(int level) => new(40, 5, 2, EventKind.Dungeon, level, Array.Empty<int>());
    private static string Id(DependencyObject e) => AutomationProperties.GetAutomationId(e);

    private static Rect On(FrameworkElement e, FrameworkElement page) => e.TransformToAncestor(page).TransformBounds(new Rect(e.RenderSize));

    internal static RunEventPage Cleared(Run run)
    {
        var page = new RunEventPage(run, Node(run.Level), Pack);
        for (int fight = 0; fight < 3; fight++)
        {
            Sta.Layout(page, 1280, 720);
            Sta.Descendants(page).OfType<FrameworkElement>().Single(b => Id(b) == "EventFight").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            page.FightEnded(new StepResult(run, RunOver: false, OffersReward: true));
        }
        return page;
    }

    /// <summary>Every Take button lies whole inside <paramref name="box"/>, and there are six.</summary>
    private static string? Cut(FrameworkElement page, string prefix, Rect box)
    {
        var buttons = Sta.Descendants(page).OfType<FrameworkElement>().Where(b => Id(b).StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        Assert.Equal(6, buttons.Length);
        for (int i = 0; i < buttons.Length; i++)
            for (int j = i + 1; j < buttons.Length; j++) Assert.False(On(buttons[i], page) is var a && a.IntersectsWith(On(buttons[j], page)), $"{Id(buttons[i])} covers {Id(buttons[j])}");
        double low = buttons.Max(b => On(b, page).Bottom), right = buttons.Max(b => On(b, page).Right);
        return low <= box.Bottom && right <= box.Right ? null : $"{low:0} of {box.Bottom:0}, {right:0} of {box.Right:0}";
    }

    [Theory]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(180)]
    public void Alone_every_Take_button_is_inside_the_board(int level) => Sta.Run(() =>
    {
        var wrong = new List<string>();
        foreach (string school in new[] { "fire", "balance" })
            for (int seed = 1; seed <= 8; seed++)
            {
                var page = Cleared(Wizard(school, level, seed));
                void Check(string state)
                {
                    Sta.Layout(page, 1280, 720);
                    Rect box;
                    if (ArcanaDuel.Art.NewLook.On) box = On(page, page);          // the page is the board
                    else
                    {
                        box = On(Sta.Descendants(page).OfType<StickerBorder>().First(b => b.Width == 1480), page);
                        box.Height -= 22 * box.Height / 780;             // its padding
                    }
                    if (Cut(page, "DungeonGear_", box) is { } cut) wrong.Add($"{school} {seed} {state}: {cut}");
                }
                Check("new");
                if (seed == 1 && school == "fire") Look(page, $"dungeon-solo-l{level}");
                page.ChoosePack("ice");
                Check("pack");
                page.ChoosePrizeDestination(CardDestination.MainDeck);      // some cards do not go in the deck: one more line
                for (int k = 0; k < 2; k++) page.TakeDungeonGear(k, page.Prize!.GearPicks[k][1]);
                Check("taken");
                if (seed == 1 && school == "fire") Look(page, $"dungeon-solo-taken-l{level}");
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count}: {string.Join("\n", wrong)}");
    });

    [Theory]
    [InlineData(20)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(180)]
    public void In_co_op_every_Take_button_is_in_view(int level) => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var wrong = new List<string>();
        foreach (string school in new[] { "fire", "balance" })
            for (int seed = 1; seed <= 8; seed++)
            {
                var me = Wizard(school, level, seed);
                var view = RogueShots.CoopView() with { Me = me, Phase = RoguePhase.AtNode, NodeKind = EventKind.Dungeon, DungeonPrize = RunEvents.DungeonRewards(me, Node(level), Pack) };
                var page = RogueScreens.CoopNode(view, 0, lobby, Pack, new CoopNodeState());
                Sta.Layout(page, 1280, 720);
                FrameworkElement scroll = ArcanaDuel.Art.NewLook.On ? page : Sta.Descendants(page).OfType<System.Windows.Controls.ScrollViewer>().Single(s => Sta.Descendants(s).OfType<ButtonBase>().Any(b => Id(b).StartsWith("TakeGear_", StringComparison.Ordinal)));
                if (Cut(page, "TakeGear_", On(scroll, page)) is { } cut) wrong.Add($"{school} {seed}: {cut}");
                if (seed == 1 && school == "fire") Look(page, $"dungeon-coop-l{level}");
                // "Take the prize" stands where Move on comes later: nobody is told to press a button that is not there.
                Assert.Contains(Sta.Descendants(page).OfType<FrameworkElement>(), b => Id(b) == "TakePrize");
                Assert.DoesNotContain(Sta.Words(page), t => t.Contains("press Move on", StringComparison.Ordinal));
            }
        Assert.True(wrong.Count == 0, $"{wrong.Count}: {string.Join("\n", wrong)}");
    });
}
