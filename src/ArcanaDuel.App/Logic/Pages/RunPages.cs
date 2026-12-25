using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>The wizard of a run on a page: who, with which cards, and what a click on the bottles does (null = nothing to drink here).</summary>
internal sealed record Traveller(Run Run, ContentPack Pack, Action? Drink)
{
    /// <summary>The run a drink changes: after an opened chest or a told story it is the one the page ends with.</summary>
    public Run Held { get; init; } = Run;

    /// <summary>With others: what stands at the left of an event in the place of whoever is met.</summary>
    public Action<Paper>? Beside { get; init; }
}

/// <summary>The events of a run in the new look (docs/new-look-art/source/ui-rogue.js and ui-more.js): the place behind, whoever is met on the left, the paper on the right.
/// They only show and pass on clicks; what happens is decided by the page that calls them, as in the old look.</summary>
internal static class RunPages
{
    /// <summary>Where the paper of an event begins and how wide what is on it may be.</summary>
    public const double Left = 694, Wide = 1134;

    private static string Many(double n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Health, mana, gold, level and the bottles: at the bottom left of every page of an event.</summary>
    public static void Me(Paper p, Traveller who, double x = 36, double y = 846, double w = 560)
    {
        var (run, pack) = (who.Run, who.Pack);
        int max = RunGear.MaxHealth(run);
        p.Sheet(x, y, w, 198, line: 4);
        p.Medal(run.School, x + 56, y + 56, 34);
        p.Title($"Level {run.Level}", x + 106, y + 22, 40);
        p.Coin(x + 338, y + 46, 22);
        p.Line($"{Many(run.Gold)} gold", x + 370, y + 55, 26, w - 385);
        double bars = w - 316;
        Bar("health", run.Health, max, PageGrounds.Health, y + 104, "");
        if (!run.ManaOff) Bar("mana", RunGear.ManaOf(run, pack), RunGear.MaxMana(run, pack), PageGrounds.Mana, y + 148, " mana");
        p.Art($"rogue.potion.{who.Held.FullBottles}of{who.Held.Bottles}", Palette.SchoolColour(run.School), x + w - 62, y + 176, 116, 92, dim: who.Drink is not null && RunPotion.WhyNot(who.Held, pack) is not null);
        if (who.Drink is { } drink) p.Spot("Potion", x + w - 116, y + 84, 108, 100, RunPotion.WhyNot(who.Held, pack) is null ? drink : null, RunWords.PotionTip(who.Held, pack));

        void Bar(string _, int now, int all, string colour, double at, string after)
        {
            p.Bar(x + 30, at, bars, all <= 0 ? 0 : (double)now / all, colour);
            p.Line($"{Many(now)} of {Many(all)}{after}", x + 42 + bars, at + 17, 20, w - bars - 172);
        }
    }

    /// <summary>The page of an event up to the words over what it offers.</summary>
    /// <returns>The line under those words.</returns>
    public static double Event(Paper p, Traveller who, string heading, string title, string? lead, string? art, string disc, double size = 54, bool wizard = false)
    {
        p.Head(heading);
        string colour = Palette.SchoolColour(who.Run.School);
        if (who.Beside is { } beside) beside(p);
        else if (art is not null || wizard)
        {
            p.Disc(316, 790, disc, 230);
            if (wizard) p.Wizard(who.Run.School, 316, 800, 520, art ?? "stand");
            else p.Art(art!, colour, 316, 806, 470, 520);
        }
        Me(p, who);
        p.Page(640, 120, 1244, 924, tape: 2, top: 150);
        p.Title(title, 690, 152, size, room: 1140);
        return lead is null ? 250 : p.Text(lead, Left, 266, 27, bold: false, room: Wide, lines: 3) - 10;
    }

    public static string KindName(EventKind kind) => kind switch
    {
        EventKind.Duel => "Duel", EventKind.PvPDuel => "PvP duel", EventKind.Mystery => "Mystery", EventKind.Bazaar => "Bazaar",
        EventKind.Dungeon => "Dungeon", EventKind.Campfire => "Campfire", EventKind.Treasure => "Chest", _ => "Boss",
    };

    public static string DrawingOf(EventKind kind) => kind switch
    {
        EventKind.Duel => "rogue.duel", EventKind.PvPDuel => "rogue.pvp", EventKind.Mystery => "rogue.mystery", EventKind.Bazaar => "rogue.bazaar",
        EventKind.Dungeon => "rogue.dungeon", EventKind.Campfire => "rogue.campfire", EventKind.Treasure => "rogue.chest", _ => "rogue.boss",
    };

    private static string DiscOf(EventKind kind) => kind switch
    {
        EventKind.Campfire => "#d8432a", EventKind.Treasure => "#e8791a", EventKind.Dungeon => "#6b6f8a", EventKind.Mystery => "#7348c4", EventKind.PvPDuel => "#3a6aa8", _ => "#8a7a9a",
    };

    private static readonly string[] Papers = [Paper.Pink, Paper.Sky, Paper.Leaf, Paper.Sun, Paper.Lilac];

    // ---- a story

    public static void Story(Paper p, Traveller who, string heading, Story story, Action<int> choose)
    {
        double y = Event(p, who, heading, story.Title, story.Intro, "rogue.mystery", "#ffcf3f", 48);
        double top = Math.Max(y + 14, 400), h = Math.Min(142, (940 - top) / story.Choices.Count - 22);
        for (int i = 0; i < story.Choices.Count; i++)
        {
            int at = i;
            double row = top + i * (h + 22);
            p.Sheet(Left, row, Wide, h, Papers[i % Papers.Length], line: 4);
            p.Title((i + 1).ToString(), Left + 56, row + h / 2 - 27, 54, .5);
            p.Text(story.Choices[i].Label, Left + 112, row + h / 2 + 11, 34, room: Wide - 220, lines: 1);
            p.Title("!", Left + Wide - 52, row + h / 2 - 26, 48, .5, ink: Inked.Red);
            p.Spot($"StoryChoice_{i}", Left, row, Wide, h, () => choose(at));
        }
        p.Text(RunWords.StorySurprise, Left, 990, 25, bold: false);
    }

    /// <summary>How the story ended: the choice that was taken, what came of it and what it gave.</summary>
    public static void Told(Paper p, Traveller who, string heading, Story story, int taken, string words, string reward, Action? go, string goId = "EventContinue", string goText = "Continue", string? whyNot = null)
    {
        Event(p, who, heading, story.Title, null, "rogue.mystery", "#ffcf3f", 48);
        for (int i = 0; i < story.Choices.Count; i++)
        {
            double row = 250 + i * 86;
            p.Row(Left, row, Wide, 74, i == taken);
            p.Text(story.Choices[i].Label, Left + 30, row + 47, 28, i == taken ? Paper.Ink : Paper.Quiet, i == taken, room: Wide - 60, lines: 1);
        }
        double y = p.Text(words, Left, 260 + story.Choices.Count * 86 + 34, 30, room: Wide, lines: 5);
        if (reward.Length > 0)
        {
            p.Sheet(Left, y, 700, 84, Paper.Leaf, line: 4);
            p.Sign("powerpip", Left + 46, y + 42, 25);
            p.Line($"Reward: {reward}", Left + 90, y + 52, 28, 590);
            p.Spot("StoryReward", Left, y, 700, 84, null);
        }
        if (go is not null) p.Button(goId, goText, Left, 916, 520, 104, go, 46, whyNot: whyNot);
    }

    // ---- a pack: which kind

    /// <summary>The kinds of pack as packs that can be taken.</summary>
    public static void PackKinds(Paper p, IReadOnlyList<PackKindOption> options, Func<string, string> id, Action<string> choose, double x, double y, double w, double h, string? chosen = null)
    {
        int rows = options.Count > 5 && (w - (options.Count - 1) * 10) / options.Count < 100 ? 2 : 1, per = (options.Count + rows - 1) / rows;
        double gap = options.Count > 5 ? 10 : 16, one = Math.Min(250, (w - (per - 1) * gap) / per), high = Math.Min(one * 1.5, (h - (rows - 1) * gap) / rows);
        for (int i = 0; i < options.Count; i++)
        {
            var o = options[i];
            bool school = Spell.SevenSchools.Contains(o.Kind, StringComparer.OrdinalIgnoreCase);
            Pack(p, o.Name, school ? o.Kind : null, x + i % per * (one + gap), y + i / per * (high + gap), one, high, o.Kind == chosen);
            p.Spot(id(o.Kind), x + i % per * (one + gap), y + i / per * (high + gap), one, high, () => choose(o.Kind));
        }
    }

    /// <summary>A pack of cards in the colour of its school: foil with rays and little stars, and the sign of the school large in the middle. One that holds cards of every school has all seven round a star.</summary>
    /// <param name="name">"?": nobody knows yet what is in it.</param>
    public static void Pack(Paper p, string name, string? school, double x, double y, double w, double h, bool chosen = false)
    {
        bool every = school is null && name != "?";
        string colour = school is not null ? Palette.SchoolColour(school) : every ? name switch { "Support" => "#1f9a94", "Enchantment" => "#c2508f", _ => "#d3a013" } : "#7348c4";
        string light = ArtColours.Mix(colour, "#ffffff", .62), dark = ArtColours.Mix(colour, "#2a1230", .62);
        double k = Math.Min(w / 250, h / 375), strip = 30 * k, a = w / 2, b = h / 2, line = Math.Max(1.6, 4 * k);
        double cy = name.Length > 0 && name != "?" ? -h * .07 : 0, r = Math.Min(w * .29, h * .21);
        p.Draw(on =>
        {
            static string N(FormattableString text) => FormattableString.Invariant(text);
            on.Push(x + a, y + b);
            // The wrapper: teeth where it was pressed shut, a little fuller in the middle.
            string Edge()
            {
                var s = new System.Text.StringBuilder(N($"M{-a} {-b + 7 * k} "));
                for (int i = 0; i <= 16; i++) s.Append(N($"L{-a + w * i / 16:0.#} {(i % 2 == 0 ? -b + 7 * k : -b):0.#} "));
                s.Append(N($"Q{a + 4 * k} 0 {a} {b - 7 * k} "));
                for (int i = 16; i >= 0; i--) s.Append(N($"L{-a + w * i / 16:0.#} {(i % 2 == 0 ? b - 7 * k : b):0.#} "));
                return s.Append(N($"Q{-a - 4 * k} 0 {-a} {-b + 7 * k} Z")).ToString();
            }
            on.Push(7 * k + 1, 9 * k + 1); on.Shape(Edge(), "#1a081c60"); on.Pop();
            on.Shape(Edge(), null, chosen ? "#ffcf3f" : ArtColours.Halo, chosen ? 16 * k + 5 : 9 * k + 3);
            on.Shape(Edge(), $"{light}>{dark}", Paper.Ink, line);
            // Rays from the sign to the edges.
            double top = -b + strip, bottom = b - strip, side = a - 5 * k;
            (double X, double Y) Out(double angle)
            {
                double dx = Math.Cos(angle), dy = Math.Sin(angle);
                double far = Math.Min(dx == 0 ? 1e9 : (dx > 0 ? side : -side) / dx, dy == 0 ? 1e9 : ((dy > 0 ? bottom : top) - cy) / dy);
                return (dx * far, cy + dy * far);
            }
            for (int i = 0; i < 14; i++)
            {
                double from = (i + .12) * Math.Tau / 14, to = (i + .55) * Math.Tau / 14;
                var (x1, y1) = Out(from); var (x2, y2) = Out(to);
                on.Shape(N($"M0 {cy:0.#} L{x1:0.#} {y1:0.#} L{x2:0.#} {y2:0.#} Z"), "#ffffff2c");
            }
            // The two strips that hold it shut.
            foreach (int end in new[] { -1, 1 })
            {
                double inner = end < 0 ? top : bottom, outer = end < 0 ? -b + 9 * k : b - 9 * k;
                on.Shape(N($"M{-side} {inner:0.#} L{side} {inner:0.#}"), null, Paper.Ink, line * .7);
                for (int i = 1; i < 16; i++) on.Shape(N($"M{-a + w * i / 16:0.#} {inner - end * -3 * k:0.#} L{-a + w * i / 16:0.#} {outer:0.#}"), null, "#2a123050", Math.Max(1, 2.4 * k));
            }
            // A thin frame, and stars that did not find a place in the sky.
            double fx = a - 17 * k, ft = top + 13 * k, fb = bottom - 13 * k, c = 20 * k;
            on.Shape(N($"M{-fx + c} {ft} L{fx - c} {ft} Q{fx - c} {ft + c} {fx} {ft + c} L{fx} {fb - c} Q{fx - c} {fb - c} {fx - c} {fb} L{-fx + c} {fb} Q{-fx + c} {fb - c} {-fx} {fb - c} L{-fx} {ft + c} Q{-fx + c} {ft + c} {-fx + c} {ft} Z"), null, "#fff4dab0", Math.Max(1.2, 3 * k));
            void Star(double sx, double sy, double z, string fill) =>
                on.Shape(N($"M{sx} {sy - z} Q{sx + z * .16} {sy - z * .16} {sx + z} {sy} Q{sx + z * .16} {sy + z * .16} {sx} {sy + z} Q{sx - z * .16} {sy + z * .16} {sx - z} {sy} Q{sx - z * .16} {sy - z * .16} {sx} {sy - z} Z"), fill, Paper.Ink, Math.Max(.8, 1.8 * k));
            Star(-fx * .66, cy - r * 1.32, 13 * k, "#fff0a0");
            Star(fx * .7, cy - r * 1.12, 9 * k, "#fffaf0");
            Star(fx * .3, cy - r * 1.58, 7 * k, "#fff0a0");
            Star(-fx * .74, cy + r * 1.16, 8 * k, "#fffaf0");
            Star(fx * .68, cy + r * 1.24, 12 * k, "#fff0a0");
            // The sign on its plate.
            PaperLook.Disc(on, 0, cy, r * 1.16, "#ffcf3f", Paper.Ink, line);
            PaperLook.Disc(on, 0, cy, r * 1.02, dark, Paper.Ink, line * .6);
            if (every)
            {
                for (int i = 0; i < 7; i++)
                {
                    double angle = i * Math.Tau / 7 - Math.PI / 2;
                    DuelLook.Medal(on, Spell.SevenSchools[i], Math.Cos(angle) * r * .7, cy + Math.Sin(angle) * r * .7, r * .27);
                }
                Star(0, cy, r * .42, "#ffe08a");
            }
            else if (school is not null) DuelLook.Medal(on, school, 0, cy, r * .88);
            else on.Words("?", 0, cy - r * .62, r * 1.24, Inked.Gold, .5);
            // Light on the foil.
            on.Shape(N($"M{-side + 6 * k} {top + h * .3:0.#} L{-side + w * .42:0.#} {top + 3 * k:0.#} L{-side + w * .54:0.#} {top + 3 * k:0.#} L{-side + 6 * k} {top + h * .39:0.#} Z"), "#ffffff38");
            on.Pop();
        });
        if (name.Length == 0 || name == "?") return;
        double z = Math.Min(36 * k + 4, h * .13);
        p.Title(name, x + a, y + h * .765 - z * .1, z, .5, w - 40 * k);
    }

    public static void StoryPack(Paper p, Traveller who, string heading, Story story, IReadOnlyList<PackKindOption> options, Action<string> choose)
    {
        double y = Event(p, who, heading, story.Title, $"You found a pack of {RunRewards.CardCount(options.Max(o => o.Cards.Count))}. Choose its kind. You keep all of its cards.", "rogue.mystery", "#ffcf3f", 48);
        PackKinds(p, options, k => $"StoryPack_{k}", choose, Left, y + 24, Wide, 1000 - y - 24);
    }

    // ---- fights

    /// <summary>A line of the page before a fight: who stands on the own side, and against whom.</summary>
    public static double Sides(Paper p, Run run, IReadOnlyList<FightSeatInfo> mates, IReadOnlyList<FightSeatInfo> foes, double x, double y, double w, double foot, string? you = "You")
    {
        if (mates.Count > 0)
        {
            var side = (you is null ? mates : mates.Prepend(new FightSeatInfo(run.School, run.Level, you, null, null, false))).ToArray();
            p.Text("Your side", x, y + 22, 26);
            double one = Math.Min(284, (w - (side.Length - 1) * 14) / side.Length);
            for (int i = 0; i < side.Length; i++)
            {
                double left = x + i * (one + 14);
                p.Sheet(left, y + 36, one, 150, ArtColours.Mix(Palette.SchoolColour(side[i].School), "#ffffff", .3), line: 3.4, lift: 5);
                p.Wizard(side[i].School, left + 60, y + 178, 128);
                p.Line(side[i].Name ?? $"{Palette.SchoolName(side[i].School)} wizard", left + 116, y + 106, 25, one - 130);
                p.Text($"level {side[i].Level}", left + 116, y + 138, 20, bold: false);
                p.Spot(you is not null && i == 0 ? "Mate_You" : $"Mate_{i - (you is null ? 0 : 1)}", left, y + 36, one, 150, null);
            }
            y += 206;
        }
        if (mates.Count > 0) { p.Text(foes.Count == 1 ? "Your enemy" : "Your enemies", x, y + 22, 26); y += 36; }
        int rows = foes.Count > 4 ? 2 : 1, per = (foes.Count + rows - 1) / rows;
        double tile = Math.Min(foes.Count == 1 ? 364 : 420, (w - (per - 1) * 18) / per), high = Math.Min(370, (foot - y - (rows - 1) * 12) / rows);
        for (int i = 0; i < foes.Count; i++) Foe(p, foes[i], $"Foe_{i}", x + i % per * (tile + 18), y + i / per * (high + 12), tile, high);
        return y + rows * high + (rows - 1) * 12;
    }

    public static string TagOf(FightSeatInfo seat) => seat.Kind switch
    {
        RoguelikeKind.Boss => "boss", RoguelikeKind.Miniboss => "miniboss", RoguelikeKind.Elite => "elite", RoguelikeKind.Regular => "regular", _ => seat.Elite ? "elite" : "regular",
    };

    private static string NameOf(FightSeatInfo seat) => seat.Name ?? $"{Palette.SchoolName(seat.School)} wizard";
    private static string? Drawn(FightSeatInfo seat) => seat.CharacterId is { } character ? new[] { RunFoes.DrawingOf(character, seat.Looks), character }.FirstOrDefault(ArtBook.Game.Has) : null;

    private static void Foe(Paper p, FightSeatInfo seat, string id, double x, double y, double w, double h)
    {
        string tag = TagOf(seat), name = NameOf(seat);
        p.Sheet(x, y, w, h, tag switch { "elite" => "#ffd9a0", "miniboss" or "boss" => "#f0c4e4", _ => Paper.White }, line: tag == "regular" ? 3.4 : 5);
        string? drawing = Drawn(seat);
        double words = 84, room = h - words - 26;
        if (drawing is not null) p.Art(drawing, Palette.SchoolColour(seat.School), x + w / 2, y + h - words - 6, w - 40, room);
        else p.Wizard(seat.School, x + w / 2, y + h - words - 10, room);
        p.Medal(seat.School, x + 34, y + 36, 21);
        p.Line(name, x + w / 2, y + h - 50, 26, w - 26, align: .5);
        p.Line($"Level {seat.Level}, {tag}", x + w / 2, y + h - 20, 21, w - 26, bold: false, align: .5);
        p.Spot(id, x, y, w, h, null);
    }

    public static void Fight(Paper p, Traveller who, string heading, string title, string lead, EventKind kind, IReadOnlyList<FightSeatInfo> mates, IReadOnlyList<FightSeatInfo> foes, Action fight)
    {
        double y = Event(p, who, heading, title, lead, DrawingOf(kind), DiscOf(kind));
        if (mates.Count == 0 && foes.Count == 1)
        {
            // Who is met alone stands there large.
            var one = foes[0];
            string tag = TagOf(one);
            string? drawing = Drawn(one);
            double foot = 756, high = foot - y - 20;
            p.Disc(Left + 270, foot - 10, Palette.SchoolColour(one.School), 200);
            if (drawing is not null) p.Art(drawing, Palette.SchoolColour(one.School), Left + 270, foot, 520, high); else p.Wizard(one.School, Left + 270, foot, high, "cast");
            p.Spot("Foe_0", Left, y, 540, foot - y + 50, null);
            p.Sheet(Left + 580, 420, Wide - 580, 280, tag == "regular" ? Paper.White : tag == "elite" ? "#ffd9a0" : "#f0c4e4", tape: 1, line: 4);
            p.Title(NameOf(one), Left + 610, 452, 44, room: Wide - 640);
            p.Medal(one.School, Left + 646, 566, 34);
            p.Text($"Level {one.Level}", Left + 700, 560, 32);
            p.Text(tag, Left + 700, 598, 25, bold: false);
            p.Button("EventFight", kind == EventKind.PvPDuel ? "Duel" : "Fight", Left, 874, 560, 130, fight, 72);
            p.Text("Your potion can still be drunk before the fight.", 1290, 940, 22, bold: false, room: 530, lines: 2);
            return;
        }
        double end = Sides(p, who.Run, mates, foes, Left, Math.Max(y + 14, 330), Wide, 872);
        p.Button("EventFight", "Fight", Left, Math.Min(end + 28, 894), 560, 126, fight, 70);
        p.Text("Your potion can still be drunk before the fight.", 1290, Math.Min(end + 28, 894) + 70, 22, bold: false, room: 530, lines: 2);
    }

    // ---- a dungeon

    public static void Steps(Paper p, IReadOnlyList<string> names, int now, double x, double y, double w)
    {
        double one = (w - (names.Count - 1) * 16) / names.Count;
        for (int i = 0; i < names.Count; i++)
        {
            double left = x + i * (one + 16);
            p.Row(left, y, one, 78, i == now, i < now ? "#d8f4c0" : Paper.White);
            p.Title((i + 1).ToString(), left + 40, y + 19, 40, .5);
            p.Line(names[i] + (i < now ? " (won)" : ""), left + 76, y + 48, 25, one - 90, i <= now ? Paper.Ink : Paper.Quiet);
            p.Spot($"DungeonStep_{i}", left, y, one, 78, null);
        }
    }

    public static void Dungeon(Paper p, Traveller who, IReadOnlyList<string> names, int now, IReadOnlyList<FightSeatInfo> foes, string prize, Action fight)
    {
        double y = Event(p, who, "Dungeon", $"Dungeon: fight {now + 1} of {names.Count}", $"{(who.Run.ManaOff ? "Health carries" : "Health and mana carry")} on from fight to fight. The dungeon is saved only at its end: leave early and you start it again.", "rogue.dungeon", "#6b6f8a");
        Steps(p, names, now, Left, Math.Max(y + 6, 346), Wide);
        double top = Math.Max(y + 6, 346) + 98;
        bool beside = foes.Count == 1;
        double end = Sides(p, who.Run, Array.Empty<FightSeatInfo>(), foes, Left, top, Wide, 850);
        double px = beside ? Left + 386 : 1290, py = beside ? top : end + 22, pw = beside ? Wide - 386 : Left + Wide - 1290, ph = beside ? end - top : 1026 - end - 22;
        p.Sheet(px, py, pw, ph, "#fff6c8", line: 3.6);
        p.Title($"The prize for all {names.Count}", px + 30, py + 18, beside ? 38 : 26, room: pw - 60);
        if (beside)
            foreach (var (sign, line, i) in prize.TrimEnd('.').Split(". ").Select((line, i) => (i == 0 ? "" : i == 1 ? "card" : "aura", line, i)))
            {
                double at = py + 116 + i * 82;
                if (sign.Length == 0) p.Art("gearpart.deck.3", "#7348c4", px + 70, at + 30, 70, 60); else p.Sign(sign, px + 70, at, 27);
                p.Text(line, px + 116, at + 2, 25, bold: false, room: pw - 146, lines: 2);
            }
        else p.Text(prize, px + 32, py + 72, 18, bold: false, room: pw - 60, lines: 4);
        p.Button("EventFight", "Fight", Left, end + 28, 560, Math.Min(126, 1020 - end - 28), fight, 70);
    }

    // ---- gear

    /// <summary>What a piece says about itself in lines: its numbers, its room in the deck, its cards.</summary>
    public static IReadOnlyList<string> Lines(Gear piece, ContentPack pack)
    {
        var rows = GearText.Stats(piece).Select(s => $"{s.Label} {s.Text}").ToList();
        if (GearText.DeckLine(piece) is { } deck) rows.Add(deck);
        rows.AddRange(GearText.Cards(piece, pack).Select(c => $"Item card: {c}"));
        return rows;
    }

    private static string KindOf(Gear piece) => $"{GearText.SlotName(piece.Slot)}, level {piece.Level}, {(piece.SchoolOnly ? $"{Palette.SchoolName(piece.School)} only" : "any school")}";

    /// <summary>A piece of gear on a large sheet, with its button.</summary>
    public static void BigPiece(Paper p, Gear piece, ContentPack pack, Gear? worn, double x, double y, double w, double h, string id, string text, Action click, string? whyNot = null, bool on = false)
    {
        p.Sheet(x, y, w, h, on ? "#e4f8dc" : Paper.White, line: on ? 6 : 3.6, edge: Palette.TierColour(piece.Tier), lift: 9);
        bool beside = w > 480;
        double top;
        if (beside)
        {
            p.Piece(piece, x + 140, y + 202, 210, 170);
            double under = p.Text(piece.Name, x + 262, y + 78, 28, room: w - 290, lines: 3);
            p.Text(KindOf(piece), x + 262, under + 4, 21, Paper.Quiet, false, room: w - 290, lines: 2);
            top = y + 250;
        }
        else
        {
            p.Piece(piece, x + w / 2, y + 156, w - 120, 136);
            double under = p.Text(piece.Name, x + 26, y + 196, 27, room: w - 52, lines: 2);
            top = p.Text(KindOf(piece), x + 26, under, 20, Paper.Quiet, false, room: w - 52, lines: 2) + 14;
        }
        var lines = Lines(piece, pack);
        double z = beside ? 25 : 22, step = z * 1.5, room = y + h - 118 - top;
        int fit = Math.Max(1, (int)(room / step)), show = lines.Count <= fit ? lines.Count : fit - 1;
        for (int i = 0; i < show; i++) p.Line(lines[i], x + 30, top + (i + .7) * step, z, w - 60, Paper.Good);
        if (show < lines.Count) p.Text($"and {lines.Count - show} more", x + 30, top + (show + .7) * step, z - 3, Paper.Quiet, false);
        p.GearSpot($"Gear_{piece.Id}", piece, pack, worn, x, y, w, h - 100);
        p.Button(id, text, x + 28, y + h - 96, w - 56, 76, click, 38, on ? Paper.Green : Paper.Red, whyNot);
    }

    /// <summary>A piece of gear on a small sheet: the shelves of the bazaar and the prize of a dungeon.</summary>
    public static void SmallPiece(Paper p, Gear piece, ContentPack pack, Gear? worn, double x, double y, double w, double h, string id, string text, Action click, string? whyNot = null, bool on = false, string? was = null, int tape = 0)
    {
        p.Sheet(x, y, w, h, on ? "#e4f8dc" : was is not null ? Paper.Yellow : Paper.White, tape, line: on ? 6 : 3.4, edge: Palette.TierColour(piece.Tier), lift: 6);
        double foot = y + h - 16, button = Math.Min(72, h * .24), name = foot - button - 44;
        double art = Math.Min(104, name - y - 44);
        p.Piece(piece, x + 24 + art * .55, y + 16 + art, art * 1.25, art);
        double at = x + 34 + art * 1.15, room = x + w - at - 12;
        p.Line($"{GearText.SlotName(piece.Slot)}, level {piece.Level}", at, y + 40, 19, room, bold: false);
        var lines = Lines(piece, pack);
        int show = Math.Clamp((int)((name - y - 72) / 28), 1, 4);
        if (was is not null) { p.Line(was, at, y + 68, 21, room, Paper.Bad); p.Spot($"BazaarWas_{piece.Id}", at, y + 48, room, 26, null); }
        int from = was is null ? 0 : 1;
        for (int i = 0; i + from < show && i < lines.Count; i++) p.Line(lines[i], at, y + 70 + (i + from) * 28, 21, room, Paper.Good);
        int left = lines.Count - Math.Max(0, show - from);
        p.Line(piece.Name, x + 18, name + 4, 24, w - 36);
        p.Line(left > 0 ? $"and {left} more{(piece.SchoolOnly ? $", {Palette.SchoolName(piece.School)} only" : "")}" : piece.SchoolOnly ? $"{Palette.SchoolName(piece.School)} only" : "any school", x + 18, name + 30, 18, w - 36, Paper.Quiet, false);
        p.GearSpot($"Gear_{piece.Id}", piece, pack, worn, x, y, w, h - button - 16);
        p.Button(id, text, x + 16, foot - button, w - 32, button, click, button * .47, on ? Paper.Green : Paper.Red, whyNot);
    }

    /// <summary>Whether what is taken here is worn at once: two boards of which one is chosen.</summary>
    public static void Equip(Paper p, bool on, Action<bool> set, double x, double y)
    {
        p.Text("Put it on at once", x, y + 38, 25);
        p.Pick(new[] { true, false }, v => v ? "On" : "Off", v => v ? "EquipGear" : "EquipGearOff", v => v == on, v => { if (v != on) set(v); }, x + 236, y, 94, 56, 8, 24);
    }

    public static void ClosedChest(Paper p, Traveller who, string heading, string lead, int inside, Action open)
    {
        double y = Event(p, who, heading, "What does it hide?", lead, "rogue.chest", "#e8791a");
        double one = (Wide - (inside - 1) * 22) / inside, top = Math.Max(y + 20, 360);
        for (int i = 0; i < inside; i++)
        {
            p.Sheet(Left + i * (one + 22), top, one, 820 - top, Papers[(i + 3) % Papers.Length], tape: 1, line: 3.6);
            p.Title("?", Left + i * (one + 22) + one / 2, (top + 820) / 2 - 90, 180, .5);
        }
        p.Button("ChestOpen", "Open the chest", Left, 860, 700, 134, open, 62);
    }

    public static void OpenChest(Paper p, Traveller who, string heading, string lead, IReadOnlyList<Gear> pieces, Func<Gear, Gear?> worn, bool equip, Action<bool> setEquip, Action<int> take, Action? go, Func<int, string?>? whyNot = null, Func<int, bool>? taken = null)
    {
        double y = Event(p, who, heading, pieces.Count == 0 ? "Nothing but dust" : "It lets go of one piece", lead, "rogue.chest", "#e8791a");
        if (pieces.Count == 0) { if (go is not null) p.Button("EventContinue", "Continue", Left, 860, 640, 130, go, 60); return; }
        double one = (Wide - (pieces.Count - 1) * 22) / pieces.Count, top = Math.Max(y + 8, 310);
        for (int i = 0; i < pieces.Count; i++)
        {
            int at = i;
            bool mine = taken?.Invoke(i) == true;
            BigPiece(p, pieces[i], who.Pack, worn(pieces[i]), Left + i * (one + 22), top, one, 930 - top, $"ChestGear_{i}", mine ? "Taken" : "Take", () => take(at), whyNot?.Invoke(i), mine);
        }
        Equip(p, equip, setEquip, Left, 954);
    }

    // ---- the campfire

    internal sealed record FireChoice(string Id, string Name, string Does, string Gives, string Sign, string Colour, Action Click, string? WhyNot = null);

    public static void Campfire(Paper p, Traveller who, string heading, string lead, IReadOnlyList<FireChoice> choices, Action<Paper, double, double, double, double> combine)
    {
        double y = Event(p, who, heading, "Warm your slippers", lead, "rogue.campfire", "#d8432a");
        double top = y + 2, one = (Wide - (choices.Count - 1) * 20) / choices.Count, h = 720 - top;
        for (int i = 0; i < choices.Count; i++)
        {
            var c = choices[i];
            double x = Left + i * (one + 20);
            p.Sheet(x, top, one, h, Papers[i % Papers.Length], tape: 1, line: 4);
            if (c.Sign == "potion") p.Art("rogue.potion.1of1", Palette.SchoolColour(who.Run.School), x + 58, top + 104, 90, 74); else p.Sign(c.Sign, x + 58, top + 66, 34);
            p.Title(c.Name, x + 104, top + 46, 38, room: one - 124);
            double under = p.Text(c.Does, x + 28, top + 142, 22, bold: false, room: one - 52, lines: 6);
            p.Text(c.Gives, x + 28, under + 8, 22, Paper.Good, room: one - 52, lines: 3);
            p.Button(c.Id, c.Name, x + 24, top + h - 90, one - 48, 72, c.Click, 32, c.Colour, c.WhyNot);
        }
        p.Sheet(Left, 746, Wide, 276, Paper.White);
        combine(p, Left + 28, 760, Wide - 56, 250);
    }

    /// <summary>Three copies become one better card: what can be made, and where it goes.</summary>
    public static void Combine(Paper p, Run run, ContentPack pack, IReadOnlyList<Bazaar.CombineOption> options, CardDestination dest, Action<CardDestination> choose, Action<string> combine, string? note, double x, double y, double w, double h)
    {
        bool wide = w > 700;
        p.Title("Combine cards", x, y + 4, 34, room: w);
        double words = p.Text($"Free. {Bazaar.CombineCopies} copies of one card (A) become its B or C version.", x, y + 72, 20, bold: false, room: wide ? w * .42 : w, lines: 2);
        if (options.Count == 0) p.Text($"You have no {Bazaar.CombineCopies} copies yet.", wide ? x + w * .5 : x, wide ? y + 72 : words + 8, 22, Paper.Quiet, room: wide ? w * .5 : w);
        else
        {
            double left = wide ? x + w * .46 : x, room = wide ? w * .54 : w, top = wide ? y + 4 : words + 4;
            Goes(p, "CombineDest", dest, choose, wide ? x : left, wide ? words + 4 : top, wide ? w * .42 : room, 46);
            if (!wide) top += 60;
            p.Scroll(left, top, room, y + h - top - (note is { Length: > 0 } && !wide ? 40 : 0), inside =>
            {
                for (int i = 0; i < options.Count; i++)
                {
                    var up = options[i].Upgrade;
                    double row = 4 + i * 68;
                    inside.Row(4, row, room - 34, 58);
                    inside.Medal(up.SchoolId, 34, row + 29, 18);
                    inside.Line(up.FullName, 62, row + 37, 23, room - 260);
                    inside.CardSpot($"CombineCard_{up.Id}", up, run.Level, 4, row, room - 200, 58);
                    inside.Button($"Combine_{up.Id}", "Combine", room - 190, row + 5, 152, 48, () => combine(up.Id), 22);
                }
                return options.Count * 68 + 4;
            }, "combine");
        }
        if (note is { Length: > 0 }) { p.Text(note, x, y + h - (wide ? 40 : 22), 20, Paper.Good, room: wide ? w * .44 : w, lines: 2); }
    }

    /// <summary>Where cards go: the collection, the deck or the treasure cards.</summary>
    public static void Goes(Paper p, string id, CardDestination now, Action<CardDestination> choose, double x, double y, double w, double h, double letters = 21) =>
        p.Pick(new[] { CardDestination.Collection, CardDestination.MainDeck, CardDestination.Treasure }, d => d == CardDestination.MainDeck ? "Main deck" : d.ToString(), d => $"{id}_{d}", d => d == now, choose, x, y, (w - 16) / 3, h, 8, letters);

    // ---- the prize of a dungeon

    public static void Prize(Paper p, Traveller who, string heading, DungeonReward prize, string? kind, Action<string> chooseKind, CardDestination dest, Action<CardDestination> chooseDest,
        IReadOnlyList<string?> taken, Action<int, string> take, Func<Gear, Gear?> worn, bool equip, Action<bool> setEquip, IReadOnlyList<string> stays, string? whyNot, Action done, string doneId = "EventTakePrize", string doneText = "Take the prize", string? note = null, bool gone = false)
    {
        var (run, pack) = (who.Run, who.Pack);
        p.Head(heading, right: $"Level {run.Level}, {Many(run.Health)} of {Many(RunGear.MaxHealth(run))} health, {Many(run.Gold)} gold");
        p.Page(36, 120, 1848, 928, tape: 2, top: 110);
        p.Title("All of this is yours", 76, 142, 50);
        int size = prize.Packs.Count > 0 ? prize.Packs.Max(k => k.Cards.Count) : Rewards.PackSize;
        p.Text("1. Your best new spell", 76, 250, 25);
        if (prize.SchoolSpell is { } own) p.Card(own, run.Level, 206, 448, 216); else p.Text("There is none you do not have.", 76, 300, 22, Paper.Quiet, false, room: 260);
        p.Text($"2. A pack of {RunRewards.CardCount(size)}. Which kind? You keep all of them.", 400, 250, 25);
        if (prize.Packs.Count > 0)
        {
            double one = Math.Min(180, (1420 - (prize.Packs.Count - 1) * 6) / prize.Packs.Count);
            p.Pick(prize.Packs, k => k.Name, k => $"DungeonPack_{k.Kind}", k => k.Kind == kind, k => chooseKind(k.Kind), 400, 266, one, 56, 6, 22, k => !gone ? null : k.Kind == kind ? "You took this pack." : "You took another pack.");
        }
        var cards = kind is null ? Array.Empty<Spell>() : prize.Packs.FirstOrDefault(k => k.Kind == kind)?.Cards ?? (IReadOnlyList<Spell>)Array.Empty<Spell>();
        for (int i = 0; i < (kind is null ? size : cards.Count); i++)
        {
            double x = 492 + i * 192;
            if (kind is not null) { p.Card(cards[i], run.Level, x, 474, 176); continue; }
            p.Sheet(x - 86, 344, 172, 260, Paper.Lilac, line: 3.6);
            p.Title("?", x, 410, 120, .5);
        }
        p.Text("Where the cards go", 1440, 372, 25);
        foreach (var (d, i) in new[] { CardDestination.Collection, CardDestination.MainDeck, CardDestination.Treasure }.Select((d, i) => (d, i)))
            p.Pick(new[] { d }, v => v == CardDestination.MainDeck ? "Main deck" : v.ToString(), v => $"DungeonDest_{v}", v => v == dest, chooseDest, 1436, 388 + i * 60, 400, 54, 0, 25, _ => gone ? "You took the cards." : null);
        if (stays.Count > 0)
        {
            p.Text(stays.Count == 1 ? $"Stays in your collection: {stays[0]}" : $"{stays.Count} cards have no room there and stay in your collection.", 1440, 588, 19, Paper.Bad, room: 400, lines: 2);
            p.Spot("DungeonWhyNote", 1440, 568, 400, 50, null, string.Join("\n", stays));
        }
        for (int k = 0; k < prize.GearPicks.Count; k++)
        {
            var list = prize.GearPicks[k];
            if (list.Count == 0) continue;
            int pick = k;
            double wide = (1788 - (prize.GearPicks.Count - 1) * 36) / prize.GearPicks.Count, x = 66 + k * (wide + 36), one = Math.Min(284, (wide - (list.Count - 1) * 12) / list.Count);
            p.Text(taken[k] is { } t ? $"{k + 3}. You took {pack.GearById(t).Name}" : $"{k + 3}. {(k == 0 ? "Gear" : "More gear")}: take one", x + 10, 650, 25);
            for (int i = 0; i < list.Count; i++)
            {
                string id = list[i];
                bool mine = taken[k] == id;
                SmallPiece(p, pack.GearById(id), pack, worn(pack.GearById(id)), x + i * (one + 12), 668, one, 256, $"DungeonGear_{k}_{id}", mine ? "Taken" : "Take", () => take(pick, id),
                    taken[k] is null ? null : mine ? "You took this one." : "You took another piece from this list.", mine);
            }
        }
        Equip(p, equip, setEquip, 80, 956);
        p.Art($"rogue.potion.{who.Held.FullBottles}of{who.Held.Bottles}", Palette.SchoolColour(run.School), 700, 1026, 110, 84, dim: RunPotion.WhyNot(who.Held, pack) is not null);
        if (who.Drink is { } drink) p.Spot("Potion", 640, 940, 120, 92, RunPotion.WhyNot(who.Held, pack) is null ? drink : null, RunWords.PotionTip(who.Held, pack));
        if (whyNot is not null) p.Text(whyNot, 1270, note is null ? 996 : 976, 22, Paper.Bad, align: 1);
        if (note is not null) { p.Line(note, 1270, whyNot is null ? 996 : 1010, 21, 480, Paper.Quiet, align: 1); p.Spot("NodeWait", 790, 956, 480, 70, null); }
        p.Button(doneId, doneText, 1300, 940, 540, 92, done, 48, whyNot: whyNot);
    }
}
