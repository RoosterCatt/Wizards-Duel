using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>The gear sets in the new look (docs/new-look-art/source/tabs.js, page 5, and ui-rest.js, pages 10 and 11). <see cref="GearSetEditor"/> says what stands here.</summary>
internal static class GearSetPages
{
    /// <param name="Again">The page is drawn again after this; true = the list of found pieces begins at its top.</param>
    public sealed record Clicks(Action Back, Action<Action, bool> Again, Action<double> Moved);

    /// <param name="Summary">The lead numbers of the wizard, and the table of the schools with its head, as in the backpack.</param>
    public sealed record Numbers(IReadOnlyList<(string Label, string Text)> Summary, IReadOnlyList<string> Head, IReadOnlyList<IReadOnlyList<string>> Rows);

    public static void Nothing(Paper p, string words, Action back)
    {
        p.Head("Gear sets", back);
        p.Page(360, 220, 1200, 640, tape: 2, top: 170);
        p.Title("No gear yet", 430, 280, 72, room: 1060);
        p.Art("rogue.chest", "#e8791a", 640, 780, 420, 340);
        p.Text(words, 900, 460, 32, bold: false, room: 590, lines: 7);
    }

    public static void Sets(Paper p, GearSetEditor editor, ContentPack pack, Numbers? numbers, double at, Clicks go)
    {
        p.Head("Gear sets", go.Back);
        var all = Palette.SchoolOrder.Prepend(GearSets.Every).ToArray();                    // the one the others go over comes first
        p.Tabs(all.Select(s => s == GearSets.Every ? ("GearSetsEvery", "Every", "#8a6a9a") : ("GearSets" + Palette.SchoolName(s), Palette.SchoolName(s), ArtColours.Fresh(Palette.SchoolColour(s)))).ToArray(),
            Array.FindIndex(all, s => string.Equals(s, editor.School, StringComparison.OrdinalIgnoreCase)), i => go.Again(() => editor.School = all[i], true), 214);

        // the levels
        p.Text("Level", 66, 246, 26);
        double step = 1696.0 / GearSets.Levels.Count;
        for (int i = 0; i < GearSets.Levels.Count; i++)
        {
            int level = GearSets.Levels[i];
            double x = 146 + i * step;
            bool on = level == editor.Level;
            p.Button($"GearSetLevel_{level}", $"{level}", x, 210, step - 8, 52, () => go.Again(() => editor.Level = level, true), 24, on ? Paper.Chosen : Paper.Purple, chosen: on);
            if (!editor.HasSet(level)) continue;
            p.Draw(b => PaperLook.Box(b, x + 6, 267, step - 20, 8, 4, "#f0a020", Paper.Ink, 1.6));
            p.Spot($"GearSetMark_{level}", x + 6, 265, step - 20, 12, null, "You have a set here.");
        }
        bool copies = editor.Lower is not null;
        double room = copies ? 1390 : 1770;
        p.Text(editor.Words, 66, 304, 24, room: room, lines: 1);
        if (editor.Saved) p.Text(GearSetEditor.Rule, 66, 333, 20, Paper.Quiet, false, room: room, lines: 1);
        else p.Text("This change could not be saved on this computer.", 66, 333, 20, Paper.Bad, room: room, lines: 1);
        if (editor.Lower is { } lower) p.Button("GearSetCopy", $"Copy the level {lower.Level} set", 1480, 284, 366, 56, () => go.Again(editor.CopyLower, false), 25, Paper.Blue);

        // what is worn
        for (int i = 0; i < editor.Slots.Count; i++)
        {
            var slot = editor.Slots[i];
            double y = 350 + i * 85;
            bool on = slot.Slot == editor.Slot, off = slot.Id is not null && !slot.FromEvery;               // a piece for every school is taken off where it was put on
            p.Sheet(58, y, 584, 77, on ? "#ffd9a0" : Paper.White, line: on ? 5 : 3, lift: 4, seed: i);
            Picture(p, slot.Piece, 68, y + 8, 78, 61);
            double words = off ? 336 : 470;
            p.Line(slot.Head, 162, y + 30, 20, words, slot.WhyNot is null ? Paper.Quiet : Paper.Bad, false);
            p.Line(slot.Words, 162, y + 59, 24, words, slot.Id is null ? Paper.Quiet : slot.WhyNot is null ? Paper.Ink : Paper.Bad);
            void Open() => go.Again(() => editor.Slot = slot.Slot, true);
            if (slot.Piece is { } worn) p.GearSpot($"GearSetSlot_{slot.Slot}", worn, pack, null, 58, y, 584, 77, Open);
            else p.Spot($"GearSetSlot_{slot.Slot}", 58, y, 584, 77, Open, slot.WhyNot);
            if (off) p.Button($"GearSetOff_{slot.Slot}", "Take off", 508, y + 13, 124, 50, () => go.Again(() => { editor.Slot = slot.Slot; editor.TakeOff(slot.Slot); }, slot.Slot != editor.Slot), 21);
        }

        // what was found for the open slot
        var found = editor.Found;
        p.Text($"Found for the {editor.Slot} slot ({found.Count})", 668, 376, 26, room: 550, lines: 1);
        double top = 392;
        if (editor.Slot == "deck") top = p.Text(GearSetEditor.DeckNote, 668, 408, 20, Paper.Quiet, false, room: 550) - 8;
        p.Scroll(658, top, 572, 1036 - top, on =>
        {
            if (found.Count == 0)
            {
                on.Sheet(8, 10, 530, 250, Paper.Sun, tape: 1, line: 3.4);
                on.Text(editor.NoneFound, 34, 66, 24, bold: false, room: 480, lines: 6);
                return 1036 - top;
            }
            for (int i = 0; i < found.Count; i++)
            {
                var piece = found[i];
                bool worn = editor.IsOn(piece.Id);
                double y = 6 + i * 96;
                on.Sheet(8, y, 530, 86, worn ? "#ffd9a0" : Paper.White, line: worn ? 5 : 3, lift: 4, seed: i % 9);
                Picture(on, piece, 20, y + 9, 84, 67);
                on.Line(piece.Name, 122, y + 37, 25, worn ? 310 : 400);
                on.Line(GearSetEditor.Details(piece), 122, y + 66, 20, worn ? 310 : 400, Paper.Quiet, false);
                if (worn) on.Text("worn", 520, y + 50, 22, Paper.Good, align: 1);
                on.GearSpot($"GearSetPiece_{piece.Id}", piece, pack, editor.WornFor(piece), 8, y, 530, 86, () => go.Again(() => editor.Click(piece.Id), false));
            }
            return Math.Max(1036 - top, 10 + found.Count * 96);
        }, at, go.Moved);

        // the wizard in it
        p.Sheet(1246, 356, 604, 676, Paper.White, tape: 1, line: 3.8, seed: 7);
        if (numbers is null) return;
        p.Title(editor.StatsWords, 1270, 378, 32, room: 556);
        p.Scroll(1252, 424, 592, 600, on =>
        {
            double part = 560.0 / numbers.Summary.Count;
            for (int i = 0; i < numbers.Summary.Count; i++)
            {
                on.Title(numbers.Summary[i].Text, 6 + part * (i + .5), 8, 40, .5, part - 14, halo: false);
                on.Line(numbers.Summary[i].Label.ToLowerInvariant(), 6 + part * (i + .5), 72, 18, part - 8, bold: false, align: .5);
            }
            double[] right = [0, 200, 264, 338, 438, 500, 562];
            for (int c = 1; c < numbers.Head.Count; c++) on.Line(numbers.Head[c], right[c], 108, 17, 70, bold: false, align: 1);
            double y = 118;
            for (int r = 0; r < numbers.Rows.Count; r++, y += 36)
            {
                double line = y;
                if (r % 2 == 0) on.Draw(b => PaperLook.Box(b, 8, line, 558, 36, 6, "#3c1e4614"));
                if (Palette.SchoolOrder.FirstOrDefault(s => Palette.SchoolName(s) == numbers.Rows[r][0]) is { } school) on.Medal(school, 28, y + 18, 13);
                on.Line(numbers.Rows[r][0], 48, y + 25, 20, 96);
                for (int c = 1; c < numbers.Rows[r].Count; c++) on.Line(numbers.Rows[r][c], right[c], y + 25, 20, c == 4 ? 94 : 60, align: 1);
            }
            y += 34;
            foreach (string line in editor.MoreStats(editor.Stats)) y = on.Text(line, 14, y, 21, bold: false, room: 548) + 8;
            return Math.Max(600, y);
        }, "numbers");
    }

    /// <summary>A piece on its small sheet, whose edge says how rare it is; without one the empty place.</summary>
    private static void Picture(Paper p, Gear? piece, double x, double y, double w, double h)
    {
        if (piece is null) { BookPages.Empty(p, x + 4, y + 3, w - 8, h - 6); return; }
        p.Sheet(x, y, w, h, Paper.Lilac, line: 2.6, edge: Palette.TierColour(piece.Tier), lift: 3);
        p.Piece(piece, x + w / 2, y + h - 6, w - 14, h - 12);
    }
}
