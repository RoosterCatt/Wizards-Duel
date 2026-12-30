using System.Globalization;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>One of the boards under the end of a duel. <paramref name="Off"/>: it can not be pressed.</summary>
internal sealed record EndBoard(string Id, string Text, string Colour, Action Click, bool Off = false, string? Tip = null);

/// <summary>The end of a duel, the saved duels, and what the signs on the cards mean (drawings: Battle 04, Rest 06 and 07, Page 12, Page 02).</summary>
internal static class EndPages
{
    /// <summary>The part of the page the ring keeps while the report is open.</summary>
    public const double RingBesideReport = 1250;

    /// <param name="Lines">Under the result: the rounds, then a note.</param>
    /// <param name="Won">1 = your side won, -1 = it lost, 0 = neither.</param>
    /// <param name="Report">The report when it is open.</param>
    /// <param name="Hit">The card of a hit, by its id.</param>
    internal sealed record End(string Headline, IReadOnlyList<string> Lines, int Won, IReadOnlyList<WizardView> Wizards, BattleReport? Report, Func<string, Spell?> Hit, int Level, IReadOnlyList<EndBoard> Boards);

    private static string N(int number) => number.ToString("N0", CultureInfo.InvariantCulture);

    public static void Over(Paper p, End e)
    {
        double middle = e.Report is null ? Paper.W / 2 : RingBesideReport / 2 + 10, room = e.Report is null ? 1800 : 1190;
        if (e.Won > 0) p.Confetti(middle, 420, room * .7, 560, 60);
        p.Title(e.Headline, middle, 30, 104, .5, room);
        double y = 160;
        foreach (string line in e.Lines)
        {
            double wide = Math.Min(room, 90 + line.Length * 13.5);
            p.Sheet(middle - wide / 2, y, wide, 48, e.Won < 0 ? "#ffd8d0" : "#ffd768", line: 3, lift: 5);
            p.Line(line, middle, y + 33, 26, wide - 40, align: .5);
            y += 56;
        }
        if (e.Report is { } report) Report(p, report, e);
        else
        {
            Side(p, "Your side", e.Wizards.Where(w => w.Seat.Team == 0), 36);
            Side(p, "Other side", e.Wizards.Where(w => w.Seat.Team == 1), 1534);
        }

        double Wide(EndBoard b) => 70 + b.Text.Length * 15.5;
        double all = e.Boards.Sum(Wide) + (e.Boards.Count - 1) * 14, k = Math.Min(1, room / all), x = middle - all * k / 2;
        foreach (var b in e.Boards)
        {
            p.Button(b.Id, b.Text, x, 968, Wide(b) * k, 78, b.Click, 33 * k, b.Colour, b.Off ? b.Text + "." : null, b.Tip);
            x += (Wide(b) + 14) * k;
        }
    }

    private static void Side(Paper p, string heading, IEnumerable<WizardView> wizards, double x)
    {
        var all = wizards.OrderBy(w => w.Seat.Position).ToArray();
        double step = Math.Min(88, 560.0 / Math.Max(1, all.Length)), high = 96 + all.Length * step, y = 330 - Math.Max(0, high - 420) * .3;
        p.Sheet(x, y, 350, high, line: 4, lift: 10);
        p.Title(heading, x + 24, y + 22, 40, room: 300);
        for (int i = 0; i < all.Length; i++)
        {
            var w = all[i];
            double top = y + 80 + i * step, h = step - 8, k = Math.Min(1, h / 80);
            p.Row(x + 16, top, 318, h);
            p.Medal(w.OwnSchoolId, x + 50, top + h / 2, 24 * k);
            p.Line(w.Name, x + 84, top + h * (w.Badge is null ? .45 : .35), (w.Badge is null ? 23 : 21) * Math.Sqrt(k), 236);
            if (w.Badge is { } badge) p.Line(badge, x + 84, top + h * .6, 17 * Math.Sqrt(k), 236, PagePieces.BadgeInk);
            p.Line(w.IsDefeated ? "Down" : "Still standing", x + 84, top + h * (w.Badge is null ? .82 : .86), (w.Badge is null ? 18 : 17) * Math.Sqrt(k), 236, w.IsDefeated ? Paper.Bad : Paper.Quiet, bold: false);
        }
    }

    private static void Report(Paper p, BattleReport report, End e)
    {
        const double x = 1270, w = 616;
        var all = report.Wizards.OrderBy(r => r.Seat.Team).ThenBy(r => r.Seat.Position).ToArray();
        p.Page(x, 112, w, 830, tape: 2, ruled: 44, top: 120);
        p.Spot("BattleReport", x, 112, w, 830, null);
        p.Title("Battle report", x + w / 2, 142, 46, .5);
        var best = report.MostDamage is { } top ? all.FirstOrDefault(r => r.Seat == top) : null;
        if (best is not null) p.Line($"{best.Name} did the most damage: {N(best.DamageDealt)}.", x + w / 2, 226, 22, w - 50, bold: false, align: .5);
        string[] heads = ["Dealt", "Taken", "Healed", "Casts", "KOs"];
        double[] at = [x + 292, x + 368, x + 442, x + 510, x + 566];
        for (int c = 0; c < heads.Length; c++) p.Line(heads[c], at[c], 266, 18, 76, bold: false, align: .5);

        double Rows(Paper on, double left, double from, double wide)
        {
            foreach (var r in all)
            {
                bool first = r == best;
                on.Row(left, from, wide, 74, first);
                on.Medal(r.SchoolId, left + 28, from + 28, 19);
                string? badge = e.Wizards.FirstOrDefault(q => q.Seat == r.Seat)?.Badge;
                on.Line(r.Name, left + 54, from + (badge is null ? 34 : 27), 21, 166, r.IsPlayer ? "#1d5f8f" : Paper.Ink);
                if (badge is not null) on.Line(badge, left + 54, from + 46, 15, 166, PagePieces.BadgeInk);
                string hit = r.BiggestHit > 0 ? $"Biggest hit {N(r.BiggestHit)}, {r.BiggestHitSpellName ?? r.BiggestHitSpell}" : "No hit";
                on.Line((r.Down ? "Down. " : "") + hit, left + 54, from + (badge is null ? 61 : 65), badge is null ? 17 : 16, wide - 74, r.Down ? Paper.Bad : Paper.Quiet, bold: false);
                int[] numbers = [r.DamageDealt, r.DamageTaken, r.Healing, r.Casts, r.Knockouts];
                for (int c = 0; c < numbers.Length; c++) on.Line(N(numbers[c]), at[c] - x - 18 + left, from + 34, 21, 74, bold: c == 0, align: .5);
                from += 80;
            }
            return from;
        }

        if (all.Length > 8) { p.Scroll(x + 18, 280, w - 24, 646, on => Rows(on, 0, 0, w - 52), "report"); return; }
        double below = Rows(p, x + 18, 280, w - 36);
        if (all.Length > 4 || all.MaxBy(r => r.BiggestHit) is not { BiggestHit: > 0 } hitter) return;
        p.Title("Biggest hit", x + 28, below + 16, 36);
        var card = hitter.BiggestHitSpell is { } id ? e.Hit(id) : null;
        double high = Math.Min(250, 920 - below - 66);
        if (card is not null) p.Card(card, e.Level, x + 40 + high / 3, below + 62 + high / 2, high / 1.5);
        p.Title(N(hitter.BiggestHit), x + 400, below + 84, 84, .5, 330);
        p.Text($"{hitter.BiggestHitSpellName ?? hitter.BiggestHitSpell}, by {hitter.Name}", x + 400, below + 208, 21, align: .5, room: 340, lines: 2);
    }

    // ---- the saved duels

    /// <param name="Broken">Why it can not be read, or null.</param>
    internal sealed record Saved(string Title, string About, SeatPlan? Own, SeatPlan? Other, Action? Watch, Action Delete, bool Broken);

    /// <summary>The two that stand for the duel: who it is seen from, and the first of the other side.</summary>
    public static Saved Of(Replay? replay, string file, string about, Action<Replay> watch, Action delete)
    {
        if (replay is null) return new Saved(file, about, null, null, null, delete, true);
        var (plan, from) = (replay.WholePlan, replay.ViewFrom);
        var (own, other) = from.Team == 0 ? (plan.SideA, plan.SideB) : (plan.SideB, plan.SideA);
        return new Saved(replay.Title, about, own.ElementAtOrDefault(from.Position) ?? own.FirstOrDefault(), other.FirstOrDefault(), () => watch(replay), delete, false);
    }

    public static void Replays(Paper p, IReadOnlyList<Saved> all, Action back, double at, Action<double> moved)
    {
        p.Head("Replays", back, all.Count == 0 ? null : $"{all.Count} saved");
        if (all.Count == 0)
        {
            p.Sheet(460, 300, 1000, 380, "#fff6c8", tape: 2, ruled: 48, line: 4, lift: 12);
            p.Title("No replays yet", 520, 350, 60);
            p.Text("At the end of a duel, Save replay keeps it here. A duel you watched in a lobby can be saved from the lobby's news.", 524, 480, 27, room: 860);
            return;
        }
        p.Page(36, 120, 1848, 928);
        p.Scroll(68, 148, 1802, 876, on =>
        {
            for (int i = 0; i < all.Count; i++)
            {
                var one = all[i];
                double y = 6 + i * 162;
                on.Sheet(6, y, 1756, 148, one.Broken ? "#ffd8d0" : i % 2 == 0 ? "#e4f4d8" : Paper.Sky, seed: i, line: 3.6);
                if (one.Broken) on.Title("?", 190, y + 34, 80, .5);
                else
                {
                    Figure(on, one.Own, 104, y + 138, false);
                    on.Title("vs", 192, y + 52, 40, .5);
                    Figure(on, one.Other, 284, y + 138, true);
                }
                on.Text(one.Title, 390, y + (one.Title.Length > 60 ? 44 : 60), 28, room: 860, lines: 2);
                on.Text(one.About, 390, y + (one.Title.Length > 60 ? 116 : 100), 22, one.Broken ? Paper.Bad : Paper.Ink, bold: false, room: 860, lines: one.Title.Length > 60 ? 1 : 2);
                if (one.Watch is { } watch) on.Button($"WatchReplay{i}", "Watch", 1290, y + 32, 230, 84, watch, 42);
                on.Button($"DeleteReplay{i}", "Delete", 1540, y + 40, 180, 68, one.Delete, 30, Paper.Purple);
            }
            return all.Count * 162 + 12;
        }, at, moved);
    }

    private static void Figure(Paper p, SeatPlan? who, double x, double foot, bool left)
    {
        string? drawing = who?.Character is { } c ? new[] { RunFoes.DrawingOf(c, null), c, c.Replace(".challenge", "", StringComparison.Ordinal) }.FirstOrDefault(ArtBook.Game.Has) : null;
        if (drawing is not null) p.Art(drawing, Palette.SchoolColour(who!.School), x, foot, 150, 124, flip: left);
        else if (who?.School is { } school) p.Wizard(school, x, foot, 126, left: left);
        else p.Title("?", x, foot - 96, 80, .5);
    }

    // ---- what the signs mean

    /// <param name="examples">Signs read together, and what they say.</param>
    /// <param name="signs">Such a line of signs and words, as a part of the version.</param>
    public static void Signs(Paper p, IReadOnlyList<(string Short, string Words)> examples, Func<string, object> signs, Action close)
    {
        p.Page(36, 30, 1848, 1020, ruled: 48, top: 120);
        p.Title("What the signs on the cards mean", 80, 58, 54);
        p.Button("CloseSigns", "Close", 1660, 52, 180, 70, close, 32);
        var schools = Palette.SchoolOrder.Concat(new[] { "star", "sun", "moon", "shadow" }).ToArray();
        for (int i = 0; i < schools.Length; i++)
        {
            p.Medal(schools[i], 104 + i * 158, 172, 19);
            p.Text(Palette.SchoolName(schools[i]), 130 + i * 158, 180, 22);
        }
        int rows = (CardSigns.Legend.Count + 3) / 4;
        double step = 520.0 / rows;
        for (int i = 0; i < CardSigns.Legend.Count; i++)
        {
            var (sign, words) = CardSigns.Legend[i];
            double x = 92 + i / rows * 446, y = 240 + i % rows * step;
            p.Sign(sign, x + 16, y, 20);
            bool two = words.Length > 38;
            p.Text(words, x + 48, y + (two ? -4 : 7), 19, bold: false, room: 380, lines: 2);
        }
        p.Sheet(76, 772, 1768, 218, "#fff6c8", line: 3.4);
        int half = (examples.Count + 1) / 2;
        for (int i = 0; i < examples.Count; i++)
        {
            double x = 104 + i / half * 880, y = 788 + i % half * 49;
            p.Put(signs(examples[i].Short), x, y, scale: 1.25);
            p.Text(examples[i].Words, x + 380, y + 28, 20, bold: false, room: 460, lines: 2);
        }
        p.Text("The tooltip of a card says everything in words. Click or press Esc to go back.", 88, 1024, 20, bold: false);
    }
}
