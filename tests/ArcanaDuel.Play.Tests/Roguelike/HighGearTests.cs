using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// 0.8.4.4, task 4.3: the 4,775 pieces of levels 55 to 180 in the default pool file, written by tools/make-high-gear.py. What is expected is read here from the picks themselves
/// (docs/research/wizbuilder-scratch/wb_high_picks.json), in this file's own words, never from what the script made.
/// Since 2026-12-22 the numbers of most pieces climb steadily with the level instead (user; tools/steady-gear, <see cref="SteadyGearTests"/>), and level 55 has 56 pieces of ours beside the picks:
/// here stands what that left alone (names, places, kinds, item cards) and that the numbers are what a duel gets.
/// </summary>
[Collection(Alone.Name)]
public class HighGearTests
{
    private static readonly byte[] Bytes = SampleContent.DefaultRoguePoolBytes;
    private static readonly ContentPack Real = RunPools.FromBytes(Bytes)!.Value.RunPack;
    private static readonly Gear[] AllHigh = Real.Gear.Where(g => g.Id.StartsWith("custom.gear.", StringComparison.Ordinal) && g.Level > 50).ToArray();
    private static readonly Dictionary<string, Gear> ById = Real.Gear.ToDictionary(g => g.Id);
    private static readonly string[] Schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
    private static readonly int[] Levels = Enumerable.Range(11, 26).Select(i => i * 5).ToArray();

    private sealed record Pick(string School, bool Crown, Dictionary<string, double> Stats, (string Name, int Copies)[] Cards);

    /// <summary>The picks, by the id the piece has to have.</summary>
    private static readonly Dictionary<string, Pick> Picks = ReadPicks();
    private static readonly Gear[] High = AllHigh.Where(g => Picks.ContainsKey(g.Id)).ToArray();
    /// <summary>The pieces of level 55 the source has none for: the crowns ones of a school but the wand, and the plain decks.</summary>
    private static readonly Gear[] Ours = AllHigh.Except(High).ToArray();

    private static string PathOf(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArcanaDuel.slnx"))) dir = dir.Parent;
        return Path.Combine(parts.Prepend(dir!.FullName).ToArray());
    }

    private static Dictionary<string, Pick> ReadPicks()
    {
        var found = new Dictionary<string, Pick>();
        using var doc = JsonDocument.Parse(File.ReadAllText(PathOf("docs", "research", "wizbuilder-scratch", "wb_high_picks.json")));
        foreach (var pool in doc.RootElement.EnumerateObject())
            foreach (var place in pool.Value.EnumerateObject())
                foreach (string set in new[] { "d", "r", "c" })
                    if (place.Value.GetProperty(set) is { ValueKind: JsonValueKind.Object } p)
                    {
                        string[] at = place.Name.Split('@');
                        found[$"custom.gear.{pool.Name}-{at[0]}-{set}-l{at[1]}"] = new Pick(p.GetProperty("school").GetString()!, p.GetProperty("crown").GetBoolean(),
                            p.GetProperty("stats").EnumerateObject().ToDictionary(s => s.Name, s => s.Value.GetDouble()),
                            p.GetProperty("cardList").EnumerateArray().Select(c => (c.GetProperty("name").GetString()!, c.GetProperty("copies").GetInt32())).ToArray());
                    }
        return found;
    }

    private static int Percent(double fraction) => (int)Math.Round(fraction * 100);
    private static string SetOf(Gear g) => g.Id.Split('-')[2];

    // ---- the pieces ----

    [Fact]
    public void There_are_4775_new_pieces_one_for_each_pick()
    {
        Assert.Equal(4775, Picks.Count);
        Assert.Equal(Picks.Keys.Order(StringComparer.Ordinal), High.Select(g => g.Id).Order(StringComparer.Ordinal));
        Assert.Equal(Levels, High.Select(g => g.Level).Distinct().Order());
        Assert.Equal(56, Ours.Length);
        Assert.All(Ours, g => Assert.True(g.Level == 55 && g.School != "universal" && g.ItemCards.Count == 0 && (SetOf(g) == "c" ? g.Slot != "wand" : g.Slot == "deck"), g.Id));
        Assert.All(High, g =>
        {
            string[] bits = g.Id["custom.gear.".Length..].Split('-');
            Assert.Equal((bits[0], bits[1], $"l{g.Level}", $"gear.{bits[1]}.{bits[0]}"), (g.School, g.Slot, bits[3], g.Look));
            Assert.Equal(bits[2] == "c" ? GearTier.Uncommon : GearTier.Common, g.Tier);
            Assert.Equal(Picks[g.Id].Crown, g.Tier == GearTier.Uncommon);
            Assert.Equal(Picks[g.Id].School != "Any", g.SchoolOnly);
        });
    }

    [Fact]
    public void No_two_pieces_have_the_same_name_and_no_name_is_longer_than_before()
    {
        Assert.Equal(Real.Gear.Count, Real.Gear.Select(g => g.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        int longest = Real.Gear.Where(g => g.Level <= 50 && g.Id.StartsWith("custom.gear.", StringComparison.Ordinal)).Max(g => g.Name.Length);
        Assert.Equal(30, longest);
        Assert.All(High, g => Assert.InRange(g.Name.Length, 10, longest));
    }

    [Fact]
    public void Every_place_of_the_pools_holds_its_piece_or_nothing()
    {
        var gear = JsonNode.Parse(Bytes)!["gear"]!;
        Assert.Equal(Enumerable.Range(1, 36).Select(i => i * 5), gear["levels"]!.AsArray().Select(l => l!.GetValue<int>()));
        int filled = 0, empty = 0;
        foreach (string pool in Schools.Append("universal"))
            foreach (int level in Levels)
            {
                var row = gear["pools"]![pool]![level.ToString()]!.AsObject();
                Assert.Equal(RunGear.Slots.Append("extra"), row.Select(p => p.Key));
                foreach (string slot in RunGear.Slots)
                {
                    var places = row[slot]!.AsArray();
                    Assert.Equal(3, places.Count);
                    for (int i = 0; i < 3; i++)
                    {
                        string id = $"custom.gear.{pool}-{slot}-{"drc"[i]}-l{level}";
                        Assert.Equal(Picks.ContainsKey(id) || Ours.Any(g => g.Id == id) ? id : null, places[i]?.GetValue<string>());
                        if (places[i] is null) empty++; else filled++;
                    }
                }
            }
        Assert.Equal((4775 + 56, 4992 - 4775 - 56), (filled, empty));
    }

    // ---- the numbers ----

    /// <summary>Every stat of a piece in the words of the site, with what is 0 left out. Percents are whole percents here, as on the site.</summary>
    private static Dictionary<string, double> InTheirWords(Gear g)
    {
        var said = new Dictionary<string, double>();
        void Put(string key, double value) { if (value != 0) said[key] = Math.Round(value, 6); }
        void Each(string key, IReadOnlyDictionary<string, double> map, double times) { foreach (var (school, v) in map) Put($"{key}_{char.ToUpperInvariant(school[0])}", v * times); }
        Put("hp", g.MaxHealth); Put("mana", g.MaxMana); Put("starting_pips", g.StartingPips); Put("starting_power_pips", g.StartingPowerPips);
        Put("damage_all", g.DamageBoost * 100); Each("damage", g.DamageBySchool, 100);
        Each("res", g.Resist, 100);
        Put("acc_all", g.AccuracyBonus * 100); Each("acc", g.AccuracyBySchool, 100);
        Put("pierce_all", g.Pierce * 100); Each("pierce", g.PierceBySchool, 100);
        Put("crit_all", g.CritRating); Each("crit", g.CritRatingBySchool, 1);
        Put("block_all", g.BlockRating); Each("block", g.BlockRatingBySchool, 1);
        Put("incoming_heal", g.HealingIn * 100); Put("outgoing_heal", g.HealingOut * 100); Put("power_pip_chance", g.PowerPipChance * 100); Put("stun_resist", g.StunResist * 100);
        Put("archmastery", g.Archmastery); Put("shadow_pip_rating", g.ShadowRating); Put("pipconv_all", g.PipConversion); Each("pipconv", g.PipConversionBySchool, 1);
        return said;
    }

    [Fact]
    public void One_piece_of_each_kind_read_by_hand()
    {
        // The fire hat of level 100. The pick: 13% myth damage, 4% fire and 3% myth pierce, 423 health, 6% fire accuracy, 132 fire critical, 56 block, 7% resist to all. Steady since 2026-12-22.
        var hat = ById["custom.gear.fire-hat-d-l100"];
        Assert.Equal((432, 0.10, 0.04, 0.02, 0.07, 111.0, 28.0), (hat.MaxHealth, hat.DamageBySchool["myth"], hat.PierceBySchool["fire"], hat.PierceBySchool["myth"],
            hat.AccuracyBySchool["fire"], hat.CritRatingBySchool["fire"], hat.BlockRating));
        Assert.Equal(Schools.ToDictionary(s => s, _ => 0.04), hat.Resist);
        // The fire deck of level 180: three pips (one in the pick), 164 health (168), 95 fire critical (99), 110 fire pip conversion (130), 65 archmastery (65).
        var deck = ById["custom.gear.fire-deck-d-l180"];
        Assert.Equal((3, 0, 164, 95.0, 110.0, 65.0), (deck.StartingPips, deck.StartingPowerPips, deck.MaxHealth, deck.CritRatingBySchool["fire"], deck.PipConversionBySchool["fire"], deck.Archmastery));
    }

    // ---- the item cards ----

    [Fact]
    public void Every_item_card_is_in_the_pack_and_is_one_of_the_cards_of_that_name()
    {
        // number of the site -> its name there, and number -> our card: so the cards a name can be.
        using var site = JsonDocument.Parse(File.ReadAllText(PathOf("docs", "research", "wizbuilder-scratch", "wb-item-cards.json")));
        var ours = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(PathOf("tools", "item-card-ids.json")))!;
        var can = site.RootElement.EnumerateObject().GroupBy(c => c.Value.GetProperty("name").GetString()!).ToDictionary(g => g.Key, g => g.Select(c => ours[c.Name]).ToHashSet());
        var spells = Real.Spells.Select(s => s.Id).ToHashSet();
        Assert.All(High, g =>
        {
            var pick = Picks[g.Id];
            Assert.All(g.ItemCards, c => Assert.Contains(c.SpellId, spells));
            Assert.All(pick.Cards, c => Assert.True(g.ItemCards.Any(x => can[c.Name].Contains(x.SpellId)), $"{g.Id}: {c.Name}"));
            Assert.All(g.ItemCards, x => Assert.True(pick.Cards.Any(c => can[c.Name].Contains(x.SpellId)), $"{g.Id}: {x.SpellId}"));
            // The copies of the site, but for the hit of a wand: five from level 30 (Gear.WandHits).
            int copies = pick.Cards.Sum(c => c.Copies);
            if (g.Slot == "wand" && pick.Cards.Length > 0) copies += 5 - pick.Cards.Max(c => c.Copies);
            Assert.Equal(copies, g.ItemCards.Sum(c => c.Copies));
        });
        Assert.Equal(2803, High.Count(g => g.ItemCards.Count > 0));
    }

    // ---- the file ----

    [Fact]
    public void The_pool_file_loads_in_under_a_second()
    {
        Assert.DoesNotContain((byte)'\n', Bytes);           // saved without indents
        var clock = Stopwatch.StartNew();
        Assert.NotNull(RunPools.FromBytes(Bytes));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"{clock.Elapsed.TotalMilliseconds} ms");
    }

    /// <summary>A pool file from before the update: no piece and no row above level 50, no kinds, and critical and block as chances.</summary>
    private static byte[] OldFile()
    {
        var root = JsonNode.Parse(Bytes)!;
        var gear = root["gear"]!;
        gear["levels"] = new JsonArray(Enumerable.Range(1, 10).Select(i => (JsonNode)(i * 5)).ToArray());
        foreach (var (_, rows) in gear["pools"]!.AsObject())
            foreach (string level in rows!.AsObject().Select(r => r.Key).Where(k => int.Parse(k) > 50).ToArray()) rows.AsObject().Remove(level);
        gear["custom"] = new JsonArray(gear["custom"]!.AsArray().Where(g => g!["level"]!.GetValue<int>() <= 50).Select(g => g!.DeepClone()).ToArray());
        foreach (var piece in gear["custom"]!.AsArray().Concat(gear["edited"]!.AsArray()).Select(p => p!.AsObject()))
        {
            piece.Remove("tier");
            var m = piece["modifiers"]!.AsObject();
            foreach (var (now, before) in new[] { ("critRating", "critChance"), ("blockRating", "blockChance") })
                if (m.Remove(now, out var rating)) m[before] = rating!.GetValue<double>() / 100;
            foreach (var (now, before) in new[] { ("critRatingBySchool", "critBySchool"), ("blockRatingBySchool", "blockBySchool") })
                if (m.Remove(now, out var by)) m[before] = new JsonObject(by!.AsObject().Select(s => KeyValuePair.Create(s.Key, (JsonNode?)(s.Value!.GetValue<double>() / 100))));
        }
        return Encoding.UTF8.GetBytes(root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    private static Run RunAt(string school, int level) => Runs.New(1, school, 2, Real) with { Level = level };
    private static MapNode Node(int level, EventKind kind, int id) => new(id, 4, 1, kind, level, Array.Empty<int>());

    [Fact]
    public void A_pool_file_from_before_the_update_plays_on_and_later_floors_still_offer_gear()
    {
        string text = Encoding.UTF8.GetString(OldFile());
        Assert.Contains("critChance", text);
        Assert.Contains("critBySchool", text);
        Assert.DoesNotContain("Rating", text);
        var old = RunPools.FromBytes(OldFile())!.Value.RunPack;
        var today = Real.Gear.Where(g => g.Level <= 50).ToArray();
        Assert.Equal(today.Length, old.Gear.Count);
        Assert.Contains(today, g => g.CritRating > 0 && g.Id.StartsWith("custom.gear.", StringComparison.Ordinal));
        foreach (var (a, b) in today.Zip(old.Gear))
        {
            Assert.Equal((a.Id, a.Tier, a.CritRating, a.BlockRating, 0.0, 0.0), (b.Id, b.Tier, b.CritRating, b.BlockRating, b.CritChance, b.BlockChance));
            Assert.Equal(a.CritRatingBySchool, b.CritRatingBySchool);
            Assert.Equal(a.BlockRatingBySchool, b.BlockRatingBySchool);
            Assert.Empty(b.CritBySchool);
            Assert.Empty(b.BlockBySchool);
        }

        // Level 80: the nearest row below is 50. With today's file it is the band 80.
        foreach (string school in Schools)
        {
            var run = RunAt(school, 80);
            foreach (var (pack, level) in new[] { (old, 50), (Real, 80) })
            {
                Assert.All(RunGear.Pool(pack, school, 80), g => Assert.Equal(level, g.Level));
                Assert.Equal(RunEvents.ChestGearChoices, RunGear.ChestPieces(run, Node(80, EventKind.Treasure, 1), pack).Count);
                Assert.All(RunGear.DungeonPieces(run, Node(80, EventKind.Dungeon, 2), pack), list => Assert.Equal(RunEvents.DungeonGearChoices, list.Count));
                var shelf = RunGear.BazaarGear(run, Node(80, EventKind.Bazaar, 3), pack, 0);
                Assert.Equal(Bazaar.GearRowSlots, shelf.Row1.Count);
                Assert.All(shelf.Row1, id => Assert.Equal(level, pack.GearById(id).Level));
                Assert.All(shelf.Row2, id => Assert.Equal(85, pack.GearById(id).Level));
                Assert.Equal(level == 50 ? 0 : Bazaar.GearRowSlots, shelf.Row2.Count);
            }
        }
    }

    // ---- worn ----

    private static readonly Seat Me = new(0, 0);
    private sealed class Passer : IDuelController { public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass; }

    private static DuelPlan Plan(string school, int level, IReadOnlyList<string>? gear) =>
        new(DuelFormat.PvE, 3, new[] { new SeatPlan(school, "You") { GearIds = gear } }, new[] { new SeatPlan(school == "life" ? "fire" : "life", Difficulty: Difficulty.Easy) }) { Level = level };

    private static Combatant Wizard(string school, int level, IReadOnlyList<string>? gear) => DuelSetup.Build(Real, Plan(school, level, gear), Me, _ => new Passer()).State.TeamA[0];

    [Theory]
    [InlineData(100, "d")]
    [InlineData(100, "c")]
    [InlineData(180, "d")]
    [InlineData(180, "c")]
    public void A_whole_set_is_worth_in_a_duel_what_its_pieces_say(int level, string set)
    {
        foreach (string school in Schools)
        {
            char s = char.ToUpperInvariant(school[0]);
            string[] ids = RunGear.Slots.Select(slot => $"custom.gear.{school}-{slot}-{set}-l{level}").ToArray();
            var run = RunAt(school, level) with { GearWorn = Array.Empty<string>(), GearHealth = 0, GearBag = ids };
            run = run with { Health = RunGear.MaxHealth(run) };
            int bareHealth = run.Health;
            foreach (string id in ids) { var deal = RunGear.Equip(run, Real, id); Assert.True(deal.Ok, deal.Why); run = deal.Run; }
            Assert.Equal(ids, run.GearWorn);

            double Sum(params string[] keys) => ids.Sum(id => keys.Sum(k => InTheirWords(ById[id]).GetValueOrDefault(k)));
            var (bare, worn) = (Wizard(school, level, null), Wizard(school, level, ids));
            Assert.Equal(bareHealth + (int)Sum("hp"), RunGear.MaxHealth(run));
            Assert.Equal(bare.MaxHealth + (int)Sum("hp"), worn.MaxHealth);
            Assert.Equal(bare.MaxMana + (int)Sum("mana"), worn.MaxMana);
            Assert.Equal(Sum("damage_all", $"damage_{s}"), Percent(worn.DamageBoost + worn.DamageBySchool.GetValueOrDefault(school) - bare.DamageBoost - bare.DamageBySchool.GetValueOrDefault(school)));
            Assert.Equal(Sum("crit_all", $"crit_{s}"), worn.CritRating + worn.CritRatingBySchool.GetValueOrDefault(school) - bare.CritRating, 6);
            Assert.Equal(Sum("block_all", $"block_{s}"), worn.BlockRating + worn.BlockRatingBySchool.GetValueOrDefault(school) - bare.BlockRating, 6);

            // The item cards lie in the main deck, beside the cards of the deck itself.
            var items = RunGear.ItemCards(run, Real).Sum(c => c.Copies);
            Assert.Equal(ids.Sum(id => ById[id].ItemCards.Sum(c => c.Copies)), items);
            Assert.Equal(bare.Cards!.MainCount + items, worn.Cards!.MainCount);

            // And the duel runs to its end.
            using var duel = DuelSession.Start(Real, Plan(school, level, ids), Me, null);
            new AutoPlayer(duel, AutoPlayer.Policy.Sensible, level).Run(TimeSpan.FromSeconds(25));
            Assert.Null(duel.Error);
        }
    }

    [Fact]
    public void Every_new_piece_can_be_worn()
    {
        var runs = Schools.ToDictionary(s => s, s => RunAt(s, 180));
        int worn = 0;
        foreach (var row in AllHigh.GroupBy(g => (g.School, g.Level, Set: SetOf(g))))          // the pieces of one set and level, together
        {
            string school = row.Key.School == "universal" ? "ice" : row.Key.School;
            var run = runs[school] with { Level = row.Key.Level, GearWorn = Array.Empty<string>(), GearHealth = 0, GearBag = row.Select(g => g.Id).ToArray() };
            foreach (var g in row)
            {
                var deal = RunGear.Equip(run, Real, g.Id);
                Assert.True(deal.Ok, deal.Why);
                run = deal.Run;
                worn++;
            }
            Assert.Equal(row.Select(g => g.Id), run.GearWorn);
            Assert.Equal(row.Sum(g => g.MaxHealth), run.GearHealth);
            Assert.Equal(Wizard(school, row.Key.Level, null).MaxHealth + run.GearHealth, Wizard(school, row.Key.Level, run.GearWorn).MaxHealth);
        }
        Assert.Equal(4775 + 56, worn);
    }
}
