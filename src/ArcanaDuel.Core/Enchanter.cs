namespace ArcanaDuel.Core;

/// <summary>How a computer wizard uses the enchants in its hand: at once, each on the strongest card it fits. It does not use the ones
/// that delay or cloak, and lets go of what it cannot use while other cards can come instead.</summary>
internal static class Enchanter
{
    /// <summary>The most enchants it holds on to while they wait for a card.</summary>
    private const int MostWaiting = 2;

    public static void Use(CardSelection cards)
    {
        static EnchantEffect What(Card c) => (EnchantEffect)c.Spell.Effects[0];
        static bool Wanted(Card c) => What(c) is { Delay: Delay.None, Cloaks: false };

        var enchants = cards.Hand.Where(c => c.Spell.IsEnchant).OrderByDescending(c => What(c).Damage + What(c).Healing).ThenBy(c => c.Id).ToArray();
        if (enchants.Length == 0) return;
        foreach (var enchant in enchants.Where(Wanted))
        {
            var best = cards.Hand.Where(c => c.With(enchant) is not null)
                .OrderByDescending(c => DuelistPlanner.RawDamage(c.Spell)).ThenByDescending(c => c.Spell.PipValue).ThenBy(c => c.Id).FirstOrDefault();
            if (best is not null) cards.Enchant(enchant, best);
        }
        if (cards.MainCount + cards.SideCount == 0) return;
        var left = cards.Hand.Where(c => c.Spell.IsEnchant).ToArray();
        foreach (var spare in left.Where(c => !Wanted(c)).Concat(left.Where(Wanted).Skip(MostWaiting))) cards.Discard(spare);
    }
}
