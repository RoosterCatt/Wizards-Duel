using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>A spell card somebody sold in the bazaar of a world: anybody there can buy it. <see cref="Id"/> is its number in that world.</summary>
public sealed record MarketCard(int Id, string Spell, string Seller);

/// <summary>A card of the bazaar's own shelves. <see cref="Slot"/>: its place on them.</summary>
public sealed record MarketOffer(int Slot, Spell Spell, int Price);

/// <summary>[user 2026-12-23] Spell cards in the bazaar of career mode. The bazaar has a few of its own after every trip; what friends sell lies there for the others: the seller gets the small price, the buyer pays the
/// full one. A card that was found or bought is owned one by one, beside what the trainers taught.</summary>
public static class CareerMarket
{
    /// <summary>The bazaar's own cards after a trip, and the most sold cards that lie there (the oldest go first).</summary>
    public const int Shelf = 8, MostSold = 40;

    public static Career Gain(Career mine, string spell) => mine with
    {
        Cards = new Dictionary<string, int>(mine.Cards) { [spell] = mine.Cards.GetValueOrDefault(spell) + 1 },
        Wizard = mine.Wizard with { NewCardIds = mine.Wizard.NewCardIds.Append(spell).Distinct(StringComparer.Ordinal).ToArray() },
    };

    public static int BuyPrice(Career mine, ContentPack pack, Spell spell) => Bazaar.SpellBuyPrice(mine.Wizard, pack, spell);
    public static int SellPrice(Career mine, ContentPack pack, Spell spell) => Bazaar.SpellSellPrice(mine.Wizard, pack, spell);

    private static int Key(Career mine, int slot) => mine.Trips * 100 + slot;
    /// <summary>The card of this place was bought since the last trip.</summary>
    internal static bool IsBought(Career mine, int slot) => mine.Bought.Contains(Key(mine, slot));

    /// <summary>The bazaar's own cards since the last trip: of any shelf a trainer or the library has, none above the wizard's level. Each can be bought once.</summary>
    public static IReadOnlyList<MarketOffer> Offers(Career mine, ContentPack pack)
    {
        var all = DuelSetup.Schools.Concat(CareerSpells.Shelves).SelectMany(s => CareerSpells.Shelf(pack, s)).Where(s => s.Level <= mine.Level).ToList();
        var dice = new SeededRandom(RunSeeds.For(mine.Wizard.Seed, 0, mine.Trips, "careercards"));
        var offers = new List<MarketOffer>();
        for (int slot = 0; slot < Shelf && all.Count > 0; slot++)
        {
            var spell = all[(int)(dice.NextDouble() * all.Count)];
            all.Remove(spell);
            if (!IsBought(mine, slot)) offers.Add(new MarketOffer(slot, spell, BuyPrice(mine, pack, spell)));
        }
        return offers;
    }

    public static string? WhyNotPay(Career mine, int price) => mine.Wizard.Gold < price ? $"This costs {price} gold and you have {mine.Wizard.Gold}." : null;

    public static Career Buy(Career mine, MarketOffer offer) => WhyNotPay(mine, offer.Price) is not null ? mine
        : Pay(mine, offer.Spell.Id, offer.Price) with { Bought = mine.Bought.Where(k => k / 100 == mine.Trips).Append(Key(mine, offer.Slot)).ToArray() };

    internal static Career Pay(Career mine, string spell, int price)
    {
        var got = Gain(mine, spell);
        return got with { Wizard = got.Wizard with { Gold = got.Wizard.Gold - price } };
    }

    /// <summary>The cards the wizard can sell: the ones it found or bought.</summary>
    public static IReadOnlyList<(Spell Spell, int Copies)> Own(Career mine, ContentPack pack) =>
        mine.Cards.Where(c => pack.AnySpell(c.Key) is { Level: not null }).Select(c => (Spell: pack.AnySpell(c.Key)!, Copies: c.Value)).OrderBy(c => c.Spell.Name, StringComparer.Ordinal).ThenBy(c => c.Spell.Id, StringComparer.Ordinal).ToArray();

    public static string? WhyNotSell(Career mine, string spell, ContentPack pack) =>
        mine.Cards.GetValueOrDefault(spell) < 1 || pack.AnySpell(spell) is not { Level: not null } ? "You have no such card to sell."
        : After(mine, spell) is { Wizard.Deck: { } deck } && DeckRules.Count(deck, false) + DeckRules.Count(deck, true) < Bazaar.DeckFloor ? "That is the last card in your deck. Keep at least one card in it." : null;

    /// <summary>The wizard with one card less and the small price more. A copy the deck can no longer have leaves it.</summary>
    public static Career Sell(Career mine, string spell, ContentPack pack)
    {
        if (WhyNotSell(mine, spell, pack) is not null) return mine;
        var after = After(mine, spell);
        return after with { Wizard = after.Wizard with { Gold = after.Wizard.Gold + SellPrice(mine, pack, pack.AnySpell(spell)!) } };
    }

    private static Career After(Career mine, string spell)
    {
        var cards = new Dictionary<string, int>(mine.Cards);
        if (--cards[spell] < 1) cards.Remove(spell);
        var run = mine.Wizard;
        if (run.Deck is { } deck && !CareerSpells.IsTrained(mine, spell))
        {
            int left = cards.GetValueOrDefault(spell);
            while (DeckRules.Copies(deck, spell, false) + DeckRules.Copies(deck, spell, true) > left) deck = DeckRules.Remove(deck, spell, DeckRules.Copies(deck, spell, true) > 0);
            run = run with { Deck = deck };
        }
        return mine with { Cards = cards, Wizard = run };
    }

    /// <summary>The world with a card more in its bazaar.</summary>
    public static Career Put(Career world, string spell, string seller) => world with
    {
        Market = world.Market.TakeLast(MostSold - 1).Append(new MarketCard(world.Market.Select(m => m.Id).DefaultIfEmpty(0).Max() + 1, spell, seller)).ToArray(),
    };

    public static Career Take(Career world, int id) => world with { Market = world.Market.Where(m => m.Id != id).ToArray() };
}
