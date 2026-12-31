using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>A minion of the wizard as Monster Duels has it (user, 2026-12-30: "we should also separate minions from if they attack, they heal, they defend, or if they support. And then also we should give them a buff"):
/// what it costs, its type, its health and power here, and the spells it casts one after the other. "self:" before a spell: it keeps that one for itself.</summary>
public sealed record LaneMinion(string Id, int Cost, LaneKind Kind, int Health, int Power, IReadOnlyList<string> Spells);

/// <summary>The minions of Monster Duels (lane-minions.json). In every other mode they are as before.</summary>
public static class LaneMinions
{
    /// <summary>The cheapest first.</summary>
    public static IReadOnlyList<LaneMinion> All => LaneNumbers.Now.Minions;
    public static LaneMinion Of(string id) => LaneNumbers.Now.Minion[id];
    public static bool Has(string id) => LaneNumbers.Now.Minion.ContainsKey(id);

    /// <summary>The minion with the spells it has here, its power in their numbers. Its picture and name stay.</summary>
    internal static MinionKind Build(ContentPack pack, MinionKind kind, LaneMinion mine) => kind with
    {
        Ways = [mine.Spells.Select(s => s.StartsWith("self:", StringComparison.Ordinal) ? (Id: s[5..], Aim: MinionAim.Self) : (Id: s, Aim: MinionAim.Wizard))
            .Select(s => new MinionStep([LaneWords.Sized(pack.AnySpell(s.Id) ?? pack.MinionSpells.First(m => m.Id == s.Id), mine.Power)]) { Aim = s.Aim }).ToArray()],
    };
}
