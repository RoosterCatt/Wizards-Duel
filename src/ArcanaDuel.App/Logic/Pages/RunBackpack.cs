using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>What the backpack shows and what its boards do; the window that has it decides everything.</summary>
internal sealed record Bag(Run Run, ContentPack Pack, int Tab, Action<int> Open, Action Close)
{
    /// <summary>Career mode: opens the map. Null = there is none.</summary>
    public Action? Map { get; init; }

    // the gear
    public string Note { get; init; } = "";
    public Gear? Selected { get; init; }
    public required Action<string> Select { get; init; }
    public required Action<string> Wear { get; init; }
    public required Action<string> TakeOff { get; init; }
    public required Action<string> Sell { get; init; }
    public double At { get; init; }
    public Action<double>? Moved { get; init; }

    // the numbers
    public IReadOnlyList<(string Label, string Text)> Numbers { get; init; } = [];
    public IReadOnlyList<(string School, IReadOnlyList<string> Cells)> Schools { get; init; } = [];

    // the deck
    public required Action EditDeck { get; init; }
    public required Action ClearDeck { get; init; }

    // the settings
    public required Action<Paper, double, double, double, double> SoundButtons { get; init; }
    public PlaySpeed Speed { get; init; }
    public required Action<PlaySpeed> ChooseSpeed { get; init; }
    public bool AddWon { get; init; }
    public required Action<bool> ChooseAddWon { get; init; }
    public bool Equip { get; init; }
    public required Action<bool> ChooseEquip { get; init; }
    public bool KeepCopy { get; init; }
    /// <summary>Null in a party: the host's game keeps the one save.</summary>
    public Action<bool>? ChooseKeepCopy { get; init; }

    /// <summary>Career mode: the ways out of the game, on the page Esc opens (user, 2026-12-25).</summary>
    public (Action ToMenu, Action Quit)? WaysOut { get; init; }

    // saving
    /// <summary>A run with others says this and has one way out.</summary>
    public string? Online { get; init; }
    public string LeaveWords { get; init; } = "";
    public required Action Leave { get; init; }
    public string SaveNote { get; init; } = "";
    public required Action Save { get; init; }
    public required Action SaveQuit { get; init; }
    public required Action EndRun { get; init; }
}

/// <summary>The backpack in the new look (docs/new-look-art/source/tabs.js Tab 10; ui-rogue.js Run 16 to 19).</summary>
internal static class RunBackpack
{
    private static readonly string[] Places = ["Gear", "Stats", "Deck", "Settings", "Save"];
    private static readonly string[] Colours = ["#d8432a", "#3a8fcb", "#3f9e49", "#7348c4", "#d3a013"];
    private static string Many(double n) => n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

    public static void Page(Paper p, Bag b)
    {
        p.Head("Backpack");
        p.Button("BackpackClose", "Close", 1690, 24, 190, 62, b.Close, 30);
        if (b.Map is { } map) p.Button("BackpackMap", "Map", 1484, 24, 190, 62, map, 30);
        p.Tabs(Places.Select(t => ($"BackpackTab_{t}", t, Colours[Array.IndexOf(Places, t)])).ToArray(), b.Tab, b.Open);
        switch (b.Tab)
        {
            case 1: Stats(p, b); break;
            case 2: DeckOf(p, b); break;
            case 3: Settings(p, b); break;
            case 4: Saving(p, b); break;
            default: GearOf(p, b); break;
        }
    }

    private static void GearOf(Paper p, Bag b)
    {
        var (run, pack) = (b.Run, b.Pack);
        var worn = RunGear.Worn(run, pack);
        p.Wizard(run.School, 330, 850, 580, "cast", wearing: string.Join('+', worn.Select(g => g.Look).Where(l => l.Length > 0)));
        p.Title($"{Palette.SchoolName(run.School)} wizard", 330, 872, 36, .5);
        p.Text($"Level {run.Level}, {Many(run.Gold)} gold", 330, 954, 24, bold: false, align: .5);
        p.Text($"health {Many(run.Health)} of {Many(RunGear.MaxHealth(run))}", 330, 986, 24, bold: false, align: .5);
        if (!run.ManaOff) p.Text($"mana {Many(RunGear.ManaOf(run, pack))} of {Many(RunGear.MaxMana(run, pack))}", 330, 1016, 24, bold: false, align: .5);

        p.Text("You wear", 640, 238, 28);
        for (int i = 0; i < RunGear.Slots.Count; i++)
        {
            string slot = RunGear.Slots[i];
            double x = 630 + i % 2 * 280, y = 256 + i / 2 * 192;
            var piece = worn.FirstOrDefault(g => g.Slot == slot);
            p.Sheet(x, y, 266, 180, piece is null ? "#efe6d6" : Paper.White, line: 3.4, edge: piece is null ? null : Palette.TierColour(piece.Tier), lift: 5);
            if (piece is null)
            {
                p.Text(GearText.SlotName(slot), x + 133, y + 86, 24, Paper.Quiet, align: .5);
                p.Text("nothing", x + 133, y + 116, 20, Paper.Quiet, false, .5);
                p.Spot($"GearWorn_{slot}", x, y, 266, 180, null);
                continue;
            }
            p.Piece(piece, x + 133, y + 98, 128, 88);
            p.Text(piece.Name, x + 133, y + 122, 19, align: .5, room: 244, lines: 1);
            p.Text(GearText.SlotName(slot), x + 16, y + 160, 19, Paper.Quiet, false);
            p.GearSpot($"GearWorn_{slot}", piece, pack, null, x, y, 266, 126);
            p.Button($"GearTakeOff_{slot}", "Take off", x + 134, y + 132, 118, 40, () => b.TakeOff(piece.Id), 20);
        }

        var bag = RunGear.Bag(run, pack);
        p.Text($"In your bag ({bag.Count})", 1220, 238, 28);
        if (bag.Count == 0) p.Text("Nothing in the bag. Chests, dungeons and the bazaar give gear.", 1222, 300, 25, Paper.Quiet, false, room: 600);
        double end = 716;
        if (bag.Count > 0) p.Scroll(1206, 250, 660, end - 250, List, b.At, b.Moved);
        double List(Paper on)
        {
            double step = bag.Count <= 4 ? 114 : 104;
            for (int i = 0; i < bag.Count; i++)
            {
                var piece = bag[i];
                bool chosen = b.Selected?.Id == piece.Id;
                double y = 6 + i * step, h = step - 12, mid = y + h / 2;
                var instead = RunGear.WornFor(run, pack, piece);
                on.Sheet(6, y, 626, h, chosen ? "#ffd9a0" : Paper.White, line: chosen ? 5 : 3, edge: Palette.TierColour(piece.Tier), lift: 4);
                on.Piece(piece, 74, y + h - 8, 112, h - 14);
                on.Line(piece.Name, 140, mid - 4, 24, 250);
                var change = GearText.Compare(instead, piece).FirstOrDefault();
                if (change is null) on.Line($"{GearText.SlotName(piece.Slot)}, level {piece.Level}", 140, mid + 26, 20, 250, Paper.Quiet, false);
                else on.Line($"{change.Text} {change.Label}", 140, mid + 26, 21, 250, change.Better ? Paper.Good : Paper.Bad);
                on.GearSpot($"GearBag_{piece.Id}", piece, pack, instead, 6, y, 394, h, () => b.Select(piece.Id));
                string? why = RunGear.CanWear(run, piece) ? null : RunGear.Equip(run, pack, piece.Id).Why;
                on.Button($"GearEquip_{piece.Id}", "Wear", 402, mid - 29, 106, 58, () => b.Wear(piece.Id), 24, Paper.Green, why);
                on.Button($"GearSell_{piece.Id}", $"Sell {Bazaar.GearSellPrice(RunGear.Price(piece))}", 514, mid - 29, 110, 58, () => b.Sell(piece.Id), 22);
            }
            return 6 + bag.Count * step;
        }

        p.Sheet(1212, 734, 630, 284, "#ffffff", lift: 5);
        if (b.Note.Length > 0) p.Text(b.Note, 1236, 772, 23, room: 580, lines: 1);
        double from = b.Note.Length > 0 ? 806 : 774;
        if (b.Selected is not { } pick)
        {
            p.Text("Click a piece in the bag to see what it changes. Wear puts it on; the piece that was there goes into the bag.", 1236, from, 23, Paper.Quiet, false, room: 580, lines: 4);
            return;
        }
        var now = worn.FirstOrDefault(g => g.Slot == pick.Slot);
        p.Text(now is null ? $"{pick.Name}: nothing is worn there now" : $"{pick.Name} instead of {now.Name}", 1236, from, 22, room: 582, lines: 1);
        var changes = GearText.Compare(now, pick);
        var lines = changes.Select(c => (Name: c.Label, Text: $"{c.BeforeText} to {c.AfterText}", Colour: c.Better ? Paper.Good : Paper.Bad)).ToList();
        var more = GearText.Cards(pick, pack).Select(c => $"Item card: {c}").ToList();
        if (GearText.DeckLine(pick) is { } room) more.Insert(0, room);
        if (lines.Count == 0) more.Insert(0, "No difference in the stats.");
        double high = 1008 - from - 12;
        p.Scroll(1226, from + 10, 606, high, inside =>
        {
            for (int i = 0; i < lines.Count; i++)
            {
                double x = 10 + i % 2 * 290, y = 26 + i / 2 * 36;
                inside.Line(lines[i].Name, x, y, 20, 140, bold: false);
                inside.Line(lines[i].Text, x + 146, y, 21, 132, lines[i].Colour);
            }
            double under = 26 + (lines.Count + 1) / 2 * 36;
            foreach (string line in more) under = inside.Text(line, 10, under, 20, bold: false, room: 560) + 4;
            return under - 14;
        }, "compare " + pick.Id);
    }

    private static readonly (string Name, string Sign)[] Columns = [("Damage", "damage"), ("Resist", "shield"), ("Accuracy", "accuracy"), ("Critical", "critical"), ("Block", "block"), ("Pierce", "pierce")];
    private static readonly string[] Tints = ["#ffe0d0", "#ffd0d0", "#d8e8ff", "#fff0b8", Paper.White, "#e4dcf4", "#e4f4d8", "#ffe8c8", "#e0ecff"];

    private static void Stats(Paper p, Bag b)
    {
        int n = b.Numbers.Count;
        double wide = Math.Min(340, (1764 - (n - 1) * 16.0) / Math.Max(1, n));
        for (int i = 0; i < n; i++)
        {
            double x = 80 + i * (wide + 16);
            p.Sheet(x, 214, wide, 168, Tints[i % Tints.Length], lift: 6);
            p.Title(b.Numbers[i].Text, x + wide / 2, 236, 60, .5, wide - 30);
            p.Text(b.Numbers[i].Label, x + wide / 2, 354, 23, align: .5, room: wide - 20, lines: 1);
        }
        for (int i = 0; i < Columns.Length; i++)
        {
            p.Sign(Columns[i].Sign, 494 + i * 240, 432, 22);
            p.Text(Columns[i].Name, 526 + i * 240, 441, 25);
        }
        for (int i = 0; i < b.Schools.Count; i++)
        {
            var (school, cells) = b.Schools[i];
            double y = 474 + i * 78;
            bool own = school == b.Run.School;
            p.Sheet(80, y, 1764, 68, ArtColours.Mix(Palette.SchoolColour(school), "#fff8e4", own ? .58 : .8), line: own ? 5 : 2, lift: own ? 5 : 0);
            p.Medal(school, 122, y + 34, 24);
            p.Text(cells[0], 162, y + 44, 28);
            for (int c = 1; c < cells.Count; c++) p.Line(cells[c], 526 + (c - 1) * 240, y + 44, 27, 200, bold: own || c == 1);
            p.Spot($"StatsRow_{school}", 80, y, 1764, 68, null);
        }
    }

    private static void DeckOf(Paper p, Bag b)
    {
        var (run, pack) = (b.Run, b.Pack);
        bool empty = Runs.DeckIsEmpty(run, pack);
        if (run.Deck is { } deck)
        {
            var room = RunGear.Limits(run, pack);
            p.Title(deck.Name, 84, 210, 50, room: 1300);
            p.Text($"{DeckRules.Count(deck, false)} of {room.Cards} cards, {DeckRules.Count(deck, true)} of {room.Treasure} treasure cards", 86, 306, 26, bold: false);
            if (empty) p.Text("Your deck is empty: add cards before you fight, or the fight is lost on the first turn.", 86, 380, 28, Paper.Bad, room: 1280);
            else p.Scroll(74, 324, 1344, 700, Cards, b.At, b.Moved);
            double Cards(Paper on)
            {
                double y = Pile(on, DeckRules.Pile(deck, false), 8, 206, 6);
                if (deck.SideCards.Count == 0) return y;
                on.Text("Treasure", 12, y + 24, 28);
                return Pile(on, DeckRules.Pile(deck, true), y + 40, 146, 8);
            }
            double Pile(Paper on, IReadOnlyList<DeckCard> pile, double y, double w, int per)
            {
                double step = 1310.0 / per, high = w * 1.5 + 62;
                for (int i = 0; i < pile.Count; i++)
                {
                    if (pack.AnySpell(pile[i].SpellId) is not { } spell) continue;
                    double x = step / 2 + i % per * step, top = y + i / per * high;
                    on.Card(spell, run.Level, x, top + w * .75, w);
                    on.Sheet(x - 36, top + w * 1.5 - 6, 72, 54, "#ffcf3f", lift: 4, round: 16);          // a tag that hangs out under the card
                    on.Text($"x{pile[i].Copies}", x, top + w * 1.5 + 38, 27, align: .5);
                }
                return y + (pile.Count + per - 1) / per * high;
            }
        }
        else
        {
            p.Title("A ready-made deck", 84, 210, 50);
            p.Text("A deck of your school is dealt for each fight.", 86, 320, 28, bold: false, room: 1280);
        }
        p.Sheet(1440, 214, 404, 796, Paper.White, line: 4);
        p.Title("Collection", 1470, 238, 40);
        p.Text($"{Many(Runs.CardsOwned(run))} cards. You build the deck from them, at level {run.Level}.", 1470, 322, 24, bold: false, room: 350, lines: 3);
        p.Button("BackpackEditDeck", "Change the deck", 1470, 430, 344, 100, b.EditDeck, 32);
        p.Button("BackpackClearDeck", "Clear", 1470, 550, 344, 76, b.ClearDeck, 32, Paper.Purple, empty ? "There is nothing in the deck to clear." : null);
        p.Text("Clear empties the deck and turns the item cards off. The cards go back to your collection, your gear stays on.", 1470, 680, 23, bold: false, room: 350);
    }

    private static void Settings(Paper p, Bag b)
    {
        int i = 0;
        double Sheet(string name, string words, string colour)
        {
            double y = 212 + i++ * 162;
            p.Sheet(80, y, 1764, 146, colour, lift: 6);
            p.Title(name, 116, y + 20, 36, room: 1000);
            p.Text(words, 118, y + 88, 22, bold: false, room: 1090, lines: 2);
            return y + 36;
        }
        b.SoundButtons(p, 1810 - 520, Sheet("Sound and music", b.WaysOut is null ? "The Sandbox options (wizard numbers, Fast PvP, the timer) do not count in a run." : "How loud the game and its music are.", "#ffe0d0"), 250, 74);
        PlaySpeed[] speeds = [PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant];
        p.Pick(speeds, s => s.ToString(), s => $"BackpackSpeed_{s}", s => s == b.Speed, b.ChooseSpeed, 1810 - 528, Sheet("Speed of a fight", "How fast the spells play.", "#fff0b8"), 166, 74, 10, 30);
        if (b.WaysOut is null) OnOff("BackpackAddWon", b.AddWon, b.ChooseAddWon, Sheet("Add won cards to my deck", "A card you win or buy goes into your deck when it has room, and always into your collection. Off: only into your collection.", "#e4f4d8"));
        OnOff("BackpackEquipGear", b.Equip, b.ChooseEquip, Sheet("Put on new gear", "A piece you win or buy goes on when you can wear it and its place is empty, or it is of the same level or higher. Off: every piece goes to your bag.", "#e0ecff"));
        if (b.WaysOut is { } ways)
        {
            double y = 212 + i * 162;
            p.Sheet(80, y, 1764, 262, "#e8dcf8", lift: 6);
            p.Title("Leave the game", 116, y + 20, 36, room: 1000);
            p.Text("Your career is saved as you go. It goes on where you leave it.", 118, y + 82, 22, bold: false, room: 1690);
            p.Button("BackpackKeepPlaying", "Keep playing", 116, y + 136, 550, 92, b.Close, 36, Paper.Green);
            p.Button("BackpackQuitMenu", "Quit to main menu", 687, y + 136, 550, 92, ways.ToMenu, 36, Paper.Blue);
            p.Button("BackpackQuitGame", "Quit game", 1258, y + 136, 550, 92, ways.Quit, 36, Paper.Red);
        }
        else if (b.ChooseKeepCopy is { } keep)
            OnOff("BackpackKeepCopy", b.KeepCopy, keep, Sheet("Keep a copy of every save", $"The game writes a copy each time you pick a reward, in {(b.Online is null ? "run-copies beside your saved run" : "online-runs\\run-copies")}. It keeps the newest 20.", "#e8dcf8"));
        void OnOff(string id, bool on, Action<bool> choose, double y) =>
            p.Pick([true, false], v => v ? "On" : "Off", v => $"{id}_{(v ? "On" : "Off")}", v => v == on, choose, 1810 - 250, y, 120, 74, 10, 30);
    }

    private static void Saving(Paper p, Bag b)
    {
        if (b.Online is { } online)
        {
            p.Sheet(560, 250, 800, 740, "#e0ecff", tape: 2, line: 4);
            p.Wizard(b.Run.School, 960, 610, 320, "cast");
            p.Title(b.LeaveWords, 960, 640, 52, .5, 720);
            p.Text(online, 620, 740, 27, bold: false, room: 680, lines: 4);
            p.Button("BackpackLeaveRun", b.LeaveWords, 650, 876, 620, 92, b.Leave, 38, Paper.Blue);
            return;
        }
        p.Text(b.SaveNote.Length > 0 ? b.SaveNote : "The game saves after every step of a run by itself.", 960, 250, 30, b.SaveNote.Length > 0 && b.SaveNote != "Saved." ? Paper.Bad : Paper.Ink, align: .5);
        (string Name, string Id, string Words, string Colour, string Board, string Pose, Action Go)[] ways =
        [
            ("Save", "BackpackSave", "Keep this very moment.", "#e4f4d8", Paper.Green, "stand", b.Save),
            ("Save and quit", "BackpackSaveQuit", "Come back later from the page with the modes.", "#e0ecff", Paper.Blue, "cast", b.SaveQuit),
            ("End the run", "BackpackEndRun", "The run is gone for good and does not count as a cleared floor.", "#ffd0d0", Paper.Red, "down", b.EndRun),
        ];
        for (int i = 0; i < ways.Length; i++)
        {
            var w = ways[i];
            double x = 100 + i * 586;
            p.Sheet(x, 290, 548, 700, w.Colour, tape: 1, line: 4, lift: 9);
            p.Wizard(b.Run.School, x + 274, 640, w.Pose == "down" ? 190 : 300, w.Pose);
            p.Title(w.Name, x + 274, 670, 48, .5, 480);
            p.Text(w.Words, x + 274, 776, 26, bold: false, align: .5, room: 470, lines: 2);
            p.Button(w.Id, w.Name, x + 44, 866, 460, 92, w.Go, 38, w.Board);
        }
    }
}
