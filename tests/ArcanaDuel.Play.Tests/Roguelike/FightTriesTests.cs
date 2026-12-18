using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [N-duel item 1] A node whose fight was left unfinished (the window closed, a crash, a quit before the step was saved, a co-op run resumed) is entered again as a NEW TRY with fresh in-duel
/// dice: "the same second spell fizzled again" was the same seed rolled twice. <see cref="Run.FightTries"/> counts the fights of a node STARTED (<see cref="Runs.CountFightTry"/>, saved as the fight
/// begins); <see cref="RunDuels.WithTry"/> turns a count above 1 into the seed purpose <c>"duel" + stage + "#" + (count - 1)</c>. The first try rolls exactly as before (no suffix), the enemies and their
/// decks never change (their seed purposes are untouched), and a save from before the field loads as try 0. Each test has its control.
/// </summary>
public sealed class FightTriesTests : IDisposable
{
    private static ContentPack Pack => Fx.NoEnemyContent;   // plain wizards: the plan's seats are the same in every try and are read straight off the plan

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "wd-fighttries-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    private const int RunSeed = 77, Arc = 1, NodeId = 5;
    private static Run Hero() => Fx.RunOf("fire", 40, health: 500, seed: RunSeed, arc: Arc);
    private static MapNode DuelNode(int id = NodeId) => Fx.Node(40, EventKind.Duel, id);

    // The seeds worked out by hand: RunSeeds.For(77, 1, 5, purpose). The purposes are the old "duel" and the new "duel#1", "duel#2".
    private static int Seed(string purpose, int node = NodeId) => RunSeeds.For(RunSeed, Arc, node, purpose);

    /// <summary>The player's opening hand and the enemy's, read through the REAL build (DuelSetup.Build) and a seeded engine run of one round: a controller that only looks and passes.</summary>
    private sealed class Peek : IDuelController
    {
        public IReadOnlyList<Card>? Hand;
        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            Hand ??= actor.Cards!.Hand.ToArray();
            return DuelAction.Pass;
        }
    }

    private static string OpeningHand(DuelPlan plan)
    {
        var peek = new Peek();
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => peek);
        new DuelEngine(new SeededRandom(plan.Seed)).Run(built.State, built.Controllers, maxRounds: 1, format: plan.Format, startingTeam: built.StartingTeam);
        return string.Join(",", peek.Hand!.Select(c => c.Id));
    }

    private static string Roster(DuelPlan plan) =>
        string.Join("|", plan.SideB.Concat(plan.SideA).Select(s => $"{s.School}/{s.Character}/{s.Level}/{string.Join(",", (s.Deck?.Cards ?? Array.Empty<DeckCard>()).Select(d => $"{d.SpellId}x{d.Copies}"))}"));

    private static Run Tried(Run run, MapNode node, int times)
    {
        for (int i = 0; i < times; i++) run = Runs.CountFightTry(run, node);
        return run;
    }

    // ---- (a) the first try rolls exactly as it always did ----

    [Fact]
    public void TheFirstTry_HasTheSameSeedAndTheSameDiceAsAFightThatNeverCountedATry()
    {
        var node = DuelNode();
        var never = RunDuels.Duel(Hero(), node, Pack).Plan;                              // a run with no FightTries at all: today's plan
        var first = RunDuels.Duel(Tried(Hero(), node, 1), node, Pack).Plan;              // the fight starts: count 1

        Assert.Equal(Seed("duel"), never.Seed);                                          // the plan seed IS the old purpose "duel", by hand
        Assert.Equal(never.Seed, first.Seed);                                            // count 1 adds no suffix
        Assert.Equal(Roster(never), Roster(first));
        Assert.Equal(OpeningHand(never), OpeningHand(first));                            // the same dice: the same opening hand through the real build

        // CONTROL: the check can fail. Count 2 (the node entered again) is NOT the first try: another seed.
        var second = RunDuels.Duel(Tried(Hero(), node, 2), node, Pack).Plan;
        Assert.NotEqual(never.Seed, second.Seed);
    }

    [Fact]
    public void TheFirstTry_OfTheBossAndTheDungeonsFights_AlsoRollsAsBefore()
    {
        var boss = Fx.Node(60, EventKind.Boss, 40);
        var dungeon = Fx.Node(40, EventKind.Dungeon, 9);
        var plainBoss = RunDuels.Duel(Hero(), boss, Pack).Plan;                         // no boss characters in this pack: the boss node is an ordinary scaled fight (Against)
        Assert.Equal(Seed("duel", 40), RunDuels.Duel(Tried(Hero(), boss, 1), boss, Pack).Plan.Seed);
        Assert.Equal(plainBoss.Seed, RunDuels.Duel(Tried(Hero(), boss, 1), boss, Pack).Plan.Seed);

        var plain = RunEvents.DungeonFights(Hero(), dungeon, Pack);
        var first = RunEvents.DungeonFights(Tried(Hero(), dungeon, 1), dungeon, Pack);
        for (int i = 0; i < 3; i++) Assert.Equal(plain[i].Duel.Plan.Seed, first[i].Duel.Plan.Seed);
        Assert.Equal(Seed("duel:regular", 9), first[0].Duel.Plan.Seed);                  // each stage keeps its own old purpose
        Assert.Equal(Seed("duel:elite", 9), first[1].Duel.Plan.Seed);
        Assert.Equal(Seed("duel:miniboss", 9), first[2].Duel.Plan.Seed);
    }

    // ---- (b) a node entered again gets other dice, the same enemies ----

    [Fact]
    public void AReEntry_GetsAnotherSeedAndOtherDice_ButTheSameEnemiesAndDecks()
    {
        var node = DuelNode();
        var first = RunDuels.Duel(Tried(Hero(), node, 1), node, Pack).Plan;
        var again = RunDuels.Duel(Tried(Hero(), node, 2), node, Pack).Plan;
        var third = RunDuels.Duel(Tried(Hero(), node, 3), node, Pack).Plan;

        Assert.Equal(Seed("duel"), first.Seed);
        Assert.Equal((-1076114818, -1051707550, -1068485169), (Seed("duel"), Seed("duel#1"), Seed("duel#2")));      // the numbers themselves, pinned: run seed 77, floor 1, node 5
        Assert.Equal(Seed("duel#1"), again.Seed);                                        // the second start is try 1
        Assert.Equal(Seed("duel#2"), third.Seed);                                        // and the third try 2
        Assert.Equal(3, new[] { first.Seed, again.Seed, third.Seed }.Distinct().Count());

        Assert.NotEqual(OpeningHand(first), OpeningHand(again));                         // the dice really are other ones: the opening hand through the real build and engine differs
        Assert.NotEqual(OpeningHand(again), OpeningHand(third));
        Assert.Equal(Roster(first), Roster(again));                                      // ONLY the dice: the same schools, levels and decks (the decks are dealt from the old seed)
        Assert.Equal(Roster(first), Roster(third));

        // CONTROL: the same count is the same fight twice: plans of one try are identical, so the differences above come from the count, not from a roll that drifts.
        var sameAgain = RunDuels.Duel(Tried(Hero(), node, 2), node, Pack).Plan;
        Assert.Equal(again.Seed, sameAgain.Seed);
        Assert.Equal(OpeningHand(again), OpeningHand(sameAgain));
    }

    [Fact]
    public void AReEntry_OfADungeon_ChangesTheDiceOfAllThreeFights_NotTheirEnemies()
    {
        var dungeon = Fx.Node(40, EventKind.Dungeon, 9);
        var first = RunEvents.DungeonFights(Tried(Hero(), dungeon, 1), dungeon, Pack);
        var again = RunEvents.DungeonFights(Tried(Hero(), dungeon, 2), dungeon, Pack);
        string[] stages = { "duel:regular", "duel:elite", "duel:miniboss" };
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(Seed(stages[i], 9), first[i].Duel.Plan.Seed);
            Assert.Equal(Seed(stages[i] + "#1", 9), again[i].Duel.Plan.Seed);
            Assert.Equal(Roster(first[i].Duel.Plan), Roster(again[i].Duel.Plan));
        }
    }

    [Fact]
    public void TheCount_IsPerNode_AndOnlyTheTriedNodeChanges()
    {
        var a = DuelNode(5);
        var b = DuelNode(6);
        var run = Tried(Hero(), a, 2);
        Assert.Equal(new Dictionary<int, int> { [5] = 2 }, run.FightTries);
        Assert.Equal(Seed("duel#1", 5), RunDuels.Duel(run, a, Pack).Plan.Seed);          // node 5 was started twice
        Assert.Equal(Seed("duel", 6), RunDuels.Duel(run, b, Pack).Plan.Seed);           // node 6 was never started: its first try, no suffix (CONTROL: not every node is shifted)
        Assert.Empty(Hero().FightTries);                                                  // the run it came from is not changed (records copy)
    }

    // ---- (c) the save: an old one loads as try 0, a new one keeps the count ----

    [Fact]
    public void ASaveFromBeforeTheField_LoadsAsTryZero_AndANewSaveKeepsTheCount()
    {
        var node = Runs.NextNodes(Runs.New(31, "fire", 1, Pack)).First(n => n.Kind == EventKind.Duel);
        var store = new RunStore(_dir);
        var run = Runs.New(31, "fire", 1, Pack);
        Assert.True(store.Save("Tester", Tried(run, node, 2)));
        string file = Path.Combine(_dir, "rogue-tester.json");
        var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        Assert.True(json.ContainsKey("fightTries"));                                      // CONTROL: the new save really carries the field...
        Assert.Equal(2, json["fightTries"]![node.Id.ToString()]!.GetValue<int>());
        Assert.True(store.TryLoad("Tester", out var kept, out _));
        Assert.Equal(2, kept!.FightTries[node.Id]);                                       // ...and loads it back
        Assert.Equal(Seed2(kept, node, "duel#1"), RunDuels.Duel(kept, node, Pack).Plan.Seed);

        json.Remove("fightTries");                                                        // a save written before this field existed
        File.WriteAllText(file, json.ToJsonString());
        Assert.True(store.TryLoad("Tester", out var old, out string? problem), problem);
        Assert.Empty(old!.FightTries);                                                    // loads fine, no version change (Run.CurrentVersion is still 1)
        Assert.Equal(1, Run.CurrentVersion);
        Assert.Equal(Seed2(old, node, "duel"), RunDuels.Duel(old, node, Pack).Plan.Seed); // treated as try 0: the plan rolls as it always did
    }

    private static int Seed2(Run run, MapNode node, string purpose) => RunSeeds.For(run.Seed, run.Arc, node.Id, purpose);

    // ---- co-op: a run resumed after a quit mid-fight meets the node as its next try, the same on every computer ----

    private static readonly (int, string, string?)[] Pair = { (0, "Ava", "fire"), (1, "Bo", "ice") };

    private static RogueSession Start(int seed) => RogueSession.StartCoop(1, seed, SampleContent.StarterPack, Pair);

    private static MapNode FirstFight(RogueSession s) => s.LegalNodes().First(n => n.Kind == EventKind.Duel);       // a plain Duel node: its seed purpose is exactly "duel"

    private static void Enter(RogueSession s, MapNode node)
    {
        s.VotePath(0, node.Id);
        s.VotePath(1, node.Id);
        s.MoveTo(s.ResolvePath()!.Value);
        Assert.Equal(RoguePhase.Fighting, s.Phase);
    }

    [Fact]
    public void Coop_AResumedRun_EntersTheSameNodeAsTheNextTry_OnEveryComputer()
    {
        const int seed = 4321;
        var store = new RunStore(_dir);
        var host = Start(seed);
        var node = FirstFight(host);
        Enter(host, node);
        Assert.Equal(1, host.RunOf(0).FightTries[node.Id]);                               // every member's run counts the start...
        Assert.Equal(1, host.RunOf(1).FightTries[node.Id]);
        int firstSeed = host.FightPlan().Plan.Seed;
        Assert.Equal(RunSeeds.For(seed, 1, node.Id, "duel"), firstSeed);                  // ...and the first try rolls as before (a party of two: the node's own purpose "duel", or "duel" + stage for the kinds that name one)

        Assert.True(host.SaveAll(store));                                                 // the host saves as the fight starts (Lobby.ApplyRoguePath); the quit mid-fight leaves exactly this on disk
        Assert.True(store.TryLoad("Ava", out var ava, out _));
        Assert.True(store.TryLoad("Bo", out var bo, out _));
        Assert.Equal(1, ava!.FightTries[node.Id]);
        Assert.Null(ava.At);                                                              // the node is not finished: it is still a node the party can enter

        // Two computers resume from the travelled saves and the party picks the same node again.
        var a = Start(seed); a.RestoreRuns(new Dictionary<int, Run> { [0] = ava, [1] = bo! });
        var b = Start(seed); b.RestoreRuns(new Dictionary<int, Run> { [0] = ava, [1] = bo! });
        Enter(a, node);
        Enter(b, node);
        Assert.Equal(2, a.RunOf(0).FightTries[node.Id]);
        Assert.Equal(a.FightPlan().Plan.Seed, b.FightPlan().Plan.Seed);                   // both computers agree on the new dice
        Assert.NotEqual(firstSeed, a.FightPlan().Plan.Seed);                              // and they are not the first try's
        Assert.Equal(Roster(host.FightPlan().Plan), Roster(a.FightPlan().Plan));         // the same enemies and decks

        // CONTROL: a fresh run (no resume) entering the same node is the first try again, with the first try's seed.
        var fresh = Start(seed);
        Enter(fresh, node);
        Assert.Equal(firstSeed, fresh.FightPlan().Plan.Seed);
    }
}
