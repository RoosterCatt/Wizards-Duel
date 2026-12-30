using System.Globalization;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>Somebody who has played here before.</summary>
/// <param name="School">The one they play most, or null.</param>
internal sealed record KnownPlayer(string Name, string? School, string Score, bool Playing)
{
    public static KnownPlayer Of(Player p, string score, bool playing) =>
        new(p.Name, p.Duels.Where(d => Palette.IsMainSchool(d.School)).GroupBy(d => d.School).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).FirstOrDefault()?.Key, score, playing) { Badge = Badges.Worn(p)?.Name };

    /// <summary>The badge they wear, or null.</summary>
    public string? Badge { get; init; }
}

/// <summary>The first pages of the game in the new look: who is playing, the seven schools, playing with others and the lost line (docs/new-look-art/source: ui-pages.js, tabs.js, ui-rest.js).</summary>
internal static class WelcomePages
{
    private const string Pale = "#fff0c8";

    // ---- who is playing

    /// <param name="back">Null = nobody is signed in yet, so there is nowhere to go back to.</param>
    public static void SignIn(Paper p, object box, string problem, IReadOnlyList<KnownPlayer> known, Action signIn, Action<string> play, Action? back, double at, Action<double> moved)
    {
        if (back is not null) p.Head(" ", back);
        p.Title("WizardsDuel", 960, 34, 120, .5);
        p.Wizard("fire", 250, 1000, 560, "cast");
        p.Wizard("ice", 1670, 1000, 540, "cast", left: true);
        p.Page(500, 220, 920, 820, tape: 2, top: 130);
        p.Title("Who is playing?", 960, 246, 58, .5);
        p.Text("Your duels are counted for your username. Upper and lower case make no difference.", 560, 354, 25, bold: false, room: 800, lines: 2);
        p.Put(box, 556, 424, 530 / 2.0, 96 / 2.0, 2);
        p.Button("SignIn", "Sign in", 1106, 420, 260, 102, signIn, 44);
        p.Line(problem, 560, 560, 25, 800, Paper.Bad);
        if (known.Count == 0) return;
        p.Title("Played here before", 560, 584, 36);
        p.Scroll(548, 634, 850, 392, on =>
        {
            for (int i = 0; i < known.Count; i++)
            {
                var one = known[i];
                double y = 8 + i * 126;
                on.Sheet(8, y, 808, 112, one.Playing ? Paper.Yellow : Paper.White, line: one.Playing ? 5 : 3.4, lift: 5, seed: i);
                if (one.School is null) on.Medal("random", 76, y + 56, 30);
                else on.Wizard(one.School, 76, y + 104, 98);
                on.Line(one.Name, 142, y + (one.Badge is null ? 50 : 42), 30, one.Name.Length > 9 ? 268 : 380);
                if (one.Badge is { } badge) on.Line(badge, 142, y + 68, 20, one.Name.Length > 9 ? 268 : 380, PagePieces.BadgeInk);
                on.Line(one.Score, 142, y + (one.Badge is null ? 86 : 94), 23, one.Name.Length > 9 ? 268 : 380, bold: false);
                on.Spot($"Player_{one.Name}", 8, y, 808, 112, () => play(one.Name));
                double wide = one.Name.Length > 9 ? 370 : 250;
                on.Button($"PlayAs_{one.Name}", one.Playing ? "Playing" : $"Play as {one.Name}", 792 - wide, y + 20, wide, 72, () => play(one.Name), 28, one.Playing ? Paper.Chosen : Paper.Green, chosen: one.Playing);
            }
            return Math.Max(390, 8 + known.Count * 126);       // as high as its room at least, or one of the versions puts it in the middle
        }, at, moved);
    }

    // ---- the seven schools

    /// <param name="about">What a school is about.</param>
    /// <param name="lands">How often its hits land, 0 to 1.</param>
    public static void Schools(Paper p, ContentPack pack, int level, Func<string, string> about, Func<string, double> lands, Action back, Action<int> choose)
    {
        p.Head("The seven schools", back);
        p.Text("at level", 1640, 66, 26, Pale, align: 1);
        p.Button("LevelLower", "-", 1660, 24, 64, 60, () => choose(WizardLevels.Fit(level - WizardLevels.Step)), 36, whyNot: level > WizardLevels.Lowest ? null : "This is the lowest level.", tip: "A lower level");
        p.Title(level.ToString(CultureInfo.InvariantCulture), 1772, 32, 44, .5, 84);
        p.Button("LevelHigher", "+", 1820, 24, 64, 60, () => choose(WizardLevels.Fit(level + WizardLevels.Step)), 36, whyNot: level < WizardLevels.Highest ? null : "This is the highest level.", tip: "A higher level");
        p.Page(36, 120, 1848, 928);
        int most = Palette.SchoolOrder.Max(s => WizardLevels.Health(s, level));
        for (int i = 0; i < Palette.SchoolOrder.Count; i++)
        {
            string s = Palette.SchoolOrder[i], colour = Palette.SchoolColour(s);
            double x = i < 4 ? 76 + i * 446 : 90 + (i - 4) * 446, y = i < 4 ? 146 : 592;
            p.Sheet(x, y, 430, 432, PageLook.Tile(colour, false), line: 4, seed: i);
            p.Wizard(s, x + 104, y + 262, 236, "cast");
            p.Title(Palette.SchoolName(s), x + 212, y + 18, 42, room: 200);
            p.Text(about(s), x + 212, y + 104, 21, bold: false, room: 204, lines: 8);
            int health = WizardLevels.Health(s, level);
            double hit = lands(s);
            Bar("Health " + health.ToString("N0", CultureInfo.InvariantCulture), health / (double)most, 318);
            Bar($"Hits land {Math.Round(hit * 100)} in 100", hit, 362);
            p.Text(pack.Schools.FirstOrDefault(o => o.Id == s)?.Opposes is { } other ? $"Opposite school: {Palette.SchoolName(other)}" : "No opposite school", x + 24, y + 408, 22, bold: false);

            void Bar(string words, double share, double at)
            {
                p.Line(words, x + 24, y + at, 22, 210);
                p.Bar(x + 244, y + at - 16, 162, share, colour, 22);
            }
        }
        int chance = (int)Math.Round(WizardLevels.PowerPipChance(level) * 100);
        p.Sheet(1434, 600, 412, 424, "#ffe9a8", tape: 1, seed: 8);
        p.Title("Pips", 1460, 620, 42);
        p.Text($"Every wizard gets a pip each round. At level {level} it is a power pip {chance} times in 100, worth two of its own school's pips. "
            + "In PvP the side that goes second gets one extra pip at the start, to make up for going second. In PvE nobody gets it: "
            + "everybody chooses at the same time and the side that goes first casts first.", 1460, 700, 22, bold: false, room: 362, lines: 11);
    }

    // ---- playing with others

    /// <summary>Host or join; over them what went wrong and the way back into a run, when there is one.</summary>
    /// <param name="career">On the way to a friend's world: what goes there. Nobody hosts from here then.</param>
    public static void Others(Paper p, object box, string playerName, string problem, KeptPlace? place, string? career, bool busy, Action host, Action join, Action<KeptPlace> goBack, Action back)
    {
        const string wait = "Joining a lobby now.";
        string? whyNot = busy ? wait : null;
        p.Head(career is null ? "Play with others" : "Go to a friend", back, career is null ? $"You play as {playerName}." : null);
        double y = 130;
        if (problem.Length > 0)
        {
            p.Sheet(36, y - 10, 1848, 120, "#ffd0c0", line: 5, lift: 9);
            p.Sign("round", 90, y + 50, 32);
            int cut = problem.IndexOf(". ", StringComparison.Ordinal);
            if (cut < 0) p.Text(problem, 144, y + 59, 28, room: 1700, lines: 1);
            else
            {
                p.Text(problem[..(cut + 1)], 144, y + 40, 28, room: 1700, lines: 1);
                p.Text(problem[(cut + 2)..], 144, y + 78, 23, bold: false, room: 1700, lines: 1);
            }
            y += 136;
        }
        if (place is not null)
        {
            p.Sheet(36, y, 1848, 206, Paper.Sun, tape: 2, line: 4, lift: 11);
            p.Wizard("storm", 150, y + 194, 176, "cast");
            p.Title($"Your run with {place.Host}", 280, y + 24, 48, room: 960);
            p.Text(ReturnTries.Kept, 284, y + 130, 26, bold: false, room: 960, lines: 2);
            p.Button("GoBackToRun", ReturnTries.Button(place), 1270, y + 48, 580, 112, () => goBack(place), 40, whyNot: whyNot);
            y += 226;
        }
        double foot = y > 130 ? 830 : 700, high = foot - y, act = high < 420 ? 82 : 116;
        bool small = high < 420;
        if (career is null)
        {
            Half(36, 908, "Host", "#ffe0d0", "fire", "cast", false,
                small ? "The others join your lobby. You choose the rules and start the duel." : "The others join your lobby. You choose the rules and start the duel.\nWindows may ask whether WizardsDuel may use the network. Allow it for public networks too, because Hamachi counts as one.");
            p.Button("OpenLobby", "Open a lobby", 80, foot - act - 34, 520, act, host, act * .45, whyNot: whyNot);
        }
        double left = career is null ? 966 : 36, wide = career is null ? 918 : 1848;
        Half(left, wide, "Join", "#e0ecff", "ice", problem.Length > 0 ? "hit" : "stand", true,
            career is null ? "The host sees their address in the lobby. Type it here." : career + "\nYour friend opens their world with \"Friends come to me\" and sees the address there. Type it here.");
        double field = small ? 66 : 88, k = small ? 1.5 : 1.9;
        p.Put(box, left + 44, foot - act - 34 - field - 16, 520 / k, field / k, k);
        p.Button("Join", busy ? "Joining..." : "Join", left + 44, foot - act - 34, 520, act, join, act * .48, Paper.Blue, whyNot: whyNot);

        double under = foot + 22;
        p.Sheet(36, under, 1848, 1046 - under, line: 4, seed: 4);
        p.Title("With Hamachi", 76, under + (y > 130 ? 10 : 18), y > 130 ? 34 : 42);
        string[] steps =
        [
            "Everybody starts Hamachi and joins the same Hamachi network.",
            career is null ? "One of you opens a lobby and tells the others the address shown there. It starts with 25." : "One of you opens their world and tells the others the address shown there. It starts with 25.",
            "Everybody needs the same version of WizardsDuel.",
        ];
        double figure = y > 130 ? 66 : 100, line = under + (y > 130 ? 80 : 104);
        for (int i = 0; i < steps.Length; i++)
        {
            p.Title((i + 1).ToString(CultureInfo.InvariantCulture), 110 + i * 600, line, figure, .5);
            p.Text(steps[i], 162 + i * 600, line + (y > 130 ? 22 : 28), y > 130 ? 24 : 26, bold: false, room: 490, lines: 3);
        }
        if (small && career is null) p.Text("Windows may ask whether WizardsDuel may use the network. Allow it for public networks too, because Hamachi counts as one.", 76, 1032, 21, bold: false, room: 1760, lines: 1);

        void Half(double x, double w, string name, string colour, string school, string pose, bool flip, string words)
        {
            p.Sheet(x, y, w, high, colour, tape: small ? 0 : 1, line: 4, lift: 11, seed: (int)x % 7);
            p.Title(name, x + 44, y + (small ? 18 : 26), small ? 54 : 76);
            double at = y + (small ? 104 : 150);
            foreach (string part in words.Split('\n')) at = p.Text(part, x + 48, at, small ? 23 : 26, bold: false, room: w > 1000 ? 1180 : 560, lines: 4) + 8;
            p.Wizard(school, x + w - 170, y + high - 26, Math.Min(440, high - 70), pose, flip);
        }
    }

    // ---- the line is gone

    public static void LineLost(Paper p, ReturnTries tries, string status, Action comeBack, Action closed)
    {
        p.Head(tries.Title, closed);
        p.Disc(360, 840, "#7348c4", 210);
        p.Wizard("storm", 360, 846, 560, "hit");
        p.Draw(Plug);
        p.Page(860, 170, 1000, 730, tape: 2, top: 130);
        p.Title($"Your run with {tries.Place.Host}", 910, 206, 54, room: 890);
        p.Text(tries.Lead, 910, 326, 28, bold: false, room: 890, lines: 8);
        p.Text(status, 910, 640, 28, room: 890, lines: 3);
        if (!tries.IsOver) p.Button("ComeBack", "Come back", 906, 734, 540, 130, comeBack, 52, whyNot: tries.IsTrying ? "Trying now." : null);
        p.Button("LineLostMenu", "To the menu", tries.IsOver ? 906 : 1464, 734, 360, 130, closed, 38, Paper.Blue);
    }

    /// <summary>A plug that lies there and is sorry.</summary>
    private static void Plug(IBoard on)
    {
        on.Push(720, 300, .8);
        on.Shape("M-420 90 Q-300 -60 -190 60 Q-120 130 -70 10", null, Paper.Ink, 18);
        on.Shape("M34 -30 L84 -32 L84 -18 L34 -16 Z M34 24 L84 22 L84 36 L34 38 Z", "#e8d8a0", Paper.Ink, 4);
        on.Shape("M-70 -40 L30 -50 L34 56 L-66 60 Z", "#6b6f8a", Paper.Ink, 5);
        foreach (var (x, y, r) in new[] { (-36.0, -8.0, 15.0), (4, -10, 12) })
        {
            PaperLook.Disc(on, x, y, r, "#fffdf4", Paper.Ink, 3);
            PaperLook.Disc(on, x, y + 3, r * .45, Paper.Ink);
        }
        on.Shape("M-40 34 Q-18 22 8 34", null, Paper.Ink, 5);
        on.Pop();
    }
}
