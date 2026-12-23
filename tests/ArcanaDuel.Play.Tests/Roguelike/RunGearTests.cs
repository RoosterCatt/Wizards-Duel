using System.Security.Cryptography;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// C7 W3: gear in a run. Worn gear reaches the duels of a run, a floor-2 start wears a plain universal level 50 set, the bazaar, a chest and a dungeon offer gear at or
/// below the level band, and the item cards of worn gear are extra cards of the deck (uncounted, stacking, never enchanted). Every expected number is worked out by hand
/// from the gear data (content/starter-pack.json, W2) or from the rule's own arithmetic, not read back from the code under test; each rule has a control that fails
/// when the rule breaks.
/// </summary>
public class RunGearTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    /// <summary>The same duel with the enemies at all of their health, as before the help for small parties (user 2026-12-22, SmallPartyHelpTests).</summary>
    private static RunDuelPlan Full(RunDuelPlan duel) => duel with { Plan = duel.Plan with { SideB = duel.Plan.SideB.Select(s => s with { HealthPercent = 100 }).ToArray() } };

    private static Run RunOf(string school, int level, int seed = 77, int health = 400, int arc = 1, params string[] worn) =>
        Fx.RunOf(school, level, health: health, seed: seed, arc: arc) with { GearWorn = worn };

    /// <summary>[E4b/E4c] The flat gear ids a bazaar sells (row1, then row2, then discount) — the view the stock's flat <c>Gear</c> list exposes.</summary>
    private static IReadOnlyList<string> BazGearIds(Run run, MapNode node, int rerolls)
    {
        var g = RunGear.BazaarGear(run, node, Pack, rerolls);
        return g.Row1.Concat(g.Row2).Concat(g.Discount.Select(d => d.Id)).ToArray();
    }

    private static Gear G(string id, string slot, string school, bool schoolOnly, int level) =>
        new(id, id) { Slot = slot, School = school, SchoolOnly = schoolOnly, Level = level };

    private sealed class Rolls(params double[] values) : IRandom
    {
        private readonly Queue<double> _values = new(values);
        public double NextDouble() => _values.Dequeue();
    }

    /// <summary>A controller that never plays a card: it looks at the first hand and passes.</summary>
    private sealed class Peek : IDuelController
    {
        public IReadOnlyList<Card>? Hand;
        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            Hand ??= actor.Cards!.Hand.ToArray();
            return DuelAction.Pass;
        }
    }

    // ---- 1. gear into duels ----

    [Fact]
    public void AHatWithMaxHealth38_RaisesTheSeatsMaxHealthBy38()
    {
        // gear.scuffed-frost-cap: ice hat, level 5, maxHealth 38 (content/starter-pack.json). The wizard's own health is the level's (WizardLevels.Exact).
        int own = WizardLevels.Exact("ice", 5).Health;
        var plan = new DuelPlan(DuelFormat.PvE, 11, new[] { new SeatPlan("ice", "") { Level = 5, GearIds = new[] { "gear.scuffed-frost-cap" } } }, new[] { new SeatPlan("fire") });
        var worn = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new Peek());
        Assert.Equal(own + 38, worn.State.TeamA[0].MaxHealth);
        Assert.Equal(own + 38, worn.State.TeamA[0].Health);          // no wound carried: full

        // CONTROL: the same seat without gear has only the level's health (and an empty list is the same as none).
        foreach (IReadOnlyList<string>? none in new IReadOnlyList<string>?[] { null, Array.Empty<string>() })
        {
            var bare = DuelSetup.Build(Pack, plan with { SideA = new[] { plan.SideA[0] with { GearIds = none } } }, new Seat(0, 0), _ => new Peek());
            Assert.Equal(own, bare.State.TeamA[0].MaxHealth);
        }
    }

    [Fact]
    public void GearOnTheSyntheticSeatToo_AndAnUnknownIdIsLoud()
    {
        // The synthesised fallback wizard (a school with no level 50 character) also wears gear: here the plain path with a stat-free school list still builds a worn seat.
        var plan = new DuelPlan(DuelFormat.PvE, 5, new[] { new SeatPlan("fire", "") { Level = 5, GearIds = new[] { "gear.scuffed-frost-cap" } } }, new[] { new SeatPlan("ice") });
        Assert.Equal(WizardLevels.Exact("fire", 5).Health + 38, DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new Peek()).State.TeamA[0].MaxHealth);
        var bad = plan with { SideA = new[] { plan.SideA[0] with { GearIds = new[] { "gear.no-such-thing" } } } };
        Assert.Throws<KeyNotFoundException>(() => DuelSetup.Build(Pack, bad, new Seat(0, 0), _ => new Peek()));
    }

    [Fact]
    public void ACharacterSeatKeepsItsOwnGear_TheSeatsGearIdsDoNotTouchIt()
    {
        var def = Pack.Characters.First(c => c.Roguelike is not null);
        var plain = new DuelPlan(DuelFormat.PvE, 3, new[] { new SeatPlan("fire", "") }, new[] { new SeatPlan(def.Build.SchoolId) { Character = def.Id } });
        var withIds = plain with { SideB = new[] { plain.SideB[0] with { GearIds = new[] { "gear.scuffed-frost-cap" } } } };
        var a = DuelSetup.Build(Pack, plain, new Seat(0, 0), _ => new Peek()).State.TeamB[0];
        var b = DuelSetup.Build(Pack, withIds, new Seat(0, 0), _ => new Peek()).State.TeamB[0];
        Assert.Equal(def.Build.BaseMaxHealth, a.MaxHealth);              // CONTROL: the character is as authored...
        Assert.Equal(a.MaxHealth, b.MaxHealth);                          // ...and the 38 is NOT added on top of it
    }

    [Fact]
    public void TheWornGearReachesEveryDuelOfARun_AndOnlyThePlayersSeat_ExceptInPvP()
    {
        string[] worn = { "gear.scuffed-frost-cap", "gear.grand-plain-stick" };
        var run = RunOf("ice", 47, worn: worn);
        var bare = RunOf("ice", 47);
        var node = Fx.Node(40, EventKind.Duel, 5);
        var qm = Fx.Node(40, EventKind.Mystery, 7);
        var plans = new List<(string Name, RunDuelPlan Worn, RunDuelPlan Bare)>
        {
            ("regular", RunDuels.Duel(run, node, Pack), RunDuels.Duel(bare, node, Pack)),
            ("pvp", RunDuels.Duel(run, Fx.Node(40, EventKind.PvPDuel, 6), Pack), RunDuels.Duel(bare, Fx.Node(40, EventKind.PvPDuel, 6), Pack)),
            ("boss", RunDuels.Duel(run, Fx.Node(45, EventKind.Boss, 40), Pack), RunDuels.Duel(bare, Fx.Node(45, EventKind.Boss, 40), Pack)),
            ("team", RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 }), RunDuels.ForMystery(bare, qm, Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 })),
            ("ambush", RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 2 }), RunDuels.ForMystery(bare, qm, Pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 2 })),
            ("mystery pvp", RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = 30 }), RunDuels.ForMystery(bare, qm, Pack, new MysteryOutcome(MysteryKind.PvP) { WizardLevel = 30 })),
            ("miniboss", RunDuels.ForMystery(run, qm, Pack, new MysteryOutcome(MysteryKind.Miniboss)), RunDuels.ForMystery(bare, qm, Pack, new MysteryOutcome(MysteryKind.Miniboss))),
        };
        var dn = Fx.Node(40, EventKind.Dungeon, 9);
        var wornFights = RunEvents.DungeonFights(run, dn, Pack);
        var bareFights = RunEvents.DungeonFights(bare, dn, Pack);
        for (int i = 0; i < 3; i++) plans.Add(($"dungeon {i}", wornFights[i].Duel, bareFights[i].Duel));

        foreach (var (name, w, b) in plans)
        {
            Assert.True(worn.SequenceEqual(w.Plan.SideA[0].GearIds!), name);            // the player's seat wears it
            Assert.All(w.Plan.SideA.Skip(1), s => Assert.Null(s.GearIds));                // nobody else does,
            Assert.All(w.Plan.SideB, s => Assert.InRange(s.GearIds?.Count ?? 0, w.Plan.Format == DuelFormat.PvE ? 0 : worn.Length - 2, w.Plan.Format == DuelFormat.PvE ? 0 : worn.Length + 2));     // but the wizard of a PvP fight: about as many (user 2026-12-23, RivalsAndMinibossTests)
            Assert.Null(b.Plan.SideA[0].GearIds);                                        // CONTROL: no gear worn, no ids
            Assert.Equal(b.Plan.Seed, w.Plan.Seed);                                      // and nothing else of the plan moves
            Assert.Equal(b.EnemyElite, w.EnemyElite);
            // The enemy seats are the same, deck and all. A deck is compared by its cards: the plain wizards of a PvP event get a level-capped COPY of the card file's deck (P1 note 2),
            // and a Deck record holds its card lists by reference, so two equal decks of that kind are not the same object.
            Assert.Equal(b.Plan.SideB.Select(s => s with { Deck = null, GearIds = null }), w.Plan.SideB.Select(s => s with { Deck = null, GearIds = null }));
            Assert.Equal(b.Plan.SideB.Select(DeckKey), w.Plan.SideB.Select(DeckKey));
        }
    }

    private static string DeckKey(SeatPlan seat) => seat.Deck is not { } d ? ""
        : d.Id + ":" + string.Join(",", d.Cards.Select(c => $"{c.SpellId}x{c.Copies}")) + "/" + string.Join(",", d.SideCards.Select(c => $"{c.SpellId}x{c.Copies}"));

    // ---- the pinned control: a run duel with no gear rolls exactly as before ----

    private static (string Summary, string Hash) Digest(Run run, RunDuelPlan duel)
    {
        var built = DuelSetup.Build(Pack, duel.Plan, new Seat(0, 0), _ => new DuelistAiController(Array.Empty<Spell>()));
        var sb = new StringBuilder();
        string summary = "";
        var state = built.State;
        new DuelEngine(new SeededRandom(built.Plan.Seed)).Run(state, built.Controllers, maxRounds: 60, format: built.Plan.Format, startingTeam: built.StartingTeam, onEvent: e =>
        {
            sb.Append(e.GetType().Name);
            if (e is DuelEvent.SpellCast c)
                sb.Append($" {c.Result.Caster.Name} {c.Card?.Spell.Id} {c.Result.Outcome} d{c.Result.TotalDamage} h{c.Result.TotalHealing}+{c.Result.CasterHealing}");
            sb.Append(" |").Append(string.Join(",", state.TeamA.Concat(state.TeamB).Select(x => x.Health))).Append('\n');
            if (e is DuelEvent.DuelOver o)
                summary = $"{(o.Outcome.Winner is null ? "draw" : o.Outcome.Winner == state.TeamA ? "A" : "B")} r{o.Outcome.Rounds}";
        });
        return (summary, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16]);
    }

    private static IEnumerable<(string Name, Run Run, RunDuelPlan Duel)> NoGearDuels()
    {
        var run = Fx.RunOf("fire", 43, health: 501, seed: 1);
        yield return ("regular", run, RunDuels.Duel(run, Fx.Node(40, EventKind.Duel, 5), Pack));
        yield return ("dungeon elite", run, RunEvents.DungeonFights(run, Fx.Node(40, EventKind.Dungeon, 9), Pack)[1].Duel);
        yield return ("team", run, RunDuels.ForMystery(run, Fx.Node(40, EventKind.Mystery, 7), Pack, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 }));
        var storm = Fx.RunOf("storm", 20, health: 300, seed: 9);
        yield return ("pvp", storm, RunDuels.Duel(storm, Fx.Node(20, EventKind.PvPDuel, 4), Pack));
        var late = Fx.RunOf("life", 97, health: 900, seed: 5, arc: 2);
        yield return ("floor 2", late, RunDuels.Duel(late, Fx.Node(97, EventKind.Duel, 8), Pack));
    }

    private static RunDuelPlan Bare(RunDuelPlan duel) => duel with { Plan = duel.Plan with { SideB = duel.Plan.SideB.Select(s => s with { GearIds = null }).ToArray() } };

    [Fact]
    public void ARunDuelWithNoGear_RollsExactlyAsBefore()
    {
        // MEASURED on the code before C7 W3 (DuelSetup, CardPiles and DuelSession as HEAD had them, the rest of the working tree as W2 left it): five full run duels,
        // as a summary and a hash of every event with everybody's health after it. The same numbers come out with gear wired in and none worn.
        // RE-PINNED for U6 (regular and elite enemies lost their summon cards, so their decks and these three duels changed; "pvp" and "floor 2" did not): the same code
        // with the old pack gave the old hashes above this edit (3612678D71B7A5D8, 17E9792AE739CEC6, 7939656013DAFCFC), so only the pack moved them.
        // RE-PINNED for E1/U12 ("pvp" only): the "pvp" duel is a level-20 PvPDuel, now in the mid band (15-30), where the enemy count is a seeded 50/50. For this run (storm, seed 9,
        // arc 1, node 4) the roll gives ONE enemy instead of two, so the duel is now "B r2"/"3594A85B91944433" (was "B r3"/"010551EFEA231AD4"). PROVEN by A/B: forcing the mid band
        // back to two reproduced the old hash exactly, so only the enemy count moved it. Every other entry is a level outside 15-30 and is unchanged.
        // E7 (U24) RE-PINNED ("pvp" only): "B r2" is unchanged but the hash moved from 3594A85B91944433 to FFC7BD1924575ECB, because the PvP level filter now reads each card's website lane
        // (Spell.PvPLevel from card-lanes.json), which changes the PvP level filter in this level-20 duel. The other four duels did not move.
        // 0.8.4.4 task 5.1 RE-PINNED ("floor 2" only): arc 2 now has its own enemies, so this level-97 node seats two of them instead of plain wizards. PROVEN by A/B below:
        // the same node with the pack without its enemies still gives the old "B r7"/"54915F71BED384B5".
        // 2026-12-22: the health help of small parties is taken off here (Full). Without it every number below is the old one, so nothing but the enemies' health moved them.
        // 2026-12-23: the wizard of the "pvp" duel may wear up to two pieces against a player without gear (user). Taken off here (Bare), the number is the old one, so only its gear moved it.
        var late = Fx.RunOf("life", 97, health: 900, seed: 5, arc: 2);
        // 2026-12-22 RE-PINNED (this one only): a plain wizard here brings a minion, and minions now choose at the start of the round (user, DuelEngine.ResolvePvE). PROVEN by A/B: with that one
        // line off it is the old "B r7"/"54915F71BED384B5" again. The seven others have no minion and did not move.
        Assert.Equal(("B r7", "4CDEF81DEAD68135"), Digest(late, Full(RunDuels.Duel(late, Fx.Node(97, EventKind.Duel, 8), Fx.NoEnemyContent))));
        // 2026-12-20 RE-PINNED ("regular" and "team"; ruling item 6): their node is level 40, now one of arc 1's last rows, where Tin-Foil Knight sits too. PROVEN by A/B: the same
        // nodes with the Knight unmarked still give the old "A r8"/"B293E61DCF3A766B" and "A r6"/"273EF7A776E2C333".
        var run43 = Fx.RunOf("fire", 43, health: 501, seed: 1);
        var unmarked = Pack with { Characters = Pack.Characters.Select(c => c.Id == "rogue.tin-foil-knight" ? c with { Roguelike = c.Roguelike! with { LastRows = false } } : c).ToList() };
        Assert.Equal(("A r8", "B293E61DCF3A766B"), Digest(run43, Full(RunDuels.Duel(run43, Fx.Node(40, EventKind.Duel, 5), unmarked))));
        Assert.Equal(("A r6", "273EF7A776E2C333"), Digest(run43, Full(RunDuels.ForMystery(run43, Fx.Node(40, EventKind.Mystery, 7), unmarked, new MysteryOutcome(MysteryKind.Team) { TeamSize = 3 }))));
        var pinned = new[]
        {
            ("regular", "B r4", "753FD02276BB542D"), ("dungeon elite", "B r2", "D54E75723DCF01C1"), ("team", "B r21", "91C6A45081F2BE21"),
            ("pvp", "B r2", "FFC7BD1924575ECB"), ("floor 2", "B r9", "B348138DA8484A2D"),
        };
        var got = NoGearDuels().Select(d => (d.Name, Digest: Digest(d.Run, Bare(Full(d.Duel))))).ToArray();
        Assert.Equal(pinned.Select(p => p.Item1), got.Select(g => g.Name));
        Assert.Equal(pinned.Select(p => (p.Item2, p.Item3)), got.Select(g => g.Digest));
        // CONTROL: the digest sees a change (another seed of the same node is another duel).
        var other = Fx.RunOf("fire", 43, health: 501, seed: 2);
        Assert.NotEqual(got[0].Digest.Hash, Digest(other, Full(RunDuels.Duel(other, Fx.Node(40, EventKind.Duel, 5), Pack))).Hash);
    }

    [Fact]
    public void AnEmptyGearListIsTheSameDuelAsNone()
    {
        foreach (var (name, run, duel) in NoGearDuels())
        {
            var empty = duel.Plan with { SideA = duel.Plan.SideA.Select((s, i) => i == 0 ? s with { GearIds = Array.Empty<string>() } : s).ToArray() };
            Assert.Equal(Digest(run, duel), Digest(run, duel with { Plan = empty }));
        }
        // CONTROL: a wand (a power pip and five item cards) really does change the same duel.
        var (_, r, d) = NoGearDuels().First();
        var wand = d.Plan with { SideA = new[] { d.Plan.SideA[0] with { GearIds = new[] { "gear.grand-plain-stick" } } } };
        Assert.NotEqual(Digest(r, d).Hash, Digest(r, d with { Plan = wand }).Hash);
    }

    // ---- 2. the floor-2 start set ----

    [Fact]
    public void AFloor2Start_WearsTheUniversalLevel50Set_AFloor1StartWearsNothing()
    {
        var two = Runs.New(5, "fire", 2, Pack);
        // Hand-worked from the gear data: the first universal level 50 piece of each of the eight slots (the "plain" ones).
        Assert.Equal(new[]
        {
            "gear.grand-plain-helm", "gear.grand-plain-duster", "gear.grand-plain-wellies", "gear.grand-plain-stick",
            "gear.grand-plain-cleaver", "gear.grand-plain-token", "gear.grand-plain-washer", "gear.grand-plain-portfolio",
        }, two.GearWorn);
        Assert.Equal(Array.Empty<string>(), two.GearBag);
        var pieces = RunGear.Worn(two, Pack);
        Assert.All(pieces, g => Assert.True(!g.SchoolOnly && g.Level == 50 && g.School == "universal"));
        Assert.Equal(RunGear.Slots, pieces.Select(g => g.Slot));       // one per slot, in the slot order
        Assert.All(pieces, g => Assert.True(RunGear.CanWear(two, g)));    // and the level 50 wizard may wear every one

        // CONTROLS: a level 1 start, the floors with no data, and a start without a pack have no gear.
        Assert.Empty(Runs.New(5, "fire", 1, Pack).GearWorn);
        foreach (int floor in new[] { 3, 4, 5 }) Assert.Empty(Runs.New(5, "fire", floor, Pack).GearWorn);
        Assert.Empty(Runs.New(5, "fire", 2).GearWorn);
        Assert.Equal(RunGear.StartSet(Pack, 2), RunGear.StartSet(Pack, 2));      // deterministic: the same set every time, for every school
        foreach (var school in DuelSetup.Schools) Assert.Equal(two.GearWorn, Runs.New(9, school, 2, Pack).GearWorn);
    }

    [Fact]
    public void TheStartSetIsWornInTheFirstDuelOfFloor2()
    {
        var run = Runs.New(5, "ice", 2, Pack);
        var node = run.Map.Nodes.First(n => n.Row == 1 && n.Kind == EventKind.Duel);
        var plan = RunDuels.Duel(run, node, Pack);
        Assert.Equal(run.GearWorn, plan.Plan.SideA[0].GearIds);
        var player = DuelSetup.Build(Pack, plan.Plan, new Seat(0, 0), _ => new Peek()).State.TeamA[0];
        // Hand-worked: the level's own health + the plain cleaver (260) + the plain washer (260).
        Assert.Equal(WizardLevels.Exact("ice", 50).Health + 260 + 260, player.MaxHealth);
    }

    // ---- 5. the level band (one helper) ----

    [Fact]
    public void ThePoolIsTheBandOfTheEventLevel()
    {
        static int[] Levels(IReadOnlyList<Gear> pool) => pool.Select(g => g.Level).Distinct().Order().ToArray();
        Assert.Empty(RunGear.Pool(Pack, "fire", 1));                                              // no piece below level 5
        Assert.Empty(RunGear.Pool(Pack, "fire", 4));
        Assert.Equal(new[] { 5 }, Levels(RunGear.Pool(Pack, "fire", 5)));
        Assert.Equal(new[] { 5 }, Levels(RunGear.Pool(Pack, "fire", 9)));                         // band 0
        Assert.Equal(new[] { 10 }, Levels(RunGear.Pool(Pack, "fire", 12)));                       // band 10, nothing above 12
        Assert.Equal(new[] { 40, 45 }, Levels(RunGear.Pool(Pack, "fire", 47)));                   // band 40
        Assert.Equal(new[] { 40, 45 }, Levels(RunGear.Pool(Pack, "fire", 49)));
        Assert.Equal(new[] { 50 }, Levels(RunGear.Pool(Pack, "fire", 50)));                       // band 50
        Assert.Equal(new[] { 50 }, Levels(RunGear.Pool(Pack, "fire", 97)));                       // the data stops at 50: the nearest level below the band
        Assert.Equal(new[] { 50 }, Levels(RunGear.Pool(Pack, "fire", 180)));
        // Only what the school may wear: its own and universal; never another school's, never the five hand-written pieces.
        foreach (var school in DuelSetup.Schools)
            Assert.All(RunGear.Pool(Pack, school, 50), g => Assert.True(!g.SchoolOnly || g.School == school));
        Assert.Contains(RunGear.Pool(Pack, "fire", 50), g => g.SchoolOnly && g.School == "fire");     // CONTROL: school gear is in the pool
        Assert.Contains(RunGear.Pool(Pack, "fire", 50), g => !g.SchoolOnly);
        Assert.DoesNotContain(RunGear.Pool(Pack, "fire", 50), g => g.School == "ice");
        Assert.DoesNotContain(RunGear.Pool(Pack, "fire", 180), g => g.Id == "gear.hearthwool-cowl" || g.Level < 1);
    }

    [Fact]
    public void NoPieceEverExceedsTheEventLevel_InTheBazaarAChestOrADungeon()
    {
        int seen = 0, atTheLevel = 0;
        foreach (var school in DuelSetup.Schools)
            foreach (int level in new[] { 1, 4, 5, 9, 10, 23, 47, 50, 97, 180 })
                foreach (int nodeLevel in new[] { 3, level, 200 })
                    for (int seed = 1; seed <= 6; seed++)
                    {
                        var run = Fx.RunOf(school, level, seed: seed);
                        var node = Fx.Node(nodeLevel, EventKind.Duel, 3 + seed);
                        int cap = Math.Min(level, nodeLevel);
                        Assert.Equal(cap, RunGear.EventLevel(run, node));
                        var ids = BazGearIds(run, node, 0)
                            .Concat(BazGearIds(run, node, 2))
                            .Concat(RunGear.ChestPieces(run, node, Pack))
                            .Concat(RunGear.DungeonPieces(run, node, Pack).SelectMany(p => p)).ToArray();
                        foreach (var g in ids.Select(Pack.GearById))
                        {
                            Assert.True(g.Level <= cap, $"{g.Id} L{g.Level} above {cap}");
                            Assert.True(RunGear.CanWear(run with { Level = Math.Max(level, g.Level) }, g));
                            Assert.True(!g.SchoolOnly || g.School == school);
                            seen++;
                            if (g.Level == cap) atTheLevel++;
                        }
                    }
        Assert.True(seen > 2000);          // CONTROL: the sweep really looked at pieces,
        Assert.True(atTheLevel > 100);     // and reached the edge of the band, so "at or below" is not vacuous
    }

    // ---- 3. the bazaar ----

    [Fact]
    public void TheBazaarSellsTwoRowsOf4AtOrBelowTheBand_Distinct_AndTheSameOnAReload()
    {
        // [E4b] No file (the real pack has no pool file): two rows of up to 4 from today's band, so the flat Gear list is up to 8; the discount list is empty (no file rows). Each row is
        // distinct within itself AND the two rows share no piece (row2 draws from the band minus row1's picks), so the eight ids are all different.
        var run = Fx.RunOf("fire", 47, seed: 31, gold: 5000);
        var node = Fx.Node(47, EventKind.Bazaar, 12);
        var stock = Bazaar.Stock(run, node, Pack);
        Assert.Equal(Bazaar.GearRowSlots, stock.GearRow1.Count);
        Assert.Equal(Bazaar.GearRowSlots, stock.GearRow2.Count);
        Assert.Equal(4, stock.GearRow1.Count);
        Assert.Equal(4, stock.GearRow1.Distinct().Count());
        Assert.Equal(4, stock.GearRow2.Distinct().Count());
        Assert.Equal(8, stock.GearRow1.Concat(stock.GearRow2).Distinct().Count());                   // [E4b fix, W5] the two rows share no piece
        Assert.Empty(stock.GearDiscount);                                                           // no file rows: no discount
        Assert.Equal(stock.GearRow1.Concat(stock.GearRow2), stock.Gear);                            // flat Gear = row1 then row2
        Assert.All(stock.Gear.Select(Pack.GearById), g => Assert.True(g.Level is 40 or 45));        // the band of level 47
        Assert.All(stock.GearOffers, o => Assert.Equal(RunGear.Price(Pack.GearById(o.Id)), o.Price));   // full price, no discount
        Assert.Equal(stock.Gear, Bazaar.Stock(run, node, Pack).Gear);                               // deterministic
        Assert.NotEqual(stock.Gear, Bazaar.Stock(run, node, Pack, 1).Gear);                         // CONTROL: a reroll shows other shelves
        Assert.NotEqual(stock.Gear, Bazaar.Stock(run with { Seed = 32 }, node, Pack).Gear);        // CONTROL: and another run another stock
        // The spells of the same stock are exactly what they were: the gear roll has a seed of its own.
        Assert.Equal(Bazaar.Stock(run, node, Fx.NoEnemyContent).Spells.Select(o => o.Spell.Id), stock.Spells.Select(o => o.Spell.Id));
        // A pack with no gear sells none, and the five hand-written pieces are never for sale.
        Assert.Empty(Bazaar.Stock(Fx.RunOf("storm", 10), Fx.Node(10, EventKind.Bazaar, 12), Fx.Pack).Gear);
    }

    [Fact]
    public void BazaarGear_NoFileFallback_Row1AndRow2ShareNoPiece_EvenOnACollidingSeed()
    {
        // [E4b fix, W5] The no-file fallback must keep the two gear rows disjoint: row1 and row2 drew independently from the SAME band, so a piece could land in BOTH rows — two identical
        // BazaarBuyGear tiles, of which BuyGear removes only one. Find a node where the OLD independent draws (both from the full band, same seeds the fallback uses) DO collide — that is the
        // control proving the fix is load-bearing — then assert the real BazaarGear keeps the eight ids all different on that very node.
        var run = Fx.RunOf("fire", 47, seed: 31);
        var band = RunGear.Pool(Pack, "fire", 47);                                                   // EventLevel = min(47, 47) = 47; band 40 -> levels 40 and 45
        Assert.True(band.Count >= 2 * Bazaar.GearRowSlots);                                          // >= 8 so two disjoint rows of 4 are even possible

        MapNode? colliding = null;
        for (int n = 1; n < 500 && colliding is null; n++)
        {
            var node = Fx.Node(47, EventKind.Bazaar, n);
            // Reconstruct the OLD fallback exactly: both rows from the full band, purposes "bazaar-gear-row1"/"row2" with rerollsHere 0 appended (the fallback's own seeds).
            var oldR1 = RunGear.DrawByTier(band, Bazaar.GearRowSlots, RunGear.CommonChance, new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, "bazaar-gear-row10"))).Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
            var oldR2 = RunGear.DrawByTier(band, Bazaar.GearRowSlots, RunGear.CommonChance, new SeededRandom(RunSeeds.For(run.Seed, run.Arc, node.Id, "bazaar-gear-row20"))).Select(g => g.Id).ToArray();
            if (oldR2.Any(oldR1.Contains)) colliding = node;
        }
        Assert.NotNull(colliding);                                                                   // CONTROL: the OLD independent-draw fallback collided on some node (so the fix matters)

        var shelf = RunGear.BazaarGear(run, colliding!, Pack, 0);
        var all = shelf.Row1.Concat(shelf.Row2).ToArray();
        Assert.Equal(2 * Bazaar.GearRowSlots, all.Length);                                           // both rows full (4 + 4)
        Assert.Equal(2 * Bazaar.GearRowSlots, all.Distinct().Count());                               // ...and every one of the eight ids is different: the rows share no piece
    }

    [Fact]
    public void AnUncommonPieceCostsMoreThanACommonOne_AndASaleReturns30Percent()
    {
        // Hand-worked (formula A, user 2026-12-10; the kinds N-q21, 2026-12-18): (8 + 3 x level) x 1.2; an uncommon piece x 1.3 more; rounded once, half away from zero.
        Gear Piece(bool uncommon, int level) => G("g", "hat", "universal", false, level) with { Tier = uncommon ? GearTier.Uncommon : GearTier.Common };
        Assert.Equal(28, RunGear.Price(Piece(false, 5)));          // 23 x 1.2 = 27.6 -> 28
        Assert.Equal(36, RunGear.Price(Piece(true, 5)));           // 23 x 1.56 = 35.88 -> 36
        Assert.Equal(190, RunGear.Price(Piece(false, 50)));        // 158 x 1.2 = 189.6 -> 190
        Assert.Equal(246, RunGear.Price(Piece(true, 50)));         // 158 x 1.56 = 246.48 -> 246
        Assert.Equal(223, RunGear.Price(Piece(true, 45)));         // 143 x 1.56 = 223.08 -> 223
        // The sale: 30% of the value, half away from zero.
        Assert.Equal(57, Bazaar.GearSellPrice(190));
        Assert.Equal(74, Bazaar.GearSellPrice(246));               // 73.8
        Assert.Equal(11, Bazaar.GearSellPrice(36));                // 10.8
        Assert.Equal(8, Bazaar.GearSellPrice(28));                 // 8.4
        // In the data: the card file has only common pieces, so at every level school gear costs what universal gear costs.
        foreach (var level in Pack.Gear.Where(RunGear.IsReal).Select(g => g.Level).Distinct())
            Assert.Single(Pack.Gear.Where(g => RunGear.IsReal(g) && g.Level == level).Select(RunGear.Price).Distinct());
    }

    [Fact]
    public void BuyingAPieceTakesTheGold_TheShelfAndPutsItInTheBag_SellingPaysTheShare()
    {
        var run = Fx.RunOf("fire", 50, seed: 3, gold: 1000);
        var stock = Bazaar.Stock(run, Fx.Node(50, EventKind.Bazaar, 12), Pack);
        int before = stock.Gear.Count;                                           // [E4b] two rows of up to 4
        string id = stock.Gear.GroupBy(x => x).First(g => g.Count() == 1).Key;   // a piece on the shelves exactly once (so buying it twice is refused)
        int price = RunGear.Price(Pack.GearById(id));
        var bought = Bazaar.BuyGear(run, stock, Pack, id);
        Assert.True(bought.Ok);
        Assert.Equal(1000 - price, bought.Run.Gold);
        Assert.Equal(new[] { id }, bought.Run.GearBag);
        Assert.Equal(before - 1, bought.Stock!.Gear.Count);
        // CONTROLS: not twice; not without the gold; not what is not on the shelves.
        Assert.False(Bazaar.BuyGear(bought.Run, bought.Stock, Pack, id).Ok);
        var poor = Bazaar.BuyGear(run with { Gold = price - 1 }, stock, Pack, id);
        Assert.False(poor.Ok);
        Assert.Empty(poor.Run.GearBag);
        Assert.False(Bazaar.BuyGear(run, stock, Pack, "gear.grand-plain-helm" == id ? "gear.grand-plain-stick" : "gear.grand-plain-helm").Ok);
        // Selling takes it out of the bag for 30% of its value; a piece that is not in the bag is not sold.
        var sold = Bazaar.SellGear(bought.Run, Pack, id);
        Assert.True(sold.Ok);
        Assert.Equal(bought.Run.Gold + (int)Math.Round(price * 0.30, MidpointRounding.AwayFromZero), sold.Run.Gold);
        Assert.Empty(sold.Run.GearBag);
        Assert.False(Bazaar.SellGear(sold.Run, Pack, id).Ok);
    }

    [Fact]
    public void TheGearRollsOfOneNodeArePinned_SoNoSeedPurposeEverMoves()
    {
        // MEASURED once (the rolls are the seed purposes bazaar-gear-row1/row2{0} [E4b], chest-gear, dungeon-gear0/1 of RunSeeds.For): a fire wizard of level 47, run seed 31, node 12 (level 47).
        // No file: the two rows are independent draws of 4 from today's band; the discount list is empty.
        // RE-PINNED for the kinds of gear (0.8.4.4, N-q21): every piece now takes one roll more, for its kind, before the others. The seeds are the same.
        var run = Fx.RunOf("fire", 47, seed: 31);
        var node = Fx.Node(47, EventKind.Bazaar, 12);
        var gear = RunGear.BazaarGear(run, node, Pack, 0);
        Assert.Equal(new[] { "gear.heirloom-plain-skewer", "gear.heirloom-sensible-loop", "gear.prized-sensible-hoop", "gear.prized-wayfarer-wand" }, gear.Row1);
        Assert.Equal(new[] { "gear.prized-sensible-dirk", "gear.heirloom-cinder-stack", "gear.prized-wayfarer-ring", "gear.prized-plain-tin" }, gear.Row2);
        Assert.Empty(gear.Discount);
        Assert.Equal(new[] { "gear.heirloom-cinder-bowler", "gear.heirloom-plain-mukluks" }, RunGear.ChestPieces(run, node, Pack));
        var d = RunGear.DungeonPieces(run, node, Pack);
        Assert.Equal(new[] { "gear.heirloom-sensible-loop", "gear.heirloom-sensible-cheese-slicer", "gear.heirloom-plain-skewer" }, d[0]);
        Assert.Equal(new[] { "gear.prized-kettle-deck", "gear.prized-wayfarer-deck", "gear.prized-cinder-shawl" }, d[1]);
    }

    // ---- 4. chest and dungeon ----

    [Fact]
    public void TheWeightedDraw_SchoolIsRolledFirst_AndAnEmptyKindGivesWay()
    {
        var u1 = G("u1", "hat", "universal", false, 50); var u2 = G("u2", "hat", "universal", false, 50);
        var s1 = G("s1", "hat", "fire", true, 50); var s2 = G("s2", "hat", "fire", true, 50);
        var pool = new[] { u1, s1, u2, s2 };
        // All common here: the first roll (the kind) changes nothing. The second picks school (under 0.40) or universal, the third the piece.
        IReadOnlyList<Gear> Drawn(IReadOnlyList<Gear> from, int count, params double[] rolls) => RunGear.DrawByTier(from, count, RunGear.CommonChance, new Rolls(rolls), RunGear.SchoolChance);
        Assert.Equal(new[] { s2 }, Drawn(pool, 1, 0.9, 0.39, 0.5));
        Assert.Equal(new[] { u1 }, Drawn(pool, 1, 0.9, 0.40, 0.0));         // 0.40 itself is universal
        Assert.Equal(new[] { s1, u2 }, Drawn(pool, 2, 0.9, 0.0, 0.0, 0.9, 0.9, 0.99));
        Assert.Equal(new[] { s1, s2 }, Drawn(pool, 2, 0.9, 0.1, 0.0, 0.9, 0.1, 0.0));     // a piece taken is not offered twice
        Assert.Equal(new[] { u2 }, Drawn(new[] { u1, u2 }, 1, 0.9, 0.1, 0.5));       // no school gear: the roll gives way
        Assert.Equal(new[] { s2 }, Drawn(new[] { s1, s2 }, 1, 0.9, 0.9, 0.9));
        Assert.Equal(new[] { u1 }, Drawn(new[] { u1 }, 3, 0.9, 0.5, 0.0));           // fewer than asked: what there is
        Assert.Empty(Drawn(Array.Empty<Gear>(), 2));
    }

    [Fact]
    public void AChestOffers2Pieces_SchoolSlightlyRarerThanUniversal_AndTheSameOnAReload()
    {
        int school = 0, universal = 0;
        for (int seed = 1; seed <= 1000; seed++)
        {
            var run = Fx.RunOf("fire", 50, seed: seed);
            var node = Fx.Node(50, EventKind.Treasure, 6);
            var chest = RunEvents.Chest(run, node, Pack);
            Assert.Equal(RunEvents.ChestGearChoices, chest.GearPicks.Count);
            Assert.Equal(2, chest.GearPicks.Distinct().Count());
            Assert.True(chest.Step.OffersReward);
            Assert.Equal(chest.GearPicks, RunEvents.Chest(run, node, Pack).GearPicks);                  // deterministic
            foreach (var g in chest.GearPicks.Select(Pack.GearById)) if (g.SchoolOnly) school++; else universal++;
        }
        // 2000 pieces at 40% school: 800 +- 66 (3 sigma) = 734..866. A fair coin would be 1000: the school kind is rarer.
        Assert.InRange(school, 734, 866);
        Assert.True(school < universal);
        // CONTROLS: without a pack there is nothing to pick (and the node is still finished); the old two-argument call is the same.
        var none = RunEvents.Chest(Fx.RunOf("fire", 50), Fx.Node(50, EventKind.Treasure, 6));
        Assert.Empty(none.GearPicks);
        Assert.False(none.Step.OffersReward);
        Assert.Contains(6, none.Step.Run.Done);
        Assert.Empty(RunEvents.Chest(Fx.RunOf("fire", 3), Fx.Node(3, EventKind.Treasure, 6), Pack).GearPicks);   // below level 5 there is no gear to find
    }

    [Fact]
    public void ADungeonOffersTwoPicksOf3_SchoolRarer_TheSameOnAReload_EachPickOnItsOwnRoll()
    {
        int school = 0, universal = 0;
        for (int seed = 1; seed <= 400; seed++)
        {
            var run = Fx.RunOf("storm", 50, seed: seed);
            var node = Fx.Node(50, EventKind.Dungeon, 9);
            var reward = RunEvents.DungeonRewards(run, node, Pack);
            Assert.Equal(RunEvents.DungeonGearPicks, reward.GearPicks.Count);
            Assert.All(reward.GearPicks, p =>
            {
                Assert.Equal(RunEvents.DungeonGearChoices, p.Count);
                Assert.Equal(3, p.Distinct().Count());
                foreach (var g in p.Select(Pack.GearById)) if (g.SchoolOnly) school++; else universal++;
            });
            var again = RunEvents.DungeonRewards(run, node, Pack).GearPicks;
            Assert.True(reward.GearPicks.Zip(again).All(z => z.First.SequenceEqual(z.Second)));                                    // deterministic
            Assert.Equal(6, reward.GearPicks.SelectMany(p => p).Distinct().Count());        // 0.8.4.4: no piece in both lists
        }
        // 2400 pieces at 40% school: 960 +- 72 (3 sigma).
        Assert.InRange(school, 888, 1032);
        Assert.True(school < universal);
        // The spell and the pack of a dungeon are the ones they were (their own seed purposes).
        var r = Fx.RunOf("storm", 50, seed: 7);
        var a = RunEvents.DungeonRewards(r, Fx.Node(50, EventKind.Dungeon, 9), Pack);
        var b = RunEvents.DungeonRewards(r, Fx.Node(50, EventKind.Dungeon, 9), Fx.NoEnemyContent with { Gear = Array.Empty<Gear>() });
        Assert.Equal(a.SchoolSpell?.Id, b.SchoolSpell?.Id);
        Assert.Equal(a.Packs.Select(p => p.Kind + ":" + string.Join(",", Fx.Ids(p.Cards))), b.Packs.Select(p => p.Kind + ":" + string.Join(",", Fx.Ids(p.Cards))));
        Assert.All(b.GearPicks, p => Assert.Empty(p));       // CONTROL: no gear in the pack, no gear in the picks
    }

    [Fact]
    public void ADungeonsSecondListLeavesOutThePiecesOfTheFirst_UnlessTooFewAreLeft()
    {
        var real = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
        int shared = 0, prizes = 0;
        foreach (string school in DuelSetup.Schools)
            for (int level = 5; level <= 180; level += 5)
                for (int seed = 1; seed <= 10; seed++)
                {
                    var run = Fx.RunOf(school, level, seed: seed);
                    var node = Fx.Node(level, EventKind.Dungeon, 9);
                    var lists = RunGear.DungeonPieces(run, node, real);
                    Assert.All(lists, l => Assert.Equal(RunEvents.DungeonGearChoices, l.Count));
                    Assert.Empty(lists[0].Intersect(lists[1]));
                    // The first list is the draw it always was. CONTROL: the second drawn from the whole pool, as before, does share pieces.
                    IReadOnlyList<string> Whole(int k) => RunGear.DrawByTier(RunGear.Pool(real, school, level), 3, RunGear.DungeonCommonChance,
                        new SeededRandom(RunSeeds.For(seed, run.Arc, 9, $"dungeon-gear{k}")), RunGear.SchoolChance).Select(g => g.Id).ToArray();
                    Assert.Equal(Whole(0), lists[0]);
                    prizes++;
                    if (lists[0].Intersect(Whole(1)).Any()) shared++;
                }
        Assert.True(shared > prizes / 20, $"{shared} of {prizes}");

        // Five pieces are too few for two lists of three: the second is drawn from all of them, so it is full.
        var five = Enumerable.Range(1, 5).Select(i => G($"g{i}", "hat", "universal", false, 50)).ToArray();
        var small = RunGear.DungeonPieces(Fx.RunOf("fire", 50), Fx.Node(50, EventKind.Dungeon, 9), Pack with { Gear = five });
        Assert.All(small, l => Assert.Equal(3, l.Distinct().Count()));
        var six = RunGear.DungeonPieces(Fx.RunOf("fire", 50), Fx.Node(50, EventKind.Dungeon, 9), Pack with { Gear = five.Append(G("g6", "hat", "universal", false, 50)).ToArray() });
        Assert.Equal(6, six.SelectMany(l => l).Distinct().Count());
    }

    // ---- 6. item cards ----

    private static (DuelSetup.Built Built, Peek Peek) OneDuel(IReadOnlyList<string>? gear, params (string Id, int Copies)[] deck)
    {
        var d = new Deck("test.deck", "test", "fire", deck.Select(c => new DeckCard(c.Id, c.Copies)).ToArray());
        var plan = new DuelPlan(DuelFormat.PvE, 4, new[] { new SeatPlan("fire", "") { Deck = d, Level = 50, GearIds = gear } }, new[] { new SeatPlan("ice") });
        var peek = new Peek();
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => peek);
        new DuelEngine(new SeededRandom(plan.Seed)).Run(built.State, built.Controllers, maxRounds: 1, format: plan.Format, startingTeam: built.StartingTeam);
        return (built, peek);
    }

    [Fact]
    public void ItemCardsAreExtraCardsOfTheMainDeck_NotInTheDeckAndNotCounted()
    {
        // gear.grand-frost-stick: a wand with a Death Shield (the numbers of OUR card, so it points at the pack spell) and an item-only 110-damage strike card of its own. [U22, E5b] the
        // wand rule scales only the STRIKE (item.ice.mitten-nip 4->5) and leaves the gift Death Shield at 1, so the wand now brings 1 Death Shield + 5 item-only cards = 6 extras. The deck
        // is 2 cards; the duel's main deck is 2 + 6 = 8. With 8 > 7 the opening hand is a random 7-of-8 draw, so the item-card facts are read the deterministic way the duel builds them.
        var deck = new Deck("test.deck", "test", "fire", new[] { new DeckCard("sun.pinch-of-salt", 1), new DeckCard("death.shroud-veil", 1) });
        var (built, _) = OneDuel(new[] { "gear.grand-frost-stick" }, ("sun.pinch-of-salt", 1), ("death.shroud-veil", 1));
        var piles = built.State.TeamA[0].Cards!;
        Assert.Equal(8, piles.MainCount + piles.Hand.Count);                 // deck 2 + 6 item cards
        Assert.Equal(2, DeckRules.Count(deck, false));                       // the deck itself is still 2 cards: the 6 are not in it
        var extras = DuelSetup.ItemCardsOf(Pack, new[] { Pack.GearById("gear.grand-frost-stick") });
        Assert.Equal(6, extras.Count);                                       // six extra item cards the wand brings into the main deck
        // STACKING: 1 is Death Shield, the SAME spell as the deck's own copy (so an item copy stacks beside it) and it points at OUR pack spell, not an item-only one.
        Assert.Equal(1, extras.Count(s => s.Id == "death.shroud-veil" && !s.ItemOnly));
        // The other 5 are the item-only strike spell with ITS OWN numbers (110 damage, 0 pips), not any card of the deck.
        Assert.Equal(5, extras.Count(s => s.Id == "item.ice.mitten-nip" && s.ItemOnly));
        var hail = Pack.Spell("item.ice.mitten-nip");
        Assert.Equal((0, 110), (hail.PipCost, ((DamageEffect)hail.Effects[0]).Min));
        Assert.DoesNotContain(deck.Cards, c => c.SpellId.StartsWith("item.", StringComparison.Ordinal));
        // CONTROL: no gear, no item cards (the 2-card deck fits the opening hand whole, so this stays deterministic).
        var (bare, bp) = OneDuel(null, ("sun.pinch-of-salt", 1), ("death.shroud-veil", 1));
        Assert.Equal(2, bare.State.TeamA[0].Cards!.MainCount + bare.State.TeamA[0].Cards!.Hand.Count);
        Assert.DoesNotContain(bp.Hand!, c => c.IsItem);
        Assert.Empty(DuelSetup.ItemCardsOf(Pack, Array.Empty<Gear>()));
    }

    [Fact]
    public void TheEditorCanListTheItemCardsOfTheWornGear()
    {
        var run = Runs.New(5, "fire", 2, Pack);       // the plain set: the stick (5 x a 110 damage 0-pip card) and the token (Time of Legend at +35%, Humongofrog at 310-370): item-only spells of their own
        Assert.Equal(new[] { ("item.myth.moral-thump", 5), ("item.myth.story-time", 1), ("item.myth.epic-stampede", 1) }, RunGear.ItemCards(run, Pack).Select(c => (c.Spell.Id, c.Copies)));
        Assert.All(RunGear.ItemCards(run, Pack), c => Assert.True(c.Spell.ItemOnly));
        Assert.Empty(RunGear.ItemCards(Runs.New(5, "fire", 1, Pack), Pack));       // CONTROL: nothing worn, nothing listed
    }

    [Fact]
    public void AnItemCardOfZeroPipsCastsInARealDuelForExactlyTheNumbersItWasReadWith()
    {
        // gear.grand-plain-stick: 5 x item.myth.moral-thump (0 pips, 100% accuracy, 110 damage as read). Worn by a fire wizard (Moral Thump is a Myth card: the gear
        // has no school pips and so no school bonus, no blade/ward/resist/charm on either side): the target loses exactly 110 and the wizard pays no pip (the first roll, the accuracy, is 0.0: a hit; the rest are 0.99: no critical, no block).
        var (built, peek) = OneDuel(new[] { "gear.grand-plain-stick" }, ("sun.pinch-of-salt", 1), ("myth.dusk-flutter", 1));
        var caster = built.State.TeamA[0];
        var target = new Combatant("target", "ice", 5000);          // a plain target: the computer wizard of the duel has had its own turn and may have put a ward up
        var item = peek.Hand!.First(c => c.IsItem && c.Spell.Id == "item.myth.moral-thump");
        Assert.Equal(0, item.Spell.PipCost);
        int pipsBefore = caster.Pips.Count, healthBefore = target.Health;
        var result = new TurnResolver(new Rolls(new[] { 0.0 }.Concat(Enumerable.Repeat(0.99, 11)).ToArray())).Cast(new DuelState(new[] { caster }, new[] { target }), caster, item.Spell, target);
        Assert.Equal(CastOutcome.Resolved, result.Outcome);
        Assert.Equal(healthBefore - 110, target.Health);
        Assert.Equal(110, result.DamageDealt);
        Assert.Equal(pipsBefore, caster.Pips.Count);
    }

    [Fact]
    public void ItemCardsDoNotCountTowardTheDeckLimit()
    {
        // A deck of exactly the standard size (60) plus the wand's 5: the main deck of the duel is 65, the deck is still 60 and "full" says the same as before.
        var fire = Pack.Spells.Where(s => s.SchoolId == "fire" && s.GoesInDecks && s.Level is >= 1).Take(15).ToArray();
        var deck = new Deck("test.deck", "test", "fire", fire.Select(s => new DeckCard(s.Id, 4)).ToArray());
        Assert.Equal(60, DeckRules.Count(deck, false));
        var (built, _) = OneDuel(new[] { "gear.grand-plain-stick" }, deck.Cards.Select(c => (c.SpellId, c.Copies)).ToArray());
        var piles = built.State.TeamA[0].Cards!;
        Assert.Equal(65, piles.MainCount + piles.Hand.Count);
        Assert.Equal("The deck is full with 60 cards.", DeckRules.WhyNotAdd(deck, Pack.Spells.First(s => s.SchoolId == "ice" && s.GoesInDecks && s.MaxCopies is null), false));
        // CONTROL: one card less in the deck and exactly one more fits: the 5 item cards took no room.
        var fifty9 = DeckRules.Remove(deck, fire[0].Id, false);
        Assert.Null(DeckRules.WhyNotAdd(fifty9, Pack.Spells.First(s => s.SchoolId == "ice" && s.GoesInDecks && s.MaxCopies is null), false));
    }

    [Fact]
    public void ItemCardsCanNotBeEnchanted_TheDecksOwnCopyCan()
    {
        // [U22] gear.scuffed-plain-wand (a L5 wand) brings 4 item cards (Gear.WandHits(5) = 4); with the 2-card deck that is 6 <= 7, so the whole deck is still drawn into the opening hand
        // deterministically (a bigger wand such as grand-frost-stick now gives 10, which would make the hand a random 7-of-12 and this card-by-card proof non-deterministic).
        var (_, peek) = OneDuel(new[] { "gear.scuffed-plain-wand" }, ("sun.pinch-of-salt", 1), ("myth.dusk-flutter", 1));
        var enchant = peek.Hand!.Single(c => c.Spell.Id == "sun.pinch-of-salt");
        var own = peek.Hand!.Single(c => c.Spell.Id == "myth.dusk-flutter" && !c.IsItem);
        var item = peek.Hand!.First(c => c.IsItem && c.Spell.ItemOnly);          // an item-only spell: it can not be enchanted either
        Assert.NotNull(own.With(enchant));              // CONTROL: the same spell from the deck takes the enchant
        Assert.Null(item.With(enchant));                // the item card does not
        // And the same through what the screens see.
        var enchantSpell = enchant.Spell;
        Assert.NotNull(Enchanting.With(enchantSpell, new CardView(own.Id, own.Spell, false, true)));
        // (A 0-pip card takes no damage enchant anyway, a rule of the enchant: so the item-only spell is tried as a 1-pip card, to show that the flag alone is what stops it.)
        var onePip = item.Spell with { PipCost = 1 };
        Assert.Null(Enchanting.With(enchantSpell, new CardView(item.Id, onePip, false, true) { IsItem = true }));
        Assert.NotNull(Enchanting.With(enchantSpell, new CardView(item.Id, onePip, false, true)));       // CONTROL: the flag is what stops it
    }

    [Fact]
    public void TheSessionViewMarksItemCards()
    {
        var d = new Deck("test.deck", "test", "fire", new[] { new DeckCard("sun.pinch-of-salt", 1), new DeckCard("myth.dusk-flutter", 1) });
        var plan = new DuelPlan(DuelFormat.PvE, 4, new[] { new SeatPlan("fire", "") { Deck = d, Level = 50, GearIds = new[] { "gear.grand-plain-stick" } } }, new[] { new SeatPlan("ice") });
        using var session = DuelSession.Start(Pack, new RunDuelPlan(plan, new[] { false }));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!session.IsChoosing)
        {
            Assert.Null(session.Error);
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), "no turn");
            if (session.TryTake() is { } step) session.Finished(step); else session.WaitForWork(25);
        }
        var hand = session.View.Hand;
        Assert.Equal(7, hand.Count);
        Assert.Equal(5, hand.Count(c => c.IsItem));
        Assert.All(hand.Where(c => c.IsItem), c => Assert.Null(Enchanting.With(hand.First(h => h.Spell.IsEnchant).Spell, c)));
        Assert.NotNull(Enchanting.With(hand.First(h => h.Spell.IsEnchant).Spell, hand.First(h => h.Spell.Id == "myth.dusk-flutter" && !h.IsItem)));   // CONTROL
    }

    // ---- the worn deck piece sets the deck editor's limits ----

    [Fact]
    public void NoDeckPieceWorn_TheLimitsAreTheStart_AndTodayInAnOldRun()
    {
        var std = DeckLimits.Standard;
        Assert.Equal((60, 4, 6, 25), (std.Cards, std.Copies, std.SchoolCopies, std.Treasure));
        Assert.Equal(new DeckLimits(30, 4, 6, 10), RunGear.DeckLimitsOf(Array.Empty<Gear>()));      // user 2026-12-22; an old run (RunOf has no GrowingDeck) keeps today's
        Assert.Equal(std, RunGear.Limits(RunOf("fire", 50), Pack));
        // A worn piece of another slot says nothing about the deck.
        Assert.Equal(std, RunGear.Limits(RunOf("fire", 50, worn: "gear.grand-plain-helm"), Pack));
    }

    [Fact]
    public void ADeckPieceSetsTheLimits_HighestWornWins_AMissingCopyLimitStaysToday()
    {
        // gear.grand-plain-portfolio: 60 cards, 5 copies, 25 treasure, no school copies (so today's 6).
        Assert.Equal(new DeckLimits(60, 5, 6, 25), RunGear.Limits(RunOf("fire", 50, worn: "gear.grand-plain-portfolio"), Pack));
        // gear.prized-cinder-tin (fire, level 45): 60 cards, 4 copies, 7 school copies, 25 treasure: school copies RAISED from 6.
        Assert.Equal(new DeckLimits(60, 4, 7, 25), RunGear.Limits(RunOf("fire", 50, worn: "gear.prized-cinder-tin"), Pack));
        // gear.scuffed-plain-deck (level 5): 32 cards, 3 copies, 11 treasure: a small piece sets small limits (school copies unsaid: today's 6, never under the copies).
        Assert.Equal(new DeckLimits(32, 3, 6, 11), RunGear.Limits(RunOf("fire", 50, worn: "gear.scuffed-plain-deck") with { GrowingDeck = true }, Pack));
        // Highest wins: gilded-wayfarer-portfolio (level 30: 46/4/_/18) with heirloom-plain-stack (level 40: 55/5/_/23) gives 55 cards, 5 copies, 23 treasure.
        var two = RunGear.DeckLimitsOf(new[] { Pack.GearById("gear.gilded-wayfarer-portfolio"), Pack.GearById("gear.heirloom-plain-stack") });
        Assert.Equal(new DeckLimits(55, 5, 6, 23), two);
    }

    [Fact]
    public void TheWornDeckPieceChangesWhatTheEditorAccepts_AndNotMoreThanItSays()
    {
        var fire = Pack.Spells.First(s => s.SchoolId == "fire" && s.GoesInDecks && s.MaxCopies is null);
        var ice = Pack.Spells.First(s => s.SchoolId == "ice" && s.GoesInDecks && s.MaxCopies is null);
        var deck = new Deck("test.deck", "test", "fire", new[] { new DeckCard(ice.Id, 4), new DeckCard(fire.Id, 6) });
        var five = RunGear.DeckLimitsOf(new[] { Pack.GearById("gear.grand-plain-portfolio") });          // 5 copies
        var seven = RunGear.DeckLimitsOf(new[] { Pack.GearById("gear.prized-cinder-tin") });             // 7 school copies
        // A 5th card of another school: today no, with the portfolio yes. A 7th of the deck's own school: today no, with the tin yes.
        Assert.NotNull(DeckRules.WhyNotAdd(deck, ice, false));
        Assert.Null(DeckRules.WhyNotAdd(deck, ice, false, five));
        Assert.NotNull(DeckRules.WhyNotAdd(deck, fire, false));
        Assert.NotNull(DeckRules.WhyNotAdd(deck, fire, false, five));        // CONTROL: the portfolio says nothing about school copies
        Assert.Null(DeckRules.WhyNotAdd(deck, fire, false, seven));
        Assert.NotNull(DeckRules.WhyNotAdd(deck, ice, false, seven));        // CONTROL: and the tin nothing about the others
        Assert.Equal(5, DeckRules.Copies(DeckRules.Add(deck, ice, false, five), ice.Id, false));
        Assert.Equal(4, DeckRules.Copies(DeckRules.Add(deck, ice, false), ice.Id, false));        // no limits given = today's
        // The size and the treasure limit: the small piece closes the deck at 32 cards and 11 treasure cards.
        var small = RunGear.DeckLimitsOf(new[] { Pack.GearById("gear.scuffed-plain-deck") });
        var others = Pack.Spells.Where(s => s.SchoolId is not ("fire" or "myth") && s.GoesInDecks && s.MaxCopies is null && s.VersionOf is null).Take(9).ToArray();      // 6 + 8 x 3 + 2 = 32
        var full = new Deck("test.deck", "test", "fire", others.Select((s, i) => new DeckCard(s.Id, i < 8 ? 3 : 2)).Prepend(new DeckCard(fire.Id, 6)).ToArray());
        Assert.Equal(32, DeckRules.Count(full, false));
        Assert.Equal("The deck is full with 32 cards.", DeckRules.WhyNotAdd(full, Pack.Spells.First(s => s.SchoolId == "myth" && s.GoesInDecks && s.MaxCopies is null), false, small));
        Assert.Null(DeckRules.WhyNotAdd(full, Pack.Spells.First(s => s.SchoolId == "myth" && s.GoesInDecks && s.MaxCopies is null), false));      // CONTROL: today it still fits
    }

    // ---- the small rules of wearing ----

    [Fact]
    public void WearingAPiece_SwapsTheSlotAndNeedsTheLevelAndTheSchool()
    {
        var run = Fx.RunOf("fire", 50);
        run = RunGear.Take(RunGear.Take(run, "gear.grand-plain-helm"), "gear.scuffed-frost-cap");
        Assert.Equal(new[] { "gear.grand-plain-helm", "gear.scuffed-frost-cap" }, run.GearBag);
        var on = RunGear.Equip(run, Pack, "gear.grand-plain-helm");
        Assert.True(on.Ok);
        Assert.Equal(new[] { "gear.grand-plain-helm" }, on.Run.GearWorn);
        Assert.Equal(new[] { "gear.scuffed-frost-cap" }, on.Run.GearBag);
        // A fire wizard can not wear the ice cap (school gear of another school): refused, nothing moves. CONTROL: the plain helm went on.
        var no = RunGear.Equip(on.Run, Pack, "gear.scuffed-frost-cap");
        Assert.False(no.Ok);
        Assert.Equal(on.Run, no.Run);
        // Another hat in the same slot swaps: the worn one returns to the bag.
        var heavy = RunGear.Take(on.Run, Pack.Gear.First(g => g.SchoolOnly && g.School == "fire" && g.Slot == "hat" && g.Level == 5).Id);
        var swapped = RunGear.Equip(heavy, Pack, heavy.GearBag[^1]);
        Assert.True(swapped.Ok);
        Assert.Equal(new[] { heavy.GearBag[^1] }, swapped.Run.GearWorn);
        Assert.Contains("gear.grand-plain-helm", swapped.Run.GearBag);
        // A level 5 wizard can not wear a level 50 piece.
        Assert.False(RunGear.Equip(RunGear.Take(Fx.RunOf("fire", 5), "gear.grand-plain-helm"), Pack, "gear.grand-plain-helm").Ok);
        // Taking it off.
        var off = RunGear.Unequip(on.Run, Pack, "gear.grand-plain-helm");
        Assert.True(off.Ok);
        Assert.Empty(off.Run.GearWorn);
        Assert.False(RunGear.Unequip(off.Run, Pack, "gear.grand-plain-helm").Ok);
    }

    [Fact]
    public void TheHealthOfTheGearIsKeptBetweenDuels_InAHealALevelUpAndTheEndOfADuel()
    {
        // A floor-2 start wears the plain cleaver (260) and the plain washer (260): the wizard starts at the level's health + 520, full.
        var run = Runs.New(5, "ice", 2, Pack);
        int own = WizardLevels.Exact("ice", 50).Health;
        Assert.Equal(520, run.GearHealth);
        Assert.Equal(own + 520, run.Health);
        Assert.Equal(own + 520, RunGear.MaxHealth(run));
        var node = Fx.Node(50, EventKind.Duel, 3);
        // The end of a won duel keeps the health the wizard had, up to the new maximum (without the gear the same health is cut to the level's).
        var won = RunEvents.AfterDuel(run, node, RunLevelsTests.Over(0, false), 0, new long[] { 0 }, healthLeft: own + 500);
        Assert.Equal(own + 500, won.Run.Health);
        var bare = Runs.New(5, "ice", 2) with { Health = own };
        Assert.Equal(own, RunEvents.AfterDuel(bare, node, RunLevelsTests.Over(0, false), 0, new long[] { 0 }, healthLeft: own + 500).Run.Health);   // CONTROL: no gear, cut
        // A campfire rest heals 60% of the maximum, the gear's health in it: from 100 health it is 100 + round(0.6 x (own + 520)), capped at the maximum.
        var wounded = run with { Health = 100 };
        int back = (int)Math.Round((own + 520) * 0.60m, MidpointRounding.AwayFromZero);
        Assert.Equal(Math.Min(own + 520, 100 + back), RunEvents.Rest(wounded, node).Run.Health);
        // A level-up keeps the SHARE: a full wizard is full at the next level, with the gear's health in both maxima.
        var (up, levels) = RunLevels.Gain(run, RunLevels.XpFor(50));
        Assert.Equal(new[] { 51 }, levels);
        Assert.Equal(WizardLevels.Exact("ice", 51).Health + 520, up.Health);
        Assert.Equal(WizardLevels.Exact("ice", 51).Health, RunLevels.Gain(bare with { Health = own }, RunLevels.XpFor(50)).Run.Health);          // CONTROL
        // Wearing and taking off: the health moves with the gear.
        var off = RunGear.Unequip(run, Pack, "gear.grand-plain-cleaver").Run;
        Assert.Equal((260, own + 260), (off.GearHealth, off.Health));
        var on = RunGear.Equip(off, Pack, "gear.grand-plain-cleaver").Run;
        Assert.Equal((520, own + 520), (on.GearHealth, on.Health));
        Assert.Equal(1, RunGear.Unequip(run with { Health = 100 }, Pack, "gear.grand-plain-washer").Run.Health);              // never under 1
    }

    [Fact]
    public void TheMaxHealthOfAWornRun_IsTheLevelsAndTheGears()
    {
        var run = RunOf("ice", 50, worn: new[] { "gear.grand-plain-cleaver", "gear.grand-plain-washer" });
        Assert.Equal(WizardLevels.Exact("ice", 50).Health + 520, RunGear.MaxHealth(run with { GearHealth = 520 }));      // 260 + 260
        Assert.Equal(WizardLevels.Exact("ice", 50).Health, RunGear.MaxHealth(RunOf("ice", 50))); // CONTROL: nothing worn, nothing added
    }

    // ---- E4b two gear rows + E4c discount (a pool file with gear rows) ----

    // Five universal hats at each of the row levels 10, 20, 30 (a fire wizard may wear universal gear), placed as the file's universal gear rows.
    private static ContentPack GearRowsPack()
    {
        var gear = new[] { 10, 20, 30 }.SelectMany(lv => Enumerable.Range(0, 5).Select(i => G($"g{lv}.{i}", "hat", "universal", false, lv))).ToArray();
        var pack = new ContentPack("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), Array.Empty<Spell>()) { Gear = gear };
        string Row(int lv) => string.Join(",", Enumerable.Range(0, 5).Select(i => $"\"g{lv}.{i}\""));
        string json = "{\"format\":\"wizardsduel-roguelike-pools\",\"version\":1,\"spells\":{\"universal\":{},\"pools\":{}},\"bazaar\":{\"universal\":{},\"pools\":{},\"prices\":{}},"
            + "\"gear\":{\"pools\":{\"universal\":{\"10\":[" + Row(10) + "],\"20\":[" + Row(20) + "],\"30\":[" + Row(30) + "]}}}}";
        return RunPools.Apply(pack, RunPools.Parse(json)!);
    }

    [Fact]
    public void E4b_TwoGearRows_AndE4c_DiscountBelow_FromTheFilesRowLevels()
    {
        var pack = GearRowsPack();
        var run = Fx.RunOf("fire", 100, seed: 7, gold: 100000);
        var g = RunGear.BazaarGear(run, Fx.Node(25, EventKind.Bazaar, 9), pack, 0);        // event level 25
        // Row 1 = row 20 (25 rounded down to a present row); Row 2 = row 30 (the next up); discount = row 10 (one step below row 1).
        Assert.Equal(Bazaar.GearRowSlots, g.Row1.Count);
        Assert.Equal(4, g.Row1.Distinct().Count());
        Assert.All(g.Row1.Select(pack.GearById), p => Assert.Equal(20, p.Level));
        Assert.Equal(Bazaar.GearRowSlots, g.Row2.Count);
        Assert.All(g.Row2.Select(pack.GearById), p => Assert.Equal(30, p.Level));
        Assert.Equal(Bazaar.GearDiscountSlots, g.Discount.Count);
        Assert.All(g.Discount, d => Assert.Equal(10, pack.GearById(d.Id).Level));
        // Each discount price is the piece's full price cut by a percent in [25, 67]: strictly below full, and inside the band both ends can reach.
        foreach (var d in g.Discount)
        {
            int full = RunGear.Price(pack.GearById(d.Id));
            Assert.True(d.Price < full, $"{d.Id}: {d.Price} !< {full}");
            Assert.InRange(d.Price,
                (int)Math.Round(full * (1 - RunGear.DiscountMaxPercent / 100m), MidpointRounding.AwayFromZero),
                (int)Math.Round(full * (1 - RunGear.DiscountMinPercent / 100m), MidpointRounding.AwayFromZero));
        }
        // Deterministic on a reload (rows and the discount percents).
        var again = RunGear.BazaarGear(run, Fx.Node(25, EventKind.Bazaar, 9), pack, 0);
        Assert.Equal(g.Row1, again.Row1);
        Assert.Equal(g.Row2, again.Row2);
        Assert.Equal(g.Discount.Select(d => (d.Id, d.Price)), again.Discount.Select(d => (d.Id, d.Price)));
        // CONTROL: at event level 12 the lowest present row (10) is Row 1, so there is no row below -> the discount list is empty; Row 2 is row 20.
        var low = RunGear.BazaarGear(run, Fx.Node(12, EventKind.Bazaar, 9), pack, 0);
        Assert.All(low.Row1.Select(pack.GearById), p => Assert.Equal(10, p.Level));
        Assert.All(low.Row2.Select(pack.GearById), p => Assert.Equal(20, p.Level));
        Assert.Empty(low.Discount);
    }

    [Fact]
    public void E4c_BuyGearChargesTheDiscountedPrice_NotTheFullOne()
    {
        var pack = GearRowsPack();
        var run = Fx.RunOf("fire", 100, seed: 7, gold: 100000);
        var stock = Bazaar.Stock(run, Fx.Node(25, EventKind.Bazaar, 9), pack);
        Assert.NotEmpty(stock.GearDiscount);
        var sale = stock.GearDiscount[0];
        int full = RunGear.Price(pack.GearById(sale.Id));
        Assert.True(sale.Price < full);
        Assert.Equal(sale.Price, stock.GearOffers.First(o => o.Id == sale.Id).Price);      // the offer carries the discounted price
        var deal = Bazaar.BuyGear(run, stock, pack, sale.Id);
        Assert.True(deal.Ok);
        Assert.Equal(run.Gold - sale.Price, deal.Run.Gold);                                // charged the DISCOUNTED price
        Assert.DoesNotContain(sale.Id, deal.Stock!.GearDiscount.Select(d => d.Id));
        Assert.DoesNotContain(sale.Id, deal.Stock.Gear);
        // CONTROL: a row piece is charged its FULL price.
        string rowId = stock.GearRow1[0];
        var rowDeal = Bazaar.BuyGear(run, stock, pack, rowId);
        Assert.Equal(run.Gold - RunGear.Price(pack.GearById(rowId)), rowDeal.Run.Gold);
    }
}
