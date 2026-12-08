using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>Picks real spells from the starter pack to fill the sample hands the <c>--shot</c> states show.</summary>
internal sealed class ContentPackSpells
{
    private readonly IReadOnlyList<Spell> _spells = SampleContent.StarterPack.Spells;

    private IEnumerable<Spell> OfSchool(string school) => _spells.Where(s => s.SchoolId == school);

    private Spell First(string school, Func<Spell, bool> where) =>
        OfSchool(school).First(where);

    public Spell Spell(string id) => _spells.First(s => s.Id == id);

    public T Effect<T>(string id) where T : SpellEffect => Spell(id).Effects.Concat(Spell(id).CasterEffects).OfType<T>().First();

    /// <summary>These cards in this order, every second one too dear.</summary>
    public IReadOnlyList<CardView> Hand(params string[] ids) => ids.Select((id, i) => new CardView(40 + i, Spell(id), false, i % 2 == 0)).ToList();

    /// <summary>A plausible fire hand: a blade, some attacks of climbing cost, and a trap.</summary>
    public IReadOnlyList<CardView> StarterHand()
    {
        var blade = First("fire", s => s.Effects.Any(e => e is BladeEffect));
        var attacks = OfSchool("fire").Where(s => s.IsDamaging).OrderBy(s => s.PipCost).ToList();
        var trap = First("fire", s => s.Effects.Any(e => e is TrapEffect));
        int id = 1;
        var hand = new List<CardView>
        {
            new(id++, blade, false, true),
            new(id++, attacks[0], false, true),
            new(id++, attacks[1], false, true),
            new(id++, attacks[2], false, false),
            new(id++, trap, false, true),
            new(id++, attacks.Last(), false, false),
        };
        return hand;
    }

    /// <summary>Five cards for the hand showcase: a treasure, two unaffordable, leaving two empty slots.</summary>
    public IReadOnlyList<CardView> ShowcaseHand()
    {
        var blade = First("fire", s => s.Effects.Any(e => e is BladeEffect));
        var attacks = OfSchool("fire").Where(s => s.IsDamaging).OrderBy(s => s.PipCost).ToList();
        var heal = First("life", s => s.Effects.Any(e => e is HealEffect));
        int id = 20;
        return new List<CardView>
        {
            new(id++, blade, false, true),
            new(id++, attacks[1], false, true),
            new(id++, attacks[^1], false, false),   // dear attack, unaffordable
            new(id++, heal, true, true),             // a treasure card
            new(id++, attacks[^2], false, false),    // unaffordable
        };
    }
}
