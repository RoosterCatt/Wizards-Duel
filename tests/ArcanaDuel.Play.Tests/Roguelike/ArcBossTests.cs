using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// The four arc bosses of arcs 2 to 5 (0.8.4.4, task 5.4): one test for each row of the cheat tables in docs/w101-reference/roguelike-enemies-arcs-2-5.md, written with
/// the cheats of the card file and exact rolls; who sits at each boss node for 1 to 4 wizards; and whole fights. Rules and what is OURS: mechanics.md section 25.
/// The bosses in the hand-worked tests are plain combatants that carry the card file's cheats (no critical, block or resist), so every roll is one the cheats make
/// or a wizard's accuracy.
/// </summary>
public sealed class ArcBossTests
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;

    private sealed class Script(params double[] values) : IRandom
    {
        private readonly Queue<double> _values = new(values);
        public int Left => _values.Count;
        public double NextDouble() => _values.Count > 0 ? _values.Dequeue() : throw new InvalidOperationException("One roll more than scripted.");
    }

    /// <summary>Plays its actions in turn, then passes. With a hand it may name a card by id (cast on the target).</summary>
    private sealed class Plays(params Func<Combatant, CardSelection?, DuelAction>[] turns) : IDuelController
    {
        private int _next;
        public DuelAction SelectAction(DuelState duel, Combatant actor) => SelectAction(duel, actor, null);
        public DuelAction SelectAction(DuelState duel, Combatant actor, CardSelection? cards) => _next < turns.Length ? turns[_next++](actor, cards) : DuelAction.Pass;
    }

    private static Func<Combatant, CardSelection?, DuelAction> Cast(Spell spell, Combatant? on = null) => (_, _) => DuelAction.Cast(spell, on);
    private static Func<Combatant, CardSelection?, DuelAction> Card(string id, Combatant? on = null) => (_, c) => DuelAction.Cast(c!.Hand.First(x => x.Spell.Id == id), on);
    private static readonly Func<Combatant, CardSelection?, DuelAction> Pass = (_, _) => DuelAction.Pass;

    private static Spell Make(string id, string school, TargetMode mode, params SpellEffect[] effects) => new(id, id, school, 0, 1.0, mode, effects);
    private static Spell Zap(int amount) => Make($"zap{amount}", "fire", TargetMode.SingleEnemy, new DamageEffect(amount));

    /// <summary>A plain combatant with the name, school, most health and cheats of a boss of the card file (only those cheats <paramref name="which"/> keeps).</summary>
    private static Combatant Boss(string id, Func<Cheat, bool>? which = null)
    {
        var b = Pack.CharacterById(id).Build;
        return new Combatant(b.Name, b.SchoolId, b.BaseMaxHealth) { Cheats = b.Cheats.Where(which ?? (_ => true)).ToArray() };
    }

    private static Combatant Wizard(string name = "Aria", int health = 10000, int pips = 0, CardPiles? cards = null) =>
        new(name, "fire", health, startingPips: pips, cards: cards);

    private static List<DuelEvent> Go(IReadOnlyList<Combatant> wizards, IReadOnlyList<Combatant> bosses, Dictionary<Combatant, IDuelController> plays, int rounds,
        double[] rolls, Action<DuelEvent>? watch = null)
    {
        var events = new List<DuelEvent>();
        var rng = new Script(rolls);
        var who = wizards.Concat(bosses).ToDictionary(c => c, c => plays.GetValueOrDefault(c) ?? new Plays());
        new DuelEngine(rng).Run(new DuelState(wizards.ToList(), bosses.ToList()), who, rounds, DuelFormat.PvE, 0, e => { events.Add(e); watch?.Invoke(e); });
        Assert.Equal(0, rng.Left);
        return events;
    }

    private static double[] Zeros(int n) => new double[n];

    private static string[] CheatCasts(IEnumerable<DuelEvent> events) =>
        events.OfType<DuelEvent.SpellCast>().Where(c => c.Cheat is not null).Select(c => $"{c.Result.Caster.Name}:{c.Result.Spell.Id}").ToArray();

    private static string[] Said(IEnumerable<DuelEvent> events) => events.OfType<DuelEvent.CheatSaid>().Select(s => s.Words).ToArray();

    private static int Count(Combatant c, CombatantEffectKind kind, params string[] schools) =>
        c.Effects.Count(e => e.Kind == kind && (schools.Length == 0 || e.Schools.SequenceEqual(schools)));

    // ======================= Arc 2: Queen Spindle-Silk =======================

    private const string Queen = "rogue.queen-spindle-silk", Icebound = "rogue.icebound-spindle-silk", Stormy = "rogue.stormy-spindle-silk", Balanced = "rogue.balanced-spindle-silk";

    [Fact]
    public void Queen_a_prism_on_her_stings_her_for_350_in_one_round_and_is_wiped_off()
    {
        var prism = Make("prism", "balance", TargetMode.SingleEnemy, new PrismEffect("death", "fire"));
        var w = Wizard();
        var queen = Boss(Queen);
        // Round 1: the prism's accuracy (0.0). The cheat lands for nothing: no roll. Round 2: nothing; the sting ticks once.
        var events = Go(new[] { w }, new[] { queen }, new() { [w] = new Plays(Cast(prism, queen)) }, 2, new[] { 0.0 });
        Assert.Equal(new[] { "Queen Spindle-Silk:boss.queen-sting-and-sweep" }, CheatCasts(events));
        Assert.Equal(0, Count(queen, CombatantEffectKind.Prism));
        Assert.Equal(21125 - 350, queen.Health);
        Assert.Contains("A prism on me? It stings me a little, and I wipe it off.", Said(events));

        // Control: a trap on her is no prism; nothing answers it, she keeps it and her health.
        var w2 = Wizard();
        var queen2 = Boss(Queen);
        var events2 = Go(new[] { w2 }, new[] { queen2 }, new() { [w2] = new Plays(Cast(Make("trap", "fire", TargetMode.SingleEnemy, new TrapEffect(0.25)), queen2)) }, 2, new[] { 0.0 });
        Assert.Empty(CheatCasts(events2));
        Assert.Equal((21125, 1), (queen2.Health, Count(queen2, CombatantEffectKind.Trap)));
    }

    [Fact]
    public void Queen_after_anybody_casts_a_global_her_Storm_form_stings_herself_for_350()
    {
        var global = Make("calm", "life", TargetMode.Self, new GlobalEffect(new[] { new Modifier(Stat.Damage, 0.0) }));
        var w = Wizard();
        var stormy = Boss(Stormy);
        var events = Go(new[] { w }, new[] { stormy }, new() { [w] = new Plays(Cast(global)) }, 2, new[] { 0.0 });
        Assert.Equal(new[] { "Stormy Spindle-Silk:boss.queen-storm-sting" }, CheatCasts(events));
        Assert.Equal(5280 - 350, stormy.Health);

        // Control: a blade is no global.
        var w2 = Wizard();
        var stormy2 = Boss(Stormy);
        Assert.Empty(CheatCasts(Go(new[] { w2 }, new[] { stormy2 }, new() { [w2] = new Plays(Cast(Make("b", "fire", TargetMode.Self, new BladeEffect(0.25)))) }, 2, new[] { 0.0 })));
        Assert.Equal(5280, stormy2.Health);
    }

    [Fact]
    public void Queen_her_Ice_form_answers_every_attack_with_a_20_percent_weakness_on_the_attacker()
    {
        var w = Wizard();
        var (queen, ice) = (Boss(Queen, c => c.When != CheatWhen.RoundStart), Boss(Icebound, c => c.When != CheatWhen.RoundStart));
        // The attack goes at the queen, not at the Ice form: she answers every one.
        var events = Go(new[] { w }, new[] { queen, ice }, new() { [w] = new Plays(Cast(Zap(100), queen)) }, 1, new[] { 0.0 });
        Assert.Equal(new[] { "Icebound Spindle-Silk:boss.queen-cold-shoulder" }, CheatCasts(events));
        Assert.Equal(-0.2, w.Effects.Single(e => e.Kind == CombatantEffectKind.Weakness).Percent, 9);

        // Control: a blade is no attack.
        var w2 = Wizard();
        var ice2 = Boss(Icebound, c => c.When != CheatWhen.RoundStart);
        Assert.Empty(CheatCasts(Go(new[] { w2 }, new[] { ice2 }, new() { [w2] = new Plays(Cast(Make("b", "fire", TargetMode.Self, new BladeEffect(0.25)))) }, 1, new[] { 0.0 })));
        Assert.Equal(0, Count(w2, CombatantEffectKind.Weakness));
    }

    [Fact]
    public void Queen_every_fourth_round_the_spider_hits_every_wizard_for_600_and_the_next_form_casts_it_when_one_is_down()
    {
        string[] Spider(Func<Combatant[], Dictionary<Combatant, IDuelController>> plays, int rounds, double[] rolls, out Combatant[] wizards)
        {
            wizards = new[] { Wizard("Aria", 20000), Wizard("Bram", 20000) };
            var bosses = new[] { Boss(Queen, Spiders), Boss(Icebound, Spiders), Boss(Stormy, Spiders), Boss(Balanced, Spiders) };
            return CheatCasts(Go(wizards, bosses, plays(bosses), rounds, rolls)).Where(s => s.EndsWith("boss.giant-spider-drop", StringComparison.Ordinal)).ToArray();
        }
        static bool Spiders(Cheat c) => c.Spells.Any(s => s.Id == "boss.giant-spider-drop");

        // All four stand: the Ice form casts it in round 4 (and not in rounds 1 to 3), once, on both wizards.
        var all = Spider(_ => new(), 4, Array.Empty<double>(), out var ws);
        Assert.Equal(new[] { "Icebound Spindle-Silk:boss.giant-spider-drop" }, all);
        Assert.All(ws, w => Assert.Equal(20000 - 600, w.Health));
        Assert.Empty(Spider(_ => new(), 3, Array.Empty<double>(), out _));
        Assert.Equal(2, Spider(_ => new(), 8, Array.Empty<double>(), out _).Length);         // rounds 4 and 8

        // The Ice form knocked out in round 1: the queen casts it; Ice and queen out: Storm; three out: Balance.
        string Caster(int down)
        {
            var wizards = new[] { Wizard("Aria", 20000), Wizard("Bram", 20000), Wizard("Cass", 20000) };
            var bosses = new[] { Boss(Queen, Spiders), Boss(Icebound, Spiders), Boss(Stormy, Spiders), Boss(Balanced, Spiders) };
            var order = new[] { bosses[1], bosses[0], bosses[2] };
            var plays = wizards.Take(down).Select((w, i) => (w, i)).ToDictionary(x => x.w, x => (IDuelController)new Plays(Cast(Zap(99999), order[x.i])));
            return CheatCasts(Go(wizards, bosses, plays, 4, Enumerable.Repeat(0.0, down).ToArray())).Single();
        }
        Assert.Equal("Queen Spindle-Silk:boss.giant-spider-drop", Caster(1));
        Assert.Equal("Stormy Spindle-Silk:boss.giant-spider-drop", Caster(2));
        Assert.Equal("Balanced Spindle-Silk:boss.giant-spider-drop", Caster(3));
    }

    [Fact]
    public void Queen_has_80_percent_Death_resist_no_stun_no_beguile_and_her_forms_5280_health()
    {
        var q = Pack.CharacterById(Queen).Build;
        Assert.Equal((0.8, true, true, 21125), (q.BaseResist["death"], q.StunImmune, q.Unbeguilable, q.BaseMaxHealth));
        Assert.All(new[] { Icebound, Stormy, Balanced }, id => Assert.Equal((5280, 99, 2), (Pack.CharacterById(id).Build.BaseMaxHealth, Pack.CharacterById(id).Build.Level, Pack.CharacterById(id).Roguelike!.Arc)));
        Assert.Equal(new[] { "ice", "storm", "balance" }, new[] { Icebound, Stormy, Balanced }.Select(id => Pack.CharacterById(id).Build.SchoolId));
    }

    // ======================= Arc 3: The Thunder Fork =======================

    private const string Fork = "rogue.the-thunder-fork";

    [Fact]
    public void Fork_in_round_1_his_global_caps_every_hit_at_7999_and_he_lays_it_again_when_somebody_replaces_it()
    {
        var other = Make("calm", "life", TargetMode.Self, new GlobalEffect(new[] { new Modifier(Stat.Damage, 0.0) }));
        var w = Wizard();
        var fork = Boss(Fork, c => c.When != CheatWhen.Lost);
        var events = Go(new[] { w }, new[] { fork }, new() { [w] = new Plays(Cast(Zap(9000), fork), Cast(other), Cast(Zap(9000), fork)) }, 3, new[] { 0.0, 0.0, 0.0 });
        Assert.Equal(25000 - 7999 - 7999, fork.Health);
        Assert.Equal(new[] { "The Thunder Fork:boss.fork-no-big-hits", "The Thunder Fork:boss.fork-no-big-hits" }, CheatCasts(events));
        Assert.Equal(new[] { "My rule: no hit does more than 7,999.", "You changed my rule? It is back: no hit does more than 7,999." }, Said(events));

        // Control: without his cheats the two hits do 9,000 each.
        var w2 = Wizard();
        var plain = Boss(Fork, _ => false);
        Go(new[] { w2 }, new[] { plain }, new() { [w2] = new Plays(Cast(Zap(9000), plain), Cast(other), Cast(Zap(9000), plain)) }, 3, new[] { 0.0, 0.0, 0.0 });
        Assert.Equal(25000 - 18000, plain.Health);
    }

    [Fact]
    public void Fork_after_each_7750_lost_he_fills_up_at_the_end_of_the_round_twice_and_the_third_time_he_falls()
    {
        var w = Wizard();
        var fork = Boss(Fork);
        int round = 0;
        var seen = new List<(int, string, int)>();
        var events = Go(new[] { w }, new[] { fork }, new() { [w] = new Plays(Cast(Zap(9000), fork), Cast(Zap(9000), fork), Cast(Zap(9000), fork)) }, 5, new[] { 0.0, 0.0, 0.0 }, e =>
        {
            if (e is DuelEvent.RoundStarted r) round = r.Round;
            if (e is DuelEvent.SpellCast sc) seen.Add((round, sc.Result.Spell.Id, fork.Health));
        });
        Assert.Equal(new[]
        {
            (1, "boss.fork-no-big-hits", 25000), (1, "zap9000", 17001), (1, "boss.fork-chain-recharge", 25000),
            (2, "zap9000", 17001), (2, "boss.fork-chain-recharge", 25000),
            (3, "zap9000", 17001), (3, "boss.fork-chain-snaps", 0),
        }, seen);
        Assert.True(fork.IsDefeated);
        Assert.Equal(3, events.OfType<DuelEvent.DuelOver>().Single().Outcome.Rounds);

        // Control: 7,000 a round is not enough in round 1; with round 2 it is (14,000), once.
        var w2 = Wizard();
        var fork2 = Boss(Fork, c => c.When == CheatWhen.Lost);
        var events2 = Go(new[] { w2 }, new[] { fork2 }, new() { [w2] = new Plays(Cast(Zap(7000), fork2), Cast(Zap(7000), fork2)) }, 2, new[] { 0.0, 0.0 });
        Assert.Equal(new[] { "The Thunder Fork:boss.fork-chain-recharge" }, CheatCasts(events2));
        Assert.Equal(25000, fork2.Health);
    }

    // ======================= Arc 4: The Moon Hamster =======================

    private const string Hamster = "rogue.the-moon-hamster";
    private static readonly string[] Creatures = { "shape.puddle-puff", "shape.snowball-pup", "shape.zappy-firefly", "shape.mud-snipe", "shape.horned-toadlet", "shape.jelly-bunny", "shape.tubby-wombat" };

    [Fact]
    public void Hamster_in_round_1_every_wizard_becomes_a_rolled_creature_and_loses_all_pips()
    {
        var (a, b) = (Wizard("Aria", pips: 3), Wizard("Bram", pips: 2));
        // One roll each, in order: 0.0 -> the first of 7 (Puddle Puff), 0.75 x 7 = 5 (Jelly Bunny).
        var events = Go(new[] { a, b }, new[] { Boss(Hamster) }, new(), 1, new[] { 0.0, 0.75 });
        Assert.Equal(("shape.puddle-puff", "shape.jelly-bunny"), (a.Shape!.Kind.Id, b.Shape!.Kind.Id));
        Assert.Equal((0, 0), (a.Pips.Count, b.Pips.Count));
        Assert.Equal((5000, 5000), (a.MaxHealth, b.MaxHealth));
        Assert.Contains("The cuter, the weaker: you are all little creatures now, and your pips are gone.", Said(events));
        Assert.Equal(Creatures, Pack.Shapes.Where(s => Creatures.Contains(s.Id)).Select(s => s.Id));
        // Each creature has its own card, four of it in its deck, and our cards of its school.
        Assert.All(Creatures, id => Assert.Equal(4, Pack.Shapes.Single(s => s.Id == id).Cards.Count(c => c.Id.StartsWith("minion.", StringComparison.Ordinal))));
        Assert.Equal(7, Creatures.Select(id => Pack.Shapes.Single(s => s.Id == id).Cards.First().Id).Distinct().Count());
    }

    /// <summary>The two of round 1 above, each with its own creature card in hand.</summary>
    [Fact]
    public void Hamster_with_two_wizards_an_attacker_becomes_another_creature_and_when_each_used_a_creature_card_both_get_Wriggle_Free_and_he_dresses_up()
    {
        var (a, b) = (Wizard("Aria"), Wizard("Bram"));
        var hamster = Boss(Hamster);
        var costumes = new List<(int Round, string? Shape)>();
        int round = 0;
        // A creature (power pip chance 0.4) rolls for its pip each round, 0.0 here: a power pip. Round 1: shapes 0.0 (Puddle Puff), 0.75 (Jelly Bunny). Round 2: each draws 7 (a roll each, 0.0 = the top card, their creature card first); Aria's Puddle Stomp
        // (accuracy 0.0) hits him: she becomes another one, 0.0 of the six others = Snowball Pup. Bram's Sugar Crash (0.0) on him: another one, 0.0 = Puddle Puff; now two
        // creature cards for two wizards: the gift (no roll) into both new, empty hands, and the costume, 0.0 of 4 = the crown. Round 3: both draw 6 beside the gift, he draws
        // 7 of his costume's cards (his costume rolls for its pip too, rounds 3 to 5); Aria casts Wriggle Free (0.0). Rounds 4 to 7: the pip rolls of who is shaped. Round 7 = 2 + 5: the costume again at its end, 0.5 x 4 = 2 (the great web).
        var events = Go(new[] { a, b }, new[] { hamster }, new()
        {
            [a] = new Plays(Pass, Card("minion.puddle-stomp"), Card("boss.wriggle-free")),
            [b] = new Plays(Pass, Card("minion.sugar-crash", hamster)),
        }, 7, new[] { 0.0, 0.75 }.Concat(Zeros(2 + 7 + 7 + 5)).Concat(Zeros(3 + 6 + 6 + 7 + 1)).Concat(Zeros(2 + 2 + 1 + 1)).Append(0.5).ToArray(), e =>
        {
            if (e is DuelEvent.RoundStarted r) { round = r.Round; costumes.Add((round, hamster.Shape?.Kind.Id)); }
        });
        Assert.Equal(new[]
        {
            "The Moon Hamster:boss.hamster-cuteness", "The Moon Hamster:boss.hamster-even-cuter", "The Moon Hamster:boss.hamster-even-cuter",
            "The Moon Hamster:boss.hamster-hands-out-wriggle-free", "The Moon Hamster:boss.hamster-old-costume", "The Moon Hamster:boss.hamster-old-costume",
        }, CheatCasts(events));
        Assert.Null(a.Shape);                                                        // Wriggle Free ended hers
        Assert.Equal("shape.puddle-puff", b.Shape!.Kind.Id);
        Assert.Equal(1, b.Cards!.Hand.Count(c => c.Spell.Id == "boss.wriggle-free"));     // his is still in his hand
        // The costume came in round 2 and lasted 3 rounds; the next one at the end of round 7.
        Assert.Equal(new[] { null, null, "shape.hamster-in-a-crown", "shape.hamster-in-a-crown", "shape.hamster-in-a-crown", null, null },
            costumes.Select(c => c.Shape).ToArray());
        Assert.Equal("shape.hamster-in-a-great-web", hamster.Shape!.Kind.Id);
        Assert.Equal(50000, hamster.MaxHealth);
    }

    [Fact]
    public void Hamster_alone_an_attacker_stays_what_he_is_and_one_creature_card_is_enough_for_the_gift()
    {
        var a = Wizard("Aria");
        var hamster = Boss(Hamster);
        // Round 1: the shape (0.0, Puddle Puff). Round 2: the creature's pip roll, 7 cards drawn (0.0 each), the stomp (0.0), no new shape for one wizard; the gift and the costume (0.0) at once.
        var events = Go(new[] { a }, new[] { hamster }, new() { [a] = new Plays(Pass, Card("minion.puddle-stomp")) }, 2, Zeros(1 + 1 + 7 + 1 + 1));
        Assert.Equal(new[] { "The Moon Hamster:boss.hamster-cuteness", "The Moon Hamster:boss.hamster-hands-out-wriggle-free", "The Moon Hamster:boss.hamster-old-costume" },
            CheatCasts(events));
        Assert.Equal("shape.puddle-puff", a.Shape!.Kind.Id);
        Assert.Equal(1, a.Cards!.Hand.Count(c => c.Spell.Id == "boss.wriggle-free"));
    }

    // ======================= Arc 5: Mr. Last-Page =======================

    private const string LastPage = "rogue.mr-last-page";

    private static (Combatant Wizard, Combatant Boss, List<DuelEvent> Events) LastPageAnswers(Spell cast, bool onHim, CheatKind kind, double roll, Action<Combatant, Combatant>? before = null)
    {
        var w = Wizard(health: 20000);
        var boss = Boss(LastPage, c => c.When == CheatWhen.Casts && c.Kind == kind);
        before?.Invoke(w, boss);
        var events = Go(new[] { w }, new[] { boss }, new() { [w] = new Plays(Cast(cast, onHim ? boss : null)) }, 1, new[] { 0.0, roll });
        return (w, boss, events);
    }

    [Fact]
    public void LastPage_every_round_a_page_hangs_a_small_trap_of_one_school_and_with_3_of_it_on_the_board_he_reads_its_big_spell()
    {
        var w = Wizard(health: 20000);
        var boss = Boss(LastPage, c => c.When == CheatWhen.RoundEnd && c.Every == 1);
        // One roll each round for the page: 0.0 = fire. Rounds 1 to 3 hang a 10% fire trap each; in round 4 three hang: 1,000 fire meets one trap (the same three wait).
        var events = Go(new[] { w }, new[] { boss }, new(), 4, new[] { 0.0, 0.0, 0.0, 0.0 });
        Assert.Equal(Enumerable.Repeat("Mr. Last-Page:boss.last-page-fire", 4), CheatCasts(events));
        Assert.Equal(20000 - 1100, w.Health);
        Assert.Equal(2, Count(w, CombatantEffectKind.Trap, "fire"));
        // Another school rolled: 0.99 x 6 = 5 = death.
        var w2 = Wizard(health: 20000);
        Go(new[] { w2 }, new[] { Boss(LastPage, c => c.When == CheatWhen.RoundEnd && c.Every == 1) }, new(), 1, new[] { 0.99 });
        Assert.Equal(1, Count(w2, CombatantEffectKind.Trap, "death"));
    }

    [Fact]
    public void LastPage_a_blade_he_takes_away_and_answers_with_one_of_two()
    {
        var blade = Make("b", "fire", TargetMode.Self, new BladeEffect(0.25));
        var (w, boss, events) = LastPageAnswers(blade, false, CheatKind.Blade, 0.0);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-death-withers-storm" }, CheatCasts(events));
        Assert.Equal((0, 2, 2), (Count(w, CombatantEffectKind.Blade), Count(w, CombatantEffectKind.Trap), Count(boss, CombatantEffectKind.Blade, "death")));
        var (w2, boss2, events2) = LastPageAnswers(blade, false, CheatKind.Blade, 0.99);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-ice-freezes-storm" }, CheatCasts(events2));
        Assert.Equal((0, 2, 2), (Count(w2, CombatantEffectKind.Blade), Count(w2, CombatantEffectKind.Trap, "ice"), Count(boss2, CombatantEffectKind.Shield)));
    }

    [Fact]
    public void LastPage_a_weakness_on_him_he_shakes_off_and_answers_with_one_of_two()
    {
        var weak = Make("w", "death", TargetMode.SingleEnemy, new WeaknessEffect(0.25));
        var (w, boss, events) = LastPageAnswers(weak, true, CheatKind.Weakness, 0.0);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-myth-conquers-death" }, CheatCasts(events));
        Assert.Equal((0, 1, 2), (Count(boss, CombatantEffectKind.Weakness), Count(w, CombatantEffectKind.DamageOverTime), Count(w, CombatantEffectKind.Trap, "myth")));
        var (w2, boss2, _) = LastPageAnswers(weak, true, CheatKind.Weakness, 0.99);
        Assert.Equal((0, 2, 2), (Count(boss2, CombatantEffectKind.Weakness), Count(w2, CombatantEffectKind.Weakness), Count(w2, CombatantEffectKind.Shield)));
        // Control: a weakness he does not answer when the rule is not his (no cheats): it stays on him.
        var w3 = Wizard();
        var plain = Boss(LastPage, _ => false);
        Go(new[] { w3 }, new[] { plain }, new() { [w3] = new Plays(Cast(weak, plain)) }, 1, new[] { 0.0 });
        Assert.Equal(1, Count(plain, CombatantEffectKind.Weakness));
    }

    [Theory]
    [InlineData("trap")]
    [InlineData("prism")]
    public void LastPage_a_trap_or_prism_on_him_he_clears_his_traps_and_answers_and_the_second_answer_is_a_gift(string what)
    {
        var spell = what == "trap" ? Make("t", "fire", TargetMode.SingleEnemy, new TrapEffect(0.25)) : Make("p", "balance", TargetMode.SingleEnemy, new PrismEffect("balance", "fire"));
        var kind = what == "trap" ? CheatKind.Trap : CheatKind.Prism;
        var (w, boss, events) = LastPageAnswers(spell, true, kind, 0.0);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-fire-burns-myth" }, CheatCasts(events));
        Assert.Equal((0, 0, 1, 2), (Count(boss, CombatantEffectKind.Trap), Count(boss, CombatantEffectKind.Prism), Count(w, CombatantEffectKind.DamageOverTime), Count(w, CombatantEffectKind.Trap)));
        var (w2, _, events2) = LastPageAnswers(spell, true, kind, 0.99);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-life-surpasses-myth" }, CheatCasts(events2));
        Assert.Equal((2, 1), (Count(w2, CombatantEffectKind.Blade, "life"), Count(w2, CombatantEffectKind.HealOverTime)));     // the gift: 2 life blades and a heal
    }

    [Fact]
    public void LastPage_a_shield_either_melts_his_shields_and_heals_him_or_melts_yours_and_burns_you()
    {
        var wall = Make("s", "ice", TargetMode.Self, new ShieldEffect(0.4));
        var (w, boss, events) = LastPageAnswers(wall, false, CheatKind.Shield, 0.0);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-fire-melts-his-ice" }, CheatCasts(events));
        Assert.Equal((1, 1, 0), (Count(w, CombatantEffectKind.Shield), Count(boss, CombatantEffectKind.HealOverTime), Count(w, CombatantEffectKind.DamageOverTime)));
        var (w2, boss2, events2) = LastPageAnswers(wall, false, CheatKind.Shield, 0.99);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-fire-melts-your-ice" }, CheatCasts(events2));
        Assert.Equal((0, 1, 0), (Count(w2, CombatantEffectKind.Shield), Count(w2, CombatantEffectKind.DamageOverTime), Count(boss2, CombatantEffectKind.HealOverTime)));
    }

    [Fact]
    public void LastPage_damage_over_time_on_him_he_puts_out_and_answers_with_one_of_two()
    {
        var burn = Make("d", "fire", TargetMode.SingleEnemy, new DotEffect(100, 3));
        var (w, boss, events) = LastPageAnswers(burn, true, CheatKind.DamageOverTime, 0.0);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-storm-douses-fire" }, CheatCasts(events));
        Assert.Equal((0, -0.25), (Count(boss, CombatantEffectKind.DamageOverTime), w.Effects.Single(e => e.Kind == CombatantEffectKind.Weakness).Percent));
        var (w2, boss2, _) = LastPageAnswers(burn, true, CheatKind.DamageOverTime, 0.99);
        Assert.Equal((0, 1, 1), (Count(boss2, CombatantEffectKind.DamageOverTime), Count(w2, CombatantEffectKind.HealOverTime), Count(w2, CombatantEffectKind.DamageOverTime)));
    }

    [Fact]
    public void LastPage_an_aura_or_a_global_of_yours_is_gone_at_once()
    {
        var aura = Make("a", "fire", TargetMode.Self, new AuraEffect(new[] { new Modifier(Stat.Damage, 0.3) }, 4));
        var global = Make("g", "life", TargetMode.Self, new GlobalEffect(new[] { new Modifier(Stat.Damage, 0.1) }));
        var w = Wizard();
        var boss = Boss(LastPage, c => c.When == CheatWhen.Casts && c.Kind is CheatKind.Aura or CheatKind.Global);
        var events = Go(new[] { w }, new[] { boss }, new() { [w] = new Plays(Cast(aura), Cast(global)) }, 2, new[] { 0.0, 0.0 },
            e => { if (e is DuelEvent.RoundStarted { Round: 2 }) Assert.Equal(0, Count(w, CombatantEffectKind.Aura)); });
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-erase-aura", "Mr. Last-Page:boss.last-page-erase-global" }, CheatCasts(events));
        Assert.Equal(0, Count(w, CombatantEffectKind.Aura));
        // Control: without his cheats the aura stays.
        var w2 = Wizard();
        Go(new[] { w2 }, new[] { Boss(LastPage, _ => false) }, new() { [w2] = new Plays(Cast(aura)) }, 1, new[] { 0.0 });
        Assert.Equal(1, Count(w2, CombatantEffectKind.Aura));
    }

    [Fact]
    public void LastPage_warns_at_the_end_of_every_third_round_and_gives_a_Daydream_card_after_round_6()
    {
        var deck = Enumerable.Range(1, 3).Select(i => Make("s" + i, "fire", TargetMode.Self, new HealEffect(0))).ToArray();
        var w = Wizard(cards: new CardPiles(deck, Array.Empty<Spell>(), 1));
        var boss = Boss(LastPage, c => c.When == CheatWhen.RoundEnd && c.Every != 1);
        var warned = new List<int>();
        int round = 0;
        var events = Go(new[] { w }, new[] { boss }, new(), 7, Array.Empty<double>(), e =>
        {
            if (e is DuelEvent.RoundStarted r) round = r.Round;
            if (e is DuelEvent.CheatSaid { Words: "A warning: I know what you are going to do next." }) warned.Add(round);
        });
        Assert.Equal(new[] { 3, 6 }, warned);
        Assert.Equal(new[] { "Mr. Last-Page:boss.last-page-hands-out-daydream" }, CheatCasts(events));
        Assert.Equal(1, w.Cards!.Hand.Count(c => c.Spell.Id == "boss.daydream"));
    }

    // ======================= who sits at the boss node =======================

    [Theory]
    [InlineData(1, "rogue.queen-spindle-silk,rogue.stormy-spindle-silk")]
    [InlineData(2, "rogue.queen-spindle-silk,rogue.icebound-spindle-silk,rogue.stormy-spindle-silk")]
    [InlineData(3, "rogue.queen-spindle-silk,rogue.icebound-spindle-silk,rogue.stormy-spindle-silk,rogue.balanced-spindle-silk")]
    [InlineData(4, "rogue.queen-spindle-silk,rogue.icebound-spindle-silk,rogue.stormy-spindle-silk,rogue.balanced-spindle-silk")]
    public void The_queen_has_one_form_beside_her_for_one_wizard_and_one_for_each_up_to_three(int players, string seats)
    {
        Assert.Equal(seats.Split(','), RunEnemies.BossSeats(Arcs.For(2), players));
        var plan = BossPlan(2, players);
        Assert.Equal(seats.Split(','), plan.Plan.SideB.Select(s => s.Character));       // the forms take the places of the extra regulars of a party
        Assert.Equal(seats.Split(',').Select((_, i) => i > 0), plan.EnemyElite);
    }

    [Theory]
    [InlineData(3, "rogue.the-thunder-fork")]
    [InlineData(4, "rogue.the-moon-hamster")]
    [InlineData(5, "rogue.mr-last-page")]
    public void The_other_bosses_stand_alone_and_a_party_gets_one_regular_more_for_each_wizard_more(int arc, string boss)
    {
        for (int players = 1; players <= 4; players++)
        {
            Assert.Equal(new[] { boss }, RunEnemies.BossSeats(Arcs.For(arc), players));
            var plan = BossPlan(arc, players);
            Assert.Equal(boss, plan.Plan.SideB[0].Character);
            Assert.Equal(players, plan.Plan.SideB.Count);
            Assert.All(plan.Plan.SideB.Skip(1), s => Assert.Equal(arc, Pack.CharacterById(s.Character!).Roguelike!.Arc));
            Assert.All(plan.Plan.SideB.Skip(1), s => Assert.NotEqual(RoguelikeKind.Boss, Pack.CharacterById(s.Character!).Roguelike!.Kind));
        }
        Assert.True(RunEnemies.IsBossSeat(boss));
    }

    [Fact]
    public void A_boss_fight_of_arcs_2_to_5_pays_its_seats_card_file_XP_and_clears_the_floor_as_in_arc_1()
    {
        foreach (int arc in new[] { 1, 2, 3, 4, 5 })
        {
            var run = Fx.RunOf("fire", Arcs.For(arc).BossMinLevel, health: 5000, seed: 77, arc: arc);
            var node = run.Map.Nodes.Single(n => n.Kind == EventKind.Boss);
            var duel = RunDuels.Duel(run, node, Pack);
            Assert.Equal(duel.Plan.SideB.Select(s => Pack.CharacterById(s.Character!).Roguelike!.Xp), Runs.EnemyXp(Pack, duel));
            Assert.Equal(RoguelikeKind.Boss, Pack.CharacterById(duel.Plan.SideB[0].Character!).Roguelike!.Kind);
            var after = RunEvents.AfterDuel(run, node, RunLevelsTests.Over(0, false), Runs.EventXp(node), Runs.EnemyXp(Pack, duel)).Run;
            Assert.True(Runs.IsFloorCleared(after));
            Assert.True(after.Gold > run.Gold);
        }
    }

    private static RunDuelPlan BossPlan(int arc, int players)
    {
        var runs = Enumerable.Range(0, players).Select(i => Fx.RunOf(DuelSetup.Schools[i], Arcs.For(arc).BossMinLevel, health: 5000, seed: 77, arc: arc)).ToArray();
        var node = runs[0].Map.Nodes.Single(n => n.Kind == EventKind.Boss);
        return players == 1 ? RunDuels.Duel(runs[0], node, Pack) : RunCoop.CoopDuel(runs.Select((r, i) => new CoopPlayer(r, "p" + i)).ToArray(), node, Pack);
    }


    // ======================= whole fights (seeds and parties from tools/arc-boss-measure) =======================

    private static readonly ContentPack PoolPack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;

    /// <summary>A whole boss fight at the boss node of <paramref name="arc"/>, both sides played by the computer (Medium): <paramref name="players"/> wizards, the schools going round from
    /// fire, in a full crowns set of their school at the boss level (<paramref name="gear"/> true), the floor's start set (false) or nothing (null). True when the wizards win.</summary>
    private static bool Fight(int arc, int players, bool? gear, int n)
    {
        string[] schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
        var runs = Enumerable.Range(0, players).Select(i => new Run(n * 101 + i, schools[(n + i) % 7], arc, Arcs.For(arc).BossMinLevel, 0, 99999, 0, new Dictionary<string, int>(), null,
            Array.Empty<string>(), Array.Empty<string>(), MapMaker.Make(n, Arcs.For(arc)), null, Array.Empty<int>(), Run.CurrentVersion)).ToArray();
        var node = runs[0].Map.Nodes.Single(x => x.Kind == EventKind.Boss);
        var boss = players == 1 ? RunDuels.Duel(runs[0], node, PoolPack) : RunCoop.CoopDuel(runs.Select((r, i) => new CoopPlayer(r, "p" + i)).ToArray(), node, PoolPack);
        int level = node.Level;
        IReadOnlyList<string> Crowns(string school) => new[] { "hat", "robe", "boots", "wand", "athame", "amulet", "ring", "deck" }
            .Select(s => $"custom.gear.{school}-{s}-c-l{level / 5 * 5}").Where(id => PoolPack.Gear.Any(g => g.Id == id)).ToArray();
        var sideA = runs.Select(r => new SeatPlan(r.School) { Level = level, GearIds = gear == true ? Crowns(r.School) : gear == false ? RunGear.StartSet(PoolPack, arc) : null }).ToArray();
        var plan = new DuelPlan(DuelFormat.PvE, n * 7919 + arc * 31 + players + (gear is null ? 5 : 0), sideA, boss.Plan.SideB) { Level = level, StartingTeam = 0 };
        var built = DuelSetup.Build(PoolPack, plan, new Seat(0, 0), _ => DuelSetup.TakeOver(PoolPack, runs[0].School, plan.Format, level));
        Assert.Equal(RunEnemies.BossSeats(Arcs.For(arc), players)[0], boss.Plan.SideB[0].Character);
        var end = new DuelEngine(new SeededRandom(plan.Seed)).Run(built.State, built.Controllers, 100, plan.Format, built.StartingTeam);
        Assert.False(end.DrawByRoundLimit);
        return ReferenceEquals(end.Winner, built.State.TeamA);
    }

    [Theory]
    [InlineData(2, 4, true, 1)]       // the queen and her three forms: 4 wizards in crowns sets (50 of 50 seeds)
    [InlineData(3, 4, true, 1)]       // The Thunder Fork and 3 regulars: 4 in crowns (50 of 50)
    [InlineData(4, 4, false, 12)]     // The Moon Hamster and 3 regulars: 4 with start sets (9 of 50; 4 in crowns 0 of 50: as creatures their gear is gone)
    [InlineData(5, 4, true, 1)]       // Mr. Last-Page and 3 regulars: 4 in crowns (50 of 50)
    public void Each_boss_is_beaten_by_a_strong_party_and_beats_one_wizard_without_gear(int arc, int players, bool gear, int seed)
    {
        Assert.True(Fight(arc, players, gear, seed));
        Assert.False(Fight(arc, 1, null, 1));          // control: one wizard without gear loses (0 of 50 seeds for every boss)
    }
}
