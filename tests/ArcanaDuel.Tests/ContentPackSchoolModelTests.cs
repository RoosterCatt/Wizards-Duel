using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// W1 school model: the optional <c>opposes</c> / <c>kind</c> / <c>identity</c> fields. Each negative test mutates a
/// known-good pack (control: the unmodified template loads) and asserts a <see cref="ContentValidationException"/>
/// whose <c>Errors</c> name the offending school. <c>opposes</c> is DATA ONLY in W1 (no combat effect).
/// </summary>
public class ContentPackSchoolModelTests
{
    private const string Good = """
        {
          "id": "schools",
          "name": "School Model Pack",
          "provenance": "original-authored",
          "schools": [
            { "id": "fire", "name": "Fire", "opposes": "ice", "kind": "primary", "identity": "fire identity text" },
            { "id": "ice", "name": "Ice", "opposes": "fire", "kind": "primary", "identity": "ice identity text" },
            { "id": "sun", "name": "Sun", "kind": "astral" },
            { "id": "dusk", "name": "Dusk", "kind": "shadow" }
          ],
          "spells": [
            { "id": "fire.zap", "name": "Zap", "school": "fire", "pipCost": 2, "accuracy": 0.75, "targetMode": "singleEnemy", "effects": [ { "type": "damage", "amount": 42 } ] }
          ]
        }
        """;

    private static string Mutate(string from, string to)
    {
        Assert.Contains(from, Good);
        var mutated = Good.Replace(from, to);
        Assert.NotEqual(Good, mutated);
        return mutated;
    }

    private static ContentValidationException Reject(string json)
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(json));
        Assert.NotEmpty(ex.Errors);
        return ex;
    }

    [Fact]
    public void Control_the_unmodified_template_is_valid_and_maps_the_new_fields()
    {
        var pack = ContentPackLoader.Load(Good);
        Assert.Equal(new School("fire", "Fire", "ice", SchoolKind.Primary, "fire identity text"), pack.School("fire"));
        Assert.Equal(new School("ice", "Ice", "fire", SchoolKind.Primary, "ice identity text"), pack.School("ice"));
        Assert.Equal(new School("sun", "Sun", null, SchoolKind.Astral, null), pack.School("sun"));
        Assert.Equal(SchoolKind.Shadow, pack.School("dusk").Kind);
    }

    [Fact]
    public void Rejects_an_opposes_that_names_a_school_not_in_the_pack()
    {
        var ex = Reject(Mutate("\"opposes\": \"ice\"", "\"opposes\": \"nowhere\""));
        Assert.Contains(ex.Errors, e => e.Contains("school 'fire'") && e.Contains("nowhere"));
    }

    [Fact]
    public void Rejects_a_school_that_opposes_itself()
    {
        var ex = Reject(Mutate("\"opposes\": \"ice\"", "\"opposes\": \"fire\""));
        Assert.Contains(ex.Errors, e => e.Contains("school 'fire'") && e.Contains("itself"));
    }

    [Fact]
    public void Rejects_a_one_way_opposition()
    {
        // fire opposes ice, but ice no longer opposes fire.
        var ex = Reject(Mutate(", \"opposes\": \"fire\"", ""));
        Assert.Contains(ex.Errors, e => e.Contains("school 'fire'") && e.Contains("ice") && e.Contains("two-way"));
    }

    [Fact]
    public void Rejects_an_unknown_kind()
    {
        var ex = Reject(Mutate("\"kind\": \"astral\"", "\"kind\": \"cosmic\""));
        Assert.Contains(ex.Errors, e => e.Contains("school 'sun'") && e.Contains("cosmic"));
    }

    [Fact]
    public void Rejects_a_kind_with_the_wrong_case_because_the_vocabulary_is_exact_match()
    {
        var ex = Reject(Mutate("\"kind\": \"astral\"", "\"kind\": \"Astral\""));
        Assert.Contains(ex.Errors, e => e.Contains("school 'sun'") && e.Contains("Astral"));
    }

    [Fact]
    public void An_old_style_school_with_only_id_and_name_still_loads_with_defaults()
    {
        var pack = ContentPackLoader.Load(ContentPackLoaderTests.TinyPack);
        var school = Assert.Single(pack.Schools);
        Assert.Equal(new School("fire", "Fire"), school);
        Assert.Equal(SchoolKind.Primary, school.Kind);
        Assert.Null(school.Opposes);
        Assert.Null(school.Identity);
    }

    [Fact]
    public void Two_argument_School_construction_is_unchanged()
    {
        var s = new School("x", "X");
        Assert.Equal(SchoolKind.Primary, s.Kind);
        Assert.Null(s.Opposes);
        Assert.Null(s.Identity);
    }

    [Fact]
    public void The_new_school_fields_survive_pack_serialize_load()
    {
        var original = ContentPackLoader.Load(Good);
        var json = ContentPackWriter.Serialize(original);
        Assert.Contains("\"opposes\"", json);
        Assert.Contains("\"kind\": \"astral\"", json);
        Assert.Contains("\"identity\"", json);

        var again = ContentPackLoader.Load(json);
        ContentPackStructuralAssert.AssertEqual(original, again);
        // The structural assert compares schools through value-equal records; pin the fields explicitly too.
        Assert.Equal("ice", again.School("fire").Opposes);
        Assert.Equal("fire", again.School("ice").Opposes);
        Assert.Equal(SchoolKind.Astral, again.School("sun").Kind);
        Assert.Equal(SchoolKind.Shadow, again.School("dusk").Kind);
        Assert.Equal("ice identity text", again.School("ice").Identity);
        Assert.Null(again.School("sun").Opposes);
        Assert.Null(again.School("sun").Identity);
    }

    [Fact]
    public void Round_trip_has_teeth_a_changed_school_field_is_detected_by_the_comparer()
    {
        var a = ContentPackLoader.Load(Good);
        var b = ContentPackLoader.Load(Mutate("\"kind\": \"astral\"", "\"kind\": \"shadow\""));
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(a, b));
    }

    // ---- the shipped starter pack's 11 schools ----

    [Theory]
    [InlineData("fire", SchoolKind.Primary, "ice")]
    [InlineData("ice", SchoolKind.Primary, "fire")]
    [InlineData("storm", SchoolKind.Primary, "myth")]
    [InlineData("myth", SchoolKind.Primary, "storm")]
    [InlineData("life", SchoolKind.Primary, "death")]
    [InlineData("death", SchoolKind.Primary, "life")]
    [InlineData("balance", SchoolKind.Primary, null)]
    [InlineData("sun", SchoolKind.Astral, null)]
    [InlineData("moon", SchoolKind.Astral, null)]
    [InlineData("star", SchoolKind.Astral, null)]
    [InlineData("shadow", SchoolKind.Shadow, null)]
    public void The_starter_pack_declares_each_of_the_eleven_schools_with_the_right_kind_and_opposition(
        string id, SchoolKind kind, string? opposes)
    {
        var school = SampleContent.StarterPack.School(id);
        Assert.Equal(kind, school.Kind);
        Assert.Equal(opposes, school.Opposes);
        Assert.False(string.IsNullOrWhiteSpace(school.Identity));
    }

    [Fact]
    public void The_starter_pack_has_exactly_eleven_schools_and_the_three_opposed_pairs_are_two_way()
    {
        var pack = SampleContent.StarterPack;
        Assert.Equal(11, pack.Schools.Count);
        Assert.Equal(11, pack.Schools.Select(s => s.Id).Distinct().Count());

        foreach (var (a, b) in new[] { ("fire", "ice"), ("storm", "myth"), ("life", "death") })
        {
            Assert.Equal(b, pack.School(a).Opposes);
            Assert.Equal(a, pack.School(b).Opposes);
        }

        // Exactly six schools oppose someone (the three pairs); every other school opposes none.
        Assert.Equal(6, pack.Schools.Count(s => s.Opposes is not null));
        Assert.Equal(7, pack.Schools.Count(s => s.Kind == SchoolKind.Primary));
        Assert.Equal(3, pack.Schools.Count(s => s.Kind == SchoolKind.Astral));
        Assert.Equal(1, pack.Schools.Count(s => s.Kind == SchoolKind.Shadow));
    }

    [Fact]
    public void The_original_three_schools_keep_their_ids_and_names()
    {
        var pack = SampleContent.StarterPack;
        Assert.Equal("Fire", pack.School("fire").Name);
        Assert.Equal("Ice", pack.School("ice").Name);
        Assert.Equal("Storm", pack.School("storm").Name);
    }

    [Fact]
    public void Shadow_has_a_school_entry_and_sixteen_cards_that_cost_a_shadow_pip()
    {
        var pack = SampleContent.StarterPack;
        Assert.Contains(pack.Schools, s => s.Id == "shadow");
        Assert.Equal(16, pack.Spells.Count(s => s.SchoolId == "shadow" && !s.ItemOnly));
        Assert.All(pack.Spells.Where(s => s.SchoolId == "shadow" && !s.ItemOnly), s => Assert.Equal((0, 1), (s.PipCost, s.ShadowPips)));
    }

    [Fact]
    public void Every_school_in_the_starter_pack_has_at_least_one_spell()
    {
        var pack = SampleContent.StarterPack;
        foreach (var school in pack.Schools)
            Assert.Contains(pack.Spells, s => s.SchoolId == school.Id);
    }
}
