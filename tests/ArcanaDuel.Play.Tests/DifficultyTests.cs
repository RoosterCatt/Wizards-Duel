using System.Security.Cryptography;
using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// Task 2.1: <c>bool Easy</c> became <see cref="Difficulty"/> (Easy, Medium, Hard). Easy is the old Easy (the greedy controller), Medium is the old
/// not-Easy (the duelist, move for move), and Hard plays as Medium for now. <c>default(Difficulty)</c> is Easy, so every default must say Medium.
/// </summary>
public sealed class DifficultyTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static DuelChoices Choices(Difficulty difficulty, int seed = 1, int side = 3, DuelFormat format = DuelFormat.PvE) =>
        new() { Format = format, SideSize = side, Seed = seed, Difficulty = difficulty };

    private static DuelSetup.Built Build(DuelChoices choices) =>
        DuelSetup.Build(Pack, choices, new DuelistAiController(Array.Empty<Spell>()));

    // ---- 1. the controller each difficulty picks ----

    [Theory]
    [InlineData(Difficulty.Easy, typeof(GreedyAiController), "greedy")]
    [InlineData(Difficulty.Medium, typeof(DuelistAiController), "duelist")]
    [InlineData(Difficulty.Hard, typeof(HardAiController), "hard")]             // Task 2.2: Hard has its own controller now
    public void The_other_side_gets_the_controller_of_its_difficulty_and_your_own_side_always_the_duelist(Difficulty difficulty, Type controller, string kind)
    {
        var built = Build(Choices(difficulty));
        Assert.All(built.State.TeamB, c => Assert.Equal(controller, built.Controllers[c].GetType()));      // exact type: a subclass would not pass
        Assert.All(built.State.TeamA.Skip(1), c => Assert.IsType<DuelistAiController>(built.Controllers[c]));
        Assert.Equal(kind, built.OpponentKind);
    }

    [Fact]
    public void Each_difficulty_builds_its_own_controller()
    {
        // Task 2.2: Hard is no longer the duelist. All three differ.
        string Controllers(Difficulty d) { var b = Build(Choices(d)); return string.Join(",", b.State.TeamB.Select(c => b.Controllers[c].GetType().Name)); }
        Assert.NotEqual(Controllers(Difficulty.Medium), Controllers(Difficulty.Hard));
        Assert.NotEqual(Controllers(Difficulty.Medium), Controllers(Difficulty.Easy));
        Assert.NotEqual(Controllers(Difficulty.Hard), Controllers(Difficulty.Easy));
    }

    [Fact]
    public void A_computer_pick_sets_one_wizard_and_null_leaves_it_to_the_opponent_choice()
    {
        var choices = Choices(Difficulty.Hard, side: 3) with
        {
            Computers = new[]
            {
                new ComputerPick(new Seat(1, 1), Difficulty: Difficulty.Easy),
                new ComputerPick(new Seat(1, 2), School: "ice"),                       // no difficulty of its own
                new ComputerPick(new Seat(0, 1), Difficulty: Difficulty.Easy),         // your own side always plays well: ignored
            },
        };
        var plan = DuelSetup.PlanFor(Pack, choices);
        Assert.Equal(new[] { Difficulty.Hard, Difficulty.Easy, Difficulty.Hard }, plan.SideB.Select(s => s.Difficulty).ToArray());
        Assert.All(plan.SideA, s => Assert.Equal(Difficulty.Medium, s.Difficulty));
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new DuelistAiController(Array.Empty<Spell>()));
        Assert.Equal(new[] { typeof(HardAiController), typeof(GreedyAiController), typeof(HardAiController) },
            built.State.TeamB.Select(c => built.Controllers[c].GetType()).ToArray());
    }

    [Fact]
    public void Every_default_is_Medium_never_the_zero_value_Easy()
    {
        Assert.Equal(Difficulty.Easy, default(Difficulty));                               // the trap itself
        Assert.Equal(Difficulty.Medium, new DuelChoices().Difficulty);
        Assert.Equal(Difficulty.Medium, new SeatPlan("fire").Difficulty);
        Assert.Equal(Difficulty.Medium, new SeatPlan(null, "Ann").Difficulty);
        Assert.Null(new ComputerPick(new Seat(1, 0)).Difficulty);                         // null = as the Opponent choice says
        Assert.Equal(Difficulty.Medium, DuelSetup.PlanFor(Pack, new DuelChoices { Seed = 3, SideSize = 2 }).SideB[0].Difficulty);
        var built = Build(new DuelChoices { Seed = 3, SideSize = 2 });
        Assert.All(built.State.TeamB, c => Assert.IsType<DuelistAiController>(built.Controllers[c]));           // a choice nobody made plays as before: the duelist
    }

    [Fact]
    public void The_computer_that_takes_over_for_somebody_who_left_plays_as_Medium()
    {
        Assert.IsType<DuelistAiController>(DuelSetup.TakeOver(Pack, "fire", DuelFormat.PvE, 50));
    }

    // ---- the lobby's difficulty ----

    private static LobbyPerson P(int id, int team, int position) => new(id, $"P{id}", "fire", new Seat(team, position), true, false);

    [Fact]
    public void A_lobby_gives_its_difficulty_to_the_computers_it_always_did_and_Medium_to_the_rest()
    {
        // No people on side 1: its computers play as the lobby says; the people's own side gets the standard helper.
        var side0Only = new LobbyState(DuelFormat.PvE, 2, Difficulty.Hard, new[] { P(0, 0, 0) }).Plan(5);
        Assert.Equal(Difficulty.Medium, side0Only.SideA[1].Difficulty);
        Assert.All(side0Only.SideB, s => Assert.Equal(Difficulty.Hard, s.Difficulty));
        // People on both sides: every computer wizard plays the same way, the lobby's.
        var both = new LobbyState(DuelFormat.PvE, 2, Difficulty.Easy, new[] { P(0, 0, 0), P(1, 1, 0) }).Plan(5);
        Assert.Equal(Difficulty.Easy, both.SideA[1].Difficulty);
        Assert.Equal(Difficulty.Easy, both.SideB[1].Difficulty);
        // CONTROL: the same lobby at Medium is Medium everywhere.
        var medium = new LobbyState(DuelFormat.PvE, 2, Difficulty.Medium, new[] { P(0, 0, 0), P(1, 1, 0) }).Plan(5);
        Assert.All(medium.SideA.Concat(medium.SideB), s => Assert.Equal(Difficulty.Medium, s.Difficulty));
    }

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Medium)]
    [InlineData(Difficulty.Hard)]
    public void The_lobby_state_travels_with_its_difficulty_as_a_string(Difficulty difficulty)
    {
        var state = new LobbyState(DuelFormat.PvE, 2, difficulty, new[] { P(0, 0, 0) })
            { Computers = new[] { new ComputerPick(new Seat(1, 0), "ice", Difficulty: difficulty) } };
        var line = new NetMessage.LobbyIs(state).ToLine();
        string text = Encoding.UTF8.GetString(line);
        Assert.Contains($"\"difficulty\":\"{difficulty}\"", text);          // by name, not by number
        var back = Assert.IsType<NetMessage.LobbyIs>(NetMessage.Parse(line));
        Assert.Equal(difficulty, back.Lobby.Difficulty);
        Assert.Equal(difficulty, back.Lobby.Computers![0].Difficulty);
    }

    // ---- the badges: only Easy is Gentle ----

    [Fact]
    public void A_host_lobby_starts_at_the_difficulty_it_is_given_and_changes_it()
    {
        foreach (var difficulty in Enum.GetValues<Difficulty>())
        {
            var host = HostLobby.Alone(Pack, "Hosty", new DuelChoices { Difficulty = difficulty, SideSize = 1 }, out string? why);
            Assert.True(host is not null, why);
            using (host)
            {
                Assert.Equal(difficulty, host.State.Difficulty);
                foreach (var other in Enum.GetValues<Difficulty>().Where(d => d != difficulty))
                {
                    host.SetRules(DuelFormat.PvE, 1, other);
                    Assert.Equal(other, host.State.Difficulty);
                }
            }
        }
    }

    // ---- 3. Medium and Easy play move for move as the bool did ----

    /// <summary>A cast's line has one field more since the values below were measured (pip conversion, 0.8.4.4). Nobody here has a rating, so it is always this, and is left out.
    /// A pip that does come back would stay in the line and change the hash.</summary>
    private const string LaterField = ", PipReturned = False";

    /// <summary>The same for an enchant on a cast card: it prints the number for shields since 0.8.4.4, and nobody here has such an enchant.</summary>
    private const string LaterShield = ", Shield = 0, Protects = ";

    /// <summary>And for the healing past full health, which a cast keeps for the badges since 2026-12-22. It prints as the name of its type, never as numbers, and nothing in a duel reads it.</summary>
    private static readonly string LaterOverheal = $", Overheal = {new Dictionary<Combatant, int>()}";

    /// <summary>And for the school of the enchant card, which a cast card keeps for the screens since 0.8.5.1 (a sign made stronger gets an edge in that colour). No rule reads it:
    /// without this field both hashes are the old ones.</summary>
    private const string LaterEnchantSchool = ", EnchantSchool = [a-z]*";

    /// <summary>Every step of a duel of computers, hashed: the event lines, the rounds and every wizard's health at the end.</summary>
    internal static string Pin(Func<int, DuelChoices> choicesOf, int seeds = 50)
    {
        var all = new StringBuilder();
        for (int seed = 1; seed <= seeds; seed++)
        {
            var plan = DuelSetup.PlanFor(Pack, choicesOf(seed));
            plan = plan with { SideA = plan.SideA.Select(s => s with { Person = null }).ToArray() };
            var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => throw new InvalidOperationException("no people here"));
            var dice = new Dictionary<Combatant, IRandom>(ReferenceEqualityComparer.Instance);
            var engine = new DuelEngine(new SeededRandom(plan.Seed))
            {
                TreasureDice = c => dice.TryGetValue(c, out var d) ? d : dice[c] = DuelSession.TreasureDiceFor(plan.Seed, built.Seats.Turn(built.Seats.SeatOf(c))),
            };
            all.Append(seed).Append(':');
            var end = engine.Run(built.State, built.Controllers, DuelSession.MaxRounds, plan.Format, built.StartingTeam, e => all.Append(System.Text.RegularExpressions.Regex.Replace(e.ToString()!, LaterEnchantSchool, "").Replace(LaterField, "").Replace(LaterShield, ", Protects = ").Replace(LaterOverheal, "")).Append('|'));
            all.Append(end.Rounds).Append(':').Append(string.Join(",", built.State.TeamA.Concat(built.State.TeamB).Where(c => c.AsMinion is null).Select(c => c.Health))).Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(all.ToString())))[..24];
    }

    private static DuelChoices Mixed(int seed, Difficulty difficulty) =>
        new() { Seed = seed, SideSize = 1 + seed % 3, Format = seed % 2 == 0 ? DuelFormat.PvE : DuelFormat.PvPAlternating, Difficulty = difficulty };

    // The two values below were measured on the code BEFORE Task 2.1 (base 6de7d51, with EasyOpponent = false / true), then re-measured here.
    // 2026-12-22 RE-PINNED: minions in PvE choose at the start of the round now (user, DuelEngine.ResolvePvE). PROVEN by A/B: with that one line off both are the old
    // 489B8872C89E1B86E874B6CB and 57281384CBC5757FF8ACD198 again.
    private const string MediumBefore = "9DC29A22E2579BEAFA1792D0";
    private const string EasyBefore = "A2949B0B29615F46D5B221DC";

    [Fact]
    public void Medium_plays_move_for_move_as_the_old_not_Easy_over_50_seeds()
    {
        Assert.Equal(MediumBefore, Pin(s => Mixed(s, Difficulty.Medium)));
    }

    [Fact]
    public void Easy_plays_move_for_move_as_the_old_Easy_over_50_seeds()
    {
        Assert.Equal(EasyBefore, Pin(s => Mixed(s, Difficulty.Easy)));
    }

    [Fact]
    public void Hard_now_plays_differently_from_Medium_and_Easy_and_is_repeatable()
    {
        // Task 2.2: Hard diverges from Medium. Each difficulty gives its own duel, and Hard is deterministic.
        string medium = Pin(s => Mixed(s, Difficulty.Medium), 12);
        string hard = Pin(s => Mixed(s, Difficulty.Hard), 12);
        string easy = Pin(s => Mixed(s, Difficulty.Easy), 12);
        Assert.NotEqual(medium, hard);
        Assert.NotEqual(medium, easy);
        Assert.NotEqual(hard, easy);
        Assert.Equal(hard, Pin(s => Mixed(s, Difficulty.Hard), 12));               // repeatable: identical seeds -> identical duel
    }
}
