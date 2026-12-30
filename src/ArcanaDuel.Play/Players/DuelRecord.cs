using System.Text.Json;
using System.Text.Json.Serialization;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

public enum DuelResult { Won, Lost, Drawn, Fled }

/// <summary>Who was on the other side.</summary>
public enum OpponentKind
{
    /// <summary>Computer wizards that play simply.</summary>
    Gentle,
    /// <summary>Computer wizards that think ahead.</summary>
    Hard,
    /// <summary>At least one person.</summary>
    People,
}

/// <summary>One finished duel of one player. All numbers are what the player's own wizard did or took. Every statistic is worked out from
/// these, so a new one also covers the duels already played.</summary>
public sealed record DuelRecord
{
    public DateTime WhenUtc { get; init; }
    public DuelResult Result { get; init; }
    public DuelFormat Format { get; init; }
    public int SideSize { get; init; }
    /// <summary>The level of the wizards. Duels from before there was a choice were all at the default.</summary>
    public int Level { get; init; } = WizardLevels.Default;
    public OpponentKind Opponent { get; init; }
    public string School { get; init; } = "";
    /// <summary>The name of the deck. null in duels from before there were own decks, and for a deck nobody picked.</summary>
    public string? Deck { get; init; }
    /// <summary>The schools of the other side, in their places.</summary>
    public IReadOnlyList<string> Against { get; init; } = Array.Empty<string>();
    /// <summary>Usernames on the other side, and on the player's own.</summary>
    public IReadOnlyList<string> PeopleAgainst { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> PeopleWith { get; init; } = Array.Empty<string>();
    public int Rounds { get; init; }
    public int DamageDealt { get; init; }
    public int DamageTaken { get; init; }
    /// <summary>Health that was really given back. What goes past full health is only in <see cref="BiggestHeal"/>.</summary>
    public int Healing { get; init; }
    /// <summary>The most damage one cast did to one wizard.</summary>
    public int BiggestHit { get; init; }
    public string? BiggestHitSpell { get; init; }
    /// <summary>Enemies the player's wizard brought down.</summary>
    public int Knockouts { get; init; }
    public int TimesDown { get; init; }
    /// <summary>Spells that landed.</summary>
    public int Casts { get; init; }
    public int Fizzles { get; init; }
    public int Criticals { get; init; }
    /// <summary>How often each spell landed, by spell id.</summary>
    public IReadOnlyDictionary<string, int> Spells { get; init; } = new Dictionary<string, int>();
    /// <summary>The most one spell of the player's wizard healed one wizard (its caster included), also past full health since 2026-12-22.</summary>
    public int BiggestHeal { get; init; }
    /// <summary>Enemy hits on the player's wizard that its shields, wards and resist brought to 0.</summary>
    public int ZeroHits { get; init; }
    /// <summary>The badge rules the duel was played under: 0 before update 0.8.4.1, when every duel counted; 1 since, when only duels against
    /// Hard computers and people count (user, 0.8.4.1, item 4). Badges earned under the old rules stay (<see cref="Badges.FromBefore"/>).</summary>
    public int BadgeRules { get; init; }

    /// <summary>[task 5.5] A boss fight played with "Boss cheats" off (<see cref="DuelPlan.BossCheats"/>): it earns no badge (<see cref="Badges.Counting"/>). false in every duel of before.</summary>
    public bool BossCheatsOff { get; init; }

    /// <summary>[user 2026-12-25] A fight of a run without mana (<see cref="DuelPlan.NoMana"/>): it earns no badge (<see cref="Badges.Counting"/>). false in every duel of before, which keeps its badges.</summary>
    public bool ManaOff { get; init; }

    /// <summary>[user 2026-12-29] A boss fight on Challenge (<see cref="BossMode.Challenge"/>). false in every duel of before: how hard the bosses were was not written down.</summary>
    public bool BossChallenge { get; init; }

    /// <summary>[user 2026-12-29] Played while everything was unlocked (<see cref="Unlocks"/>): it earns no badge (<see cref="Badges.Counting"/>). false in every duel of before.</summary>
    public bool AllOpen { get; init; }

    /// <summary>The enemies of the Roguelike and of career mode this won duel beat, by character id. They go on the player's own list (<see cref="Player.Beaten"/>), not into the record.</summary>
    [JsonIgnore] public IReadOnlyList<string> Beaten { get; init; } = Array.Empty<string>();

    /// <summary>What a later version of the game counted. All versions share the file, so it is written back as it was. A new count gets a
    /// field of its own here; a new value in one of the enums above would make older versions put the whole file aside.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? FromLater { get; init; }
}

/// <summary>Counts one duel for the player at this computer, from the steps the screen gets anyway. Give it every step once, in order.</summary>
public sealed class DuelTally
{
    private readonly DuelPlan _plan;
    private readonly int _ownTeam;
    private readonly string? _deck;
    private readonly Func<IReadOnlyList<DuelJoin>>? _joins;
    private readonly Dictionary<string, int> _spells = new();
    private DuelRecord _sum = new();

    /// <param name="own">The player's place in the plan.</param>
    /// <param name="joins">Who came into the duel later (<see cref="DuelSession.Joins"/>), each perhaps with one more enemy.</param>
    public DuelTally(DuelPlan plan, Seat own, Func<IReadOnlyList<DuelJoin>>? joins = null)
    {
        _joins = joins;
        _plan = plan ?? throw new ArgumentNullException(nameof(plan));
        _ownTeam = own.Team;
        _deck = plan.At(own).Deck?.Name;
    }

    /// <summary>The finished duel; null until it is over, and for one that broke off without a result.</summary>
    public DuelRecord? Finished { get; private set; }

    public void Add(DuelStep step)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (Finished is not null) return;
        var me = step.After.Player.Seat;
        switch (step)
        {
            case DuelStep.Cast c:
                AddCast(c, me);
                break;

            case DuelStep.OverTimeTicked t:
                bool mine = t.Source == me, enemy = t.Seat.Team != me.Team;
                if (t.IsHeal) { if (mine) _sum = _sum with { Healing = _sum.Healing + t.Amount }; break; }
                if (t.Seat == me) _sum = _sum with { DamageTaken = _sum.DamageTaken + t.Amount };
                if (mine && enemy)
                {
                    bool fell = step.Before[t.Seat] is { IsDefeated: false, Minion: null } && step.After[t.Seat].IsDefeated;
                    _sum = _sum with { DamageDealt = _sum.DamageDealt + t.Amount, Knockouts = _sum.Knockouts + (fell ? 1 : 0) };
                }
                break;

            case DuelStep.Defeated d when d.Seat == me:
                _sum = _sum with { TimesDown = _sum.TimesDown + 1 };
                break;

            case DuelStep.DuelOver over:
                if (over.Counts) Finished = Finish(over);
                break;
        }
    }

    private void AddCast(DuelStep.Cast c, Seat me)
    {
        _sum = _sum with { DamageTaken = _sum.DamageTaken + c.Hits.Where(h => h.Target == me).Sum(h => h.Damage) };
        // An enemy's damage spell that landed on the player's wizard and did nothing to it: its shields and wards took it all.
        if (c.Caster.Team != me.Team && c.Outcome == CastOutcome.Resolved && c.Spell.IsDamaging && c.Before.Wizards.Any(w => w.Seat == me && !w.IsDefeated))
            _sum = _sum with { ZeroHits = _sum.ZeroHits + c.Hits.Count(h => h.Target == me && h.Damage == 0 && h.Healing == 0 && h.Drained == 0 && !h.Revived) };
        if (c.Caster != me) return;
        if (c.Outcome == CastOutcome.Fizzled) { _sum = _sum with { Fizzles = _sum.Fizzles + 1 }; return; }
        if (c.Outcome != CastOutcome.Resolved) return;

        _spells[c.Spell.Id] = _spells.GetValueOrDefault(c.Spell.Id) + 1;
        var hits = c.Hits.Where(h => h.Target.Team != me.Team).ToList();
        int best = hits.Select(h => h.Damage).DefaultIfEmpty(0).Max();
        // All of it counts, also what went past full health (user, 2026-12-22); the caster has what was cast on it and what the spell gave it besides.
        int Got(Seat who) => c.Hits.Where(h => h.Target == who).Sum(h => h.Healing) + (who == me ? c.CasterHealing : 0) + c.Overheal.GetValueOrDefault(who);
        int heal = c.Hits.Select(h => h.Target).Append(me).Max(Got);
        _sum = _sum with
        {
            Casts = _sum.Casts + 1,
            Criticals = _sum.Criticals + (c.Hits.Any(h => h.Crit) ? 1 : 0),
            DamageDealt = _sum.DamageDealt + hits.Sum(h => h.Damage),
            // CasterHealing is drains and what the spell gives its caster besides; a heal on a target (the caster included) is in the hits.
            Healing = _sum.Healing + c.Hits.Sum(h => h.Healing) + c.CasterHealing,
            Knockouts = _sum.Knockouts + hits.Count(h => h.Defeated && c.Before.Wizards.All(w => w.Seat != h.Target || w.Minion is null)),
            BiggestHit = Math.Max(_sum.BiggestHit, best),
            BiggestHitSpell = best > _sum.BiggestHit ? c.Spell.Id : _sum.BiggestHitSpell,
            BiggestHeal = Math.Max(_sum.BiggestHeal, heal),
        };
    }

    private DuelRecord Finish(DuelStep.DuelOver over)
    {
        var mine = _ownTeam == 0 ? _plan.SideA : _plan.SideB;
        var theirs = _ownTeam == 0 ? _plan.SideB : _plan.SideA;
        var view = over.After;
        string self = view.Player.Name;
        return _sum with
        {
            WhenUtc = DateTime.UtcNow,
            Result = over.Fled ? DuelResult.Fled : over.Winner switch { 0 => DuelResult.Won, 1 => DuelResult.Lost, _ => DuelResult.Drawn },
            Format = _plan.Format,
            SideSize = mine.Count,
            Level = _plan.Level,
            Opponent = theirs.Any(s => s.Person is not null) ? OpponentKind.People
                : theirs.All(s => s.Difficulty == Difficulty.Easy) ? OpponentKind.Gentle : OpponentKind.Hard,
            School = view.Player.OwnSchoolId,
            Deck = _deck,
            Against = view.People.Where(w => w.Seat.Team == 1).OrderBy(w => w.Seat.Position).Select(w => w.OwnSchoolId).ToArray(),
            PeopleAgainst = theirs.Where(s => !string.IsNullOrEmpty(s.Person)).Select(s => s.Person!).ToArray(),
            PeopleWith = mine.Where(s => !string.IsNullOrEmpty(s.Person) && !PlayerName.Same(s.Person, self)).Select(s => s.Person!).ToArray(),
            Rounds = over.Rounds,
            Spells = _spells,
            BadgeRules = 1,
            BossCheatsOff = !_plan.BossCheats,
            ManaOff = _plan.NoMana,
            Beaten = over.Fled || over.Winner != 0 ? Array.Empty<string>()
                : theirs.Concat((_joins?.Invoke() ?? Array.Empty<DuelJoin>()).Select(j => j.Enemy).OfType<SeatPlan>()).Select(s => s.Character).OfType<string>().Where(Unlocks.IsMonster).Distinct().ToArray(),
            BossChallenge = theirs.Select(s => s.Character).SequenceEqual(BossFights.Schools.Select(s => BossFights.IdOf(s, BossMode.Challenge))),
        };
    }
}

/// <summary>One finished tournament of one player. Its duels are also counted one by one, like any others.</summary>
public sealed record TournamentRecord
{
    public DateTime WhenUtc { get; init; }
    /// <summary>1 = won it.</summary>
    public int Place { get; init; }
    public int Entrants { get; init; }
    public int Lives { get; init; }
    public bool RandomWizards { get; init; }
    public int Level { get; init; }
    /// <summary>The other people in it.</summary>
    public IReadOnlyList<string> People { get; init; } = Array.Empty<string>();
    /// <summary>Only Gentle computers to beat, so it does not count for badges (user, 0.8.4.1, item 4). Null in tournaments from before.</summary>
    public bool? Gentle { get; init; }

    /// <summary>Played while everything was unlocked (<see cref="Unlocks"/>): it does not count for badges.</summary>
    public bool AllOpen { get; init; }

    /// <summary>What a later version of the game saved here.</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? FromLater { get; init; }

    /// <summary>The tournament as this person played it; null while they are still in it.</summary>
    /// <param name="difficulty">How the lobby's computers play; only Easy counts as Gentle (Medium and Hard are both Hard for the badges).</param>
    public static TournamentRecord? Of(TournamentState? state, int me, int level, Difficulty difficulty = Difficulty.Medium) => state?.Find(me) is not { Place: { } place } ? null : new TournamentRecord
    {
        WhenUtc = DateTime.UtcNow, Place = place, Entrants = state.Entrants.Count, Lives = state.Rules.Lives, RandomWizards = state.Rules.RandomWizards,
        Level = level, People = state.Entrants.Where(e => e.IsPerson && e.Id != me).Select(e => e.Name).ToArray(),
        Gentle = difficulty == Difficulty.Easy && !state.Entrants.Any(e => e.IsPerson && e.Id != me),
    };
}
