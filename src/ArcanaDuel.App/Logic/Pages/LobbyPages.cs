using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>A line of news with, sometimes, a button after it; <see cref="Used"/> once it was clicked.</summary>
internal sealed class LobbyNews(string text, string? words, Func<string>? act, Action again)
{
    public string Text { get; } = text;
    public string? Words { get; private set; } = words;
    public bool Used { get; private set; }
    public void Click() { Words = act!(); Used = true; again(); }
}

/// <summary>Where the others find this computer.</summary>
/// <param name="Copy">Takes an address along; null where the version can not.</param>
/// <param name="CopyWords">What the copy button of an address says now.</param>
internal sealed record LobbyAddress(IReadOnlyList<string> Hamachi, IReadOnlyList<string> Home, Action Again, Action<string>? Copy, Func<string, string> CopyWords);

/// <summary>What is on every page of a lobby: its name, the way out, all cards, the rules, the chat, the news and the address.</summary>
internal sealed record LobbyTop(string Title, bool Host, Action Out, Action Cards, Action Rules, string? ChatWords, Action Chat, Action? ChangeFight, LobbyAddress? Address, IReadOnlyList<LobbyNews> News)
{
    /// <summary>The chat lies over the right side of the page.</summary>
    public bool ChatOpen { get; init; }
}

/// <summary>The lobby of a duel and the lobby of the Roguelike in the new look (docs/new-look-art/source/ui-pages.js, ui-rest.js, ui-more.js). They show a <see cref="Lobby"/> and pass on clicks.</summary>
internal static class LobbyPages
{
    /// <summary>The upper edge of the page. <paramref name="address"/>: the address stands here, as this page has no other place for it.</summary>
    public static void Head(Paper p, LobbyTop top, bool address, double titleRoom = 0)
    {
        double right = 1880;
        void Board(string id, string text, double w, Action click, string tip, string colour = Paper.Red) { right -= w; p.Button(id, text, right, 24, w, 60, click, 27, colour, tip: tip); right -= 10; }
        if (top.ChatWords is { } chat) Board("LobbyChat", chat, 190, top.Chat, "Talk with everybody in the lobby.");
        Board("LobbySandboxOptions", "Sandbox Options", 240, top.Rules, top.Host ? "The time to choose, Fast PvP and the wizard stats of this lobby's duels. You come back to the lobby." : "Look at the rules the host chose. You come back to the lobby.");
        Board("LobbyAllCards", "All cards", 160, top.Cards, "Look at every card. You come back to the lobby.");
        if (!top.Host) Board("Leave", "Leave", 150, top.Out, "Leave this lobby.", Paper.Purple);
        if (top.ChangeFight is { } change) Board("ChangeBossFight", "Change fight", 190, change, "Pick another boss fight, or Standard or Challenge.", Paper.Blue);
        double left = top.Host ? 396 : 262;          // where the title begins, after Back, Menu and the settings
        bool card = address && top.Address is not null;
        if (card) Address(p, top.Address!, right - 440, 10, 436, 98);
        p.Head(top.Title, top.Host ? top.Out : null, room: titleRoom > 0 ? titleRoom : right - left - (card ? 456 : 10));
    }

    /// <summary>The address of the host: a sheet as large as there is room.</summary>
    public static void Address(Paper p, LobbyAddress a, double x, double y, double w, double h)
    {
        bool flat = h < 150, on = a.Hamachi.Count > 0;
        p.Sheet(x, y, w, h, on ? "#fff6c8" : "#ffd0c0", seed: 3, line: 3.6);
        double button = flat ? 116 : 140;
        if (!on)
        {
            p.Text("Hamachi is not on at this computer.", x + 24, y + (flat ? 32 : 40), flat ? 20 : 23, Paper.Bad, room: flat ? w - button - 44 : w - 48, lines: 2);
            p.Button("LookAgain", "Look again", x + w - button - (flat ? 12 : 24), y + (flat ? 12 : 84), button, 46, a.Again, 22);
        }
        else
        {
            p.Text(flat ? "Others join with (Hamachi)" : "Others join with this address:", x + 24, y + (flat ? 25 : 36), flat ? 17 : 21, bold: false);
            double step = Math.Min(flat ? 46 : 62, (h - (flat ? 60 : 84)) / a.Hamachi.Count), top = y + (flat ? 37 : 46);
            for (int i = 0; i < a.Hamachi.Count; i++)
            {
                string one = a.Hamachi[i];
                double z = Math.Min(flat ? 25 : 30, step * .75);
                p.Title(one, x + 24, top + i * step + (flat ? 0 : 6), z, room: w - 50 - (a.Copy is null ? 0 : button));
                if (!flat) p.Line("Hamachi", x + 24, top + i * step + z + 30, 17, 120, bold: false);
                if (a.Copy is { } copy) p.Button($"CopyAddress{i}", a.CopyWords(one), x + w - button - 12, top + i * step - (flat ? 18 : 0), button, Math.Min(50, step + 6), () => copy(one), 23);
            }
        }
        if (a.Home.Count > 0) p.Text($"Home network: {string.Join(" or ", a.Home)}", flat && on ? x + 100 : x + 24, y + h - (flat ? 14 : 40), 20, bold: false, room: flat && on ? w - 118 : w - 40, lines: flat ? 1 : 2);
    }

    /// <summary>The last things that happened, the newest first.</summary>
    public static void News(Paper p, LobbyTop top, double x, double y, double w, double h, bool sheet = true, string colour = Paper.Ink)
    {
        if (top.News.Count == 0) return;
        if (sheet) { p.Sheet(x, y, w, h, Paper.White, line: 3, lift: 5, seed: 4); (x, y, w, h) = (x + 18, y + 8, w - 26, h - 16); }
        p.Scroll(x, y, w, h, on =>
        {
            double at = 20;
            foreach (var n in top.News.Reverse())
            {
                double next = on.Text(n.Text, 0, at, 19, colour, false, room: w - 26 - (n.Words is null ? 0 : 150), lines: 2) + 3;
                if (n.Words is { } words) { on.Button("NewsAction", words, w - 168, at - 19, 144, 38, n.Click, 19, whyNot: n.Used ? words : null); next = Math.Max(next, at + 42); }
                at = next;
            }
            return at - 16;
        }, "news");
    }

    public static IReadOnlyList<LiveDuel> Watchable(Lobby lobby, LobbyState state) => state.Live is { Count: > 0 } live && !lobby.Me.InDuel ? live : [];

    /// <summary>The duels that can be watched now.</summary>
    public static double Watch(Paper p, Lobby lobby, IReadOnlyList<LiveDuel> live, double x, double y, double w, double most)
    {
        if (live.Count == 0) return y;
        double h = Math.Min(most, 74 + live.Count * 66);
        p.Sheet(x, y, w, h, Paper.Lilac, tape: 1, line: 4, seed: 3);
        p.Title("Duels to watch", x + 26, y + 20, 34);
        p.Scroll(x + 14, y + 66, w - 22, h - 72, on =>
        {
            for (int i = 0; i < live.Count; i++)
            {
                var duel = live[i];
                on.Text(duel.Title, 12, i * 66 + 38, 23, room: w - 206, lines: 2);
                if (duel.Over) { on.Text("finished", w - 60, i * 66 + 38, 21, Paper.Quiet, align: 1); on.Spot($"Finished{duel.Id}", w - 180, i * 66 + 4, 130, 56, null); }
                else on.Button($"Watch{duel.Id}", "Watch", w - 178, i * 66 + 4, 130, 56, () => lobby.Watch(duel.Id), 26);
            }
            return live.Count * 66;
        }, "watch");
        return y + h + 14;
    }

    // ---- the lobby of a duel

    /// <summary>What the page of the lobby of a duel shows besides the lobby.</summary>
    internal sealed record DuelLobby(Lobby Lobby, LobbyTop Top, bool ChoosingBoss, DeckFace? Deck, string RulesText, string? Gear, string Go, Action GoClick, string? WhyNotGo, string Hint, Action<string?> School, Action<Seat> Set)
    {
        public HostLobby? Host => Lobby as HostLobby;
        public IReadOnlyList<LobbyPerson> Away { get; } = Lobby.State.People.Where(x => x.Place == LobbyState.NoSeat).ToArray();
        /// <summary>The strip under the ring is taken: many places, or people without one.</summary>
        public bool Full => Lobby.State.SideSize > 4 || Away.Count > 0;
    }

    /// <summary>Where the ring of the lobby lies, behind everything else.</summary>
    public static (double X, double Y, double W, double H) Ring(DuelLobby d) => d.Full ? (400, 104, 1120, 552) : (300, 110, 1320, 740);

    public static void Duel(Paper p, DuelLobby d)
    {
        var (lobby, state, me, boss) = (d.Lobby, d.Lobby.State, d.Lobby.Me, d.Lobby.State.Boss);
        bool turned = me.Place.Team == 1, news = !d.Full && d.Top.News.Count > 0;
        Head(p, d.Top, d.Full);
        double mine = Side("Your side", 36, 0), other = Side(boss is null ? "Other side" : "The bosses", 1534, 1);
        if (!d.Full && d.Top.Address is { } address) Address(p, address, 36, mine + 14, 350, Math.Min(196, 750 - mine - 14));
        var live = Watchable(lobby, state);
        // Under the other side; eight bosses leave no room there, and the chat would lie over it.
        if (news && (other > 640 || d.Top.ChatOpen)) News(p, d.Top, d.Top.ChatOpen ? 906 : 1040, 104, 474, 104);
        else if (news)
        {
            News(p, d.Top, 1534, other + 14, 350, Math.Min(150, 750 - other - 14));
            other += 164;
        }
        if (live.Count > 0)
        {
            if (!d.Full && d.Top.Address is null) Watch(p, lobby, live, 36, mine + 14, 480, 750 - mine - 14);
            else if (!d.Full && boss is null && other < 560) Watch(p, lobby, live, 1404, other + 14, 480, 750 - other - 14);
            else Watch(p, lobby, live, 720, 116, 480, 210);
        }

        double Side(string heading, double x, int team)
        {
            bool bosses = boss is not null && team == 1;
            int n = bosses ? BossFights.Schools.Count : state.SideSize;
            double h = n > 4 ? 54 : 78, step = n > 4 ? (bosses ? 68 : 58) : 86, high = 82 + n * step + 4;
            if (bosses) h = 62;
            p.Sheet(x, 120, 350, high, line: 4, ruled: 44, top: 80);
            p.Title(heading, x + 24, 136, 36, room: 300);
            for (int i = 0; i < n; i++)
            {
                double y = 196 + i * step;
                if (bosses)
                {
                    string school = BossFights.Schools[i], name = lobby.Cards.Characters.FirstOrDefault(c => c.Id == BossFights.IdOf(school, boss!.Value))?.Build.Name ?? Palette.SchoolName(school);
                    PagePieces.Person(p, school, name, $"{Palette.SchoolName(school)} boss, {(i < DuelState.SplitSize ? "odd" : "even")} rounds", x + 18, y, 314, h, Paper.White);
                    continue;
                }
                var place = new Seat(turned ? 1 - team : team, i);
                var person = state.At(place);
                bool set = person is null && d.Host is not null;
                string? picked = person is null ? state.ComputerAt(place)?.School : person.School;
                PagePieces.Person(p, picked, person?.Name ?? (picked is null ? "Computer" : $"{Palette.SchoolName(picked)} computer"),
                    person switch { null => "Click to sit here", { InDuel: true } => "Still in the duel", { IsHost: true } => "Host", { Ready: true } => "Ready", _ => "Not ready yet" },
                    x + 18, y, 314, h, person is null ? PagePieces.Off : person.Id == me.Id ? Paper.Yellow : person is { Ready: true, InDuel: false } ? "#d8f4c0" : Paper.White, person?.Id == me.Id, set ? 84 : 0, badge: person?.Badge);
                p.Spot($"Place{place.Team}{place.Position}", x + 18, y, set ? 224 : 314, h, person is null ? () => lobby.PickPlace(place) : null, person is null ? "Sit here." : null);
                if (set) p.Button($"SetComputer{place.Team}{place.Position}", "Set", x + 244, y + 4, 82, h - 8, () => d.Set(place), 23, Paper.Purple, tip: "Set this computer wizard: its school, its deck and how it plays.");
            }
            return 120 + high;
        }

        if (d.Full)
        {
            bool both = d.Away.Count > 0 && d.Top.News.Count > 0;
            if (d.Away.Count > 0)
            {
                double w = both ? 1330 : 1848;
                int per = Math.Max(4, (d.Away.Count + 1) / 2);
                if (d.Away.Count <= 8) per = 8;
                p.Sheet(36, 676, w, 88, Paper.Lilac, line: 3.6);
                p.Text($"Sitting out ({d.Away.Count})", 60, 728, 24);
                double one = (w - 230) / per;
                for (int i = 0; i < d.Away.Count; i++) p.Line(d.Away[i].Name, 270 + i % per * one, (d.Away.Count <= per ? 728 : 710) + i / per * 34, 22, one - 14, bold: d.Away[i].Id == me.Id);
            }
            News(p, d.Top, both ? 1380 : 700, 676, 504, 88);
        }

        p.Page(36, 780, 1848, 272, ruled: 0);
        p.Text("Your school", 66, 818, 25);
        bool sets = d.Host is not null && boss is null && !d.ChoosingBoss;
        // Left what is yours, right what everybody plays by.
        PagePieces.Tiles(p, PagePieces.Schools, me.School, s => $"Your{PagePieces.NameOf(s)}", d.School, 62, 830, sets ? 100 : 142, sets ? 94 : 112);
        if (d.Deck is { } deck)
        {
            if (sets)
            {
                PagePieces.DeckWords(p, deck, 66, 988, 250);
                PagePieces.Deck(p, "Decks", deck, 330, 940, 524, 76);
            }
            else
            {
                PagePieces.DeckWords(p, deck, 1220, 818, 296);
                PagePieces.Deck(p, "Decks", deck, 1216, 830, 290, 108);
            }
        }
        p.Button(d.Host is null ? "Ready" : "StartDuel", d.Go, 1530, 806, 330, 128, d.GoClick, 42, d.Host is null ? Paper.Green : Paper.Red, d.WhyNotGo);
        p.Text(d.Hint, 1695, 974, 23, align: .5, room: 316, lines: 3);
        if (d.Host is { } host && boss is null && !d.ChoosingBoss)
        {
            void Rules(DuelFormat? format = null, int? size = null, Difficulty? difficulty = null, int? level = null) => host.SetRules(format ?? host.State.Format, size ?? host.State.SideSize, difficulty ?? host.State.Difficulty, level);      // as they are now, not as they were drawn
            const double x = 900, y = 818, under = 928, h = 66;
            PagePieces.Row(p, "Match", [new("PvE", "LobbyPvE", "Each side takes its turns together.", state.Format == DuelFormat.PvE, () => Rules(DuelFormat.PvE)), new("PvP", "LobbyPvP", "Turns alternate between the sides.", state.Format != DuelFormat.PvE, () => Rules(DuelFormat.PvPAlternating))], x, y, 100, 210, h);
            PagePieces.Row(p, "Wizards a side", new[] { 1, 2, 3, 4, DuelChoices.MaxSide }.Select(n => new Choice($"{n}", $"Lobby{n}", $"{n} a side", n == state.SideSize, () => Rules(size: n), 2 * n < state.People.Count ? "Too many people are here." : null)).ToArray(), x + 232, y, 70, 380, h);
            PagePieces.Level(p, "Level", state.Level, n => Rules(level: n), x, under, 66, h);
            PagePieces.Row(p, "Computer wizards", new[]
            {
                new Choice("Easy", "LobbyEasy", "They play simply. Computer wizards fill the places nobody took.", state.Difficulty == Difficulty.Easy, () => Rules(difficulty: Difficulty.Easy)),
                new Choice("Medium", "LobbyMedium", "They think ahead. Computer wizards fill the places nobody took.", state.Difficulty == Difficulty.Medium, () => Rules(difficulty: Difficulty.Medium)),
                new Choice("Hard", "LobbyHard", "They think ahead and read how you play. Computer wizards fill the places nobody took.", state.Difficulty == Difficulty.Hard, () => Rules(difficulty: Difficulty.Hard)),
            }, x + 232, under, 122, 380, h);
        }
        else
        {
            p.Text(d.RulesText + (d.Host is null ? $"{(d.RulesText.EndsWith('.') ? "" : ".")} The host chooses the rules." : ""), 66, 988, 24, room: 1420, lines: 1);
        }
        if (d.Gear is { } gear) p.Line(gear, 66, 1040, 19, 1430, bold: false);
    }

    /// <summary>The chat, over the right side of the page. It lies on a layer of its own that stays when the page is drawn again.</summary>
    public static void Chat(Paper p, object chat)
    {
        p.Page(1396, 98, 488, 670, ruled: 0);
        p.Spot("ChatSheet", 1396, 98, 488, 670, null);          // no click goes through the sheet
        p.Title("Lobby chat", 1424, 118, 40);
        p.Put(chat, 1420, 178, 440 / 1.6, 570 / 1.6, 1.6);
    }

    /// <summary>The sheet over the ring in which the host sets one computer wizard.</summary>
    public static void Computer(Paper p, object panel, Action done)
    {
        p.Sheet(700, 118, 520, 648, tape: 1, line: 5, lift: 14, seed: 2);
        p.Spot("ComputerSheet", 700, 118, 520, 648, null);          // no click goes through the sheet
        p.Put(panel, 730, 144, 460, 530);
        p.Button("ComputerDone", "Done", 860, 688, 200, 62, done, 32, Paper.Green);
    }

    // ---- the lobby of the Roguelike

    internal sealed record RogueLobby(Lobby Lobby, LobbyTop Top, RoguelikeMode Mode, string About, string Limit, string PlayersHead, int Points, int StashGold, RunUpgrades Takes, string Note, Action<RunUpgrades> Take, Action<string?> School, Action<int> Floor,
        string Go, Action GoClick, string? WhyNotGo, string Hint, Action? Resume, string? WhyNotResume);

    public static void Rogue(Paper p, RogueLobby d)
    {
        var (lobby, state, me, host) = (d.Lobby, d.Lobby.State, d.Lobby.Me, d.Lobby as HostLobby);
        Head(p, d.Top, true);
        p.Page(36, 116, 900, 660, top: 120);
        p.Title("How to play", 70, 134, 42);
        string? locked = host is null ? "The host chooses how it is played." : state.RulesLocked ? "The rules are locked now." : null;
        Choice Mode(RoguelikeMode mode, string text, string tip) => new(text, $"Rogue_{mode}", tip, d.Mode == mode, () => host?.SetRoguelike(mode), locked);
        PagePieces.Pick(p, Mode(RoguelikeMode.Competitive, "Competitive", "Everybody plays their own run on the same map and meets at PvP rounds. Most points wins."), 66, 192, 250, 66, 30);
        PagePieces.Pick(p, Mode(RoguelikeMode.Coop, "Co-op", "One party shares one run. You vote the road and fight together."), 326, 192, 250, 66, 30);
        double y = p.Text(d.About, 74, 296, 22, bold: false, room: 826, lines: 5);
        y = p.Text(d.Limit, 74, y + 6, 22, room: 826, lines: 2);
        p.Text(RunBankText.FloorTitle, 74, 494, 25);
        for (int i = 0; i < Arcs.All.Count; i++)
        {
            var arc = Arcs.All[i];
            bool open = state.WhyNotFloor(d.Mode, arc.Number) is null;
            PagePieces.Pick(p, new($"{arc.Number}", $"RogueFloor_{arc.Number}", $"Level {arc.StartLevel} to {arc.EndLevel}.", arc.Number == state.StartFloor, () => d.Floor(arc.Number),
                !open ? $"Floor {arc.Number}, level {arc.StartLevel} to {arc.EndLevel}: closed. {RunBankText.FloorLine(state, d.Mode)}" : host is null ? $"Level {arc.StartLevel} to {arc.EndLevel}. The host chooses the floor." : locked), 66 + i * 104, 506, 94, 70, 40);
        }
        p.Text(RunBankText.FloorLine(state, d.Mode), 74, 606, 21, bold: false, room: 826, lines: 2);
        p.Sheet(66, 652, 840, 104, "#ffe0b8", seed: 2, line: 4, lift: 5);
        p.Text(RunBankText.SavedRunIs + (host is null ? " The host chooses how it is played and the floor." : ""), 90, 696, 22, room: d.Resume is null ? 790 : 430, lines: 2);
        if (d.Resume is { } resume) p.Button("ResumeRun", "Resume the saved run", 548, 664, 336, 80, resume, 29, Paper.Green, d.WhyNotResume);

        p.Sheet(964, 116, 920, 660, "#e4ecfa", line: 4, lift: 12, seed: 3);
        p.Title(d.PlayersHead, 998, 134, 42, room: 850);
        var roster = state.RunRoster(d.Mode);
        var sitting = state.People.Where(x => roster.All(r => r.Id != x.Id)).ToArray();
        int rows = (roster.Count + 1) / 2;
        double h = rows > 2 ? 54 : 74;
        for (int i = 0; i < roster.Count; i++)
        {
            var one = roster[i];
            PagePieces.Person(p, one.School, $"{i + 1}. {one.Name}", (one.IsHost ? "Host, " : "") + (one.School is null ? "random school" : $"{Palette.SchoolName(one.School)} wizard"), 990 + i % 2 * 442, 192 + i / 2 * (h + 6), 430, h, one.Id == me.Id ? Paper.Yellow : Paper.White, one.Id == me.Id, badge: one.Badge);
            p.Spot($"RogueWizard{i + 1}", 990 + i % 2 * 442, 192 + i / 2 * (h + 6), 430, h, null);
        }
        double under = 192 + rows * (h + 6);
        if (sitting.Length > 0) p.Text($"Sitting this run out ({sitting.Length}): {string.Join(", ", sitting.Select(x => x.Name))}. No place, or more than the mode takes.", 998, under + 18, 19, Paper.Quiet, false, room: 860, lines: 2);
        if (roster.Any(x => x.Id == me.Id)) Buys(p, d, state.StartFloor);
        else p.Text(RunBankText.SitsOut, 998, 530, 26, room: 850, lines: 2);

        p.Page(36, 794, 1848, 258, ruled: 0);
        p.Text("Your school", 62, 830, 24);
        PagePieces.Tiles(p, PagePieces.Schools, me.School, s => $"Your{PagePieces.NameOf(s)}", d.School, 58, 842, 122, 118);
        News(p, d.Top, 62, 968, 960, 74, sheet: false);
        p.Button(host is null ? "RogueReady" : "StartRun", d.Go, 1080, 822, 760, 126, d.GoClick, 56, whyNot: d.WhyNotGo);
        p.Text(d.Hint, 1460, 986, 24, align: .5, room: 770, lines: 2);
    }

    /// <summary>What the player buys for the run.</summary>
    private static void Buys(Paper p, RogueLobby d, int floor)
    {
        const double y = 504, h = 256;
        p.Title("For this run", 998, 452, 36);
        p.Line(RunBankText.YouHave(d.Points), 1290, 486, 24, 560);
        p.Spot("RunPoints", 1284, 456, 300, 40, null, RunBankText.HowEarned);
        void Thing(int i, string name, string does, bool on, string id, RunUpgrades to)
        {
            double x = 990 + i * 294;
            p.Sheet(x, y, 280, h, on ? "#d8f4c0" : "#ffeeb8", line: on ? 5 : 3.6, lift: 5, seed: i);
            p.Title(name, x + 140, y + 16, 31, .5, 250);
            p.Text(does, x + 140, y + 74, 18, bold: false, align: .5, room: 254, lines: 3);
            if (i == 0) p.Art("gearpart.robe.1", Palette.SchoolColour("storm"), x + 140, y + 188, 74, 58); else p.Sign("card", x + 140, y + 160, 24);
            p.Button(id, on ? "Taken" : "Take it", x + 40, y + 194, 200, 52, () => d.Take(to), 26, on ? Paper.Chosen : Paper.Purple, chosen: on);
        }
        Thing(0, RunBankText.GearName, RunBankText.GearDoes(floor), d.Takes.Gear, "RunUpgradeGear", d.Takes with { Gear = !d.Takes.Gear });
        Thing(1, RunBankText.CardsName, RunBankText.CardsDo, d.Takes.Cards, "RunUpgradeCards", d.Takes with { Cards = !d.Takes.Cards });
        int most = RunBank.MaxGold(d.StashGold, floor), gold = d.Takes.Gold;
        p.Sheet(1578, y, 280, h, gold > 0 ? "#d8f4c0" : "#ffeeb8", line: gold > 0 ? 5 : 3.6, lift: 5, seed: 2);
        p.Title($"{gold} gold", 1718, y + 16, 31, .5, 250);
        p.Spot("RunGoldTaken", 1590, y + 10, 256, 44, null, $"Take {gold} gold");
        p.Text(RunBankText.GoldLine(d.StashGold, floor), 1718, y + 74, 18, bold: false, align: .5, room: 254, lines: 4);
        string? least = gold > 0 ? null : "You take no gold.", all = gold < most ? null : "You can not take more.";
        void To(int i, string text, string id, int to, string? why) => p.Button(id, text, 1590 + i * 87, y + 194, 82, 52, () => d.Take(d.Takes with { Gold = Math.Clamp(to, 0, most) }), 23, Paper.Purple, why);
        To(0, "- 25", "RunGoldLess", gold - 25, least);
        To(1, "+ 25", "RunGoldMore", gold + 25, all);
        To(2, "Most", "RunGoldMost", int.MaxValue, all);
        p.Line(d.Note, 1300, 445, 19, 560, Paper.Bad);
    }
}
