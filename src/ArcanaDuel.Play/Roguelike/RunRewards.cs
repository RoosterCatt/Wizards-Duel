using ArcanaDuel.Core;
using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One reward to show: <see cref="IsPack"/> = all <see cref="Cards"/> are kept; else the player picks one of them (<see cref="Cards"/> may hold fewer than 3, or none).
/// <see cref="ForLevel"/> is the level this pick is for (null for the win's own reward).
/// [U26/U29] For a victory PACK, <see cref="PackChoices"/> is set: the player first chooses one of the kinds (Universal, a school of their choice, the seeded <see cref="OtherKind"/>), each
/// giving the 4-card victory layout; the screen shows the choice and takes the chosen kind's cards. <see cref="Cards"/> is then empty until a kind is picked.</summary>
public sealed record RewardOffer(bool IsPack, IReadOnlyList<Spell> Cards, int? ForLevel)
{
    public IReadOnlyList<PackKindOption>? PackChoices { get; init; }
    /// <summary>[U26] The id of the seeded "other" kind in <see cref="PackChoices"/>, so a screen can feature it; null when there is no choice.</summary>
    public string? OtherKind { get; init; }

    /// <summary>[U20] How many cards the pack on show holds: a pick is not a pack (its own cards); a pack with a kind choice (victory) holds as many as its largest kind; else the offer's own cards.</summary>
    public int PackCount => PackChoices is { Count: > 0 } choices ? choices.Max(o => o.Cards.Count) : Cards.Count;
}

/// <summary>[ours, U26] One selectable kind in a received-pack choice: its id (a school, Enchantment, Support, or <see cref="Rewards.UniversalKind"/>), its screen name, and the cards it gives
/// (the 4-card victory layout for a win, or a 5-card pack for a dungeon/story). <see cref="IsSchool"/> groups the seven schools under "a school of your choice" on a screen.</summary>
public sealed record PackKindOption(string Kind, string Name, IReadOnlyList<Spell> Cards)
{
    public bool IsSchool => Spell.SevenSchools.Contains(Kind, StringComparer.OrdinalIgnoreCase);
    public bool IsUniversal => Kind == Rewards.UniversalKind;
}

/// <summary>What the reward screens show after a step: the win's own card pick or pack, then one card pick for each level reached.</summary>
public static class RunRewards
{
    /// <summary>
    /// The rewards of <paramref name="step"/> (the result of the event at <paramref name="node"/>), in the order they are shown. A win that <see cref="StepResult.OffersReward"/>
    /// gives a pack when <see cref="Rewards.PackDrops"/> says so, else <see cref="Rewards.CardPick"/>; each level in <see cref="StepResult.LevelsReached"/> gives one more card pick.
    /// Every roll is of the run, floor and node, so a reload offers the same cards. Nothing to show gives an empty list.
    /// </summary>
    public static IReadOnlyList<RewardOffer> For(MapNode node, StepResult step, ContentPack pack, LevelUps? levelUps = null)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(pack);
        var run = step.Run;
        var offers = new List<RewardOffer>();
        if (step.OffersReward)
        {
            int seed = RunSeeds.For(run.Seed, run.Arc, node.Id, "reward");
            offers.Add(Rewards.PackDrops(run, seed)
                ? VictoryPackOffer(run, node, pack)
                : new RewardOffer(false, Rewards.CardPick(run, pack, seed), null));
        }
        // [rule 9] A level-up offers its own pick — LEFT a Universal card, MIDDLE the best own-school spell, RIGHT another own-school spell — not the win's support/enchant pick.
        // [E10] Only a level that divides by RewardEvery gets its pick; each keeps its own "levelreward{level}" seed, so the picks that remain are the same cards as with every level.
        foreach (int level in step.LevelsReached.Where(l => GivesPick(l, levelUps)))
            offers.Add(new RewardOffer(false, Rewards.LevelUpPick(run, pack, RunSeeds.For(run.Seed, run.Arc, node.Id, $"levelreward{level}")), level));
        return offers;
    }

    /// <summary>[E10] How many of <paramref name="levelsReached"/> give a level-up card pick: those that divide by <see cref="LevelUps.RewardEvery"/> (null = built-in, every level). The one rule
    /// <see cref="For"/> and the chest text both use.</summary>
    public static int LevelUpPickCount(IReadOnlyList<int> levelsReached, LevelUps? levelUps = null)
    {
        ArgumentNullException.ThrowIfNull(levelsReached);
        return levelsReached.Count(l => GivesPick(l, levelUps));
    }

    private static bool GivesPick(int level, LevelUps? levelUps) => level % Math.Max(1, (levelUps ?? LevelUps.BuiltIn).RewardEvery) == 0;

    /// <summary>[U20] "5 cards" / "1 card": how a screen names the size of a pack, so every pack page says the real count and never a number written into the screen.</summary>
    public static string CardCount(int count) => count == 1 ? "1 card" : $"{count} cards";

    /// <summary>[U20] The title of a pack page: "A pack of 5 cards" (the count of the pack on show, not a fixed number).</summary>
    public static string PackTitle(int count) => $"A pack of {CardCount(count)}";

    /// <summary>[U21/E3b] The start pack of a new run as a reward offer: the 5 cards of <see cref="Rewards.StartPack"/>, all kept, NO kind choice (the start pack is excepted from U26). Rolled from the run
    /// (purpose <c>start-pack</c>, node 0), so a reload shows the same cards. Null when the pack is empty (a pack with no cards at all: nothing to show).</summary>
    public static RewardOffer? StartPackOffer(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var cards = Rewards.StartPack(run, pack, RunSeeds.For(run.Seed, run.Arc, 0, "start-pack"));
        return cards.Count == 0 ? null : new RewardOffer(true, cards, null);
    }

    /// <summary>[items 10 and 11] The extra card pack bought with points for a new run: the pack a won fight gives, rolled apart (purposes <c>bought-other</c>, <c>bought-pack-</c> + kind, node 0).
    /// Null when no kind has a card.</summary>
    public static RewardOffer? BoughtPackOffer(Run run, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(pack);
        var offer = KindChoice(run, 0, pack, "bought-other", "bought-pack-");
        return offer.PackCount == 0 ? null : offer;
    }

    /// <summary>[U26/U29] A victory pack as a 3-way kind choice: Universal, a school of the player's choice, and the seeded "other" kind (<see cref="Rewards.PackChoiceKinds"/>), each giving the
    /// 4-card victory layout (<see cref="Rewards.VictoryPack"/>). Only kinds that give at least one card are offered. The "other" kind and each kind's cards are rolled from the run, floor and
    /// node, so a reload offers the same packs.</summary>
    private static RewardOffer VictoryPackOffer(Run run, MapNode node, ContentPack pack) => KindChoice(run, node.Id, pack, "pack-other", "reward-pack-");

    private static RewardOffer KindChoice(Run run, int node, ContentPack pack, string otherPurpose, string packPurpose)
    {
        int otherSeed = RunSeeds.For(run.Seed, run.Arc, node, otherPurpose);
        var options = Rewards.PackChoiceKinds(run, otherSeed)
            .Select(kind => new PackKindOption(kind, Rewards.PackKindName(kind),
                Rewards.VictoryPack(run, pack, kind, RunSeeds.For(run.Seed, run.Arc, node, packPurpose + kind))))
            .Where(o => o.Cards.Count > 0).ToArray();
        return new RewardOffer(true, Array.Empty<Spell>(), null) { PackChoices = options, OtherKind = Rewards.OtherKind(run, otherSeed) };
    }

    /// <summary>[U26] The kinds a STORY pack lets the player choose among (Universal, a school of their choice, the seeded "other"), each with its 5-card pack (<see cref="Rewards.PackOfKind"/>,
    /// the same cards <see cref="Stories.Resolve"/> grants when that kind is passed to it). Only kinds that give a card are offered.</summary>
    public static IReadOnlyList<PackKindOption> StoryPackChoices(Run run, MapNode node, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(pack);
        int otherSeed = RunSeeds.For(run.Seed, run.Arc, node.Id, "pack-other");
        return Rewards.PackChoiceKinds(run, otherSeed)
            .Select(kind => new PackKindOption(kind, Rewards.PackKindName(kind),
                Rewards.PackOfKind(run, pack, kind, RunSeeds.For(run.Seed, run.Arc, node.Id, "story-pack-" + kind))))
            .Where(o => o.Cards.Count > 0).ToArray();
    }
}
