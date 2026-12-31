using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// 0.8.4.4, task 5.1: the 68 enemies of arcs 2 to 5 and the 12 variants, written into the card file by tools/make-high-roster.py. What is expected is read here from the research
/// itself (docs/research/enemy-scratch/picks.json, and details.json for the resists, which picks.json cuts to three schools), in this file's own words, never from what the script made.
/// Variants follow the table "Variants" of docs/w101-reference/roguelike-enemies-arcs-2-5.md; their numbers are ours (the first regular pick of the new school in the arc).
/// </summary>
public class HighRosterTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private sealed record Pick(int Arc, string Kind, int From, int To, string Name, string School, int Health, int Pips, string Power, string Crit, string Block, string Pierce,
        string Outgoing, string Weak, string Resist);

    private static string PathOf(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "ArcanaDuel.slnx"))) dir = dir.Parent;
        return Path.Combine(parts.Prepend(dir!.FullName).ToArray());
    }

    private static readonly Pick[] Picks = ReadPicks();

    private static Pick[] ReadPicks()
    {
        using var picks = JsonDocument.Parse(File.ReadAllText(PathOf("docs", "research", "enemy-scratch", "picks.json")));
        using var details = JsonDocument.Parse(File.ReadAllText(PathOf("docs", "research", "enemy-scratch", "details.json")));
        string S(JsonElement e, string name) => e.GetProperty(name).GetString()!;
        return picks.RootElement.EnumerateArray().Select(p => new Pick(p.GetProperty("arc").GetInt32(), S(p, "kind"), p.GetProperty("levels")[0].GetInt32(),
            p.GetProperty("levels")[1].GetInt32(), S(p, "name"), S(p, "school"), p.GetProperty("health").GetInt32(), p.GetProperty("pips").GetInt32(), S(p, "power"), S(p, "crit"),
            S(p, "block"), S(p, "pierce"), S(p, "outgoing"), S(p, "weak"), S(details.RootElement.GetProperty(S(p, "source")), "resist"))).ToArray();
    }

    /// <summary>The variants of the research table: arc, the enemy whose drawing it wears, its school.</summary>
    private static readonly (int Arc, string Looks, string School)[] Variants =
    {
        (2, "rogue.honking-bugle", "ice"), (2, "rogue.tin-foil-knight", "storm"), (2, "rogue.candlewick-scout", "life"),
        (3, "rogue.nutcracker-crab", "ice"), (3, "rogue.static-alley-cat", "myth"), (3, "rogue.moody-pumpkin-lantern", "fire"),
        (4, "rogue.tuba-frog", "storm"), (4, "rogue.sandcastle-landlady", "ice"), (4, "rogue.undertaker-ant", "life"),
        (5, "rogue.overfriendly-robot", "fire"), (5, "rogue.hundred-shoe-centipede", "death"), (5, "rogue.wobbly-dessert-bear", "balance"),
    };

    private static IEnumerable<CharacterDef> Arc(int arc) => Pack.Characters.Where(c => c.Roguelike?.Arc == arc);
    private static CharacterDef Of(Pick p) => Assert.Single(Arc(p.Arc), c => c.Build.Name == p.Name);
    private static double Percent(string s) => s.Length == 0 ? 0 : int.Parse(s.Replace("[All]", "").Trim('+', '%')) / 100.0;
    private static double Rating(string s) => s.Length == 0 ? 0 : int.Parse(s.Replace("[All]", ""));
    private static string SchoolOf(Pick p) => p.Name == "The Thunder Fork" ? "storm" : p.School.Split('/')[0].ToLowerInvariant();   // ours: no shadow deck, so storm

    /// <summary>The resist the character must have: the page's resists, and each weakness below 0.</summary>
    private static Dictionary<string, double> ResistOf(Pick p)
    {
        var res = Regex.Matches(p.Resist, @"\[(\w+)\](\d+)%").ToDictionary(m => m.Groups[1].Value.ToLowerInvariant(), m => int.Parse(m.Groups[2].Value) / 100.0);
        foreach (Match m in Regex.Matches(p.Weak, @"(\w+) \+(\d+)%")) res.Add(m.Groups[1].Value.ToLowerInvariant(), -int.Parse(m.Groups[2].Value) / 100.0);
        return res;
    }

    // ---- the roster ----

    [Fact]
    public void Each_arc_has_9_regular_and_3_variants_4_elite_3_or_4_miniboss_and_its_boss()
    {
        Assert.Equal(68, Picks.Length);
        foreach (int arc in new[] { 2, 3, 4, 5 })
        {
            var all = Arc(arc).ToArray();
            Assert.Equal((9, 3, 4, arc == 4 ? 4 : 3, 1), (all.Count(c => c.Roguelike!.Kind == RoguelikeKind.Regular && c.Roguelike.Looks is null),
                all.Count(c => c.Roguelike!.Kind == RoguelikeKind.Regular && c.Roguelike.Looks is not null), all.Count(c => c.Roguelike!.Kind == RoguelikeKind.Elite && !RunEnemies.IsBossSeat(c.Id)),
                all.Count(c => c.Roguelike!.Kind == RoguelikeKind.Miniboss), all.Count(c => c.Roguelike!.Kind == RoguelikeKind.Boss)));
            Assert.All(all, c => Assert.StartsWith("rogue.", c.Id));
            Assert.Equal(arc == 2 ? 3 : 0, all.Count(c => c.Roguelike!.Kind == RoguelikeKind.Elite && RunEnemies.IsBossSeat(c.Id)));     // the queen's three forms (task 5.4)
        }
    }

    [Fact]
    public void Every_pick_has_the_numbers_of_the_research()
    {
        foreach (var p in Picks)
        {
            var def = Of(p);
            var b = def.Build;
            Assert.Equal((Enum.Parse<RoguelikeKind>(p.Kind, true), p.From, p.To, (p.From + p.To + 1) / 2), (def.Roguelike!.Kind, def.Roguelike.BandFrom, def.Roguelike.BandTo, b.Level));
            Assert.Equal((SchoolOf(p), p.Health, p.Pips, 0), (b.SchoolId, b.BaseMaxHealth, b.BaseStartingPips, b.HealthPerLevel));
            Assert.Equal(Percent(p.Power), b.BasePowerPipChance, 9);
            Assert.Equal((Rating(p.Crit), Rating(p.Block)), (b.BaseCritRating, b.BaseBlockRating));
            Assert.Equal(Percent(p.Pierce), b.BasePierce, 9);
            Assert.Equal(Percent(p.Outgoing), b.BaseHealingOut, 9);
            // [task 5.4, source note 5] The queen resists Death by 80% beside her own resists.
            var resist = def.Id == "rogue.queen-spindle-silk" ? ResistOf(p).Append(new KeyValuePair<string, double>("death", 0.8)) : ResistOf(p);
            Assert.Equal(resist.OrderBy(x => x.Key), b.BaseResist.OrderBy(x => x.Key));
            Assert.Equal(p.Health, b.Build().MaxHealth);                         // no level scaling, no gear
            Assert.Empty(b.Gear);
            Assert.Equal(p.Kind == "boss", b.Cheats.Count > 0);                  // only the bosses cheat (task 5.4)
            Assert.Equal(p.Kind == "boss", b.StunImmune);                        // ours, as the arc 1 boss
            Assert.Equal(p.Kind == "boss", b.Unbeguilable);
            Assert.Null(def.Roguelike.Looks);
        }
        // The resist of a pick of many schools is all of them (picks.json keeps three): Hobby-Horse Raider resists seven.
        Assert.Equal(8, Of(Picks.Single(p => p.Name == "Hobby-Horse Raider")).Build.BaseResist.Count);
        // CONTROL: the check sees a wrong number (the two first picks differ).
        Assert.NotEqual(Picks[0].Health, Of(Picks[1]).Build.BaseMaxHealth);
    }

    [Fact]
    public void A_variant_wears_an_earlier_enemys_drawing_in_another_school_with_the_numbers_of_a_regular_of_that_school()
    {
        var variants = Pack.Characters.Where(c => c.Roguelike?.Looks is not null).ToArray();
        Assert.Equal(Variants.Select(v => (v.Arc, v.Looks, v.School)).OrderBy(v => v.Looks), variants.Select(v => (v.Roguelike!.Arc, v.Roguelike.Looks!, v.Build.SchoolId)).OrderBy(v => v.Item2));
        foreach (var v in variants)
        {
            var worn = Pack.CharacterById(v.Roguelike!.Looks!);
            Assert.True(worn.Roguelike!.Arc < v.Roguelike.Arc, $"{v.Id} wears an enemy of an earlier arc");
            Assert.NotEqual(worn.Build.SchoolId, v.Build.SchoolId);
            Assert.Equal(RoguelikeKind.Regular, v.Roguelike.Kind);
            Assert.DoesNotContain(Picks, p => p.Name == v.Build.Name);       // its own name
            Assert.NotEqual(worn.Build.Name, v.Build.Name);
            // Ours: everything else is that of the first regular pick of its school in its arc.
            var twin = Picks.First(p => p.Arc == v.Roguelike.Arc && p.Kind == "regular" && SchoolOf(p) == v.Build.SchoolId);
            var t = Of(twin);
            Assert.Equal((t.Build.Level, t.Build.BaseMaxHealth, t.Build.BaseStartingPips, t.Build.BasePowerPipChance, t.Build.BaseCritRating, t.Build.BaseBlockRating, t.Build.BasePierce),
                (v.Build.Level, v.Build.BaseMaxHealth, v.Build.BaseStartingPips, v.Build.BasePowerPipChance, v.Build.BaseCritRating, v.Build.BaseBlockRating, v.Build.BasePierce));
            Assert.Equal(ResistOf(twin).OrderBy(x => x.Key), v.Build.BaseResist.OrderBy(x => x.Key));
            Assert.Equal((twin.From, twin.To), (v.Roguelike.BandFrom, v.Roguelike.BandTo));
        }
        // Arc 1 and the picks wear their own drawing.
        Assert.All(Arc(1), c => Assert.Null(c.Roguelike!.Looks));
    }

    [Fact]
    public void No_name_of_the_source_is_in_the_card_file_and_no_two_enemies_that_share_a_fight_share_a_first_name()
    {
        var source = File.ReadAllLines(PathOf("docs", "research", "enemy-scratch", "roster.tsv")).Skip(1).Select(l => l.Split('\t')[4]).Where(n => n.Length > 0).ToHashSet();
        Assert.True(source.Count > 1000);
        var high = Pack.Characters.Where(c => c.Roguelike is { Arc: >= 2 }).ToArray();
        Assert.Equal(80 + 3 + 1, high.Length);                                     // + the queen's three forms (task 5.4) + the Gorgon Hairdresser (0.8.6.2)
        var shown = high.Select(c => c.Build.Name).Concat(high.Select(c => c.Build.Deck!.Name)).ToArray();
        Assert.DoesNotContain(shown, n => source.Contains(n) || source.Any(s => s.Contains(' ') && n.Contains(s, StringComparison.OrdinalIgnoreCase)));
        // The plates show the first name of most enemies, and two alike in one fight make the seat map rename one. Regulars and elites of an arc share fights.
        foreach (int arc in new[] { 2, 3, 4, 5 })
        {
            var firsts = Arc(arc).Where(c => c.Roguelike!.Kind is RoguelikeKind.Regular or RoguelikeKind.Elite).Select(c => c.Build.Name.Split(' ')[0]).ToList();
            Assert.Equal(firsts.Count, firsts.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        }
        // CONTROL: a source name is seen.
        Assert.Contains("Crustacean Pincer", source);
    }

    [Fact]
    public void Xp_is_the_formula_at_the_placement_level()
    {
        var high = Pack.Characters.Where(c => c.Roguelike is { Arc: >= 2 }).ToArray();
        Assert.Equal(80 + 3 + 1, high.Length);                                     // + the queen's three forms (task 5.4) + the Gorgon Hairdresser (0.8.6.2)
        Assert.All(high, c => Assert.Equal(Runs.FormulaXp(c.Roguelike!.Kind, c.Build.Level), c.Roguelike.Xp));
        // CONTROL: one level off does not match, where the chart changes between them.
        Assert.Contains(high, c => c.Roguelike!.Xp != Runs.FormulaXp(c.Roguelike.Kind, c.Build.Level + 1));
    }

    // ---- where they stand ----

    [Fact]
    public void Every_level_of_each_arc_finds_an_enemy_of_each_kind_of_that_arc()
    {
        foreach (int arc in new[] { 2, 3, 4, 5 })
        {
            var a = Arcs.For(arc);
            for (int level = a.StartLevel; level <= a.EndLevel; level++)
                foreach (var kind in new[] { RoguelikeKind.Regular, RoguelikeKind.Elite, RoguelikeKind.Miniboss })
                    foreach (double roll in new[] { 0.0, 0.999 })
                    {
                        var id = RunEnemies.Pick(Pack, arc, level, kind, roll, Array.Empty<string>());
                        Assert.NotNull(id);
                        Assert.Equal((arc, kind), (Pack.CharacterById(id!).Roguelike!.Arc, Pack.CharacterById(id!).Roguelike!.Kind));
                    }
            // A duel node of the arc seats the arc's own characters.
            for (int row = 1; row <= MapMaker.Rows; row++)
            {
                int level = MapMaker.LevelOf(a, row);
                var duel = RunDuels.Duel(Fx.RunOf("fire", level, seed: 5 + row, arc: arc), Fx.Node(level), Pack);
                Assert.All(duel.Plan.SideB, s => Assert.Equal(arc, Pack.CharacterById(s.Character!).Roguelike!.Arc));
            }
        }
        // CONTROL: the pack without its enemies finds nobody.
        Assert.Null(RunEnemies.Pick(Fx.NoEnemyContent, 2, 60, RoguelikeKind.Regular, 0.0, Array.Empty<string>()));
    }

    // ---- arc 1 ----

    /// <summary>The 17 characters and 17 decks of arc 1 as values (compact JSON of the card file's rows), hashed. Pinned from the card file as it was before task 5.1.</summary>
    private static string Arc1Hash(bool withoutTheKnightsLastRows = false)
    {
        var root = JsonNode.Parse(File.ReadAllText(PathOf("content", "starter-pack.json")))!;
        var chars = root["characters"]!.AsArray().Where(c => c!["roguelike"]?["arc"]?.GetValue<int>() == 1).ToArray();
        var decks = chars.Select(c => root["decks"]!.AsArray().Single(d => d!["id"]!.GetValue<string>() == c!["deck"]!.GetValue<string>())).ToArray();
        Assert.Equal((17, 17), (chars.Length, decks.Length));
        if (withoutTheKnightsLastRows) chars.Single(c => c!["id"]!.GetValue<string>() == "rogue.tin-foil-knight")!["roguelike"]!.AsObject().Remove("lastRows");
        string all = string.Join("\n", chars.Concat(decks).Select(n => n!.ToJsonString()));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all)));
    }

    [Fact]
    public void Arc_1_changes_in_nothing()
    {
        // Re-pinned 2026-12-20 for ONE field: Tin-Foil Knight's roguelike.lastRows (ruling item 6). Without it the rows hash to the pin of before, so nothing else moved.
        Assert.Equal("71E438F589B453450C10F412169BDC9B09B06B6D747BF4D4931406474D975570", Arc1Hash());
        Assert.Equal("FAF82A00C7E451AC8179131E1675FD7203F8B0165EFFD8B1DD32880D1652DACA", Arc1Hash(withoutTheKnightsLastRows: true));
    }

    // ---- they can play ----

    [Fact]
    public void Every_new_deck_is_our_cards_of_its_school_at_its_level_and_plays_against_a_computer_wizard()
    {
        var high = Pack.Characters.Where(c => c.Roguelike is { Arc: >= 2 }).ToArray();
        foreach (var def in high)
        {
            var deck = def.Build.Deck!;
            Assert.Equal($"deck.rogue.{def.Id["rogue.".Length..]}", deck.Id);
            Assert.Equal(def.Build.SchoolId, deck.School);
            Assert.Empty(deck.SideCards);
            Assert.All(deck.Cards, c =>
            {
                var s = Pack.Spell(c.SpellId);
                Assert.Equal(def.Build.SchoolId, s.SchoolId);
                Assert.True(s.Level is int lv && lv <= def.Build.Level, $"{def.Id}: {s.Id} level {s.Level}");
                Assert.True(s.GoesInDecks && s.Version is null && s.ShadowPips == 0 && s.SchoolPips.Count == 0, $"{def.Id}: {s.Id} is a plain card");
                Assert.True(c.Copies <= DeckRules.CopyLimit(deck, s));
            });
            Assert.True(DeckRules.CanBePlayed(Pack, deck, DuelFormat.PvE, def.Build.Level), def.Id);
            if (def.Roguelike!.Kind is RoguelikeKind.Regular or RoguelikeKind.Elite)
                Assert.DoesNotContain(deck.Cards, c => Pack.Spell(c.SpellId).Effects.Any(e => e is SummonEffect));      // U6: no minions below a miniboss
        }
        // Each one in three duels against a Medium computer wizard of its level (both sides computer): nothing throws, every duel ends, the enemy casts. A short duel may end
        // before the enemy casts anything (a 3-round loss with a hand it kept), so the casts are counted over its three duels.
        foreach (var def in high)
        {
            int casts = 0;
            for (int seed = 1; seed <= 3; seed++)
            {
                int level = def.Build.Level;
                var plan = new DuelPlan(DuelFormat.PvE, seed * 7919 + level, new[] { new SeatPlan("balance") { Level = level } },
                    new[] { new SeatPlan(def.Build.SchoolId) { Character = def.Id, ReshuffleWhenEmpty = true } }) { Level = level, StartingTeam = 0 };
                var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => DuelSetup.TakeOver(Pack, "balance", plan.Format, level));
                var enemy = built.State.TeamB[0];
                var end = new DuelEngine(new SeededRandom(plan.Seed)).Run(built.State, built.Controllers, 100, plan.Format, built.StartingTeam, ev =>
                {
                    if (ev is DuelEvent.SpellCast cast && ReferenceEquals(cast.Result.Caster, enemy)) casts++;
                });
                Assert.True(end.Rounds <= 100, def.Id);
            }
            Assert.True(casts > 0, $"{def.Id} cast nothing in three duels");
        }
    }
}
