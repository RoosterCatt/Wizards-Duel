using System.Text;
using System.Text.Json;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// The wizard level in a card's level box (<see cref="Spell.Level"/>, update 0.8.4.2): the card's own <c>pvpLevel</c>, else the number of
/// the card-levels research (<c>docs/w101-reference/roguelike-card-levels.json</c>, embedded here so the expected numbers do not come from
/// the file the game loads, <c>content/card-levels.json</c>). A version without a level of its own takes the level of its card.
/// </summary>
public class CardLevelTests
{
    // E7/U24: the website-lane overlay changes runtime Level/PvPLevel; this golden verifies the authored card file / card-levels research, so it loads the pre-overlay pack. The overlay is pinned by CardLaneTests.
    private static readonly ContentPack Pack = SampleContent.StarterPackNoLanes;

    /// <summary>The research: id to (level or null, group "level" / "version" / "never").</summary>
    private static readonly Dictionary<string, (int? Level, string Group)> Research = ReadResearch();

    private static Dictionary<string, (int? Level, string Group)> ReadResearch()
    {
        using var stream = typeof(CardLevelTests).Assembly.GetManifestResourceStream("roguelike-card-levels.json")!;
        using var doc = JsonDocument.Parse(stream);
        return doc.RootElement.GetProperty("records").EnumerateArray().ToDictionary(
            r => r.GetProperty("id").GetString()!,
            r => (r.GetProperty("level") is { ValueKind: JsonValueKind.Number } n ? (int?)n.GetInt32() : null, r.GetProperty("group").GetString()!));
    }

    /// <summary>A card a reward (the bazaar, a chest) may give: one that goes in decks and has a level from 1 to 180 (not none, not the 190 ones).</summary>
    private static bool Rewardable(Spell s) => s.GoesInDecks && s.Level is >= 1 and <= 180;

    [Fact]
    public void EveryRewardableCard_HasLevel()
    {
        // Every card is one of two kinds: it has a pvpLevel, or the research says its level (never both, never neither).
        var withPvp = Pack.Spells.Where(s => s.PvPLevel is not null).ToList();
        Assert.Equal(358, Research.Count);
        Assert.Equal(261, Research.Values.Count(r => r.Level is not null));
        Assert.Equal(Pack.Spells.Count(s => !s.ItemOnly), withPvp.Count + Research.Count);       // C7: an item card has neither (it has no level box)
        Assert.All(Pack.Spells.Where(s => s.ItemOnly), s => Assert.Null(s.Level));
        Assert.All(Research.Keys, id => Assert.Null(Pack.Spell(id).PvPLevel));

        // A pvpLevel is the level (and Level is not a different number).
        Assert.NotEmpty(withPvp);
        Assert.All(withPvp, s => Assert.Equal(s.PvPLevel, s.Level));

        // The 261 cards of the research get their number, and the 97 it has none for stay without.
        foreach (var (id, research) in Research)
            Assert.Equal(research.Level, Pack.Spell(id).Level);

        // Who is rewardable, worked out from the two sources and not from Level: a level 1 to 180 and a place in decks.
        var expected = withPvp.Where(s => s.PvPLevel is >= 1 and <= 180 && s.GoesInDecks).Select(s => s.Id)
            .Concat(Research.Where(r => r.Value.Level is >= 1 and <= 180 && Pack.Spell(r.Key).GoesInDecks).Select(r => r.Key)).Order().ToArray();
        var rewardable = Pack.Spells.Where(Rewardable).Select(s => s.Id).Order().ToArray();
        Assert.Equal(expected, rewardable);
        Assert.Equal(870, rewardable.Length);       // counted from the two JSON files by a script: 1127 cards, 97 with no level, 8 above 180 or 0, 144 made only by fusing

        // The ones that must never be a reward: no level, level 190 (above the cap of 180) and level 0.
        var none = Research.Where(r => r.Value.Level is null).Select(r => r.Key).ToArray();
        var high = Pack.Spells.Where(s => s.Level is > 180 or < 1).ToArray();
        Assert.Equal(97, none.Length);
        Assert.Contains(high, s => s.Level == 190);
        Assert.Contains(high, s => s.Level == 0);
        Assert.All(none, id => Assert.False(Rewardable(Pack.Spell(id)), id));
        Assert.All(high, s => Assert.False(Rewardable(s), s.Id));

        // CONTROL: a known rewardable card is rewardable, and loses that when its level goes, is 190 or is 0.
        var cinder = Pack.Spell("fire.cinder-strike");
        Assert.Equal(10, cinder.Level);
        Assert.True(Rewardable(cinder));
        Assert.False(Rewardable(cinder with { Level = null }));
        Assert.False(Rewardable(cinder with { Level = 190 }));
        Assert.False(Rewardable(cinder with { Level = 0 }));
        Assert.True(Rewardable(cinder with { Level = 180 }));
    }

    [Fact]
    public void Version_TakesBaseLevel()
    {
        // The 45 versions with no pvpLevel of their own: the level of their card, 6 of them without any.
        var plain = Pack.Spells.Where(s => s.VersionOf is not null && s.PvPLevel is null).ToArray();
        Assert.Equal(45, plain.Length);
        Assert.Equal(6, plain.Count(s => s.Level is null));
        Assert.All(plain, s => Assert.Equal(Pack.Spell(s.VersionOf!).Level, s.Level));
        Assert.All(plain, s => Assert.Equal("version", Research[s.Id].Group));

        // Hand-worked: Cinder Strike is level 10, so are B and C; Runaway Sleigh has no level, so B has none.
        Assert.Equal((10, 10, 10), (Pack.Spell("fire.cinder-strike").Level, Pack.Spell("fire.cinder-strike.b").Level, Pack.Spell("fire.cinder-strike.c").Level));
        Assert.Null(Pack.Spell("ice.runaway-sleigh").Level);
        Assert.Null(Pack.Spell("ice.runaway-sleigh.b").Level);

        // A version that has its own pvpLevel keeps it: Glacier Ram is 30, its C needs 60.
        Assert.Equal((30, 60), (Pack.Spell("ice.glacier-ram").Level, Pack.Spell("ice.glacier-ram.c").Level));

        // The loader does it, not only the research's own rows for versions: leave the versions out of the map and they still take their card's level.
        var map = Research.Where(r => r.Value.Level is not null).ToDictionary(r => r.Key, r => r.Value.Level!.Value);
        var versionsOut = map.Where(r => !r.Key.EndsWith(".b", StringComparison.Ordinal) && !r.Key.EndsWith(".c", StringComparison.Ordinal)).ToDictionary(r => r.Key, r => r.Value);
        Assert.True(versionsOut.Count < map.Count);
        var loaded = Load(versionsOut);
        Assert.Equal((10, 10), (loaded.Spell("fire.cinder-strike.b").Level, loaded.Spell("fire.cinder-strike.c").Level));
        Assert.All(plain, s => Assert.Equal(s.Level, loaded.Spell(s.Id).Level));

        // CONTROL: take the card out of the map too, and its versions have none (they do not read a level out of nowhere).
        var cardOut = Load(versionsOut.Where(r => r.Key != "fire.cinder-strike").ToDictionary(r => r.Key, r => r.Value));
        Assert.Null(cardOut.Spell("fire.cinder-strike").Level);
        Assert.Null(cardOut.Spell("fire.cinder-strike.b").Level);
        // and with no map at all (a pack loaded by hand) a card keeps only its pvpLevel.
        var bare = ContentPackLoader.Load(ContentPackWriter.Serialize(Pack));
        Assert.Null(bare.Spell("fire.cinder-strike.b").Level);
        Assert.Equal(60, bare.Spell("ice.glacier-ram.c").Level);
    }

    private static ContentPack Load(IReadOnlyDictionary<string, int> map)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(ContentPackWriter.Serialize(Pack)));
        return ContentPackLoader.Load(stream, map);
    }
}
