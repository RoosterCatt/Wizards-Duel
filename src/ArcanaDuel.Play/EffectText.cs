using ArcanaDuel.Core;
using static ArcanaDuel.Play.TextBits;

namespace ArcanaDuel.Play;

/// <summary>What a screen shows for one effect on a wizard.</summary>
/// <param name="Label">Short, always visible: "+35% Fire", "DoT 35 x3", "Stun block".</param>
/// <param name="Sentence">One plain sentence for hovering.</param>
/// <param name="Icon">What picture stands for it.</param>
/// <param name="Schools">The schools it works on, as ids. Empty = any.</param>
public sealed record EffectInfo(string Label, string Sentence, IconKind Icon, IReadOnlyList<string> Schools);

/// <summary>Words for a <see cref="CombatantEffect"/>. Pure; covers every <see cref="CombatantEffectKind"/>.</summary>
public static class EffectText
{
    public static EffectInfo For(CombatantEffect e)
    {
        var info = Plain(e);
        return e.Protected ? info with { Sentence = info.Sentence + " The first removal only takes its protection." } : info;
    }

    private static EffectInfo Plain(CombatantEffect e)
    {
        var schools = e.Schools ?? Array.Empty<string>();
        string names = JoinList(Schools(schools), "or");
        string hit = schools.Count == 0 ? "hit" : $"{names} hit";
        string spell = schools.Count == 0 ? "spell" : $"{names} spell";
        string treasure = e.FromTreasure ? " It came from a treasure card." : "";
        // "3 rounds" / "1 round" of life left, for the tail of an over-time or aura label.
        string rounds = $"{e.Remaining} {Plural(e.Remaining, "round", "rounds")}";
        string school = schools.Count == 0 ? "" : " " + string.Join("/", Schools(schools));

        switch (e.Kind)
        {
            // A charm the wizard casts with: it changes damage DEALT. A ward on the wizard: it changes damage TAKEN.
            case CombatantEffectKind.Blade:
                return new(Signed(e.Percent) + school + " dealt",
                    $"Blade: the next {hit} this wizard casts does {Percent(e.Percent)} more damage, then it is used up.{treasure}",
                    IconKind.Blade, schools);

            case CombatantEffectKind.Weakness:
                return new(Signed(e.Percent) + school + " dealt",
                    $"Weakness: the next {hit} this wizard casts does {Percent(e.Percent)} less damage, then it is used up.{treasure}",
                    IconKind.Weakness, schools);

            case CombatantEffectKind.Shield:
                return new(Signed(e.Percent) + school + " taken",
                    $"Shield: the next {hit} on this wizard does {Percent(e.Percent)} less damage, then it is used up.{treasure}",
                    IconKind.Shield, schools);

            case CombatantEffectKind.Charm:
            {
                string more = e.Percent > 0 ? "more" : "less";
                return e.Stat switch
                {
                    Stat.Healing => new(Signed(e.Percent) + school + " healing",
                        $"Charm: the next {(schools.Count == 0 ? "heal" : $"{names} heal")} this wizard casts gives {Percent(e.Percent)} {more} health, then it is used up.{treasure}",
                        IconKind.Charm, schools),
                    Stat.Accuracy => new(Signed(e.Percent) + school + " accuracy",
                        $"Charm: the next {spell} this wizard tries is {Percent(e.Percent)} {more} likely to work, then it is used up.{treasure}",
                        IconKind.Charm, schools),
                    Stat.Critical => new(Signed(e.Percent) + school + " critical",
                        $"Charm: the next {hit} this wizard casts has {Percent(e.Percent)} {more} chance of a critical, then it is used up.{treasure}",
                        IconKind.Charm, schools),
                    _ => new(Signed(e.Percent) + school + " pierce",
                        $"Charm: the next {hit} this wizard casts goes through {Percent(e.Percent)} {more} of shields and resist, then it is used up.{treasure}",
                        IconKind.Charm, schools),
                };
            }

            case CombatantEffectKind.Trap when e.OverTimeOnly:
                return new(Signed(e.Percent) + school + " over time taken",
                    $"Trap: the next {(schools.Count == 0 ? "damage" : $"{names} damage")} over time on this wizard does {Percent(e.Percent)} more, then it is used up.{treasure}",
                    IconKind.Trap, schools);

            case CombatantEffectKind.Trap:
                return new(Signed(e.Percent) + school + " taken",
                    $"Trap: the next {hit} on this wizard does {Percent(e.Percent)} more damage, then it is used up.{treasure}",
                    IconKind.Trap, schools);

            case CombatantEffectKind.Spike:
                return new(Signed(e.Percent) + school + " pierce taken",
                    $"Spike: the next {hit} on this wizard goes through {Percent(e.Percent)} more of its shields and resist, then it is used up.{treasure}", IconKind.Spike, schools);

            case CombatantEffectKind.Prism:
            {
                string to = School(e.To ?? "");
                return new($"{names} to {to}{(e.IsCharm ? " dealt" : " taken")}",
                    $"Prism: the next {hit} {(e.IsCharm ? "this wizard casts" : "on this wizard")} counts as {to}, then it is used up.{treasure}", IconKind.Prism, schools);
            }

            case CombatantEffectKind.Absorb:
                return new($"Absorbs {e.Amount}", $"Absorb: takes the next {e.Amount} damage for this wizard. What is left of it stays.{treasure}", IconKind.Absorb, schools);

            case CombatantEffectKind.HealWard:
                return new($"{Signed(e.Percent)} next heal",
                    $"Heal ward: the next heal on this wizard gives {Percent(e.Percent)} {(e.Percent > 0 ? "more" : "less")} health, then it is used up.{treasure}",
                    IconKind.Charm, schools);

            case CombatantEffectKind.Counter:
                return new($"No {names} spell", $"Dispel: the next {spell} this wizard casts is stopped, and its pips are lost.{treasure}", IconKind.Counter, schools);

            case CombatantEffectKind.CounterCover:
                return new("Dispel block", "Dispel block: the next dispel on this wizard does nothing.", IconKind.StunBlock, schools);

            case CombatantEffectKind.DamageOverTime when e.AtEnd:
                return new($"Bomb {e.Amount}, {rounds}",
                    $"Takes {e.Amount} {(schools.Count == 0 ? "" : names + " ")}damage all at once, {(e.Remaining == 1 ? "at the start of its next turn" : $"{e.Remaining} turns from now")}.",
                    IconKind.DamageOverTime, schools);

            case CombatantEffectKind.DamageOverTime:
            {
                string kind = schools.Count == 0 ? "" : names + " ";
                return new($"Burn {e.Amount}, {rounds}",
                    $"Takes {e.Amount} {kind}damage at the start of its turn, {e.Remaining} more {Plural(e.Remaining, "time", "times")}.",
                    IconKind.DamageOverTime, schools);
            }

            case CombatantEffectKind.HealOverTime:
                return new($"Heals {e.Amount}, {rounds}",
                    $"Heals {e.Amount} at the start of its turn, {e.Remaining} more {Plural(e.Remaining, "time", "times")}.",
                    IconKind.HealOverTime, schools);

            case CombatantEffectKind.Taunt:
                return new($"Taunt, {rounds}", $"Taunt: computer wizards and minions go for this one first, for {rounds} more. People choose for themselves.", IconKind.Taunt, schools);

            case CombatantEffectKind.Pacified:
                return new($"Pacified, {rounds}", $"Pacified: computer wizards and minions leave this one alone, for {rounds} more. People choose for themselves.", IconKind.Pacify, schools);

            case CombatantEffectKind.Beguiled:
                return new("Beguiled", "Beguiled: the next spell of this wizard works for the other side.", IconKind.Beguile, schools);

            case CombatantEffectKind.Confused:
                return new($"Confused {Percent(e.Percent)}", $"Confused: there is a {Percent(e.Percent)} chance that the next spell of this wizard finds somebody else, friend or enemy.", IconKind.Beguile, schools);

            case CombatantEffectKind.Guardian:
                return new($"Guardian {Percent(e.Percent)}", $"Guardian: when this wizard is defeated it comes back at once with {Percent(e.Percent)} of its health. It works once.", IconKind.Guardian, schools);

            case CombatantEffectKind.Contract:
            {
                string turns = $"{e.Remaining} {Plural(e.Remaining, "turn", "turns")}";
                return new($"Owes {CardText.Name(e.What).Many}, {turns}",
                    $"Shadow pact, {turns} left: on each turn of {(e.ByOther ? "its maker" : "this wizard")} one of the {CardText.Name(e.What).Many} here goes. If there is none, the shadow creature grows and the pact costs "
                    + $"{(e.ByOther ? "its maker" : "this wizard")} {Percent(e.Percent)} more health. It would cost {Cost(e)} so far.", IconKind.Shadow, schools);
            }

            case CombatantEffectKind.Pact:
                return new($"Pact: {Cost(e)} so far", $"Shadow pact, {e.Remaining} {Plural(e.Remaining, "turn", "turns")} left: an enemy owes {CardText.Name(e.What).Many} for it. Each turn without one costs this wizard {Percent(e.Percent)} of its "
                    + "health when it ends, and a new pact before that costs the turns that are left as well.", IconKind.Shadow, schools);

            case CombatantEffectKind.Aura or CombatantEffectKind.Form:
            {
                var label = ModifierText.Labels(e.Modifiers).ToList();
                var words = ModifierText.Sentences(e.Modifiers, "its").ToList();
                if (e.Amount > 0)
                {
                    label.Add($"{(e.Power ? "power pip" : "pip")} from rank {e.Amount}");
                    words.Add($"each spell of the other side that lands here and costs {e.Amount} pips or more gives a {(e.Power ? "power pip" : "pip")}");
                }
                if (e.DoublePipEvery > 0)
                {
                    label.Add("double pips");
                    words.Add(CardText.DoublePips(e.DoublePipEvery));
                }
                string name = e.Kind == CombatantEffectKind.Form ? "Shadow form" : e.Step > 0 ? $"Aura (step {e.Step})" : "Aura";
                string left = $"{e.Remaining} more {Plural(e.Remaining, "round", "rounds")}";
                // The sentence says it all; the label has to fit on a name plate.
                string changes = label.Count > 2 ? $"{label[0]}, {label.Count - 1} more" : string.Join(", ", label);
                return new(label.Count == 0 ? $"{(e.Kind == CombatantEffectKind.Form ? "Shadow form" : "Aura")}, {rounds}" : $"{changes}, {rounds}",
                    words.Count == 0 ? $"{name} for {left}." : $"{name} for {left}: {string.Join(", and ", words)}.",
                    e.Kind == CombatantEffectKind.Form ? IconKind.Shadow : IconKind.Aura, schools);
            }

            case CombatantEffectKind.Stun:
                return e.Remaining <= 1
                    ? new("Stun", "Stunned: this wizard loses its next turn.", IconKind.Stun, schools)
                    : new($"Stun, {rounds}", $"Stunned: this wizard loses its next {e.Remaining} turns.", IconKind.Stun, schools);

            case CombatantEffectKind.Hidden:
                return new("Hidden", "The other side hid this: you cannot see what it is.", IconKind.Hidden, schools);

            case CombatantEffectKind.StunBlock:
                return new("Stun block", "Stun block: the next stun on this wizard is stopped.", IconKind.StunBlock, schools);

            default:
                throw new ArgumentOutOfRangeException(nameof(e), e.Kind, "No text for this kind of effect.");
        }
    }

    /// <summary>What a pact would cost its maker if it ended now with nothing more to come.</summary>
    private static string Cost(CombatantEffect pact) => pact.Amount <= 1 ? "nothing" : $"{Percent(pact.Percent * (pact.Amount - 1))} health";

    /// <summary>The short label alone.</summary>
    public static string Label(CombatantEffect e) => For(e).Label;
}
