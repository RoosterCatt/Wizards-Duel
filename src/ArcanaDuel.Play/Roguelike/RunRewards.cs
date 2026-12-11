using ArcanaDuel.Core;
using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One reward to show: <see cref="IsPack"/> = all <see cref="Cards"/> are kept; else the player picks one of them (<see cref="Cards"/> may hold fewer than 3, or none).
/// <see cref="ForLevel"/> is the level this pick is for (null for the win's own reward).</summary>
public sealed record RewardOffer(bool IsPack, IReadOnlyList<Spell> Cards, int? ForLevel);

/// <summary>What the reward screens show after a step: the win's own card pick or pack, then one card pick for each level reached.</summary>
public static class RunRewards
{
    /// <summary>
    /// The rewards of <paramref name="step"/> (the result of the event at <paramref name="node"/>), in the order they are shown. A win that <see cref="StepResult.OffersReward"/>
    /// gives a pack when <see cref="Rewards.PackDrops"/> says so, else <see cref="Rewards.CardPick"/>; each level in <see cref="StepResult.LevelsReached"/> gives one more card pick.
    /// Every roll is of the run, floor and node, so a reload offers the same cards. Nothing to show gives an empty list.
    /// </summary>
    public static IReadOnlyList<RewardOffer> For(MapNode node, StepResult step, ContentPack pack)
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
                ? new RewardOffer(true, Rewards.Pack(run, pack, seed), null)
                : new RewardOffer(false, Rewards.CardPick(run, pack, seed), null));
        }
        // [rule 9] A level-up offers its own pick — LEFT a Universal card, MIDDLE the best own-school spell, RIGHT another own-school spell — not the win's support/enchant pick.
        foreach (int level in step.LevelsReached)
            offers.Add(new RewardOffer(false, Rewards.LevelUpPick(run, pack, RunSeeds.For(run.Seed, run.Arc, node.Id, $"levelreward{level}")), level));
        return offers;
    }
}
