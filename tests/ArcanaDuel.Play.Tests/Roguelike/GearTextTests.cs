using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.4: a critical or block rating is told as a number, beside the plain chances in percent.</summary>
public sealed class GearTextTests
{
    private static Dictionary<string, double> By(string school, double value) => new() { [school] = value };

    private static Gear Piece(string id = "g") => new(id, id);

    [Fact]
    public void Ratings_are_lines_without_a_percent_each_after_its_chance()
    {
        var all = Piece() with
        {
            CritChance = 0.05, CritRating = 55, CritBySchool = By("ice", 0.02), CritRatingBySchool = By("fire", 24),
            BlockChance = 0.04, BlockRating = 8, BlockRatingBySchool = By("storm", 18), Pierce = 0.03,
        };
        Assert.Equal(new[]
        {
            "Critical +5%", "Ice critical +2%", "Critical rating +55", "Fire critical rating +24",
            "Block +4%", "Block rating +8", "Storm block rating +18", "Armor piercing +3%",
        }, GearText.Stats(all).Select(s => $"{s.Label} {s.Text}"));
        Assert.Empty(GearText.Stats(Piece()));
    }

    [Fact]
    public void The_compare_view_lists_them_in_the_same_order()
    {
        var worn = Piece() with { MaxHealth = 10, CritRating = 55, BlockRating = 8 };
        var other = Piece() with { Pierce = 0.03, BlockRating = 10, CritRatingBySchool = By("fire", 24), CritChance = 0.05 };
        Assert.Equal(new[]
        {
            "Health 10 to 0 (\u221210)", "Critical 0% to 5% (+5%)", "Critical rating 55 to 0 (\u221255)", "Fire critical rating 0 to 24 (+24)",
            "Block rating 8 to 10 (+2)", "Armor piercing 0% to 3% (+3%)",
        }, GearText.Compare(worn, other).Select(c => $"{c.Label} {c.BeforeText} to {c.AfterText} ({c.Text})"));
    }

    [Fact]
    public void The_newer_numbers_come_last()
    {
        var all = Piece() with { StartingPips = 1, StunResist = 0.25, Archmastery = 12, ShadowRating = 40, PipConversion = 60, PipConversionBySchool = By("fire", 60) };
        Assert.Equal(new[] { "Starting pips +1", "Stun resist +25%", "Archmastery +12", "Shadow pip rating +40", "Pip conversion +60", "Fire pip conversion +60" },
            GearText.Stats(all).Select(s => $"{s.Label} {s.Text}"));
        Assert.Equal(new[] { "Starting pips 0 to 1 (+1)", "Stun resist 0% to 25% (+25%)", "Archmastery 0 to 12 (+12)", "Shadow pip rating 0 to 40 (+40)", "Pip conversion 0 to 60 (+60)", "Fire pip conversion 0 to 60 (+60)" },
            GearText.Compare(Piece(), all).Select(c => $"{c.Label} {c.BeforeText} to {c.AfterText} ({c.Text})"));
    }

    /// <summary>The words of every stat a pool file can hold, in the order they are told. Written here again, not read from the code.</summary>
    private static readonly (string Field, string Words, bool Percent)[] Told =
    {
        ("maxHealth", "Health", false), ("maxMana", "Mana", false), ("damageBoost", "Damage", true), ("damageBySchool", "damage", true), ("accuracyBonus", "Accuracy", true),
        ("accuracyBySchool", "accuracy", true), ("critRating", "Critical rating", false), ("critRatingBySchool", "critical rating", false), ("blockRating", "Block rating", false),
        ("blockRatingBySchool", "block rating", false), ("pierce", "Armor piercing", true), ("pierceBySchool", "armor piercing", true), ("powerPipChance", "Power pip chance", true),
        ("healingOut", "Healing given", true), ("healingIn", "Healing received", true), ("resist", "resist", true), ("startingPips", "Starting pips", false),
        ("startingPowerPips", "Starting power pips", false), ("stunResist", "Stun resist", true), ("archmastery", "Archmastery", false), ("shadowRating", "Shadow pip rating", false),
        ("pipConversion", "Pip conversion", false), ("pipConversionBySchool", "pip conversion", false),
    };

    [Fact]
    public void Every_piece_of_the_pool_file_says_everything_once_in_plain_words()
    {
        var pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
        var pieces = pack.Gear.ToDictionary(g => g.Id);
        using var doc = JsonDocument.Parse(SampleContent.DefaultRoguePoolBytes);
        int seen = 0;
        var wrong = new List<string>();
        foreach (var raw in doc.RootElement.GetProperty("gear").GetProperty("custom").EnumerateArray())
        {
            seen++;
            string id = raw.GetProperty("id").GetString()!;
            var stats = raw.GetProperty("modifiers").EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
            var expected = new List<string>();
            foreach (var (field, words, percent) in Told)
            {
                if (!stats.Remove(field, out var value)) continue;
                string Number(JsonElement v) => "+" + (percent ? v.GetDecimal() * 100 : v.GetDecimal()).ToString("0.#", CultureInfo.InvariantCulture) + (percent ? "%" : "");
                if (value.ValueKind == JsonValueKind.Object)
                    expected.AddRange(value.EnumerateObject().OrderBy(s => s.Name, StringComparer.Ordinal).Select(s => $"{char.ToUpperInvariant(s.Name[0])}{s.Name[1..]} {words} {Number(s.Value)}"));
                else expected.Add($"{words} {Number(value)}");
            }
            if (stats.Remove("itemCards", out var cards))
            {
                var ids = cards.EnumerateArray().Select(c => c.GetProperty("spell").GetString()!).ToArray();
                Assert.Equal(ids, pieces[id].ItemCards.Select(c => c.SpellId));
                var names = ids.Select(i => pack.Spell(i).FullName).ToArray();
                expected.AddRange(names.Select((n, i) => n + (Array.IndexOf(names, n) < i ? " (another version)" : "") + (pieces[id].ItemCards[i].Copies is var copies and > 1 ? $" x{copies}" : "")));       // the copies of a wand follow its level, not the file
            }
            // A deck piece's limits are said on their own line: its own numbers (the plain deck of row 50, N-q51), else 60 and 25, those of every level from 45 on, or fewer below (DeckRoomTests).
            if (pieces[id].Slot == "deck")
                foreach (var (field, room) in new[] { ("deckSize", RunGear.RoomOf(pieces[id]).Cards), ("sideboard", RunGear.RoomOf(pieces[id]).Treasure) })
                    if (!stats.ContainsKey(field)) stats[field] = JsonDocument.Parse(room.ToString(CultureInfo.InvariantCulture)).RootElement;
            var deck = new[] { ("deckSize", "{0} cards"), ("maxCopies", "{0} of one card"), ("maxSchoolCopies", "{0} of one card of its school"), ("sideboard", "{0} treasure cards") }
                .Where(d => stats.ContainsKey(d.Item1)).Select(d => string.Format(CultureInfo.InvariantCulture, d.Item2, stats[d.Item1].GetInt32())).ToArray();
            foreach (string field in new[] { "deckSize", "maxCopies", "maxSchoolCopies", "sideboard" }) stats.Remove(field);
            if (GearText.DeckLine(pieces[id]) != (deck.Length == 0 ? null : "Deck holds " + string.Join(", ", deck))) wrong.Add($"{id}: deck line {GearText.DeckLine(pieces[id])}");
            Assert.True(stats.Count == 0, $"{id}: no words for {string.Join(", ", stats.Keys)}");

            var said = GearText.Stats(pieces[id]).Select(s => $"{s.Label} {s.Text}").Concat(GearText.Cards(pieces[id], pack)).ToArray();
            if (!expected.SequenceEqual(said)) wrong.Add($"{id}: {string.Join("; ", said.Except(expected))} / {string.Join("; ", expected.Except(said))}");
            if (said.Length == 0 || said.Distinct().Count() != said.Length) wrong.Add($"{id} says something twice or nothing: {string.Join("; ", said)}");
            if (GearText.Stats(pieces[id]).Any(s => !Regex.IsMatch(s.Label, "^[A-Z][a-z]+( [a-z]+)*$"))) wrong.Add($"{id} has a raw name");
            if (GearText.Cards(pieces[id], pack).Any(c => c.Contains('.') || c.Contains('_'))) wrong.Add($"{id} has a raw card name: {string.Join("; ", GearText.Cards(pieces[id], pack))}");
        }
        Assert.Equal(6120, seen);      // 6063, the plain deck of row 50 (N-q51) and the 56 of level 55 (2026-12-22)
        Assert.True(wrong.Count == 0, $"{wrong.Count}:\n{string.Join("\n", wrong.Take(25))}");
    }

    [Fact]
    public void Item_cards_that_differ_are_told_apart()
    {
        var pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
        IReadOnlyList<string> Cards(string id) => GearText.Cards(pack.GearById(id), pack);
        Assert.Equal(new[] { "Fireworks Clobber x5", "Orchard Warden", "Orchard Warden (another version)" }, Cards("custom.gear.fire-wand-d-l160"));
        Assert.Equal(new[] { "Jury Duty B" }, Cards("custom.gear.universal-amulet-d-l150"));
    }

    [Theory]
    [InlineData(55, 0.384, "55 (38%)")]
    [InlineData(0, 0.05, "5%")]
    [InlineData(0, 0.125, "12.5%")]
    [InlineData(8, 0.0, "8")]
    [InlineData(0, 0.0, "0%")]
    public void A_rating_is_shown_with_its_chance(double rating, double chance, string words) => Assert.Equal(words, GearText.RatingAndChance(rating, chance));
}
