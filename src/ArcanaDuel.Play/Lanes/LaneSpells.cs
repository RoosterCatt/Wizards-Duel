using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>What a side spell is for (user, 2026-12-30: "we should organize the side spells by type as well"), in the order of the page.</summary>
public enum LaneSpellType { Heal, Protect, Boost, Weaken, Damage }

/// <summary>A card of the side deck: a spell of the game (its name and picture) with what it costs and does here. <paramref name="Harms"/>: it is for the other side.
/// <paramref name="Everyone"/>: for all of that side who can be reached.</summary>
public sealed record LaneSpell(string Id, int Cost, bool Harms, SpellEffect Effect, bool Everyone = false)
{
    /// <summary>The spell as it lands: always, for the same amount, never critical.</summary>
    public Spell Of(ContentPack pack)
    {
        var from = pack.AnySpell(Id)!;
        return new Spell(from.Id, from.Name, from.SchoolId, Cost, 1.0, (Harms, Everyone) switch { (true, true) => TargetMode.AllEnemies, (true, _) => TargetMode.SingleEnemy, (_, true) => TargetMode.AllAllies, _ => TargetMode.SelfOrAlly }, [Effect]);
    }

    internal bool Heals => Effect is HealEffect;

    public LaneSpellType Type => Effect switch
    {
        HealEffect => LaneSpellType.Heal,
        AbsorbEffect or ShieldEffect => LaneSpellType.Protect,
        BladeEffect or TrapEffect => LaneSpellType.Boost,
        WeaknessEffect or StunEffect or AuraEffect => LaneSpellType.Weaken,
        _ => LaneSpellType.Damage,
    };

    /// <summary>What it does, in a few words for its card.</summary>
    public string Does => Effect switch
    {
        HealEffect h => $"Heals {h.Amount}",
        AbsorbEffect a => $"Takes {a.Amount} damage",
        ShieldEffect s => $"Next hit -{s.Percent:P0}".Replace(" %", "%"),
        BladeEffect b => $"Next hit +{b.Percent:P0}".Replace(" %", "%"),
        TrapEffect t => $"Hurt {t.Percent:P0} more".Replace(" %", "%"),
        WeaknessEffect w => $"Hits {w.Percent:P0} less".Replace(" %", "%"),
        StunEffect => "Loses a turn",
        AuraEffect a => $"Heals {a.Modifiers[0].Percent:P0}".Replace(" %", "%"),
        DamageEffect d => $"{d.Max} damage",
        _ => "",
    };

    /// <summary>Whom it is for.</summary>
    public string For => (Harms, Everyone) switch { (true, true) => "All enemies", (true, _) => "One enemy", (_, true) => "All friends", _ => "One friend" };
}

/// <summary>The side spells of Monster Lanes (user, 2026-12-29: "a second deck, a side deck, that gives you random spells that benefit monsters or harm monsters"). Start values, only for this mode.</summary>
public static class LaneSpells
{
    /// <summary>The spells a side deck has, all different, and how many of them one holds.</summary>
    public const int DeckSize = 6, Hand = 2;

    public static IReadOnlyList<LaneSpell> All { get; } =
    [
        new("life.tip-jar-fairy", 1, false, new HealEffect(500)),
        new("life.pocket-nurse", 2, false, new HealEffect(1100)),
        new("life.springwell", 4, false, new HealEffect(2300)),
        new("life.buffet-for-everyone", 3, false, new HealEffect(650), Everyone: true),
        new("ice.igloo-to-go", 1, false, new AbsorbEffect(450)),
        new("life.moss-mattress", 3, false, new AbsorbEffect(1450)),
        new("ice.bastion-pane", 1, false, new ShieldEffect(0.7)),
        new("myth.motivational-poster", 1, false, new BladeEffect(0.7)),
        new("death.ill-omen", 1, true, new TrapEffect(0.6)),
        new("death.worse-smell", 1, true, new WeaknessEffect(0.6)),
        new("myth.camera-flash", 1, true, new StunEffect()),
        new("fire.spark", 1, true, new DamageEffect(325)),
        new("storm.cutting-wind", 2, true, new DamageEffect(700)),
        new("fire.cinder-strike", 3, true, new DamageEffect(1100)),
        new("storm.squall-ray", 4, true, new DamageEffect(1500)),
        new("ice.rimeball-lob", 3, true, new DamageEffect(450), Everyone: true),
        // Six for everybody (user, 2026-12-29: "I think we should add Tide Wall ... make that for 3 pips. Add a few extra side spells as well").
        new("ice.tidewall", 3, false, new ShieldEffect(0.6), Everyone: true),
        new("balance.warband-edge", 3, false, new BladeEffect(0.5), Everyone: true),
        new("life.gentle-rain", 4, false, new HealEffect(950), Everyone: true),
        new("death.bad-smell", 3, true, new WeaknessEffect(0.5), Everyone: true),
        new("fire.chili-night", 3, true, new StunEffect(), Everyone: true),
        new("storm.swamp-concert", 4, true, new DamageEffect(650), Everyone: true),
        // User, 2026-12-30: "a side spell that costs 1 mana and it reduces the amount of healing done".
        new("death.office-cough", 1, true, new AuraEffect([new Modifier(Stat.Healing, -0.5, Incoming: true)], 3), Everyone: true),
    ];

    /// <summary>Those of one type, the cheapest first. <see cref="All"/> keeps its order: decks by chance are drawn from it.</summary>
    public static IReadOnlyList<LaneSpell> In(LaneSpellType type) => s_types[(int)type];
    private static readonly LaneSpell[][] s_types = Enum.GetValues<LaneSpellType>().Select(t => All.Where(s => s.Type == t).OrderBy(s => s.Cost).ThenBy(s => s.Everyone).ToArray()).ToArray();

    private static readonly Dictionary<string, LaneSpell> s_by = All.ToDictionary(s => s.Id);
    public static bool Has(string id) => s_by.ContainsKey(id);
    public static LaneSpell Of(string id) => s_by[id];

    public static IReadOnlyList<string> Starter { get; } = ["life.tip-jar-fairy", "life.pocket-nurse", "myth.motivational-poster", "death.worse-smell", "fire.spark", "storm.cutting-wind"];

    /// <summary>Whom it lands on: whoever was <paramref name="picked"/> if they can be reached still, else help for the most hurt and harm for the weakest; what makes a hit larger or smaller, and a stun, for the
    /// strongest. Empty = nobody is there.</summary>
    internal static IReadOnlyList<Combatant> Whom(LaneSpell spell, IReadOnlyList<Combatant> reach, Combatant? picked)
    {
        // Nothing hits a wizard behind its guards: what protects is for whoever can be hit.
        if (spell.Effect is AbsorbEffect or ShieldEffect && reach.Any(c => !c.BehindGuards)) reach = reach.Where(c => !c.BehindGuards).ToArray();
        if (spell.Everyone || reach.Count == 0) return reach;
        if (picked is not null && reach.Contains(picked)) return [picked];
        // Ties go to whoever stands first: the same on every computer.
        return [spell.Effect switch
        {
            // Whoever was stunned is safe from the next one: first somebody who is not.
            StunEffect => reach.OrderBy(c => c.StunImmune || c.StunBlocks > 0).ThenByDescending(c => c.MaxHealth).First(),
            BladeEffect or TrapEffect or WeaknessEffect => reach.OrderByDescending(c => c.MaxHealth).First(),
            DamageEffect => reach.OrderBy(c => c.Health).First(),
            HealEffect => reach.OrderBy(c => (double)c.Health / c.MaxHealth).First(),
            _ => reach.OrderBy(c => (double)c.Health / c.MaxHealth).ThenByDescending(c => c.MaxHealth).First(),
        }];
    }
}
