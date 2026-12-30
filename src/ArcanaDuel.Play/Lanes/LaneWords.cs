using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

/// <summary>One of the spells a monster casts by itself. <paramref name="Copies"/>: how many of it are in its deck, so how often it comes.</summary>
public sealed record LaneMove(Spell Spell, int Copies, string Does);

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
            .Select(c => new LaneMove(c.Spell, c.Count, Does(c.Spell, card.Damage))).ToArray();
    }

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
            ShieldEffect s => $"{who} {takes} {Percent(s.Percent)} less from the next hit",
            TrapEffect t => $"{who} {takes} {Percent(t.Percent)} more from the next hit",
            StunEffect => $"{who} {(all ? "lose" : "loses")} a turn",
            _ => "",
        };
        string text = string.Join(", ", spell.Effects.Select(One).Where(t => t.Length > 0).Distinct());
        return text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text[1..];
        static string Percent(double p) => $"{Math.Round(p * 100)}%";
    }
}
