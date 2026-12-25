using System.Globalization;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>What a player has done, in the new look: the statistics and the badges with the edges for the name plate (docs/new-look-art/source/tabs.js, pages 10 and 11, and ui-rest.js, pages 7, 21 and 25).</summary>
internal static class BookPages
{
    /// <summary>The colour of the upper part of a page with tabs.</summary>
    private const string Blue = "#3a8fcb", Brown = "#d3a013";

    /// <summary>What lies on the page with tabs scrolls in this place; the page itself begins at 36 176.</summary>
    private const double Left = 62, Top = 190, Wide = 1810, High = 846;

    private static string N(long n) => n.ToString("N0", CultureInfo.InvariantCulture);
    private static string Many(long n, string one) => $"{N(n)} {(n == 1 ? one : one + "s")}";

    /// <summary>A dashed place where something will be.</summary>
    public static void Empty(Paper p, double x, double y, double w, double h) => p.Draw(on =>
    {
        const double dash = 14, gap = 10, round = 16;
        var b = new System.Text.StringBuilder();
        void Side(double ax, double ay, double bx, double by)
        {
            double length = Math.Abs(bx - ax) + Math.Abs(by - ay), dx = Math.Sign(bx - ax), dy = Math.Sign(by - ay);
            for (double at = 0; at < length; at += dash + gap)
            {
                double to = Math.Min(length, at + dash);
                b.Append(FormattableString.Invariant($"M{ax + dx * at:0.#} {ay + dy * at:0.#} L{ax + dx * to:0.#} {ay + dy * to:0.#} "));
            }
        }
        Side(x + round, y, x + w - round, y);
        Side(x + w, y + round, x + w, y + h - round);
        Side(x + w - round, y + h, x + round, y + h);
        Side(x, y + h - round, x, y + round);
        double q = round * .3;
        foreach (var (cx, cy, sx, sy) in new[] { (x, y, 1, 1), (x + w, y, -1, 1), (x + w, y + h, -1, -1), (x, y + h, 1, -1) })
            b.Append(FormattableString.Invariant($"M{cx + sx * q * .4:0.#} {cy + sy * round * .8:0.#} Q{cx + sx * q * .5:0.#} {cy + sy * q * .5:0.#} {cx + sx * round * .8:0.#} {cy + sy * q * .4:0.#} "));
        on.Shape(b.ToString(), null, "#3c1e4673", 4);
    });

    // ---- statistics

    /// <summary>What the page of statistics shows. The part "forget" is the version's own board, or null when there is nothing Hard could forget.</summary>
    public sealed record Story(Player Player, Func<string?, Spell?> SpellOf, IReadOnlyList<string>? Habits, object? Forget);

    private static string SpellName(Story s, string? id) => s.SpellOf(id)?.FullName ?? "a card that is gone";

    public static void Statistics(Paper p, Story story, int tab, Action<int> open, Action back)
    {
        var (player, stats) = (story.Player, story.Player.Stats);
        string since = $"playing since {player.SinceUtc.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}";
        p.Head(player.Name, back, Badges.Worn(player) is { } badge ? $"{badge.Name}, {since}" : since);
        if (stats.All.Duels == 0) { Nothing(p, story); return; }
        p.Tabs([("StatsMain", "Statistics", Blue), ("StatsAll", "Every number", Brown)], tab, open, 300);
        if (tab == 0) Overview(p, story, stats); else p.Scroll(Left, Top, Wide, High, on => Everything(on, story, stats), "everything");
    }

    private static void Overview(Paper p, Story story, PlayerStats s)
    {
        p.Sheet(80, 214, 1130, 236, "#ffe9a8", tape: 2, seed: 1);
        var big = new (long Count, string Word, string? Tip)[]
        {
            (s.All.Duels, s.All.Duels == 1 ? "duel" : "duels", null), (s.All.Won, "won", null), (s.All.Lost, "lost", s.All.Fled > 0 ? $"{s.All.Fled} of them by fleeing" : null),
            (s.All.Drawn, "drawn", null), (s.BestStreak, "best row of wins", null),
        };
        for (int i = 0; i < big.Length; i++)
        {
            double x = 190 + i * 228;
            p.Title(N(big[i].Count), x, 238, 88, .5, 206);
            p.Text(big[i].Word, x, 366, 26, align: .5);
            if (big[i].Tip is { } tip) p.Spot("StatsTile_" + big[i].Word, x - 104, 230, 208, 150, null, tip);
        }
        var cups = story.Player.Tournaments ?? Array.Empty<TournamentRecord>();
        string[] small = cups.Count == 0
            ? [$"{s.All.WinPercent}% wins", $"{N(s.Streak)} wins in a row now"]
            : [$"{s.All.WinPercent}% wins", $"{N(s.Streak)} wins in a row now", $"{N(cups.Count(t => t.Place == 1))} of {N(cups.Count)} tournaments won"];
        double part = 1070.0 / small.Length;
        for (int i = 0; i < small.Length; i++) p.Line(small[i], 110 + part * (i + .5), 424, 25, part - 20, align: .5);
        if (cups.Count > 0) p.Spot("StatsTile_tournaments", 110 + part * 2, 394, part, 44, null, $"With random wizards: {cups.Count(t => t is { Place: 1, RandomWizards: true })} of {cups.Count(t => t.RandomWizards)} won");

        p.Sheet(80, 490, 540, 526, Paper.White, seed: 2);
        p.Title("Your schools", 106, 508, 36);
        int row = 0;
        foreach (var (school, name, score) in EverySchool(s.BySchool))
        {
            double y = 572 + row++ * 60;
            p.Medal(school, 124, y + 14, 21);
            p.Line(name, 156, y + 22, 23, 124);
            p.Bar(290, y + 5, 220, (score.WinPercent ?? 0) / 100.0, Palette.SchoolColour(school));
            p.Text(score.WinPercent is { } won ? $"{won}%" : "none", 598, y + 23, 23, score.WinPercent is null ? Paper.Quiet : Paper.Ink, align: 1);
            p.Spot("StatsSchool_" + school, 96, y - 12, 510, 54, null, TipOf(name, score, true));
        }

        p.Sheet(660, 490, 550, 526, Paper.White, seed: 3);
        p.Title("Favourite cards", 686, 508, 36);
        var best = s.Spells.Select(c => (Spell: story.SpellOf(c.SpellId), Casts: c.Casts)).Where(c => c.Spell is not null).Take(2).ToArray();
        for (int i = 0; i < best.Length; i++)
        {
            double x = 802 + i * 264;
            p.Card(best[i].Spell!, 0, x, 744, 214);
            p.CardSpot($"StatsCard_{i}", best[i].Spell!, 0, x - 107, 584, 214, 321);
            p.Text(Many(best[i].Casts, "cast"), x, 962, 24, align: .5);
        }
        if (best.Length == 0) p.Text("No cards cast yet.", 686, 600, 24, Paper.Quiet, false);

        p.Sheet(1250, 214, 594, 802, Paper.White, tape: 1, seed: 4);
        p.Title("Records", 1280, 240, 36);
        double at = 322;
        foreach (var (what, number) in Records(story, s))
        {
            p.Text(what, 1280, at, 24, bold: false);
            p.Line(number, 1816, at, 25, 360, align: 1);
            at += 47;
        }
        if (story.Player.Duels.Count == 0) return;
        var last = story.Player.Duels[^1];
        p.Wizard(last.School, 1730, 1002, 160, "cast");
        p.Text($"Last duel: {Result(last).ToLowerInvariant()}", 1290, 910, 24);
        p.Text($"against {Against(last)}, {Many(last.Rounds, "round")}", 1290, 946, 22, bold: false, room: 350, lines: 2);
        p.Spot("StatsLast", 1280, 880, 380, 110, null, TipOf(last));
    }

    private static IEnumerable<(string What, string Number)> Records(Story story, PlayerStats s)
    {
        if (s.BiggestHit is { } hit) yield return ("Biggest hit", $"{N(hit.BiggestHit)} with {SpellName(story, hit.BiggestHitSpell)}");
        if (s.FastestWin is { } fast) yield return ("Quickest win", Many(fast.Rounds, "round"));
        yield return ("Damage done", N(s.DamageDealt));
        yield return ("Damage taken", N(s.DamageTaken));
        yield return ("Healing done", N(s.Healing));
        yield return ("Enemies brought down", N(s.Knockouts));
        yield return ("Times down", N(s.TimesDown));
        yield return ("Spells that landed", N(s.Casts));
        yield return ("Spells that fizzled", N(s.Fizzles));
        yield return ("Critical casts", N(s.Criticals));
        yield return ("Rounds played", N(s.Rounds));
    }

    private static string Result(DuelRecord d) => d.Result switch { DuelResult.Won => "Won", DuelResult.Lost => "Lost", DuelResult.Drawn => "Draw", _ => "Fled" };
    private static string Against(DuelRecord d) => d.PeopleAgainst.Count > 0 ? string.Join(", ", d.PeopleAgainst) : d.Against.Count == 1 ? Palette.SchoolName(d.Against[0]) : $"{d.Against.Count} wizards";
    private static string TipOf(DuelRecord d) => $"{d.WhenUtc.ToLocalTime().ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture)}. {d.SideSize} a side, "
        + $"{(d.Format == DuelFormat.PvE ? "PvE" : "PvP")}, against {string.Join(", ", d.Against.Select(Palette.SchoolName))}.";
    private static string TipOf(string name, Score score, bool drawn) =>
        $"{name}: {Many(score.Duels, "duel")}" + (!drawn && score.Drawn > 0 ? $", {score.Drawn} drawn" : "") + (score.Fled > 0 ? $", {score.Fled} lost by fleeing" : "");
    private static IEnumerable<(string School, string Name, Score Score)> EverySchool(IReadOnlyList<ScoreLine> played) =>
        Palette.SchoolOrder.Select(id => (id, Palette.SchoolName(id), played.FirstOrDefault(l => string.Equals(l.Id, id, StringComparison.OrdinalIgnoreCase))?.Score ?? default));

    private const int Most = 10;          // lines of a list, as in the old look
    private const double PanelWide = 436;

    /// <summary>One sheet of the page with every number: how high it is, and what draws it at a place.</summary>
    private sealed record Panel(double High, Action<Paper, double, double> Draw);

    private static double Everything(Paper p, Story story, PlayerStats s)
    {
        var all = new List<Panel>
        {
            Scores("Your schools", "#ffeede", EverySchool(s.BySchool).Append(("", "All schools", s.All))),
            Scores("Against schools", "#e4ecfa", EverySchool(s.AgainstSchool)),
            Scores("Kinds of duels", "#ffeeb8", s.ByOpponent.Select(o => ("", o.Kind switch { OpponentKind.Gentle => "Gentle computer", OpponentKind.Hard => "Hard computer", _ => "Other players" }, o.Score))
                .Concat(s.ByFormat.Select(f => ("", f.Format == DuelFormat.PvE ? "PvE" : "PvP", f.Score))).Concat(s.BySize.Select(z => ("", $"{z.Size} a side", z.Score)))),
            List("Last duels", Paper.White, "rounds", story.Player.Duels.Reverse().Take(Most).Select(d => (d.School, $"{Result(d)} against {Against(d)}", N(d.Rounds), (string?)TipOf(d), d.Result == DuelResult.Won ? Paper.Good : Paper.Ink))),
        };
        if (s.AgainstPeople.Count > 0) all.Add(Scores("Against players", "#dff4c8", s.AgainstPeople.Select(l => ("", l.Id, l.Score))));
        if (s.Spells.Count > 0) all.Add(List("Favourite cards", Paper.White, null, s.Spells.Take(Most).Select(c => (story.SpellOf(c.SpellId)?.SchoolId ?? "", SpellName(story, c.SpellId), Many(c.Casts, "cast"), (string?)null, Paper.Ink))));
        all.Add(Runs(story.Player.Runs));
        if (story.Habits is not null) all.Add(Hard(story));
        if (s.ByDeck.Count > 0) all.Add(Scores("Your decks", "#e8dcf4", s.ByDeck.Select(d => (d.School, d.Deck, d.Score)), drawn: false));
        if (s.WithPeople.Count > 0) all.Add(Scores("Together with", "#dff4c8", s.WithPeople.Select(l => ("", l.Id, l.Score))));

        // Each sheet goes where the page is still the shortest.
        var foot = new double[] { 12, 12, 12, 12 };
        foreach (var panel in all)
        {
            int c = Array.IndexOf(foot, foot.Min());
            panel.Draw(p, 6 + c * (PanelWide + 10), foot[c]);
            foot[c] += panel.High + 16;
        }
        return Math.Max(High, foot.Max() + 6);
    }

    private static void Stripe(Paper p, double x, double y, double w) => p.Draw(on => PaperLook.Box(on, x, y, w, 38, 6, "#3c1e4614"));

    private static Panel Scores(string heading, string colour, IEnumerable<(string School, string Name, Score Score)> lines, bool drawn = true)
    {
        var rows = lines.Take(Most + 1).ToArray();
        double high = 106 + rows.Length * 38;
        return new(high, (p, x, y) =>
        {
            p.Sheet(x, y, PanelWide, high, colour, line: 3.6, lift: 6);
            p.Title(heading, x + 22, y + 14, 32, room: PanelWide - 44);
            double[] right = drawn ? [210, 272, 340, 414] : [282, 340, 0, 414];
            string[] names = ["Won", "Lost", "Drawn", "Wins"];
            for (int i = 0; i < 4; i++) if (right[i] > 0) p.Text(names[i], x + right[i], y + 80, 18, bold: false, align: 1);
            for (int i = 0; i < rows.Length; i++)
            {
                var (school, name, score) = rows[i];
                double line = y + 90 + i * 38;
                if (i % 2 == 0) Stripe(p, x + 14, line, PanelWide - 28);
                if (school.Length > 0) p.Medal(school, x + 36, line + 19, 14);
                double from = school.Length > 0 ? 58 : 24;
                p.Line(name, x + from, line + 26, 20, right[0] - from - 34);
                string[] cells = [N(score.Won), N(score.Lost), N(score.Drawn), score.WinPercent is { } w ? $"{w}%" : ""];
                for (int c = 0; c < 4; c++) if (right[c] > 0) p.Line(cells[c], x + right[c], line + 26, 20, 60, align: 1);
                p.Spot($"Score_{heading}_{i}", x + 14, line, PanelWide - 28, 38, null, TipOf(name, score, drawn));
            }
        });
    }

    private static Panel List(string heading, string colour, string? over, IEnumerable<(string School, string Name, string Right, string? Tip, string Ink)> lines)
    {
        var rows = lines.ToArray();
        double high = 92 + rows.Length * 38;
        return new(high, (p, x, y) =>
        {
            p.Sheet(x, y, PanelWide, high, colour, line: 3.6, lift: 6);
            p.Title(heading, x + 22, y + 14, 32, room: PanelWide - 120);
            if (over is not null) p.Text(over, x + 414, y + 62, 18, bold: false, align: 1);
            for (int i = 0; i < rows.Length; i++)
            {
                var (school, name, right, tip, ink) = rows[i];
                double line = y + 74 + i * 38;
                if (school.Length > 0) p.Medal(school, x + 36, line + 19, 14);
                p.Line(name, x + (school.Length > 0 ? 58 : 24), line + 26, 20, right.Length > 4 ? 250 : 310, ink);
                p.Text(right, x + 414, line + 26, 20, bold: false, align: 1);
                if (tip is not null) p.Spot($"List_{heading}_{i}", x + 14, line, PanelWide - 28, 38, null, tip);
            }
        });
    }

    /// <summary>What the finished runs, alone or with others, add up to.</summary>
    private static Panel Runs(IReadOnlyList<RunRecord>? runs)
    {
        var s = RunHistoryStats.Of(runs);
        var rows = new List<(string School, string Name, string Right, string? Tip, string Ink)>();
        if (s.Runs == 0) rows.Add(("", "No runs yet.", "", null, Paper.Ink));
        else
        {
            foreach (var (what, n) in new[] { ("Runs finished", s.Runs), ("Runs cleared", s.Cleared), ("Best floor", s.BestFloor), ("Best level", s.BestLevel) }) rows.Add(("", what, N(n), null, Paper.Ink));
            foreach (var one in s.Schools.Take(Most)) rows.Add((one.School, Palette.SchoolName(one.School), $"{Many(one.Runs, "run")}, {one.Cleared} cleared", null, Paper.Ink));
        }
        return List("Roguelike", "#d8f0dc", null, rows);
    }

    private static Panel Hard(Story story)
    {
        double high = 170 + story.Habits!.Sum(l => 27.0 * (l.Length / 38 + 1) + 6);
        return new(high, (p, x, y) =>
        {
            p.Sheet(x, y, PanelWide, high, "#ffd8d0", line: 3.6, lift: 6);
            p.Title(HabitWords.Heading, x + 22, y + 20, 23, room: PanelWide - 44);
            double at = y + 78;
            foreach (string line in story.Habits!) at = p.Text(line, x + 24, at, 20, bold: false, room: PanelWide - 48) + 6;
            p.Wizard("death", x + 366, y + high - 14, 112, "cast");
            if (story.Forget is not null) p.Put(story.Forget, x + 22, y + high - 78);
        });
    }

    /// <summary>No duels yet; runs are no duels, so those are there all the same.</summary>
    private static void Nothing(Paper p, Story story)
    {
        p.Sheet(80, 150, 1130, 866, "#d6e6fb", tape: 1, seed: 5, line: 4);
        p.Title("Statistics", 130, 200, 64);
        p.Text("No duels yet. Your first one shows up here as soon as it is over.", 134, 340, 34, bold: false, room: 1000);
        Empty(p, 134, 520, 440, 300);
        p.Wizard("fire", 900, 960, 440, "cast");
        double y = 150;
        foreach (var panel in story.Habits is null ? new[] { Runs(story.Player.Runs) } : [Runs(story.Player.Runs), Hard(story)])
        {
            panel.Draw(p, 1330, y);
            y += panel.High + 24;
        }
    }

    // ---- badges

    /// <summary>What a click on the page of badges does.</summary>
    /// <param name="Wear">The id of the badge, or null for none.</param>
    /// <param name="Trim">A school and the id of its edge, or null for none.</param>
    public sealed record BadgeClicks(Action<int> Open, Action Back, Action<string?> Wear, Action<string, string?> Trim, Action<double> Moved, string Rules, Func<PlateLook, string> Unlocks);

    public static void BadgesOf(Paper p, Player player, int tab, double at, BadgeClicks go)
    {
        var earned = Badges.EarnedBy(player).Select(b => b.Id).ToHashSet();
        p.Head("Badges", go.Back, tab == 0 ? $"{earned.Count} of {Badges.All.Count} badges" : $"{Badges.Looks.Count(l => Has(player, l))} of {Badges.Looks.Count} edges");
        p.Tabs([("BadgesMain", "Badges", Brown), ("BadgesEdges", "Edges", Blue)], tab, go.Open, 300);
        if (tab == 0) p.Scroll(Left, Top, Wide, High, on => Stickers(on, player, earned, go), at, go.Moved);
        else Edges(p, player, go);
    }

    private const double CellWide = 336, CellHigh = 268, CellStep = 356;

    private static double Stickers(Paper p, Player player, HashSet<string> earned, BadgeClicks go)
    {
        var worn = Badges.Worn(player);
        p.Line((worn is null ? "You wear no badge. Pick one you have." : $"You wear: {worn.Name}.") + " The one you wear shows under your name in every duel, for everybody.", 24, 38, 23, 1750);
        double y = 16 + p.Text(go.Rules, 24, 70, 20, Paper.Quiet, false, room: 1750);
        IReadOnlyList<Badge> Of(string start) => Badges.All.Where(b => b.Id.StartsWith(start, StringComparison.Ordinal)).ToArray();

        // The ranks fill a row and a half: the tournaments stand beside the rest of them.
        var rank = Of("rank.");
        Section("Rank", rank, 0, gap: 78);
        int left = rank.Count % 5;
        var cups = Of("tournament.");
        if (left > 0 && left + cups.Count <= 5) { y -= CellHigh + 78; Section("Tournaments", cups, 5 - cups.Count); } else Section("Tournaments", cups, 0);
        foreach (string school in Palette.SchoolOrder)
        {
            string name = Palette.SchoolName(school), colour = Palette.SchoolColour(school);
            double top = y;
            Section($"{name} streaks", Badges.All.Where(b => b.School == school).ToArray(), 0, school);
            double x = 18 + 3 * CellStep;
            p.Sheet(x, top + 52, CellStep + CellWide, CellHigh, ArtColours.Mix(colour, "#ffffff", .3), line: 3.4, lift: 5);
            p.Wizard(school, x + 130, top + 52 + CellHigh - 20, 220, "cast");
            p.Title(N(Badges.BestStreak(player, school)), x + 440, top + 92, 100, .5, 340);
            p.Text("in a row, best so far", x + 440, top + 250, 26, align: .5);
        }
        Section("Damage", Of("damage."), 0, small: $"biggest hit: {N(Badges.DamageDone(player))}");
        Section("Healing", Of("heal."), 0, small: $"biggest heal: {N(Badges.HealingDone(player))}");
        Section("Feats", Of("feat."), 0);
        Section("Roguelike", Of("rogue."), 0);
        Section("Gear sets", Of("gear."), 0);
        return y;

        void Section(string heading, IReadOnlyList<Badge> badges, int from, string? school = null, string? small = null, double gap = 26)
        {
            double x = 18 + from * CellStep;
            p.Title(heading, x + 4, y + 2, 36, ink: school is null ? null : PageLook.Heading(Palette.SchoolColour(school)) with { Halo = "#fff4da" });
            if (small is not null) p.Text(small, x + 230, y + 32, 24);
            y += 52;
            for (int i = 0; i < badges.Count; i++) Cell(p, badges[i], i, x + i % 5 * CellStep, y + i / 5 * (CellHigh + gap), earned.Contains(badges[i].Id), worn?.Id == badges[i].Id, go);
            y += (badges.Count + 4) / 5 * (CellHigh + gap) - gap + 26;
        }
    }

    private static void Cell(Paper p, Badge badge, int index, double x, double y, bool have, bool wearing, BadgeClicks go)
    {
        var (art, colour, ground) = Picture(badge, index);
        string ink = have ? Paper.Ink : "#6a5a6a";
        if (have) p.Sheet(x, y, CellWide, CellHigh, wearing ? Paper.Yellow : ground, line: wearing ? 6 : 3.4); else Empty(p, x + 4, y + 4, CellWide - 8, CellHigh - 8);
        p.Art(art, colour, x + CellWide / 2, y + 134, 210, 116, dim: !have, lighter: have ? 0 : .7);
        p.Line(badge.Name, x + CellWide / 2, y + 162, 23, CellWide - 24, ink, align: .5);
        double next = p.Text(badge.How, x + CellWide / 2, y + 188, 19, ink, false, .5, CellWide - 26, 2);
        if (badge.Look is { } id && Badges.FindLook(id) is { } look) p.Text(go.Unlocks(look), x + CellWide / 2, next, 18, have ? "#6a3a8a" : ink, false, .5, CellWide - 26, y + CellHigh - next > 34 ? 2 : 1);
        if (have) p.Button($"Wear.{badge.Id}", wearing ? "Worn" : "Wear", x + CellWide - 100, y - 14, 106, 46, () => go.Wear(wearing ? null : badge.Id), 21, wearing ? Paper.Green : Paper.Purple, tip: wearing ? "Click to take it off." : "Wear this badge under your name.");
    }

    private static readonly Dictionary<string, string[]> StreakArt = new()
    {
        ["fire"] = ["fire.cinder-strike", "fire.meteor-delivery", "fire.popcorn-volcano"], ["ice"] = ["ice.knight-on-thin-ice", "ice.glacier-ram", "ice.boreal-stag"],
        ["storm"] = ["storm.static-plume", "storm.thunder-frog", "storm.volt-heron"], ["myth"] = ["myth.snake-with-stage-fright", "myth.owl-with-opinions", "myth.twice-told-knight"],
        ["life"] = ["life.acorn-squire", "life.bear-in-a-kayak", "life.mossback-bear"], ["death"] = ["death.vampire-on-a-diet", "death.overtime-ghost", "death.ashtray-dragon"],
        ["balance"] = ["balance.bear-with-a-long-story", "balance.scalebearer-titan", "balance.weathervane-golem"],
    };
    private static readonly string[] Ranks = ["mode.duel", "rogue.duel", "rogue.pvp", "rogue.chest", "rogue.mystery", "rogue.dungeon", "rogue.boss"];
    private static readonly string[] Feats = ["fire.meteor-delivery", "rogue.boss", "life.bandages-for-everyone", "life.bat-with-a-first-aid-kit", "ice.bastion-pane", "ice.knight-on-thin-ice", "rogue.duel", "rogue.pvp", "mode.duel", "mode.career", "mode.tournament"];
    private static readonly string[] Arcs = ["rogue.campfire", "rogue.mystery", "rogue.bazaar", "rogue.dungeon", "rogue.boss", "mode.roguelike"];

    /// <summary>What is on the sticker of a badge: drawings the game has.</summary>
    private static (string Art, string Colour, string Ground) Picture(Badge badge, int index)
    {
        string At(string[] all) => all[Math.Min(index, all.Length - 1)];
        string Soft(string school) => ArtColours.Mix(Palette.SchoolColour(school), "#ffffff", .34);
        if (badge.School is { } own) return (At(StreakArt[own]), Palette.SchoolColour(own), Soft(own));
        string kind = badge.Id.Split('.')[0];
        if (kind == "gear" && Palette.SchoolOrder.FirstOrDefault(s => badge.Id.StartsWith($"gear.{s}.", StringComparison.Ordinal)) is { } school)
            return ($"gear.{new[] { "hat", "robe", "boots", "wand" }[index % 4]}.{school}", Palette.SchoolColour(school), Soft(school));
        string[] grounds = ["#ffd9a0", "#c8e4f4", "#ffe9a8", "#d8f0dc", "#e8dcf4"];
        string name = kind switch
        {
            "rank" => At(Ranks), "tournament" => index == 0 ? "mode.tournament" : "mode.bosses", "feat" => At(Feats), "rogue" => At(Arcs),
            "damage" => StreakArt[Palette.SchoolOrder[index % 7]][1], _ => StreakArt["life"][index % 3],
        };
        string coloured = name.Split('.')[0] is var first && StreakArt.ContainsKey(first) ? Palette.SchoolColour(first) : "#c8553d";
        return (name, coloured, kind == "tournament" ? "#f4c8c8" : grounds[index % grounds.Length]);
    }

    private static bool Has(Player player, PlateLook look) => Palette.SchoolOrder.Any(s => Badges.LooksFor(player, s).Any(l => l.Id == look.Id));

    private const string PlatePath = "M6 7 L30 2 L58 6 L92 1 L130 5 L170 0 L204 4 L232 1 L230 22 L235 40 L229 58 L233 84 L198 80 L160 86 L120 81 L84 87 L44 82 L3 86 L7 62 L1 44 L8 26 Z";

    private static void Plate(Paper p, Player player, PlateLook look, double x, double y, bool have) => p.Draw(on =>
    {
        on.Push(x, y, .94, 0, have ? 1 : .4);
        on.Shape(PlatePath, "#fff3d6>#f3dcae");
        foreach (var (wide, ink) in new[] { (12.0, Paper.Ink), (7.6, look.Edge), (2.8, look.Shine) }) if (ink is not null) on.Shape(PlatePath, null, ink, wide);
        double size = Math.Min(26, 26 * 190 / Math.Max(1, on.Wide(player.Name, 26)));
        on.Words(player.Name, 20, 14 + (26 - size) / 2, size, Inked.Title, 0);
        PaperLook.Bar(on, 18, 52, 198, 22, 1, "#d8432a");
        on.Pop();
    });

    private static void Edges(Paper p, Player player, BadgeClicks go)
    {
        p.Title("Edges for your name plate", 80, 206, 46);
        p.Text("Some badges bring an edge. Everybody sees it on your plate in every duel. Pick one for each school.", 84, 284, 23, bold: false);
        for (int i = 0; i < Badges.Looks.Count; i++)
        {
            var look = Badges.Looks[i];
            bool have = Has(player, look);
            double x = 90 + i % 4 * 278, y = 312 + i / 4 * 142;
            Plate(p, player, look, x + 14, y, have);
            p.Line(look.Name, x + 125, y + 108, 21, 260, have ? Paper.Ink : "#6a5a6a", align: .5);
            if (Badges.All.FirstOrDefault(b => b.Look == look.Id) is { } badge) p.Spot($"Edge.{look.Id}", x, y, 260, 116, null, $"{badge.Name}: {badge.How}\n{go.Unlocks(look)}");
        }

        p.Sheet(1220, 206, 624, 826, "#fff0d8", tape: 1, line: 4, seed: 3);
        p.Title("Worn by", 1250, 226, 40);
        for (int i = 0; i < Palette.SchoolOrder.Count; i++)
        {
            string school = Palette.SchoolOrder[i];
            double y = 296 + i * 102;
            var open = Badges.LooksFor(player, school);
            var now = Badges.WornLook(player, school);
            // The edges this school can wear in their order, with "no edge" in front; - and + go round.
            var ring = new PlateLook?[] { null }.Concat(open).ToArray();
            int at = Array.FindIndex(ring, l => l?.Id == now?.Id);
            var (before, after) = (ring[(at + ring.Length - 1) % ring.Length], ring[(at + 1) % ring.Length]);
            string IdOf(PlateLook? l) => $"Trim.{school}.{l?.Id ?? "plain"}";
            string? none = open.Count == 0 ? "No edges yet for this school. Some badges bring one." : null;
            p.Medal(school, 1276, y + 42, 28);
            p.Line(Palette.SchoolName(school), 1320, y + 50, 25, 124);
            p.Button(IdOf(null), now?.Name ?? "No edge", 1450, y + 8, 240, 68, () => go.Trim(school, null), 26, now is null ? "#8a6a7a" : ArtColours.Mix(now.Edge, "#4a1a3a", .55),
                now is null ? none ?? "This school wears no edge. Pick one with + or -." : null, "Click to take it off.");
            p.Button(IdOf(before), "-", 1700, y + 12, 54, 60, () => go.Trim(school, before?.Id), 28, Paper.Purple, none, before?.Name ?? "No edge");
            p.Button(IdOf(after), "+", 1764, y + 12, 54, 60, () => go.Trim(school, after?.Id), 28, Paper.Purple, none, after?.Name ?? "No edge");
        }
    }
}
