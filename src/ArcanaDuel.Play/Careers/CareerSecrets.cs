using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>The secret trainers and sellers who hide in some houses. Trainers teach the other versions of spells the wizard has learned, for a spell point each as in another school; sellers have single cards of such
/// versions, at the bazaar's price. No card and no price is new.</summary>
public static class CareerSecrets
{
    /// <summary>So many trainers and so many sellers there are, and so many cards a seller has after each trip.</summary>
    public const int Each = 3, Wares = 4;

    private static readonly IReadOnlyList<IReadOnlyList<string>> Schools = new[] { new[] { "fire", "ice", "storm" }, new[] { "myth", "life", "death" }, new[] { "balance", "sun", "star", "moon", "shadow" } };

    /// <summary>The versions one of them knows, by level.</summary>
    private static IEnumerable<Spell> Known(ContentPack pack, int number) =>
        pack.Spells.Where(s => s.VersionOf is not null && s.GoesInDecks && s.Fusion is null && !s.ItemOnly && s.AllowedInPvE && s.Level is >= 1 && Schools[number - 1].Contains(s.SchoolId, StringComparer.OrdinalIgnoreCase)).OrderBy(s => s.Level);

    /// <summary>What a secret trainer shows this wizard: every version of a spell it has learned, also the ones it knows already.</summary>
    public static IReadOnlyList<Lesson> Lessons(Career mine, ContentPack pack, int trainer) =>
        Known(pack, trainer).Where(s => CareerSpells.IsTrained(mine, s.VersionOf!)).Select(s => new Lesson(s, CareerSpells.OtherSchoolPoints,
            CareerSpells.IsTrained(mine, s.Id) ? "You know this one."
            : s.Level > mine.Level ? $"You can learn this at level {s.Level}."
            : CareerSpells.PointsLeft(mine) < CareerSpells.OtherSchoolPoints ? $"You need a spell point. You get one every {CareerSpells.LevelsPerPoint} levels." : null)).ToArray();

    /// <summary>The career with that version learned; the same one when it can not be learned now.</summary>
    public static Career Learn(Career mine, ContentPack pack, int trainer, string spell) =>
        Lessons(mine, pack, trainer).FirstOrDefault(l => l.Spell.Id == spell) is { WhyNot: null } lesson
            ? mine with { Trained = mine.Trained.Append(spell).ToArray(), PointsSpent = mine.PointsSpent + lesson.Points } : mine;

    /// <summary>The cards of a secret seller since the last trip, none above the wizard's level. Each can be bought once (<see cref="CareerMarket.Buy(Career, MarketOffer)"/>).</summary>
    public static IReadOnlyList<MarketOffer> Offers(Career mine, ContentPack pack, int seller)
    {
        var all = Known(pack, seller).Where(s => s.Level <= mine.Level).ToList();
        var dice = new SeededRandom(RunSeeds.For(mine.Wizard.Seed, seller, mine.Trips, "careersecrets"));
        var offers = new List<MarketOffer>();
        for (int i = 0; i < Wares && all.Count > 0; i++)
        {
            var spell = all[(int)(dice.NextDouble() * all.Count)];
            all.Remove(spell);
            int slot = 10 * (1 + seller) + i;                       // beside the bazaar's own places
            if (!CareerMarket.IsBought(mine, slot)) offers.Add(new MarketOffer(slot, spell, CareerMarket.BuyPrice(mine, pack, spell)));
        }
        return offers;
    }
}
