using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One wizard of a fight as an event page shows it before the fight (0.8.4.2, C7 event pages): who it is and what it is. Nothing here is rolled or decided: it is read
/// from the plan the fight will be played with.</summary>
/// <param name="School">The school of the wizard (always one of the seven or shadow for a character; a plain wizard has its dealt school).</param>
/// <param name="Level">The level it is built at: a character's own, else the seat's exact level, else the plan's.</param>
/// <param name="Name">The character's own name, or null for a plain computer wizard (the page says "Fire wizard"; a plain wizard's first and last name are given when the duel is built).</param>
/// <param name="CharacterId">The id of the character of the card file, or null. A character may have a drawing of its own under this id.</param>
/// <param name="Kind">What a character is to a run (regular, elite, miniboss, boss), or null for a plain wizard.</param>
/// <param name="Elite">True for an elite: a character of the elite kind, or a plain wizard whose slot rolled an elite (<see cref="RunDuelPlan.EnemyElite"/>).</param>
/// <param name="Looks">A variant: the character whose drawing it wears (<c>roguelike.looks</c>), in its own school's colours. Null for anybody else.</param>
public sealed record FightSeatInfo(string School, int Level, string? Name, string? CharacterId, RoguelikeKind? Kind, bool Elite, string? Looks = null);

/// <summary>Read-only views of a <see cref="RunDuelPlan"/> for the event pages: the enemies of side B and the computer teammates of side A. The screens only show them.</summary>
public static class RunFoes
{
    /// <summary>The enemies of the fight, in the order of the plan (side B).</summary>
    public static IReadOnlyList<FightSeatInfo> Foes(RunDuelPlan fight, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(fight);
        ArgumentNullException.ThrowIfNull(pack);
        return fight.Plan.SideB.Select((seat, i) => Info(fight.Plan, seat, i < fight.EnemyElite.Count && fight.EnemyElite[i], pack)).ToArray();
    }

    /// <summary>The computer teammates of the player (side A after the player, who is always the first seat). Empty for a lone player.</summary>
    public static IReadOnlyList<FightSeatInfo> Mates(RunDuelPlan fight, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(fight);
        ArgumentNullException.ThrowIfNull(pack);
        return fight.Plan.SideA.Skip(1).Select(seat => Info(fight.Plan, seat, false, pack)).ToArray();
    }

    /// <summary>[task 7.9] Who stands beside the player at this computer when the party fights: the others of the party under their names, then the computer teammates.</summary>
    public static IReadOnlyList<FightSeatInfo> Beside(Net.RogueView view, int myId, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(view.Ahead);
        return view.Party.Where(m => m.Id != myId).Select(m => new FightSeatInfo(m.School, m.Level, m.Name, null, null, false))
            .Concat(Mates(view.Ahead.Fight, pack).Skip(view.Party.Count - 1)).ToArray();
    }

    /// <summary>The drawing a run's enemy stands as, in the fight and on its tile: <c>foe.&lt;slug&gt;</c> of the character whose looks it wears (a variant), else its own
    /// (<c>rogue.nutcracker-crab</c> is <c>foe.nutcracker-crab</c>). The screens draw it in the enemy's own school's colours; without such a drawing they draw what they did before.</summary>
    public static string DrawingOf(string characterId, string? looks)
    {
        string id = looks ?? characterId;
        return "foe." + (id.StartsWith("rogue.", StringComparison.Ordinal) ? id["rogue.".Length..] : id);
    }

    private static FightSeatInfo Info(DuelPlan plan, SeatPlan seat, bool elite, ContentPack pack)
    {
        if (seat.Character is { } id && pack.Characters.FirstOrDefault(c => c.Id == id) is { } def)
        {
            var kind = def.Roguelike?.Kind;
            return new FightSeatInfo(def.Build.SchoolId, seat.FoeLevel ?? def.Build.Level, def.Build.Name, id, kind, kind == RoguelikeKind.Elite, def.Roguelike?.Looks);
        }
        return new FightSeatInfo(seat.School ?? "", seat.Level ?? plan.Level, null, null, null, elite);
    }
}
