using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>What stands round the map of a floor. The map itself is the page's own (<paramref name="Map"/> puts it there: left, top, width, height).</summary>
internal sealed record Road(Traveller Who, Action<Paper, double, double, double, double> Map, Action Backpack)
{
    /// <summary>A run with others: what they do, and who of them this player is.</summary>
    public RogueView? View { get; init; }
    public int Me { get; init; }
    /// <summary>In a race the list of the pictures takes the place of the board when it is asked for.</summary>
    public bool Pictures { get; init; }
    public Action? TogglePictures { get; init; }
}

/// <summary>The map of a floor and the boards about the others, in the new look (docs/new-look-art/source/tabs.js Tab 07; ui-rest.js Rest 17; ui-more.js, the race).</summary>
internal static class RunRoad
{
    /// <summary>How wide the map is drawn alone, and beside the board of the others.</summary>
    public const double Alone = 1370, Beside = 1132;

    private static readonly (EventKind Kind, string Means)[] Meanings =
    [
        (EventKind.Duel, "A fight"), (EventKind.PvPDuel, "A wizard"), (EventKind.Mystery, "Anything"), (EventKind.Bazaar, "Buy and sell"),
        (EventKind.Campfire, "Rest or train"), (EventKind.Treasure, "Gear"), (EventKind.Dungeon, "Three fights"), (EventKind.Boss, "End of the floor"),
    ];

    private static string Many(double n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    public static void Page(Paper p, Road r)
    {
        var (run, pack) = (r.Who.Run, r.Who.Pack);
        bool party = r.View is { Mode: not RoguelikeMode.Competitive };
        p.Head($"Floor {run.Arc}", right: party ? "Everybody votes. The road with the most votes is taken." : null);
        double wide = r.View is null ? 1420 : 1180;
        p.Page(36, 120, wide, 928, ruled: 0, colour: "#f8e4b0");
        r.Map(p, 48, 134, wide - 24, 900);
        if (r.View is { } view) { Others(p, r, view, party); return; }

        p.Page(1490, 120, 394, 928, top: 420);
        string name = Palette.SchoolName(run.School);
        p.Title($"{name} wizard", 1520, 144, 38, room: 340);
        p.Text($"Level {run.Level}, {Runs.CardsOwned(run)} cards", 1520, 224, 25, room: 336, lines: 1);
        int max = RunGear.MaxHealth(run);
        p.Text($"health {Many(run.Health)} of {Many(max)}", 1520, 262, 22, bold: false);
        p.Bar(1522, 276, 330, max <= 0 ? 0 : (double)run.Health / max, PageGrounds.Health);
        if (!run.ManaOff)
        {
            int mana = RunGear.ManaOf(run, pack), most = RunGear.MaxMana(run, pack);
            p.Text($"mana {Many(mana)} of {Many(most)}", 1520, 330, 22, bold: false);
            p.Bar(1522, 344, 330, most <= 0 ? 0 : (double)mana / most, PageGrounds.Mana);
        }
        p.Coin(1550, 416, 28);
        p.Text($"{Many(run.Gold)} gold", 1596, 426, 28, room: 256, lines: 1);
        string? why = RunPotion.WhyNot(r.Who.Held, pack);
        p.Art($"rogue.potion.{r.Who.Held.FullBottles}of{r.Who.Held.Bottles}", Palette.SchoolColour(run.School), 1688, 574, 250, 116, dim: why is not null);
        p.Text(why ?? $"Drink: {(run.ManaOff ? "health" : "health and mana")} full", 1688, 604, 20, bold: false, align: .5, room: 336, lines: 1);
        if (r.Who.Drink is { } drink) p.Spot("Potion", 1530, 456, 316, 156, why is null ? drink : null, RunWords.PotionTip(r.Who.Held, pack));
        p.Button("Backpack", "Backpack", 1520, 624, 336, 84, r.Backpack, 36);
        var next = Runs.NextNodes(run);
        p.Text(next.Count == 0 ? "The floor is done" : "Pick a place", 1520, 754, 28);
        if (next.Count > 0) p.Text(run.At is null ? "Start with one of the yellow places on the bottom row." : $"Your road leads to {Leads(next)}.", 1520, 788, 22, bold: false, room: 336, lines: 2);
        for (int i = 0; i < Meanings.Length; i++)
        {
            double left = 1546 + i % 2 * 172, foot = 878 + i / 2 * 48;
            p.Art(RunPages.DrawingOf(Meanings[i].Kind), Palette.SchoolColour(run.School), left, foot, 48, 40);
            p.Line(Meanings[i].Means, left + 30, foot - 12, 18, 112);
        }
    }

    /// <summary>"a duel, a mystery or the boss"</summary>
    private static string Leads(IReadOnlyList<MapNode> next)
    {
        var kinds = next.Select(n => n.Kind).Distinct().Select(k => k switch
        {
            EventKind.Duel => "a duel", EventKind.PvPDuel => "a PvP duel", EventKind.Mystery => "a mystery", EventKind.Bazaar => "a bazaar", EventKind.Dungeon => "a dungeon",
            EventKind.Campfire => "a campfire", EventKind.Treasure => "a chest", _ => "the boss",
        }).ToArray();
        return kinds.Length == 1 ? kinds[0] : $"{string.Join(", ", kinds[..^1])} or {kinds[^1]}";
    }

    private static void Others(Paper p, Road r, RogueView view, bool party)
    {
        const double x = 1250, w = 634;
        RunPages.Me(p, r.Who, x, 120, w);
        if (party)
        {
            p.Page(x, 334, w, 400, ruled: 0);
            p.Title("The party", x + 34, 350, 40);
            p.Button("Backpack", "Backpack", x + 384, 346, 230, 58, r.Backpack, 27);
            Party(p, view, r.Me, x + 22, 414, 590, Math.Min(76, 308.0 / Math.Max(1, view.Party.Count)));
            Pictures(p, r.Who.Run.School, x, 750, w, 298);
            return;
        }
        p.Page(x, 334, w, 714, top: 90);
        p.Title(r.Pictures ? "The pictures" : "The race", x + 34, 352, 44);
        p.Button("Backpack", "Backpack", x + 364, 350, 250, 66, r.Backpack, 30);
        if (r.Pictures) Pictures(p, r.Who.Run.School, x + 22, 430, w - 44, 470);
        else
        {
            int n = Math.Max(1, view.Scores.Count);
            double step = Math.Min(66, 390.0 / n), end = Scores(p, view, r.Me, false, x + 32, 430, 570, step, small: true);
            Boon(p, view.MyBoon, x + 32, end + 12, 570, Math.Min(130, 916 - end));
        }
        if (r.TogglePictures is { } toggle) p.Button("MapPictures", r.Pictures ? "Back to the others" : "What the pictures mean", x + 32, 944, 570, 80, toggle, 32, Paper.Blue);
    }

    /// <summary>What each picture on the map stands for.</summary>
    public static void Pictures(Paper p, string school, double x, double y, double w, double h)
    {
        p.Sheet(x, y, w, h, "#fff0b8", tape: 1, line: 4, lift: 9);
        p.Title("What the pictures mean", x + 30, y + 16, 34, room: w - 60);
        double step = (h - 80) / 4;
        for (int i = 0; i < Meanings.Length; i++)
        {
            double left = x + 62 + i % 2 * (w / 2 - 14), foot = y + 70 + (i / 2 + 1) * step - 4, size = Math.Min(70, step * 1.2);
            p.Art(RunPages.DrawingOf(Meanings[i].Kind), Palette.SchoolColour(school), left, foot, size, step - 6);
            p.Line(Meanings[i].Means, left + 48, foot - step / 2 + 11, 23, w / 2 - 110);
        }
    }

    /// <summary>The wizards of a party with what they have left.</summary>
    /// <returns>The line under the last one.</returns>
    public static double Party(Paper p, RogueView view, int me, double x, double y, double w, double step)
    {
        foreach (var m in view.Party)
        {
            double h = step - 8, mid = y + h / 2;
            p.Row(x, y, w, h, m.Id == me, m.Down || m.Left ? "#e0d8ea" : Paper.White);
            p.Medal(m.School, x + 38, mid, Math.Min(24, h * .34));
            string about = $"Level {m.Level}, {Many(m.Gold)} gold";
            if (m.Badge is { } badge)
            {
                p.Line(m.Name, x + 74, mid - h * .14, Math.Min(23, h * .36), w * .4, m.Down ? Paper.Bad : Paper.Ink);
                p.Line(badge, x + 74, mid + h * .13, Math.Min(18, h * .27), w * .4, PagePieces.BadgeInk);
                p.Line(about, x + 74, mid + h * .4, Math.Min(18, h * .27), w * .4, Paper.Quiet, false);
            }
            else
            {
                p.Line(m.Name, x + 74, mid - 4, 24, w * .4, m.Down ? Paper.Bad : Paper.Ink);
                p.Line(about, x + 74, mid + 21, 18, w * .4, Paper.Quiet, false);
            }
            double bar = x + 88 + w * .4, room = x + w - 20 - bar;
            if (m.Left || m.Down) p.Text(m.Left ? "Left: the computer plays" : "Knocked out: back after the next win", bar, mid - 2, 19, m.Down ? Paper.Bad : Paper.Quiet, room: room, lines: 2);
            else
            {
                bool mana = m.MaxMana > 0;
                Fill(m.Health, m.MaxHealth, PageGrounds.Health, mana ? mid - 24 : mid - 9);
                if (mana) Fill(m.Mana, m.MaxMana, PageGrounds.Mana, mid + 4);
                void Fill(int now, int most, string colour, double top)
                {
                    p.Bar(bar, top, room - 118, most <= 0 ? 0 : (double)now / most, colour, 20);
                    p.Line($"{Many(now)} of {Many(most)}", bar + room - 108, top + 14, 17, 108, bold: false);
                }
            }
            p.Spot($"Member_{m.Id}", x, y, w, h, null);
            y += step;
        }
        return y;
    }

    /// <summary>The scoreboard of a race, best first. While a PvP round gathers (<paramref name="gate"/>) each line says who is there.</summary>
    /// <returns>The line under the last one.</returns>
    public static double Scores(Paper p, RogueView view, int me, bool gate, double x, double y, double w, double step, bool small = false, int from = 0, int count = 99)
    {
        var ordered = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed);
        for (int i = from; i < Math.Min(ordered.Count, from + count); i++)
        {
            var (id, score) = ordered[i];
            var who = view.Party.FirstOrDefault(m => m.Id == id);
            double h = step - 8, mid = y + h / 2, size = Math.Min(36, h * .56);
            p.Row(x, y, w, h, id == me, gate && view.Waiting.Contains(id) ? "#e0d8ea" : Paper.White);
            p.Title((i + 1).ToString(), x + 34, mid - size / 2, size, .5);
            p.Medal(who?.School ?? "random", x + 82, mid, Math.Min(28, h * .32));
            string name = who?.Name ?? "Somebody";
            if (small) PagePieces.Named(p, name, who?.Badge, x + 116, mid + 9, Math.Min(25, h * .5), w - 220);
            else
            {
                PagePieces.Named(p, name, who?.Badge, x + 126, mid - 3, Math.Min(28, h * .36), w - 250);
                p.Line(RunWords.BoardLine(view, id, score, gate), x + 126, mid + h * .28, Math.Min(21, h * .26), w - 250, gate && RunWords.AtGate(view, id) ? Paper.Good : Paper.Quiet, false);
            }
            p.Title(score.Total.ToString(System.Globalization.CultureInfo.InvariantCulture), x + w - 26, mid - size * .6, size * 1.2, 1);
            p.Spot($"Score_{id}", x, y, w, h, null);
            y += step;
        }
        return y;
    }

    /// <summary>The boon that is on, or that there is none.</summary>
    public static void Boon(Paper p, Boon? boon, double x, double y, double w, double h)
    {
        bool good = boon?.Kind == BoonKind.Good;
        p.Sheet(x, y, w, h, boon is null ? Paper.White : good ? Paper.Leaf : Paper.Pink, tape: 1);
        if (boon is null) { p.Text("Your boon: none until the next PvP round.", x + 26, y + h / 2 + 8, 23, Paper.Quiet, room: w - 52, lines: 2); return; }
        p.Sign(good ? "powerpip" : "damage", x + 44, y + h / 2, 27);
        p.Line($"Your boon: {boon.Name}", x + 90, y + h * .38, 25, w - 116, good ? Paper.Good : Paper.Bad);
        p.Text($"{Boons.Describe(boon)} Until the next PvP round, in your fights.", x + 90, y + h * .38 + 28, 19, bold: false, room: w - 116, lines: h > 110 ? 2 : 1);
        p.Spot("ActiveBoon", x, y, w, h, null);
    }
}
