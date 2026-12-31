using ArcanaDuel.Content;

namespace ArcanaDuel.Art.Tests;

public class PainterTests
{
    private static ArtBook Book => ArtBook.Game;
    private static Picture Paint(string name, bool wild = false, double scale = 2, double grey = 0, string wear = "") => Painter.Paint(Book, Book.Pick(name, wild)!.Value, "#d8432a", scale, grey, wear);

    [Fact]
    public void Every_drawing_of_both_files_is_painted_in_both_looks_it_can_have()
    {
        var all = Book.OldNames.SelectMany(n => new[] { new ArtPick(n, false, ArtStyle.Middle), new ArtPick(n, false, ArtStyle.Wild) }).Concat(Book.NewNames.Select(n => new ArtPick(n, true, ArtStyle.Wild))).ToArray();
        var wrong = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(all, pick =>
        {
            try
            {
                var p = Painter.Paint(Book, pick, "#3a8fcb", 1);
                if (p.Pixels.Length != p.Width * p.Height * 4) wrong.Add($"{pick}: size");
                if (!p.Pixels.Where((_, i) => i % 4 == 3).Any(a => a == 255)) wrong.Add($"{pick}: nothing on it");
                // The edge of the picture is empty: nothing was cut off.
                for (int x = 0; x < p.Width; x++) if (p.Pixels[x * 4 + 3] > 8 || p.Pixels[((p.Height - 1) * p.Width + x) * 4 + 3] > 8) { wrong.Add($"{pick}: cut off"); break; }
                for (int y = 0; y < p.Height; y++) if (p.Pixels[y * p.Width * 4 + 3] > 8 || p.Pixels[(y * p.Width + p.Width - 1) * 4 + 3] > 8) { wrong.Add($"{pick}: cut off"); break; }
            }
            catch (Exception ex) { wrong.Add($"{pick}: {ex.Message}"); }
        });
        Assert.True(wrong.IsEmpty, string.Join('\n', wrong.Take(20)));
        Assert.Equal(1546 * 2 + 1717, all.Length);
    }

    [Fact]
    public void A_wizard_seen_from_behind_wears_the_back_of_its_gear()
    {
        const string wear = "gear.hat.ice|gear.robe.life|gear.boots.storm|gear.wand.myth";
        var own = Paint("wizard.fire.back");
        Assert.NotEqual(own.Pixels, Paint("wizard.fire.back", wear: wear).Pixels);
        foreach (string one in wear.Split('|')) Assert.NotEqual(own.Pixels, Paint("wizard.fire.back", wear: one).Pixels);
        Assert.Equal(own.Pixels, Paint("wizard.fire.back", wear: "gear.hat.fire").Pixels);
        Assert.Equal(own.Pixels, Paint("wizard.fire.back", wear: "gear.hat.nobody").Pixels);      // one without a drawing changes nothing
    }

    [Theory]
    [InlineData("fire.kindled-snare", false)]
    [InlineData("fire.kindled-snare", true)]
    [InlineData("wizard.ice.cast", false)]
    public void The_same_picture_twice_is_the_same_to_the_byte_on_any_thread(string name, bool wild)
    {
        var first = Paint(name, wild);
        var many = Enumerable.Range(0, 6).AsParallel().Select(_ => Paint(name, wild)).ToArray();
        Assert.All(many, p => Assert.Equal(first.Pixels, p.Pixels));
        Assert.NotEqual(first.Pixels, Painter.Paint(Book, Book.Pick(name, wild)!.Value, "#3a8fcb", 2).Pixels);   // the control: another colour is another picture
    }

    [Fact]
    public void A_card_is_its_old_drawing_until_it_is_wild_and_everything_else_is_new()
    {
        Assert.Equal(new ArtPick("fire.meteor-delivery", false, ArtStyle.Middle), Book.Pick("fire.meteor-delivery"));
        Assert.Equal(new ArtPick("wild.fire.meteor-delivery", true, ArtStyle.Wild), Book.Pick("fire.meteor-delivery", true));
        foreach (string name in new[] { "boss.fire", "wizard.fire.stand", "sign.shield", "foe.pebble-pirate" }) Assert.Equal(new ArtPick(name, true, ArtStyle.Wild), Book.Pick(name));
        Assert.Null(Book.Pick("no.such-thing"));
    }

    [Fact]
    public void Every_spell_of_the_card_file_has_a_picture_for_both_looks()
    {
        var pack = SampleContent.StarterPack;
        var spells = pack.Spells.Concat(pack.MinionSpells).Concat(pack.BossSpells).Select(s => s.PictureKey).Distinct().ToArray();
        Assert.InRange(spells.Length, 700, 5000);
        Assert.Equal("", string.Join(", ", spells.Where(s => Book.Pick(s) is not { New: false, Style: ArtStyle.Middle })));
        Assert.Equal("", string.Join(", ", spells.Where(s => Book.Pick(s, true) is not { New: true, Style: ArtStyle.Wild })));
    }

    [Fact]
    public void An_old_drawing_never_takes_a_new_part_and_a_new_one_may_take_an_old_one()
    {
        const string old = "== part\nf w M0 0 L10 0 L10 10 Z\n== card\nuse part 0 0 1\n== lonely\nf k M0 0 L5 0 L5 5 Z\n";
        const string fresh = "== part\nS 1\nf r M0 0 L10 0 L10 10 Z\n== figure\nS 0.5\nuse part 0 0 1\nuse lonely 0 0 1\n";
        var book = new ArtBook(old, fresh);
        Assert.Equal("#ffffff", Assert.Single(book.Parts(new ArtPick("card", false, ArtStyle.Middle), "#000000").Parts).Fill);
        var (parts, size) = book.Parts(new ArtPick("figure", true, ArtStyle.Wild), "#000000");
        Assert.Equal(new[] { "#d9463a", ArtColours.OldInk }, parts.Select(p => p.Fill));
        Assert.Equal(0.5, size);
    }

    [Fact]
    public void A_worn_hat_takes_the_place_of_the_own_one()
    {
        var own = Paint("wizard.fire.stand");
        Assert.NotEqual(own.Pixels, Paint("wizard.fire.stand", wear: "gear.hat.ice").Pixels);
        Assert.Equal(own.Pixels, Paint("wizard.fire.stand", wear: "gear.hat.fire").Pixels);
        Assert.Equal(own.Pixels, Paint("wizard.fire.stand", wear: "gear.hat.nobody-drew-this").Pixels);
    }

    [Fact]
    public void Colours_stay_under_their_strength_and_grey_takes_colour_out()
    {
        static double Colourful(Picture p)
        {
            double sum = 0;
            for (int i = 0; i < p.Pixels.Length; i += 4) sum += Math.Max(p.Pixels[i], Math.Max(p.Pixels[i + 1], p.Pixels[i + 2])) - Math.Min(p.Pixels[i], Math.Min(p.Pixels[i + 1], p.Pixels[i + 2]));
            return sum;
        }
        var full = Paint("fire.meteor-delivery");
        var pale = Paint("fire.meteor-delivery", grey: NewLook.Faded);
        foreach (var p in new[] { full, pale })
            for (int i = 0; i < p.Pixels.Length; i += 4) Assert.True(p.Pixels[i] <= p.Pixels[i + 3] && p.Pixels[i + 1] <= p.Pixels[i + 3] && p.Pixels[i + 2] <= p.Pixels[i + 3]);
        Assert.True(Colourful(pale) < Colourful(full) * 0.4);
    }

    [Fact]
    public void The_feet_stand_on_the_ground_at_every_size()
    {
        foreach (double scale in new[] { 1.0, 3, 6 })
        {
            var (_, y, _, h) = Paint("foe.pebble-pirate", scale: scale).Place;
            Assert.InRange(y + h, 80, 88);     // the ground is at 80; below it only the sticker edge
        }
    }

    [Fact]
    public void Broken_drawings_say_which_one_and_a_drawing_that_uses_itself_ends()
    {
        var book = new ArtBook("== a\nuse a 0 0 1\n== b\nX 1 2\n", "");
        Assert.Contains("uses itself", Assert.Throws<FormatException>(() => book.Parts(new ArtPick("a", false, ArtStyle.Middle), "#000000")).ToString());
        Assert.Contains("'b'", Assert.Throws<FormatException>(() => book.Parts(new ArtPick("b", false, ArtStyle.Middle), "#000000")).Message);
    }
}
