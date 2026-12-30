using System.IO;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The GL twin of the App's <c>NewLookListPlaceTests</c>: a list stays where it was scrolled to when its page is drawn again.</summary>
public sealed class NewLookListPlaceGlTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-listplace-" + Guid.NewGuid().ToString("N"));
    public NewLookListPlaceGlTests() => NewLook.On = true;
    public void Dispose() { Seen.AsStarted(); if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static ContentPack Pack => SampleContent.StarterPack;

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static IEnumerable<ScrollViewer> Lists(Element page, double wide) => Walk(page).OfType<ScrollViewer>().Where(s => wide == 0 ? !double.IsNaN(s.Width) : Math.Abs(s.Width - wide) < .01);

    /// <summary>Turns the wheel over the list, does what draws the page again, and looks where the new list stands.</summary>
    private static void Check(Element page, Action again, double wide = 0)
    {
        var host = new UiHost(UiFonts.Lato()) { Root = page };
        void Show() => Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });
        double Max(ScrollViewer s) => s.Content!.DesiredSize.Height - s.RenderBounds.Height;
        Show();
        var was = Lists(page, wide).Single(s => Max(s) > 1);
        wide = was.Width;
        var seen = was.RenderBounds;
        for (var up = was.Parent; up is not null; up = up.Parent) if (up is PartScale scale) seen = scale.RenderBounds;
        double moved = 0;
        was.Scrolled += at => moved = at;
        was.OnMouseWheel(new MouseWheelEventArgs(new Point(seen.X + 10, seen.Y + 10), -1));
        Show();
        double to = was.VerticalOffset;
        Assert.True(to > 5 && moved > 5, "the wheel moved the list");
        again();
        Show();
        var now = Lists(page, wide).Single();
        Assert.NotSame(was, now);
        Assert.Equal(to, now.VerticalOffset, 1);
    }

    private static void Click(ActionButton? b) => b!.OnKeyDown(new KeyEventArgs(Key.Enter));

    [Fact]
    public void The_cards_to_combine()
    {
        var three = Pack.Spells.Where(s => s.SchoolId == "fire" && s.Version is null).ToDictionary(s => s.Id, _ => 3);
        var run = Runs.New(3, "fire", 1, Pack) with { Level = 50, Collection = three };
        Assert.True(Bazaar.CombineOptions(run, Pack).Count > 5);
        var page = new RunEventPage(run, new MapNode(40, 5, 2, EventKind.Campfire, 12, Array.Empty<int>()), Pack, stash: true);
        Check(page, () => page.ChooseCombineDestination(CardDestination.Treasure));
    }

    /// <summary>A stop of a party is a new page for every word of the host.</summary>
    [Fact]
    public void The_cards_to_combine_of_a_party()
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
    }

    [Fact]
    public void The_packs_of_a_draft()
    {
        var rules = new DraftRules(10, 10, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion) }, 7);
        var work = new DraftWork(Pack, rules, "RoosterCat", 50, DateTime.UtcNow) { Ripped = true, Deck = DeckRules.New("draft.fire", "My draft", "fire") };
        var page = new DraftPage(Pack, work, 50, DuelFormat.PvPAlternating);
        Check(page, () =>
        {
            Click(page.EditButton);
            Click(page.Editor!.DoneButton);
        });
    }

    [Fact]
    public void The_item_cards_of_the_deck_editor()
    {
        var items = Pack.Spells.Take(15).Select((s, i) => (s, 1, Pack.Gear[i])).ToArray();
        var off = new HashSet<string>();
        var gear = new DeckGear(() => DeckLimits.Standard, () => items, (piece, card) => { if (!off.Remove(piece + card)) off.Add(piece + card); }, null, (piece, card) => off.Contains(piece + card));
        var page = new DeckEditor(Pack, DeckRules.New("d", "My deck", "fire"), 50, new Dictionary<string, int> { [Pack.Spells[0].Id] = 3 }, _ => { }, schoolLocked: true, gear: gear);
        var host = new UiHost(UiFonts.Lato()) { Root = page };
        // Nothing scrolls here any more: all of them stand on the page of the deck, and one that is out says so.
        host.Layout(1280, 720);
        Assert.Equal(15, Seen.Ids(page, "ItemCard_").Length);
        page.SwitchItem(items[8].Item3.Id, items[8].s.Id);
        host.Layout(1280, 720);
        Assert.Equal(15, Seen.Ids(page, "ItemCard_").Length);
        Assert.Equal(items[8].s.Id, Assert.Single(items, s => Seen.Said(Seen.The(page, "ItemCard_" + s.s.Id)).Split('\n').Contains("Out")).s.Id);
        Assert.Single(off);
    }

    [Fact]
    public void The_long_battle_report()
    {
        using var session = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 8, Seed = 3, Difficulty = Difficulty.Easy });
        var over = new DuelStep.DuelOver(0, 7, false) { Before = session.View, After = session.View };
        var report = new BattleReport();
        report.Add(over);
        Assert.Equal(16, report.Wizards.Count);
        var page = new EndScreen(over, report: report, pack: Pack);
        Check(page, () => { Click(page.ReportToggle); Click(page.ReportToggle); });
    }

    [Fact]
    public void The_news_of_a_lobby()
    {
        using var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, Difficulty = Difficulty.Easy, PlayerSchool = "fire" }, out string? why, port: 0)
            ?? throw new InvalidOperationException(why);
        var page = new LobbyScreen(host);
        for (int i = 0; i < 3; i++) page.AddNews(Replay.WonLine("Ben against a computer wizard with a very long name indeed", 1), ("Save replay", () => "Saved"));
        Check(page, page.Refresh);
    }

    [Fact]
    public void The_address_of_a_lobby_can_be_copied()
    {
        string? taken = null;
        ArcanaDuel.Render.Windowing.Clipboard.Other = (() => null, text => { taken = text; return true; });
        try
        {
            using var host = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, Difficulty = Difficulty.Easy, PlayerSchool = "fire" }, out string? why, port: 0)
                ?? throw new InvalidOperationException(why);
            var page = new LobbyScreen(host, findAddresses: () => new[] { new LocalAddress("25.12.34.56", true, "Hamachi") });
            var drawn = new UiHost(UiFonts.Lato()) { Root = page };
            Draw2DSurface.RenderRgba(1280, 720, c => { drawn.Layout(1280, 720); drawn.Render(c); });
            var copy = Seen.The(page, "CopyAddress0");
            copy.OnKeyDown(new KeyEventArgs(Key.Enter));
            Assert.Equal($"25.12.34.56:{host.Port}", taken);
        }
        finally { ArcanaDuel.Render.Windowing.Clipboard.Other = null; }
    }

    private static Player Played() => new("RoosterCat", new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc), Enumerable.Range(0, 14).Select(i => new DuelRecord
    {
        WhenUtc = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc).AddHours(i), Result = DuelResult.Won, SideSize = 1 + i % 4, School = Palette.SchoolOrder[i % 7], Against = [Palette.SchoolOrder[(i + 3) % 7]],
        Rounds = 7, DamageDealt = 1000 + i, Casts = 6, Spells = new Dictionary<string, int> { [Pack.Spells[i].Id] = 2 },
    }).ToArray());

    [Fact]
    public void The_statistics()
    {
        var store = new HabitStore(_folder);
        store.Merge("RoosterCat", new HabitCounts(10, 6, 18, 2, 1, 1, new Dictionary<string, int> { ["storm"] = 4, ["fire"] = 2 }));
        var page = new StatsPage(Played(), Pack.Spells, store);
        Click(Walk(page).OfType<ActionButton>().Single(b => b.Text == "Every number"));
        Check(page, () => Click(page.ForgetButton));
    }
}
