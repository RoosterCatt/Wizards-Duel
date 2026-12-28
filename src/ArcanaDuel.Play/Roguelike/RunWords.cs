using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>What both games say about the mana of a run, the campfire and the potion, in one place.</summary>
public static class RunWords
{
    /// <summary>"Mana 80 of 120"; "" in a run without mana.</summary>
    public static string Mana(Run run, ContentPack pack) => run.ManaOff ? "" : $"Mana {RunGear.ManaOf(run, pack)} of {RunGear.MaxMana(run, pack)}";

    /// <summary>The same for the player of a run with others.</summary>
    public static string Mana(Net.RogueView view) => view.Me.ManaOff ? "" : $"Mana {view.Mana} of {view.MaxMana}";

    /// <summary>The line at the top of a campfire: the offer, or what was chosen here ("rest", "fill" or "strengthen").</summary>
    public static string FireLead(string? chosen) => chosen switch
    {
        "rest" => "You chose: Rest.",
        "fill" => "You chose: Fill potion.",
        "strengthen" => "You chose: Strengthen.",
        _ => "You rest at the fire. Choose one of the three.",
    };

    /// <summary>What a campfire's rest does.</summary>
    public static string RestLead(Run run) => $"Sit by the fire and mend: {RunEvents.RestHeal:P0} of your maximum health comes back, never above the maximum{(run.ManaOff ? "" : ", and all your mana")}.";

    /// <summary>What a rest would give here: "+60 health, to 340 of 400. Your mana is back to 120."</summary>
    public static string RestGives(Run before, Run after, ContentPack pack)
    {
        int health = after.Health - before.Health, mana = RunGear.ManaOf(after, pack);
        string heals = health > 0 ? $"+{health} health, to {after.Health} of {RunGear.MaxHealth(before)}" : "", fills = mana > RunGear.ManaOf(before, pack) ? $"Your mana is back to {mana}." : "";
        return heals.Length > 0 && fills.Length > 0 ? $"{heals}. {fills}" : heals.Length + fills.Length > 0 ? heals + fills : "You are not hurt: it changes nothing.";
    }

    /// <summary>[task 7.2] What a competitive score is made of: "3 fights, 1 PvP win, 2 bosses, 2 floors".</summary>
    public static string Score(PlayerScore score)
    {
        ArgumentNullException.ThrowIfNull(score);
        return $"{Many(score.Fights, "fight")}, {Many(score.PvPWins, "PvP win")}, {score.Bosses} {(score.Bosses == 1 ? "boss" : "bosses")}, {Many(score.ArcsCleared, "floor")}";
    }

    /// <summary>[user 2026-12-21] The small line under a name on the scoreboard. While a PvP round gathers (<paramref name="gate"/>) it says who is there; whose run has ended or who is away is not waited for.</summary>
    public static string BoardLine(Net.RogueView view, int id, PlayerScore score, bool gate)
    {
        ArgumentNullException.ThrowIfNull(view);
        string? state = view.Contest == Net.ContestPhase.Over ? null
            : view.Ended.Contains(id) ? "Run over"
            : view.Party.Any(m => m.Id == id && m.Left) ? "Away" : null;
        if (gate) return state ?? (view.Waiting.Contains(id) ? "Still on the way" : "At the gate, waiting");
        return state is null ? Score(score) : $"{state}. {Score(score)}";
    }

    /// <summary>True when that player stands at the gate of the PvP round that gathers.</summary>
    public static bool AtGate(Net.RogueView view, int id)
    {
        ArgumentNullException.ThrowIfNull(view);
        return !view.Waiting.Contains(id) && !view.Ended.Contains(id) && view.Party.Any(m => m.Id == id && !m.Left);
    }

    private static string Many(int count, string what) => count == 1 ? $"1 {what}" : $"{count} {what}s";

    /// <summary>What a chest's XP reached: the last level, and the card picks that come after the gear (only the ones that really come). Empty when no level was reached.</summary>
    public static string ChestReach(StepResult step, LevelUps levelUps)
    {
        ArgumentNullException.ThrowIfNull(step);
        if (step.LevelsReached.Count == 0) return "";
        int picks = RunRewards.LevelUpPickCount(step.LevelsReached, levelUps);
        string reach = $" You reach level {step.LevelsReached[^1]}";
        return picks == 0 ? reach + "." : reach + (picks == 1 ? ": a card pick comes after the gear." : ": card picks come after the gear.");
    }

    public static string StrengthenLead => $"Train by the fire: you gain the experience of {RunEvents.StrengthenElites} elite enemies, and a level it reaches may bring a card.";

    /// <summary>What Strengthen would give here: "+120 XP. You reach level 3."</summary>
    public static string StrengthenGives(Run run, MapNode node, LevelUps levelUps)
    {
        ArgumentNullException.ThrowIfNull(node);
        var reached = RunEvents.Strengthen(run, node, Runs.EliteXp(node.Level), levelUps).LevelsReached;
        return $"+{RunEvents.StrengthenElites * Runs.EliteXp(node.Level)} XP.{(reached.Count == 0 ? "" : $" You reach level {reached[^1]}.")}";
    }

    public const string StorySurprise = "You find out what it gives when you choose.";

    // ---- the page before a fight, with others (task 7.9) ----

    /// <summary>An ambush, before the fight: "weaker" and "slow" are said only when it is so (<see cref="RunDuels.Eased"/> eases it for a player alone against three or more, as the pool file says).
    /// The help every small party gets in every fight (<see cref="RunDuels.Helped"/>) is nothing unusual and is not said.</summary>
    public static string Ambush(DuelPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        bool weaker = plan.SideA.Count == 1 && plan.SideB.Count >= 3 && plan.SideB.Any(s => s.HealthPercent < 100), slow = plan.SideB.Any(s => s.SlowPips);
        return $"An ambush! {plan.SideB.Count} enemies leap out at you." + (weaker, slow) switch
        {
            (true, true) => " They are weaker than usual, and slow to gather pips.",
            (true, false) => " They are weaker than usual.",
            (false, true) => " They are slow to gather pips.",
            _ => "",
        };
    }

    /// <summary>What the party meets behind a question mark.</summary>
    public static string Meets(Net.FightAhead ahead)
    {
        ArgumentNullException.ThrowIfNull(ahead);
        int us = ahead.Fight.Plan.SideA.Count, them = ahead.Fight.Plan.SideB.Count;
        return ahead.Rolled switch
        {
            { Kind: MysteryKind.Event, Event: EventKind.PvPDuel } or { Kind: MysteryKind.PvP } => them == 1 ? "A wizard steps out and challenges you." : $"{them} wizards step out and challenge you.",
            { Kind: MysteryKind.Event } => "Enemies bar the road.",
            { Kind: MysteryKind.Team } => $"A team fight, {us} against {them}.",
            { Kind: MysteryKind.Ambush } => Ambush(ahead.Fight.Plan),
            _ => "A miniboss blocks the road.",
        };
    }

    public static readonly IReadOnlyList<string> DungeonFightNames = new[] { "Regular enemies", "Elite enemies", "The miniboss" };

    /// <summary>What a cleared dungeon gives each wizard.</summary>
    public static string DungeonPrize => $"Prize for clearing all {RunCoop.DungeonFightCount}: {RunEvents.DungeonGearPicks} picks of gear ({RunEvents.DungeonGearChoices} pieces each), the best spell of your school you can use, and a pack of {RunRewards.CardCount(Rewards.PackSize)} of the kind you choose.";

    /// <summary>The heading and the words of the page before a fight.</summary>
    public static (string Title, string Lead) Before(Net.FightAhead ahead)
    {
        ArgumentNullException.ThrowIfNull(ahead);
        return ahead.DungeonFight == 0 ? (ahead.Rolled is { Kind: MysteryKind.Event } ? "Mystery: a fight" : "Mystery", Meets(ahead) + " The fight begins when everybody is ready.")
            : ($"Dungeon: fight {ahead.DungeonFight} of {RunCoop.DungeonFightCount}", $"{DungeonFightNames[ahead.DungeonFight - 1]}. Health and mana carry from fight to fight. The dungeon is saved only at its end: who stops the run here starts it again. The fight begins when everybody is ready.");
    }

    /// <summary>The words over the prize of a dungeon: the school spell by its name.</summary>
    public static string Prize(DungeonReward prize)
    {
        ArgumentNullException.ThrowIfNull(prize);
        int cards = prize.Packs.Count > 0 ? prize.Packs.Max(p => p.Cards.Count) : 0;
        var parts = new List<string>();
        if (prize.SchoolSpell is { } own) parts.Add($"{own.FullName}, the best spell of your school you can use");
        if (cards > 0) parts.Add($"a pack of {RunRewards.CardCount(cards)} of the kind you choose");
        int gear = prize.GearPicks.Count(l => l.Count > 0);
        if (gear > 0) parts.Add(gear == 1 ? "a piece of gear to choose" : $"{gear} pieces of gear to choose");
        return parts.Count == 0 ? "The dungeon is cleared. There was nothing in it for you." : $"The dungeon is cleared. Your prize: {string.Join(", ", parts.SkipLast(1))}{(parts.Count > 1 ? " and " : "")}{parts[^1]}.";
    }

    // ---- the purple potion ----

    private static string Fills(Run run) => run.ManaOff ? "health" : "health and mana";
    public static string Bottles(Run run) => run.Bottles == 1 ? run.FullBottles == 1 ? "1 full bottle" : "1 empty bottle" : $"{run.FullBottles} of {run.Bottles} bottles full";

    /// <summary>What the bottles beside health and mana say under the mouse: what a click does, or why it does nothing.</summary>
    public static string PotionTip(Run run, ContentPack pack) => $"Purple potion: {Bottles(run)}. {RunPotion.WhyNot(run, pack) ?? $"Click to drink one: it fills your {Fills(run)}."}";
    public static string PotionDrunk(Run run) => $"You drank a bottle: your {Fills(run)} {(run.ManaOff ? "is" : "are")} full.";
    public static string FillButton(int price) => $"Fill a bottle ({price} gold)";
    public static string BottleFilled(Run run) => $"You filled a bottle: {Bottles(run)}.";

    /// <summary>Why the bazaar's button is off, or null.</summary>
    public static string? WhyNotBuy(Run run) => RunPotion.WhyNotFill(run) ?? (run.Gold >= RunPotion.FillPrice(run.Level) ? null : $"Filling a bottle costs {RunPotion.FillPrice(run.Level)} gold.");

    /// <summary>The campfire's third choice.</summary>
    public static string FillLead(Run run) => $"Fill one empty bottle with purple potion. Between fights it fills your {Fills(run)}.";
    public static string FillGives(Run run) => RunPotion.WhyNotFill(run) ?? $"{Bottles(run with { FullBottles = run.FullBottles + 1 })}.".Replace("1 full bottle.", "Your bottle is full again.", StringComparison.Ordinal);

    // ---- what a deal at a bazaar was, alone or with others ----

    /// <summary>The Save tab of the backpack in a run with others: nobody saves by hand there, and leaving is not ending it for the others.</summary>
    public static string OnlineSave(bool coop, bool host) => !coop ? "A run with others is played in one go: there is nothing to save. Leave ends your run with the score it has, and the others play on."
        : host ? "Your game saves the run after every step. When you leave, the run stops for everybody; you can continue it from the lobby with the same players."
        : "The host's game saves the run after every step. When you leave, the computer plays your wizard for the others, and you can come back as long as they play.";

    public static string PutInStash(int gold) => $"You put {gold} gold in your stash.";
    public static string TookFromStash(int gold) => $"You took {gold} gold back.";

    /// <summary>A combine that was done: <paramref name="after"/> is the run after it. A card that did not reach the pile chosen for it (its limits) says so.</summary>
    public static string Combined(Run after, Core.Spell upgrade, CardDestination dest)
    {
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(upgrade);
        bool treasure = dest == CardDestination.Treasure;
        bool stays = dest != CardDestination.Collection && after.Deck is { } deck && DeckRules.Copies(deck, upgrade.Id, treasure) == 0;
        return $"You combined {Bazaar.CombineCopies} cards into {upgrade.FullName}." + (stays ? $" It stays in your collection: the {(treasure ? "treasure pile" : "main deck")} has no room for it." : "");
    }
}
