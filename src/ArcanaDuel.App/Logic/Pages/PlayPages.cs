using System.Globalization;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>One person on the page of the modes.</summary>
internal sealed record ModesPlate(string Name, string? School, string? Badge, bool IsHost, bool IsMe);

/// <summary>What the page of the modes shows now.</summary>
/// <param name="Note">Why this mode can not be started, or empty.</param>
/// <param name="GoWhyNot">Why Go does nothing here, or null.</param>
/// <param name="Waiting">A saved run waits: Go is "Continue run" and there is a button to start it over.</param>
internal sealed record ModesView(string Title, string Selected, IReadOnlyList<ModesPlate> People, bool InLobby, Func<GameMode, bool> Available, string Note, string? GoWhyNot, bool Waiting);

/// <summary>What the page that sets up a duel shows now.</summary>
/// <param name="Deck">The name of the player's deck, or null when there are no decks here.</param>
/// <param name="TheirDeck">The deck of the chosen computer, or null when there are no cards to pick from.</param>
/// <param name="HasOwnPlay">The chosen computer is an opponent, so it can play easier or harder than the others.</param>
/// <param name="DeckList">The decks the chosen computer may get, while the list is open.</param>
internal sealed record DuelSetup(string? Name, string? Badge, string? Score, DuelFormat Format, int Side, int Level, Difficulty Difficulty, Seat Chosen, int Number, Difficulty? Own, bool HasOwnPlay,
    string? Deck, string? DeckTip, string? DeckProblem, string? TheirDeck, string? TheirDeckTip, IReadOnlyList<(string Id, string Text, bool Chosen, Action Click)>? DeckList, Func<Seat, string?> SchoolOf);

/// <summary>What the player can do there.</summary>
internal sealed record DuelSetupActs(Action Back, Action Cards, Action Rules, Action Stats, Action Badges, Action Replays, Action Decks, Action TheirDecks, Action CloseDecks, Action Start, Action<string?> Mine, Action<string?> Theirs,
    Action<DuelFormat> Format, Action<int> Side, Action<int> Level, Action<Difficulty> Difficulty, Action<Difficulty> Own, Action<Seat> Choose);

/// <summary>The title, the modes and the setting up of a duel in the new look (docs/new-look-art/source: tabs.js, ui-rest.js).</summary>
internal static class PlayPages
{
    private const string Pale = "#fff0c8";

    // ---- the title

    /// <param name="sign">The sign and the colour of a place in the ring: the side and the number of the place.</param>
    public static void Title(Paper p, string version, Func<int, int, (string Name, string Colour)> sign, Action play, Action others, Action schools, Action player, Action settings, Action quit)
    {
        p.Draw(on => Ring(on, 230, 470, 1460, 600, 4, sign));
        p.Wizard("ice", 640, 560, 250, "cast");
        p.Wizard("fire", 450, 760, 480, "cast");
        p.Wizard("life", 1490, 750, 460, "cast", left: true);
        p.Wizard("myth", 210, 1000, 410, "cast");
        p.Wizard("balance", 480, 1050, 360);
        p.Wizard("death", 1710, 1000, 410, "cast", left: true);
        p.Wizard("storm", 1440, 1050, 350, left: true);
        p.Title("WizardsDuel", 960, 48, 180, .5);
        p.Sheet(560, 300, 800, 160, tape: 2, line: 4, lift: 11);
        p.Text("Seven schools. One ring. Bring your best cards.", 960, 354, 30, align: .5, room: 760, lines: 1);
        for (int i = 0; i < Palette.SchoolOrder.Count; i++)
        {
            string s = Palette.SchoolOrder[i];
            double x = 960 + (i - 3) * 92;
            p.Medal(s, x, 408, 33);
            p.Spot($"TitleSchool_{s}", x - 36, 372, 72, 72, null, Palette.SchoolName(s));
        }
        p.Button("TitlePlay", "Play", 750, 500, 420, 128, play, 74);
        p.Button("PlayWithOthers", "Play with others", 720, 656, 480, 82, others, 42);
        p.Button("TitleSchools", "Schools", 592, 772, 160, 64, schools, 27);
        p.Button("ChangePlayer", "Change player", 766, 772, 246, 64, player, 27);
        p.Button("TitleSettings", "Settings", 1026, 772, 170, 64, settings, 27, tip: "Sound, music, speed and the Sandbox options. F1 opens them anywhere.");
        p.Button("TitleQuit", "Quit", 1210, 772, 118, 64, quit, 27);
        p.Sheet(1684, 1022, 216, 42, line: 2.6, lift: 3);
        p.Text($"Version {version}", 1792, 1050, 21, bold: false, align: .5, room: 200, lines: 1);
    }

    /// <summary>The ring in a box.</summary>
    private static void Ring(IBoard on, double x, double y, double w, double h, int side, Func<int, int, (string Name, string Colour)> sign)
    {
        on.Push(x, y);
        DuelLook.Ring(on, w, h, Places.Square.Felt, CircleLayout.IsWide(side), CircleLayout.All(side).Select(o =>
        {
            var (name, colour) = sign(o.Seat.Team, o.Spot.Mark);
            return DuelLook.On(o.Spot, name, colour);
        }), true);
        on.Pop();
    }

    // ---- the modes

    private static string Poster(int i) => i == 4 ? "#f6dcb8" : PageLook.Poster(i);

    /// <param name="addresses">For a host: the addresses the others join with.</param>
    /// <param name="news">What happened in the lobby.</param>
    public static void Modes(Paper p, ModesView v, object? addresses, object? news, object? chat, Action back, Action<string> select, Action go, Action restart)
    {
        var chosen = GameModes.Find(v.Selected)!;
        int at = GameModes.All.ToList().IndexOf(chosen);
        string school = v.People.FirstOrDefault(o => o.IsMe)?.School ?? Palette.SchoolOrder[0], colour = Palette.SchoolColour(school);
        string[] about = chosen.About.Split('\n');
        if (v.InLobby) { Lobby(); return; }

        var me = v.People[0];
        p.Head(v.Title, back);
        string who = string.Join(", ", new[] { me.Name, me.School is { } s ? Palette.SchoolName(s).ToLowerInvariant() : null, me.Badge }.OfType<string>());
        p.Line(who, 1880, 66, 24, 900, Pale, align: 1);
        p.Spot("Player1", 1180, 34, 704, 48, null, me.Badge is { } worn ? $"{me.Name} wears the badge {worn}." : me.Name);
        p.Page(36, 120, 1848, 928);
        double wide = Math.Min(360, 1800.0 / GameModes.All.Count) - 16;            // of a poster: a sixth mode makes them narrower
        for (int i = 0; i < GameModes.All.Count; i++)
        {
            var mode = GameModes.All[i];
            bool on = i == at, there = v.Available(mode);
            double x = 68 + i * (wide + 16), y = on ? 158 : 188;
            p.Sheet(x, y, wide, 620, Poster(i), tape: 1, line: on ? 7 : 3.4, edge: on ? PageLook.PosterChosen : null, lift: on ? 12 : 7, seed: i);
            p.Art(mode.Preview, colour, x + wide / 2, y + 440, wide - 20, 380, dim: !there);
            // A long name stands on two lines, so that it is as large as the others.
            string[] name = mode.Title.Length > 12 ? mode.Title.Split(' ', 2) : new[] { mode.Title };
            for (int n = 0; n < name.Length; n++) p.Title(name[n], x + wide / 2, y + (name.Length > 1 ? 462 + n * 62 : 486), 49, .5, wide - 44);
            p.Spot($"Mode_{mode.Id}", x, y, wide, 620, () => select(mode.Id), mode.About.Split('\n')[0]);
        }
        p.Sheet(68, 832, 1784, 196, Paper.White, line: 4, seed: 9);
        p.Title(chosen.Title, 98, 848, 34);
        double y0 = 922;
        foreach (string line in about) { p.Line(line, 98, y0, 25, 1120, bold: false); y0 += 38; }
        if (v.Note.Length > 0) p.Line(v.Note, 1240, 880, 24, 760, Paper.Bad, align: 1);
        if (v.Waiting)
        {
            p.Button("ModesGo", "Continue run", 1264, 872, 282, 116, go, 40, whyNot: v.GoWhyNot);
            p.Button("ModesRestartRun", ArcanaDuel.Play.Roguelike.RunBankText.Restart, 1562, 872, 262, 116, restart, 36, Paper.Blue);
        }
        else p.Button("ModesGo", "Go", 1490, 866, 330, 128, go, 66, whyNot: v.GoWhyNot);

        void Lobby()
        {
            p.Head(v.Title, back, room: 400);
            p.Sheet(760, 6, 1124, 134, Paper.White, line: 4, lift: 5);
            if (addresses is not null) p.Put(addresses, 784, 14, 600 / 1.3, 118 / 1.3, 1.3);
            else p.Title("News", 790, 40, 44);
            double from = addresses is null ? 960 : 1396;
            if (news is not null) p.Put(news, from, 14, (1870 - from) / 1.2, 120 / 1.2, 1.2);
            double row = Math.Min(108, 546.0 / GameModes.All.Count), tall = row - 10;
            for (int i = 0; i < GameModes.All.Count; i++)
            {
                var mode = GameModes.All[i];
                bool on = i == at, there = v.Available(mode);
                double x = on ? 48 : 30, y = 154 + i * row;
                p.Sheet(x, y, 520, tall, Poster(i), line: on ? 7 : 3.4, edge: on ? PageLook.PosterChosen : null, lift: on ? 10 : 6, seed: i);
                p.Art(mode.Preview, colour, x + 82, y + tall - 8, 130, tall - 16, dim: !there);
                p.Title(mode.TitleIn(true), x + 160, y + tall / 2 - 29, 48, room: 340);
                p.Spot($"Mode_{mode.Id}", x, y, 520, tall, () => select(mode.Id), there ? mode.About.Split('\n')[0] : mode.WhyNotInLobby);
            }
            p.Page(596, 154, 1294, 530, ruled: 0);
            p.Title("Players", 634, 168, 44);
            p.Text($"{v.People.Count} of {ArcanaDuel.Play.Net.Lobby.MaxPeople}", 850, 208, 26, bold: false);
            bool many = v.People.Count > 16;
            double high = many ? 50 : 98, step = many ? 55 : 108;
            for (int i = 0; i < v.People.Count; i++)
            {
                var one = v.People[i];
                double x = 616 + i % 4 * 314, y = 234 + i / 4 * step, mid = y + high / 2;
                string under = one.Badge ?? "";
                p.Row(x, y, 304, high, one.IsMe);
                p.Text($"{i + 1}.", x + 12, mid + 7, 19, bold: false);
                p.Medal(one.School ?? "random", x + (many ? 62 : 70), mid, many ? 17 : 25);
                double left = x + (many ? 90 : 108), room = x + 292 - left;
                p.Line(one.Name, left, under.Length == 0 ? mid + 8 : mid + (many ? -1 : -4), many ? 21 : 25, one.IsHost ? room - 50 : room);
                if (one.IsHost) p.Line("Host", x + 294, under.Length == 0 ? mid + 8 : mid + (many ? -1 : -4), 18, 46, bold: false, align: 1);
                if (under.Length > 0) p.Line(under, left, mid + (many ? 18 : 26), many ? 17 : 19, room, "#5a34a8", bold: false);
                p.Spot($"Player{i + 1}", x, y, 304, high, null, one.Badge is { } badge ? $"{one.Name} wears the badge {badge}." : one.Name);
            }
            p.Sheet(30, 706, 830, 350, line: 4, seed: 3);
            p.Title("Lobby chat", 60, 720, 40);
            if (chat is not null) p.Put(chat, 56, 772, 778 / 1.5, 270 / 1.5, 1.5);
            p.Sheet(880, 706, 1010, 350, Poster(at), tape: 1, line: 4, seed: 6);
            p.Title(chosen.TitleIn(true), 916, 724, 50, room: 660);
            double y1 = 820;
            foreach (string line in about) y1 = p.Text(line, 920, y1, 24, bold: false, room: 660, lines: 2) + 4;
            p.Art(chosen.Preview, colour, 1740, 912, 250, 190, dim: !v.Available(chosen));
            p.Button("ModesGo", "Go", 916, 940, 330, 100, go, 54, whyNot: v.GoWhyNot);
            string why = v.Note.Length > 0 ? v.Note : v.GoWhyNot ?? "";
            if (why.Length > 0) p.Text(why, 1274, 980, 23, v.Note.Length > 0 ? Paper.Bad : Paper.Ink, bold: false, room: 590, lines: 3);
        }
    }

    // ---- setting up a duel

    private static readonly string[] Tiles = ["random", .. Palette.SchoolOrder];

    /// <param name="sound">The button for how loud the sounds are.</param>
    /// <param name="music">The same for the music.</param>
    public static void Setup(Paper p, DuelSetup v, DuelSetupActs a, Func<int, int, (string Name, string Colour)> sign)
    {
        Scene(p, v, a, sign);
        p.Head("Duel", a.Back, room: 200);
        double x = 1884;
        if (v.Name is not null)
        {
            Top("Replays", "Replays", 124, a.Replays);
            Top("Badges", "Badges", 118, a.Badges);
            Top("Stats", "Stats", 100, a.Stats);
        }
        Top("SandboxOptions", "Sandbox Options", 240, a.Rules);
        Top("AllCards", "All cards", 150, a.Cards);
        void Top(string id, string text, double w, Action click) => p.Button(id, text, x -= w + 8, 24, w, 60, click, 25);

        // Your side.
        string mine = v.SchoolOf(new Seat(0, 0)) ?? "random", theirs = v.SchoolOf(v.Chosen) ?? "random";
        p.Sheet(30, 110, 330, 764, line: 4, lift: 9, seed: 1);
        p.Title("Your school", 195, 124, 36, .5, 300);
        if (v.Score is not null) p.Line(v.Score, 195, 192, 21, 300, bold: false, align: .5);
        p.Schools(Tiles, mine, s => $"Your{Palette.SchoolName(s)}", s => a.Mine(s == "random" ? null : s), 52, 206, 138, 102, 8, 2);
        double y = 650;
        if (v.Deck is not null)
        {
            p.Line("Your deck", 195, y + 18, 24, 296, align: .5);
            y += 30;
            p.Button("Decks", v.Deck, 48, y, 294, 88, a.Decks, Letters(v.Deck), tip: v.DeckTip);
            y += 116;
            if (v.DeckProblem is not null) { p.Line("Your deck has too few cards.", 195, y, 21, 296, Paper.Bad, align: .5); y += 8; }
        }
        if (v.Name is not null)
        {
            p.Line(v.Name, 195, 816, 26, 296, align: .5);
            if (v.Badge is not null) p.Line(v.Badge, 195, 848, 21, 296, "#5a34a8", bold: false, align: .5);
        }

        // The computer wizard that is chosen in the ring.
        p.Sheet(1560, 110, 330, 764, line: 4, lift: 9, seed: 2);
        p.Title($"Computer {v.Number}", 1725, 124, 36, .5, 300);
        p.Spot("ComputerName", 1580, 120, 290, 50, null, "Click a wizard in the circle to set another one.");
        p.Line(v.Chosen.Team == 1 ? "Opponent's school" : "Teammate's school", 1725, 192, 21, 300, bold: false, align: .5);
        p.Schools(Tiles, theirs, s => $"Their{Palette.SchoolName(s)}", s => a.Theirs(s == "random" ? null : s), 1582, 206, 138, 102, 8, 2);
        if (v.TheirDeck is not null) p.Button("ComputerDeck", v.TheirDeck, 1578, 650, 294, 88, a.TheirDecks, Letters(v.TheirDeck), tip: v.TheirDeckTip);
        if (v.HasOwnPlay)
        {
            p.Line(v.Own is null ? "Same as all others" : "Only this one plays", 1725, 768, 21, 296, bold: false, align: .5);
            const string again = " Click again to leave it to the Opponent switch below.";
            Play(1578, Difficulty.Easy, "This wizard plays simply." + again);
            Play(1678, Difficulty.Medium, "This wizard thinks ahead." + again);
            Play(1778, Difficulty.Hard, "This wizard thinks ahead and reads how you play." + again);
            void Play(double at, Difficulty d, string tip) => p.Button($"Computer{d}", d.ToString(), at, 784, 94, 66, () => a.Own(d), 23, v.Own == d ? Paper.Chosen : Paper.Purple, tip: tip, chosen: v.Own == d);
        }

        // The bar.
        p.Sheet(30, 886, 1860, 170, line: 4, lift: 9, seed: 3);
        Group("Match", 62);
        Choice("MatchPvE", "PvE", 62, 104, v.Format == DuelFormat.PvE, () => a.Format(DuelFormat.PvE), "Each side takes its turns together.");
        Choice("MatchPvP", "PvP", 172, 104, v.Format != DuelFormat.PvE, () => a.Format(DuelFormat.PvPAlternating), "Turns alternate between the sides.");
        Group("Wizards a side", 306);
        int[] sides = [1, 2, 3, 4, DuelChoices.MaxSide];
        for (int i = 0; i < sides.Length; i++)
        {
            int n = sides[i];
            Choice($"Side{n}", n.ToString(CultureInfo.InvariantCulture), 306 + i * 78, 72, v.Side == n, () => a.Side(n), $"{n} wizard{(n == 1 ? "" : "s")} a side");
        }
        const string level = "Every wizard in the duel has this level. It decides health and power pips, and in PvP which cards may be used.";
        Group("Level", 726);
        p.Button("LevelLower", "-", 726, 940, 66, 76, () => a.Level(v.Level - WizardLevels.Step), 36, Paper.Purple, v.Level > WizardLevels.Lowest ? null : "This is the lowest level.", "A lower level");
        p.Title(v.Level.ToString(CultureInfo.InvariantCulture), 842, 952, 48, .5, 90);
        p.Spot("LevelNumber", 796, 904, 92, 112, null, level);
        p.Button("LevelHigher", "+", 892, 940, 66, 76, () => a.Level(v.Level + WizardLevels.Step), 36, Paper.Purple, v.Level < WizardLevels.Highest ? null : "This is the highest level.", "A higher level");
        Group("Opponent", 992);
        Choice("OpponentEasy", "Easy", 992, 140, v.Difficulty == Difficulty.Easy, () => a.Difficulty(Difficulty.Easy), "The other side plays simply: it casts the strongest card it can pay for.");
        Choice("OpponentMedium", "Medium", 1138, 148, v.Difficulty == Difficulty.Medium, () => a.Difficulty(Difficulty.Medium), "The other side thinks ahead: it saves up, uses blades and traps, and shields.");
        Choice("OpponentHard", "Hard", 1292, 140, v.Difficulty == Difficulty.Hard, () => a.Difficulty(Difficulty.Hard), "The other side thinks ahead and reads how you play.");
        p.Button("EnterDuel", "Enter the duel", 1470, 914, 392, 112, a.Start, 46);

        if (v.DeckList is { } decks)
        {
            p.Spot("CloseDeckList", 0, 0, Paper.W, Paper.H, a.CloseDecks);
            double high = Math.Min(560, decks.Count * 74 + 8), top = Math.Max(120, 800 - high);
            p.Sheet(1080, top, 460, high + 76, line: 4, lift: 12, seed: 4);
            p.Title("Their deck", 1104, top + 12, 34);
            p.Scroll(1096, top + 64, 430, high, on =>
            {
                for (int i = 0; i < decks.Count; i++)
                {
                    var one = decks[i];
                    on.Button(one.Id, one.Text, 6, 4 + i * 74, 396, 66, one.Click, Math.Min(26, 560.0 / Math.Max(1, one.Text.Length)), one.Chosen ? Paper.Chosen : Paper.Purple, chosen: one.Chosen);
                }
                return decks.Count * 74 + 8;
            });
        }

        void Group(string caption, double left) => p.Text(caption, left, 926, 24);
        void Choice(string id, string text, double left, double w, bool on, Action click, string tip) => p.Button(id, text, left, 940, w, 76, click, 28, on ? Paper.Chosen : Paper.Purple, tip: tip, chosen: on);
        static double Letters(string text) => Math.Clamp(440.0 / Math.Max(1, text.Length), 18, 30);
    }

    /// <summary>A wizard of a school that is drawn at the start: pale, with a question mark, as in the ring of a duel.</summary>
    private static void Anybody(Paper p, double x, double foot, double h, bool left)
    {
        double k = h / 160;
        p.Draw(on =>
        {
            on.Glow(x, foot, 38 * k, 9 * k, "#0a1a1b", .4);
            on.Piece("wizard.storm.stand", "#8a86a0", left ? x + 50 * k : x - 50 * k, foot - 157 * k, k, new Placed(Dim: true, Lighter: .15, Flip: left));
        });
        p.Title("?", x, foot - h * .58, h * .22, .5);
    }

    /// <summary>The ring with the wizards that are picked, large in the middle. A computer wizard is chosen with a click.</summary>
    private static void Scene(Paper p, DuelSetup v, DuelSetupActs a, Func<int, int, (string Name, string Colour)> sign)
    {
        const double foot = 828, ceiling = 128;
        double left = v.Side > 4 ? 410 : 330, wide = 1920 - 2 * left;
        double tall = v.Side switch { 1 => 1.02, 2 => .86, 3 => .68, 4 => .56, _ => .4 }, high = 620;
        var seats = CircleLayout.All(v.Side).OrderBy(o => o.Spot.Depth).ToArray();
        double Figure(SeatSpot s) => high * tall * CircleLayout.Scale(s.Depth);
        while (high > 300 && seats.Min(o => foot - high + o.Spot.Y * high - Figure(o.Spot)) < ceiling) high -= 10;
        double top = foot - high;
        p.Draw(on => Ring(on, left, top, wide, high, v.Side, sign));
        foreach (var (seat, spot) in seats)
        {
            double x = left + spot.X * wide, y = top + spot.Y * high, h = Figure(spot);
            if (seat == v.Chosen) p.Disc(x, y, "#ffcf3f", h * .27);
            if (v.SchoolOf(seat) is { } school) p.Wizard(school, x, y + h * .03, h, seat.Team == 0 ? "cast" : "stand", left: seat.Team == 1);
            else Anybody(p, x, y + h * .03, h, seat.Team == 1);
            if (seat != new Seat(0, 0)) p.Spot($"Seat{seat.Team}{seat.Position}", x - h * .3, y - h, h * .6, h * 1.08, () => a.Choose(seat));
        }
        p.Sheet(410, 836, 1100, 38, line: 2.6, lift: 3, seed: 5);
        p.Line("Pick your school and theirs, then step into the ring. Click a computer wizard to set it.", 960, 863, 22, 1070, bold: false, align: .5);
    }
}
