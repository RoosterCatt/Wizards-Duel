using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>Draft tournaments (user, 2026-12-05, items 1, 1a, 1b and S1): whole packs of seven, the same packs for the same person on every
/// computer, the kind of a pack shows in what it holds, and every deck in the tournament comes out of its owner's packs.</summary>
public sealed class DraftTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static DraftRules Rules(params PackKind[] kinds) => new(6, 20, kinds.Length == 0 ? new[] { new PackKind(PackTheme.Fusion) } : kinds, 1234);

    [Fact]
    public void Everybody_gets_the_packs_the_rules_say_and_the_same_name_gets_the_same_packs()
    {
        var rules = Rules(new PackKind(PackTheme.Shadow), new PackKind(PackTheme.School, "ice", 50));
        var a = Draft.Open(Pack, rules, "RoosterCat", 50);
        Assert.Equal(6, a.Count);
        Assert.All(a, p => Assert.Equal(Draft.CardsInPack, p.Count));
        Assert.Equal(a.SelectMany(p => p).Select(s => s.Id), Draft.Open(Pack, rules, "roostercat", 50).SelectMany(p => p).Select(s => s.Id));
        Assert.NotEqual(a.SelectMany(p => p).Select(s => s.Id), Draft.Open(Pack, rules, "Ben", 50).SelectMany(p => p).Select(s => s.Id));    // control
        Assert.Equal(42, Draft.Pool(a).Values.Sum());
    }

    [Fact]
    public void A_pack_holds_mostly_its_kind()
    {
        // Over many packs: about 65 in 100 of an ice pack is ice; about 60 in 100 of a shadow pack needs shadow pips, and more with the cards
        // that go with them. Control: a fusion pack has far fewer shadow cards.
        // Level 180: shadow cards are from level 100 on, and a pack holds no card above the level of the duels.
        int Count(PackKind kind, Func<Spell, bool> what) =>
            Enumerable.Range(0, 300).SelectMany(i => Draft.OpenOne(Pack, kind, 180, new Random(i))).Count(what);
        int all = 300 * Draft.CardsInPack;
        double ice = Count(new PackKind(PackTheme.School, "ice", 50), s => s.SchoolId == "ice") / (double)all;
        double shadow = Count(new PackKind(PackTheme.Shadow), s => s.ShadowPips > 0) / (double)all;
        double shadowInFusion = Count(new PackKind(PackTheme.Fusion), s => s.ShadowPips > 0) / (double)all;
        Assert.InRange(ice, 0.60, 0.70);
        Assert.InRange(shadow, 0.55, 0.75);
        Assert.True(shadowInFusion < shadow / 3, $"{shadowInFusion} {shadow}");
    }

    [Fact]
    public void A_school_pack_holds_no_card_above_its_level()
    {
        var cards = Enumerable.Range(0, 200).SelectMany(i => Draft.OpenOne(Pack, new PackKind(PackTheme.School, "fire", 20), 180, new Random(i))).ToArray();
        Assert.All(cards, s => Assert.True((s.PvPLevel ?? 0) <= 20, s.Id));
        Assert.Contains(Pack.Spells, s => s.SchoolId == "fire" && s.PvPLevel > 20);       // control: there are such cards
    }

    [Fact]
    public void A_built_deck_keeps_to_the_pool_and_the_deck_rules()
    {
        var pool = Draft.Pool(Draft.Open(Pack, Rules(), "RoosterCat", 50));
        string school = Draft.BestSchool(Pack, pool);
        var deck = Draft.Build(Pack, pool, school, DuelFormat.PvPAlternating, 50, "Mine");
        Assert.Equal(school, deck.School);
        Assert.True(Draft.Fits(deck, pool));
        Assert.True(DeckRules.CanBePlayed(Pack, deck, DuelFormat.PvPAlternating, 50));
        Assert.True(DeckRules.IsFine(Pack, deck));
        // Control: a ready-made deck does not come out of these packs.
        Assert.False(Draft.Fits(DeckRules.Ready(Pack, "fire")[0], pool));
    }

    [Fact]
    public void In_a_draft_tournament_every_deck_comes_out_of_its_owners_packs()
    {
        var draft = Rules(new PackKind(PackTheme.Minion), new PackKind(PackTheme.School, "storm", 50));
        var rules = new TournamentRules(Lives: 3) { Draft = draft };
        Assert.True(rules.IsSane);
        Assert.False((rules with { RandomWizards = true }).IsSane);
        var mine = Draft.Pool(Draft.Open(Pack, draft, "RoosterCat", 50));
        var built = Draft.Build(Pack, mine, "storm", DuelFormat.PvPAlternating, 50, "Storm draft");
        var cheat = DeckRules.Ready(Pack, "fire")[0];
        var t = new Tournament(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Medium,
            new (int, string, IReadOnlyList<WizardChoice>)[] { (0, "RoosterCat", new[] { new WizardChoice("storm", built) }), (1, "Ben", new[] { new WizardChoice("fire", cheat) }) },
            size: 4, seed: 9);
        var duels = t.NextRound();
        var seats = duels.SelectMany(d => d.Plan.SideA.Concat(d.Plan.SideB)).ToArray();
        Assert.Equal(4, seats.Length);
        Assert.Equal(built, seats.Single(s => s.Person == "RoosterCat").Deck);
        var ben = seats.Single(s => s.Person == "Ben").Deck!;
        Assert.NotEqual(cheat.Id, ben.Id);                      // not out of his packs: one is built for him
        Assert.True(Draft.Fits(ben, Draft.Pool(Draft.Open(Pack, draft, "Ben", 50))));
        foreach (var computer in seats.Where(s => s.Person is null))
            Assert.True(Draft.Fits(computer.Deck!, Draft.Pool(Draft.Open(Pack, draft, computer.Called!, 50))), computer.Called);
        Assert.All(t.State.Entrants, e => Assert.Equal(3, e.Schools.Count));
    }

    [Fact]
    public void A_deck_that_is_built_for_somebody_keeps_the_school_they_picked()
    {
        // The user built a death and balance deck and still entered as fire (2026-12-05). A deck that is not ready yet, or not out of their
        // packs, is built again for them, but in the school they picked, never in the one with most cards.
        var draft = Rules(new PackKind(PackTheme.School, "fire", 50));
        var rules = new TournamentRules(Lives: 1) { Draft = draft };
        var mine = Draft.Pool(Draft.Open(Pack, draft, "RoosterCat", 50));
        Assert.Equal("fire", Draft.BestSchool(Pack, mine));                    // the fallback of old would make them fire
        var begun = DeckRules.New("draft.death", "My draft", "death");
        begun = DeckRules.Add(begun, Pack.Spell(mine.Keys.First()), false);
        Assert.False(DeckRules.CanBePlayed(Pack, begun, DuelFormat.PvPAlternating, 50));
        var cheat = DeckRules.Ready(Pack, "balance")[0];
        Assert.False(Draft.Fits(cheat, Draft.Pool(Draft.Open(Pack, draft, "Ben", 50))));

        var t = new Tournament(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Medium,
            new (int, string, IReadOnlyList<WizardChoice>)[] { (0, "RoosterCat", new[] { new WizardChoice("death", begun) }), (1, "Ben", new[] { new WizardChoice("balance", cheat) }) },
            size: 2, seed: 9);
        var seats = t.NextRound().SelectMany(d => d.Plan.SideA.Concat(d.Plan.SideB)).ToArray();
        var me = seats.Single(s => s.Person == "RoosterCat");
        Assert.Equal("death", me.School);
        Assert.Equal("death", me.Deck!.School);
        Assert.True(Draft.Fits(me.Deck, mine));
        Assert.Equal("balance", seats.Single(s => s.Person == "Ben").School);
        Assert.Equal(new[] { "death" }, t.State.Entrants.Single(e => e.Id == 0).Schools);
        // Control: with no deck at all they get the school with most cards.
        var none = new Tournament(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Medium,
            new (int, string, IReadOnlyList<WizardChoice>)[] { (0, "RoosterCat", Array.Empty<WizardChoice>()) }, size: 2, seed: 9);
        Assert.Equal(new[] { "fire" }, none.State.Entrants.Single(e => e.Id == 0).Schools);
    }

    [Fact]
    public void A_draft_deck_changes_school_and_keeps_its_cards()
    {
        var fire = Pack.Spells.First(s => s.SchoolId == "fire" && s.GoesInDecks && s.MaxCopies is null && s.VersionOf is null);
        var death = Pack.Spells.First(s => s.SchoolId == "death" && s.GoesInDecks && s.MaxCopies is null && s.VersionOf is null);
        var deck = DeckRules.New("draft.fire", "My draft", "fire");
        for (int i = 0; i < 6; i++) deck = DeckRules.Add(deck, fire, false);
        for (int i = 0; i < 3; i++) deck = DeckRules.Add(deck, death, false);
        Assert.Equal(6, DeckRules.Copies(deck, fire.Id, false));

        var changed = DeckRules.ChangeSchool(Pack, deck, "death");
        Assert.Equal("death", changed.School);
        Assert.Equal("draft.death", changed.Id);
        Assert.Equal(DeckRules.MaxCopies, DeckRules.Copies(changed, fire.Id, false));   // six of fire was only for a fire wizard
        Assert.Equal(3, DeckRules.Copies(changed, death.Id, false));
        Assert.Equal("My draft", changed.Name);
        // Control: the same school changes nothing.
        Assert.Same(deck, DeckRules.ChangeSchool(Pack, deck, "fire"));
    }

    [Fact]
    public void An_all_cards_pack_holds_anything_and_a_basic_pack_only_basic_cards_up_to_level_50()
    {
        var dice = new Random(5);
        var all = Enumerable.Range(0, 60).SelectMany(_ => Draft.OpenOne(Pack, new PackKind(PackTheme.AllCards), 180, dice)).ToArray();
        Assert.True(all.Select(s => s.SchoolId).Distinct().Count() >= 7);
        Assert.Contains(all, s => !Draft.IsBasic(s));                               // control: not only basic cards
        Assert.Contains(all, s => (s.PvPLevel ?? 0) > 50);

        var basic = Enumerable.Range(0, 60).SelectMany(_ => Draft.OpenOne(Pack, new PackKind(PackTheme.Basic), 180, dice)).ToArray();
        Assert.All(basic, s => Assert.True(Draft.IsBasic(s) && (s.PvPLevel ?? 0) <= Draft.BasicLevel, s.Id));
        Assert.True(basic.Select(s => s.SchoolId).Distinct().Count() >= 7);
        // A duel of level 20 caps a basic pack lower still, and both are saved at the end of the kinds.
        Assert.All(Draft.OpenOne(Pack, new PackKind(PackTheme.Basic), 20, dice), s => Assert.True((s.PvPLevel ?? 0) <= 20, s.Id));
        Assert.Equal((5, 6), ((int)PackTheme.AllCards, (int)PackTheme.Basic));
        Assert.True(new DraftRules(6, 20, new[] { new PackKind(PackTheme.AllCards), new PackKind(PackTheme.Basic) }, 1).IsSane);
    }

    [Fact]
    public void People_may_pick_their_own_packs_out_of_the_kinds_the_host_allows()
    {
        var fire = new PackKind(PackTheme.School, "fire", 50);
        var minion = new PackKind(PackTheme.Minion);
        var draft = new DraftRules(3, 20, new[] { minion, fire }, 77) { PlayersPick = true };
        Assert.True(draft.IsSane);
        var mine = new[] { fire, fire, fire };
        Assert.Equal(mine, draft.KindsFor(mine));
        Assert.Equal(new[] { minion, fire, minion }, draft.KindsFor(null));                        // nothing picked: in turn
        Assert.Equal(new[] { minion, fire, minion }, draft.KindsFor(new[] { fire, fire }));        // not a whole set
        Assert.Equal(new[] { minion, fire, minion }, draft.KindsFor(new[] { fire, fire, new PackKind(PackTheme.Shadow) }));   // not allowed
        Assert.Equal(new[] { minion, fire, minion }, (draft with { PlayersPick = false }).KindsFor(mine));                      // control

        // The tournament opens the packs the person picked, on every computer the same.
        var pool = Draft.Pool(Draft.Open(Pack, draft, "RoosterCat", 50, mine));
        Assert.True(pool.Sum(p => p.Value) == 21);
        int Fire(IReadOnlyDictionary<string, int> cards) => cards.Where(p => Pack.Spell(p.Key).SchoolId == "fire").Sum(p => p.Value);
        int inTurn = Fire(Draft.Pool(Draft.Open(Pack, draft, "RoosterCat", 50, null)));                 // control: one fire pack of three
        Assert.True(Fire(pool) > inTurn, $"{Fire(pool)} {inTurn}");                                     // three fire packs: more fire (9 against 4 here)
        var built = Draft.Build(Pack, pool, "fire", DuelFormat.PvPAlternating, 50, "Fire draft");
        var rules = new TournamentRules(Lives: 1) { Draft = draft };
        var t = new Tournament(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Medium,
            new (int, string, IReadOnlyList<WizardChoice>)[] { (0, "RoosterCat", new[] { new WizardChoice("fire", built) { Packs = mine } }) }, size: 2, seed: 9);
        var seats = t.NextRound().SelectMany(d => d.Plan.SideA.Concat(d.Plan.SideB)).ToArray();
        Assert.Equal(built, seats.Single(s => s.Person == "RoosterCat").Deck);
        // Control: without the picks the same deck does not come out of the packs in turn, so one is built.
        var t2 = new Tournament(Pack, rules, DuelFormat.PvPAlternating, 50, Difficulty.Medium,
            new (int, string, IReadOnlyList<WizardChoice>)[] { (0, "RoosterCat", new[] { new WizardChoice("fire", built) }) }, size: 2, seed: 9);
        Assert.NotEqual(built, t2.NextRound().SelectMany(d => d.Plan.SideA.Concat(d.Plan.SideB)).Single(s => s.Person == "RoosterCat").Deck);
    }

    [Fact]
    public void The_host_sets_any_number_of_packs_from_2_to_12_and_a_preview_shows_five_cards_of_the_kind()
    {
        foreach (int n in new[] { 2, 3, 7, 12 }) Assert.True(Rules() with { Packs = n } is { IsSane: true });
        foreach (int n in new[] { 1, 13 }) Assert.False((Rules() with { Packs = n }).IsSane);
        var kind = new PackKind(PackTheme.School, "ice", 50);
        var five = Draft.Preview(Pack, kind, 50);
        Assert.Equal(5, five.Count);
        Assert.All(five, s => Assert.Equal("ice", s.SchoolId));
        Assert.Equal(five, Draft.Preview(Pack, kind, 50));                                           // the same every time
        Assert.All(Draft.Preview(Pack, new PackKind(PackTheme.Minion), 50), s => Assert.True(s.Summons.Any(), s.Id));
        Assert.All(Draft.Preview(Pack, new PackKind(PackTheme.Basic), 180), s => Assert.True(Draft.IsBasic(s) && (s.PvPLevel ?? 0) <= 50, s.Id));
    }

    /// <summary>A dice that rolls what it is told for each card, and always the first card of the part.</summary>
    private sealed class Told(params double[] rolls) : Random
    {
        private int _next;
        public override double NextDouble() => rolls[_next++ % rolls.Length];
        public override int Next(int maxValue) => 0;
    }


    /// <summary>The user, 0.8.3: a school pack is 65% its school, 25% the other six schools, 10% cards of none of the seven.</summary>
    [Fact]
    public void A_school_pack_is_65_its_school_25_the_other_six_and_10_the_rest_to_the_hundredth()
    {
        var kind = new PackKind(PackTheme.School, "ice", 180);
        var cards = Draft.OpenOne(Pack, kind, 180, new Told(0.0, 0.6499, 0.65, 0.8999, 0.90, 0.9999, 0.30));
        Assert.Equal(new[] { "ice", "ice", "other", "other", "none", "none", "ice" },
            cards.Select(c => c.SchoolId == "ice" ? "ice" : Spell.SevenSchools.Contains(c.SchoolId) ? "other" : "none"));
        var parts = Draft.Parts(Pack, kind, Pack.Spells.Where(s => s.GoesInDecks && s.VersionOf is null).ToArray());
        Assert.Equal(new[] { 0.65, 0.25, 0.10 }, parts.Select(p => Math.Round(p.Share, 6)));
        Assert.Contains(parts[2].From, s => s.SchoolId == "shadow");
        Assert.Contains(parts[2].From, s => s.SchoolId == "star");
        Assert.DoesNotContain(parts[1].From, s => s.SchoolId == "ice");           // control: its own school is not among the others

        // Over many packs it comes out so.
        var many = Enumerable.Range(0, 400).SelectMany(i => Draft.OpenOne(Pack, kind, 180, new Random(i))).ToArray();
        double Share(Func<Spell, bool> what) => many.Count(what) / (double)many.Length;
        Assert.InRange(Share(s => s.SchoolId == "ice"), 0.61, 0.69);
        Assert.InRange(Share(s => s.SchoolId != "ice" && Spell.SevenSchools.Contains(s.SchoolId)), 0.21, 0.29);
        Assert.InRange(Share(s => !Spell.SevenSchools.Contains(s.SchoolId)), 0.07, 0.13);
    }

    /// <summary>The user, 0.8.3: a support pack is 65% blades, traps, weaknesses and shields, 20% enchants, 15% other cards.</summary>
    [Fact]
    public void A_support_pack_is_65_charms_and_wards_20_enchants_and_15_the_rest()
    {
        var kind = new PackKind(PackTheme.Support);
        Assert.Equal((7, "Support pack"), ((int)kind.Theme, kind.Name));                // saved: the end of the kinds
        var cards = Draft.OpenOne(Pack, kind, 180, new Told(0.0, 0.6499, 0.65, 0.8499, 0.85, 0.9999, 0.5));
        Assert.Equal(new[] { "support", "support", "enchant", "enchant", "other", "other", "support" },
            cards.Select(c => Draft.IsSupport(c) ? "support" : c.IsEnchant ? "enchant" : "other"));

        // What counts: a blade, trap, weakness or shield with no attack. Controls: an attack with a weakness, an enchant.
        Assert.True(Draft.IsSupport(Pack.Spell("fire.flare-edge")));
        Assert.True(Draft.IsSupport(Pack.Spell("fire.kindled-snare")));
        Assert.True(Draft.IsSupport(Pack.Spell("fire.hearthguard")));
        Assert.False(Draft.IsSupport(Pack.Spell("fire.overheated-genie")));
        Assert.False(Draft.IsSupport(Pack.Spell("sun.pinch-of-salt")));

        var many = Enumerable.Range(0, 400).SelectMany(i => Draft.OpenOne(Pack, kind, 180, new Random(i))).ToArray();
        double Share(Func<Spell, bool> what) => many.Count(what) / (double)many.Length;
        Assert.InRange(Share(Draft.IsSupport), 0.61, 0.69);
        Assert.InRange(Share(s => s.IsEnchant), 0.16, 0.24);
        Assert.All(Draft.Preview(Pack, kind, 180), s => Assert.True(Draft.IsSupport(s), s.Id));
        Assert.True(new DraftRules(6, 20, new[] { kind }, 1).IsSane);
        Assert.Equal(Draft.MaxKinds, Enum.GetValues<PackTheme>().Length - 1 + 7);          // every theme and the seven school packs
    }

    /// <summary>Found while adding the support pack: the enchant pack looked for cards with an enchant already on them, of which the card file
    /// has none, so it held anything. Now it holds the enchant cards.</summary>
    [Fact]
    public void An_enchant_pack_holds_mostly_enchants()
    {
        var many = Enumerable.Range(0, 300).SelectMany(i => Draft.OpenOne(Pack, new PackKind(PackTheme.Enchant), 180, new Random(i))).ToArray();
        Assert.InRange(many.Count(s => s.IsEnchant) / (double)many.Length, 0.55, 0.70);
        var allCards = Enumerable.Range(0, 300).SelectMany(i => Draft.OpenOne(Pack, new PackKind(PackTheme.AllCards), 180, new Random(i))).ToArray();
        Assert.True(allCards.Count(s => s.IsEnchant) / (double)allCards.Length < 0.1);    // control: anywhere else they are few
    }
}
