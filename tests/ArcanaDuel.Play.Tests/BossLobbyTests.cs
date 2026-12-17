using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// FIX 2 (boss battles in the online lobby), play-core half. A host and a guest fight the eight bosses (boss-4v8.md) over real
/// sockets; both computers build the duel from the same plan and seed and agree to the end. With two determinism controls (same
/// seed gives the same duel; a corrupted boss order or seed is a different duel) and a check that no boss numbers changed.
/// </summary>
public sealed class BossLobbyTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(60);
    private readonly List<IDisposable> _open = new();

    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host(string name = "Hosty", string? school = "fire")
    {
        var lobby = HostLobby.Open(Pack, name, new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 1, PlayerSchool = school }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string? school = "ice")
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done())
        {
            Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}");
            await Task.Delay(5);
        }
    }

    private static List<LobbyEvent> Drain(Lobby lobby)
    {
        var list = new List<LobbyEvent>();
        while (lobby.TryTake() is { } e) list.Add(e);
        return list;
    }

    private static async Task<LobbyEvent.DuelStarted> Started(Lobby lobby)
    {
        LobbyEvent.DuelStarted? found = null;
        await Until(() => (found = Drain(lobby).OfType<LobbyEvent.DuelStarted>().FirstOrDefault() ?? found) is not null, "the duel starts");
        return found!;
    }

    private static Task<List<DuelStep>> Play(LobbyEvent.DuelStarted duel, int seed) =>
        Task.Factory.StartNew(() =>
        {
            var steps = new List<DuelStep>();
            new AutoPlayer(duel.Session, AutoPlayer.Policy.Random, seed).Run(Long, steps.Add);
            return steps;
        }, TaskCreationOptions.LongRunning);

    private static DuelStep.DuelOver Over(List<DuelStep> steps) => Assert.IsType<DuelStep.DuelOver>(steps[^1]);

    /// <summary>The end state as both sides on team 0 see it (health per seat); the same string means the same duel ended.</summary>
    private static string EndSig(DuelStep.DuelOver over) =>
        $"winner={over.Winner};" + string.Join(",", over.After.Wizards
            .OrderBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position).Select(w => $"{w.Seat.Team}.{w.Seat.Position}:{w.Health}"));

    // ---- the required end-to-end boss duel over the net ----

    [Theory]
    [InlineData(BossMode.Challenge)]
    [InlineData(BossMode.Standard)]
    public async Task Host_and_guest_fight_the_eight_bosses_and_agree_to_the_end(BossMode mode)
    {
        var host = Host();
        var guest = await Guest(host, "Ben", "storm");
        await Until(() => host.State.People.Count == 2, "Ben is there");

        host.SetBoss(mode);
        // The guest sees the boss mode travel in its own copy of the lobby, and is reseated onto team 0.
        await Until(() => guest.State.Boss == mode, "Ben sees the boss lobby");
        Assert.Equal(mode, host.State.Boss);
        Assert.Equal(DuelFormat.PvE, guest.State.Format);
        Assert.Equal(BossFights.Wizards, guest.State.SideSize);
        await Until(() => guest.Me.Place.Team == 0, "Ben sits on the wizards' side");
        Assert.All(host.State.People, p => Assert.Equal(0, p.Place.Team));

        guest.SetReady(true);
        await Until(() => host.State.WhyNotStart() is null, "everybody is ready");
        Assert.Null(host.StartDuel(seed: 20260));

        var (a, b) = (await Started(host), await Started(guest));

        // (2) The plan on BOTH computers: side B is the eight bosses in the right mode, side A is the people and the computer fill.
        foreach (var plan in new[] { a.Plan, b.Plan })
        {
            Assert.Equal(DuelFormat.PvE, plan.Format);
            Assert.Equal(BossFights.Level, plan.Level);                 // 150
            Assert.False(plan.FastPvP);
            Assert.Equal(1, plan.SplitTeam);
            Assert.Equal(0, plan.StartingTeam);
            Assert.Equal(BossFights.Wizards, plan.SideA.Count);         // 4 wizard seats
            Assert.Equal(8, plan.SideB.Count);                          // the eight bosses
            for (int i = 0; i < BossFights.Schools.Count; i++)
            {
                var boss = plan.SideB[i];
                Assert.Null(boss.Person);
                Assert.Equal(BossFights.IdOf(BossFights.Schools[i], mode), boss.Character);
                Assert.Equal(mode == BossMode.Challenge, boss.Character!.EndsWith(".challenge", StringComparison.Ordinal));
            }
            Assert.Equal(new[] { "Hosty", "Ben" }, plan.SideA.Where(s => s.Person is not null).Select(s => s.Person).ToArray());
            Assert.All(plan.SideA.Skip(2), s => Assert.Null(s.Person));  // the two empty wizard seats are computer helpers
        }
        // The two computers received the same boss line-up (round-trip of the whole boss plan).
        Assert.Equal(a.Plan.SideB.Select(s => s.Character), b.Plan.SideB.Select(s => s.Character));

        // (1) Both run their own engine from the same plan + seed and reach the same end.
        var (seenA, seenB) = (Play(a, 1), Play(b, 2));
        await Task.WhenAll(seenA, seenB);
        var (endA, endB) = (Over(await seenA), Over(await seenB));
        Assert.Equal(DuelEnding.Fought, endA.Ending);                   // fought to the end, not broken off
        Assert.True(endA.Counts);                                       // a real result, so the two did NOT diverge
        Assert.Equal(endA.Winner, endB.Winner);                         // both humans are on team 0, so winners compare directly
        Assert.Equal(EndSig(endA), EndSig(endB));
    }

    // ---- determinism controls (independent re-derivation at the plan + engine level) ----

    /// <summary>The 4-vs-8 boss plan the lobby builds, but with the people turned into computers so it can be fought headless and
    /// replayed. The seat line-up and bosses are exactly what <see cref="LobbyState.Plan"/> makes for a boss lobby.</summary>
    private static DuelPlan ComputerBossPlan(BossMode mode, int seed)
    {
        var people = new[]
        {
            new LobbyPerson(0, "Hosty", "fire", new Seat(0, 0), true, false),
            new LobbyPerson(1, "Ben", "ice", new Seat(0, 1), true, false),
        };
        var plan = new LobbyState(DuelFormat.PvE, BossFights.Wizards, Difficulty: Difficulty.Medium, people) { Boss = mode }.Plan(seed);
        return plan with { SideA = plan.SideA.Select(s => s with { Person = null }).ToArray() };
    }

    /// <summary>The whole duel of a plan, replayed off its own (seeded) computer play, as one string: same string means the same duel.</summary>
    private static string Trace(DuelPlan plan)
    {
        using var session = DuelSession.Watch(Pack, plan);
        var steps = new List<DuelStep>();
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < Long)
        {
            if (session.TryTake() is not { } s) { Thread.Sleep(1); continue; }
            steps.Add(s);
            session.Finished(s);
            if (s is DuelStep.DuelOver) break;
        }
        var over = Assert.IsType<DuelStep.DuelOver>(steps[^1]);
        return $"{over.Winner}|" + string.Join(";", steps.Select(s => s.GetType().Name + ":" + string.Join(",",
            s.After.Wizards.OrderBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position).Select(w => $"{w.Seat.Team}.{w.Seat.Position}={w.Health}"))));
    }

    [Theory]
    [InlineData(BossMode.Challenge)]
    [InlineData(BossMode.Standard)]
    public void Same_seed_is_the_same_boss_duel_and_a_different_seed_may_differ(BossMode mode)
    {
        var plan = ComputerBossPlan(mode, 777);
        string once = Trace(plan);
        Assert.Equal(once, Trace(ComputerBossPlan(mode, 777)));          // same seed -> the very same duel, rebuilt from scratch

        // Tournament.Fight is a second, independent engine run: its winner must match the replayed trace's winner.
        Assert.Equal(Tournament.Fight(Pack, plan), Over(Replay(plan)).Winner);

        // A different seed is ALLOWED to differ; show the seed is load-bearing (at least one nearby seed gives another duel).
        Assert.Contains(Enumerable.Range(778, 6), s => Trace(ComputerBossPlan(mode, s)) != once);
    }

    private static List<DuelStep> Replay(DuelPlan plan)
    {
        using var session = DuelSession.Watch(Pack, plan);
        var steps = new List<DuelStep>();
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < Long)
        {
            if (session.TryTake() is not { } s) { Thread.Sleep(1); continue; }
            steps.Add(s);
            session.Finished(s);
            if (s is DuelStep.DuelOver) break;
        }
        return steps;
    }

    [Fact]
    public void A_corrupted_boss_order_or_seed_is_a_different_duel_that_would_be_caught()
    {
        // The two computers only agree while their plans match. These are the exact ways one side could be corrupted.
        var plan = ComputerBossPlan(BossMode.Challenge, 4242);
        string good = Trace(plan);
        Assert.Equal(good, Trace(plan));                                 // restored: the control passes

        var reversedBosses = plan with { SideB = plan.SideB.Reverse().ToArray() };
        Assert.NotEqual(good, Trace(reversedBosses));                    // a different boss order -> a different duel (would diverge)

        var wrongSeed = plan with { Seed = plan.Seed + 1 };
        Assert.NotEqual(good, Trace(wrongSeed));                         // a different seed -> a different duel (would diverge)
    }

    // ---- no balance change: the bosses come straight from the pack, unchanged ----

    [Theory]
    [InlineData(BossMode.Challenge)]
    [InlineData(BossMode.Standard)]
    public void The_boss_characters_and_mode_are_exactly_what_the_pack_defines(BossMode mode)
    {
        Assert.True(BossFights.IsReady(Pack, mode), "the pack must hold the eight bosses of this mode");
        var plan = ComputerBossPlan(mode, 1);
        // Every boss seat is a character of the pack (its own numbers, deck and cheats), named by BossFights.IdOf; nothing is rolled for it.
        Assert.Equal(BossFights.Schools.Select(s => BossFights.IdOf(s, mode)).ToArray(), plan.SideB.Select(s => s.Character).ToArray());
        Assert.All(plan.SideB, s =>
        {
            Assert.Null(s.School);
            Assert.Null(s.Deck);                                         // the boss's own deck comes from its CharacterDef, not the plan
            Assert.Null(s.Person);
            Assert.NotNull(Pack.Characters.FirstOrDefault(c => c.Id == s.Character && c.Build.Deck is not null));
        });
    }
}
