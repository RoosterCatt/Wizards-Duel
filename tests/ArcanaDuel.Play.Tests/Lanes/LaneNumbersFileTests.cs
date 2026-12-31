using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Lanes;
using Xunit;

namespace ArcanaDuel.Play.Tests.Lanes;

/// <summary>They change the numbers everybody reads, so nothing else runs beside them.</summary>
[CollectionDefinition("Own numbers", DisableParallelization = true)]
public sealed class OwnNumbersCollection;

/// <summary>The player's own monsters and minions from the website (user, 2026-12-30: "make the monsterduels spells out, spells in page you made more customizable for myself incase I wanted to change things").</summary>
[Collection("Own numbers")]
public sealed class LaneNumbersFileTests : IDisposable
{
    private static readonly ContentPack Plain = SampleContent.StarterPack;
    public void Dispose() => LaneNumbers.Use(null);

    private static string File(string monsters, string minions = "") => $$"""{"format":"wizardsduel-monster-duels","version":1,"monsters":[{{monsters}}],"minions":[{{minions}}]}""";
    private const string Bunny = """{"id":"rogue.wandering-dust-bunny","cost":2,"health":777,"damage":150,"kind":"heal","hits":["2x fire.spark"],"helps":[]}""";
    private const string Fairy = """{"id":"minion.fairy","cost":3,"kind":"heal","health":1234,"power":200,"spells":["life.honeydew-draught","self:ice.bastion-pane"]}""";

    [Fact]
    public void A_changed_monster_and_minion_play_as_the_file_says()
    {
        var mine = LaneNumbers.Parse(File(Bunny, Fairy), Plain)!;
        Assert.Empty(mine.Left);
        Assert.Equal((1, 1), (mine.Monsters.Count, mine.Minions.Count));
        LaneNumbers.Use(mine);

        var card = LaneCards.Of("rogue.wandering-dust-bunny");
        Assert.Equal((2, 777, 150, LaneKind.Heal), (card.Cost, card.Health, card.Damage, card.Kind));
        Assert.Equal(98, LaneCards.All.Count);
        Assert.Equal(LaneCards.All.OrderBy(c => c.Cost).Select(c => c.Cost), LaneCards.All.Select(c => c.Cost));
        var pack = LanePack.Make(Plain);
        // Only what the file names: no help means no help, not the usual one.
        Assert.Equal([("fire.spark", 2)], pack.Characters.First(c => c.Id == card.Id).Build.Deck!.Cards.Select(c => (c.SpellId, c.Copies)));
        var fairy = pack.Minions.First(m => m.Id == "minion.fairy");
        Assert.Equal((3, 1234), (LaneCards.GuardCost(fairy), LanePack.GuardHealth(fairy)));
        Assert.Equal([MinionAim.Wizard, MinionAim.Self], fairy.Ways.Single().Select(s => s.Aim));

        LaneNumbers.Use(null);
        Assert.NotEqual(777, LaneCards.Of(card.Id).Health);
        Assert.Equal(LaneNumbers.Standard.Monsters, LaneCards.All);
    }

    [Theory]
    [InlineData("""{"id":"rogue.nobody","cost":2,"health":777,"damage":150,"kind":"heal","hits":["2x fire.spark"],"helps":[]}""")]
    [InlineData("""{"id":"rogue.wandering-dust-bunny","cost":0,"health":777,"damage":150,"kind":"heal","hits":["2x fire.spark"],"helps":[]}""")]
    [InlineData("""{"id":"rogue.wandering-dust-bunny","cost":2,"health":0,"damage":150,"kind":"heal","hits":["2x fire.spark"],"helps":[]}""")]
    [InlineData("""{"id":"rogue.wandering-dust-bunny","cost":2,"health":777,"damage":150,"kind":"heal","hits":[],"helps":[]}""")]
    [InlineData("""{"id":"rogue.wandering-dust-bunny","cost":2,"health":777,"damage":150,"kind":"heal","hits":["2x no.such-spell"],"helps":[]}""")]
    [InlineData("""{"id":"rogue.wandering-dust-bunny","cost":2,"health":777,"damage":150,"kind":"heal","hits":["99x fire.spark"],"helps":[]}""")]
    [InlineData("""{"id":"rogue.wandering-dust-bunny","cost":2,"health":777,"damage":150,"kind":"heal","hits":["2x fire.spark"],"helps":["1x fire.spark"]}""")]
    [InlineData("""{"id":"rogue.wandering-dust-bunny","cost":2,"health":777,"damage":150,"kind":77,"hits":["2x fire.spark"],"helps":[]}""")]
    [InlineData("""{"id":null}""")]
    [InlineData("null")]
    public void One_that_can_not_be_played_stays_as_it_is_and_the_others_count(string wrong)
    {
        var mine = LaneNumbers.Parse(File(wrong + "," + """{"id":"rogue.pebble-pirate","cost":1,"health":500,"damage":90,"kind":"attack","hits":["3x life.sproutling"],"helps":[]}""".Replace("life.sproutling", LifeHit)), Plain)!;
        Assert.Equal("rogue.pebble-pirate", Assert.Single(mine.Monsters).Id);
        Assert.Single(mine.Left);
    }
    private static string LifeHit => LanePack.Make(Plain).Characters.First(c => c.Id == "rogue.pebble-pirate").Build.Deck!.Cards.First(c => LaneCards.Hurts(Plain.AnySpell(c.SpellId)!)).SpellId;

    [Theory]
    [InlineData("""{"id":"minion.fairy","cost":11,"kind":"heal","health":1234,"power":200,"spells":["life.honeydew-draught"]}""")]
    [InlineData("""{"id":"minion.fairy","cost":3,"kind":"boss","health":1234,"power":200,"spells":["life.honeydew-draught"]}""")]
    [InlineData("""{"id":"minion.fairy","cost":3,"kind":"heal","health":1234,"power":200,"spells":[]}""")]
    [InlineData("""{"id":"minion.fairy","cost":3,"kind":"heal","health":1234,"power":200,"spells":["no.such-spell"]}""")]
    public void A_minion_that_can_not_be_played_stays_as_it_is(string wrong)
    {
        var mine = LaneNumbers.Parse(File("", wrong), Plain)!;
        Assert.Empty(mine.Minions);
        Assert.Single(mine.Left);
    }

    [Theory]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("[]")]
    [InlineData("""{"format":"something-else","version":1}""")]
    [InlineData("""{"format":"wizardsduel-monster-duels","version":2,"monsters":[]}""")]
    public void Another_file_is_no_file(string text) => Assert.Null(LaneNumbers.Parse(text, Plain));

    [Fact]
    public void Everything_the_game_has_itself_can_stand_in_the_file()
    {
        // The page writes a monster whole, also when only its health was changed.
        var pack = LanePack.Make(Plain);
        string Line(LaneCard c)
        {
            var cards = pack.Characters.First(x => x.Id == c.Id).Build.Deck!.Cards.ToLookup(d => LaneCards.Hurts(pack.AnySpell(d.SpellId)!), d => $"\"{d.Copies}x {d.SpellId}\"");
            return $$"""{"id":"{{c.Id}}","cost":{{c.Cost}},"health":{{c.Health}},"damage":{{c.Damage}},"kind":"{{c.Kind}}","hits":[{{string.Join(",", cards[true])}}],"helps":[{{string.Join(",", cards[false])}}]}""";
        }
        string One(LaneMinion m) => $$"""{"id":"{{m.Id}}","cost":{{m.Cost}},"kind":"{{m.Kind}}","health":{{m.Health}},"power":{{m.Power}},"spells":[{{string.Join(",", m.Spells.Select(s => $"\"{s}\""))}}]}""";
        var mine = LaneNumbers.Parse(File(string.Join(",", LaneCards.All.Select(Line)), string.Join(",", LaneMinions.All.Select(One))), Plain)!;
        Assert.Empty(mine.Left);
        Assert.Equal((98, 48), (mine.Monsters.Count, mine.Minions.Count));
        LaneNumbers.Use(mine);
        var again = LanePack.Make(Plain);
        foreach (var c in LaneCards.All) Assert.Equal(Deck(pack, c.Id), Deck(again, c.Id));
        static string Deck(ContentPack of, string id) => string.Join(" ", of.Characters.First(x => x.Id == id).Build.Deck!.Cards.Select(d => $"{d.Copies}{d.SpellId}").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_minion_can_have_its_spells_of_the_other_modes()
    {
        string One(MinionKind m) => $$"""{"id":"{{m.Id}}","cost":1,"kind":"attack","health":500,"power":100,"spells":[{{string.Join(",", m.Ways.SelectMany(w => w).SelectMany(s => s.Spells).Select(s => s.Id).Distinct().Take(12).Select(s => $"\"{s}\""))}}]}""";
        var mine = LaneNumbers.Parse(File("", string.Join(",", Plain.Minions.Select(One))), Plain)!;
        Assert.Empty(mine.Left);
        LaneNumbers.Use(mine);
        // They fight, all of them, and the match knows what each one does.
        var pack = LanePack.Make(Plain);
        foreach (var m in pack.Minions)
        {
            Assert.All(LaneWords.Of(m), s => Assert.NotEmpty(s.Does + s.Signs));
            Assert.InRange(LaneDuel.WorkOut(pack, 5, [new(1, 0, 0, LanePack.GuardSeat(m.Id, 500), 1), LaneKit.Monster(2, 1, 0, LaneKit.Cheap)], false).Winner ?? 0, 0, 1);
        }
    }

    [Fact]
    public void A_deck_by_chance_is_whole_even_when_everything_is_dear()
    {
        string all = string.Join(",", LaneCards.All.Select(c => Bunny.Replace("rogue.wandering-dust-bunny", c.Id).Replace("\"cost\":2", "\"cost\":9")));
        string minions = string.Join(",", LaneMinions.All.Select(m => Fairy.Replace("minion.fairy", m.Id).Replace("\"cost\":3", "\"cost\":10")));
        LaneNumbers.Use(LaneNumbers.Parse(File(all, minions), Plain));
        var pack = LanePack.Make(Plain);
        for (int seed = 1; seed <= 20; seed++) Assert.Null(LaneDeck.Random(pack, seed).WhyNot(pack));
        foreach (var deck in LaneDeck.RandomTeams(pack, 3)) Assert.Null(deck.WhyNot(pack));
    }

    [Fact]
    public void Two_of_the_same_come_once_the_last_one_counts()
    {
        var mine = LaneNumbers.Parse(File(Bunny + "," + Bunny.Replace("777", "888")), Plain)!;
        Assert.Equal(888, Assert.Single(mine.Monsters).Health);
    }
}
