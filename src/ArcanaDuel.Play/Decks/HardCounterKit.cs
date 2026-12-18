using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>
/// [P2-counters, user ruling 2026-12-17 "Yes, Hard only"] A pure deck transform that swaps a Hard-difficulty computer seat's weakest
/// main-deck card copies for COUNTER cards drawn from the EXISTING spell pool, so a Hard enemy fields anti-buff tools without changing
/// any spell number, health, pip or gear. STEP 1 only: this changes the deck handed to the seat (not the plan's stored deck, not how Hard
/// plays — STEP 2 teaches usage). Easy and Medium seats never call this, so their decks and play stay byte-identical.
///
/// <para><b>Deterministic.</b> No RNG. The result is a pure function of (pack, deck, school, format, level, kitSize): candidate order is the
/// pack's own spell order, every tie is broken by pack index then spell id, and the "weakest" ranking is a fixed worth score. Apply called
/// twice on the same inputs returns an equal deck.</para>
///
/// <para><b>The counter menu (ordered, school-aware).</b> Each kit size adds the archetypes below, in this order. For each archetype we add the
/// CHEAPEST legal card of the deck's OWN school; if the own school has no such card we fall back to the cheapest legal card of any school
/// (the 4-copy off-school limit then binds instead of the 6-copy own-school limit). If an archetype is missing or already at its copy limit in
/// the building deck, the slot falls back to the cheapest still-addable card of (in order) weakness, counter, prism, skewer — i.e. a second
/// useful counter. Archetypes, and their engine meaning (SpellEffect.cs):
/// <list type="number">
/// <item>Weakness (<see cref="WeaknessEffect"/> on a single enemy) — the broadest counter: every school has a 0-pip one. Blunts the enemy's next hit.</item>
/// <item>Prism "mirror" (<see cref="PrismEffect"/>, a ward on a single enemy) — turns the enemy's own-school hit against it; every school has a 0-pip one.</item>
/// <item>Pierce "skewer" (<see cref="CharmEffect"/> Pierce on self/ally) — lets the Hard seat punch through the player's shields; every school has a 0-pip one.</item>
/// <item>Counter "dispel-next" (<see cref="CounterEffect"/> on a single enemy) — stops the enemy's next spell of its school; every school has a 2-pip one.</item>
/// <item>Steal (<see cref="StealEffect"/>) — takes a buff; only ice/myth/fire/death/storm/balance have one (life does not → fallback).</item>
/// <item>Dispel (<see cref="DispelEffect"/>) — strips charms/wards; only ice/myth/storm have one (others → fallback).</item>
/// </list>
/// So kitSize 2 = weakness + mirror; kitSize 4 = + skewer + dispel-next; kitSize 6 = + steal + dispel (fallbacks where a school lacks them).</para>
///
/// <para><b>"Weakest card".</b> Each main-deck card copy gets a worth score: a damaging spell scores its highest base-damage number
/// (<see cref="DamageEffect.Max"/>), a non-damaging spell scores 0 so redundant utility is shed first. The lowest-worth copies are removed
/// first, ties broken by pack index then spell id. Copies of a card we are about to add are never removed (no pointless no-op swaps). A copy is
/// skipped if removing it would break <see cref="DeckRules.CanBePlayed"/> (the hand/attack floor), so the deck always stays playable. If the
/// deck is too small to remove <paramref name="kitSize"/> safely, as many as are safe are removed and exactly that many counters added
/// (the clamp), so the main-card count is always unchanged.</para>
/// </summary>
public static class HardCounterKit
{
    /// <summary>The production kit size wired into <see cref="DuelSetup"/>. The measurement harness calls <see cref="Apply"/> with 2/4/6 directly.</summary>
    public const int DefaultSize = 4;

    private enum Archetype { Weakness, Prism, Skewer, Counter, Steal, Dispel }

    /// <summary>The ordered archetype menu for a kit size (see the type doc).</summary>
    private static IReadOnlyList<Archetype> Menu(int kitSize)
    {
        var all = new[] { Archetype.Weakness, Archetype.Prism, Archetype.Skewer, Archetype.Counter, Archetype.Steal, Archetype.Dispel };
        return all.Take(Math.Clamp(kitSize, 0, all.Length)).ToArray();
    }

    /// <summary>The fallback order when an archetype slot cannot be filled from its own archetype: a second useful counter.</summary>
    private static readonly Archetype[] Fallback = { Archetype.Weakness, Archetype.Counter, Archetype.Prism, Archetype.Skewer };

    /// <summary>A new deck with the same counter cards resolved for <paramref name="school"/> either SWAPPED in for the weakest main-deck copies
    /// (<paramref name="additive"/> = false, the default, unchanged) or ADDED on top of the deck (<paramref name="additive"/> = true). Pure and
    /// deterministic.
    /// <para><b>Swap (default).</b> Up to <paramref name="kitSize"/> of the weakest main-deck card copies are replaced by the counters, so the result
    /// satisfies <see cref="DeckRules.IsFine"/> and <see cref="DeckRules.CanBePlayed"/> and holds the same number of main cards as <paramref name="deck"/>.</para>
    /// <para><b>Additive.</b> The counters are added on top and NOTHING is removed, so the main-card count grows by the number added (up to
    /// <paramref name="kitSize"/>). The 60-card size cap is deliberately relaxed for the picks and the adds (a bigger deck to measure), so the grown
    /// deck is expected to FAIL <see cref="DeckRules.IsFine"/>; the copy limits (4 off-school, 6 own-school) still bind exactly as in swap, so an
    /// archetype already at its copy limit still falls back, and if nothing is addable the pick is null and fewer than <paramref name="kitSize"/>
    /// are added (the same clamp shape as swap). The grown deck still passes <see cref="DeckRules.CanBePlayed"/>.</para></summary>
    public static Deck Apply(ContentPack pack, Deck deck, string school, DuelFormat format, int level, int kitSize, bool additive = false, bool weaknessOnly = false)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(deck);
        if (kitSize <= 0) return deck;

        // [P2-bigdeck variant] weaknessOnly fills every kit slot from the Weakness archetype instead of the ordered menu (the one counter that
        // blunts the player's hit with no setup/own-damage cost); copy limits then push extra copies to other schools' weakness via the fallback. Default false = the full menu, unchanged.
        var menu = weaknessOnly ? Enumerable.Repeat(Archetype.Weakness, kitSize).ToArray() : Menu(kitSize);

        var index = new Dictionary<string, int>(pack.Spells.Count);
        for (int i = 0; i < pack.Spells.Count; i++) index[pack.Spells[i].Id] = i;
        int Idx(string id) => index.TryGetValue(id, out var i) ? i : int.MaxValue;

        // In additive mode the size cap that resolution and the adds see is raised so the deck may grow by the kit past the 60-card cap; copies stay
        // at Standard (4 off-school / 6 own-school) so copy limits bind exactly as in swap. In swap mode limits is null = today's Standard, unchanged.
        DeckLimits? limits = additive ? DeckLimits.Standard with { Cards = DeckRules.Count(deck, false) + kitSize } : null;

        // 1. Resolve the cards to add, against a virtual copy that grows as picks are made (so copy limits bind across the kit). No removals here:
        //    removals never touch a card we add, so the copy room a pick sees is the same before and after removal.
        var toAdd = new List<Spell>(kitSize);
        var building = deck;
        foreach (var slot in menu)
        {
            var pick = Resolve(slot, pack, building, school, format, level, Idx, limits);
            if (pick is null) break;                       // clamp: no addable counter left at all
            toAdd.Add(pick);
            building = DeckRules.Add(building, pick, false, limits);
        }
        if (toAdd.Count == 0) return deck;

        // Additive: add exactly the resolved counters on top of the deck, removing nothing, so the main-card count is original + toAdd.Count.
        if (additive)
        {
            var grown = deck;
            foreach (var spell in toAdd)
                grown = DeckRules.Add(grown, spell, false, limits);
            return grown;
        }

        // 2. Rank removal candidates: one entry per main-deck copy, excluding copies of a card we are adding. Lowest worth first, then pack order.
        var addIds = toAdd.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var removable = deck.Cards
            .Where(c => !addIds.Contains(c.SpellId))
            .SelectMany(c => Enumerable.Repeat(c.SpellId, c.Copies))
            .OrderBy(id => Worth(pack.Spell(id)))
            .ThenBy(Idx)
            .ThenBy(id => id, StringComparer.Ordinal)
            .ToList();

        // 3. Remove the weakest copies, skipping any whose removal would break CanBePlayed (keep the hand/attack floor). Stop at toAdd.Count.
        var result = deck;
        int removed = 0;
        foreach (var id in removable)
        {
            if (removed >= toAdd.Count) break;
            var trial = DeckRules.Remove(result, id, false);
            if (!DeckRules.CanBePlayed(pack, trial, format, level)) continue;
            result = trial;
            removed++;
        }

        // 4. Add exactly as many counters as copies were removed, so the main-card count is unchanged (clamp when fewer were safe to remove).
        foreach (var spell in toAdd.Take(removed))
            result = DeckRules.Add(result, spell, false);
        return result;
    }

    /// <summary>The card for one archetype slot: the cheapest legal, addable, own-school card of the archetype, else the cheapest off-school one,
    /// else (archetype missing or full) the cheapest still-addable card from the fallback archetypes. Null only when nothing anywhere is addable.</summary>
    private static Spell? Resolve(Archetype slot, ContentPack pack, Deck building, string school, DuelFormat format, int level, Func<string, int> idx, DeckLimits? limits = null)
    {
        if (Cheapest(slot, pack, building, school, format, level, idx, limits) is { } own) return own;
        foreach (var fb in Fallback)
            if (Cheapest(fb, pack, building, school, format, level, idx, limits) is { } s) return s;
        return null;
    }

    /// <summary>The cheapest card of an archetype that still fits <paramref name="building"/>: own-school cards preferred over off-school, then by pip
    /// cost, then pack order, then id. Only cards that pass <see cref="DeckRules.IsAllowed"/>, go in decks, are not item-only, and that
    /// <see cref="DeckRules.WhyNotAdd"/> accepts for this deck.</summary>
    private static Spell? Cheapest(Archetype archetype, ContentPack pack, Deck building, string school, DuelFormat format, int level, Func<string, int> idx, DeckLimits? limits = null) =>
        pack.Spells
            .Where(s => s.GoesInDecks && !s.ItemOnly && Matches(archetype, s) && DeckRules.IsAllowed(s, format, level) && DeckRules.WhyNotAdd(building, s, false, limits) is null)
            .OrderByDescending(s => string.Equals(s.SchoolId, school, StringComparison.OrdinalIgnoreCase))
            .ThenBy(s => s.PipCost)
            .ThenBy(s => idx(s.Id))
            .ThenBy(s => s.Id, StringComparer.Ordinal)
            .FirstOrDefault();

    private static bool Matches(Archetype archetype, Spell s) => archetype switch
    {
        Archetype.Weakness => s.Mode == TargetMode.SingleEnemy && s.AllEffects.Any(e => e is WeaknessEffect),
        Archetype.Prism => s.Mode == TargetMode.SingleEnemy && s.AllEffects.Any(e => e is PrismEffect { IsCharm: false }),
        Archetype.Skewer => s.Mode is TargetMode.SelfOrAlly or TargetMode.Self && s.AllEffects.Any(e => e is CharmEffect { Stat: Stat.Pierce }),
        Archetype.Counter => s.Mode == TargetMode.SingleEnemy && s.AllEffects.Any(e => e is CounterEffect),
        Archetype.Steal => s.AllEffects.Any(e => e is StealEffect),
        Archetype.Dispel => s.AllEffects.Any(e => e is DispelEffect),
        _ => false,
    };

    /// <summary>The removal worth of a card: a damaging spell's highest base-damage number, or 0 for a non-damaging one (shed first).</summary>
    private static double Worth(Spell spell) =>
        spell.IsDamaging ? spell.AllEffects.OfType<DamageEffect>().Select(d => (double)d.Max).DefaultIfEmpty(0).Max() : 0.0;
}
