using System.Security.Cryptography;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The new cheats of the four arc bosses (0.8.4.4, task 5.3), each with exact rolls and a control. Rules and what is OURS:
/// docs/w101-reference/mechanics.md section 25.</summary>
public class ArcBossCheatTests
{
    private sealed class Counting(IRandom inner) : IRandom
    {
        public int Rolls;
        public double NextDouble() { Rolls++; return inner.NextDouble(); }
    }

    /// <summary>What a duel did, as a short hash: every event in order with its caster, spell and numbers, the health at the end and the rolls.</summary>
    private static (string Hash, int Cheats) Fingerprint(string wizard, string boss, int seed, int wizards = 1)
    {
        var pack = SampleContent.StarterPack;
        (Combatant, IDuelController) Seat(string id)
        {
            var build = pack.CharacterById(id).Build;
            List<Spell> Expand(IReadOnlyList<DeckCard> cards) => cards.SelectMany(c => Enumerable.Repeat(pack.AnySpell(c.SpellId)!, c.Copies)).ToList();
            var c = build.Build(new CardPiles(Expand(build.Deck!.Cards), Expand(build.Deck.SideCards), build.Level));
            return (c, new DuelistAiController(build.Deck.Cards.Select(d => pack.AnySpell(d.SpellId)!).ToList()));
        }
        var team = Enumerable.Range(0, wizards).Select(_ => Seat(wizard)).ToArray();
        var b = Seat(boss);
        var state = new DuelState(team.Select(t => t.Item1).ToList(), new List<Combatant> { b.Item1 });
        var controllers = team.Append(b).ToDictionary(t => t.Item1, t => t.Item2);
        var rng = new Counting(new SeededRandom(seed));
        var text = new StringBuilder();
        int cheats = 0;
        new DuelEngine(rng).Run(state, controllers, 40, DuelFormat.PvE, startingTeam: 0, onEvent: e =>
        {
            text.Append(e.GetType().Name);
            if (e is DuelEvent.SpellCast { Cheat: not null } or DuelEvent.CheatSaid or DuelEvent.CheatChanged) cheats++;
            if (e is DuelEvent.SpellCast c)
                text.Append($" {c.Result.Caster.Name} {c.Result.Spell.Id} {c.Cheat is not null} ")
                    .AppendJoin(',', c.Result.Targets.Select(t => $"{t.Target.Name}:{t.DamageDealt}:{t.HealingDone}"));
            text.Append('\n');
        });
        text.AppendJoin(',', state.TeamA.Concat(state.TeamB).Select(c => c.Health)).Append($" rolls {rng.Rolls}");
        return (Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16], cheats);
    }

    [Theory]
    [InlineData("char.barnaby-toastwick", "boss.death.challenge", 11, 1, "04F225AFE1818E9F")]
    [InlineData("char.barnaby-toastwick", "boss.fire.challenge", 12, 1, "A3840A4DB80A8E47")]
    [InlineData("char.philomena-mittenshaw", "boss.storm.challenge", 13, 2, "1DD609485CC08525")]      // N-q46: was 23805713E0ADFC88; one boss spell hit both wizards and they now share its critical roll
    [InlineData("char.mortimer-sconeworth", "boss.myth.challenge", 14, 3, "24AE1031EC81CE0B")]      // N-q46: was 63CA2CB3AFB14BF5; the same, once in the duel
    public void A_duel_without_the_new_cheats_rolls_as_before(string wizard, string boss, int seed, int wizards, string pinned)
    {
        var (hash, cheats) = Fingerprint(wizard, boss, seed, wizards);
        Assert.True(cheats > 0);                                   // the old cheats go off in it
        Assert.Equal(pinned, hash);
    }

    // ---- hand-worked: every roll scripted (ScriptedRandom throws when one more is asked for, and the run checks none is left) ----

    private static Spell Zap(int amount) => new($"zap{amount}", $"zap{amount}", "fire", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DamageEffect(amount) });
    private static Spell Cheat(string id, TargetMode mode, params SpellEffect[] effects) => new(id, id, "moon", 0, 1.0, mode, effects);
    private static Combatant Boss(int health, params Cheat[] cheats) => new("boss", "storm", health) { Cheats = cheats };

    private static List<DuelEvent> Go(IReadOnlyList<Combatant> wizards, Combatant boss, IReadOnlyDictionary<Combatant, IDuelController> plays, int rounds, params double[] rolls)
    {
        var controllers = wizards.Append(boss).ToDictionary(c => c, c => plays.GetValueOrDefault(c) ?? new W3Kit.Old());
        return W3Kit.Go(new DuelState(wizards.ToList(), new List<Combatant> { boss }), controllers, rounds, DuelFormat.PvE, 0, rolls);
    }

    private static Spell CapGlobal(int cap) => Cheat("boss.cap", TargetMode.Self, new GlobalEffect(Array.Empty<Modifier>()) { HitCap = cap });

    [Fact]
    public void Under_the_cap_a_hit_of_9000_takes_7999_and_without_it_9000()
    {
        // Round 1: the cheat lays the global (no roll), the wizard's 9,000 hit rolls its accuracy (0.0).
        var w = new Combatant("w", "fire", 5000);
        var boss = Boss(20000, new Cheat { When = CheatWhen.RoundStart, Spells = new[] { CapGlobal(7999) }, On = CheatOn.Self });
        Go(new[] { w }, boss, new Dictionary<Combatant, IDuelController> { [w] = new W3Kit.Old(DuelAction.Cast(Zap(9000), boss)) }, 1, 0.0);
        Assert.Equal(20000 - 7999, boss.Health);

        // Control: the same duel without the cap.
        var w0 = new Combatant("w", "fire", 5000);
        var boss0 = Boss(20000);
        Go(new[] { w0 }, boss0, new Dictionary<Combatant, IDuelController> { [w0] = new W3Kit.Old(DuelAction.Cast(Zap(9000), boss0)) }, 1, 0.0);
        Assert.Equal(20000 - 9000, boss0.Health);

        // A hit below the cap is not touched, and the cap is gone when another global replaces it.
        var w2 = new Combatant("w", "fire", 5000);
        var boss2 = Boss(20000, new Cheat { When = CheatWhen.RoundStart, Spells = new[] { CapGlobal(7999) }, On = CheatOn.Self });
        var other = Cheat("calm", TargetMode.Self, new GlobalEffect(new[] { new Modifier(Stat.Damage, 0.0) }));
        Go(new[] { w2 }, boss2, new Dictionary<Combatant, IDuelController> { [w2] = new W3Kit.Old(DuelAction.Cast(Zap(5000), boss2), DuelAction.Cast(other), DuelAction.Cast(Zap(9000), boss2)) },
            3, 0.0, 0.0, 0.0);
        Assert.Equal(20000 - 5000 - 9000, boss2.Health);
    }

    [Fact]
    public void After_each_7750_lost_he_heals_at_the_end_of_the_round_and_the_third_time_he_falls()
    {
        var full = Cheat("boss.full", TargetMode.Self, new HealEffect(25000));
        var fall = Cheat("boss.fall", TargetMode.Self, new LoseHealthEffect(1.0));
        var lost = new Cheat { When = CheatWhen.Lost, Amount = 7750, Spells = new[] { full, full, fall }, On = CheatOn.Self };
        var w = new Combatant("w", "fire", 5000);
        var boss = Boss(25000, lost);
        var seen = new List<(int Round, string Id, int Health)>();
        int round = 0;
        var events = W3Kit.Go(new DuelState(new List<Combatant> { w }, new List<Combatant> { boss }),
            new Dictionary<Combatant, IDuelController> { [w] = new W3Kit.Old(DuelAction.Cast(Zap(8000), boss), DuelAction.Cast(Zap(8000), boss), DuelAction.Cast(Zap(8000), boss)), [boss] = new W3Kit.Old() },
            5, DuelFormat.PvE, 0, new[] { 0.0, 0.0, 0.0 },
            e =>
            {
                if (e is DuelEvent.RoundStarted r) round = r.Round;
                if (e is DuelEvent.SpellCast sc) seen.Add((round, sc.Result.Spell.Id, boss.Health));
            });
        Assert.Equal(new[] { (1, "zap8000", 17000), (1, "boss.full", 25000), (2, "zap8000", 17000), (2, "boss.full", 25000), (3, "zap8000", 17000), (3, "boss.fall", 0) }, seen);
        Assert.True(boss.IsDefeated);
        Assert.Equal(3, events.OfType<DuelEvent.DuelOver>().Single().Outcome.Rounds);

        // Control: 7,000 in round 1 is not enough; with 7,000 more in round 2 (14,000 since) he heals at the end of round 2. A heal of his own does not count back.
        var w2 = new Combatant("w", "fire", 5000);
        var boss2 = Boss(25000, lost with { });
        var ends = new List<int>();
        W3Kit.Go(new DuelState(new List<Combatant> { w2 }, new List<Combatant> { boss2 }),
            new Dictionary<Combatant, IDuelController> { [w2] = new W3Kit.Old(DuelAction.Cast(Zap(7000), boss2), DuelAction.Cast(Zap(7000), boss2)), [boss2] = new W3Kit.Old() },
            2, DuelFormat.PvE, 0, new[] { 0.0, 0.0 }, e => { if (e is DuelEvent.RoundStarted { Round: 2 }) ends.Add(boss2.Health); });
        Assert.Equal(new[] { 18000 }, ends);
        Assert.Equal(25000, boss2.Health);

        // The count starts again after he heals: 8,000 then 1,000 is one heal, not two.
        var w3 = new Combatant("w", "fire", 5000);
        var boss3 = Boss(25000, lost with { });
        W3Kit.Go(new DuelState(new List<Combatant> { w3 }, new List<Combatant> { boss3 }),
            new Dictionary<Combatant, IDuelController> { [w3] = new W3Kit.Old(DuelAction.Cast(Zap(8000), boss3), DuelAction.Cast(Zap(1000), boss3)), [boss3] = new W3Kit.Old() },
            2, DuelFormat.PvE, 0, new[] { 0.0, 0.0 });
        Assert.Equal(24000, boss3.Health);
    }

    [Fact]
    public void One_wizard_alone_does_not_set_off_a_cheat_for_two_or_more()
    {
        Cheat Two() => new() { When = CheatWhen.RoundStart, MinEnemies = 2, Spells = new[] { Zap(10) }, On = CheatOn.Enemies };
        var alone = new Combatant("w", "fire", 5000);
        Go(new[] { alone }, Boss(5000, Two()), new Dictionary<Combatant, IDuelController>(), 1);
        Assert.Equal(5000, alone.Health);

        // Control: two wizards, and it goes off on both.
        var (a, b) = (new Combatant("a", "fire", 5000), new Combatant("b", "fire", 5000));
        Go(new[] { a, b }, Boss(5000, Two()), new Dictionary<Combatant, IDuelController>(), 1);
        Assert.Equal((4990, 4990), (a.Health, b.Health));

        // Two wizards, one of them knocked out by the boss in round 1: at the end of the round one stands against it, so it does not go off.
        var (c, d) = (new Combatant("c", "fire", 5000), new Combatant("d", "fire", 5000));
        var late = Boss(5000, new Cheat { When = CheatWhen.RoundEnd, MinEnemies = 2, Spells = new[] { Zap(10) }, On = CheatOn.Enemies });
        Go(new[] { c, d }, late, new Dictionary<Combatant, IDuelController> { [late] = new W3Kit.Old(DuelAction.Cast(W3Kit.Kill, d)) }, 1, 0.0);
        Assert.True(d.IsDefeated);
        Assert.Equal(5000, c.Health);
    }

    private static readonly ShapeKind Frog = new("shape.frog", "Frog", "life", 900, new[] { W3Kit.Hit });
    private static readonly ShapeKind Bunny = new("shape.bunny", "Bunny", "death", 800, new[] { W3Kit.Hit });
    private static readonly ShapeKind Wombat = new("shape.wombat", "Wombat", "myth", 1100, new[] { W3Kit.Hit });

    [Fact]
    public void Each_of_two_wizards_gets_a_rolled_shape_and_no_pips()
    {
        var cute = Cheat("boss.cute", TargetMode.AllEnemies, new RandomShapeEffect(new[] { Frog, Bunny, Wombat }, 99), new LosePipsEffect());
        var (a, b) = (new Combatant("a", "fire", 5000, startingPips: 2, startingPowerPips: 1), new Combatant("b", "ice", 5000, startingPips: 3));
        // Two rolls, one for each wizard in order: 0.5 x 3 = 1 (Bunny), 0.9 x 3 = 2 (Wombat).
        Go(new[] { a, b }, Boss(50000, new Cheat { When = CheatWhen.RoundStart, Spells = new[] { cute }, On = CheatOn.Enemies }),
            new Dictionary<Combatant, IDuelController>(), 1, 0.5, 0.9);
        Assert.Equal(("shape.bunny", "shape.wombat"), (a.Shape!.Kind.Id, b.Shape!.Kind.Id));
        Assert.Equal(("death", "fire", "myth", "ice"), (a.SchoolId, a.OwnSchoolId, b.SchoolId, b.OwnSchoolId));
        Assert.Equal((0, 0), (a.Pips.Count, b.Pips.Count));
        Assert.Equal((800, 1100), (a.MaxHealth, b.MaxHealth));

        // Control: without the lost pips they keep theirs (and the round's): 2 + 1 power + 1 and 3 + 1.
        var plain = Cheat("boss.plain", TargetMode.AllEnemies, new RandomShapeEffect(new[] { Frog, Bunny, Wombat }, 99));
        var (c, d) = (new Combatant("c", "fire", 5000, startingPips: 2, startingPowerPips: 1), new Combatant("d", "ice", 5000, startingPips: 3));
        Go(new[] { c, d }, Boss(50000, new Cheat { When = CheatWhen.RoundStart, Spells = new[] { plain }, On = CheatOn.Enemies }),
            new Dictionary<Combatant, IDuelController>(), 1, 0.0, 0.0);
        Assert.Equal((4, 4), (c.Pips.Count, d.Pips.Count));
        Assert.Equal(("shape.frog", "shape.frog"), (c.Shape!.Kind.Id, d.Shape!.Kind.Id));

        // A wizard who is one of them already becomes another one: the roll is over the two others (0.5 x 2 = 1: Wombat, not Bunny again).
        var again = new Cheat { When = CheatWhen.RoundStart, Every = 1, Spells = new[] { cute }, On = CheatOn.Enemies };
        var e = new Combatant("e", "fire", 5000);
        Go(new[] { e }, Boss(50000, again), new Dictionary<Combatant, IDuelController>(), 2, 0.5, 0.5);
        Assert.Equal("shape.wombat", e.Shape!.Kind.Id);

        // One kind only: no roll.
        var f = new Combatant("f", "fire", 5000);
        Go(new[] { f }, Boss(50000, new Cheat { When = CheatWhen.RoundStart, Spells = new[] { Cheat("boss.one", TargetMode.AllEnemies, new RandomShapeEffect(new[] { Frog }, 3)) }, On = CheatOn.Enemies }),
            new Dictionary<Combatant, IDuelController>(), 1);
        Assert.Equal(("shape.frog", 3), (f.Shape!.Kind.Id, f.Shape.RoundsLeft));
    }

    [Fact]
    public void The_counted_cheat_gives_its_card_once_when_the_card_was_cast_as_often_as_there_are_wizards()
    {
        var snack = W3Kit.Skill("snack");
        var free = W3Kit.Skill("break-free");
        var give = Cheat("boss.give", TargetMode.AllEnemies, new GiveCardEffect("break-free") { Card = free });
        var counted = new Cheat { When = CheatWhen.Counted, SpellId = "snack", CountPerWizard = 1, Spells = new[] { give }, On = CheatOn.Enemies };
        var a = W3Kit.Wizard(W3Kit.Piles(new[] { snack, snack, W3Kit.Skill("x") }), "a");
        var b = W3Kit.Wizard(W3Kit.Piles(new[] { snack, W3Kit.Skill("y") }), "b");
        int afterFirst = -1;
        var boss = Boss(50000, counted);
        var events = W3Kit.Go(new DuelState(new List<Combatant> { a, b }, new List<Combatant> { boss }),
            new Dictionary<Combatant, IDuelController>
            {
                [a] = new W3Kit.Play(W3Kit.Cast("snack"), W3Kit.Cast("snack")),
                [b] = new W3Kit.Play(W3Kit.Pass, W3Kit.Cast("snack")),
                [boss] = new W3Kit.Old(),
            },
            2, DuelFormat.PvE, 0, new[] { 0.0, 0.0, 0.0 },
            e => { if (e is DuelEvent.RoundStarted { Round: 2 }) afterFirst = a.Cards!.Hand.Count(c => c.Spell.Id == "break-free"); });
        Assert.Equal(0, afterFirst);                                      // round 1: one snack, two wizards
        Assert.Equal(1, a.Cards!.Hand.Count(c => c.Spell.Id == "break-free"));     // round 2: the second snack gives it to both
        Assert.Equal(1, b.Cards!.Hand.Count(c => c.Spell.Id == "break-free"));
        Assert.Single(events.OfType<DuelEvent.SpellCast>(), c => c.Cheat is not null);
    }

    [Fact]
    public void A_prism_and_a_weakness_set_off_their_cheats_and_nothing_else_does()
    {
        var prism = new Spell("prism", "prism", "balance", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new PrismEffect("fire", "ice") });
        var weak = new Spell("weak", "weak", "death", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new WeaknessEffect(0.25) });
        var trap = new Spell("trap", "trap", "fire", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new TrapEffect(0.25) });
        int Answered(Spell cast)
        {
            var w = new Combatant("w", "fire", 5000);
            var boss = Boss(5000, new Cheat { When = CheatWhen.Casts, Kind = CheatKind.Prism, Spells = new[] { Zap(10) }, On = CheatOn.Caster },
                                  new Cheat { When = CheatWhen.Casts, Kind = CheatKind.Weakness, Spells = new[] { Zap(20) }, On = CheatOn.Caster });
            Go(new[] { w }, boss, new Dictionary<Combatant, IDuelController> { [w] = new W3Kit.Old(DuelAction.Cast(cast, boss)) }, 1, 0.0);
            return 5000 - w.Health;
        }
        Assert.Equal((10, 15, 0), (Answered(prism), Answered(weak), Answered(trap)));     // the answer to the weakness is 20 with the -25% it just got
    }

    [Fact]
    public void A_need_counts_the_hanging_effects_of_a_school_on_the_whole_board()
    {
        var fireBlade = new Spell("fb", "fb", "fire", 0, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new BladeEffect(0.25, new[] { "fire" }) });
        var iceBlade = new Spell("ib", "ib", "ice", 0, 1.0, TargetMode.SelfOrAlly, new SpellEffect[] { new BladeEffect(0.25, new[] { "ice" }) });
        var scion = new Spell("scion", "scion", "storm", 0, 1.0, TargetMode.SingleEnemy, new SpellEffect[] { new DamageEffect(10) })
        {
            Better = new Better(new[] { new Need(Thing.Hanging, 2) { School = "fire", Taking = Taking.Nothing } }, new SpellEffect[] { new DamageEffect(500) }),
        };
        int Hit(Spell bossLays)
        {
            var w = new Combatant("w", "storm", 5000);
            var boss = Boss(5000);
            Go(new[] { w }, boss, new Dictionary<Combatant, IDuelController>
            {
                [w] = new W3Kit.Old(DuelAction.Cast(fireBlade, w), DuelAction.Cast(scion, boss)),
                [boss] = new W3Kit.Old(DuelAction.Cast(bossLays, boss)),
            }, 2, 0.0, 0.0, 0.0);
            return 5000 - boss.Health;
        }
        Assert.Equal(500, Hit(fireBlade));        // a fire blade on each side: two on the board (the storm hit uses neither: they are fire)
        Assert.Equal(10, Hit(iceBlade));          // control: one fire blade and one of ice
    }

    // ---- the card file: read, checked, written back ----

    private const string BossSpells = """
        { "id": "boss.cap", "name": "Cap", "school": "fire", "pipCost": 0, "accuracy": 1.0, "targetMode": "self", "effects": [{ "type": "global", "modifiers": [], "hitCap": 7999 }] },
        { "id": "boss.cute", "name": "Cute", "school": "fire", "pipCost": 0, "accuracy": 1.0, "targetMode": "allEnemies", "effects": [{ "type": "randomShape", "shapes": ["shape.a", "shape.b"], "rounds": 99 }, { "type": "losePips" }] },
        { "id": "boss.give", "name": "Give", "school": "fire", "pipCost": 0, "accuracy": 1.0, "targetMode": "allEnemies", "effects": [{ "type": "giveCard", "spell": "boss.cap" }] },
        { "id": "boss.scion", "name": "Scion", "school": "fire", "pipCost": 0, "accuracy": 1.0, "targetMode": "singleEnemy", "effects": [{ "type": "damage", "amount": 10 }],
          "better": { "needs": [{ "what": "hanging:ice", "count": 3, "take": "nothing" }], "effects": [{ "type": "damage", "amount": 500 }] } }
        """;

    private const string Shapes = """
        { "id": "shape.a", "name": "A", "school": "fire", "maxHealth": 900, "cards": [{ "spell": "fire.zap", "copies": 2 }] },
        { "id": "shape.b", "name": "B", "school": "ice", "maxHealth": 700, "cards": [{ "spell": "ice.mend", "copies": 2 }] }
        """;

    private const string NewCheats = """
        { "when": "lost", "amount": 7750, "casts": ["boss.cap"] },
        { "when": "counted", "spell": "fire.zap", "countPerWizard": 2, "casts": ["boss.give"], "on": "caster" },
        { "when": "casts", "kind": "prism", "minEnemies": 2, "casts": ["boss.cute"], "on": "caster" },
        { "when": "casts", "kind": "weakness", "casts": ["boss.scion"], "on": "caster" }
        """;

    /// <summary>The good pack of the character tests with these cheats on its first character, these boss spells and these shapes.</summary>
    private static string Pack(string cheats = NewCheats, string bossSpells = BossSpells, string shapes = Shapes)
    {
        const string boss = "\"id\": \"char.full\"";
        string json = ContentPackCharacterEncounterTests.Good.Replace(boss, boss + ", \"cheats\": [" + cheats + "]");
        int end = json.LastIndexOf('}');
        return json[..end].TrimEnd() + ", \"bossSpells\": [" + bossSpells + "], \"shapes\": [" + shapes + "] }";
    }

    [Fact]
    public void Each_new_field_is_read_and_written_back_the_same()
    {
        var pack = ContentPackLoader.Load(Pack());
        var c = pack.Characters.Single(x => x.Id == "char.full").Build.Cheats;
        Assert.Equal((CheatWhen.Lost, 7750), (c[0].When, c[0].Amount));
        Assert.Equal((CheatWhen.Counted, "fire.zap", 2, CheatOn.Caster), (c[1].When, c[1].SpellId, c[1].CountPerWizard, c[1].On));
        Assert.Equal((CheatKind.Prism, 2, 0), (c[2].Kind, c[2].MinEnemies, c[0].MinEnemies));
        Assert.Equal((CheatKind.Weakness, 1), (c[3].Kind, c[3].CountPerWizard));

        Spell Boss(string id) => pack.BossSpells.Single(s => s.Id == id);
        Assert.Equal(7999, Assert.IsType<GlobalEffect>(Boss("boss.cap").Effects[0]).HitCap);
        var shape = Assert.IsType<RandomShapeEffect>(Boss("boss.cute").Effects[0]);
        Assert.Equal((99, "900 700", "fire.zap"), (shape.Rounds, string.Join(" ", shape.Of.Select(k => k.MaxHealth)), shape.Of[0].Cards[0].Id));   // the real shapes
        Assert.IsType<LosePipsEffect>(Boss("boss.cute").Effects[1]);
        var give = Assert.IsType<GiveCardEffect>(Boss("boss.give").Effects[0]);
        Assert.Equal(("boss.cap", "boss.cap"), (give.SpellId, give.Card!.Id));
        var need = Assert.Single(Boss("boss.scion").Better!.Needs);
        Assert.Equal((Thing.Hanging, "ice", 3, Taking.Nothing), (need.What, need.School, need.Count, need.Taking));

        string written = ContentPackWriter.Serialize(pack);
        Assert.Contains("\"hanging:ice\"", written);
        var back = ContentPackLoader.Load(written);
        ContentPackStructuralAssert.AssertEqual(pack, back);
        foreach (var id in new[] { "boss.cap", "boss.cute", "boss.give", "boss.scion" })
        {
            var (x, y) = (Boss(id), back.BossSpells.Single(s => s.Id == id));
            Assert.Equal(x.Effects.Count, y.Effects.Count);
            for (int i = 0; i < x.Effects.Count; i++) ContentPackParityTests.AssertEffectEqual(x.Effects[i], y.Effects[i]);
            Assert.Equal(x.Better?.Needs, y.Better?.Needs);
        }

        // Control: the comparer sees a changed amount, and a changed cap.
        Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(pack, ContentPackLoader.Load(Pack(NewCheats.Replace("7750", "7751")))));
        var other = ContentPackLoader.Load(Pack(bossSpells: BossSpells.Replace("7999", "8000")));
        Assert.ThrowsAny<Exception>(() => ContentPackParityTests.AssertEffectEqual(Boss("boss.cap").Effects[0], other.BossSpells.Single(s => s.Id == "boss.cap").Effects[0]));
    }

    [Theory]
    [InlineData("""{ "when": "lost", "casts": ["boss.cap"] }""", "a lost cheat needs an amount of 1 or more")]
    [InlineData("""{ "when": "lost", "amount": 0, "casts": ["boss.cap"] }""", "a lost cheat needs an amount of 1 or more")]
    [InlineData("""{ "when": "roundStart", "amount": 100, "casts": ["boss.cap"] }""", "amount goes with a lost cheat")]
    [InlineData("""{ "when": "counted", "countPerWizard": 0, "casts": ["boss.cap"] }""", "countPerWizard must be >= 1")]
    [InlineData("""{ "when": "casts", "countPerWizard": 2, "casts": ["boss.cap"] }""", "countPerWizard goes with a counted cheat")]
    [InlineData("""{ "when": "roundStart", "minEnemies": 0, "casts": ["boss.cap"] }""", "minEnemies must be >= 1")]
    [InlineData("""{ "when": "casts", "kind": "prisms", "casts": ["boss.cap"] }""", "unknown kind 'prisms'")]
    [InlineData("""{ "when": "counting", "casts": ["boss.cap"] }""", "unknown when 'counting'")]
    public void A_wrong_new_cheat_is_refused_with_what_is_wrong(string cheat, string error)
    {
        var e = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(cheat)));
        Assert.Contains(e.Errors, x => x.Contains(error, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("\"spell\": \"boss.cap\"", "\"spell\": \"boss.nothing\"", "giveCard names the unknown spell 'boss.nothing'")]
    [InlineData("\"shapes\": [\"shape.a\", \"shape.b\"]", "\"shapes\": [\"shape.a\", \"shape.z\"]", "unknown shape 'shape.z'")]
    [InlineData("\"shapes\": [\"shape.a\", \"shape.b\"]", "\"shapes\": []", "shapes must name at least one shape")]
    [InlineData("\"hitCap\": 7999", "\"hitCap\": 0", "hitCap must be >= 1")]
    [InlineData("\"modifiers\": [], \"hitCap\": 7999", "\"modifiers\": []", "modifiers must have at least one entry")]
    [InlineData("{ \"type\": \"damage\", \"amount\": 10 }", "{ \"type\": \"damage\", \"amount\": 10, \"hitCap\": 5 }", "field 'hitCap' is not valid for effect type 'damage'")]
    [InlineData("{ \"type\": \"losePips\" }", "{ \"type\": \"losePips\", \"count\": 2 }", "field 'count' is not valid for effect type 'losePips'")]
    [InlineData("\"hanging:ice\"", "\"hanging:moon\"", "counts the hanging effects of the unknown school 'moon'")]
    [InlineData("\"hanging:ice\"", "\"hanging\"", "unknown what 'hanging'")]
    [InlineData(", \"take\": \"nothing\"", "", "hanging effects are only counted")]
    [InlineData(", \"take\": \"nothing\"", ", \"take\": \"nothing\", \"on\": \"caster\"", "hanging effects are counted on everybody")]
    public void A_wrong_new_effect_is_refused_with_what_is_wrong(string good, string bad, string error)
    {
        Assert.Contains(good, BossSpells);
        var e = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(bossSpells: BossSpells.Replace(good, bad))));
        Assert.Contains(e.Errors, x => x.Contains(error, StringComparison.Ordinal));
    }

    // ---- task 5.4: the last four cheat fields and the break-shape card ----

    private const string Cheats54 = """
        { "when": "counted", "spells": ["fire.zap", "ice.mend"], "casts": ["boss.give"], "on": "enemies" },
        { "when": "casts", "kind": "blade", "oneOf": true, "casts": ["boss.cap", "boss.free"], "on": "caster" },
        { "when": "roundEnd", "fromCounted": true, "round": 5, "every": 5, "casts": ["boss.cap"] },
        { "when": "roundStart", "round": 4, "every": 4, "standIn": 2, "casts": ["boss.cap"], "on": "enemies" }
        """;

    private const string Free = """, { "id": "boss.free", "name": "Free", "school": "fire", "pipCost": 0, "accuracy": 1.0, "targetMode": "self", "effects": [{ "type": "breakShape" }] }""";

    [Fact]
    public void The_fields_of_task_5_4_and_breakShape_are_read_and_written_back_the_same()
    {
        var pack = ContentPackLoader.Load(Pack(Cheats54, BossSpells + Free));
        var c = pack.Characters.Single(x => x.Id == "char.full").Build.Cheats;
        Assert.Equal(new[] { "fire.zap", "ice.mend" }, c[0].SpellIds);
        Assert.Equal((true, false, 0), (c[1].OneOf, c[0].OneOf, c[1].StandIn));
        Assert.Equal((true, 5, 5, false), (c[2].FromCounted, c[2].Round, c[2].Every, c[3].FromCounted));
        Assert.Equal((2, (IReadOnlyList<string>?)null), (c[3].StandIn, c[3].SpellIds));
        Assert.IsType<BreakShapeEffect>(pack.BossSpells.Single(s => s.Id == "boss.free").Effects[0]);
        var back = ContentPackLoader.Load(ContentPackWriter.Serialize(pack));
        ContentPackStructuralAssert.AssertEqual(pack, back);
        Assert.IsType<BreakShapeEffect>(back.BossSpells.Single(s => s.Id == "boss.free").Effects[0]);
        // Control: the comparer sees each of them changed.
        foreach (var (good, bad) in new[] { ("\"ice.mend\"]", "\"ice.zap\"]"), ("\"oneOf\": true, ", ""), ("\"fromCounted\": true, ", ""), ("\"standIn\": 2", "\"standIn\": 3") })
            Assert.ThrowsAny<Exception>(() => ContentPackStructuralAssert.AssertEqual(pack, ContentPackLoader.Load(Pack(Cheats54.Replace(good, bad), BossSpells + Free))));
    }

    [Theory]
    [InlineData("""{ "when": "roundStart", "spells": ["fire.zap"], "casts": ["boss.cap"] }""", "spells goes with a casts or counted cheat")]
    [InlineData("""{ "when": "counted", "spells": [], "casts": ["boss.cap"] }""", "spells must list spell ids")]
    [InlineData("""{ "when": "casts", "fromCounted": true, "casts": ["boss.cap"] }""", "fromCounted goes with a roundStart or roundEnd cheat")]
    [InlineData("""{ "when": "casts", "oneOf": true, "casts": ["boss.cap"] }""", "oneOf needs two spells or more in casts")]
    [InlineData("""{ "when": "roundStart", "standIn": 0, "casts": ["boss.cap"] }""", "standIn must be >= 1")]
    public void A_wrong_field_of_task_5_4_is_refused_with_what_is_wrong(string cheat, string error)
    {
        var e = Assert.Throws<ContentValidationException>(() => ContentPackLoader.Load(Pack(cheat)));
        Assert.Contains(e.Errors, x => x.Contains(error, StringComparison.Ordinal));
    }

    [Fact]
    public void Break_shape_ends_a_shape_at_once_and_does_nothing_without_one()
    {
        var free = Cheat("free", TargetMode.AllEnemies, new BreakShapeEffect());
        var shape = Cheat("frog", TargetMode.AllEnemies, new RandomShapeEffect(new[] { Frog }, 99));
        Cheat Shape() => new() { When = CheatWhen.RoundStart, Spells = new[] { shape }, On = CheatOn.Enemies };
        Cheat Free() => new() { When = CheatWhen.RoundEnd, Spells = new[] { free }, On = CheatOn.Enemies };
        // The frog comes at the start of round 1 (one kind: no roll), the card that breaks it at its end.
        var w = new Combatant("w", "fire", 5000);
        var events = Go(new[] { w }, Boss(50000, Shape(), Free()), new Dictionary<Combatant, IDuelController>(), 1);
        Assert.Null(w.Shape);
        Assert.Equal(("fire", 5000, 5000), (w.SchoolId, w.MaxHealth, w.Health));
        Assert.Single(events.OfType<DuelEvent.ShapeEnded>());
        // Control: without a shape it does nothing and nothing is said.
        var w2 = new Combatant("w", "fire", 5000);
        Assert.Empty(Go(new[] { w2 }, Boss(50000, Free()), new Dictionary<Combatant, IDuelController>(), 1).OfType<DuelEvent.ShapeEnded>());
        // Control: without it the frog stays.
        var w3 = new Combatant("w", "fire", 5000);
        Go(new[] { w3 }, Boss(50000, Shape()), new Dictionary<Combatant, IDuelController>(), 1);
        Assert.Equal("shape.frog", w3.Shape!.Kind.Id);
    }

    [Fact]
    public void One_of_rolls_one_spell_and_a_self_one_lands_on_the_boss()
    {
        var hitYou = Zap(10);
        var healMe = Cheat("heal-me", TargetMode.Self, new HealEffect(100));
        Cheat Answer() => new() { When = CheatWhen.Casts, OneOf = true, Spells = new[] { hitYou, healMe }, On = CheatOn.Caster };
        (int, int) Run(double roll)
        {
            var w = new Combatant("w", "fire", 5000);
            var boss = Boss(5000, Answer());
            Go(new[] { w }, boss, new Dictionary<Combatant, IDuelController> { [w] = new W3Kit.Old(DuelAction.Cast(Zap(500), boss)) }, 1, 0.0, roll);
            return (w.Health, boss.Health);
        }
        Assert.Equal((4990, 4500), Run(0.0));          // 0.0 x 2 = the first: the wizard is hit
        Assert.Equal((5000, 4600), Run(0.99));         // the second, for self: the boss heals
    }

    [Fact]
    public void A_stand_in_goes_off_only_when_no_teammate_with_a_lower_number_stands()
    {
        var drop = Zap(10);
        Cheat Spider(int n) => new() { When = CheatWhen.RoundStart, Round = 2, StandIn = n, Spells = new[] { drop }, On = CheatOn.Enemies };
        (int, string) Hits(bool firstDown)
        {
            var w = new Combatant("w", "fire", 5000);
            var (one, two) = (new Combatant("one", "ice", 100) { Cheats = new[] { Spider(1) } }, new Combatant("two", "death", 100) { Cheats = new[] { Spider(2) } });
            // Round 1: the wizard knocks number 1 out (accuracy 0.0), or does nothing. Round 2: the spider.
            var who = new Dictionary<Combatant, IDuelController> { [w] = new W3Kit.Old(firstDown ? new[] { DuelAction.Cast(W3Kit.Kill, one) } : Array.Empty<DuelAction>()), [one] = new W3Kit.Old(), [two] = new W3Kit.Old() };
            var events = W3Kit.Go(new DuelState(new List<Combatant> { w }, new List<Combatant> { one, two }), who, 2, DuelFormat.PvE, 0, firstDown ? new[] { 0.0 } : Array.Empty<double>());
            return (5000 - w.Health, events.OfType<DuelEvent.SpellCast>().Single(e => e.Cheat is not null).Result.Caster.Name);
        }
        Assert.Equal((10, "one"), Hits(false));      // both stand: only number 1 (without the rule both would: 20)
        Assert.Equal((10, "two"), Hits(true));       // number 1 down: number 2
    }
}
