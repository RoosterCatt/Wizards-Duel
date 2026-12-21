using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>A boss's sheet in the card file (boss-4v8.md, 0.8.3): damage and healing boosts and the two immunities reach the fighter and
/// survive save and load.</summary>
public class BossSheetTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    [Fact]
    public void The_challenge_balance_boss_has_the_sheet_of_the_source()
    {
        var c = Pack.CharacterById("boss.balance.challenge").Build.Build();
        Assert.Equal((13860, 2), (c.MaxHealth, c.Pips.Count));
        Assert.Equal((1.37, 0.42, 0.47), (c.DamageBoost, c.HealingOut, c.HealingIn));
        Assert.Equal((227.0, 244.0, 0.27), (c.CritRating, c.BlockRating, c.Pierce));
        Assert.Equal((0.0, 0.0), (c.CritChance, c.BlockChance));
        Assert.Equal(0.73, c.ResistFor("balance"), 9);
        Assert.Equal(0.0, c.ResistFor("fire"), 9);
        Assert.True(c.StunImmune && c.Unbeguilable);
        var wizard = Pack.CharacterById("char.tobias-pennyweight").Build.Build();
        Assert.False(wizard.StunImmune || wizard.Unbeguilable);                                  // control: a wizard has neither
        Assert.Equal((0.0, 0.0, 0.0), (wizard.DamageBoost, wizard.HealingOut, wizard.HealingIn));
    }

    [Fact]
    public void Every_boss_has_ratings_and_no_plain_chance()
    {
        var bosses = Pack.Characters.Where(c => c.Id.StartsWith("boss.", StringComparison.Ordinal)).ToArray();
        Assert.Equal(16, bosses.Length);
        Assert.All(bosses, b => Assert.Equal((0.0, 0.0), (b.Build.BaseCritChance, b.Build.BaseBlockChance)));
        Assert.All(bosses.Where(b => b.Id.EndsWith(".challenge", StringComparison.Ordinal)), b => Assert.Equal((227.0, 244.0), (b.Build.BaseCritRating, b.Build.BaseBlockRating)));
        var plain = Pack.CharacterById("boss.death").Build;
        Assert.Equal((74.0, 248.0), (plain.BaseCritRating, plain.BaseBlockRating));
        var brawler = Pack.CharacterById("char.ashen-brawler").Build;                            // control: no boss keeps its chance
        Assert.Equal((0.05, 0.0), (brawler.BaseCritChance, brawler.BaseCritRating));
        Assert.Contains(Pack.Shapes, s => s.CritChance > 0);
    }

    [Fact]
    public void The_sheets_survive_save_and_load()
    {
        string text = ContentPackWriter.Serialize(Pack);
        Assert.Contains("\"stunImmune\": true", text);
        Assert.Contains("\"damageBoost\": 1.37", text);
        var again = ContentPackLoader.Load(text);
        foreach (var boss in Pack.Characters.Where(c => c.Id.StartsWith("boss.", StringComparison.Ordinal)))
        {
            var (a, b) = (boss.Build, again.CharacterById(boss.Id).Build);
            Assert.Equal((a.StunImmune, a.Unbeguilable, a.BaseDamageBoost, a.BaseHealingOut, a.BaseHealingIn, (a.BaseCritRating, a.BaseBlockRating), a.BaseMaxHealth, a.Deck!.Id),
                         (b.StunImmune, b.Unbeguilable, b.BaseDamageBoost, b.BaseHealingOut, b.BaseHealingIn, (b.BaseCritRating, b.BaseBlockRating), b.BaseMaxHealth, b.Deck!.Id));
        }
    }

    [Theory]
    [InlineData("-1.5", false)]
    [InlineData("-1", true)]
    [InlineData("2.5", true)]
    public void A_boost_may_pass_all_but_not_cut_more_than_all(string boost, bool fine)
    {
        string text = ContentPackWriter.Serialize(Pack).Replace("\"damageBoost\": 1.37", $"\"damageBoost\": {boost}");
        if (fine) Assert.NotNull(ContentPackLoader.Load(text));
        else Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(text));
    }
}

/// <summary>The spells only bosses have (boss-4v8.md, 0.8.3): a list of their own in the card file, in the bosses' decks only.</summary>
public class BossSpellTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    [Fact]
    public void They_are_apart_from_the_cards_and_found_by_any_spell()
    {
        Assert.Equal(11 + 23 + 32, Pack.BossSpells.Count);                                    // 11 in their decks, 23 only their cheats cast; 32 of the arc bosses (0.8.4.4 task 5.4), 2 of them given cards
        Assert.All(Pack.BossSpells, s => Assert.DoesNotContain(Pack.Spells, c => c.Id == s.Id));
        Assert.Equal("Bedtime Tonic", Pack.AnySpell("boss.bedtime-tonic")!.Name);
        Assert.Throws<KeyNotFoundException>(() => Pack.Spell("boss.bedtime-tonic"));          // control: no card of that name
        Assert.All(Pack.Decks.Where(d => !d.Id.StartsWith("deck.boss-", StringComparison.Ordinal)),
            d => Assert.DoesNotContain(d.Cards.Concat(d.SideCards), c => c.SpellId.StartsWith("boss.", StringComparison.Ordinal)));
        Assert.Contains(Pack.Decks.Single(d => d.Id == "deck.boss-death").Cards, c => c.SpellId == "boss.bedtime-tonic");
    }

    [Theory]
    [InlineData(1, 105, 1)]
    [InlineData(4, 420, 4)]
    [InlineData(7, 420, 4)]      // the most is 4 pips: 105, 210, 315 or 420 (S6)
    public void A_natural_attack_takes_at_most_four_pips(int held, int damage, int paid)
    {
        var cast = Pack.AnySpell("boss.stern-finger-wag")!.ForPips(held);
        Assert.Equal(damage, ((DamageEffect)cast.Effects[0]).Min);
        Assert.Equal(paid, cast.PipCost);
        var plain = Pack.Spell("balance.speeding-ticket").ForPips(held);                      // control: an X card without a most takes all
        Assert.Equal(held, plain.PipCost);
    }

    [Fact]
    public void They_survive_save_and_load()
    {
        string text = ContentPackWriter.Serialize(Pack);
        Assert.Contains("\"bossSpells\"", text);
        Assert.Contains("\"mostPips\": 4", text);
        var again = ContentPackLoader.Load(text);
        Assert.Equal(Pack.BossSpells.Select(s => (s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, s.IsX, s.MostPips)),
                     again.BossSpells.Select(s => (s.Id, s.Name, s.SchoolId, s.PipCost, s.Accuracy, s.IsX, s.MostPips)));
        Assert.Equal(3, again.AnySpell("boss.bedtime-tonic")!.Effects.Count);
    }

    [Theory]
    [InlineData("id", "death.bad-smell")]      // an id a card has
    [InlineData("mostPips", "2")]              // a most on a card that is not X
    public void A_boss_spell_that_can_not_be_is_refused(string field, string value)
    {
        var file = System.Text.Json.Nodes.JsonNode.Parse(ContentPackWriter.Serialize(Pack))!;
        var audit = file["bossSpells"]!.AsArray().First(s => (string?)s!["id"] == "boss.group-audit")!;
        Assert.NotNull(ContentPackLoader.Load(file.ToJsonString()));                         // control
        audit[field] = field == "id" ? value : int.Parse(value);
        var no = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(file.ToJsonString()));
        Assert.Contains(field == "id" ? "duplicate spell id 'death.bad-smell'" : "mostPips is for an X card", no.Message);
    }
}
