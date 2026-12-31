using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>The card file of Monster Lanes, made in memory out of the game's own: every monster has the health and damage of its card and a short deck of cheap spells, no resist and no cheats. The normal game never sees it.
/// The ids stay, so the drawings do too.</summary>
public static class LanePack
{
    /// <summary>The seven wizards.</summary>
    public static IReadOnlyList<string> Schools => Spell.SevenSchools;
    /// <summary>The level of the wizards and the guards.</summary>
    public const int Level = 50;
    /// <summary>The dearest spell of a small duel: it ends after ten rounds, and a round brings a pip.</summary>
    public const int MostPips = 4;
    private const int Attacks = 5, Helpers = 3;

    /// <summary>What each kind brings beside its attacks, two copies each: one for everybody and two for one of them. A boss has one of everything.</summary>
    internal static IReadOnlyList<string> Helps(LaneKind kind) => kind switch
    {
        LaneKind.Defend => ["ice.tidewall", "ice.bastion-pane", "ice.snow-fort"],
        LaneKind.Heal => ["life.gentle-rain", "life.honeydew-draught", "life.tip-jar-fairy"],
        LaneKind.Support => ["balance.warband-edge", "balance.even-edge", "death.ill-omen"],
        LaneKind.Boss or LaneKind.Miniboss => ["ice.bastion-pane", "life.honeydew-draught", "balance.even-edge"],
        _ => [],
    };

    public static ContentPack Make(ContentPack pack) => Make(pack, LaneCards.All);

    internal static ContentPack Make(ContentPack pack, IReadOnlyList<LaneCard> cards)
    {
        ArgumentNullException.ThrowIfNull(pack);
        var by = cards.ToDictionary(c => c.Id);
        return pack with { Minions = pack.Minions.Select(m => LaneMinions.Has(m.Id) ? LaneMinions.Build(pack, m, LaneMinions.Of(m.Id)) : m).ToArray(), Characters = pack.Characters.Select(c => by.TryGetValue(c.Id, out var card) ? c with { Build = Build(pack, c, card) } : c).ToArray() };
    }

    private static CharacterBuild Build(ContentPack pack, CharacterDef who, LaneCard card)
    {
        double boost = card.Damage / 100.0 - 1.0;
        return new CharacterBuild(who.Build.Name, who.Build.SchoolId)
        {
            Level = who.Build.Level, BaseMaxHealth = card.Health, BaseStartingPips = 2, BaseDamageBoost = boost, BaseHealingOut = boost, Deck = !card.Whole && card.Hits.Count + card.Helps.Count == 0 ? DeckOf(pack, who, card.Kind) : Given(pack, DeckOf(pack, who, card.Kind), card),
        };
    }

    /// <summary>The deck with the attacks or the helps its card names in place of the usual ones.</summary>
    private static Deck Given(ContentPack pack, Deck usual, LaneCard card)
    {
        static DeckCard One(string text) => Copies(text) ?? throw new FormatException(text);
        bool Hits(DeckCard c) => LaneCards.Hurts(pack.AnySpell(c.SpellId)!);
        return usual with { Cards = (card.Whole || card.Hits.Count > 0 ? card.Hits.Select(One) : usual.Cards.Where(Hits)).Concat(card.Whole || card.Helps.Count > 0 ? card.Helps.Select(One) : usual.Cards.Where(c => !Hits(c))).ToArray() };
    }

    /// <summary>"3x fire.spark".</summary>
    internal static DeckCard? Copies(string? text) =>
        text?.Split("x ") is [var many, var id] && int.TryParse(many, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int copies) ? new(id, copies) : null;

    internal static bool Simple(Spell s) =>
        s is { VersionOf: null, Fusion: null, ShadowPips: 0, UsedUp: false, Better: null, ItemOnly: false, IsX: false, WasX: false, PipCost: >= 0 and <= MostPips, Mode: not (TargetMode.SelectedEnemies or TargetMode.SelectedAllies or TargetMode.OwnMinion or TargetMode.EnemyMinion or TargetMode.OtherAlly) }
        && s.SchoolPips.Count == 0 && s.Shares.Count == 0 && s.SelfHits.Count == 0 && s.Also.Count == 0 && s.AllowedInPvE
        && s.Effects.Concat(s.CasterEffects).All(e => e is DamageEffect or DotEffect or HealEffect or HotEffect or BladeEffect or WeaknessEffect or ShieldEffect or TrapEffect or StunEffect);

    /// <summary>Its own cards as far as they fit this mode, then others of its school: five attacks (four and more help for whoever helps others), the ones nearest to its own level, and what its <see cref="LaneKind"/> is there
    /// for. An attacker has three cards that make its own hits better.</summary>
    internal static Deck DeckOf(ContentPack pack, CharacterDef who, LaneKind kind)
    {
        var own = who.Build.Deck!.Cards.Select(c => pack.AnySpell(c.SpellId)).OfType<Spell>().Where(Simple).ToArray();
        // The moon and the like have few attacks of their own: balance has the rest.
        IEnumerable<Spell> Of(string school) => pack.Spells.Where(s => s.SchoolId == school && Simple(s)).OrderBy(s => Math.Abs((s.Level ?? 0) - who.Build.Level)).ThenBy(s => s.Id, StringComparer.Ordinal);
        var others = Of(who.Build.SchoolId).Concat(Of("balance"));
        var all = own.Concat(others).DistinctBy(s => s.Id).ToArray();
        // Never only dear ones: two of the attacks cost two pips or less.
        var attacks = all.Where(s => LaneCards.Hurts(s)).ToArray();
        var cheap = attacks.Where(s => s.PipCost <= 2).Take(2).ToArray();
        // A boss hits everybody with one of them. It is there once only: three copies made most of its strength (user, 2026-12-30: "The bosses seem very strong").
        var wide = kind.IsBoss() ? attacks.Where(s => s.Mode == TargetMode.AllEnemies && !cheap.Contains(s)).Take(1).ToArray() : [];
        int many = kind == LaneKind.Attack || kind.IsBoss() ? Attacks : Attacks - 1;
        var hits = cheap.Concat(wide).Concat(attacks.Where(s => !cheap.Contains(s) && !wide.Contains(s))).Take(many).ToArray();
        if (kind != LaneKind.Attack)
            return With(Helps(kind).Select(id => new DeckCard(id, kind.IsBoss() ? 1 : 2)));
        return With(all.Where(s => !LaneCards.Hurts(s) && s.PipCost <= 2 && s.Effects.All(e => e is BladeEffect or TrapEffect or WeaknessEffect or StunEffect)).Take(Helpers).Select(s => new DeckCard(s.Id, 1)));

        Deck With(IEnumerable<DeckCard> helps) => new(who.Build.Deck!.Id, who.Build.Deck.Name, who.Build.SchoolId, hits.Select(s => new DeckCard(s.Id, wide.Contains(s) ? 1 : 3)).Concat(helps).ToArray()) { MaxCards = 60, MaxCopies = 4 };
    }

    /// <summary>A monster in a small duel, with the health it has left.</summary>
    internal static SeatPlan MonsterSeat(string id, int health) => new(null) { Character = id, StartHealth = health, ReshuffleWhenEmpty = true };
    internal static SeatPlan GuardSeat(string minion, int health) => new(null) { Guard = minion, StartHealth = health, Level = Level };
    /// <summary>The wizard of this school with the first ready-made deck of it, always the same.</summary>
    internal static SeatPlan WizardSeat(ContentPack pack, string school, int health) => new(school) { Deck = pack.DeckById($"deck.wizard-{school}"), Level = Level, StartHealth = health, ReshuffleWhenEmpty = true };

    public static int WizardHealth(string school) => WizardLevels.Exact(school, Level).Health;
    public static int GuardHealth(MinionKind kind) => LaneMinions.Of(kind.Id).Health;
}
