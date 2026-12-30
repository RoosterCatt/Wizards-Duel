using System.Runtime.CompilerServices;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>How often a spell goes into the deck of a career. User, 2026-12-25: "max 4 for every single spell, and then as you buy your own decks, then it goes up from 4 for both school spells and non-school spells".
/// The steps after the 4 are OURS.</summary>
public static class CareerGear
{
    private static readonly (int Level, int Copies, int School)[] Steps = { (0, 4, 4), (5, 4, 5), (15, 5, 5), (30, 5, 6), (60, 6, 6), (100, 6, 7), (150, 7, 7) };

    /// <summary>What a deck piece of a level gives; level 0 is no piece at all.</summary>
    public static (int Copies, int School) CopiesAt(int level) => Steps.Last(s => s.Level <= Math.Max(level, 0)) is var step ? (step.Copies, step.School) : default;

    /// <summary>The limits with the copies of a career. A piece that says more itself keeps that.</summary>
    internal static DeckLimits With(DeckLimits limits, IEnumerable<Gear> worn)
    {
        var decks = worn.Where(g => g.Slot == "deck").ToArray();
        var (copies, school) = CopiesAt(decks.Select(g => g.Level).DefaultIfEmpty(0).Max());
        copies = decks.Select(g => g.MaxCopies ?? 0).Append(copies).Max();
        return limits with { Copies = copies, SchoolCopies = decks.Select(g => g.MaxSchoolCopies ?? 0).Append(school).Append(copies).Max() };
    }

    private static readonly ConditionalWeakTable<ContentPack, ContentPack> Packs = new();

    /// <summary>The card file of a career: its deck pieces say the copies they give here, so that every page and tip shows them.</summary>
    public static ContentPack Packed(ContentPack pack) => Packs.GetValue(pack, static p => RunPools.Carry(p, p with
    {
        Gear = p.Gear.Select(g => g.Slot != "deck" ? g : With(DeckLimits.Standard, new[] { g }) is var room ? g with { MaxCopies = room.Copies, MaxSchoolCopies = room.SchoolCopies } : g).ToArray(),
    }));

    /// <summary>A career from before the rule: from now on it counts, and what is too many comes out of the deck. The spells stay learned. Any career gets the level 0 cards it does not know yet (<see cref="CareerSpells.Free"/>).</summary>
    public static Career Ruled(Career career, ContentPack pack)
    {
        if (career.Wizard.Career) return CareerSpells.WithFree(career, pack);
        var run = career.Wizard with { Career = true };
        if (run.Deck is { } deck)
        {
            var limits = RunGear.Limits(run, pack);
            foreach (var card in deck.Cards)
                if (pack.AnySpell(card.SpellId) is { } spell)
                    while (DeckRules.Copies(deck, card.SpellId, false) > 0 && DeckRules.FamilyCopies(deck, spell.Family, false) > DeckRules.CopyLimit(deck, spell, limits)) deck = DeckRules.Remove(deck, card.SpellId, false);
            run = run with { Deck = deck };
        }
        return CareerSpells.WithFree(career with { Wizard = run }, pack);
    }

    /// <summary>[user 2026-12-29] "gear and career mode unlock permanently for duels for the player? It should, just like the roguelike": every piece the careers of this player ever had goes on their list of found gear
    /// (<see cref="PlayerStore.Found"/>), sold ones too, and what they did for the badges (<see cref="CareerDeeds"/>). Written once and only for something new. Called where a career is left and where the gearsets
    /// and the badges open, so careers from before count as well.</summary>
    public static Player RecordFound(PlayerStore players, Player player, CareerStore careers)
    {
        ArgumentNullException.ThrowIfNull(players);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(careers);
        var all = careers.All(player.Name).Select(s => s.Career).OfType<Career>().ToArray();
        player = players.Beat(player, all.SelectMany(c => CareerMap.All.Where(p => c.IsCleared(p.Id))).SelectMany(Unlocks.BossesOf), out _);
        player = players.Did(player, all.SelectMany(CareerDeeds.Of), out _);
        return players.Found(player, all.Select(c => c.Wizard).SelectMany(w => w.GearFound.Concat(w.GearWorn).Concat(w.GearBag)), out _);
    }
}
