using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>Which cards of the hand an enchant can go on.</summary>
public static class Enchanting
{
    /// <summary>The ids of those cards, in the order of the hand. Empty when the card is no enchant.</summary>
    public static IReadOnlyList<int> Fits(DuelView view, int enchantId)
    {
        ArgumentNullException.ThrowIfNull(view);
        return view.Hand.FirstOrDefault(c => c.Id == enchantId)?.Spell is { IsEnchant: true } enchant
            ? view.Hand.Where(c => With(enchant, c) is not null).Select(c => c.Id).ToArray() : Array.Empty<int>();
    }

    /// <summary>The card with this enchant on it, or null when it does not fit.</summary>
    public static Spell? With(Spell enchant, CardView on) => on.IsTreasure || on.IsItem || on.OnlyForFusing ? null : ((EnchantEffect)enchant.Effects[0]).On(on.Spell);
}

/// <summary>What one side sees of an effect that the other one cloaked: that it is there, nothing else.</summary>
public static class Hiding
{
    /// <param name="onOwnSide">It is on a wizard of the side that looks.</param>
    public static CombatantEffect Seen(CombatantEffect effect, bool onOwnSide) =>
        effect.Cloaked && effect.IsHelpful != onOwnSide      // who put it there: a side helps itself and harms the other one
            ? new CombatantEffect(CombatantEffectKind.Hidden, 0, Array.Empty<string>(), 0, 1) { Cloaked = true }
            : effect;
}
