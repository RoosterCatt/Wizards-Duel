using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// [E7b/U41] <see cref="SpellPoolReader.Read"/>: the single-spell reader the roguelike pool file uses for <c>spells.edited</c> / <c>spells.custom</c>. It maps a DTO with
/// <see cref="ContentPackMapper.MapSpell"/> ONLY when the DTO is valid per the single-spell validator seam, and returns null otherwise so the caller skips it. Each rule has a control.
/// </summary>
public class SpellPoolReaderTests
{
    private static EffectDto Eff(string type, int? amount = null) => new(type, amount, null, null, null, null, null, null, null);

    private static SpellDto Dto(string? id = "custom.spell.a", string? name = "A", string? school = "fire", int? pip = 1,
        double? acc = 1.0, string? target = "singleEnemy", IReadOnlyList<EffectDto?>? effects = null) =>
        new(id, name, school, pip, acc, target, effects ?? new EffectDto?[] { Eff("damage", 42) });

    [Fact]
    public void AValidDto_MapsToASpellWithItsNumbers()
    {
        var spell = SpellPoolReader.Read(Dto());
        Assert.NotNull(spell);
        Assert.Equal("custom.spell.a", spell!.Id);
        Assert.Equal(42, ((DamageEffect)spell.Effects[0]).Amount);
        Assert.Equal(TargetMode.SingleEnemy, spell.Mode);
    }

    [Fact]
    public void ANullOrEmptyIdOrName_IsNull()
    {
        Assert.Null(SpellPoolReader.Read(Dto(id: null)));
        Assert.Null(SpellPoolReader.Read(Dto(id: "")));
        Assert.Null(SpellPoolReader.Read(Dto(name: null)));
        Assert.Null(SpellPoolReader.Read(Dto(name: "")));
        // CONTROL: with both present (and the rest valid) it reads.
        Assert.NotNull(SpellPoolReader.Read(Dto()));
    }

    [Fact]
    public void AValidationFailure_IsNull_NotAThrow()
    {
        // Missing pipCost (MapSpell would deref pipCost!.Value) -> validator catches it -> null, never a crash.
        Assert.Null(SpellPoolReader.Read(Dto(pip: null)));
        // Unknown targetMode (MapMode would throw) -> null.
        Assert.Null(SpellPoolReader.Read(Dto(target: "nonsense")));
        // Accuracy out of range -> null.
        Assert.Null(SpellPoolReader.Read(Dto(acc: 2.0)));
        // An unknown effect type (MapEffect would throw) -> null.
        Assert.Null(SpellPoolReader.Read(Dto(effects: new EffectDto?[] { Eff("nosucheffect") })));
        // CONTROL: each fixed one at a time reads (so the null is the specific failure, not a blanket reject).
        Assert.NotNull(SpellPoolReader.Read(Dto(pip: 2)));
        Assert.NotNull(SpellPoolReader.Read(Dto(target: "allEnemies")));
        Assert.NotNull(SpellPoolReader.Read(Dto(acc: 0.8)));
    }

    [Fact]
    public void ASpellWithRealSchoolReferences_Reads_AnUnknownSchoolDoesNot()
    {
        // Regression (E7b): a legitimate spell carries real school ids in schoolPips and in an effect's school.
        // The single-spell seam must cross-check against the game's REAL school ids, not an empty set — otherwise
        // the unguarded membership checks reject the 663/1244 spells that carry such fields, and the game silently
        // skips the user's edited/custom spell.
        Assert.NotNull(SpellPoolReader.Read(Dto() with { SchoolPips = new[] { "fire" } }));
        Assert.NotNull(SpellPoolReader.Read(Dto(effects: new EffectDto?[] { Eff("damage", 100) with { School = "ice" } })));

        // CONTROL: a genuinely unknown school is still rejected (null), so the school check is still live.
        Assert.Null(SpellPoolReader.Read(Dto() with { SchoolPips = new[] { "notaschool" } }));
        Assert.Null(SpellPoolReader.Read(Dto(effects: new EffectDto?[] { Eff("damage", 100) with { School = "notaschool" } })));
    }
}
