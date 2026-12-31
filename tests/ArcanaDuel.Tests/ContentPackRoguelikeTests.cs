using ArcanaDuel.Content;

namespace ArcanaDuel.Tests;

/// <summary>
/// C6: the <c>roguelike</c> block of a character (kind, arc, xp and the band of map levels). Optional: a character without it is unchanged. The template is
/// the one of <see cref="ContentPackCharacterEncounterTests"/> with the block on <c>char.min</c>; each negative test mutates it and the control loads it.
/// </summary>
public class ContentPackRoguelikeTests
{
    private static string J(string singleQuoted) => singleQuoted.Replace('\'', '"');
    private static readonly string Block = J("'roguelike': { 'kind': 'elite', 'arc': 2, 'xp': 640, 'bandFrom': 7, 'bandTo': 11 }");
    private const string Plain = "\"base\": { \"maxHealth\": 120 } }";

    private static string With(string roguelike) =>
        ContentPackCharacterEncounterTests.Good.Replace(Plain, $"\"base\": {{ \"maxHealth\": 120 }}, {roguelike} }}");

    private static ContentValidationException Reject(string roguelike) =>
        Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(With(roguelike)));

    [Fact]
    public void Control_the_template_with_a_good_block_loads_and_maps_every_field()
    {
        Assert.Contains("roguelike", With(Block));                       // the replace found its place
        var pack = ContentPackLoader.Load(With(Block));
        var info = pack.CharacterById("char.min").Roguelike!;
        Assert.Equal((RoguelikeKind.Elite, 2, 640L, 7, 11), (info.Kind, info.Arc, info.Xp, info.BandFrom, info.BandTo));
    }

    [Fact]
    public void Absent_block_is_null_for_every_character_and_the_starter_packs_old_ones()
    {
        Assert.All(ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good).Characters, c => Assert.Null(c.Roguelike));
        // The characters that were there before C6 stay as they were; only the rogue.* ones have the block.
        var starter = SampleContent.StarterPack.Characters;
        Assert.All(starter.Where(c => !c.Id.StartsWith("rogue.", StringComparison.Ordinal)), c => Assert.Null(c.Roguelike));
        Assert.All(starter.Where(c => c.Id.StartsWith("rogue.", StringComparison.Ordinal)), c => Assert.NotNull(c.Roguelike));
    }

    [Fact]
    public void Band_left_out_means_the_characters_own_level()
    {
        var pack = ContentPackLoader.Load(With(J("'roguelike': { 'kind': 'boss', 'arc': 1, 'xp': 5 }")));
        var info = pack.CharacterById("char.min").Roguelike!;
        Assert.Equal(RoguelikeKind.Boss, info.Kind);
        Assert.Equal((1, 1), (info.BandFrom, info.BandTo));              // char.min has no level: 1
    }

    [Theory]
    [InlineData("regular", RoguelikeKind.Regular)]
    [InlineData("elite", RoguelikeKind.Elite)]
    [InlineData("miniboss", RoguelikeKind.Miniboss)]
    [InlineData("boss", RoguelikeKind.Boss)]
    public void Every_kind_is_read(string word, RoguelikeKind kind) =>
        Assert.Equal(kind, ContentPackLoader.Load(With($"\"roguelike\": {{ \"kind\": \"{word}\", \"arc\": 1, \"xp\": 5 }}")).CharacterById("char.min").Roguelike!.Kind);

    [Fact]
    public void Round_trip_through_the_writer_keeps_the_block()
    {
        var pack = ContentPackLoader.Load(With(Block));
        string json = ContentPackWriter.Serialize(pack);
        Assert.Contains("\"roguelike\"", json);
        Assert.Contains("\"kind\": \"elite\"", json);
        var again = ContentPackLoader.Load(json);
        Assert.Equal(pack.CharacterById("char.min").Roguelike, again.CharacterById("char.min").Roguelike);
        // A band that is the character's own level is not written, and comes back the same.
        var own = ContentPackLoader.Load(With(J("'roguelike': { 'kind': 'regular', 'arc': 3, 'xp': 9 }")));
        string ownJson = ContentPackWriter.Serialize(own);
        Assert.DoesNotContain("bandFrom", ownJson);
        Assert.Equal(own.CharacterById("char.min").Roguelike, ContentPackLoader.Load(ownJson).CharacterById("char.min").Roguelike);
        // CONTROL: a pack without the block writes none (and the other characters are untouched).
        Assert.DoesNotContain("roguelike", ContentPackWriter.Serialize(ContentPackLoader.Load(ContentPackCharacterEncounterTests.Good)));
    }

    [Fact]
    public void The_starter_pack_round_trips_its_101_enemies()
    {
        var pack = SampleContent.StarterPack;
        var again = ContentPackLoader.Load(ContentPackWriter.Serialize(pack));
        var rogue = pack.Characters.Where(c => c.Roguelike is not null).ToArray();
        Assert.Equal(17 + 68 + 12 + 3 + 1, rogue.Length);                    // arc 1, the picks of arcs 2 to 5 and their 12 variants (task 5.1), the queen's 3 forms (task 5.4), the Gorgon Hairdresser
        Assert.Equal(12, rogue.Count(c => c.Roguelike!.Looks is not null));
        Assert.Equal(rogue.Select(c => c.Roguelike), rogue.Select(c => again.CharacterById(c.Id).Roguelike));
    }

    // ---- looks (0.8.4.4 task 5.1): the enemy whose drawing a variant wears ----

    [Fact]
    public void Looks_is_read_written_back_and_absent_is_null()
    {
        Assert.Null(ContentPackLoader.Load(With(Block)).CharacterById("char.min").Roguelike!.Looks);
        var pack = ContentPackLoader.Load(With(J("'roguelike': { 'kind': 'regular', 'arc': 2, 'xp': 9, 'looks': 'char.min' }")));
        Assert.Equal("char.min", pack.CharacterById("char.min").Roguelike!.Looks);
        string json = ContentPackWriter.Serialize(pack);
        Assert.Contains("\"looks\": \"char.min\"", json);
        Assert.Equal(pack.CharacterById("char.min").Roguelike, ContentPackLoader.Load(json).CharacterById("char.min").Roguelike);
        // CONTROL: without it nothing is written.
        Assert.DoesNotContain("looks", ContentPackWriter.Serialize(ContentPackLoader.Load(With(Block))));
    }

    [Fact]
    public void Looks_must_name_an_enemy_that_exists()
    {
        Assert.Contains(Reject(J("'roguelike': { 'kind': 'regular', 'arc': 2, 'xp': 9, 'looks': 'char.nobody' }")).Errors,
            e => e.Contains("char.min") && e.Contains("roguelike.looks") && e.Contains("char.nobody"));
        // char.full exists, but it is no enemy of a run (no roguelike block).
        Assert.Contains(Reject(J("'roguelike': { 'kind': 'regular', 'arc': 2, 'xp': 9, 'looks': 'char.full' }")).Errors,
            e => e.Contains("char.min") && e.Contains("roguelike.looks") && e.Contains("char.full"));
    }

    [Theory]
    [InlineData("'roguelike': { 'kind': 'legendary', 'arc': 1, 'xp': 5 }", "unknown roguelike kind 'legendary'")]
    [InlineData("'roguelike': { 'kind': '3', 'arc': 1, 'xp': 5 }", "unknown roguelike kind '3'")]
    [InlineData("'roguelike': { 'arc': 1, 'xp': 5 }", "roguelike.kind")]
    [InlineData("'roguelike': { 'kind': 'elite', 'xp': 5 }", "roguelike.arc")]
    [InlineData("'roguelike': { 'kind': 'elite', 'arc': 6, 'xp': 5 }", "roguelike.arc must be 1 to 5")]
    [InlineData("'roguelike': { 'kind': 'elite', 'arc': 0, 'xp': 5 }", "roguelike.arc must be 1 to 5")]
    [InlineData("'roguelike': { 'kind': 'elite', 'arc': 1 }", "roguelike.xp")]
    [InlineData("'roguelike': { 'kind': 'elite', 'arc': 1, 'xp': 0 }", "roguelike.xp must be >= 1")]
    [InlineData("'roguelike': { 'kind': 'elite', 'arc': 1, 'xp': 5, 'bandFrom': 3 }", "come together")]
    [InlineData("'roguelike': { 'kind': 'elite', 'arc': 1, 'xp': 5, 'bandTo': 3 }", "come together")]
    [InlineData("'roguelike': { 'kind': 'elite', 'arc': 1, 'xp': 5, 'bandFrom': 9, 'bandTo': 3 }", "must not be below bandFrom")]
    [InlineData("'roguelike': { 'kind': 'elite', 'arc': 1, 'xp': 5, 'bandFrom': 0, 'bandTo': 3 }", "bandFrom must be >= 1")]
    [InlineData("'roguelike': { 'kind': 'miniboss', 'arc': 2, 'xp': 5, 'lastRows': true }", "roguelike.lastRows goes with a regular or an elite")]
    public void A_bad_block_is_rejected_and_names_the_character(string roguelike, string words)
    {
        var ex = Reject(J(roguelike));
        Assert.Contains(ex.Errors, e => e.Contains(words) && e.Contains("char.min"));
    }

    [Fact]
    public void A_member_the_block_does_not_have_is_an_error_like_everywhere_else() =>
        Assert.Contains(Reject(J("'roguelike': { 'kind': 'elite', 'arc': 1, 'xp': 5, 'speed': 3 }")).Errors, e => e.Contains("speed"));
}
