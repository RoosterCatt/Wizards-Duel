using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Whole-pack STRUCTURAL equality (element by element, field by field). Record <c>.Equals</c> is not used
/// for packs, characters, or encounters because their <c>IReadOnlyList</c>/<c>IReadOnlyDictionary</c>
/// members compare by reference. Extends the Phase-2 schools+spells comparer
/// (<see cref="ContentPackParityTests.AssertPacksEqual"/>) with gear, decks, characters, and encounters.
/// </summary>
internal static class ContentPackStructuralAssert
{
    public static void AssertEqual(ContentPack expected, ContentPack actual)
    {
        ContentPackParityTests.AssertPacksEqual(expected, actual);   // id/name/provenance/schools/spells(+effects)

        Assert.Equal(expected.Gear.Count, actual.Gear.Count);
        for (var i = 0; i < expected.Gear.Count; i++) AssertGear(expected.Gear[i], actual.Gear[i]);

        Assert.Equal(expected.Decks.Count, actual.Decks.Count);
        for (var i = 0; i < expected.Decks.Count; i++) AssertDeck(expected.Decks[i], actual.Decks[i]);

        Assert.Equal(expected.Characters.Count, actual.Characters.Count);
        for (var i = 0; i < expected.Characters.Count; i++) AssertCharacter(expected.Characters[i], actual.Characters[i]);

        Assert.Equal(expected.Encounters.Count, actual.Encounters.Count);
        for (var i = 0; i < expected.Encounters.Count; i++) AssertEncounter(expected.Encounters[i], actual.Encounters[i]);
    }

    private static void AssertResist(IReadOnlyDictionary<string, double>? e, IReadOnlyDictionary<string, double>? a)
    {
        Assert.Equal(e is null, a is null);   // null (no override) must stay distinct from empty
        if (e is null || a is null) return;
        Assert.Equal(e.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList(), a.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList());
    }

    private static void AssertGear(Gear e, Gear a)
    {
        Assert.Equal(e.Id, a.Id);
        Assert.Equal(e.Name, a.Name);
        Assert.Equal(e.MaxHealth, a.MaxHealth);
        Assert.Equal(e.AccuracyBonus, a.AccuracyBonus);
        Assert.Equal(e.CritChance, a.CritChance);
        Assert.Equal(e.BlockChance, a.BlockChance);
        Assert.Equal(e.Pierce, a.Pierce);
        Assert.Equal(e.PowerPipChance, a.PowerPipChance);
        AssertResist(e.Resist, a.Resist);
        Assert.Equal(e.Tier, a.Tier);
        // C7: every other field the gear data carries.
        Assert.Equal(e.DamageBoost, a.DamageBoost);
        Assert.Equal(e.HealingOut, a.HealingOut);
        Assert.Equal(e.HealingIn, a.HealingIn);
        Assert.Equal(e.StartingPips, a.StartingPips);
        Assert.Equal(e.StartingPowerPips, a.StartingPowerPips);
        AssertResist(e.DamageBySchool, a.DamageBySchool);
        AssertResist(e.AccuracyBySchool, a.AccuracyBySchool);
        AssertResist(e.CritBySchool, a.CritBySchool);
        AssertResist(e.BlockBySchool, a.BlockBySchool);
        AssertResist(e.PierceBySchool, a.PierceBySchool);
        Assert.Equal((e.CritRating, e.BlockRating), (a.CritRating, a.BlockRating));
        AssertResist(e.CritRatingBySchool, a.CritRatingBySchool);
        AssertResist(e.BlockRatingBySchool, a.BlockRatingBySchool);
        Assert.Equal((e.StunResist, e.Archmastery, e.ShadowRating, e.PipConversion), (a.StunResist, a.Archmastery, a.ShadowRating, a.PipConversion));
        AssertResist(e.PipConversionBySchool, a.PipConversionBySchool);
        Assert.Equal(e.MaxMana, a.MaxMana);
        Assert.Equal(e.DeckSize, a.DeckSize);
        Assert.Equal(e.MaxCopies, a.MaxCopies);
        Assert.Equal(e.MaxSchoolCopies, a.MaxSchoolCopies);
        Assert.Equal(e.Sideboard, a.Sideboard);
        Assert.Equal(e.ItemCards, a.ItemCards);
        Assert.Equal(e.Slot, a.Slot);
        Assert.Equal(e.School, a.School);
        Assert.Equal(e.SchoolOnly, a.SchoolOnly);
        Assert.Equal(e.Level, a.Level);
        Assert.Equal(e.Look, a.Look);
    }

    private static void AssertDeck(Deck? e, Deck? a)
    {
        Assert.Equal(e is null, a is null);
        if (e is null || a is null) return;
        Assert.Equal(e.Id, a.Id);
        Assert.Equal(e.Name, a.Name);
        Assert.Equal(e.School, a.School);
        Assert.Equal(e.Cards.Count, a.Cards.Count);
        for (var i = 0; i < e.Cards.Count; i++) Assert.Equal(e.Cards[i], a.Cards[i]);   // DeckCard is a value-equal record
        Assert.Equal(e.SideCards, a.SideCards);
        Assert.Equal(e.MaxCards, a.MaxCards);
        Assert.Equal(e.MaxCopies, a.MaxCopies);
        Assert.Equal(e.MaxTreasure, a.MaxTreasure);
        Assert.Equal(e.MaxSchoolCopies, a.MaxSchoolCopies);
        Assert.Equal(e.About, a.About);
    }

    private static void AssertCharacter(CharacterDef e, CharacterDef a)
    {
        Assert.Equal(e.Id, a.Id);
        var x = e.Build;
        var y = a.Build;
        Assert.Equal(x.Name, y.Name);
        Assert.Equal(x.SchoolId, y.SchoolId);
        Assert.Equal(x.Level, y.Level);
        Assert.Equal(x.HealthPerLevel, y.HealthPerLevel);
        Assert.Equal(x.BaseMaxHealth, y.BaseMaxHealth);
        Assert.Equal(x.BaseStartingPips, y.BaseStartingPips);
        Assert.Equal(x.BaseStartingPowerPips, y.BaseStartingPowerPips);
        Assert.Equal(x.BaseAccuracyBonus, y.BaseAccuracyBonus);
        Assert.Equal(x.BaseCritChance, y.BaseCritChance);
        Assert.Equal(x.BaseBlockChance, y.BaseBlockChance);
        Assert.Equal(x.BasePierce, y.BasePierce);
        Assert.Equal(x.BasePowerPipChance, y.BasePowerPipChance);
        AssertResist(x.BaseResist, y.BaseResist);
        Assert.Equal((x.BaseCritRating, x.BaseBlockRating), (y.BaseCritRating, y.BaseBlockRating));

        Assert.Equal(x.Gear.Count, y.Gear.Count);
        for (var i = 0; i < x.Gear.Count; i++) AssertGear(x.Gear[i], y.Gear[i]);   // order matters (it is the equip order)
        AssertDeck(x.Deck, y.Deck);

        Assert.Equal(x.MaxHealthOverride, y.MaxHealthOverride);
        Assert.Equal(x.StartingPipsOverride, y.StartingPipsOverride);
        Assert.Equal(x.StartingPowerPipsOverride, y.StartingPowerPipsOverride);
        Assert.Equal(x.AccuracyBonusOverride, y.AccuracyBonusOverride);
        Assert.Equal(x.CritChanceOverride, y.CritChanceOverride);
        Assert.Equal(x.BlockChanceOverride, y.BlockChanceOverride);
        Assert.Equal(x.PierceOverride, y.PierceOverride);
        Assert.Equal(x.PowerPipChanceOverride, y.PowerPipChanceOverride);
        AssertResist(x.ResistOverride, y.ResistOverride);
        Assert.Equal((x.StunImmune, x.Unbeguilable), (y.StunImmune, y.Unbeguilable));
        Assert.Equal(x.Cheats.Select(CheatText), y.Cheats.Select(CheatText));
    }

    /// <summary>Everything a cheat says, its spells by id and its change with null schools apart from empty ones.</summary>
    internal static string CheatText(Cheat c) =>
        $"{c.When} r{c.Round} e{c.Every} {c.By} {c.Kind} {c.SpellId} {c.OnMe} {c.OnOthers} {c.CasterHas} b{c.Below} c{c.Chance} {c.UnlessHurt} "
        + $"[{string.Join(",", c.Spells.Select(s => s.Id))}] {c.On} "
        + (c.Change is { } ch ? $"x{ch.Factor} {(ch.Schools is null ? "keep" : "[" + string.Join(",", ch.Schools) + "]")} {ch.ToMe}" : "-")
        + $" '{c.Says}' {c.Once} a{c.Amount} n{c.CountPerWizard} m{c.MinEnemies}"
        + $" [{(c.SpellIds is null ? "-" : string.Join(",", c.SpellIds))}] {c.OneOf} {c.FromCounted} s{c.StandIn}";

    private static void AssertEncounter(EncounterDef e, EncounterDef a)
    {
        Assert.Equal(e.Id, a.Id);
        Assert.Equal(e.Name, a.Name);
        Assert.Equal(e.Format, a.Format);
        AssertTeam(e.TeamA, a.TeamA);
        AssertTeam(e.TeamB, a.TeamB);
    }

    private static void AssertTeam(IReadOnlyList<EncounterSlot> e, IReadOnlyList<EncounterSlot> a)
    {
        Assert.Equal(e.Count, a.Count);
        for (var i = 0; i < e.Count; i++) Assert.Equal(e[i], a[i]);   // EncounterSlot is a value-equal record; index = slot order
    }
}
