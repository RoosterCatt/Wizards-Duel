using System.Text.RegularExpressions;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The words on every card of the pack: plain, no jargon, lining-ready, and the multi-ward wording the player asked for.</summary>
public class CardWordingTests
{
    private static IReadOnlyList<Spell> Pack => SampleContent.StarterPack.Spells;

    private static IEnumerable<(Spell Spell, string Text)> AllText() =>
        Pack.SelectMany(s =>
        {
            var info = CardText.For(s);
            return info.Lines.Select(l => l.Text).Append(info.Kind).Append(info.Title).Append(info.Where)
                .Concat(info.CopyLimit is null ? Array.Empty<string>() : new[] { info.CopyLimit })
                .Select(t => (s, t));
        });

    [Fact]
    public void No_jargon_and_no_em_dashes_on_any_card()
    {
        var jargon = new Regex(@"\bDoT\b|\bHoT\b|\bDOT\b|\bHOT\b|\d%? (in|out)\b|\bproc\b|\bnerf\b", RegexOptions.CultureInvariant);
        foreach (var (spell, text) in AllText())
        {
            Assert.False(jargon.IsMatch(text), $"{spell.Name}: jargon in \"{text}\"");
            Assert.DoesNotContain('\u2014', text);   // no em dash
            Assert.DoesNotContain("Wizard101", text);
        }
    }

    [Fact]
    public void A_list_of_schools_never_repeats_a_school()
    {
        var one = new Regex(@"one each for (?<list>.+)$");
        foreach (var (spell, text) in AllText())
        {
            var m = one.Match(text);
            if (!m.Success) continue;
            var names = m.Groups["list"].Value.Replace(", and ", ",").Replace(" and ", ",").Split(',', StringSplitOptions.TrimEntries);
            Assert.Equal(names.Length, names.Distinct().Count());
            Assert.True(names.Length >= 2, $"{spell.Name}: \"{text}\"");
        }
    }

    [Fact]
    public void Equal_wards_read_as_a_count_for_every_card_that_has_them()
    {
        int merged = 0;
        foreach (var spell in Pack)
        {
            var lines = CardText.For(spell).Lines;
            foreach (var line in lines.Where(l => l.Count >= 2 && l.Schools.Distinct().Count() == 1 && l.Icon is IconKind.Blade or IconKind.Weakness or IconKind.Shield or IconKind.Trap))
            {
                merged++;
                // What comes before the last colon says when: "Then on you: ", "Removes their damage over time, for each: ".
                Assert.Matches(@"^(.+: )?\d+(/\d+)* (blades|weaknesses|shields|traps) of [+\u2212]\d+(\.\d)?(/\d+)*%( \(.+\))? for (\w+ (hits|damage over time)|hits of (their|your) school)$", line.Text);
            }
        }
        Assert.True(merged >= 0);
    }

    [Fact]
    public void Three_equal_fire_traps_read_exactly_as_the_player_asked()
    {
        var traps = new Spell("t", "Triple Tinder", "fire", 2, 1.0, TargetMode.SingleEnemy,
            new SpellEffect[] { new TrapEffect(0.4, new[] { "fire" }), new TrapEffect(0.4, new[] { "fire" }), new TrapEffect(0.4, new[] { "fire" }) });
        Assert.Equal(new[] { "3 traps of +40% for Fire hits" }, CardText.LineTexts(traps));
        var weak = new Spell("w", "Twin Chill", "ice", 1, 1.0, TargetMode.SingleEnemy,
            new SpellEffect[] { new WeaknessEffect(0.35, new[] { "ice" }), new WeaknessEffect(0.35, new[] { "ice" }) });
        Assert.Equal(new[] { "2 weaknesses of \u221235% for Ice hits" }, CardText.LineTexts(weak));
    }

    [Fact]
    public void Equal_wards_with_no_school_read_as_a_count_for_any_hit()
    {
        // Scalebearer Titan used to print "-20% to the next hit they make" twice.
        var two = new Spell("s", "Scale", "balance", 6, 0.85, TargetMode.SingleEnemy,
            new SpellEffect[] { new DamageEffect(445), new WeaknessEffect(0.2), new WeaknessEffect(0.2) });
        Assert.Equal(new[] { "445 damage", "2 weaknesses of −20% for any hit" }, CardText.LineTexts(two));
        Assert.Equal(2, CardText.For(two).Lines[1].Count);

        // Controls: a different percent, or a school, keeps the wards apart.
        var apart = new Spell("a", "Apart", "balance", 1, 1.0, TargetMode.SingleEnemy,
            new SpellEffect[] { new WeaknessEffect(0.2), new WeaknessEffect(0.3), new WeaknessEffect(0.3, new[] { "fire" }) });
        Assert.Equal(new[]
        {
            "−20% to the next hit they make", "−30% to the next hit they make", "−30% to the next Fire hit they make",
        }, CardText.LineTexts(apart));
    }

    [Fact]
    public void Two_equal_burns_are_one_counted_line()
    {
        var wyrm = new Spell("w", "Wickwyrm", "fire", 6, 0.75, TargetMode.SingleEnemy,
            new SpellEffect[] { new DotEffect(95, 5), new DotEffect(95, 5) });
        Assert.Equal(new[] { "2 × 475 damage over 5 rounds (95 each)" }, CardText.LineTexts(wyrm));
        Assert.Equal(2, CardText.For(wyrm).Lines[0].Count);
        // Control: a different burn stays its own line.
        var unlike = new Spell("u", "Unlike", "fire", 6, 0.75, TargetMode.SingleEnemy,
            new SpellEffect[] { new DotEffect(95, 5), new DotEffect(50, 3) });
        Assert.Equal(new[] { "475 damage over 5 rounds (95 each)", "150 damage over 3 rounds (50 each)" }, CardText.LineTexts(unlike));
    }

    [Fact]
    public void No_card_in_the_pack_prints_the_same_line_twice()
    {
        foreach (var spell in Pack)
        {
            var lines = CardText.LineTexts(spell);
            Assert.True(lines.Count == lines.Distinct().Count(), $"{spell.Name}: {string.Join(" | ", lines)}");
        }
    }

    [Fact]
    public void Lines_use_plain_ascii_digits_and_real_signs()
    {
        foreach (var (spell, text) in AllText())
        {
            Assert.DoesNotContain(text, c => char.IsDigit(c) && c > '\u007f');   // lining digits come from the font setting, not odd characters
            Assert.False(Regex.IsMatch(text, @"(^|\s)-\d"), $"{spell.Name}: a hyphen where the minus sign belongs in \"{text}\"");
        }
    }
}
