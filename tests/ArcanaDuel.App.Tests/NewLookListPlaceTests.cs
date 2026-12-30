using System.IO;
using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>A page of the new look is drawn again after a click; its lists stay where they were scrolled to.</summary>
public sealed class NewLookListPlaceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-listplace-" + Guid.NewGuid().ToString("N"));
    public NewLookListPlaceTests() => NewLook.On = true;
    public void Dispose() { Sta.AsStarted(); if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static ContentPack Pack => SampleContent.StarterPack;

    /// <summary>Scrolls the list, does what draws the page again, and looks where the new list stands. WPF moves a list when its page is loaded, so the page is in a window (of the hidden desktop).</summary>
    private static void Check(FrameworkElement page, Action again, double to = 40, double wide = 0)
    {
        var window = new Window { Content = page, Width = 1296, Height = 759, ShowActivated = false, ShowInTaskbar = false };
        window.Show();
        try
        {
            IEnumerable<ScrollViewer> Lists() => Sta.Descendants(page).OfType<ScrollViewer>().Where(s => wide == 0 ? !double.IsNaN(s.Width) : Math.Abs(s.Width - wide) < .01);
            Assert.True(Sta.Pump(() => Lists().Any(s => s is { IsLoaded: true, ScrollableHeight: > 0 }), TimeSpan.FromSeconds(10)), "a list is longer than its place");
            wide = Lists().Single(s => s.ScrollableHeight > 0).Width;
            ScrollViewer List() => Lists().Single();
            var was = List();
            to = Math.Min(to, was.ScrollableHeight);
            was.ScrollToVerticalOffset(to);
            Assert.True(Sta.Pump(() => was.VerticalOffset > 0, TimeSpan.FromSeconds(10)), "the list moved");
            again();
            Assert.True(Sta.Pump(() => !ReferenceEquals(List(), was) && List().IsLoaded, TimeSpan.FromSeconds(10)), "the page was drawn again");
            Sta.Pump(() => List().VerticalOffset > 0, TimeSpan.FromSeconds(1));
            Assert.Equal(to, List().VerticalOffset, 1);
        }
        finally { window.Close(); }
    }

    [Fact]
    public void The_cards_to_combine() => Sta.Run(() =>
    {
        var three = Pack.Spells.Where(s => s.SchoolId == "fire" && s.Version is null).ToDictionary(s => s.Id, _ => 3);
        var run = Runs.New(3, "fire", 1, Pack) with { Level = 50, Collection = three };
        Assert.True(Bazaar.CombineOptions(run, Pack).Count > 5);
        var page = new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Campfire, 12, Array.Empty<int>()), Pack, stash: true);
        Check(page, () => page.ChooseCombineDestination(CardDestination.Treasure));
    });

    /// <summary>A stop of a party is a new page for every word of the host.</summary>
    [Fact]
    public void The_cards_to_combine_of_a_party() => Sta.Run(() =>
    {
        using var lobby = HostLobby.Alone(Pack, "Zed", new DuelChoices(), out _)!;
        var coop = RogueShots.CoopView();
        var three = Pack.Spells.Where(s => s.SchoolId == "fire" && s.Version is null).ToDictionary(s => s.Id, _ => 3);
        var view = coop with { Me = coop.Me with { Level = 50, Collection = three }, Phase = RoguePhase.AtNode, NodeKind = EventKind.Campfire, Node = Runs.NextNodes(coop.Me)[0] with { Kind = EventKind.Campfire } };
        var ui = new CoopNodeState();
        var window = new Grid();
        void Open() { window.Children.Clear(); window.Children.Add(RogueScreens.CoopNode(view, 0, lobby, Pack, ui)); }
        Open();
        Check(window, Open);
    });

    [Fact]
    public void The_packs_of_a_draft() => Sta.Run(() =>
    {
        var rules = new DraftRules(10, 10, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion) }, 7);
        var work = new DraftWork(Pack, rules, "RoosterCat", 50, DateTime.UtcNow) { Ripped = true, Deck = DeckRules.New("draft.fire", "My draft", "fire") };
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating);
        Check(page, () =>
        {
            Click(page, "DraftEdit");
            Click(page.Editor!, "Done");
        });
    });

    private static void Click(FrameworkElement page, params string[] ids)
    {
        Sta.Layout(page, 1280, 720);
        var all = Sta.Descendants(page).OfType<System.Windows.Controls.Primitives.ButtonBase>().ToArray();
        var b = all.FirstOrDefault(x => ids.Contains(System.Windows.Automation.AutomationProperties.GetAutomationId(x)));
        Assert.True(b is not null, string.Join(", ", all.Select(System.Windows.Automation.AutomationProperties.GetAutomationId).Where(x => x.Length > 0).Take(80)));
        b!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    [Fact]
    public void The_item_cards_of_the_deck_editor() => Sta.Run(() =>
    {
        var items = Pack.Spells.Take(15).Select((s, i) => (s, 1, Pack.Gear[i])).ToArray();
        var off = new HashSet<string>();
        var gear = new DeckGear(() => DeckLimits.Standard, () => items, (piece, card) => { if (!off.Remove(piece + card)) off.Add(piece + card); }, null, (piece, card) => off.Contains(piece + card));
        var page = new DeckEditor(Pack, DeckRules.New("d", "My deck", "fire"), 50, new Dictionary<string, int> { [Pack.Spells[0].Id] = 3 }, _ => { }, schoolLocked: true, gear: gear);
        // Nothing scrolls here any more: all of them stand on the page of the deck, and one that is out says so.
        Sta.Layout(page, 1280, 720);
        Assert.Equal(15, Sta.Ids(page, "ItemCard_").Length);
        page.SwitchItem(items[8].Item3.Id, items[8].s.Id);
        Sta.Layout(page, 1280, 720);
        Assert.Equal(15, Sta.Ids(page, "ItemCard_").Length);
        Assert.Equal(items[8].s.Id, Assert.Single(items, s => Sta.Said(Sta.Part(page, "ItemCard_" + s.s.Id)).Split('\n').Contains("Out")).s.Id);
        Assert.Single(off);
    });

    [Fact]
    public void The_long_battle_report() => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 8, Seed = 3, Difficulty = Difficulty.Easy });
        var over = new DuelStep.DuelOver(0, 7, false) { Before = session.View, After = session.View };
        var report = new BattleReport();
        report.Add(over);
        Assert.Equal(16, report.Wizards.Count);
        var page = new EndScreen(over, report: report, pack: Pack);
        Check(page, () => { Click(page, "ToggleReport"); Click(page, "ToggleReport"); });
    });

    [Fact]
    public void The_news_of_a_lobby() => Sta.Run(() =>
    {
        using var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, Difficulty = Difficulty.Easy, PlayerSchool = "fire" }, out string? why, port: 0)
            ?? throw new InvalidOperationException(why);
        var page = new LobbyScreen(host);
        for (int i = 0; i < 3; i++) page.AddNews(Replay.WonLine("Ben against a computer wizard with a very long name indeed", 1), ("Save replay", () => "Saved"));
        Check(page, page.Refresh, 20);
    });

    private static Player Played() => new("RoosterCat", new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), Enumerable.Range(0, 14).Select(i => new DuelRecord
    {
        WhenUtc = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc).AddHours(i), Result = DuelResult.Won, SideSize = 1 + i % 4, School = Palette.SchoolOrder[i % 7], Against = [Palette.SchoolOrder[(i + 3) % 7]],
        Rounds = 7, DamageDealt = 1000 + i, Casts = 6, Spells = new Dictionary<string, int> { [Pack.Spells[i].Id] = 2 },
    }).ToArray());

    [Fact]
    public void The_statistics() => Sta.Run(() =>
    {
        var store = new HabitStore(_folder);
        store.Merge("RoosterCat", new HabitCounts(10, 6, 18, 2, 1, 1, new Dictionary<string, int> { ["storm"] = 4, ["fire"] = 2 }));
        var page = new StatsPage(Played(), Pack.Spells, store);
        Click(page, "StatsAll");
        Check(page, () => page.ForgetButton!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)));
    });
}
