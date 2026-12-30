using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>Somebody in a small duel. <paramref name="Id"/>: whom the match means, <paramref name="Side"/> 0 or 1, <paramref name="Place"/> 0 to 3, <paramref name="FromRound"/>: 1, or the round it comes in.</summary>
internal sealed record LaneFighter(int Id, int Side, int Place, SeatPlan Seat, int FromRound);

/// <summary>A side spell: it lands on somebody of a small duel when this round begins. <paramref name="Who"/>: whom it was thrown at, 0 = whoever needs it most.
/// <paramref name="At"/>: the step it was thrown; the first one thrown lands first.</summary>
internal sealed record LaneThrow(int FromRound, int Side, string Spell, int Who, int At = 0)
{
    /// <summary>Whose pips it were.</summary>
    public int Player { get; init; } = Side;
}

/// <summary>A spell of a small duel, and the health of everybody after it. A side spell comes from <see cref="Outside"/>.</summary>
public sealed record LaneCast(int Who, string SpellId, IReadOnlyList<int> On, bool Landed, IReadOnlyDictionary<int, int> Health)
{
    /// <summary>In place of who cast it: the player of this side, with a side spell.</summary>
    public static int Outside(int side) => int.MaxValue - side;
    /// <summary>The side of the player whose side spell it is, null = somebody in the duel cast it.</summary>
    public int? Thrower => Who >= int.MaxValue - 1 ? int.MaxValue - Who : null;
}

/// <summary>A round of a small duel: what was cast in it and the health everybody has at its end.</summary>
public sealed record LaneRound(int Number, IReadOnlyList<LaneCast> Casts, IReadOnlyDictionary<int, int> Health);

/// <summary>A small duel as far as it was worked out. <paramref name="Winner"/>: the side, null while it goes on past the last of these rounds.</summary>
internal sealed record LaneDuelResult(IReadOnlyList<LaneRound> Rounds, int? Winner);

/// <summary>Works out a small duel with the engine of the game, without a screen. The same fighters and the same seed give the same rounds, and somebody who comes in later changes none of the rounds before: so it is simply
/// worked out again from its start when somebody comes.</summary>
internal static class LaneDuel
{
    /// <summary>A duel in a lane is over after this many rounds, three more for each who came in, never more than <see cref="AtMost"/>. From <see cref="Grows"/> on damage grows.</summary>
    public const int Rounds = 10, ForNewcomer = 3, AtMost = 16, Grows = 7;
    /// <summary>A duel at the wizard has no last round, so there damage grows later: healers and shields can not make it go on for ever.</summary>
    public const int GrowsAtWizard = 15;

    public static int LastRound(int newcomers) => Math.Min(AtMost, Rounds + ForNewcomer * newcomers);

    /// <param name="upTo">Stop after this round even if nobody has won: a duel at the wizard has no last round.</param>
    public static LaneDuelResult WorkOut(ContentPack pack, int seed, IReadOnlyList<LaneFighter> fighters, bool atWizard, int upTo = AtMost, IReadOnlyList<LaneThrow>? thrown = null)
    {
        var first = fighters.Where(f => f.FromRound <= 1).OrderBy(f => f.Side).ThenBy(f => f.Place).ToArray();
        var later = fighters.Where(f => f.FromRound > 1).OrderBy(f => f.FromRound).ThenBy(f => f.Side).ThenBy(f => f.Place).ToArray();
        var plan = new DuelPlan(DuelFormat.PvE, seed, first.Where(f => f.Side == 0).Select(f => f.Seat).ToArray(), first.Where(f => f.Side == 1).Select(f => f.Seat).ToArray())
        { Level = LanePack.Level, BossCheats = false, NoMana = true, DownIsOut = true, GrowsFrom = atWizard ? GrowsAtWizard : Grows };
        int last = atWizard ? upTo : LastRound(later.Length);

        var built = Build(pack, plan);
        var who = new Dictionary<Combatant, int>(ReferenceEqualityComparer.Instance);
        var controllers = new Dictionary<Combatant, IDuelController>(built.Controllers);
        for (int i = 0, a = 0, b = 0; i < first.Length; i++) Knows(first[i], first[i].Side == 0 ? built.State.TeamA[a++] : built.State.TeamB[b++], built.Controllers);
        void Knows(LaneFighter f, Combatant one, IReadOnlyDictionary<Combatant, IDuelController> plays)
        {
            who[one] = f.Id;
            controllers[one] = f.Seat.Character is { } id && LaneCards.Has(id) ? new LaneMonsterController(LaneCards.Of(id).Kind, plays[one]) : plays[one];
        }

        var rounds = new List<LaneRound>();
        var casts = new List<LaneCast>();
        int round = 0;
        Dictionary<int, int> Health() => who.ToDictionary(w => w.Value, w => w.Key.Health);
        void Close()
        {
            if (round > 0) rounds.Add(new LaneRound(round, casts.ToArray(), Health()));
            casts.Clear();
        }

        IReadOnlyList<DuelEngine.Arrival> Come(int now)
        {
            var come = new List<DuelEngine.Arrival>();
            foreach (var f in later.Where(f => f.FromRound == now))
            {
                var alone = Build(pack, plan with { Seed = unchecked(seed * 397 ^ f.Id), SideA = [f.Seat], SideB = [plan.SideB[0] with { Guard = null, Character = plan.SideB[0].Character ?? f.Seat.Character }] });
                var one = alone.State.TeamA[0];
                Knows(f, one, alone.Controllers);
                come.Add(new(one, f.Side, f.Place));
            }
            return come;
        }

        // Nobody of the duel casts a side spell: these two stand for the players, with no charm and no bonus.
        Combatant[] players = [new("Player 1", "balance", 1), new("Player 2", "balance", 1)];
        IEnumerable<DuelEngine.Outside> Land(int now)
        {
            foreach (var t in thrown!.Where(t => t.FromRound == now))
            {
                var mine = who.Where(w => fighters.First(f => f.Id == w.Value).Side == t.Side && !w.Key.IsDefeated).Select(w => w.Key).ToArray();
                var spell = LaneSpells.Of(t.Spell);
                IReadOnlyList<Combatant> reach = mine;
                if (spell.Harms) reach = mine.Length == 0 ? [] : built.State.EnemiesOf(mine[0]);
                yield return new(players[t.Side], spell.Of(pack), LaneSpells.Whom(spell, reach, who.FirstOrDefault(w => w.Value == t.Who).Key));
            }
        }

        var dice = new Dictionary<Combatant, IRandom>(ReferenceEqualityComparer.Instance);
        var engine = new DuelEngine(new SeededRandom(seed))
        {
            TreasureDice = c => dice.TryGetValue(c, out var d) ? d : dice[c] = new SeededRandom(unchecked(seed * 7919 + who[c] * 17 + 3)),
            // Closed here and not when the round begins: whoever comes is not part of the round before.
            Arrivals = now => { Close(); round = 0; return Come(now); },
            FromOutside = thrown is { Count: > 0 } ? Land : null,
        };
        var end = engine.Run(built.State, controllers, last, DuelFormat.PvE, built.StartingTeam, e =>
        {
            switch (e)
            {
                case DuelEvent.RoundStarted r: round = r.Round; break;
                case DuelEvent.SpellCast { Result: var side } when Array.IndexOf(players, side.Caster) is >= 0 and var from:
                    casts.Add(new LaneCast(LaneCast.Outside(from), side.Spell.Id, side.Targets.Where(t => who.ContainsKey(t.Target)).Select(t => who[t.Target]).ToArray(), side.Landed && !side.Targets.All(t => t.StunWasBlocked), Health()));
                    break;
                case DuelEvent.SpellCast { Result: { Outcome: not CastOutcome.Rejected } cast } when who.ContainsKey(cast.Caster):
                    casts.Add(new LaneCast(who[cast.Caster], cast.Spell.PictureKey, cast.Targets.Where(t => who.ContainsKey(t.Target)).Select(t => who[t.Target]).ToArray(), cast.Landed, Health()));
                    break;
            }
        });
        Close();
        if (end.Winner is { } won) return new LaneDuelResult(rounds, ReferenceEquals(won, built.State.TeamA) ? 0 : 1);
        if (built.State.IsOver) return new LaneDuelResult(rounds, 0);                     // both sides fell at once: there is a rule for it so no lane hangs
        if (atWizard) return new LaneDuelResult(rounds, null);
        double Left(IReadOnlyList<Combatant> team) => team.Sum(c => (double)c.Health / c.MaxHealth) / team.Count;
        double left = Left(built.State.TeamA), right = Left(built.State.TeamB);
        return new LaneDuelResult(rounds, left > right ? 0 : right > left ? 1 : new Random(seed).Next(2));
    }

    private static DuelSetup.Built Build(ContentPack pack, DuelPlan plan) => DuelSetup.Build(pack, plan, new Seat(0, 0), _ => throw new InvalidOperationException("Nobody plays in a small duel."));
}
