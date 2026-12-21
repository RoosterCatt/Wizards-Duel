using ArcanaDuel.Core;
using static ArcanaDuel.Play.TextBits;

namespace ArcanaDuel.Play;

/// <summary>One direct hit of the spell. Base numbers only: no dice, no final damage.</summary>
/// <param name="Min">Low end of the base damage.</param>
/// <param name="Max">High end; the same as <paramref name="Min"/> for a fixed number.</param>
/// <param name="DrainPercent">The share of the damage that heals the caster (0 for an ordinary hit).</param>
/// <param name="Wards">The target's shields, traps, prisms and absorbs this hit would meet, newest first.</param>
public sealed record PreviewHit(int Min, int Max, double DrainPercent, IReadOnlyList<CombatantEffect> Wards);

/// <summary>A damage-over-time part of the spell: <paramref name="PerTick"/> base damage a round for <paramref name="Ticks"/> rounds, or all of it
/// after that many rounds.</summary>
public sealed record PreviewDot(int PerTick, int Ticks, bool AtEnd = false);

/// <summary>What an attack on one target would use, from the snapshot. No dice, no final damage.</summary>
/// <param name="Spell">The attack.</param>
/// <param name="Caster">Who casts it.</param>
/// <param name="Target">Who it is aimed at.</param>
/// <param name="Hits">Each direct hit with the base numbers and the wards that hit meets. A second hit meets only what the first left.</param>
/// <param name="OverTime">Damage-over-time parts of the spell.</param>
/// <param name="Blades">The caster's blades this attack would use, newest first.</param>
/// <param name="Weaknesses">The caster's weaknesses this attack would use, newest first.</param>
/// <param name="CasterAura">The caster's aura, if any. Its <see cref="CombatantEffect.Percent"/> changes the damage dealt.</param>
/// <param name="TargetShields">The target's shields the first hit would use (or each tick, for an over-time-only attack).</param>
/// <param name="TargetTraps">The target's traps the first hit would use (or each tick, for an over-time-only attack).</param>
/// <param name="TargetAura">The target's aura, if any. Its <see cref="CombatantEffect.IncomingPercent"/> changes the damage taken.</param>
/// <param name="Lines">The same in plain words, one short line each, for the 2D screen.</param>
public sealed record AttackPreviewResult(
    Spell Spell, Seat Caster, Seat Target,
    IReadOnlyList<PreviewHit> Hits, IReadOnlyList<PreviewDot> OverTime,
    IReadOnlyList<CombatantEffect> Blades, IReadOnlyList<CombatantEffect> Weaknesses, CombatantEffect? CasterAura,
    IReadOnlyList<CombatantEffect> TargetShields, IReadOnlyList<CombatantEffect> TargetTraps, CombatantEffect? TargetAura,
    IReadOnlyList<string> Lines)
{
    /// <summary>The caster's charms for armor pierce this attack would use, newest first.</summary>
    public IReadOnlyList<CombatantEffect> PierceCharms { get; init; } = Array.Empty<CombatantEffect>();

    /// <summary>The caster's charms for a critical this attack would use, newest first.</summary>
    public IReadOnlyList<CombatantEffect> CriticalCharms { get; init; } = Array.Empty<CombatantEffect>();

    /// <summary>What the card removes, from either wizard, before it hits.</summary>
    public IReadOnlyList<CombatantEffect> Removed { get; init; } = Array.Empty<CombatantEffect>();

    /// <summary>The card asks for something that is not there.</summary>
    public bool DoesNothing { get; init; }
}

/// <summary>
/// Which of the caster's blades and weaknesses, and which of the target's shields and traps, an attack would use.
/// It reads the snapshot's <see cref="WizardView.Effects"/> and picks them the way Core's <c>Combatant.CharmsFor</c> and
/// <c>WardsFor</c> do: effects that match the spell's school, the newest of each identity, newest first.
/// Charms are used by a spell with a direct hit or damage over time; wards by each direct hit (an over-time tick meets them
/// later). It rolls nothing and works out no final number.
/// </summary>
public static class AttackPreview
{
    /// <summary>The preview, or null if the spell does no damage or the seats are not in the view. <paramref name="enemies"/>: how many are picked for a card
    /// on selected enemies.</summary>
    public static AttackPreviewResult? For(DuelView view, Spell spell, Seat target, Seat? caster = null, int enemies = 1)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(spell);
        var me = caster ?? view.Player.Seat;
        var casterView = view.Wizards.FirstOrDefault(w => w.Seat == me);
        var targetView = view.Wizards.FirstOrDefault(w => w.Seat == target);
        if (casterView is null || targetView is null) return null;
        spell = spell.ForPips(casterView.Pips.PayableValue(spell)).ForEnemies(enemies);      // an X card takes them all
        if (!spell.AllEffects.Concat(spell.Better?.Effects ?? Array.Empty<SpellEffect>()).Any(e => e is DamageEffect or DotEffect)) return null;
        // With what its conditions find there now; what it takes away is gone before it hits.
        var now = spell.Foreseen(casterView.Standing, targetView.Standing);
        if (now.Spell is null)
            return new AttackPreviewResult(spell, me, target, Array.Empty<PreviewHit>(), Array.Empty<PreviewDot>(), Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>(),
                null, Array.Empty<CombatantEffect>(), Array.Empty<CombatantEffect>(), null, new[] { "Nothing there for this card: it would do nothing" }) { DoesNothing = true };
        var removed = Gone(targetView.Effects, now.OnTarget).Concat(Gone(casterView.Effects, now.OnCaster)).ToArray();
        spell = now.Spell;
        // What lands on this one target: the main part, and a further part that hits every enemy.
        var effects = spell.Effects.Concat(spell.Also.Where(p => p.Mode == TargetMode.AllEnemies).SelectMany(p => p.Effects)).ToArray();

        // Charms are shared by the whole spell: a blade counts when any hit has its school.
        var schools = spell.AllEffects.Select(spell.DamageSchool).OfType<string>().Distinct().ToArray();
        var ofCaster = now.OnCaster.Where(e => e.Kind is CombatantEffectKind.Blade or CombatantEffectKind.Weakness
            || e is { Kind: CombatantEffectKind.Charm, Stat: Stat.Pierce } or { Kind: CombatantEffectKind.Prism, IsCharm: true }
            || e is { Kind: CombatantEffectKind.Charm, Stat: Stat.Critical } && spell.IsDamaging && Matches(e, spell.SchoolId)).ToList();
        var used = schools.ToDictionary(s => s, s => CharmsOf(ofCaster, s));
        var charms = Enumerable.Reverse(ofCaster).Where(c => used.Values.Any(u => u.Any(x => ReferenceEquals(x, c)))).ToArray();
        var ofAuras = AlwaysOn(casterView);
        string After(SpellEffect e) => Turned(Combatant.SchoolAfter(spell.DamageSchool(e)!, used[spell.DamageSchool(e)!]), ofAuras, incoming: false);      // a prism charm may turn it, or an aura

        // Wards, oldest first and only those that match; each direct hit uses the newest of each identity.
        var wards = now.OnTarget.Where(e => e.Kind is CombatantEffectKind.Shield or CombatantEffectKind.Trap or CombatantEffectKind.Absorb or CombatantEffectKind.Spike
            || e is { Kind: CombatantEffectKind.Prism, IsCharm: false }).ToList();
        var hits = new List<PreviewHit>();
        foreach (var d in effects.OfType<DamageEffect>())
        {
            int times = d.PerTargetPip ? targetView.AllPips : 1;
            hits.Add(new PreviewHit(d.Min * times, d.Max * times, d.DrainPercent, IsOpen(d) ? Array.Empty<CombatantEffect>() : TakeNewestOfEach(wards, Turned(After(d), AlwaysOn(targetView), incoming: true), pastAbsorbs: d.DrainPercent > 0)));
        }
        // Whatever the direct hits left is what damage-over-time ticks meet (with no direct hit, all of them).
        var tickWards = effects.OfType<DotEffect>().Select(After).Distinct().SelectMany(s => NewestOfEach(wards, Turned(s, AlwaysOn(targetView), incoming: true), overTime: true)).Distinct().ToArray();

        var firstWards = hits.Count > 0 ? hits[0].Wards : tickWards;
        var shields = firstWards.Where(w => w.Kind == CombatantEffectKind.Shield).ToArray();
        var traps = firstWards.Where(w => w.Kind == CombatantEffectKind.Trap).ToArray();
        var blades = charms.Where(c => c.Kind == CombatantEffectKind.Blade).ToArray();
        var weaknesses = charms.Where(c => c.Kind == CombatantEffectKind.Weakness).ToArray();
        var casterAura = casterView.Effects.FirstOrDefault(e => e.Kind == CombatantEffectKind.Aura);
        var targetAura = targetView.Effects.FirstOrDefault(e => e.Kind == CombatantEffectKind.Aura);
        var pierce = charms.Where(c => c is { Kind: CombatantEffectKind.Charm, Stat: Stat.Pierce }).ToArray();
        var critical = charms.Where(c => c is { Kind: CombatantEffectKind.Charm, Stat: Stat.Critical }).ToArray();
        var dots = effects.OfType<DotEffect>().Select(d => d.AtEnd ? new PreviewDot(d.Total, d.Ticks, true) : new PreviewDot(d.PerTick, d.Ticks)).ToArray();

        var lines = new List<string>();
        if (removed.Length > 0) lines.Add($"Removes first: {string.Join(", ", removed.Select(EffectText.Label))}");
        string each = spell.PicksSeveral && enemies > 1 ? $" to each of {enemies}" : "";
        foreach (var h in hits)
            lines.Add((h.Min == h.Max ? $"Base damage {h.Min}" : $"Base damage {h.Min}{EnDash}{h.Max}") + each);
        if (effects.OfType<DamageEffect>().Any(IsOpen)) lines.Add("The school is rolled, and with it the shields and traps");
        foreach (var d in dots)
            lines.Add(d.AtEnd ? $"Then {d.PerTick} damage after {d.Ticks} {Plural(d.Ticks, "round", "rounds")}" : $"Then {d.PerTick} damage a round for {d.Ticks} {Plural(d.Ticks, "round", "rounds")}");
        void Add(string title, IEnumerable<CombatantEffect> items)
        {
            var labels = items.Select(EffectText.Label).ToArray();
            if (labels.Length > 0) lines.Add($"{title}: {string.Join(", ", labels)}");
        }
        Add("Your blades", blades);
        Add("Your weaknesses", weaknesses);
        Add("Your pierce", pierce);
        Add("Your critical", critical);
        Add("Your prism", charms.Where(c => c.Kind == CombatantEffectKind.Prism));
        if (spell.Pierce > 0) lines.Add($"This card: {Signed(spell.Pierce)} pierce");
        string castAs = Turned(spell.SchoolId, ofAuras, incoming: false);
        if (castAs != spell.SchoolId) lines.Add($"Your aura: counts as {School(castAs)}");
        string yours = casterView.Effects.Any(e => e.Kind == CombatantEffectKind.Form) ? "Your aura and form" : casterView.Shape is null ? "Your aura" : "Your shape";
        double auraOut = ModifierText.Sum(ofAuras, Stat.Damage, castAs);
        if (auraOut != 0) lines.Add($"{yours}: {Signed(auraOut)} out");
        double auraPierce = ModifierText.Sum(ofAuras, Stat.Pierce, castAs);
        if (auraPierce != 0) lines.Add($"{yours}: {Signed(auraPierce)} pierce");
        double drains = effects.OfType<DamageEffect>().Any(d => d.DrainPercent > 0) ? ModifierText.Sum(ofAuras, Stat.Drain, castAs) : 0.0;
        if (drains != 0) lines.Add($"{yours}: {Signed(drains)} for hits that drain");
        if (effects.OfType<DamageEffect>().FirstOrDefault(d => d.Backfires > 0) is { } risky) lines.Add($"Each hit: {Percent(risky.Backfires)} to strike you instead");
        double global = ModifierText.Sum(GlobalOf(view), Stat.Damage, spell.SchoolId);
        if (global != 0) lines.Add($"{view.Global!.Name}: {Signed(global)}");
        Add("Their prism", firstWards.Where(w => w.Kind == CombatantEffectKind.Prism));
        Add("Their traps", traps);
        Add("Their spikes", firstWards.Where(w => w.Kind == CombatantEffectKind.Spike));
        Add("Their shields", shields);
        Add("Their absorb", firstWards.Where(w => w.Kind == CombatantEffectKind.Absorb));
        string taken = Turned(schools.FirstOrDefault() ?? spell.SchoolId, ofAuras, incoming: false), takenAs = Turned(taken, AlwaysOn(targetView), incoming: true);
        if (takenAs != taken) lines.Add($"Their aura: counts as {School(takenAs)}");
        double auraIn = ModifierText.Sum(AlwaysOn(targetView), Stat.Damage, takenAs, incoming: true);
        if (auraIn != 0) lines.Add($"{(targetView.Shape is null ? "Their aura" : "Their shape")}: {Signed(auraIn)} in");

        return new AttackPreviewResult(spell, me, target, hits, dots, blades, weaknesses, casterAura,
            shields, traps, targetAura, lines) { PierceCharms = pierce, CriticalCharms = critical, Removed = removed };
    }

    /// <summary>What a wizard's aura, shadow form and shape change.</summary>
    private static IReadOnlyList<Modifier> AlwaysOn(WizardView w) =>
        w.Effects.Where(e => e.Kind is CombatantEffectKind.Aura or CombatantEffectKind.Form).SelectMany(e => e.Modifiers).Concat(w.Shape?.Kind.Modifiers ?? Array.Empty<Modifier>()).ToArray();

    private static string Turned(string school, IReadOnlyList<Modifier> modifiers, bool incoming) =>
        modifiers.FirstOrDefault(m => m.Stat == Stat.Turn && m.Incoming == incoming && m.School == school)?.To ?? school;

    // ---- the picking rules, mirrored from Core's Combatant.Matching ----

    private static IEnumerable<CombatantEffect> Gone(IReadOnlyList<CombatantEffect> there, IReadOnlyList<CombatantEffect> left)
    {
        var gone = there.ToList();
        foreach (var e in left) gone.RemoveAt(gone.FindIndex(g => ReferenceEquals(g, e)));
        return gone;
    }

    private static IReadOnlyList<Modifier>? GlobalOf(DuelView view) =>
        view.Global?.Effects.Concat(view.Global.CasterEffects).OfType<GlobalEffect>().SelectMany(g => g.Modifiers).ToArray();

    /// <summary>The school of this hit is not known before the spell lands.</summary>
    private static bool IsOpen(DamageEffect d) => d.Or.Count > 0 || d.School == Spell.RandomSchool;

    private static bool Matches(CombatantEffect e, string school) => e.Schools.Count == 0 || e.Schools.Contains(school);

    /// <summary>Two charms or wards are the same (and wait their turn) when spell, treasure, school set and percent agree.</summary>
    private static (string?, bool, string, double, Stat, bool, string?) Identity(CombatantEffect e) =>
        (e.SpellId, e.FromTreasure, string.Join(",", e.Schools.Distinct().OrderBy(s => s, StringComparer.Ordinal)), e.Percent, e.Stat, e.OverTimeOnly, e.To);

    /// <summary>Same as Core's <c>CharmsFor</c> on the snapshot: the newest matching one of each identity, newest first.</summary>
    internal static IReadOnlyList<CombatantEffect> Matching(
        IReadOnlyList<CombatantEffect> effects, string school, params CombatantEffectKind[] kinds) =>
        MatchingAny(effects.Where(e => kinds.Contains(e.Kind)), new[] { school });

    private static IReadOnlyList<CombatantEffect> MatchingAny(IEnumerable<CombatantEffect> effects, IReadOnlyList<string> schools)
    {
        var ofKind = effects.ToList();
        var seen = new HashSet<(string?, bool, string, double, Stat, bool, string?)>();
        var found = new List<CombatantEffect>();
        for (int i = ofKind.Count - 1; i >= 0; i--)
            if (schools.Any(s => Matches(ofKind[i], s)) && seen.Add(Identity(ofKind[i]))) found.Add(ofKind[i]);
        return found;
    }

    /// <summary>The charms one hit of this school uses: the newest of each, or from the oldest on when a prism turns it on the way.</summary>
    private static IReadOnlyList<CombatantEffect> CharmsOf(List<CombatantEffect> oldestFirst, string school)
    {
        if (oldestFirst.All(e => e.Kind != CombatantEffectKind.Prism)) return MatchingAny(oldestFirst, new[] { school });
        return Meeting(oldestFirst, school, _ => true);
    }

    /// <summary>The newest of each identity that a hit of this school meets, newest first. Does not change the list.</summary>
    private static IReadOnlyList<CombatantEffect> NewestOfEach(List<CombatantEffect> oldestFirst, string school, bool overTime = false, bool pastAbsorbs = false) =>
        Meeting(Enumerable.Reverse(oldestFirst), school, e => (overTime || !e.OverTimeOnly) && !(pastAbsorbs && e.Kind == CombatantEffectKind.Absorb));

    /// <summary>What a hit meets of these, in this order, each identity once. After a prism it is asked for the new school.</summary>
    private static IReadOnlyList<CombatantEffect> Meeting(IEnumerable<CombatantEffect> inOrder, string school, Func<CombatantEffect, bool> counts)
    {
        var seen = new HashSet<(string?, bool, string, double, Stat, bool, string?)>();
        var found = new List<CombatantEffect>();
        foreach (var e in inOrder)
        {
            if (!Matches(e, school) || !counts(e) || !seen.Add(Identity(e))) continue;
            found.Add(e);
            if (e.Kind == CombatantEffectKind.Prism) school = e.To!;
        }
        return found;
    }

    /// <summary>What one hit uses up: the newest of each identity. Removes them from the list, like Core does.</summary>
    private static IReadOnlyList<CombatantEffect> TakeNewestOfEach(List<CombatantEffect> oldestFirst, string school, bool pastAbsorbs)
    {
        var taken = NewestOfEach(oldestFirst, school, pastAbsorbs: pastAbsorbs);
        foreach (var t in taken)
            oldestFirst.RemoveAt(oldestFirst.FindLastIndex(e => ReferenceEquals(e, t)));   // by instance: equal records can differ in age
        return taken;
    }
}
