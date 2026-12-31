using System.Diagnostics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Monster Lanes with a friend, in two windows that share one lobby on this computer (user, 2026-12-29: "this monster duels should also work in multiplayer").</summary>
[Collection("GlSounds")]
public sealed class LaneOnlineGlTests : IDisposable
{
    private static readonly ContentPack Pack = LanePack.Make(SampleContent.StarterPack);
    private readonly string _at = Path.Combine(Path.GetTempPath(), "wd-lanes-on-" + Guid.NewGuid().ToString("N"));
    private readonly List<AppRouter> _routers = new();
    private readonly HashSet<ScreenPage> _painted = new();          // a page starts its clock when it is first painted
    private DateTime _now = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);

    public LaneOnlineGlTests() => GameModes.WithLanes = true;

    public void Dispose()
    {
        Sketch.Answer = null;
        foreach (var r in _routers) r.SaveAndClose();
        GameModes.WithLanes = false;
        try { if (Directory.Exists(_at)) Directory.Delete(_at, true); } catch (IOException) { }
    }

    private AppRouter Router(string who, LaneDeck? deck = null)
    {
        string at = Path.Combine(_at, who);
        new Settings { LaneDeck = deck, LastPlayer = new PlayerStore(Path.Combine(at, "players")).SignIn(who, out _)!.Name }.Save(at);
        var router = new AppRouter(at, true) { DuelClock = () => _now, HostPort = 0 };
        router.Host.Layout(1280, 720);
        _routers.Add(router);
        return router;
    }

    private bool Pump(Func<bool> until, double seconds, params AppRouter[] routers)
    {
        var wall = Stopwatch.StartNew();
        while (!until())
        {
            if (wall.Elapsed.TotalSeconds > seconds) return false;
            foreach (var r in routers) { _now = _now.AddSeconds(.05); r.Tick(.05); r.Host.Layout(1280, 720); if (r.Current is LaneMatchPage page && _painted.Add(page)) Draw2DSurface.RenderRgba(1280, 720, c => r.Render(c)); }
            Thread.Sleep(5);
        }
        return true;
    }

    private static void Draw(CareerPage page) => ChromeSheet.Render(new CareerView(page), 1280, 720);
    private static LanePage Match(AppRouter r) => Assert.IsType<LaneMatchPage>(r.Current).Lanes;
    private static LaneLobbyScreen Page(AppRouter r) => Assert.IsType<LaneLobbyScreen>(r.Current);
    /// <summary>How many things of this player's deck the lobby shows.</summary>
    private static int Seen(AppRouter r, int player) => Page(r).Spots.Keys.Count(k => k.StartsWith($"LaneSeen_{player}_", StringComparison.Ordinal));
    private static ActionButton Board(AppRouter r, string id) => Page(r).Boards.TryGetValue(id, out var b) ? b : throw new InvalidOperationException($"no board {id}: {string.Join(", ", Page(r).Boards.Keys)}");
    private static void Click(AppRouter r, string id)
    {
        r.Host.Layout(1280, 720);
        Press(r, Board(r, id));
    }

    private static void Press(AppRouter r, Element e)
    {
        r.Host.Layout(1280, 720);
        var at = HoverTip.OnScreen(e);
        var (x, y) = ((int)(at.X + at.Width / 2), (int)(at.Y + at.Height / 2));
        r.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
        r.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
        r.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
    }

    private static void Text(AppRouter r, string text)
    {
        r.Host.Layout(1280, 720);
        Press(r, Find(r.Root) ?? throw new InvalidOperationException($"no board '{text}' on {r.CurrentRoute}"));
        ActionButton? Find(Element e) => e is ActionButton b && b.Text == text ? b : e.VisualChildren.Select(Find).FirstOrDefault(x => x is not null);
    }

    /// <summary>Two windows on the lanes page of one lobby.</summary>
    private (AppRouter Host, AppRouter Ben) Together(LaneDeck? bens = null)
    {
        var host = Router("Ann");
        var ben = Router("Ben", bens);
        Text(host, "Play with others");
        Text(host, "Open a lobby");
        var lobby = Assert.IsType<HostLobby>(host.Lobby);
        Text(ben, "Play with others");
        Assert.IsType<OthersPage>(ben.Current).Address = $"127.0.0.1:{lobby.Port}";
        Text(ben, "Join");
        Assert.True(Pump(() => ben.Lobby is not null, 15, host, ben), "Ben did not get in");
        lobby.GoTo(LobbyStep.Lanes);
        Assert.True(Pump(() => host.Current is LaneLobbyScreen && ben.Current is LaneLobbyScreen, 10, host, ben), $"{host.CurrentRoute} {ben.CurrentRoute}");
        return (host, ben);
    }

    [Fact]
    public void My_own_numbers_count_alone_and_never_with_others()
    {
        Directory.CreateDirectory(_at);
        string file = Path.Combine(_at, "monster-duels.json");
        const string bunny = "rogue.wandering-dust-bunny";
        int usual = LaneCards.Of(bunny).Health;
        File.WriteAllText(file, $$"""{"format":"wizardsduel-monster-duels","version":1,"monsters":[{"id":"{{bunny}}","cost":2,"health":777,"damage":150,"kind":"heal","hits":["2x fire.spark"],"helps":[]}, {"id":"nobody"}]}""");
        try
        {
            var host = Router("Ann");
            host.LaneFileForTest = file;
            host.ShowLanes();
            Assert.Equal(777, LaneCards.Of(bunny).Health);
            Assert.Equal("1 changed by you, 1 left out", Assert.IsType<LaneSetupPage>(host.Current).Setup.OwnNumbers);
            Draw(Assert.IsType<LaneSetupPage>(host.Current).Setup);

            host = Router("Ann");
            host.LaneFileForTest = file;
            Assert.Equal(777, LaneCards.Of(bunny).Health);         // still on from the page before
            host.ShowLanes();
            host.ShowModes();
            Text(host, "Back");
            Text(host, "Play with others");
            Text(host, "Open a lobby");
            Assert.NotNull(host.Lobby);
            Assert.Equal(usual, LaneCards.Of(bunny).Health);
            Assert.Equal(usual, host.Lobby.LaneCardsPack.Characters.First(c => c.Id == bunny).Build.BaseMaxHealth);

            // A file that is gone or broken: the game's own.
            var alone = Router("Eve");
            alone.LaneFileForTest = file;
            alone.ShowLanes();
            Assert.Equal(777, LaneCards.Of(bunny).Health);
            File.WriteAllText(file, "{");
            alone.ShowLanes();
            Assert.Equal((usual, "your file can not be read"), (LaneCards.Of(bunny).Health, Assert.IsType<LaneSetupPage>(alone.Current).Setup.OwnNumbers));
            File.Delete(file);
            alone.ShowLanes();
            Assert.Equal((usual, ""), (LaneCards.Of(bunny).Health, Assert.IsType<LaneSetupPage>(alone.Current).Setup.OwnNumbers));
        }
        finally { LaneNumbers.Use(null); }
    }

    private (AppRouter Host, AppRouter Ben) Playing()
    {
        var (host, ben) = Together(LaneDeck.Starter("storm"));
        Click(ben, "LaneReady");
        Assert.True(Pump(() => Board(host, "LaneStart").IsEnabled, 10, host, ben), host.Lobby!.State.WhyNotStartLanes());
        Click(host, "LaneStart");
        Assert.True(Pump(() => host.Current is LaneMatchPage && ben.Current is LaneMatchPage, 10, host, ben), $"{host.CurrentRoute} {ben.CurrentRoute}");
        return (host, ben);
    }

    /// <summary>Picks a card that can be paid and plays it into the middle; gives its name.</summary>
    private string Play(AppRouter who, int side, params AppRouter[] all)
    {
        var page = Match(who);
        int hand = -1;
        Assert.True(Pump(() => (hand = Enumerable.Range(0, page.Match.Side(side).Hand.Length).FirstOrDefault(h => page.Match.WhyNot(side, h, 1) is null, -1)) >= 0, 30, all), "nothing can be paid");
        string card = page.Match.Side(side).Hand[hand].Id;
        page.Pick(hand);
        Assert.True(page.PlayInto(1));
        Assert.True(Pump(() => page.Match.Monsters.Any(m => m.Side == side && m.Card.Id == card), 10, all), "the card never came down");
        return card;
    }

    [Fact]
    public void A_side_spell_of_the_guest_hangs_over_the_same_duel_on_both_screens()
    {
        var (host, ben) = Playing();
        Play(host, 0, host, ben);
        Play(ben, 1, host, ben);
        var (his, mine) = (Match(ben), Match(host));
        for (int tries = 0; tries < 12; tries++)
        {
            (int Hand, LaneFight Fight)? can = null;
            Assert.True(Pump(() => (can = his.Match.Fights.Where(f => f.Round > 0 && f.Ends - his.Match.Now > 6).SelectMany(f => new[] { 4, 5 }.Select(h => (h, f))).Where(x => his.Match.WhyNot(1, x.h, x.f.Id) is null).Cast<(int, LaneFight)?>().FirstOrDefault()) is not null, 60, host, ben), "no duel to throw at");
            string spell = his.Match.Side(1).CardAt(can!.Value.Hand)!;
            int id = can.Value.Fight.Id;
            his.Pick(can.Value.Hand);
            Assert.True(his.PlayInto(id));
            bool Hangs(LanePage page) => page.Match.Fights.FirstOrDefault(f => f.Id == id)?.Thrown.Any(t => t.Side == 1 && t.Spell == spell) == true;
            // The duel may be over before the host hears of it: then again.
            if (!Pump(() => Hangs(mine), 4, host, ben)) continue;
            Assert.True(Pump(() => Hangs(his), 4, host, ben));
            Assert.Null(his.Picked);
            return;
        }
        Assert.Fail("none ever came down");
    }

    [Fact]
    public void The_lobby_page_seats_two_shows_their_wizards_and_starts_when_the_guest_is_ready()
    {
        var (host, ben) = Together(LaneDeck.Starter("storm"));
        Assert.True(Pump(() => host.Lobby!.State.LanePlayers[1]?.LaneSchool == "storm" && Page(host).SaidNow.Any(s => s.StartsWith("Storm, ")), 10, host, ben), string.Join(" | ", Page(host).SaidNow));
        Assert.Contains("Ann", Page(ben).SaidNow);
        Assert.Contains("Ben is not ready yet.", Page(host).SaidNow);
        Assert.False(Board(host, "LaneStart").IsEnabled);
        Click(ben, "LaneReady");
        Assert.True(Pump(() => Board(host, "LaneStart").IsEnabled, 10, host, ben));

        // Ben gets up: the computer has the place, and the host says how good it is.
        Click(ben, "LaneGetUp");
        Assert.True(Pump(() => Page(host).Boards.ContainsKey("LaneLobbyLevel_Hard"), 10, host, ben));
        Click(host, "LaneLobbyLevel_Hard");
        Assert.True(Pump(() => Page(ben).SaidNow.Any(s => s == "Hard"), 10, host, ben), string.Join(" | ", Page(ben).SaidNow));
        Assert.Contains(Page(ben).SaidNow, s => s == "Watching: Ben");
    }

    [Fact]
    public void Everybody_has_their_own_end_near_and_a_card_of_one_comes_down_at_both()
    {
        var (host, ben) = Playing();
        var (a, b) = (Match(host), Match(ben));
        Assert.True(a.IsOnline && b.IsOnline && !b.Watches);
        foreach (var (who, side, own, other) in new[] { (ben, 1, b, a), (host, 0, a, b) })
        {
            string card = Play(who, side, host, ben);
            Assert.True(Pump(() => other.Match.Monsters.Any(m => m.Side == side && m.Card.Id == card), 10, host, ben), "it never came to the other");
            // It has just set out: near for whoever played it, far for the other. The middle is the middle for both.
            var (near, far) = (own.SpotOf(own.Match.Monsters.First(m => m.Side == side && m.Card.Id == card)), other.SpotOf(other.Match.Monsters.First(m => m.Side == side && m.Card.Id == card)));
            Assert.True(near.Y > far.Y + 150, $"near {near}, far {far}");
        }
        Draw(a);
        Draw(b);
    }

    [Fact]
    public void The_menu_does_not_stop_a_match_with_others_and_giving_up_ends_it_for_both()
    {
        var (host, ben) = Playing();
        var b = Match(ben);
        b.Key(CareerKey.Back, true);
        int at = b.Match.Now;
        Assert.True(Pump(() => b.Match.Now > at + 20, 10, host, ben), "it stood still under the menu");
        Draw(b);
        Assert.True(b.Click("LanesGiveUp"));
        Assert.True(Pump(() => b.IsOver && Match(host).IsOver, 10, host, ben));
        Assert.Equal("Ben gave up.", Match(host).EndWords());
        Assert.Equal("You gave up.", b.EndWords());
        Draw(b);
        Assert.True(b.Click("LanesLeave"));
        Assert.True(Pump(() => ben.Current is LaneLobbyScreen, 10, host, ben));
        Draw(Match(host));
        Assert.True(Match(host).Click("LanesLeave"));
        Assert.True(Pump(() => Board(ben, "LaneReady").IsEnabled, 10, host, ben));
        Click(ben, "LaneReady");
        Assert.True(Pump(() => host.Current is LaneLobbyScreen && host.Lobby!.State.WhyNotStartLanes() is null, 10, host, ben), host.Lobby!.State.WhyNotStartLanes());       // and once more
    }

    [Fact]
    public void Whoever_loses_the_line_is_waited_for_and_comes_back_into_the_match()
    {
        var (host, ben) = Playing();
        var before = Match(ben);
        ((GuestLobby)ben.Lobby!).CutForTest();
        Assert.True(Pump(() => Match(host).WaitingWords?.Contains("Ben") == true, 15, host, ben), "the host never said that Ben is away");
        Assert.True(Pump(() => ben.Current is LaneMatchPage p && p.Lanes != before && p.Lanes.Match.Now > 0, 30, host, ben), $"Ben is on {ben.CurrentRoute}");
        Assert.True(Pump(() => Match(host).WaitingWords is null, 10, host, ben));
        int at = Match(ben).Match.Now;
        Assert.True(Pump(() => Match(ben).Match.Now > at + 10 && Math.Abs(Match(ben).Match.Now - Match(host).Match.Now) < 20, 15, host, ben));
    }

    [Fact]
    public void Who_watches_sees_both_names_and_plays_nothing()
    {
        var (host, ben) = Together();
        Click(ben, "LaneGetUp");
        Assert.True(Pump(() => host.Lobby!.State.LanePlayers[1] is null && Board(host, "LaneStart").IsEnabled, 10, host, ben));
        Click(host, "LaneStart");
        Assert.True(Pump(() => ben.Current is LaneMatchPage, 10, host, ben));
        var b = Match(ben);
        Assert.True(b.Watches);
        b.Pick(0);
        Assert.Null(b.Picked);
        Assert.False(b.PlayInto(1));
        Draw(b);
        Assert.False(b.Click("Hand_0"));
        b.Key(CareerKey.Back, true);
        Draw(b);
        Assert.True(b.Click("LanesLeave"));
        Assert.True(Pump(() => ben.Current is LaneLobbyScreen && Page(ben).Boards.ContainsKey("LaneWatch"), 10, host, ben));
        Click(ben, "LaneWatch");
        Assert.True(Pump(() => ben.Current is LaneMatchPage, 10, host, ben));
    }

    /// <summary>Some monsters share a drawing that has another name than their card.</summary>
    [Fact]
    public void Every_monster_and_every_guard_can_be_shown_on_the_lobby_page()
    {
        using var lobby = HostLobby.Open(SampleContent.StarterPack, "Ann", new DuelChoices(), out string? why, port: 0, onlyHere: true);
        Assert.True(lobby is not null, why);
        lobby!.GoTo(LobbyStep.Lanes);
        var guards = Pack.Minions.Select(m => m.Id).ToArray();
        var monsters = LaneCards.All.Select(c => c.Id).ToArray();
        for (int i = 0; i * LaneCards.DeckSize < monsters.Length || i < guards.Length; i++)
        {
            var deck = new LaneDeck("fire", [guards[i % guards.Length]], monsters.Concat(monsters).Skip(i * LaneCards.DeckSize % monsters.Length).Take(LaneCards.DeckSize).ToArray());
            Assert.Null(deck.WhyNot(Pack));
            var page = new LaneLobbyScreen(lobby, deck, () => []);
            ChromeSheet.Render(page, 640, 360);
            Assert.Contains(page.SaidNow, s => s.StartsWith("Minion, "));
        }
    }

    /// <summary>From either end: of two duels in a lane, the one that is farther away stands higher.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Two_duels_of_a_lane_stand_in_the_order_they_are_in(int side)
    {
        for (int seed = 1; seed < 40; seed++)
        {
            var start = new LaneStart(1, seed, "ice", [new LaneSeat(0, "Ann", LaneDeck.Random(Pack, seed)), new LaneSeat(1, "Ben", LaneDeck.Random(Pack, seed + 100))], [], 0);
            var follow = new LaneFollow(Pack, start, inline: true);
            LaneComputer[] both = [new(0, Difficulty.Medium, seed), new(1, Difficulty.Medium, seed + 1)];
            var page = new LanePage(Pack, follow, start, side);
            Draw(page);
            for (int i = 0; i < 1500 && follow.Match.Result is null; i++)
            {
                if (follow.Match.Step()) foreach (var one in both) one.Think(follow.Match);
                var two = follow.Match.Fights.Where(f => f.Wizard is null).GroupBy(f => f.Lane).FirstOrDefault(g => g.Count() > 1)?.OrderBy(f => f.At).ToArray();
                if (two is null) continue;
                for (int t = 0; t < 40; t++) page.Tick(.05);
                Assert.Equal(side == 0, page.Middle(two[0]).Y > page.Middle(two[1]).Y);
                return;
            }
        }
        Assert.Fail("no two duels in one lane");
    }

    [Fact]
    public void A_deck_changed_while_a_match_starts_is_taken_for_the_next_one()
    {
        var (host, ben) = Together(LaneDeck.Starter("storm"));
        Click(ben, "LaneGetUp");
        Assert.True(Pump(() => host.Lobby!.State.LanePlayers[1] is null && Board(host, "LaneStart").IsEnabled, 10, host, ben));
        Click(ben, "LaneLobbyDeck");
        var setup = Assert.IsType<LaneSetupPage>(ben.Current).Setup;
        Draw(setup);
        Assert.True(setup.Click("LaneSchool_ice"));
        Click(host, "LaneStart");
        Assert.True(Pump(() => ben.Current is LaneMatchPage, 10, host, ben));
        var b = Match(ben);
        b.Key(CareerKey.Back, true);
        Draw(b);
        Assert.True(b.Click("LanesLeave"));
        Assert.True(Pump(() => ben.Current is LaneLobbyScreen && host.Lobby!.State.People.Single(p => p.Name == "Ben").LaneSchool == "ice", 10, host, ben));
    }

    [Fact]
    public void Two_against_two_with_a_friend_beside_me_the_computer_fills_in_and_the_slower_speed_counts()
    {
        var (host, ben) = Together(LaneDeck.Starter("storm") with { TeamGuard = "minion.fairy" });
        Click(host, "LaneTwo");
        Assert.True(Pump(() => ben.Lobby!.State.LaneTeams, 10, host, ben));
        Click(ben, "LaneSeat_2");                                     // beside the host, not against them
        Assert.True(Pump(() => host.Lobby!.State.LanePlayers[2]?.Name == "Ben", 10, host, ben));
        // Ann sees what Ben and the computers bring, their guards too (user: "should show a preview of the enemy's and teammates decks").
        foreach (int player in new[] { 1, 2, 3 }) Assert.Equal(LaneCards.DeckSize + LaneSpells.DeckSize + 1, Seen(host, player));
        Assert.Equal(0, Seen(host, 0));       // my own is below
        Click(ben, "LaneReady");
        Assert.True(Pump(() => Board(host, "LaneStart").IsEnabled, 10, host, ben), host.Lobby!.State.WhyNotStartLanes());
        Click(host, "LaneStart");
        Assert.True(Pump(() => host.Current is LaneMatchPage && ben.Current is LaneMatchPage, 10, host, ben), $"{host.CurrentRoute} {ben.CurrentRoute}");
        var (a, b) = (Match(host), Match(ben));
        Assert.True(a.Match.IsTeams && b.Match.IsTeams);
        Assert.Equal(["minion.fairy"], a.Match.Side(2).Guards.Select(g => g.Minion));
        Assert.True(a.Match.Side(2).Pips >= 6 * LaneRules.Pip);       // the fairy costs 4 of ten points

        a.PickSpeed(PlaySpeed.Fast);
        Assert.True(Pump(() => a.SpeedWords is not null, 10, host, ben));
        Assert.Contains("Ben", a.SpeedWords);
        b.PickSpeed(PlaySpeed.Instant);
        Assert.True(Pump(() => a.SpeedWords is null && b.SpeedWords is not null, 10, host, ben));
        Assert.Contains("Ann", b.SpeedWords);
        Draw(b);
        // Whoever comes back finds the speed they had picked.
        Pump(() => false, .3, host, ben);
        var again = new LanePage(Pack, b.Following!, new LaneStart(1, 6, "ice", Enumerable.Range(0, 4).Select(i => new LaneSeat(i, i == 0 ? "Ann" : "Ben", LaneDeck.Starter())).ToArray(), [], 0), 2);
        Assert.Equal((PlaySpeed.Instant, b.SpeedWords), (again.Speed, again.SpeedWords));

        // Ben plays a card of his own: it stands on our side on both screens.
        string card = b.Match.Side(2).Hand[0].Id;
        Assert.True(Pump(() => b.Match.WhyNot(2, 0, 1) is null || b.Match.Side(2).Hand[0].Id != card, 40, host, ben));
        b.Pick(0);
        Assert.True(b.PlayInto(1), b.Said);
        Assert.True(Pump(() => a.Match.Monsters.Any(m => m.Player == 2 && m.Side == 0) && b.Match.Monsters.Any(m => m.Player == 2), 10, host, ben));

        // He leaves: the computer plays on for him, and the match with it.
        b.Key(CareerKey.Back, true);
        Draw(b);
        Assert.True(b.Click("LanesGiveUp"));
        Assert.True(Pump(() => a.Said?.Contains("Ben has left", StringComparison.Ordinal) == true, 10, host, ben), a.Said);
        Assert.Null(a.Match.Result);

        // From now on he watches, and can go back to the lobby.
        Assert.True(Pump(() => b.Watches, 10, host, ben), b.Said);
        Draw(b);
        b.Key(CareerKey.Back, false);
        b.Key(CareerKey.Back, true);
        Draw(b);
        Assert.True(b.Click("LanesLeave"));
        Assert.True(Pump(() => ben.Current is not LaneMatchPage && host.Lobby!.State.People.Single(p => p.Name == "Ben").InDuel == false, 10, host, ben), $"{ben.CurrentRoute}");
        Assert.Null(a.Match.Result);
    }

    [Fact]
    public void News_of_one_does_not_wipe_out_the_wait_for_another()
    {
        var start = new LaneStart(1, 6, "ice", [new LaneSeat(1, "Ann", LaneDeck.Starter()), new LaneSeat(2, "Ben", LaneDeck.Starter("ice"))], [], 0);
        var page = new LanePage(Pack, new LaneFollow(Pack, start, inline: true), start, null);
        page.Hear(new LaneAway(0, "Ann", 15, false));
        page.Hear(new LaneAway(1, "Ben", 0, true));
        Assert.Contains("Ann", page.WaitingWords);
        page.Hear(new LaneAway(0, "Ann", 0, false));
        Assert.Null(page.WaitingWords);
    }

    [Fact]
    public void My_deck_is_changed_over_the_lobby()
    {
        var (host, ben) = Together(LaneDeck.Starter("storm"));
        Click(ben, "LaneLobbyDeck");
        var setup = Assert.IsType<LaneSetupPage>(ben.Current).Setup;
        Draw(setup);
        Assert.False(setup.Click("LaneLevel_Hard"));
        Assert.True(setup.Click("LaneSchool_ice"));
        Draw(setup);
        Assert.True(setup.Click("LaneFight"));
        Assert.IsType<LaneLobbyScreen>(ben.Current);
        Assert.True(Pump(() => host.Lobby!.State.LanePlayers[1]?.LaneSchool == "ice", 10, host, ben));
    }
}
