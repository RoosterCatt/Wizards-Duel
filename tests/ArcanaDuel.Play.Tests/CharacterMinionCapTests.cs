using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Tests;

/// <summary>Item GN (user): a content character (a roguelike enemy, a boss) has one minion at most, a Myth one too; a generated wizard or a player keeps Myth's three.
/// The marker is <see cref="Combatant.IsCharacter"/>, set by <see cref="DuelSetup.Build"/> for a <see cref="SeatPlan.Character"/> seat and for nobody else.</summary>
public sealed class CharacterMinionCapTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private sealed class Passer : IDuelController
    {
        public DuelAction SelectAction(DuelState duel, Combatant actor) => DuelAction.Pass;
    }

    private static DuelSetup.Built Build(DuelPlan plan) => DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => new Passer());

    [Fact]
    public void A_character_seat_is_marked_and_a_plain_wizard_or_a_player_is_not()
    {
        // Side A: the player (Myth) and a Myth computer wizard. Side B: a Myth character (the roguelike hall monitor) and a plain Myth wizard.
        var plan = new DuelPlan(DuelFormat.PvE, 7, [new SeatPlan("myth", Person: "Cleo"), new SeatPlan("myth")],
                                                   [new SeatPlan(null) { Character = "rogue.one-eyed-hall-monitor" }, new SeatPlan("myth")]);
        var built = Build(plan);
        var (player, wizard, character, plainFoe) = (built.State.TeamA[0], built.State.TeamA[1], built.State.TeamB[0], built.State.TeamB[1]);

        Assert.Equal("One-Eyed Hall Monitor", character.Name);
        Assert.True(character.IsCharacter);
        Assert.False(player.IsCharacter);
        Assert.False(wizard.IsCharacter);
        Assert.False(plainFoe.IsCharacter);
        // The same school, the other seat kind: the character has one, the rest keep Myth's three (CONTROL: all four are Myth).
        Assert.All(new[] { player, wizard, character, plainFoe }, c => Assert.Equal("myth", c.OwnSchoolId));
        Assert.Equal(1, DuelState.MostMinions(character));
        Assert.Equal([DuelState.MythMinions, DuelState.MythMinions, DuelState.MythMinions], new[] { player, wizard, plainFoe }.Select(DuelState.MostMinions));
    }

    [Fact]
    public void The_myth_boss_of_the_boss_fight_has_one_and_the_myth_wizards_beside_it_keep_three()
    {
        // 4 against 8: the player's Myth wizard (side A) keeps three; boss.myth (side B) is a character and has one.
        var built = Build(BossFights.PlanFor(Pack, new BossChoices { School = "myth", Seed = 3, PlayerName = "Cleo" }));
        Assert.All(built.State.TeamB, b => Assert.True(b.IsCharacter));
        var mythBoss = built.State.TeamB[BossFights.Schools.ToList().IndexOf("myth")];
        Assert.Equal(("myth", 1), (mythBoss.OwnSchoolId, DuelState.MostMinions(mythBoss)));
        Assert.All(built.State.TeamA, w => Assert.False(w.IsCharacter));
        Assert.Equal(DuelState.MythMinions, DuelState.MostMinions(built.State.TeamA[0]));
    }
}
