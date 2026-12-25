using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Logic;

/// <summary>Where on a wizard a sign goes round.</summary>
public enum SignRing
{
    /// <summary>Above the head: what waits for the wizard's own next spell.</summary>
    Head,
    /// <summary>Round the feet: what waits for the next thing that is done to the wizard.</summary>
    Feet,
    /// <summary>Round the waist: what is going on already.</summary>
    Body,
}

/// <summary>The shape of a sign, so that no two kinds differ only by colour.</summary>
public enum SignFrame { Blade, BrokenBlade, Coin, Shield, Spikes, Bubble, Prism, Flame }

/// <summary>One thing on a wizard, as it goes round them in the ring.</summary>
/// <param name="Sign">The sign in it (a name in the card pictures), or null for the marks of its schools.</param>
/// <param name="Schools">What colours it has. Empty = any school.</param>
public sealed record ArenaSign(SignRing Ring, SignFrame Frame, string? Sign, IReadOnlyList<string> Schools, bool IsGood, bool IsProtected)
{
    /// <summary>It came from a treasure card: a gold border instead of the white one (user, 2026-12-22).</summary>
    public bool IsTreasure { get; init; }

    /// <summary>An enchant made it stronger: a border in the colour of that card's school (user, 2026-12-24). A treasure card can not be enchanted, so there is only ever one of the two.</summary>
    public string? BoostedBy { get; init; }

    /// <summary>What stands on the sign, whatever card it came from (user, 2026-12-24): "30%", what an absorb still takes, or "".</summary>
    public string Number { get; init; } = "";

    /// <summary>Two signs with the same key look the same.</summary>
    public string Look => $"{Frame}|{Sign}|{string.Join('/', Schools)}|{IsGood}|{IsProtected}|{IsTreasure}|{Number}|{BoostedBy}";

    /// <summary>Two signs with the same key are the same thing, so one of them going is that one going.</summary>
    public string Key { get; init; } = "";
}

/// <summary>Everything that shows on a wizard in the ring besides the wizard.</summary>
public sealed record ArenaLook(IReadOnlyList<ArenaSign> Signs, bool IsStunned, bool HasGoodAura, bool HasBadAura, bool HasForm)
{
    public static readonly ArenaLook Nothing = new(Array.Empty<ArenaSign>(), false, false, false, false);
}

/// <summary>
/// What hangs on a wizard, as signs round them. As in Wizard101: charms "float in a circle above your head", wards "float in a circle around your feet"
/// (Wizard101 Central, Spell Types), each is a round or spiky medal in the colour of its school, and a protected one has a light blue edge (Final Bastion,
/// spell icons). What has no medal there (over time, taunts, pacts) goes round the waist: OURS. Pure, unit-tested.
/// </summary>
public static class ArenaSigns
{
    public static ArenaLook Of(WizardView wizard)
    {
        ArgumentNullException.ThrowIfNull(wizard);
        if (wizard.IsDefeated) return ArenaLook.Nothing;
        var all = wizard.Effects;
        return new ArenaLook(all.Select(Of).OfType<ArenaSign>().ToArray(),
            all.Any(e => e.Kind == CombatantEffectKind.Stun),
            all.Any(e => e.Kind == CombatantEffectKind.Aura && e.IsHelpful), all.Any(e => e.Kind == CombatantEffectKind.Aura && !e.IsHelpful),
            all.Any(e => e.Kind == CombatantEffectKind.Form));
    }

    /// <summary>Null for a stun, an aura and a form: those are not signs, they show on the whole wizard.</summary>
    public static ArenaSign? Of(CombatantEffect e)
    {
        ArgumentNullException.ThrowIfNull(e);
        ArenaSign Make(SignRing ring, SignFrame frame, string? sign = null, bool? good = null, IReadOnlyList<string>? schools = null) =>
            new(ring, frame, sign, schools ?? e.Schools ?? Array.Empty<string>(), good ?? e.IsHelpful, e.Protected)
            {
                IsTreasure = e.FromTreasure,
                BoostedBy = e.BoostedBy,
                Number = e.Kind == CombatantEffectKind.Absorb ? FormattableString.Invariant($"{e.Amount}") : e.Percent != 0 ? FormattableString.Invariant($"{Math.Round(Math.Abs(e.Percent) * 100, 1, MidpointRounding.AwayFromZero):0.#}%") : "",
                Key = FormattableString.Invariant($"{e.Kind}|{e.Percent}|{string.Join('/', e.Schools ?? Array.Empty<string>())}|{e.Stat}|{e.To}|{e.SpellId}|{e.FromTreasure}|{e.BoostedBy}|{e.Protected}|{e.What}|{e.ByOther}"),
            };
        return e.Kind switch
        {
            CombatantEffectKind.Blade => Make(SignRing.Head, SignFrame.Blade),
            CombatantEffectKind.Weakness => Make(SignRing.Head, SignFrame.BrokenBlade),
            CombatantEffectKind.Charm => Make(SignRing.Head, SignFrame.Coin, e.Stat switch { Stat.Healing => "heal", Stat.Accuracy => "accuracy", Stat.Critical => "critical", _ => "pierce" }),
            CombatantEffectKind.Counter => Make(SignRing.Head, SignFrame.Coin, "block"),
            CombatantEffectKind.Beguiled => Make(SignRing.Head, SignFrame.Coin, "hex"),
            CombatantEffectKind.Confused => Make(SignRing.Head, SignFrame.Coin, "random"),
            CombatantEffectKind.Prism when e.IsCharm => Make(SignRing.Head, SignFrame.Prism, schools: e.Schools.Append(e.To ?? "").ToArray()),

            CombatantEffectKind.Prism => Make(SignRing.Feet, SignFrame.Prism, schools: e.Schools.Append(e.To ?? "").ToArray()),
            CombatantEffectKind.Shield => Make(SignRing.Feet, SignFrame.Shield),
            CombatantEffectKind.Trap => Make(SignRing.Feet, SignFrame.Spikes, e.OverTimeOnly ? "dot" : null),
            CombatantEffectKind.Spike => Make(SignRing.Feet, SignFrame.Spikes, "pierce"),
            CombatantEffectKind.Absorb => Make(SignRing.Feet, SignFrame.Bubble),
            CombatantEffectKind.HealWard => Make(SignRing.Feet, e.IsHelpful ? SignFrame.Shield : SignFrame.Spikes, "heal"),
            CombatantEffectKind.StunBlock => Make(SignRing.Feet, SignFrame.Shield, "stunblock"),
            CombatantEffectKind.CounterCover => Make(SignRing.Feet, SignFrame.Shield, "block"),
            CombatantEffectKind.Guardian => Make(SignRing.Feet, SignFrame.Shield, "ally"),

            CombatantEffectKind.DamageOverTime => Make(SignRing.Body, SignFrame.Flame, e.AtEnd ? "bomb" : null),
            CombatantEffectKind.HealOverTime => Make(SignRing.Body, SignFrame.Coin, "hot", schools: new[] { "life" }),
            CombatantEffectKind.Taunt => Make(SignRing.Body, SignFrame.Coin, "enemy", good: true),
            CombatantEffectKind.Pacified => Make(SignRing.Body, SignFrame.Coin, "smiley", good: true),
            CombatantEffectKind.Contract or CombatantEffectKind.Pact => Make(SignRing.Body, SignFrame.Coin, "pact", schools: new[] { "shadow" }),
            CombatantEffectKind.Hidden => Make(SignRing.Body, SignFrame.Coin, "ghost", good: true, schools: new[] { "shadow" }),
            _ => null,
        };
    }
}
