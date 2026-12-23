using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>What a deck may hold: the cards of the main deck, copies of one card, copies of one card of the deck's own school, and the treasure cards.
/// <see cref="Standard"/> is what <see cref="DeckRules"/> has always allowed; a run starts with less room and its worn deck piece sets others (<c>RunGear.DeckLimitsOf</c>, C7).
/// Item cards of worn gear are never counted against any of them.</summary>
public sealed record DeckLimits(int Cards, int Copies, int SchoolCopies, int Treasure)
{
    public static readonly DeckLimits Standard = new(DeckRules.MaxCards, DeckRules.MaxCopies, DeckRules.MaxSchoolCopies, DeckRules.MaxTreasure);
}

/// <summary>What a deck may hold, at every level: the numbers of the "Advanced" decks that Wizard101 gives every level 50 wizard
/// (60 cards, 4 of one spell, 6 of one spell of the deck's school, 25 treasure cards). Every change to a deck gives a new one.</summary>
public static class DeckRules
{
    public const int MaxCards = 60;
    public const int MaxCopies = 4;
    public const int MaxSchoolCopies = 6;
    public const int MaxTreasure = 25;
    public const int MaxNameLength = 24;

    /// <summary>A ready-made deck that loses cards to the level rule of PvP gets more copies of its others, up to this many cards.</summary>
    public const int FullEnough = 14;

    /// <summary>The ready-made decks for wizards start with this in the card file.</summary>
    private const string ReadyMade = "deck.wizard-";

    public static Deck New(string id, string name, string school) => new(id, name, school, Array.Empty<DeckCard>())
    {
        MaxCards = MaxCards, MaxCopies = MaxCopies, MaxSchoolCopies = MaxSchoolCopies, MaxTreasure = MaxTreasure,
    };

    /// <summary>The ready-made decks of a school, in the order of the card file.</summary>
    public static IReadOnlyList<Deck> Ready(ContentPack pack, string school) =>
        pack.Decks.Where(d => IsReadyMade(d) && Same(d.School, school)).ToArray();

    /// <summary>The ready-made decks that suit this kind of duel: those with every card allowed in it, or, when the level leaves none whole, those
    /// that can still be played.</summary>
    public static IReadOnlyList<Deck> Ready(ContentPack pack, string school, DuelFormat format, int level)
    {
        var all = Ready(pack, school);
        var whole = all.Where(d => NotAllowed(pack, d, format, level).Count == 0).ToArray();
        return whole.Length > 0 ? whole : all.Where(d => CanBePlayed(pack, FillUp(pack, d, format, level), format, level)).ToArray();
    }

    public static bool IsReadyMade(Deck deck) => deck.Id.StartsWith(ReadyMade, StringComparison.Ordinal);

    /// <summary>The deck as a duel of this level uses it. The ready-made ones are made for level 50: when PvP takes cards away they get more copies of
    /// their others, and above level 50 they grow as much as the health does, because the same few attacks would not finish anybody. They keep
    /// at least as many attacks as they had, as far as the limits for copies go. A deck somebody made is never changed.</summary>
    public static Deck FillUp(ContentPack pack, Deck deck, DuelFormat format, int level)
    {
        if (!IsReadyMade(deck)) return deck;
        var full = deck with { Cards = deck.Cards.Where(c => IsAllowed(pack.Spell(c.SpellId), format, level)).ToArray() };
        if (full.Cards.Count == 0) return deck;
        double more = Math.Max(1, WizardLevels.Health(deck.School, level) / (double)WizardLevels.Health(deck.School, WizardLevels.Default));
        if (more == 1 && full.Cards.Count == deck.Cards.Count) return deck;
        return Refill(pack, deck, full, more);
    }

    /// <summary><paramref name="full"/> (<paramref name="deck"/> with some cards left out) with more copies of the cards it has left: up to <paramref name="more"/> times the attacks and the cards
    /// <paramref name="deck"/> had (at least <see cref="FullEnough"/> cards), as far as the limits for copies go.</summary>
    private static Deck Refill(ContentPack pack, Deck deck, Deck full, double more)
    {
        var spells = full.Cards.Select(c => pack.Spell(c.SpellId)).ToArray();
        int Attacks(Deck d) => d.Cards.Where(c => pack.Spell(c.SpellId).IsDamaging).Sum(c => c.Copies);
        int Target(int cards) => Math.Min(MaxCards, Math.Max((int)Math.Ceiling(cards * more), cards));
        int attacks = Target(Attacks(deck)), all = Math.Max(FullEnough, Target(Count(deck, false)));
        Fill(spells.Where(s => s.IsDamaging).ToArray(), () => Attacks(full) < attacks);
        Fill(spells, () => Count(full, false) < all);
        return full;

        // One more copy of each in turn, until there are enough or no more fit.
        void Fill(Spell[] from, Func<bool> tooFew)
        {
            for (int before = -1; before != Count(full, false) && tooFew();)
            {
                before = Count(full, false);
                foreach (var spell in from)
                    if (tooFew()) full = Add(full, spell, false);
            }
        }
    }

    /// <summary>True for a deck that mostly hits all enemies at once. It is made for two or more of them; against one it only pays too much.</summary>
    public static bool HitsEverybody(ContentPack pack, Deck deck)
    {
        int all = 0, attacks = 0;
        foreach (var c in deck.Cards)
        {
            var spell = pack.Spell(c.SpellId);
            if (!spell.IsDamaging) continue;
            attacks += c.Copies;
            if (spell.Mode == TargetMode.AllEnemies) all += c.Copies;
        }
        return all * 5 >= attacks * 2 && all > 0;
    }

    /// <summary>True for a deck with a card that brings a minion.</summary>
    public static bool BringsMinions(ContentPack pack, Deck deck) => deck.Cards.Any(c => pack.Spell(c.SpellId).Summons.Any());

    /// <summary>The decks a wizard with a random deck draws from, each with the same chance: the ready-made ones that fit, then the home-made
    /// ones of its school that can be played.</summary>
    /// <param name="side">How many wizards fight on its side. Four leave no place for a minion, so the ready-made decks with minions are left out.</param>
    /// <param name="enemies">Against one enemy the ready-made decks that hit everybody are left out.</param>
    /// <param name="petPlaces">Every wizard has a pet place (Sandbox, item 8a): a full side has room for minions after all.</param>
    public static IReadOnlyList<Deck> RandomPool(ContentPack pack, string school, DuelFormat format, int level, int side, int enemies, IEnumerable<Deck> homeMade,
        bool petPlaces = false) =>
        Ready(pack, school, format, level).Where(d => (enemies > 1 || !HitsEverybody(pack, d)) && (petPlaces || side < DuelState.Places || !BringsMinions(pack, d)))
            .Concat(homeMade.Where(d => Same(d.School, school) && IsFine(pack, d) && CanBePlayed(pack, d, format, level))).ToArray();

    /// <summary>[user 2026-12-09, P1 note 2] The cards of the deck a wizard of an event of level <paramref name="cap"/> may hold: those whose <see cref="Spell.Level"/> is at or below it (a card with no level box number
    /// is kept, as it is today: there is nothing to compare) and that the format allows at <paramref name="level"/>, main and treasure cards. A main deck that lost cards gets more copies of its others like
    /// <see cref="FillUp"/>. Null when no main card is left. The deck keeps its id and name.</summary>
    public static Deck? CapToLevel(ContentPack pack, Deck deck, DuelFormat format, int level, int cap)
    {
        bool Fits(Spell s) => (s.Level is null || s.Level <= cap) && IsAllowed(s, format, level);
        DeckCard[] Keep(IReadOnlyList<DeckCard> cards) => cards.Where(c => Fits(pack.Spell(c.SpellId))).ToArray();
        var capped = deck with { Cards = Keep(deck.Cards), SideCards = Keep(deck.SideCards) };
        if (capped.Cards.Count == 0) return null;
        return capped.Cards.Count == deck.Cards.Count ? capped : Refill(pack, deck, capped, 1);
    }

    /// <summary>[user 2026-12-09, P1 note 2] The decks a computer wizard of an event of level <paramref name="cap"/> draws from: each deck of <paramref name="pool"/> (a <see cref="RandomPool"/> of
    /// <paramref name="school"/>) as <see cref="CapToLevel"/> makes it, those that can still be played (<see cref="CanBePlayed"/>), in the pool's order. When none can, one deck of the school's own
    /// cards up to the cap, in the shape of the starter deck (up to 3 of each attack and 2 of each other card, 14 cards). When even that cannot be played (a school with almost no card that low),
    /// the deck with the most cards, whatever it holds; an empty list only when nothing at or below the cap is left at all (the caller then deals as it always did).</summary>
    public static IReadOnlyList<Deck> CappedPool(ContentPack pack, IReadOnlyList<Deck> pool, string school, DuelFormat format, int level, int cap)
    {
        var capped = pool.Select(d => CapToLevel(pack, d, format, level, cap)).Where(d => d is not null).Select(d => d!).ToArray();
        var playable = capped.Where(d => CanBePlayed(pack, d, format, level)).ToArray();
        if (playable.Length > 0) return playable;
        var legal = pack.Spells.Where(s => s.GoesInDecks && !s.ItemOnly && Same(s.SchoolId, school) && (s.Level is null || s.Level <= cap) && IsAllowed(s, format, level)).ToArray();
        var starter = New(ReadyMade + school + "-starter", "Starter", school);
        foreach (var spell in legal.Where(s => s.IsDamaging).Concat(legal.Where(s => !s.IsDamaging)))
            for (int i = 0, copies = spell.IsDamaging ? 3 : 2; i < copies && Count(starter, false) < FullEnough; i++)
                starter = Add(starter, spell, false);
        if (CanBePlayed(pack, starter, format, level)) return new[] { starter };
        var most = capped.Append(starter).OrderByDescending(d => Count(d, false)).First();
        return Count(most, false) > 0 ? new[] { most } : Array.Empty<Deck>();
    }

    /// <summary>[P1 note 3, user 2026-12-09] A content enemy CHARACTER's authored deck (<see cref="RunEnemies"/>), capped to its cards whose <see cref="Spell.Level"/> is at or below
    /// <paramref name="cap"/> (the node/event level) the way the player's deck is capped: a card with no level box number is kept (there is nothing to compare), and the enemy's OWN
    /// boss spells (<see cref="ContentPack.BossSpells"/>) are kept whatever their level (a boss keeps its <c>bossSpells</c>). A main deck that lost cards gets more copies of its
    /// others (like <see cref="CapToLevel"/>, so the enemy still fields a full deck, only of lower-level cards). Nothing above the cap is ever added. Returns the deck unchanged when
    /// nothing is above the cap, and the uncapped deck as a defensive fallback if the cap would leave no main card at all (better a full deck than an at-once out-of-cards loss).</summary>
    public static Deck CapCharacterDeck(ContentPack pack, Deck deck, int cap)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(deck);
        bool Keep(DeckCard c)
        {
            var s = pack.AnySpell(c.SpellId);
            if (s is null) return true;                                  // an id the pack does not know: leave it, as CapToLevel does for a missing level
            if (pack.BossSpells.Any(b => b.Id == s.Id)) return true;     // the boss's own spells are never capped
            return s.Level is null or <= 0 || s.Level <= cap;            // no level box number (null or 0) is never "above"
        }
        var keptMain = deck.Cards.Where(Keep).ToArray();
        var keptSide = deck.SideCards.Where(Keep).ToArray();
        if (keptMain.Length == deck.Cards.Count && keptSide.Length == deck.SideCards.Count) return deck;
        if (keptMain.Length == 0) return deck;                           // nothing at or below the cap: leave the deck whole rather than hand an empty one
        // Set the boss's own spells aside: Refill resolves cards with pack.Spell, which does not know boss spells, so they must not be in the deck it tops up. They go back after.
        bool IsBoss(DeckCard c) => pack.BossSpells.Any(b => b.Id == c.SpellId);
        var bossMain = keptMain.Where(IsBoss).ToArray();
        var plainKept = deck with { Cards = keptMain.Where(c => !IsBoss(c)).ToArray(), SideCards = keptSide };
        var plainAll = deck with { Cards = deck.Cards.Where(c => !IsBoss(c)).ToArray(), SideCards = deck.SideCards };
        var refilled = plainKept.Cards.Count == 0 ? plainKept : Refill(pack, plainAll, plainKept, 1);
        return bossMain.Length == 0 ? refilled : refilled with { Cards = refilled.Cards.Concat(bossMain).ToArray() };
    }

    /// <summary>False for a deck somebody has only just begun: the cards allowed in this kind of duel have to fill one hand and hold an attack.</summary>
    public static bool CanBePlayed(ContentPack pack, Deck deck, DuelFormat format, int level)
    {
        var allowed = deck.Cards.Select(c => (Spell: pack.Spell(c.SpellId), c.Copies)).Where(c => IsAllowed(c.Spell, format, level)).ToArray();
        return allowed.Sum(c => c.Copies) >= CardPiles.MaxHand && allowed.Any(c => c.Spell.IsDamaging);
    }

    // ---- looking ----

    public static IReadOnlyList<DeckCard> Pile(Deck deck, bool treasure) => treasure ? deck.SideCards : deck.Cards;

    public static int Count(Deck deck, bool treasure) => Pile(deck, treasure).Sum(c => c.Copies);

    public static int Copies(Deck deck, string spellId, bool treasure) =>
        Pile(deck, treasure).Where(c => c.SpellId == spellId).Sum(c => c.Copies);

    /// <summary>[U4] The badge of a card tile in a deck editor that works from a pool of owned cards (a run's collection): "used of owned" for a card with one version, and for a card
    /// with several owned versions ONE "letter used/owned" per version in the order A, B, C, e.g. "A 1/2 \u00B7 B 0/1" (a middle dot between), so the tile counts every version and not only the shown one.
    /// <paramref name="versions"/> are the owned versions of the family (what the browser stacks on the tile, A first); copies in the deck are of the main and the treasure pile together.</summary>
    public static string PoolBadge(Deck deck, IReadOnlyList<Spell> versions, IReadOnlyDictionary<string, int> pool)
    {
        int Used(Spell s) => Copies(deck, s.Id, false) + Copies(deck, s.Id, true);
        if (versions.Count == 1) return $"{Used(versions[0])} of {pool.GetValueOrDefault(versions[0].Id)}";
        return string.Join(" \u00B7 ", versions.Select(s => $"{s.Letter ?? "A"} {Used(s)}/{pool.GetValueOrDefault(s.Id)}"));
    }

    /// <summary>The same with all versions of the spell.</summary>
    public static int FamilyCopies(Deck deck, string family, bool treasure) => Pile(deck, treasure).Where(c => IsOf(c.SpellId, family)).Sum(c => c.Copies);

    /// <summary>True for a card and its versions: their ids are that of the card with a letter after it (checked when a pack is loaded).</summary>
    private static bool IsOf(string spellId, string family) => spellId.StartsWith(family, StringComparison.Ordinal)
        && (spellId.Length == family.Length || spellId.Length == family.Length + 2 && spellId[family.Length] == '.');

    /// <summary>The most copies of this spell in the main deck, all its versions together. <paramref name="limits"/>: the limits of a run with a deck piece worn (null = today's).</summary>
    public static int CopyLimit(Deck deck, Spell spell, DeckLimits? limits = null)
    {
        limits ??= DeckLimits.Standard;
        return Math.Min(spell.MaxCopies ?? int.MaxValue, Same(spell.SchoolId, deck.School) ? limits.SchoolCopies : limits.Copies);
    }

    /// <summary>The cards of both piles that a wizard of this level may not use in this kind of duel. They are left out when one starts.</summary>
    public static IReadOnlyList<Spell> NotAllowed(ContentPack pack, Deck deck, DuelFormat format, int level)
    {
        var ids = deck.Cards.Concat(deck.SideCards).Select(c => c.SpellId).ToHashSet();
        return pack.Spells.Where(s => ids.Contains(s.Id) && !IsAllowed(s, format, level)).ToArray();
    }

    /// <summary>The cards of the main deck that PvP bans and that still stay in it to be fused, see <see cref="Fusion.KeptInPvP"/>.</summary>
    public static IReadOnlyList<Spell> OnlyForFusing(ContentPack pack, Deck deck, int level)
    {
        var main = deck.Cards.SelectMany(c => Enumerable.Repeat(pack.Spell(c.SpellId), c.Copies)).ToArray();
        var kept = Fusion.KeptInPvP(main, pack.FusionsOf(deck.School), level);
        return kept.Count == 0 ? Array.Empty<Spell>() : pack.Spells.Where(s => kept.Contains(s.Id)).ToArray();
    }

    /// <summary>True for a card that PvP allows, but only for wizards of a higher level than this.</summary>
    public static bool IsAbove(Spell spell, int level) => spell.AllowedInPvP && spell.PvPLevel > level;

    /// <summary>Which of the deck's cards are left out in PvP and why, or null when every card may be used.</summary>
    public static string? LeftOutInPvP(ContentPack pack, Deck deck, int level)
    {
        var fuse = OnlyForFusing(pack, deck, level);
        var not = NotAllowed(pack, deck, DuelFormat.PvPAlternating, level).Where(s => !fuse.Contains(s) || Copies(deck, s.Id, true) > 0).ToArray();
        string? only = Names(fuse) is { } names ? $"Only for fusing in PvP: {names}." : null;
        if (not.Length == 0) return only;
        var parts = new List<string>();
        if (Names(not.Where(s => !IsAbove(s, level))) is { } never) parts.Add($"Not allowed in PvP: {never}.");
        if (Names(not.Where(s => IsAbove(s, level)).OrderBy(s => s.PvPLevel), s => $"{s.FullName} (level {s.PvPLevel})") is { } high)
            parts.Add($"Too high for level {level}: {high}.");
        return string.Join(" ", parts) + " A PvP duel leaves them out." + (only is null ? "" : " " + only);
    }

    private static string? Names(IEnumerable<Spell> spells, Func<Spell, string>? say = null)
    {
        var all = spells.Select(say ?? (s => s.FullName)).ToArray();
        return all.Length == 0 ? null : string.Join(", ", all.Take(4)) + (all.Length > 4 ? $" and {all.Length - 4} more" : "");
    }

    public static bool IsAllowed(Spell spell, DuelFormat format, int level) => format == DuelFormat.PvE
        ? spell.AllowedInPvE
        : spell.AllowedInPvP && (spell.PvPLevel ?? 0) <= level;

    // ---- changing ----

    /// <summary>Why one more copy does not fit, or null. <paramref name="limits"/>: the limits of a run with a deck piece worn (null = today's). Item cards of gear
    /// are never in the deck, so they never count here.</summary>
    public static string? WhyNotAdd(Deck deck, Spell spell, bool treasure, DeckLimits? limits = null)
    {
        limits ??= DeckLimits.Standard;
        if (spell is { GoesInDecks: false, Fusion: { } f }) return $"It is made in a duel, out of {f.NameA} and {f.NameB}.";
        if (treasure) return Count(deck, true) >= limits.Treasure ? $"There is room for {limits.Treasure} treasure cards." : null;
        int most = CopyLimit(deck, spell, limits);
        if (FamilyCopies(deck, spell.Family, false) >= most)
            return most == 1 ? "Only one of these fits in a deck."
                : $"A deck holds {most} of one {(Same(spell.SchoolId, deck.School) ? "card of its own school" : "card of another school")}{(spell.Letter is null ? "" : ", all versions together")}.";
        return Count(deck, false) >= limits.Cards ? $"The deck is full with {limits.Cards} cards." : null;
    }

    /// <summary>The deck with one more copy, or the same deck when it does not fit.</summary>
    public static Deck Add(Deck deck, Spell spell, bool treasure, DeckLimits? limits = null) =>
        WhyNotAdd(deck, spell, treasure, limits) is null ? Change(deck, spell.Id, treasure, 1) : deck;

    /// <summary>The deck with one copy less, or the same deck when there is none.</summary>
    public static Deck Remove(Deck deck, string spellId, bool treasure) =>
        Copies(deck, spellId, treasure) > 0 ? Change(deck, spellId, treasure, -1) : deck;

    /// <summary>The deck with no cards at all, main and treasure (user 2026-12-09, P1 note 5: the Clear button). Its name, school, limits and starting pip school stay.</summary>
    public static Deck Clear(Deck deck)
    {
        ArgumentNullException.ThrowIfNull(deck);
        return deck with { Cards = Array.Empty<DeckCard>(), SideCards = Array.Empty<DeckCard>() };
    }

    // ---- a card that is made out of two others: the deck holds the two ----

    /// <summary>How many of it the deck's main cards are enough for. None when wizards of another school make it.</summary>
    public static int Fusions(Deck deck, Spell made) => made.Fusion is { } f && Same(f.School, deck.School)
        ? Math.Min(FamilyCopies(deck, f.A, false), FamilyCopies(deck, f.B, false)) : 0;

    /// <summary>Why one more of each of the two does not fit, or null.</summary>
    public static string? WhyNotAddFusion(ContentPack pack, Deck deck, Spell made, DeckLimits? limits = null)
    {
        limits ??= DeckLimits.Standard;
        if (made.Fusion is not { } f) return "It is not made out of two others.";
        if (!Same(f.School, deck.School)) return $"Only {TextBits.School(f.School)} wizards can make it.";
        if (Count(deck, false) + 2 > limits.Cards) return $"The deck is full with {limits.Cards} cards.";
        foreach (var spell in new[] { pack.Spell(f.A), pack.Spell(f.B) })
            if (WhyNotAdd(deck, spell, false, limits) is { } why) return $"{spell.Name}: {why}";
        return null;
    }

    /// <summary>The deck with one more of each of the two, or the same deck when they do not both fit.</summary>
    public static Deck AddFusion(ContentPack pack, Deck deck, Spell made, DeckLimits? limits = null) => WhyNotAddFusion(pack, deck, made, limits) is null
        ? Add(Add(deck, pack.Spell(made.Fusion!.A), false, limits), pack.Spell(made.Fusion.B), false, limits) : deck;

    /// <summary>The deck with one less of each of the two, or the same deck when it does not hold both.</summary>
    public static Deck RemoveFusion(Deck deck, Spell made) => Fusions(deck, made) > 0
        ? Remove(Remove(deck, Last(deck, made.Fusion!.A), false), Last(deck, made.Fusion.B), false) : deck;

    /// <summary>The version of a card that came into the main deck last.</summary>
    private static string Last(Deck deck, string family) => deck.Cards.Last(c => IsOf(c.SpellId, family)).SpellId;

    private static Deck Change(Deck deck, string spellId, bool treasure, int by)
    {
        var pile = Pile(deck, treasure).ToList();
        int at = pile.FindLastIndex(c => c.SpellId == spellId);
        if (at < 0) pile.Add(new DeckCard(spellId, by));
        else if (pile[at].Copies + by == 0) pile.RemoveAt(at);
        else pile[at] = pile[at] with { Copies = pile[at].Copies + by };
        return treasure ? deck with { SideCards = pile } : deck with { Cards = pile };
    }

    /// <summary>A name as it is kept: one line, no spaces at the ends, not too long. Null when nothing is left.</summary>
    public static string? CleanName(string? typed)
    {
        string name = string.Join(' ', new string((typed ?? "").Select(c => char.IsControl(c) || char.IsWhiteSpace(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        if (name.Length > MaxNameLength) name = name[..MaxNameLength].TrimEnd();
        if (name.Length > 0 && char.IsHighSurrogate(name[^1])) name = name[..^1];
        return name.Length == 0 ? null : name;
    }

    // ---- decks from a file or another computer ----

    /// <summary>The deck with everything taken out that is not allowed: spells that do not exist (any more) and copies over the limits.
    /// Null when it is not a deck at all.</summary>
    public static Deck? Tidy(ContentPack pack, Deck? deck, DeckLimits? limits = null)
    {
        if (deck is not { Id.Length: > 0, Cards: not null, SideCards: not null } || !DuelSetup.IsMainSchool(deck.School)
            || CleanName(deck.Name) is not { } name) return null;
        var spells = new Dictionary<string, Spell>();
        foreach (var s in pack.Spells) spells[s.Id] = s;
        var tidy = New(deck.Id, name, deck.School);
        foreach (bool treasure in new[] { false, true })
            foreach (var c in Pile(deck, treasure))
                if (c?.SpellId is { } id && spells.TryGetValue(id, out var spell))
                    for (int i = Math.Min(c.Copies, (limits ?? DeckLimits.Standard).Cards); i > 0; i--) tidy = Add(tidy, spell, treasure, limits);
        // Keep the chosen starting pip school (user, 0.8.4.1, item 15), only if it is one of the seven; a bogus value is dropped.
        return tidy with { FirstPipSchool = DuelSetup.IsMainSchool(deck.FirstPipSchool) ? deck.FirstPipSchool : null };
    }

    /// <summary>The same cards for a wizard of another school (a draft deck, user 2026-12-05). Copies over the limits of the new school are
    /// taken out: a card of the own school may be there six times, of another only four.</summary>
    public static Deck ChangeSchool(ContentPack pack, Deck deck, string school)
    {
        ArgumentNullException.ThrowIfNull(deck);
        if (!DuelSetup.IsMainSchool(school)) throw new ArgumentException($"'{school}' is no school of a wizard.", nameof(school));
        if (Same(deck.School, school)) return deck;
        string id = deck.Id.StartsWith("draft.", StringComparison.Ordinal) ? $"draft.{school}" : deck.Id;
        return Tidy(pack, deck with { Id = id, School = school }) ?? deck;
    }

    /// <summary>True when the deck keeps to every rule as it is.</summary>
    /// <param name="limits">What it may hold; null = as every deck people make.</param>
    public static bool IsFine(ContentPack pack, Deck? deck, DeckLimits? limits = null) =>
        (limits ?? DeckLimits.Standard) is var most && deck is { Cards: not null, SideCards: not null } && deck.Cards.Count <= most.Cards && deck.SideCards.Count <= most.Treasure
        && deck.Cards.Concat(deck.SideCards).All(c => c is { SpellId: not null, Copies: >= 1 } && c.Copies <= most.Cards)
        && Tidy(pack, deck, limits) is { } tidy
        && Count(tidy, false) == Count(deck, false) && Count(tidy, true) == Count(deck, true);

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
