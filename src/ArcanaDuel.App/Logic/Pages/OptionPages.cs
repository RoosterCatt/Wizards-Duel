using ArcanaDuel.Art.Look;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>The settings of the game (user, 2026-12-29) and the Sandbox options in the new look (docs/new-look-art/source/tabs.js "Sandbox options", ui-more.js "Wizard stats", ui-rest.js "The host sets these").</summary>
internal static class OptionPages
{
    public const string OnlyLook = "The host sets these. You can look, not change.";
    private static readonly (string Id, string Text, string Colour)[] TabNames = [("RulesTab", "Rules", "#d8432a"), ("StatsTab", "Wizard stats", "#3a8fcb")];

    /// <summary>Which tab is open: the settings have one more than the Sandbox options.</summary>
    public const int GameTab = -1, RulesTab = 0, StatsTab = 1;
    private const string Later = "The Sandbox options count from your next duel or run on.";

    /// <summary>The first tab of the settings: sound, speed and the helpers of a run.</summary>
    public static void Game(Paper p, SettingRows rows, Action back, Action<int> tab)
    {
        Top(p, GameTab, false, true, back, tab);
        SettingSheets.Lay(p, rows);
    }

    private sealed record Choice(string Id, string Text, string Tip, bool On, GameRules Then);

    /// <summary>The rules: two rows of seconds and the switches.</summary>
    /// <param name="set">Null = a guest's look at the rules of the host.</param>
    /// <param name="settings">It is a tab of the settings.</param>
    public static void Rules(Paper p, GameRules r, Action<GameRules>? set, Action back, Action<int> tab, bool settings = false)
    {
        Top(p, RulesTab, set is null, settings, back, tab);
        Option(0, "Time to choose, in PvE", "When the time is up, the wizard passes.", Seconds("PvE", r.PvESeconds, s => r with { PvESeconds = s }), 110);
        Option(1, "Time to choose, in PvP", "When you host, your rules count for everybody.", Seconds("PvP", r.PvPSeconds, s => r with { PvPSeconds = s }), 110);
        Switch(2, "Fast PvP", "In duels against people, every attack has 20% more pierce, and damage grows by 10% each round, up to 200%. Healing stays as it is.",
            "FastPvP", r.FastPvP, on => r with { FastPvP = on }, "Duels against people are Fast PvP.", "Ordinary duels.");
        Switch(3, "Battle report", "After a duel, show what each wizard did: damage, healing, the biggest hit, who was knocked out, and who did the most.",
            "BattleReport", r.ShowBattleReport, on => r with { ShowBattleReport = on }, "Show the report after a duel.", "No report after a duel.");
        Switch(4, "Minion places", "A minion stands just behind its wizard, so full sides (4 against 4, 8 against 8) can have minions too. A Myth wizard has it beside its three on the free places.",
            "PetPlaces", r.PetPlaces, on => r with { PetPlaces = on }, "A minion stands just behind its wizard, on a place of its own.", "Minions only on the free places.");
        Switch(5, "Boss cheats", "Bosses answer what you do, out of turn and for nothing. Off: no boss cheats, also in the Roguelike, but that fight or run earns no badge. A run keeps what it started with.",
            "BossCheats", r.BossCheats, on => r with { BossCheats = on }, "Bosses cheat.", "No boss cheats, and no badge for that fight or run.");
        Switch(6, "Gear", "You wear the gear of your gearset in duels, boss fights and tournaments. Off: nobody wears any, computer wizards included. The Roguelike keeps its own gear.",
            "Gear", r.Gear, on => r with { Gear = on }, "People wear their gearsets.", "Nobody wears gear.");
        Switch(7, "Gear for computer wizards", "They wear a drawn set for the level of the duel, never of a higher level than the best piece you have found. The bosses keep what they have.",
            "ComputerGear", r.ComputerGear, on => r with { ComputerGear = on }, "Computer wizards wear gear too.", "Computer wizards wear no gear.");
        Switch(8, "Mana in the Roguelike", "You start with full mana and every spell takes some of it. Off: spells cost no mana there, but that run earns no badge. A run keeps what it started with.",
            "RunMana", r.RunMana, on => r with { RunMana = on }, "Spells cost mana in the Roguelike.", "Spells cost no mana in the Roguelike, and no badge for that run.");

        Choice[] Seconds(string id, int now, Func<int, GameRules> then) => GameRules.TurnChoices
            .Select(s => new Choice($"{id}Seconds{s}", s == 0 ? "No limit" : $"{s} s", s == 0 ? "Take as long as you like." : $"{s} seconds to choose a card.", s == now, then(s))).ToArray();

        void Switch(int at, string name, string words, string id, bool now, Func<bool, GameRules> then, string tipOn, string tipOff) =>
            Option(at, name, words, [new(id + "Off", "Off", tipOff, !now, then(false)), new(id + "On", "On", tipOn, now, then(true))], 110);

        void Option(int at, string name, string words, Choice[] choices, double w)
        {
            double x = at % 2 == 0 ? 76 : 980, y = 202 + at / 2 * 167;
            p.Sheet(x, y, 860, 156, set is null ? Paper.Lilac : Paper.White, seed: at, lift: 4);
            p.Text(name, x + 28, y + 37, 28);
            p.Text(words, x + 28, y + 65, 21, bold: false, room: 804, lines: 2);
            for (int i = 0; i < choices.Length; i++)
            {
                var c = choices[i];
                p.Button(c.Id, c.Text, x + 26 + i * (w + 6), y + 99, w, 50, () => { if (!c.On) set?.Invoke(c.Then); }, 23, c.On ? Paper.Chosen : Paper.Purple,
                    whyNot: set is null && !c.On ? OnlyLook : null, tip: c.Tip, chosen: c.On);
            }
        }
    }

    private static void Top(Paper p, int open, bool onlyLook, bool settings, Action back, Action<int> tab)
    {
        p.Head(settings ? "Settings" : "Sandbox options", back, onlyLook ? OnlyLook : settings && open != GameTab ? Later : null, menu: !settings);
        if (onlyLook) p.Spot("HostSetsThese", 1180, 36, 700, 44, null);
        if (settings) p.Tabs([("GameTab", "Game", "#7348c4"), .. TabNames.Select(t => t.Id == "RulesTab" ? t with { Text = "Sandbox options" } : t)], open + 1, i => tab(i - 1), 360);
        else p.Tabs(TabNames, open, tab, 320);
    }

    /// <summary>The numbers of every wizard. The rows are parts of the version, because they are dragged: each paints itself with <see cref="Stat"/>.</summary>
    /// <param name="reset">Null = a guest's look at the numbers of the host.</param>
    /// <param name="settings">It is a tab of the settings.</param>
    public static void Stats(Paper p, IReadOnlyList<object> rows, Action? reset, Action back, Action<int> tab, bool settings = false)
    {
        Top(p, StatsTab, reset is null, settings, back, tab);
        p.Text("These count for every wizard, computer wizards too. Bosses and minions keep their own. When you host, your stats count for everybody.", 80, 246, 25, bold: false, room: reset is null ? 1700 : 1330, lines: 2);
        if (reset is not null) p.Button("ResetStats", "Reset all", 1530, 208, 310, 72, reset, 30, Paper.Blue);
        int half = (rows.Count + 1) / 2;
        for (int i = 0; i < rows.Count; i++) p.Put(rows[i], 80 + i / half * 890, 312 + i % half * 118, StatWide, StatHigh);
    }

    // ---- one row

    public const double StatWide = 874, StatHigh = 106;
    /// <summary>Where the line of a row begins, how long it is, and how far beside its ends it can still be taken.</summary>
    public const double LineAt = 480, LineLong = 270, Beside = 20;

    private static string SignOf(string stat) => stat switch
    {
        "Health" or "HealingIn" => "heal", "StartingPips" => "pip", "PowerPips" => "powerpip", "Damage" => "damage", "Resist" => "shield",
        "Critical" => "critical", "Block" => "block", "Pierce" => "pierce", "Accuracy" => "accuracy", _ => "hot",
    };

    public static void Stat(IBoard on, WizardStats.Slider stat, int value, string shown, bool active)
    {
        bool changed = value != stat.Default;
        PaperLook.Sheet(on, 0, 0, StatWide, StatHigh, new SheetOf(changed ? "#ffe9a8" : Paper.White, active || changed ? 4.4 : 3, stat.Id.Length, 0, 60, 0, null, 4, 10));
        DuelLook.Sign(on, SignOf(stat.Id), 46, 52, 26);
        Line(stat.Label, 90, 48, 27, 365, true);
        Line(stat.Help, 90, 80, 20, 365, false);
        double Share(int v) => (v - stat.Min) / (double)(stat.Max - stat.Min);
        double from = LineAt + LineLong * Share(Math.Clamp(0, stat.Min, stat.Max)), to = LineAt + LineLong * Share(value), start = LineAt + LineLong * Share(stat.Default);
        PaperLook.Box(on, LineAt - 3, 46, LineLong + 6, 16, 8, Paper.Ink);
        PaperLook.Box(on, LineAt, 49, LineLong, 10, 5, "#d8cbb0");
        if (Math.Abs(to - from) > 1) PaperLook.Box(on, Math.Min(from, to), 49, Math.Abs(to - from), 10, 5, "#d8432a");
        PaperLook.Box(on, start - 2, 70, 4, 11, 1, Paper.Ink);              // where it starts
        on.Push(to, 54);
        PaperLook.Disc(on, 0, 0, 17, "#ffcf3f", Paper.Ink, 3.4);
        foreach (var (x, y, r) in new[] { (-5.0, -2.0, 4.6), (6, -3, 3.8) })
        {
            PaperLook.Disc(on, x, y, r, "#fffdf4", Paper.Ink, 1.6);
            PaperLook.Disc(on, x + .6, y, r * .5, Paper.Ink);
        }
        on.Pop();
        on.Text(shown, 846, 64, 29, Paper.Ink, 1);

        void Line(string text, double x, double y, double size, double room, bool bold)
        {
            if (on.TextWide(text, size, bold) is var wide && wide > room) size *= room / wide;
            on.Text(text, x, y, size, Paper.Ink, 0, bold);
        }
    }
}
