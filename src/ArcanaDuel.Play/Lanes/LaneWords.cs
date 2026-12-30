using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>One of the spells a monster casts by itself. <paramref name="Copies"/>: how many of it are in its deck, so how often it comes.</summary>
public sealed record LaneMove(Spell Spell, int Copies, string Does)
{
    /// <summary>The same with the signs of the cards (user, 2026-12-30: "use our game symbols please for these card texts as well just like our normal spells"): "445 {balance}{damage}, -20% {weakness}".</summary>
    public string Signs { get; init; } = LaneWords.Signs(Spell);
}

/// <summary>What a monster does, in plain words, for the page where a deck is made (user, 2026-12-29: "you should be able to see kind of like what each monster does").</summary>
public static class LaneWords
{
    /// <summary>The spells of this monster with its own power in the numbers: attacks first, the cheapest at the top.</summary>
    /// <param name="lanePack">The cards of <see cref="LanePack.Make(ContentPack)"/>.</param>
    public static IReadOnlyList<LaneMove> Of(ContentPack lanePack, LaneCard card)
    {
        ArgumentNullException.ThrowIfNull(lanePack);
        var deck = lanePack.Characters.First(c => c.Id == card.Id).Build.Deck!;
        return deck.Cards.Select(c => (Spell: lanePack.AnySpell(c.SpellId)!, Count: c.Copies))
            .OrderBy(c => !LaneCards.Hurts(c.Spell)).ThenBy(c => c.Spell.PipCost).ThenBy(c => c.Spell.Id, StringComparer.Ordinal)
            .Select(c => new LaneMove(c.Spell, c.Count, Does(c.Spell, card.Damage)) { Signs = Signs(Sized(c.Spell, card.Damage)) }).ToArray();
    }

    /// <summary>The spells a minion casts, one after the other (<see cref="MinionKind.Ways"/>): each one once, in the order they come.</summary>
    public static IReadOnlyList<LaneMove> Of(MinionKind minion)
    {
        ArgumentNullException.ThrowIfNull(minion);
        return minion.Ways.SelectMany(w => w).SelectMany(s => s.Spells).DistinctBy(s => s.Id).Select(s => new LaneMove(s, 0, Told(s))).ToArray();
    }

    /// <summary>The cards of a wizard: the ready-made deck of its school. Attacks first.</summary>
    public static IReadOnlyList<LaneMove> OfWizard(ContentPack pack, string school)
    {
        ArgumentNullException.ThrowIfNull(pack);
        return pack.DeckById($"deck.wizard-{school}").Cards.Select(c => (Spell: pack.AnySpell(c.SpellId)!, c.Copies))
            .OrderBy(c => !LaneCards.Hurts(c.Spell)).ThenBy(c => c.Spell.PipCost).ThenBy(c => c.Spell.Id, StringComparer.Ordinal)
            .Select(c => new LaneMove(c.Spell, c.Copies, Told(c.Spell))).ToArray();
    }

    /// <summary>What the card of a spell says, on one line.</summary>
    public static string Signs(Spell spell) => string.Join(", ", CardSigns.Lines(spell));

    /// <summary>The spell with the power of whoever casts it in its numbers.</summary>
    internal static Spell Sized(Spell spell, int power)
    {
        int N(double amount) => (int)Math.Round(amount * power / 100, MidpointRounding.AwayFromZero);
        return spell with
        {
            Effects = spell.Effects.Select(e => e switch
            {
                DamageEffect d => d.With(N(d.Min), N(d.Max), d.Or.Select(o => o.With(N(o.Min), N(o.Max))).ToArray()),
                DotEffect d => d with { PerTick = N(d.PerTick), Total = N(d.Total) },
                HealEffect h => h with { Amount = N(h.Amount) },
                HotEffect h => h with { PerTick = N(h.PerTick), Total = N(h.Total) },
                _ => e,
            }).ToArray(),
        };
    }

    /// <summary>As <see cref="Does"/> where that has words for all of it, else what its card says.</summary>
    private static string Told(Spell s) =>
        s.CasterEffects.Count == 0 && s.SelfHits.Count == 0 && s.Effects.Count > 0 && s.Effects.All(e => e is DamageEffect or DotEffect or HealEffect or HotEffect or BladeEffect or WeaknessEffect or ShieldEffect or TrapEffect or StunEffect)
            ? Does(s, 100) : EachRound.Replace(string.Join(", ", CardText.LineTexts(s)), "").Replace(", Then on you: ", ", then on itself: ");
    private static readonly System.Text.RegularExpressions.Regex EachRound = new(@" \([^()]* each\)");       // not a generated one: see SameIdTests

    /// <summary>"210 to 250 damage to all enemies", "A friend takes 50% less from the next hit".</summary>
    internal static string Does(Spell spell, int power)
    {
        int N(double amount) => (int)Math.Round(amount * power / 100, MidpointRounding.AwayFromZero);
        bool all = spell.Mode is TargetMode.AllEnemies or TargetMode.AllAllies;
        string whom = spell.Mode switch { TargetMode.AllEnemies => "all enemies", TargetMode.AllAllies => "all friends", TargetMode.SelfOrAlly => "a friend", TargetMode.Self => "itself", _ => "an enemy" };
        string who = spell.Mode == TargetMode.Self ? "it" : whom, takes = all ? "take" : "takes", hits = all ? "hit" : "hits";
        string One(SpellEffect e) => e switch
        {
            DamageEffect d => $"{(N(d.Min) == N(d.Max) ? $"{N(d.Max)}" : $"{N(d.Min)} to {N(d.Max)}")} damage to {whom}{(spell.IsX ? " for each pip" : "")}{(d.DrainPercent > 0 ? $", heals itself for {Percent(d.DrainPercent)} of it" : "")}",
            DotEffect d => $"{N(d.Total)} damage to {whom} over {d.Ticks} rounds",
            HealEffect h => $"heals {whom} for {N(h.Amount)}{(spell.IsX ? " for each pip" : "")}",
            HotEffect h => $"heals {whom} for {N(h.Total)} over {h.Ticks} rounds",
            BladeEffect b => $"{who} {hits} {Percent(b.Percent)} harder next time",
            WeaknessEffect w => $"{who} {hits} {Percent(w.Percent)} weaker next time",
            ShieldEffect s => $"{who} {takes} {Percent(s.Percent)} less from the next {Hit(s.Schools)}",
            TrapEffect t => $"{who} {takes} {Percent(t.Percent)} more from the next {Hit(t.Schools)}",
            StunEffect => $"{who} {(all ? "lose" : "loses")} a turn",
            _ => "",
        };
        string text = string.Join(", ", Together(spell.Effects).Select(One).Where(t => t.Length > 0).Distinct());
        return text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text[1..];
        // One shield each for Storm, Fire and Ice: that is one line.
        static IEnumerable<SpellEffect> Together(IEnumerable<SpellEffect> effects) => effects.GroupBy(e => e switch { ShieldEffect s => ("shield", s.Percent), TrapEffect t => ("trap", t.Percent), _ => ("", (double)e.GetHashCode()) })
            .SelectMany(g => g.First() switch
            {
                ShieldEffect s when g.All(e => ((ShieldEffect)e).Schools?.Count > 0) => [s with { Schools = g.SelectMany(e => ((ShieldEffect)e).Schools!).Distinct().ToArray() }],
                TrapEffect t when g.All(e => ((TrapEffect)e).Schools?.Count > 0) => [t with { Schools = g.SelectMany(e => ((TrapEffect)e).Schools!).Distinct().ToArray() }],
                _ => g.AsEnumerable(),
            });
        // Many only count for some schools.
        static string Hit(IReadOnlyList<string>? of) => of is null || of.Count is 0 or >= 7 ? "hit" : string.Join(", ", of.Select(s => char.ToUpperInvariant(s[0]) + s[1..])) + " hit";
        static string Percent(double p) => $"{Math.Round(p * 100)}%";
    }
}
