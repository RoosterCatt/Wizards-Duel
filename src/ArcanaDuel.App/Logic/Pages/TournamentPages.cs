using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>A tournament, its draft and the boss fights in the new look (docs/new-look-art/source/ui-pages.js, ui-rest.js, ui-more.js). They only show and pass on clicks.</summary>
internal static class TournamentPages
{
    private const string OnDark = "#fff0c8";

    /// <summary>What the page of a tournament shows besides the lobby.</summary>
    /// <param name="My">The entrant of the person at this computer.</param>
    /// <param name="Pack">A pack as a real part of the version: its kind, its name for the tests, how large, what a click does. With the preview of its cards as its tip.</param>
    internal sealed record View(Lobby Lobby, LobbyState State, LobbyTop Top, int? My, string? Go, Action GoClick, string? WhyNotGo, string Hint, Action? End, string? WhyNotEnd)
    {
        public HostLobby? Host => Lobby as HostLobby;
        public Func<PackKind, string, double, Action?, object> Pack { get; init; } = null!;
        public IReadOnlyList<string?> Schools { get; init; } = [];
        public Action<int, string?> School { get; init; } = null!;
        public Func<int, DeckFace?> Deck { get; init; } = null!;
        public Action<DuelFormat?, int?, Difficulty?, int?> Duel { get; init; } = null!;
        public Func<DraftRules> NewDraft { get; init; } = null!;
        public int Players { get; init; }
        public int Teams { get; init; }
        public IReadOnlyList<PackKind> Picks { get; init; } = [];
        public Action<PackKind> TakePack { get; init; } = null!;
        public Action<int> PutBack { get; init; } = null!;
        public Deck? DraftDeck { get; init; }
        public Action OpenPacks { get; init; } = null!;
        /// <summary>How far a part of the page is scrolled, and where that is kept.</summary>
        public Dictionary<string, double> Scrolled { get; init; } = new();
        public double At(string part) => Scrolled.GetValueOrDefault(part);
        public Action<double> Keep(string part) => to => Scrolled[part] = to;
    }

    // ---- before it starts

    public static void Before(Paper p, View v, TournamentRules rules)
    {
        LobbyPages.Head(p, v.Top, true);
        bool edits = v.Host is not null && !v.State.RulesLocked, draft = rules.Draft is not null;
        double left = draft ? 876 : 616, x = draft ? 904 : 640, w = draft ? 980 : 1244;
        p.Page(36, 120, left - 36, 928, ruled: draft ? 0 : 48, top: 110);
        p.Title(edits && draft ? "Rules of a draft" : "Rules", 70, 138, 42);
        double under = edits ? Rules(p, v, rules, draft) : RulesToRead(p, v, rules, left);
        if (v.Lobby.GearWords is { } gear) p.Text(gear, 72, Math.Min(under + 24, 1000), 19, bold: false, room: left - 90, lines: 2);

        double y = 120, foot = 880;
        if (draft) Draft(p, v, rules.Draft!, x, w);
        else if (rules.TeamSize > 1)
        {
            double mine = rules.RandomWizards ? 170 : rules.Lives == 1 ? 262 : 386;
            Teams(p, v, rules, x, y, w, foot - y - mine - 14);
            Mine(p, v, rules, x, foot - mine, w, mine);
        }
        else
        {
            double mine = rules.RandomWizards ? 190 : rules.Lives == 1 ? 320 : 386;
            Mine(p, v, rules, x, y, w, mine);
            Players(p, v, x, y + mine + 18, w, foot - y - mine - 18);
        }
        if (draft)
        {
            Button(p, v, 944, 958, 420, 74, 32);
            p.Text(v.Hint, 1384, 990, 20, bold: false, room: 230, lines: 3);
            LobbyPages.News(p, v.Top, 1626, 962, 240, 74, sheet: false);
        }
        else
        {
            Button(p, v, 640, 900, 700, 118, 50);
            p.Text(v.Hint, 1370, 934, 24, OnDark, false, room: 500, lines: 2);
            LobbyPages.News(p, v.Top, 1370, 970, 510, 78, sheet: false, colour: OnDark);
        }
    }

    private static void Button(Paper p, View v, double x, double y, double w, double h, double letters)
    {
        if (v.Go is { } go) p.Button("TournamentGo", go, x, y, w, h, v.GoClick, letters, v.Host is null ? Paper.Green : Paper.Red, v.WhyNotGo);
    }

    private static double RulesToRead(Paper p, View v, TournamentRules rules, double right)
    {
        var state = v.State;
        var lines = new (string Sign, string Text)[]
        {
            ("damage", rules.TeamSize > 1 ? $"{v.Teams} teams of {rules.TeamSize}, {rules.TeamSize} against {rules.TeamSize}" : $"{v.Players} players, one against one"),
            ("heal", rules.Lives == 1 ? "1 life: one loss and you are out" : "3 lives: three wizards each"),
            ("card", rules.Draft is { } d ? $"A draft: {d.Packs} packs, {d.Minutes} minutes to build" : rules.RandomWizards ? "A random wizard for every duel" : "Everybody picks their wizards"),
            ("shield", $"{(state.Format == DuelFormat.PvE ? "PvE" : "PvP")}, level {state.Level}"),
            ("powerpip", $"{state.Difficulty} computer wizards"),
        };
        for (int i = 0; i < lines.Length; i++)
        {
            p.Sign(lines[i].Sign, 92, 246 + i * 72, 20);
            p.Line(lines[i].Text, 126, 255 + i * 72, 26, right - 146);
        }
        p.Text(v.Host is not null ? "The rules are locked until the tournament is over." : "The host chooses the rules.", 76, 634, 23, bold: false, room: right - 96, lines: 2);
        p.Art("rogue.pvp", "#3a6aa8", (36 + right) / 2, 950, 300, 230);
        return 976;
    }

    private static double Rules(Paper p, View v, TournamentRules rules, bool draft)
    {
        var (state, host, here) = (v.State, v.Host!, v.State.People.Count);
        double step = draft ? 88 : 98, h = draft ? 48 : 56, y = draft ? 218 : 236, room = draft ? 390 : 510;
        int at = 0;
        // Without a draft one row under the other; with one the page has more rules, two beside each other.
        (double X, double Y) Next() { int i = at++; return draft ? (70 + i % 2 * 404, y + i / 2 * step) : (70, y + i * step); }
        void Row(string caption, double w, params Choice[] all) { var (x, top) = Next(); PagePieces.Row(p, caption, all, x, top, w, room, h, letters: draft ? 22 : 25); }
        void Set(TournamentRules to) => host.SetTournament(to);

        Row("People in a team", 118, new[] { (1, "Alone", "Everybody fights on their own."), (2, "2", "Teams of two: two against two."), (3, "3", "Teams of three: three against three."), (4, "4", "Teams of four: four against four.") }
            .Select(n => new Choice(n.Item2, $"TeamSize{n.Item1}", n.Item3, rules.TeamSize == n.Item1, () => Set(rules with { TeamSize = n.Item1 }))).ToArray());
        if (rules.TeamSize > 1)
        {
            int most = Tournament.MaxEntrants / rules.TeamSize;
            Row("Teams", 78, new[] { 2, 3, 4, 6, 8, 12, 16 }.Where(n => n < most).Append(most).Where(n => n * rules.TeamSize >= here)
                .Select(n => new Choice($"{n}", $"Teams{n}", "Computers take the places nobody has.", n == v.Teams, () => host.SetTournamentSize(n))).ToArray());
        }
        else
            Row("Players", 78, new[] { 2, 4, 6, 8, 2 * DuelChoices.MaxSide, Tournament.MaxEntrants }.Where(n => n >= here)
                .Select(n => new Choice($"{n}", $"Players{n}", "Computers take the places nobody has.", n == v.Players, () =>
                {
                    if (n <= 2 * DuelChoices.MaxSide) v.Duel(null, n, null, null);       // up to 16 the duel's side size follows, as it always did
                    host.SetTournamentSize(n);
                })).ToArray());
        Row("Lives", 150, new("1 life", "Lives1", "One loss and you are out.", rules.Lives == 1, () => Set(rules with { Lives = 1 })), new("3 lives", "Lives3", "Everybody brings three wizards. One that loses is out.", rules.Lives == 3, () => Set(rules with { Lives = 3 })));
        Row("Wizards", 150, new("You pick", "WizardsPicked", "Everybody picks their schools and decks.", rules.Draft is null && !rules.RandomWizards, () => Set(rules with { RandomWizards = false, Draft = null })),
            new("Random", "WizardsRandom", "A new random wizard with a random deck for every duel.", rules.Draft is null && rules.RandomWizards, () => Set(rules with { RandomWizards = true, Draft = null })),
            new("Draft", "WizardsDraft", "Everybody opens packs of cards and builds one deck out of them.", draft, () => Set(rules with { RandomWizards = false, Draft = rules.Draft ?? v.NewDraft() })));
        Row("Match", 150, new("PvE", "TournamentPvE", "Each side takes its turns together.", state.Format == DuelFormat.PvE, () => v.Duel(DuelFormat.PvE, null, null, null)),
            new("PvP", "TournamentPvP", "Turns alternate between the sides.", state.Format == DuelFormat.PvPAlternating, () => v.Duel(DuelFormat.PvPAlternating, null, null, null)));
        var (lx, ly) = Next();
        PagePieces.Level(p, "Level", state.Level, n => v.Duel(null, null, null, n), lx, ly, 90, h);
        Row("Computer wizards", 150, new("Easy", "TournamentEasy", "They play simply.", state.Difficulty == Difficulty.Easy, () => v.Duel(null, null, Difficulty.Easy, null)),
            new("Medium", "TournamentMedium", "They think ahead.", state.Difficulty == Difficulty.Medium, () => v.Duel(null, null, Difficulty.Medium, null)),
            new("Hard", "TournamentHard", "They think ahead and read how you play.", state.Difficulty == Difficulty.Hard, () => v.Duel(null, null, Difficulty.Hard, null)));
        if (rules.Draft is not { } d) return y + at * step - 24;

        void Pack(DraftRules to) => Set(rules with { Draft = to });
        var (nx, ny) = Next();
        PagePieces.Number(p, "Packs each", d.Packs, d.Packs > Play.Draft.MinPacks ? () => Pack(d with { Packs = d.Packs - 1 }) : null, d.Packs < Play.Draft.MaxPacks ? () => Pack(d with { Packs = d.Packs + 1 }) : null, "Fewer", "More",
            $"How many packs of {Play.Draft.CardsInPack} cards everybody gets.", nx, ny, 90, h, "Packs");
        Row("Who picks the packs", 190, new("Given in turn", "PacksInTurn", "Everybody gets the kinds below in turn.", !d.PlayersPick, () => Pack(d with { PlayersPick = false })),
            new("Each player", "PacksPicked", "Everybody picks their own packs out of the kinds below. Computers get them in turn.", d.PlayersPick, () => Pack(d with { PlayersPick = true })));
        Row("Minutes to build", 100, Play.Draft.MinuteChoices.Select(n => new Choice($"{n}", $"Minutes{n}", null, n == d.Minutes, () => Pack(d with { Minutes = n }))).ToArray());

        double top = y + 5 * step + 12;
        p.Text(d.PlayersPick ? "Kinds of packs to pick from" : "Kinds of packs, given in turn", 74, top, 23);
        int schoolLevel = d.Kinds.FirstOrDefault(k => k.Theme == PackTheme.School)?.Level ?? state.Level;
        var kinds = Enum.GetValues<PackTheme>().Where(t => t != PackTheme.School).Select(t => new PackKind(t)).Concat(Palette.SchoolOrder.Select(s => new PackKind(PackTheme.School, s, schoolLevel))).ToArray();
        for (int i = 0; i < kinds.Length; i++)
        {
            var kind = kinds[i];
            bool on = d.Kinds.Contains(kind);
            PagePieces.Pick(p, new(kind.Theme == PackTheme.School ? Palette.SchoolName(kind.School) : kind.Name.Replace(" pack", "", StringComparison.Ordinal), $"Pack{kind.Theme}{kind.School}", Tip(kind), on, () =>
            {
                var next = on ? d.Kinds.Where(k => k != kind).ToArray() : d.Kinds.Append(kind).ToArray();
                if (next.Length > 0) Pack(d with { Kinds = next });
            }), 70 + i % 5 * 158, top + 12 + i / 5 * 58, 150, 52, 21);
        }
        double low = top + 12 + (kinds.Length + 4) / 5 * 58 + 24;
        PagePieces.Level(p, "Level of the school packs", schoolLevel, n => Pack(d with { Kinds = d.Kinds.Select(k => k.Theme == PackTheme.School ? k with { Level = WizardLevels.Fit(n) } : k).ToArray() }), 70, low, 90, h, "PackLevel");
        p.Text("Computers get their packs in turn.", 380, low + 42, 21, bold: false);
        return low + 66;
    }

    private static string Tip(PackKind kind) => kind.Theme switch
    {
        PackTheme.Shadow => "Shadow pack. Shadow cards are level 100 and up: below that it holds other cards.",
        PackTheme.AllCards => "All cards pack. Any card of the game, up to the level of the duels.",
        PackTheme.Basic => $"Basic pack. Plain cards of level 1 to {Play.Draft.BasicLevel}: no versions, fusions, minions, shadow or school pips.",
        PackTheme.Support => "Support pack. Mostly blades, traps, weaknesses and shields, some enchants, a few other cards.",
        PackTheme.Universal => "Universal pack. Every universal card (astral, shadow and the schoolless charms), up to the level of the duels.",
        PackTheme.School => $"{Palette.SchoolName(kind.School)} pack. Mostly {Palette.SchoolName(kind.School)} cards, some of the other six schools, now and then another card.",
        _ => kind.Name,
    };

    /// <summary>The wizards the player enters with.</summary>
    private static void Mine(Paper p, View v, TournamentRules rules, double x, double y, double w, double h)
    {
        if (rules.RandomWizards)
        {
            p.Sheet(x, y, w, h, Paper.Lilac, tape: 1, line: 4, lift: 10, seed: 3);
            p.Title("Random wizards", x + 36, y + 20, 40);
            p.Text("Nobody picks. Everybody gets a new random school with a random deck for every duel, so you have to be able to play anything.", x + 40, y + 102, 24, bold: false, room: w - 260, lines: 3);
            p.Title("?", x + w - 114, y + h / 2 - 55, 110, .5);
            return;
        }
        p.Sheet(x, y, w, h, PagePieces.Gold, tape: 1, line: 4, lift: 10, seed: 2);
        bool one = rules.Lives == 1;
        p.Title(one ? "Your wizard" : "Your three wizards", x + 32, y + 18, 40);
        p.Text(one ? "You play this one in every duel. One loss and you are out." : "They fight in this order. One that loses a duel is out, and the next one takes over. You are out when all three are.", x + (one ? 330 : 510), y + (one ? 48 : 40), one ? 23 : 21, bold: false, room: w - (one ? 350 : 530), lines: 2);
        double row = one ? h : 100;
        for (int i = 0; i < rules.Lives; i++)
        {
            int n = i;
            string? school = v.Schools[i];
            string Id(string? s) => $"Wizard{n + 1}{PagePieces.NameOf(s)}";
            if (one)
            {
                double low = h > 300 ? 1 : 0, tall = low > 0 ? 122 : 100;
                PagePieces.Tiles(p, PagePieces.Schools, school, Id, s => v.School(n, s), x + 28, y + 84, 116, tall);
                if (v.Deck(i) is { } deck)
                {
                    double at = y + 84 + tall + (low > 0 ? 24 : 12);
                    PagePieces.DeckWords(p, deck, x + 32, at + 38, 230);
                    PagePieces.Deck(p, "Wizard1Deck", deck, x + 270, at, 360, low > 0 ? 70 : 58);
                }
                if (school is null) p.Title("?", x + w - 130, y + h / 2 - 60, 130, .5); else p.Wizard(school, x + w - 130, y + h - 16, h - 92, "cast");
                continue;
            }
            double top = y + 82 + i * row;
            p.Sheet(x + 14, top, w - 28, row - 8, Paper.White, lift: 4, seed: i);
            p.Title($"{i + 1}", x + 46, top + 22, 50, .5);
            if (school is null) p.Title("?", x + 112, top + 20, 54, .5); else p.Wizard(school, x + 112, top + row - 14, 80);
            double step = v.Deck(i) is null ? 128 : w > 1100 ? 100 : 84;
            PagePieces.Tiles(p, PagePieces.Schools, school, Id, s => v.School(n, s), x + 160, top + 6, step, row - 20);
            if (v.Deck(i) is not { } mine) continue;
            double from = x + 168 + 8 * step, room = x + w - 28 - from;
            PagePieces.Deck(p, $"Wizard{i + 1}Deck", mine, from, top + (mine.Problem is null ? 14 : 28), room, mine.Problem is null ? 66 : 58, 26);
            if (mine.Problem is not null) PagePieces.DeckWords(p, mine, from + 4, top + 23, room, 17);
        }
    }

    private static void Dot(Paper p, LobbyPerson? person, LobbyState state, double x, double y)
    {
        bool waits = person is { IsHost: false, Ready: false } && state.IsPlace(person.Place);
        p.Draw(on => PaperLook.Disc(on, x, y, 8, person is null ? "#a89cb8" : waits ? "#d8432a" : "#3f9e49"));
    }

    /// <summary>A person or a computer, and whether they are ready; who has no place is not asked.</summary>
    private static void Name(Paper p, View v, LobbyPerson? person, double x, double y, double room, double size = 23, bool words = true)
    {
        bool waits = person is { IsHost: false, Ready: false } && v.State.IsPlace(person.Place), ready = person is { IsHost: false, Ready: true } && v.State.IsPlace(person.Place);
        Dot(p, person, v.State, x + 8, y - 8);
        string name = person?.Name ?? "Computer";
        PagePieces.Named(p, !words || person is null ? name : person.IsHost ? $"{name}, host" : waits ? $"{name}, not ready yet" : ready ? $"{name}, ready" : name, person?.Badge, x + 28, y, size, room - 36, bold: person is not null);
        if (person is not null) p.Spot($"Person{person.Id}", x, y - 24, room - 6, 30, null, $"{name}{(person.IsHost ? ", host" : waits ? ", not ready yet" : ready ? ", ready" : "")}{(person.Id == v.Lobby.MyId ? " (you)" : "")}");
    }

    private static void Players(Paper p, View v, double x, double y, double w, double h)
    {
        int count = v.Players, rows = Math.Max(1, (count + 3) / 4);
        p.Sheet(x, y, w, h, Paper.White, line: 4, lift: 8, seed: 5);
        p.Title($"{count} players", x + 32, y + 16, 38);
        p.Text("Computers fill the free places.", x + w - 30, y + 46, 21, Paper.Quiet, false, 1);
        double step = Math.Min(52, (h - 92) / rows), one = (w - 60) / 4;
        for (int i = 0; i < count; i++) Name(p, v, i < v.State.People.Count ? v.State.People[i] : null, x + 34 + i / rows * one, y + 100 + i % rows * step, one, Math.Min(24, step * .78), count <= 16);
    }

    private static void Teams(Paper p, View v, TournamentRules rules, double x, double y, double w, double h)
    {
        int size = rules.TeamSize, count = v.Teams;
        var people = v.State.People;
        p.Page(x, y, w, h);
        p.Title($"{count} teams of {size}", x + 34, y + 20, 40, room: 420);
        double says = x + 480;
        if (v.Host is { } host)
        {
            p.Button("ShuffleTeams", "Shuffle teams", x + 470, y + 14, 230, 58, () => host.ShuffleTeams(), 27, Paper.Blue, v.State.RulesLocked ? "The teams are fixed once the draft opens." : null);
            says = x + 720;
        }
        p.Text("Pick a team to join. Computers take the places nobody has.", says, y + 40, 22, bold: false, room: x + w - says - 30, lines: 2);
        var loose = people.Where(a => a.Team is not { } t || t < 0 || t >= count).ToArray();
        p.Scroll(x + 20, y + 82, w - 32, h - 94, on =>
        {
            double one = (w - 54) / 4 - 10, high = Math.Max(132, 62 + size * 36);
            for (int i = 0; i < count; i++)
            {
                int index = i;
                double left = 4 + i % 4 * (one + 10), top = 14 + i / 4 * (high + 18);
                var members = people.Where(a => a.Team == index).ToArray();
                bool mine = v.Lobby.Me.Team == index;
                on.Sheet(left, top, one, high, mine ? Paper.Yellow : Paper.White, tape: 1, line: mine ? 6 : 3.6, lift: 5, seed: i);
                on.Title($"Team {i + 1}", left + 20, top + 18, 31, room: 130);
                on.Spot($"Team{i + 1}", left, top, one, high, null, $"Team {i + 1}: {string.Join(", ", members.Select(m => m.Name))}");
                on.Button($"Team{i + 1}Pick", mine ? "Leave" : members.Length >= size ? "Full" : "Join", left + one - 114, top + 10, 102, 48, () => v.Lobby.PickTeam(mine ? null : index), 24, mine ? Paper.Purple : Paper.Green, !mine && members.Length >= size ? "This team is full." : null);
                for (int k = 0; k < size; k++) Name(on, v, k < members.Length ? members[k] : null, left + 18, top + 86 + k * 36, one - 26, words: false);
            }
            double end = 14 + (count + 3) / 4 * (high + 18);
            if (loose.Length == 0) return end;
            on.Text("No team yet: put on a team with room when it starts", 10, end + 18, 22);
            for (int i = 0; i < loose.Length; i++) Name(on, v, loose[i], 10 + i % 4 * (one + 10), end + 52 + i / 4 * 34, one);
            return end + 60 + (loose.Length + 3) / 4 * 34;
        }, v.At("teams"), v.Keep("teams"));
    }

    // ---- a draft before the packs are opened

    private static void Draft(Paper p, View v, DraftRules d, double x, double w)
    {
        var (state, me) = (v.State, v.Lobby.Me);
        bool opened = state.DraftStartUtc is not null, picking = d.PlayersPick && !opened, teams = v.State.Tournament!.TeamSize > 1;
        double h = teams ? 540 : 630;
        p.Sheet(x, 120, w, h, "#fff0b8", tape: 2, line: 4, lift: 12, seed: 2);
        p.Title("Your draft", x + 40, 138, 44);
        p.Text($"Everybody opens {d.Packs} packs of {Play.Draft.CardsInPack} cards and keeps them all{(d.PlayersPick ? ", and picks which ones. " : ". ")}You have {d.Minutes} minutes from opening them to build one deck, the deck of all your duels here. "
            + "Without one, a deck is built for you out of your packs. Rest the mouse on a pack to see cards it can hold.", x + 40, 220, 20, bold: false, room: w - 80, lines: 3);
        double foot = 120 + h - 116, top = 306;
        void Packs(string words, IReadOnlyList<PackKind> kinds, int places, Func<int, string> id, Func<int, Action?> click, double at, double high)
        {
            p.Line(words, x + 40, at + 18, 21, w - 80);
            double y = at + 28, room = high - 32;
            int rows = places > 8 && room > 220 ? 2 : 1, per = (places + rows - 1) / rows;
            double one = Math.Min(room / rows - 6, ((w - 80) / per - 8) * 132 / 92), wide = one * 92 / 132;
            for (int i = 0; i < places; i++)
            {
                double left = x + 40 + i % per * (wide + 8), y0 = y + i / per * (one + 6);
                if (i < kinds.Count) p.Put(v.Pack(kinds[i], id(i), one / 132, click(i)), left, y0);
                else { p.Sheet(left, y0, wide, one, "#fffaf080", line: 2.4, lift: 0); p.Title($"{i + 1}", left + wide / 2, y0 + one / 2 - 16, 32, .5); }
            }
        }
        var kinds = picking ? v.Picks : d.KindsFor(v.Picks.Count == d.Packs ? v.Picks : null);
        double space = foot - top - 6;
        Packs(picking ? $"Your packs: {v.Picks.Count} of {d.Packs} picked. Click one to put it back." : "Your packs", kinds, d.Packs, i => $"MyPack{i}", i => picking ? () => v.PutBack(i) : null, top, picking ? space / 2 : space);
        if (picking) Packs($"Click a pack of {Play.Draft.CardsInPack} cards to take it:", d.Kinds, d.Kinds.Count, i => $"TakePack{d.Kinds[i].Theme}{d.Kinds[i].School}", i => () => v.TakePack(d.Kinds[i]), top + space / 2, space / 2);

        if (opened)
        {
            p.Button("OpenPacks", v.DraftDeck is null ? "Open your packs" : "Look at your packs and deck", x + 40, foot + 6, 520, 96, v.OpenPacks, v.DraftDeck is null ? 42 : 31, v.DraftDeck is null ? Paper.Red : Paper.Purple);
            if (v.DraftDeck is { } deck) p.Text($"Your deck: {Palette.SchoolName(deck.School)}, {DeckRules.Count(deck, false)} cards.", x + 584, foot + 60, 23, room: w - 610, lines: 2);
        }
        else
        {
            bool all = !d.PlayersPick || v.Picks.Count == d.Packs;
            int more = d.Packs - v.Picks.Count;
            p.Button("DraftReady", me.DraftReady ? "I am not ready" : "Ready to open the packs", x + 40, foot + 6, 520, 96, () => v.Lobby.SetDraftReady(!v.Lobby.Me.DraftReady), 38, me.DraftReady ? Paper.Purple : Paper.Green, all ? null : $"Pick {more} more pack{(more == 1 ? "" : "s")} first.");
            p.Text(me.DraftReady ? $"Waiting for everybody: {state.People.Count(a => a.DraftReady)} of {state.People.Count} ready. The packs open for all of you together." : "When everybody is ready, all your packs open at once and the timer starts.",
                x + 584, foot + 34, 21, bold: false, room: w - 610, lines: 3);
        }
        double low = 120 + h + 16;
        if (teams) { Teams(p, v, v.State.Tournament!, x, low, w, 948 - low); p.Sheet(x, 950, w, 98, line: 4, lift: 10, seed: 3); return; }
        p.Sheet(x, low, w, 1048 - low, line: 4, lift: 10, seed: 3);
        p.Title($"{v.Players} players", x + 36, low + 12, 30);
        p.Scroll(x + 30, low + 50, w - 44, 950 - low - 50, on =>
        {
            for (int i = 0; i < v.Players; i++) Name(on, v, i < state.People.Count ? state.People[i] : null, 6 + i % 4 * 228, 26 + i / 4 * 36, 226, 21);
            return (v.Players + 3) / 4 * 36 + 4;
        }, v.At("players"), v.Keep("players"));
    }

    // ---- while it goes on, and who won

    public static void Standings(Paper p, View v, TournamentState t)
    {
        LobbyPages.Head(p, v.Top, true);
        bool team = t.Rules.TeamSize > 1, over = t.Champion is not null;
        var all = t.Entrants.OrderBy(e => e.Place ?? 0).ThenByDescending(e => e.LivesLeft).ThenByDescending(e => e.Won).ThenByDescending(e => e.Id).ToArray();
        string heading = team ? t.Round == 0 ? "The teams" : "How the teams stand" : t.Round == 0 ? "The players" : over ? "How they stood" : "How they stand";
        string champion = t.Champion is not { } c ? "" : c.Id == v.My ? team ? "Your team wins the tournament!" : "You win the tournament!" : $"{c.Name} wins the tournament!";
        if (over && !team) { Winner(p, v, t, all, heading, champion); return; }

        double y = 120;
        if (over)
        {
            p.Confetti(960, 130, 1300, 120, 60);
            p.Sheet(560, 114, 800, 104, "#ffcf3f", tape: 2, line: 5, lift: 10);
            p.Title(champion, 960, 142, 48, .5, 740);
            y = 238;
        }
        p.Page(36, y, 720, 1048 - y);
        p.Title(heading, 70, y + 20, 40, room: 640);
        if (team) p.Text("The last team standing wins.", 74, y + 88, 21, bold: false);
        double from = y + (team ? 102 : 82), step = team ? 142 : 94;
        p.Scroll(56, from, 692, 1040 - from, on =>
        {
            for (int i = 0; i < all.Length; i++) { if (team) TeamRow(on, v, all[i], i, 6, 4 + i * step, 656, step - 12); else Entrant(on, v, all[i], i, 6, 4 + i * step, 656, step - 10); }
            return all.Length * step + 6;
        }, v.At("list"), v.Keep("list"));

        p.Page(780, y, 1104, 880 - y);
        p.Scroll(796, y + 8, 1080, 864 - y, on =>
        {
            double at = LobbyPages.Watch(on, v.Lobby, LobbyPages.Watchable(v.Lobby, v.State), 4, 8, 1040, 74 + 66 * 4);
            return Rounds(on, v, t, 4, at, 1044, !over);
        }, v.At("rounds"), v.Keep("rounds"));
        Foot(p, v, 780, 1104);
    }

    private static void Foot(Paper p, View v, double x, double w)
    {
        double words = x;
        if (v.Go is not null) { Button(p, v, x, 900, 460, 118, 44); words = x + 476; }
        if (v.End is { } end) { p.Button("EndTournament", "End the tournament", words, 900, 280, 118, end, 27, Paper.Purple, v.WhyNotEnd); words += 296; }
        double room = x + w - words;
        p.Text(v.Hint, words, 926, 22, OnDark, false, room: room, lines: 2);
        LobbyPages.News(p, v.Top, words, 972, room, 76, sheet: false, colour: OnDark);
    }

    private static double Rounds(Paper p, View v, TournamentState t, double x, double y, double w, bool large)
    {
        if (t.Round == 0)
        {
            p.Title("Ready for round 1", x + 6, y + 14, 40);
            return p.Text(t.Rules.RandomWizards ? "Who fights whom, and with which wizard, is drawn when a round starts." : "Who fights whom is drawn when a round starts.", x + 8, y + 104, 26, bold: false, room: w - 30);
        }
        double one = (w - 14) / 2;
        for (int round = t.Round; round >= 1; round--)
        {
            p.Title($"Round {round}", x + 6, y + 10, 36);
            y += 64;
            var matches = t.Matches.Where(m => m.Round == round).ToArray();
            bool tall = large && round == t.Round && matches.Count(m => m.B is not null) is > 0 and <= 4;
            if (tall)
            {
                var fights = matches.Where(m => m.B is not null).ToArray();
                for (int i = 0; i < fights.Length; i++) Fight(p, v, t, fights[i], x + i % 2 * (one + 14), y + 8 + i / 2 * 346, one, 330);
                y += (fights.Length + 1) / 2 * 346 + 14;
                matches = matches.Where(m => m.B is null).ToArray();
            }
            for (int i = 0; i < matches.Length; i++) Match(p, v, t, matches[i], x + i % 2 * (one + 14), y + i / 2 * 72, one);
            y += (matches.Length + 1) / 2 * 72 + 10;
        }
        return y;
    }

    private static string Short(Entrant e) => e.IsPerson || e.Members is not null ? e.Name : e.Name.Split(' ')[0];

    private static void Match(Paper p, View v, TournamentState t, TournamentMatch m, double x, double y, double w)
    {
        p.Row(x, y, w, 62, m.A == v.My || m.B == v.My);
        var a = t.Find(m.A)!;
        double left = x + 18;
        if (m.SchoolA is { } sa) { p.Medal(sa, x + 34, y + 31, 19); left = x + 62; }
        bool open = m.Winner is null;
        double middle = x + w / 2;
        p.Line(Short(a), left, y + 40, 24, middle - 46 - left, open || m.Winner == m.A ? Paper.Ink : "#8a7a8a");
        if (m.B is not { } b) { p.Text("has no duel this round", x + w - 18, y + 39, 20, Paper.Quiet, false, 1); return; }
        p.Text(open ? "fights" : m.Winner == m.A ? "beat" : "lost to", middle, y + 39, 20, bold: false, align: .5);
        double right = x + w - 18;
        if (m.SchoolB is { } sb) { p.Medal(sb, x + w - 34, y + 31, 19); right = x + w - 62; }
        p.Line(Short(t.Find(b)!), right, y + 40, 24, right - middle - 46, open || m.Winner == b ? Paper.Ink : "#8a7a8a", align: 1);
    }

    private static void Fight(Paper p, View v, TournamentState t, TournamentMatch m, double x, double y, double w, double h)
    {
        bool mine = m.A == v.My || m.B == v.My;
        p.Sheet(x, y, w, h, mine ? PagePieces.Gold : Paper.White, tape: 1, line: mine ? 5 : 3.6);
        p.Title(m.Winner is null ? "vs" : m.Winner == m.A ? "beat" : "lost to", x + w / 2, y + 128, m.Winner is null ? 66 : 38, .5, 130);
        void Side(int id, string? school, double at, bool left)
        {
            var e = t.Find(id)!;
            bool lost = m.Winner is { } win && win != id;
            var stand = e.Members is { } on ? on.Select(k => At(k.Schools, lost ? e.Lost - 1 : e.Lost)).ToArray() : [school];
            for (int i = 0; i < stand.Length; i++)
            {
                double one = stand.Length == 1 ? 230 : 140, px = at + (i - (stand.Length - 1) / 2.0) * Math.Min(74, 150.0 / stand.Length), foot = y + h - 62;
                string s = stand[i] ?? "balance";
                if (stand.Length == 1) p.Disc(px, foot - 4, stand[i] is null ? "#8a7a9a" : Palette.SchoolColour(s), 70);
                if (stand[i] is null) p.Title("?", px, foot - 140, 110, .5);
                else p.Wizard(s, px, foot, one, lost ? "down" : m.Winner == id ? "cast" : "stand", left);
            }
            p.Line(Short(e), at, y + h - 18, 26, w / 2 - 24, lost ? Paper.Quiet : Paper.Ink, align: .5);
        }
        Side(m.A, m.SchoolA, x + w * .25, false);
        Side(m.B!.Value, m.SchoolB, x + w * .75, true);
    }

    private static string How(View v, Entrant e)
    {
        bool Duels(int id) => v.State.People.Any(a => a.Id == id && a.InDuel);
        string how = e.Place is { } place ? place == 1 ? "winner" : $"out, place {place}" : e.Members is { } on ? on.Any(m => m.IsPerson && Duels(m.Id)) ? "in a duel now" : "" : e.IsPerson ? Duels(e.Id) ? "in a duel now" : "" : "computer";
        string left = e.Members is not null && e.Place is null ? $", {(e.LivesLeft == 1 ? "1 life" : $"{e.LivesLeft} lives")} left" : "";
        return $"{e.Won} won, {e.Lost} lost{left}{(how.Length > 0 ? $", {how}" : "")}";
    }

    /// <summary>A heart for each life with the school of its wizard under it: pale is out.</summary>
    private static void Lives(Paper p, Entrant e, double right, double y, double h, string paper, string id)
    {
        double step = Math.Min(44, 200.0 / Math.Max(1, e.Lives));
        for (int i = 0; i < e.Lives; i++)
        {
            string? school = i < e.Schools.Count ? e.Schools[i] : null;
            double x = right - (e.Lives - i - .5) * step;
            p.Sign("heal", x, y + h * (school is null ? .5 : .33), 18);
            if (school is not null) p.Medal(school, x, y + h * .74, 12);
            if (i < e.Lost) { PagePieces.Pale(p, x, y + h * (school is null ? .5 : .33), 18, paper); if (school is not null) PagePieces.Pale(p, x, y + h * .74, 12, paper); }
            p.Spot($"{id}Life{i}", x - step / 2, y + 4, step, h - 8, null, $"{(school is null ? "A life" : Palette.SchoolName(school))}{(i < e.Lost ? ", out" : i == e.Lost ? ", fights now" : ", waits")}");
        }
    }

    private static string? At(IReadOnlyList<string> schools, int life) => schools.Count == 0 ? null : schools[Math.Clamp(life, 0, schools.Count - 1)];
    private static string? Now(Entrant e) => At(e.Schools, e.Lost);

    private static void Entrant(Paper p, View v, Entrant e, int i, double x, double y, double w, double h)
    {
        bool mine = e.Id == v.My, gone = e.Place is > 1;
        string paper = gone ? "#d8cfc8" : mine ? Paper.Yellow : Paper.White;
        p.Sheet(x, y, w, h, paper, line: mine ? 5 : 3, lift: 5, seed: i);
        p.Title($"{e.Place ?? i + 1}", x + 34, y + h / 2 - 21, 42, .5, 48);
        p.Medal(Now(e) ?? "random", x + 92, y + h / 2, 24);
        double lives = Math.Min(44 * e.Lives, 200), room = w - 130 - lives - 16;
        PagePieces.Named(p, e.Name, e.IsPerson ? v.State.People.FirstOrDefault(q => q.Id == e.Id)?.Badge : null, x + 128, y + h * .44, 26, room, gone ? Paper.Quiet : Paper.Ink);
        p.Line(How(v, e), x + 128, y + h * .82, 20, room, bold: false);
        Lives(p, e, x + w - 12, y, h, paper, $"Entrant{e.Id}");
    }

    private static void TeamRow(Paper p, View v, Entrant e, int i, double x, double y, double w, double h)
    {
        bool mine = e.Id == v.My, gone = e.Place is > 1;
        string paper = gone ? "#eee6ea" : mine || e.Place == 1 ? Paper.Yellow : Paper.White;
        p.Sheet(x, y, w, h, paper, line: mine || e.Place == 1 ? 5 : 3, lift: 5, seed: i);
        p.Title($"{e.Place ?? i + 1}", x + 34, y + h / 2 - 28, 56, .5, 52);
        var on = e.Members ?? [];
        double step = Math.Min(82, 170.0 / Math.Max(1, on.Count));
        for (int k = 0; k < on.Count; k++)
        {
            double at = x + 68 + (k + .5) * step;
            if (At(on[k].Schools, e.Lost) is { } s) p.Wizard(s, at, y + h - 12, gone ? 58 : 100, gone ? "down" : e.Place == 1 ? "cast" : "stand"); else p.Title("?", at, y + 40, 50, .5);
        }
        double left = x + 78 + on.Count * step, lives = Math.Min(44 * e.Lives, 200), room = x + w - 20 - lives - left;
        p.Line(e.Name + (mine ? ", yours" : ""), left, y + 42, 28, room, gone ? Paper.Quiet : Paper.Ink);
        p.Text(string.Join(", ", on.Select(m => m.Name)), left, y + 68, 20, bold: false, room: room, lines: 2);
        p.Line(How(v, e), left, y + h - 14, 19, room, bold: false);
        Lives(p, e, x + w - 12, y, h, paper, $"Entrant{e.Id}");
    }

    private static void Winner(Paper p, View v, TournamentState t, IReadOnlyList<Entrant> all, string heading, string champion)
    {
        p.Draw(on =>
        {
            on.Push(560, 560);
            for (int i = 0; i < 16; i++) { on.Push(0, 0, 1, i * 22.5); on.Shape("M-14 0 L-86 -640 L80 -640 L14 0 Z", "#ffdc5a40"); on.Pop(); }
            on.Pop();
        });
        p.Sheet(330, 770, 460, 210, "#ffcf3f", line: 5, seed: 1);
        p.Title("1", 560, 806, 130, .5);
        if (Now(t.Champion!) is { } s) p.Wizard(s, 560, 780, 440, "cast"); else p.Title("?", 560, 440, 300, .5);
        p.Confetti(560, 300, 900, 440, 60);
        p.Title(champion, 560, 176, 62, .5, 960);
        if (v.End is not null) p.Button("EndTournament", "End the tournament", 60, 990, 260, 60, v.End, 24, Paper.Purple, v.WhyNotEnd);
        p.Page(1080, 120, 804, 740, tape: 1, top: 110);
        p.Title(heading, 1120, 144, 44, room: 720);
        p.Scroll(1096, 208, 780, 640, on =>
        {
            double at = LobbyPages.Watch(on, v.Lobby, LobbyPages.Watchable(v.Lobby, v.State), 6, 8, 740, 340);
            for (int i = 0; i < all.Count; i++) Entrant(on, v, all[i], i, 6, at + i * 82, 742, 74);
            return Rounds(on, v, t, 6, at + all.Count * 82 + 8, 744, false);
        }, v.At("winner"), v.Keep("winner"));
        Button(p, v, 1080, 880, 480, 118, 46);
        p.Text(v.Hint, 1584, 906, 22, OnDark, room: 300, lines: 2);
        LobbyPages.News(p, v.Top, 1584, 950, 300, 98, colour: Paper.Ink);
    }

    // ---- the packs of a draft

    internal sealed record PacksView(ContentPack Pack, int Level, IReadOnlyList<PackKind> Kinds, IReadOnlyList<IReadOnlyList<Spell>> Packs, Func<string, int> Cards, Deck? Deck, bool Done, object Clock, Func<PackKind, string, double, Action?, object> Art, Action Back, Action<string> Build, Action Create, Action Enter);

    public static void Packs(Paper p, PacksView v)
    {
        p.Head("Your packs", v.Back, room: 900);
        p.Sheet(1600, 20, 284, 68, Paper.Sun, line: 3.6, lift: 5);
        p.Put(v.Clock, 1624, 32, scale: 1.25);
        p.Page(36, 104, 1848, 944, ruled: 0);
        p.Text($"{v.Packs.Count} packs of {Play.Draft.CardsInPack} cards, all yours. Pick the school of your wizard, then build one deck out of these cards. It is the deck of all your duels in this tournament. "
            + "Cards of every school may go in; your wizard is the school you pick, and you can change it while you build.", 74, 144, 21, bold: false, room: 1772, lines: 2);
        p.Scroll(60, 186, 1812, 644, on =>
        {
            for (int i = 0; i < v.Packs.Count; i++)
            {
                double x = 8 + i % 2 * 894, y = 4 + i / 2 * 213;
                var kind = v.Kinds[i];
                string colour = kind.Theme switch { PackTheme.School => Palette.SchoolColour(kind.School), PackTheme.Minion or PackTheme.Support => "#3f9e49", PackTheme.Fusion or PackTheme.Basic => "#e8791a", PackTheme.Universal => "#d3a013", _ => "#7348c4" };
                on.Sheet(x, y, 880, 200, ArtColours.Mix(colour, "#fff8e4", .24), line: 3.4, seed: i);
                on.Put(v.Art(kind, $"Pack{i}", 1.05, null), x + 16, y + 10);
                var called = $"{i + 1}. {kind.Name}".Split(", ");          // the level of a school pack stands on a line of its own
                for (int k = 0; k < called.Length; k++) on.Line(called[k], x + 66, y + (called.Length == 1 ? 184 : 170 + k * 20), called.Length == 1 ? 21 : 18, 122, align: .5);
                double step = Math.Min(106, 744.0 / Math.Max(1, v.Packs[i].Count));
                for (int k = 0; k < v.Packs[i].Count; k++)
                {
                    var spell = v.Packs[i][k];
                    double at = x + 186 + k * step;
                    on.Card(spell, v.Level, at, y + 98, step - 7);
                    on.CardSpot($"DraftCard{i}_{k}", spell, v.Level, at - step / 2, y + 20, step, 156);
                }
            }
            return (v.Packs.Count + 1) / 2 * 213;
        }, "packs");
        p.Sheet(70, 840, 1776, 190, Paper.White, line: 3.6, seed: 9);
        p.Text("Your school: how many cards you have of each", 100, 878, 24);
        PagePieces.Tiles(p, Palette.SchoolOrder, v.Deck?.School, s => $"DraftSchool{s}", s => v.Build(s!), 96, 892, 150, 118, v.Deck is null, v.Cards, s => $"{v.Cards(s)} of your cards are {Palette.SchoolName(s)}.");
        if (v.Done)
            // Locked once the player is done (user, 0.8.4.1, item 7a): the draft deck can not be edited again in this draft.
            p.Text(v.Deck is { } locked ? $"Your deck is locked: {Palette.SchoolName(locked.School)} wizard, {DeckRules.Count(locked, false)} cards." : "Your deck is locked for this draft.", 1190, 930, 27, room: 620, lines: 2);
        else if (v.Deck is { } deck)
        {
            p.Button("DraftEdit", $"Change your deck ({Palette.SchoolName(deck.School)} wizard, {DeckRules.Count(deck, false)} cards)", 1176, 854, 644, 68, () => v.Build(deck.School), 26, Paper.Purple);
            p.Button("DraftDone", "Done, enter with this deck", 1176, 930, 644, 86, v.Enter, 38);
        }
        else p.Button("DraftDone", "Create deck", 1190, 866, 620, 128, v.Create, 60);
    }

    // ---- boss fights

    internal sealed record BossView(ContentPack Pack, BossMode Mode, string School, DeckFace Deck, object Ring, object Helper, string? WhyNot, Action Back, Action<BossMode> SetMode, Action<string> SetSchool, Action Fight);

    public static string BossName(ContentPack pack, string school) => pack.Characters.FirstOrDefault(c => c.Id == BossFights.IdOf(school, BossMode.Standard))?.Build.Name ?? Palette.SchoolName(school);

    private static Choice[] Modes(BossMode mode, string id, Action<BossMode> set, Func<BossMode, bool> ready) => new[]
    {
        (BossMode.Standard, "Standard", "The bosses with ordinary numbers."), (BossMode.Challenge, "Challenge", "The bosses with much more health, bigger hits and strong resists."),
    }.Select(m => new Choice(m.Item2, id + m.Item2, m.Item3, m.Item1 == mode, () => set(m.Item1), ready(m.Item1) ? null : "The card file does not have these bosses.")).ToArray();

    /// <summary>The ring behind the page of the boss fights.</summary>
    public static void BossRing(Paper p, BossView v) => p.Put(v.Ring, 430, 96, 1060, 580);

    public static void Bosses(Paper p, BossView v)
    {
        p.Head("Boss fights", v.Back);
        p.Page(36, 120, 410, 548, ruled: 0);
        p.Title("How hard?", 64, 138, 38);
        var modes = Modes(v.Mode, "Boss", v.SetMode, _ => true);
        for (int i = 0; i < 2; i++) PagePieces.Pick(p, modes[i], 58 + i * 186, 192, 180, 68, 29);
        double y = p.Text(v.Mode == BossMode.Standard ? "Standard: the bosses have ordinary numbers and resist their own school a little." : "Challenge: the bosses have much more health, hit harder, block and pierce, and resist their own school strongly.", 66, 294, 21, room: 352);
        p.Text("You and three computer helpers, all at level 150, against eight bosses in two teams of four. The teams take turns: the first team casts in odd rounds, the second in even ones, and pips come every other round. A spell on all enemies hits only the team of the boss you click.",
            66, y + 8, 19, bold: false, room: 356, lines: 10);

        p.Page(1474, 120, 410, 548, ruled: 0);
        p.Put(v.Helper, 1496, 134, 366, 442);
        p.Text("Click a helper in the ring to set its school and deck. Random picks a school, and a deck, when the fight starts.", 1500, 602, 18, bold: false, room: 360, lines: 3);

        p.Page(36, 690, 1848, 118, ruled: 0);
        for (int i = 0; i < BossFights.Schools.Count; i++)
        {
            string school = BossFights.Schools[i];
            double x = 50 + i * 229;
            p.Medal(school, x + 28, 726, 20);
            p.Text(BossName(v.Pack, school), x + 56, 724, 19, room: 168, lines: 2);
            p.Line($"{Palette.SchoolName(school)} boss, {(i < DuelState.SplitSize ? "odd" : "even")} rounds", x + 14, 790, 18, 208, bold: false);
        }

        p.Page(36, 830, 1848, 218, ruled: 0);
        p.Text("Your school", 70, 872, 26);
        PagePieces.Tiles(p, Palette.SchoolOrder, v.School, s => $"BossSchool{s}", s => v.SetSchool(s!), 66, 886, 160, 124);
        PagePieces.DeckWords(p, v.Deck, 1214, 872, 290);
        PagePieces.Deck(p, "BossDeck", v.Deck, 1210, 886, 300, 112);
        p.Button("BossFight", "Fight", 1536, 868, 314, 138, v.Fight, 70, whyNot: v.WhyNot);
    }

    internal sealed record BossListView(bool InLobby, BossMode Mode, Func<BossMode, bool> Ready, string? Blocked, Action<BossMode> SetMode, Action<BossFightEntry> Choose, Action Close);

    /// <summary>The list of boss fights, over a page.</summary>
    public static void BossList(Paper p, BossListView v)
    {
        PagePieces.Veil(p);
        int n = BossFights.List.Count;
        double why = v.Blocked is null ? 0 : 74, inside = Math.Min(n * 330, 660), top = 540 - (inside + why + 250) / 2;
        p.Page(470, top, 980, inside + why + 236, tape: 2, top: 110);
        p.Title("Boss fights", 510, top + 28, 54);
        if (v.Blocked is { } blocked) p.Text(blocked, 514, top + 128, 23, Paper.Bad, room: 890, lines: 3);
        double from = top + 118 + why;
        if (n == 1) Entry(p, BossFights.List[0], 506, from, 908); else p.Scroll(500, from, 940, inside, on => { for (int i = 0; i < n; i++) Entry(on, BossFights.List[i], 6, 4 + i * 330, 900); return n * 330; });
        p.Button("BossListClose", "Close", 1250, from + inside + 12, 164, 74, v.Close, 32, Paper.Purple);

        void Entry(Paper on, BossFightEntry fight, double x, double y, double w)
        {
            on.Sheet(x, y, w, 312, Paper.Lilac, line: 4, seed: 3, lift: 8);
            on.Title(fight.Title, x + 30, y + 16, 40, room: w - 60);
            on.Text(fight.About, x + 34, y + 94, 22, bold: false, room: w - 68, lines: 3);
            for (int i = 0; i < fight.Bosses.Count; i++)
            {
                double at = x + 58 + i * 58 + i / DuelState.SplitSize * 30;
                on.Medal(fight.Bosses[i], at, y + 194, 24);
                on.Spot($"BossOf{fight.Id}{i}", at - 24, y + 170, 48, 48, null, $"{Palette.SchoolName(fight.Bosses[i])} boss");
            }
            double left = x + 30;
            if (v.InLobby) foreach (var mode in Modes(v.Mode, "BossList", v.SetMode, v.Ready)) { PagePieces.Pick(on, mode, left, y + 232, 190, 62, 27); left += 198; }
            bool ready = !v.InLobby || v.Ready(v.Mode);
            on.Button($"BossListChoose{fight.Id}", v.InLobby ? "Fight this together" : "Choose", x + w - 454, y + 228, 424, 70, () => v.Choose(fight), 34, Paper.Green, v.Blocked ?? (ready ? null : "The card file does not have these bosses."),
                v.InLobby ? "Make this lobby that boss fight: everybody stands together against the bosses." : "Set the fight up: Standard or Challenge, your school and deck, and your helpers.");
        }
    }
}
