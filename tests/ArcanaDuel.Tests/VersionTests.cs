using ArcanaDuel.Content;
using ArcanaDuel.Core;
using Kind = ArcanaDuel.Core.CombatantEffectKind;

namespace ArcanaDuel.Tests;

/// <summary>The versions of cards that came with 0.8.0 and the rules they brought. The sources are in docs/w101-reference/mechanics.md,
/// section 21. Every number is worked out by hand. That the cards do what their pictures say: <see cref="VersionCardTests"/>.</summary>
public class VersionTests
{
    private static Spell At(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SingleEnemy, effects);
    private static Spell Own(string id, params SpellEffect[] effects) => new(id, id, "fire", 0, 1.0, TargetMode.SelfOrAlly, effects);

    private static Combatant Me(string school = "fire") => new("me", school, 1000);
    private static Combatant Foe(string school = "life", Dictionary<string, double>? resist = null) => new("foe", school, 1000, resist: resist);

    private static CastResult Cast(DuelState duel, Combatant caster, Spell spell, params Combatant[] targets)
    {
        var rng = new ScriptedRandom(0.0);
        var result = new TurnResolver(rng).CastAt(duel, caster, spell, targets);
        Assert.Equal(0, rng.Remaining);
        return result;
    }

    /// <summary>Something that is on a wizard already, put there by itself.</summary>
    private static void Put(DuelState duel, Combatant on, params SpellEffect[] effects)
    {
        foreach (var e in effects) Cast(duel, on, Own("put", e), on);
    }

    private static double[] Percents(Combatant who, Kind kind) => who.Effects.Where(e => e.Kind == kind).Select(e => e.Percent).Order().ToArray();
    private static (int Amount, int Left)[] OverTime(Combatant who, Kind kind = Kind.DamageOverTime) => who.Effects.Where(e => e.Kind == kind).Select(e => (e.Amount, e.Remaining)).ToArray();

    [Theory]
    [InlineData(1, new[] { -0.5, -0.3 }, new[] { -0.4 })]       // the newest of each side
    [InlineData(5, new[] { -0.3 }, new[] { -0.5, -0.4 })]       // all there are, up to five each way
    public void A_swap_changes_the_newest_ones(int count, double[] mine, double[] theirs)
    {
        var (me, foe) = (Me(), Foe());
        var duel = new DuelState([me], [foe]);
        Put(duel, me, new ShieldEffect(0.5), new ShieldEffect(0.4), new TrapEffect(0.2));
        Put(duel, foe, new ShieldEffect(0.3));
        Cast(duel, me, At("swap", new SwapEffect(Thing.HelpfulWard, count)), foe);
        Assert.Equal(mine, Percents(me, Kind.Shield));
        Assert.Equal(theirs, Percents(foe, Kind.Shield));
        Assert.Equal([0.2], Percents(me, Kind.Trap));                // another kind of ward stays
    }

    [Fact]
    public void A_swap_with_one_empty_side_still_hands_over()
    {
        var (me, foe) = (Me(), Foe());
        var duel = new DuelState([me], [foe]);
        Put(duel, me, new TrapEffect(0.3));
        Cast(duel, me, At("swap", new SwapEffect(Thing.HarmfulWard)), foe);
        Assert.Equal((0, 1), (Percents(me, Kind.Trap).Length, Percents(foe, Kind.Trap).Length));
    }

    [Theory]
    [InlineData(1, 1.45, 674, 1)]       // the newest: 120 left, 174 at once
    [InlineData(2, 1.0, 920, 0)]        // both: 120 + 300
    public void Activating_gives_the_rest_of_a_heal_over_time_at_once(int count, double percent, int health, int left)
    {
        var (me, foe) = (Me(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, At("ow", new DamageEffect(500)), me);
        Put(duel, me, HotEffect.Over(300, 3), HotEffect.Over(120, 3));
        Cast(duel, me, At("now", new DamageEffect(10)) with { CasterEffects = [new ActivateEffect(count, percent)] }, foe);
        Assert.Equal((health, left), (me.Health, OverTime(me, Kind.HealOverTime).Length));
    }

    [Theory]
    [InlineData(1, 4)]
    [InlineData(0, 3)]
    public void A_stolen_heal_over_time_can_last_longer(int longer, int rounds)
    {
        var (me, foe) = (Me(), Foe());
        var duel = new DuelState([me], [foe]);
        Put(duel, foe, HotEffect.Over(90, 3));
        Cast(duel, me, At("steal", new StealEffect(Hanging.OverTime, 2) { Longer = longer }), foe);
        Assert.Equal([(30, rounds)], OverTime(me, Kind.HealOverTime));
        Assert.Empty(OverTime(foe, Kind.HealOverTime));
    }

    // ---- what several gambits bring ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(1, 3, new[] { 20 })]
    [InlineData(2, 3, new[] { 40 })]              // 160 over 4 rounds as one
    [InlineData(3, 3, new[] { 30, 30 })]          // 240 as two equal ones
    [InlineData(5, 3, new[] { 40, 40 })]          // paid four times at most: 320
    [InlineData(4, 99, new[] { 80 })]             // always as one
    [InlineData(3, 0, new[] { 20, 20, 20 })]      // each by itself
    public void Damage_over_time_for_several_gambits_lands_as_one_or_two(int traps, int splitsAt, int[] ticks)
    {
        var (me, foe) = (Me(), Foe());
        var duel = new DuelState([me], [foe]);
        Put(duel, foe, Enumerable.Repeat<SpellEffect>(new TrapEffect(0.1, ["ice"]), traps).ToArray());
        Cast(duel, me, At("burn", new TradeEffect([new Need(Thing.HarmfulWard)], 4, [DotEffect.Over(80, 4)]) { SplitsAt = splitsAt }), foe);
        Assert.Equal(ticks, OverTime(foe).Select(d => d.Amount));
        Assert.All(OverTime(foe), d => Assert.Equal(4, d.Left));
        Assert.Equal(Math.Max(0, traps - 4), Percents(foe, Kind.Trap).Length);
    }

    [Theory]
    [InlineData(99, 4)]
    [InlineData(0, 2)]       // without it the second aura would only take the place of the first
    public void The_rounds_of_an_aura_add_up(int splitsAt, int rounds)
    {
        var (me, foe) = (Me(), Foe());
        var duel = new DuelState([me], [foe]);
        Put(duel, me, DotEffect.Over(30, 3), DotEffect.Over(30, 3));
        Cast(duel, me, At("curse", new TradeEffect([new Need(Thing.DamageOverTime, 1, OnCaster: true)], 3, [new AuraEffect(0, 0.3, 2)]) { SplitsAt = splitsAt }), foe);
        Assert.Equal(rounds, foe.Effects.Single(e => e.Kind == Kind.Aura).Remaining);
        Assert.Empty(OverTime(me));
    }

    // ---- minions ----------------------------------------------------------------------------------------------------------------

    private static readonly Spell Bonk = new("bonk", "bonk", "myth", 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(1)]);

    private static MinionKind Pal(int rank) => new("pal" + rank, "Pal " + rank, "myth", rank, [[.. Enumerable.Repeat(new MinionStep([]), 8), new MinionStep([Bonk])]]);
    private static Spell Call(params MinionKind[] kinds) => new("call", "call", "fire", 0, 1.0, TargetMode.Self, [new SummonEffect(kinds)]);

    private static List<DuelEvent> Go(Combatant me, Combatant foe, DuelAction[] mine, params DuelAction[] theirs) =>
        W3Kit.Go(new DuelState([me], [foe]), new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Old(mine), [foe] = new W3Kit.Old(theirs) },
            Math.Max(mine.Length, theirs.Length), DuelFormat.PvE, 0, new double[mine.Concat(theirs).Count(a => !a.IsPass)]);

    private static string[] Came(IEnumerable<DuelEvent> events) => events.OfType<DuelEvent.MinionCame>().Select(m => m.Minion.AsMinion!.Kind.Id).ToArray();

    [Theory]
    [InlineData(1, "pal2")]
    [InlineData(2, "pal4")]
    [InlineData(3, "pal6")]
    [InlineData(4, "pal6")]
    public void The_minion_goes_by_the_number_of_gambits(int weaknesses, string comes)
    {
        var (me, foe) = (Me(), Foe());
        Put(new DuelState([me], [foe]), foe, Enumerable.Repeat<SpellEffect>(new WeaknessEffect(0.1), weaknesses).ToArray());
        var card = At("ox", new DamageEffect(10), new TradeEffect([new Need(Thing.HarmfulCharm)], 3, [new SummonEffect([Pal(2), Pal(4), Pal(6)])]) { ToCaster = true, SplitsAt = TradeEffect.NeverSplits });
        Assert.Equal([comes], Came(Go(me, foe, [DuelAction.Cast(card, foe)])));
    }

    [Fact]
    public void With_a_minion_there_already_the_better_one_comes()
    {
        var (me, foe) = (Me(), Foe());
        var card = new Spell("call", "call", "fire", 0, 1.0, TargetMode.Self, [new SummonEffect([Pal(5), Pal(7)]) { Upgrades = true }]);
        Assert.Equal(["pal5", "pal7", "pal7"], Came(Go(me, foe, [DuelAction.Cast(card), DuelAction.Cast(card), DuelAction.Cast(card)])));
    }

    private static Spell Sap(Need need, int times, SpellEffect gives, bool toCaster = false) => At("sap", new TradeEffect([need], times, [gives]) { ToCaster = toCaster });

    [Fact]
    public void A_sap_takes_a_share_of_the_own_minions_health()
    {
        var (me, foe) = (Me(), Foe());
        Go(me, foe, [DuelAction.Cast(Call(Pal(3))), DuelAction.Cast(Sap(new Need(Thing.MinionRank, 1, OnCaster: true), 2, new TrapEffect(0.4)), foe)]);
        Assert.Equal((1, 2), (me.Minion!.AsMinion!.RanksLeft, Percents(foe, Kind.Trap).Length));
        // Without a minion it pays nothing.
        var (alone, other) = (Me(), Foe());
        Go(alone, other, [DuelAction.Cast(Sap(new Need(Thing.MinionRank, 1, OnCaster: true), 2, new TrapEffect(0.4)), other)]);
        Assert.Empty(Percents(other, Kind.Trap));
    }

    [Fact]
    public void A_sap_takes_a_share_of_the_enemys_minion()
    {
        var (me, foe) = (Me(), Foe());
        Go(me, foe, [DuelAction.Pass, DuelAction.Cast(Sap(new Need(Thing.MinionRank), 2, new BladeEffect(0.3), toCaster: true), foe)], DuelAction.Cast(Call(Pal(3))));
        Assert.Equal((1, 2), (foe.Minion!.AsMinion!.RanksLeft, Percents(me, Kind.Blade).Length));
    }

    [Fact]
    public void A_sap_on_either_side_starts_with_the_own_one()
    {
        var (me, foe) = (Me(), Foe());
        var card = Sap(new Need(Thing.MinionRank) { OnEither = true }, 4, new DamageEffect(50));
        var events = Go(me, foe, [DuelAction.Cast(Call(Pal(2))), DuelAction.Cast(card, foe)], DuelAction.Cast(Call(Pal(3))));
        Assert.Equal(1000 - 4 * 50, foe.Health);
        Assert.Null(me.Minion);                                          // both of its shares
        Assert.Equal(1, foe.Minion!.AsMinion!.RanksLeft);                // and two of the other one's
        Assert.Single(events.OfType<DuelEvent.MinionLeft>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_echo_of_a_minion_takes_nothing_from_it(bool there)
    {
        var (me, foe) = (Me(), Foe());
        var echo = At("swarm", new TradeEffect([new Need(Thing.MinionRank) { Taking = Taking.Nothing }], 1, [new SummonEffect([Pal(2)])]) { ToCaster = true });
        Go(me, foe, [DuelAction.Pass, DuelAction.Cast(echo, foe)], there ? DuelAction.Cast(Call(Pal(3))) : DuelAction.Pass);
        Assert.Equal(there ? "pal2" : null, me.Minion?.AsMinion!.Kind.Id);
        if (there) Assert.Equal(3, foe.Minion!.AsMinion!.RanksLeft);
    }

    // ---- auras ------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(true, 100)]       // 45% pierce against 40% resist
    [InlineData(false, 60)]
    public void An_aura_can_make_hits_on_its_holder_pierce_more(bool aura, int damage)
    {
        var (me, foe) = (Me(), Foe(resist: new() { ["fire"] = 0.4 }));
        var duel = new DuelState([me], [foe]);
        if (aura) Cast(duel, me, At("soft", new AuraEffect([new Modifier(Stat.Pierce, 0.45, Incoming: true)], 4)), foe);
        Assert.Equal(damage, Cast(duel, me, At("hit", new DamageEffect(100)), foe).TotalDamage);
        Assert.Equal(aura, foe.Effects.Any(e => e.Kind == Kind.Aura && !e.IsHelpful));
    }

    [Theory]
    [InlineData("death", 155, 78)]       // half of 155, rounded away from zero
    [InlineData("fire", 100, 50)]
    public void An_aura_can_make_drains_on_its_holder_stronger(string school, int damage, int healed)
    {
        var (me, foe) = (Me(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, foe, At("ow", new DamageEffect(500)), me);
        Cast(duel, me, At("ghoul", new AuraEffect([new Modifier(Stat.Drain, 0.55, "death", Incoming: true)], 3)), foe);
        Cast(duel, me, new Spell("drain", "drain", school, 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100) { DrainPercent = 0.5 }]), foe);
        Assert.Equal((1000 - damage, 500 + healed), (foe.Health, me.Health));
        Cast(duel, me, new Spell("hit", "hit", school, 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100)]), foe);       // an ordinary hit is no drain
        Assert.Equal(900 - damage, foe.Health);
    }

    [Theory]
    [InlineData("life", 70)]
    [InlineData("fire", 100)]
    public void An_aura_for_the_school_of_the_target_goes_by_who_gets_it(string school, int damage)
    {
        var (me, foe) = (Me(), Foe());
        var duel = new DuelState([me], [foe]);
        Cast(duel, me, At("bunyip", new AuraEffect([new Modifier(Stat.Damage, -0.3, Spell.TargetSchool)], 3)), foe);
        Assert.Equal(damage, Cast(duel, foe, new Spell("hit", "hit", school, 0, 1.0, TargetMode.SingleEnemy, [new DamageEffect(100)]), me).TotalDamage);
    }

    [Theory]
    [InlineData("caster", 75)]       // ice: 100 x the ice blade 1.5, and half of it resisted
    [InlineData(null, 100)]          // fire, like the card
    public void Damage_over_time_of_the_casters_school(string? school, int damage)
    {
        var (me, foe) = (Me("ice"), Foe(resist: new() { ["ice"] = 0.5 }));
        var duel = new DuelState([me], [foe]);
        Put(duel, me, new BladeEffect(0.5, ["ice"]));
        W3Kit.Go(duel, new Dictionary<Combatant, IDuelController> { [me] = new W3Kit.Old(DuelAction.Cast(At("burn", DotEffect.Over(100, 1) with { School = school }), foe)), [foe] = new W3Kit.Old() },
            1, DuelFormat.PvE, 0, [0.0]);
        Assert.Equal(1000 - damage, foe.Health);
    }

    // ---- cards ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Picked_friends_may_be_defeated_and_the_caster_can_be_one_of_them()
    {
        var (me, pal, third, foe) = (Me(), new Combatant("pal", "ice", 1000), new Combatant("third", "ice", 1000), Foe());
        var duel = new DuelState([me, pal, third], [foe]);
        Cast(duel, foe, At("ow", new DamageEffect(500)), me);
        Cast(duel, foe, At("ow", new DamageEffect(1000)), pal);
        Cast(duel, foe, At("ow", new DamageEffect(500)), third);
        var heal = new Spell("heal", "heal", "life", 0, 1.0, TargetMode.SelectedAllies, [new HealEffect(100)])
            { Shares = [new([new HealEffect(60)]), new([new HealEffect(40)]), new([new HealEffect(30)])] };
        var how = new[] { me, pal, third, foe }.ToDictionary(c => c, _ => (IDuelController)new W3Kit.Old());
        how[me] = new W3Kit.Old(DuelAction.CastOn(heal, [pal, me]));
        W3Kit.Go(duel, how, 1, DuelFormat.PvE, 0, [0.0]);
        Assert.Equal((560, 60, 500), (me.Health, pal.Health, third.Health));
    }

    [Theory]
    [InlineData(true, "")]
    [InlineData(false, "once")]
    public void A_card_that_is_used_up_does_not_come_back(bool usedUp, string hand)
    {
        var once = W3Kit.Skill("once") with { UsedUp = usedUp };
        var cards = W3Kit.Piles([once, W3Kit.Again]);
        var me = W3Kit.Wizard(cards);
        W3Kit.Solo(me, new W3Kit.Play(W3Kit.Cast("once"), W3Kit.Cast("again"), (_, c) => { Assert.Equal(hand, W3Kit.Ids(c.Hand)); return DuelAction.Pass; }), 3, 0.0, 0.0);
        Assert.Equal(usedUp, cards.OutOfDuel.Any(c => c.Spell.Id == "once"));
    }

    [Theory]
    [InlineData(null, "cryo")]
    [InlineData("cryo", "cryo")]
    [InlineData("cryo.b", "cryo.b")]
    [InlineData("cryo.c", null)]       // there is none
    public void Fusing_asks_which_version_and_any_version_of_the_two_will_do(string? wanted, string? made)
    {
        Spell One(string id, string? of = null) => At(id, new DamageEffect(100)) with { VersionOf = of, Version = of is null ? null : "B" };
        var formula = new Fusion("cat", "wyvern", "fire");
        Spell[] known = [One("cryo") with { Fusion = formula }, One("cryo.b", "cryo") with { Fusion = formula }];
        var me = W3Kit.Wizard(new CardPiles([One("cat.b", "cat"), One("wyvern")], [], 50, known));
        W3Kit.Solo(me, new W3Kit.Play((_, c) =>
        {
            Assert.Equal(["cryo", "cryo.b"], c.FusionsOf(c.Hand[0], c.Hand[1]).Select(s => s.Id));
            Assert.Equal(made is null ? CardRequestResult.DoesNotFit : CardRequestResult.Done, c.Fuse(c.Hand[0], c.Hand[1], out var card, wanted));
            Assert.Equal(made, card?.Spell.Id);
            return DuelAction.Pass;
        }));
    }

    // ---- the card file ----------------------------------------------------------------------------------------------------------

    private static string Pack(string version, string deck = "") => ContentPackLoaderTests.TinyPack.Replace(
        "\"dot\", \"perTick\": 5, \"ticks\": 4 } ] }",
        "\"dot\", \"perTick\": 5, \"ticks\": 4 } ] },\n{ \"id\": \"fire.zap.b\", \"name\": \"Zap\", \"school\": \"fire\", \"pipCost\": 1, \"accuracy\": 1, "
        + "\"targetMode\": \"singleEnemy\", \"effects\": [ { \"type\": \"damage\", \"amount\": 90 } ], " + version + " }")
        .Replace("\n  ]\n}", "\n  ]" + deck + "\n}");

    private const string Good = "\"versionOf\": \"fire.zap\", \"version\": \"B\", \"usedUp\": true";

    private static string Deck(int plain, int version) =>
        $$""", "decks": [ { "id": "deck.d", "name": "D", "school": "fire", "maxCards": 20, "maxCopies": 3, "cards": [ { "spell": "fire.zap", "copies": {{plain}} }, { "spell": "fire.zap.b", "copies": {{version}} } ] } ]""";

    [Fact]
    public void A_version_is_read_and_written_again()
    {
        var pack = ContentPackLoader.Load(Pack(Good, Deck(1, 2)));
        var b = pack.Spell("fire.zap.b");
        Assert.Equal(("fire.zap", "B", true, "fire.zap"), (b.VersionOf, b.Version, b.UsedUp, b.Family));
        Assert.Equal((null, null, false, "fire.zap"), (pack.Spell("fire.zap").VersionOf, pack.Spell("fire.zap").Version, pack.Spell("fire.zap").UsedUp, pack.Spell("fire.zap").Family));
        ContentPackStructuralAssert.AssertEqual(pack, ContentPackLoader.Load(ContentPackWriter.Serialize(pack)));
    }

    [Fact]
    public void All_versions_of_a_card_share_its_copies()
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(Good, Deck(2, 2))));
        Assert.Contains(ex.Errors, e => e.Contains("'fire.zap' has 4 copies"));
    }

    [Theory]
    [InlineData("\"versionOf\": \"fire.zap\"", "version must be 'B' or 'C'")]
    [InlineData("\"versionOf\": \"fire.zap\", \"version\": \"A\"", "version must be 'B' or 'C'")]
    [InlineData("\"version\": \"B\"", "in versionOf")]
    [InlineData("\"versionOf\": \"fire.nothing\", \"version\": \"B\"", "unknown spell 'fire.nothing' in versionOf")]
    [InlineData("\"versionOf\": \"fire.zap.b\", \"version\": \"B\"", "is a version itself")]
    [InlineData("\"versionOf\": \"fire.surge\", \"version\": \"B\"", "the name and the school of its card")]
    public void What_makes_no_sense_is_refused(string version, string why)
    {
        var ex = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(version)));
        Assert.Contains(ex.Errors, e => e.Contains("'fire.zap.b'") && e.Contains(why));
    }
}
