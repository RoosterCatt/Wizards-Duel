using System.Text.Json.Serialization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>What a pack is about (user, 2026-12-05, items 1a and 1b). New kinds only at the end: the value is saved.</summary>
public enum PackTheme
{
    /// <summary>Mostly cards of one school, up to a level.</summary>
    School,
    /// <summary>Cards that need shadow pips, and cards they are fused with.</summary>
    Shadow,
    /// <summary>Cards that two of are fused into a third.</summary>
    Fusion,
    /// <summary>Cards that bring minions.</summary>
    Minion,
    /// <summary>Cards put on other cards, and cards to put them on.</summary>
    Enchant,
    /// <summary>Any card at all, each as likely (user, 2026-12-05).</summary>
    AllCards,
    /// <summary>Basic cards of level 1 to 50: no versions, fusions, minions, shadow or school pips, as the default decks (user, 2026-12-05).</summary>
    Basic,
    /// <summary>Blades, traps, weaknesses and shields, some enchants, a few of anything (user, 0.8.3).</summary>
    Support,
    /// <summary>Every universal card (astral, shadow and the schoolless charms), from the build-time Universal-pool snapshot (user, 0.8.4.3, U25).</summary>
    Universal,
}

/// <summary>One kind of pack. <paramref name="School"/> and <paramref name="Level"/> are only for a school pack: no card of a higher level is in it.</summary>
public sealed record PackKind(PackTheme Theme, string? School = null, int Level = WizardLevels.Default)
{
    [JsonIgnore]
    public string Name => Theme switch
    {
        PackTheme.School => $"{char.ToUpperInvariant(School![0])}{School[1..]} pack, level {Level}",
        PackTheme.Shadow => "Shadow pack",
        PackTheme.Fusion => "Fusion pack",
        PackTheme.Minion => "Minion pack",
        PackTheme.AllCards => "All cards pack",
        PackTheme.Basic => "Basic pack",
        PackTheme.Support => "Support pack",
        PackTheme.Universal => "Universal pack",
        _ => "Enchant pack",
    };
}

/// <summary>A tournament with a draft: every entrant opens the same number of packs, keeps all of every pack, and builds one deck from them
/// (user, 2026-12-05, items 1 and S1). <paramref name="Kinds"/>: the packs in turn, the first pack is the first kind, and so on round again.</summary>
/// <param name="Seed">Makes everybody's packs. The packs of one person are the same on every computer.</param>
public sealed record DraftRules(int Packs, int Minutes, IReadOnlyList<PackKind> Kinds, int Seed)
{
    /// <summary>Every person picks their own packs out of <see cref="Kinds"/> before opening them (user, 2026-12-05). Computers, and a person who
    /// picked none, get the kinds in turn.</summary>
    public bool PlayersPick { get; init; }

    // By value, kinds in their order: a record compares a list by reference, and a guest reads a new lobby state (a new list) whenever the host says anything.
    // A draft kept "while its rules are the lobby's rules" would otherwise be thrown away, with the deck in it, every time a guest opened it again.
    public bool Equals(DraftRules? other) => other is not null && (Packs, Minutes, Seed, PlayersPick) == (other.Packs, other.Minutes, other.Seed, other.PlayersPick)
        && (ReferenceEquals(Kinds, other.Kinds) || Kinds is not null && other.Kinds is not null && Kinds.SequenceEqual(other.Kinds));

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Packs);
        hash.Add(Minutes);
        hash.Add(Seed);
        hash.Add(PlayersPick);
        foreach (var kind in Kinds ?? Array.Empty<PackKind>()) hash.Add(kind);
        return hash.ToHashCode();
    }

    [JsonIgnore]
    public bool IsSane => Packs is >= Draft.MinPacks and <= Draft.MaxPacks && Draft.MinuteChoices.Contains(Minutes) && Kinds is { Count: > 0 and <= Draft.MaxKinds }
        && Kinds.All(k => Enum.IsDefined(k.Theme) && (k.Theme != PackTheme.School || DuelSetup.IsMainSchool(k.School) && k.Level == WizardLevels.Fit(k.Level)));

    /// <summary>The kinds of a person's packs, one for each pack: theirs when they may pick and picked a whole set out of <see cref="Kinds"/>,
    /// else the kinds in turn.</summary>
    public IReadOnlyList<PackKind> KindsFor(IReadOnlyList<PackKind>? picked) =>
        PlayersPick && picked is { } p && p.Count == Packs && p.All(Kinds.Contains) ? p.ToArray()
            : Enumerable.Range(0, Packs).Select(i => Kinds[i % Kinds.Count]).ToArray();
}

/// <summary>Opening packs and building a deck out of them.</summary>
public static class Draft
{
    public const int CardsInPack = 7;
    /// <summary>The host sets any number of packs from here to <see cref="MaxPacks"/> (user, 2026-12-05).</summary>
    public const int MinPacks = 2, MaxPacks = 12;
    /// <summary>Every kind there is: the eight themes and a school pack of each of the seven schools.</summary>
    public const int MaxKinds = 15;
    public static readonly IReadOnlyList<int> MinuteChoices = new[] { 10, 20, 30 };

    // How each card of a pack is drawn: one roll picks a part, then a card of it, each as likely.
    // A school pack (user, 0.8.3): 65 in 100 its school, 25 the other six of the seven schools, 10 any card of none of the seven.
    // A support pack (user, 0.8.3): 65 a blade, trap, weakness or shield, 20 an enchant, 15 anything else.
    // The other themes: 60 the theme, 25 cards that go with it, 15 anything. OURS (user, 2026-12-05: "more likely", "a much higher chance",
    // "a small chance").
    internal static readonly (double Theme, double With) SchoolShares = (0.65, 0.25), SupportShares = (0.65, 0.20), ThemeShares = (0.60, 0.25);

    /// <summary>The cards that can be in a pack at all: cards that go in decks (shadow and astral ones too, as any wizard may have them), with all
    /// versions as one card.</summary>
    private static IEnumerable<Spell> Cards(ContentPack pack) =>
        pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && s.VersionOf is null && s.AllowedInPvE && pack.Schools.Any(k => k.Id == s.SchoolId));

    /// <summary>The highest level of a card in a basic pack.</summary>
    public const int BasicLevel = 50;

    /// <summary>A basic card, as the default decks hold (pinned in Cards50DeckTests): no version, not made by fusing, brings no minion, needs no
    /// shadow or school pips. Its level is checked where the pack is drawn.</summary>
    public static bool IsBasic(Spell s) => s.Version is null && s.Fusion is null && !s.Summons.Any() && s.ShadowPips == 0 && s.SchoolPips.Count == 0;

    /// <summary>The cards of an entrant, pack by pack. <paramref name="who"/> is their name: the same name gets the same packs.</summary>
    /// <param name="picked">The kinds the person picked (<see cref="DraftRules.PlayersPick"/>); null = the kinds in turn.</param>
    public static IReadOnlyList<IReadOnlyList<Spell>> Open(ContentPack pack, DraftRules rules, string who, int level, IReadOnlyList<PackKind>? picked = null)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(rules);
        var kinds = rules.KindsFor(picked);
        var all = new List<IReadOnlyList<Spell>>(rules.Packs);
        for (int i = 0; i < rules.Packs; i++)
            all.Add(OpenOne(pack, kinds[i], level, new Random(Mix(rules.Seed, who, i))));
        return all;
    }

    /// <summary>A few cards that can be in a pack of this kind, to show before it is opened: the same ones every time.</summary>
    public static IReadOnlyList<Spell> Preview(ContentPack pack, PackKind kind, int level, int count = 5)
    {
        ArgumentNullException.ThrowIfNull(pack);
        int most = kind.Theme == PackTheme.School ? kind.Level : kind.Theme == PackTheme.Basic ? Math.Min(level, BasicLevel) : level;
        var cards = Cards(pack).Where(s => (s.PvPLevel ?? 0) <= most).ToArray();
        var theme = Parts(pack, kind, cards)[0].From;
        var from = theme.Count > 0 ? theme : cards;
        var dice = new Random(Mix(0, kind.Name, (int)kind.Theme));
        return from.OrderBy(s => s.Id, StringComparer.Ordinal).OrderBy(_ => dice.Next()).Take(count).ToArray();
    }

    /// <summary>How many of each card an entrant has.</summary>
    public static IReadOnlyDictionary<string, int> Pool(IEnumerable<IReadOnlyList<Spell>> packs) =>
        packs.SelectMany(p => p).GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.Count());

    /// <summary>One pack. <paramref name="level"/> is the level of the duels: no card above it unless it is a school pack of a higher level,
    /// and no card above the level of a school pack.</summary>
    public static IReadOnlyList<Spell> OpenOne(ContentPack pack, PackKind kind, int level, Random dice)
    {
        int most = kind.Theme == PackTheme.School ? kind.Level : kind.Theme == PackTheme.Basic ? Math.Min(level, BasicLevel) : level;
        var cards = Cards(pack).Where(s => (s.PvPLevel ?? 0) <= most).ToArray();
        var parts = Parts(pack, kind, cards);
        var drawn = new List<Spell>(CardsInPack);
        for (int i = 0; i < CardsInPack; i++)
        {
            double roll = dice.NextDouble(), upTo = 0;
            var from = parts[^1].From;
            foreach (var (share, part) in parts)
                if (roll < (upTo = Math.Round(upTo + share, 9))) { from = part; break; }
            if (from.Count == 0) from = cards;
            drawn.Add(from[dice.Next(from.Count)]);
        }
        return drawn;
    }

    /// <summary>The parts a card of a pack is drawn from, with the share of each; the first is the theme. The shares add up to 1.</summary>
    internal static IReadOnlyList<(double Share, IReadOnlyList<Spell> From)> Parts(ContentPack pack, PackKind kind, IReadOnlyList<Spell> cards)
    {
        switch (kind.Theme)
        {
            case PackTheme.School:
            {
                var (own, others) = SchoolShares;
                return new (double, IReadOnlyList<Spell>)[]
                {
                    (own, cards.Where(s => s.SchoolId == kind.School).ToArray()),
                    (others, cards.Where(s => s.SchoolId != kind.School && Spell.SevenSchools.Contains(s.SchoolId)).ToArray()),
                    (1 - own - others, cards.Where(s => !Spell.SevenSchools.Contains(s.SchoolId)).ToArray()),
                };
            }
            case PackTheme.Support:
            {
                var (charms, enchants) = SupportShares;
                return new (double, IReadOnlyList<Spell>)[]
                {
                    (charms, cards.Where(IsSupport).ToArray()),
                    (enchants, cards.Where(s => s.IsEnchant).ToArray()),
                    (1 - charms - enchants, cards.Where(s => !IsSupport(s) && !s.IsEnchant).ToArray()),
                };
            }
            case PackTheme.AllCards or PackTheme.Basic or PackTheme.Universal:          // only its own cards, each as likely
                return new (double, IReadOnlyList<Spell>)[] { (1.0, Split(pack, kind, cards).Theme) };
            default:
            {
                var (theme, with) = ThemeShares;
                var (mine, goes) = Split(pack, kind, cards);
                return new (double, IReadOnlyList<Spell>)[] { (theme, mine), (with, goes), (1 - theme - with, cards) };
            }
        }
    }

    /// <summary>A card of a support pack: no attack, and a blade, trap, weakness or shield on somebody.</summary>
    public static bool IsSupport(Spell s) =>
        !s.IsEnchant && !s.IsDamaging && s.AllEffects.Any(e => e is BladeEffect or TrapEffect or WeaknessEffect or ShieldEffect);

    /// <summary>The cards of the theme, and the cards that go with them.</summary>
    private static (IReadOnlyList<Spell> Theme, IReadOnlyList<Spell> Support) Split(ContentPack pack, PackKind kind, IReadOnlyList<Spell> cards)
    {
        // Parts of a fusion: the two cards named by a card that is made.
        var formulas = pack.Spells.Where(s => s.Fusion is not null).Select(s => s.Fusion!).ToArray();
        bool IsPart(Spell s) => formulas.Any(f => f.A == s.Id || f.B == s.Id);
        bool FusesWithShadow(Spell s) => formulas.Any(f => (f.A == s.Id || f.B == s.Id) && cards.Any(o => o.ShadowPips > 0 && (o.Id == f.A || o.Id == f.B)));
        switch (kind.Theme)
        {
            case PackTheme.School:
                return (cards.Where(s => s.SchoolId == kind.School).ToArray(), cards.Where(s => s.SchoolId != kind.School).ToArray());
            case PackTheme.Shadow:
                return (cards.Where(s => s.ShadowPips > 0).ToArray(), cards.Where(s => s.ShadowPips == 0 && FusesWithShadow(s)).ToArray());
            case PackTheme.Fusion:
                return (cards.Where(IsPart).ToArray(), cards.Where(s => !IsPart(s) && s.IsDamaging).ToArray());
            case PackTheme.AllCards:
                return (cards, Array.Empty<Spell>());
            case PackTheme.Basic:
                return (cards.Where(IsBasic).ToArray(), Array.Empty<Spell>());
            case PackTheme.Universal:
                return (cards.Where(s => SampleContent.UniversalPoolIds.Contains(s.Id)).ToArray(), Array.Empty<Spell>());
            case PackTheme.Minion:
                return (cards.Where(s => s.Summons.Any()).ToArray(), cards.Where(s => !s.Summons.Any() && s.Mode is TargetMode.Self or TargetMode.SelfOrAlly && !s.IsDamaging).ToArray());
            default:
                return (cards.Where(s => s.IsEnchant).ToArray(), cards.Where(s => !s.IsEnchant && s.IsDamaging).ToArray());   // 0.8.3: was Enchant (one already put on), so it held none
        }
    }

    /// <summary>A deck of one school out of the cards an entrant has: for a computer, and for a person whose time ran out. Their own school's cards
    /// that can be cast here first, the cheapest first, then the others, as many as the deck rules let in.</summary>
    public static Deck Build(ContentPack pack, IReadOnlyDictionary<string, int> pool, string school, DuelFormat format, int level, string name)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(pool);
        var deck = DeckRules.New($"draft.{school}", name, school);
        var spells = pool.Keys.Select(pack.Spell).Where(s => DeckRules.IsAllowed(s, format, level))
            .OrderBy(s => s.SchoolId == school ? 0 : 1).ThenBy(s => s.IsDamaging ? 0 : 1).ThenBy(s => s.PipCost).ThenBy(s => s.Id, StringComparer.Ordinal);
        foreach (var spell in spells)
            for (int i = 0; i < pool[spell.Id] && DeckRules.Count(deck, false) < DeckRules.MaxCards; i++)
            {
                var next = DeckRules.Add(deck, spell, false);
                if (next == deck) break;
                deck = next;
            }
        return deck;
    }

    /// <summary>The school with most cards in the pool, the first of the seven when two have as many.</summary>
    public static string BestSchool(ContentPack pack, IReadOnlyDictionary<string, int> pool) =>
        Spell.SevenSchools.OrderByDescending(s => pool.Where(p => pack.Spell(p.Key).SchoolId == s).Sum(p => p.Value)).First();

    /// <summary>True when every card of the deck, in both piles, is in the pool as often.</summary>
    public static bool Fits(Deck deck, IReadOnlyDictionary<string, int> pool) =>
        deck.Cards.Concat(deck.SideCards).GroupBy(c => c.SpellId).All(g => pool.GetValueOrDefault(g.Key) >= g.Sum(c => c.Copies));

    /// <summary>A number from the seed, a name and a pack that is the same on every computer and in every run (no string hash of .NET: that
    /// changes from run to run).</summary>
    private static int Mix(int seed, string who, int pack)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (char c in who.ToLowerInvariant()) h = (h ^ c) * 16777619;
            h = (h ^ (uint)seed) * 16777619;
            h = (h ^ (uint)pack) * 16777619;
            return (int)(h & 0x7fffffff);
        }
    }
}
