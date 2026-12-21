using ArcanaDuel.Content;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>What both games say about the mana of a run, the campfire and the potion, in one place.</summary>
public static class RunWords
{
    /// <summary>"Mana 80 of 120".</summary>
    public static string Mana(Run run, ContentPack pack) => $"Mana {RunGear.ManaOf(run, pack)} of {RunGear.MaxMana(run, pack)}";

    /// <summary>The same for the player of a run with others.</summary>
    public static string Mana(Net.RogueView view) => $"Mana {view.Mana} of {view.MaxMana}";

    /// <summary>What a campfire's rest does.</summary>
    public static string RestLead => $"Sit by the fire and mend: {RunEvents.RestHeal:P0} of your maximum health comes back, never above the maximum, and all your mana.";

    /// <summary>What a rest would give here: "+60 health, to 340 of 400. Your mana is back to 120."</summary>
    public static string RestGives(Run before, Run after, ContentPack pack)
    {
        int health = after.Health - before.Health, mana = RunGear.ManaOf(after, pack);
        string heals = health > 0 ? $"+{health} health, to {after.Health} of {RunGear.MaxHealth(before)}" : "", fills = mana > RunGear.ManaOf(before, pack) ? $"Your mana is back to {mana}." : "";
        return heals.Length > 0 && fills.Length > 0 ? $"{heals}. {fills}" : heals.Length + fills.Length > 0 ? heals + fills : "You are not hurt: it changes nothing.";
    }

    public static string PotionButton(int price) => $"Health and mana potion ({price} gold)";
    public const string PotionDrunk = "You drank the potion and are back to full health and mana.";
}
