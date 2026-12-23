using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>Who a card can reach right now.</summary>
/// <param name="NeedsChoice">True when the player has to pick one of <paramref name="Choices"/>.</param>
/// <param name="Choices">The seats that may be picked, by position. Empty when no choice is needed (or when nobody is legal).</param>
/// <param name="Affected">When no choice is needed: the seats the card will reach (the caster, every living enemy, the
/// whole team). Empty when a choice is needed.</param>
public sealed record TargetOptions(bool NeedsChoice, IReadOnlyList<Seat> Choices, IReadOnlyList<Seat> Affected)
{
    /// <summary>More than one of <see cref="Choices"/> may be picked.</summary>
    public bool Several { get; init; }

    /// <summary>The places a click casts the card on: its <see cref="Choices"/>, or your own wizard for a card without a choice that works on you (user, 2026-12-22: no need for the Cast button).</summary>
    public IReadOnlyList<Seat> Clickable { get; init; } = Array.Empty<Seat>();

    /// <summary>The one picked stands for its whole team of four: a spell on all enemies against two teams of four (boss-4v8.md rule 5).</summary>
    public bool WholeTeam { get; init; }
}

/// <summary>
/// Which seats a card can be aimed at, read from a snapshot. It mirrors Core's <c>DuelEngine.ResolveTargets</c>:
/// a single-enemy card reaches living enemies only; a self-or-ally card reaches the caster and every teammate,
/// defeated ones too (a heal brings them back); a card for an enemy minion reaches those; the other modes need no choice.
/// </summary>
public static class Targeting
{
    /// <summary>For a card in the player's hand. The caster is the player's own wizard unless <paramref name="caster"/> is given.</summary>
    public static TargetOptions For(DuelView view, CardView card, Seat? caster = null) => For(view, card.Spell, caster);

    public static TargetOptions For(DuelView view, Spell spell, Seat? caster = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(spell);
        var me = caster ?? view.Player.Seat;
        var options = Reach(view, spell, me);
        return options with { Clickable = options.NeedsChoice ? options.Choices : !spell.IsEnchant && options.Affected.Contains(me) ? new[] { me } : Array.Empty<Seat>() };
    }

    private static TargetOptions Reach(DuelView view, Spell spell, Seat me)
    {

        IReadOnlyList<Seat> Pick(Func<WizardView, bool> where) =>
            view.Wizards.Where(where).OrderBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position).Select(w => w.Seat).ToArray();

        int side = view.Wizards.FirstOrDefault(w => w.Seat == me)?.Side ?? me.Team;
        var living = Pick(w => w.Side != side && !w.IsDefeated && w.IsInPlay);
        var team = Pick(w => w.Side == side && w.IsInPlay);

        return spell.Mode switch
        {
            TargetMode.SingleEnemy => new TargetOptions(true, living, Array.Empty<Seat>()),
            TargetMode.SelectedEnemies => new TargetOptions(true, living, Array.Empty<Seat>()) { Several = true },
            TargetMode.SelectedAllies => new TargetOptions(true, team, Array.Empty<Seat>()) { Several = true },
            TargetMode.SelfOrAlly => new TargetOptions(true, team, Array.Empty<Seat>()),
            TargetMode.OtherAlly => new TargetOptions(true, Pick(w => w.Side == side && w.IsInPlay && !w.IsDefeated && w.Seat != me), Array.Empty<Seat>()),
            TargetMode.AllEnemies when living.Any(s => view[s].Group is not null) => new TargetOptions(true, living, Array.Empty<Seat>()) { WholeTeam = true },
            TargetMode.AllEnemies => new TargetOptions(false, Array.Empty<Seat>(), living),
            TargetMode.AllAllies => new TargetOptions(false, Array.Empty<Seat>(), team),
            TargetMode.Self => new TargetOptions(false, Array.Empty<Seat>(), new[] { me }),
            // Several own minions (a Myth wizard, item 8): pick one of them.
            TargetMode.OwnMinion when view.MinionsOf(me) is { Count: > 1 } mine => new TargetOptions(true, mine.Select(m => m.Seat).ToArray(), Array.Empty<Seat>()),
            TargetMode.OwnMinion => new TargetOptions(false, Array.Empty<Seat>(), view.MinionOf(me) is { } mine ? new[] { mine.Seat } : Array.Empty<Seat>()),
            TargetMode.EnemyMinion => new TargetOptions(true, living.Where(s => view[s].Minion is not null).ToArray(), Array.Empty<Seat>()),
            _ => throw new ArgumentOutOfRangeException(nameof(spell), spell.Mode, "Unknown target mode."),
        };
    }

    /// <summary>The seats a card reaches when <paramref name="picked"/> is chosen: the picked one, or for <see cref="TargetOptions.WholeTeam"/>
    /// every living enemy of its team of four. Empty when it may not be picked.</summary>
    public static IReadOnlyList<Seat> Reached(DuelView view, Spell spell, Seat picked, Seat? caster = null)
    {
        var options = For(view, spell, caster);
        if (!options.NeedsChoice) return options.Affected;
        if (!options.Choices.Contains(picked)) return Array.Empty<Seat>();
        if (!options.WholeTeam) return new[] { picked };
        int? group = view[picked].Group;
        return options.Choices.Where(s => view[s].Group is not { } g || g == group).ToArray();
    }

    /// <summary>
    /// Whether the engine would accept this target. A card that needs no choice accepts anything. A self-or-ally card
    /// with no target means the caster, as in Core. A single-enemy card needs a living enemy.
    /// </summary>
    public static bool IsLegal(DuelView view, Spell spell, Seat? target, Seat? caster = null)
    {
        var options = For(view, spell, caster);
        if (!options.NeedsChoice) return true;
        if (target is null) return spell.Mode is TargetMode.SelfOrAlly or TargetMode.SelectedAllies;
        return options.Choices.Contains(target.Value);
    }
}
