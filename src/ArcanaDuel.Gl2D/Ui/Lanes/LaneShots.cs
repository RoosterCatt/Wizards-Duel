using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Monster Lanes for pictures (<c>--deepshot &lt;folder&gt; ^lanes</c>): nothing is saved.</summary>
internal static class LaneShots
{
    /// <summary>Only what is asked for is played: a whole match takes a while.</summary>
    public static IEnumerable<(string Name, CareerPage Page)> All(string only)
    {
        var pack = LanePack.Make(SampleContent.StarterPack);
        var all = new List<(string Name, Func<CareerPage> Page)>
        {
            ("lanes-setup", () => new LaneSetup(pack, LaneDeck.Starter(), Difficulty.Medium)),
            ("lanes-setup-guards", () =>
            {
                var guards = new LaneSetup(pack, LaneDeck.Random(pack, 4) with { Guards = [] }, Difficulty.Hard);
                guards.Show(LaneSetup.Shelf.Guards);
                return guards;
            }),
            ("lanes-setup-spells", () => { var spells = new LaneSetup(pack, LaneDeck.Random(pack, 4) with { Spells = [.. LaneDeck.Starter().Spells.Take(4)] }, Difficulty.Medium); spells.Show(LaneSetup.Shelf.Spells); return spells; }),
            ("lanes-new-spells", () =>
            {
                string[] six = ["ice.tidewall", "balance.warband-edge", "life.gentle-rain", "death.bad-smell", "fire.chili-night", "storm.swamp-concert"];
                var spells = new LaneSetup(pack, LaneDeck.Starter() with { Spells = six }, Difficulty.Medium);
                spells.Show(LaneSetup.Shelf.Spells);
                return spells;
            }),
            ("lanes-throw", () => Throwing(Played(pack, 2, 75))),
            ("lanes-thrown", () => Throwing(Played(pack, 2, 75), thrown: true)),
            ("lanes-home-thrown", () =>
            {
                var page = Played(pack, 2, 190);
                bool Home() => Enumerable.Range(LaneRules.Hand, LaneSpells.Hand).Any(h => page.Match.Fights.Any(f => f.Wizard == 0 && page.Match.Play(0, h, f.Id)));
                for (int i = 0; i < 6000 && page.Match.Result is null && !Home(); i++) { page.Tick(.05); System.Threading.Thread.Sleep(1); }
                return page;
            }),
            ("lanes-zoom-throw", () => Throwing(Close(Played(pack, 2, 140), wizard: false))),
            ("lanes-setup-about", () =>
            {
                var about = new LaneSetup(pack, LaneDeck.Starter(), Difficulty.Medium) { Owns = id => LaneDeck.Starter().Monsters.Contains(id) || LaneCards.Of(id).Cost < 3 };
                Rests(about, 1100, 520);
                return about;
            }),
            ("lanes-setup-minion", () => { var minion = new LaneSetup(pack, LaneDeck.Starter(), Difficulty.Medium); minion.Show(LaneSetup.Shelf.Guards); Rests(minion, 860, 460); return minion; }),
            ("lanes-setup-wizard", () => { var wizard = new LaneSetup(pack, LaneDeck.Starter(), Difficulty.Medium); Rests(wizard, 640, 230); return wizard; }),
            ("lanes-board-about", () => { var page = Played(pack, 2, 45); Rests(page, 820, 820); return page; }),
            ("lanes-setup-team", () => { var team = new LaneSetup(pack, LaneDeck.Starter() with { TeamGuard = "minion.fairy" }, Difficulty.Medium) { Teams = true }; team.Show(LaneSetup.Shelf.Guards); return team; }),
            ("lanes-team", () => Team(pack, 3, 70)),
            ("lanes-team-late", () => Team(pack, 3, 190)),
            ("lanes-hand-about", () => { var page = Played(pack, 2, 45); Rests(page, 860, 980); return page; }),
            ("lanes-overtime", () => Played(pack, 12, 312)),
            ("lanes-ghost", () => { var page = Played(pack, 2, 60); for (int i = 0; i < 9000 && !page.Match.Monsters.Any(m => page.Ghost(m) > .9); i++) { page.Tick(.05); if (page.Match.Now % 40 == 0) System.Threading.Thread.Sleep(1); } return page; }),
            ("lanes-start", () => Played(pack, 1, 0)),
            ("lanes-end", () => { var over = Played(pack, 3, 20); over.Match.GiveUp(0); return over; }),
            ("lanes-menu", () => { var paused = Played(pack, 5, 40); paused.Key(CareerKey.Back, true); return paused; }),
            ("lanes-picked", () => { var picked = Played(pack, 6, 3); picked.Pick(picked.Match.Side(0).Hand.ToList().FindIndex(c => c.Cost == picked.Match.Side(0).Hand.Min(h => h.Cost))); return picked; }),
        };
        all.Add(("lanes-zoom", () => Close(Played(pack, 2, 75), wizard: false)));
        all.Add(("lanes-setup-minibosses", () => { var some = new LaneSetup(pack, LaneDeck.Starter(), Difficulty.Medium); ChromeSheet.Render(new CareerView(some), 1280, 720); some.Click("LaneKind_Miniboss"); return some; }));
        all.Add(("lanes-gorgon", () =>
        {
            const string who = "rogue.gorgon-hairdresser";
            LaneDeck With(int seed) { var d = LaneDeck.Random(pack, seed); return d with { Monsters = [who, .. d.Monsters.Where(m => m != who).Take(7)] }; }
            var page = On(new LanePage(pack, With(3), With(4), Difficulty.Medium, 3), 3, 20);
            bool Fights() => page.Match.Monsters.Any(m => m.Card.Id == who && page.Match.Fights.Any(f => f.Places.Count(p => page.Match.Monster(p.Id) is not null) > 1 && f.Places.Any(p => p.Id == m.Id)));
            for (int s = 25; s < 300 && !Fights(); s += 2) On(page, 3, s);
            if (page.Match.Fights.FirstOrDefault(f => f.Places.Any(p => page.Match.Monster(p.Id)?.Card.Id == who)) is { } fight) page.ZoomTo(fight);
            for (int i = 0; i < 40; i++) page.Tick(.05);
            return page;
        }));
        all.Add(("lanes-zoom-full", () => Close(Played(pack, 2, 140), wizard: false)));
        all.Add(("lanes-zoom-wizard", () => Close(Played(pack, 2, 200), wizard: true)));
        // With friends: the same moment from both ends, for whoever watches, and while somebody is waited for.
        all.Add(("lanes-friend-near", () => Friends(pack, 0)));
        all.Add(("lanes-friend-far", () => Friends(pack, 1)));
        all.Add(("lanes-friend-watch", () => Friends(pack, null)));
        all.Add(("lanes-friend-away", () => { var page = Friends(pack, 0); page.Hear(new LaneAway(1, "Ben", 12, false)); return page; }));
        all.Add(("lanes-friend-end", () => { var page = Friends(pack, 1); page.Match.GiveUp(0); return page; }));
        all.Add(("lanes-friend-deck", () => new LaneSetup(pack, LaneDeck.Starter(), Difficulty.Medium) { ForLobby = true }));
        foreach (int second in new[] { 30, 75, 140, 200, 262 }) all.Add(($"lanes-{second:000}", () => Played(pack, 2, second)));
        foreach (var place in Places.All) { all.Add(($"lanes-on-{place.Id}", () => Played(pack, 2, 75, place))); all.Add(($"lanes-bare-{place.Id}", () => Played(pack, 2, 0, place))); }
        foreach (var (name, page) in all) if (Regex.IsMatch(name, only)) yield return (name, page());
    }

    /// <summary>The page of a lobby: the host's, before and after the guest is ready, the guest's, and with an empty place. The lobby is open inside this computer only.</summary>
    public static IEnumerable<(string Name, Element Page)> Lobbies(string only)
    {
        if (Regex.IsMatch("lanes-modes", only))
        {
            GameModes.WithLanes = true;
            yield return ("lanes-modes", new ModesPage(null, new ModesPerson("RoosterCat", "storm", "Bruised Battler", true, true), SampleContent.StarterPack, GameModes.Lanes));
        }
        if (!"lanes-lobby-host lanes-lobby-guest lanes-lobby-ready lanes-lobby-empty lanes-lobby-team lanes-lobby-team-guest".Split(' ').Any(n => Regex.IsMatch(n, only))) yield break;
        var pack = SampleContent.StarterPack;
        LocalAddress[] addresses = [new("25.41.7.112", true, "Hamachi")];
        using var host = PageShots.OpenHost(pack, new DuelChoices { Format = ArcanaDuel.Core.DuelFormat.PvPAlternating, SideSize = 1, PlayerSchool = "fire" });
        host.GoTo(LobbyStep.Lanes);
        using var ben = Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", "Ben", "storm", badge: "Notorious Noisemaker")).Result.Lobby!;
        using var cleo = Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", "Cleo", "ice")).Result.Lobby!;
        Until(() => ben.State.People.Count == 3 && ben.State.Step == LobbyStep.Lanes);
        LaneLobbyScreen Of(Lobby lobby, int seed) => new(lobby, LaneDeck.Random(LanePack.Make(pack), seed), () => addresses);
        var (mine, bens) = (Of(host, 3), Of(ben, 8));
        Until(() => host.State.LanePlayers[1]?.LaneSchool is not null && ben.State.LanePlayers[0]?.LaneSchool is not null);
        mine.Refresh();
        yield return ("lanes-lobby-host", mine);
        bens.Refresh();
        yield return ("lanes-lobby-guest", bens);
        ben.SetReady(true);
        Until(() => host.State.WhyNotStartLanes() is null);
        mine.AddNews("Cleo joined.");
        mine.Refresh();
        yield return ("lanes-lobby-ready", mine);
        ben.PickPlace(LobbyState.NoSeat);
        Until(() => host.State.LanePlayers[1] is null);
        mine.Refresh();
        yield return ("lanes-lobby-empty", mine);
        host.SetLaneTeams(true);
        ben.PickPlace(LobbyState.LaneSeat(1));
        Until(() => host.State.LanePlayers[1]?.Name == "Ben" && ben.State.LanePlayers[1] is not null);
        mine.Refresh();
        yield return ("lanes-lobby-team", mine);
        bens.Refresh();
        yield return ("lanes-lobby-team-guest", bens);

        static void Until(Func<bool> done) { for (int i = 0; i < 500 && !done(); i++) System.Threading.Thread.Sleep(10); }
    }

    /// <summary>A match of Ann and Ben after 40 seconds, seen from this side (null: from outside).</summary>
    private static LanePage Friends(ContentPack pack, int? side)
    {
        var start = new LaneStart(1, 6, Places.All[3].Id, [new LaneSeat(0, "Ann", LaneDeck.Random(pack, 6)) { Badge = "Bruised Battler" }, new LaneSeat(1, "Ben", LaneDeck.Random(pack, 106)) { Badge = "Notorious Noisemaker" }], [], 0);
        var follow = new LaneFollow(pack, start);
        LaneComputer[] both = [new(0, Difficulty.Medium, 15), new(1, Difficulty.Medium, 6)];
        for (int tries = 0; follow.Match.Now < 40 * LaneRules.StepsPerSecond && tries < 200_000; tries++)
        {
            if (follow.Match.Step()) foreach (var one in both) one.Think(follow.Match);
            else System.Threading.Thread.Sleep(1);
        }
        return new LanePage(pack, follow, start, side);
    }

    /// <summary>A side spell is picked, or hangs over a duel already.</summary>
    private static LanePage Throwing(LanePage page, bool thrown = false)
    {
        int Can() => Enumerable.Range(LaneRules.Hand, LaneSpells.Hand).FirstOrDefault(h => page.Match.Fights.Any(f => page.Match.WhyNot(0, h, f.Id) is null), -1);
        for (int i = 0; i < 4000 && Can() < 0; i++) { page.Tick(.05); System.Threading.Thread.Sleep(1); }
        if (Can() is >= 0 and var hand) page.Pick(hand);
        if (thrown) page.PlayInto(page.Match.Fights[0].Id);
        return page;
    }

    /// <summary>The fullest duel of the board close up, in the middle of a spell.</summary>
    private static LanePage Close(LanePage page, bool wizard)
    {
        for (int i = 0; i < 4000 && !page.Match.Fights.Any(Good); i++) { page.Tick(.05); System.Threading.Thread.Sleep(1); }
        if (page.Match.Fights.Where(Good).MaxBy(f => f.Places.Count(p => page.Match.Monster(p.Id) is not null)) is { } f)
        {
            page.ZoomTo(f);
            for (int i = 0; i < 16; i++) page.Tick(.05);
        }
        return page;
        bool Good(LaneFight f) => f.Wizard is not null == wizard && f.Now is { Casts.Count: > 1 };
    }

    /// <summary>The mouse rests here from the first picture on.</summary>
    private static void Rests(CareerPage page, double x, double y) => (page.Kit.MouseX, page.Kit.MouseY) = (x, y);

    internal static LanePage Team(ContentPack pack, int seed, int seconds) => On(new LanePage(pack, LaneDeck.RandomTeams(pack, seed), Difficulty.Medium, seed), seed, seconds);

    /// <summary>A match after so many seconds: the computer plays for both.</summary>
    internal static LanePage Played(ContentPack pack, int seed, int seconds, Place? place = null) =>
        On(new LanePage(pack, LaneDeck.Random(pack, seed), LaneDeck.Random(pack, seed + 100), Difficulty.Medium, seed, place), seed, seconds);

    private static LanePage On(LanePage page, int seed, int seconds)
    {
        var me = new LaneComputer(0, Difficulty.Medium, seed + 9);
        for (int guard = 0; page.Match.Now < seconds * LaneRules.StepsPerSecond && page.Match.Result is null && guard < 400_000; guard++)
        {
            int now = page.Match.Now;
            page.Tick(.05);
            if (page.Match.Now == now) System.Threading.Thread.Sleep(1);
            else me.Think(page.Match);
        }
        return page;
    }
}
