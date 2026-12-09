using System.Globalization;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>One stat of a piece of gear as a screen lists it (C7, W4): the key it is told apart by (so two pieces can be compared), its label, its number as it reads
/// (a percent as 12 for 12%, health and pips as they are) and whether it is a percent. Read-only: it only restates what <see cref="Gear"/> holds.</summary>
public sealed record GearStat(string Key, string Label, double Value, bool Percent)
{
    /// <summary>"+120" or "+12%".</summary>
    public string Text => GearText.Signed(Value, Percent);
}

/// <summary>What one stat does between the worn piece and another one: both numbers as they read (0 where a piece has none) and the way it moves.</summary>
public sealed record GearChange(string Label, double Before, double After, bool Percent)
{
    public double Delta => Math.Round(After - Before, 1, MidpointRounding.AwayFromZero);
    public bool Better => Delta > 0;

    /// <summary>"+8" or "&#x2212;3%".</summary>
    public string Text => GearText.Signed(Delta, Percent);

    /// <summary>The two numbers on their own: "120", "12%".</summary>
    public string BeforeText => GearText.Plain(Before, Percent);
    public string AfterText => GearText.Plain(After, Percent);
}

/// <summary>
/// The words of gear for the screens of both games (C7, W4): a piece's stats as lines, and what changes when a piece replaces the one worn in its slot. It decides nothing
/// and adds no number: every value is one the piece holds, a percent only shown as a whole percent. Mana is stored on a piece and has no effect, so it is not listed.
/// </summary>
public static class GearText
{
    /// <summary>"Hat", "Wand": the slot as a word.</summary>
    public static string SlotName(string slot) => string.IsNullOrEmpty(slot) ? slot : char.ToUpperInvariant(slot[0]) + slot[1..];

    /// <summary>"12%" / "120", no sign.</summary>
    public static string Plain(double value, bool percent) => value.ToString("0.#", CultureInfo.InvariantCulture) + (percent ? "%" : "");

    /// <summary>"+12%" / "&#x2212;12%" / "+120".</summary>
    public static string Signed(double value, bool percent)
    {
        string n = Math.Abs(value).ToString("0.#", CultureInfo.InvariantCulture) + (percent ? "%" : "");
        return (value < 0 ? TextBits.Minus : "+") + n;
    }

    private static double Pct(double fraction) => Math.Round(fraction * 100.0, 1, MidpointRounding.AwayFromZero);

    /// <summary>The stats a piece gives, in a fixed order (health, damage, accuracy, critical, block, armor piercing, power pips, healing, resists, starting pips). Zero ones are left out.</summary>
    public static IReadOnlyList<GearStat> Stats(Gear gear)
    {
        ArgumentNullException.ThrowIfNull(gear);
        var list = new List<GearStat>();
        void Flat(string key, string label, double value) { if (value != 0) list.Add(new GearStat(key, label, value, false)); }
        void Percent(string key, string label, double fraction) { if (Pct(fraction) != 0) list.Add(new GearStat(key, label, Pct(fraction), true)); }
        void ByWord(string key, string label, double fraction, IReadOnlyDictionary<string, double> bySchool)
        {
            Percent(key, label, fraction);
            foreach (var (school, v) in bySchool.OrderBy(p => p.Key, StringComparer.Ordinal)) Percent($"{key}.{school}", $"{TextBits.School(school)} {label.ToLowerInvariant()}", v);
        }

        Flat("health", "Health", gear.MaxHealth);
        ByWord("damage", "Damage", gear.DamageBoost, gear.DamageBySchool);
        ByWord("accuracy", "Accuracy", gear.AccuracyBonus, gear.AccuracyBySchool);
        ByWord("crit", "Critical", gear.CritChance, gear.CritBySchool);
        ByWord("block", "Block", gear.BlockChance, gear.BlockBySchool);
        ByWord("pierce", "Armor piercing", gear.Pierce, gear.PierceBySchool);
        Percent("powerpip", "Power pip chance", gear.PowerPipChance);
        Percent("healout", "Healing given", gear.HealingOut);
        Percent("healin", "Healing received", gear.HealingIn);
        foreach (var (school, v) in gear.Resist.OrderBy(p => p.Key, StringComparer.Ordinal)) Percent($"resist.{school}", $"{TextBits.School(school)} resist", v);
        Flat("startpips", "Starting pips", gear.StartingPips);
        Flat("startpower", "Starting power pips", gear.StartingPowerPips);
        return list;
    }

    /// <summary>What changes when <paramref name="piece"/> takes the place of <paramref name="worn"/> (null = nothing is worn there): one line for every stat either has, in the
    /// order of <see cref="Stats"/>, the ones that do not change left out.</summary>
    public static IReadOnlyList<GearChange> Compare(Gear? worn, Gear piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        var before = (worn is null ? Array.Empty<GearStat>() : Stats(worn)).ToDictionary(s => s.Key);
        var after = Stats(piece).ToDictionary(s => s.Key);
        var keys = after.Keys.Concat(before.Keys).Distinct().OrderBy(Rank).ThenBy(k => k, StringComparer.Ordinal).ToArray();
        var changes = new List<GearChange>();
        foreach (var key in keys)
        {
            var (b, a) = (before.GetValueOrDefault(key), after.GetValueOrDefault(key));
            var shape = a ?? b!;
            var change = new GearChange(shape.Label, b?.Value ?? 0, a?.Value ?? 0, shape.Percent);
            if (change.Delta != 0) changes.Add(change);
        }
        return changes;
    }

    private static readonly string[] Kinds = { "health", "damage", "accuracy", "crit", "block", "pierce", "powerpip", "healout", "healin", "resist", "startpips", "startpower" };

    /// <summary>Where a stat stands in a listing: by kind (<see cref="Stats"/>'s order), the all-school one before the per-school ones.</summary>
    private static int Rank(string key) => Array.IndexOf(Kinds, key.Split('.')[0]);

    /// <summary>What a deck piece lets the editor hold, as a line ("Deck: 60 cards, 4 of one card, 6 of one card of its school, 25 treasure cards"), or null for a piece that says nothing.</summary>
    public static string? DeckLine(Gear gear)
    {
        ArgumentNullException.ThrowIfNull(gear);
        var bits = new List<string>();
        if (gear.DeckSize is { } cards) bits.Add($"{cards} cards");
        if (gear.MaxCopies is { } copies) bits.Add($"{copies} of one card");
        if (gear.MaxSchoolCopies is { } school) bits.Add($"{school} of one card of its school");
        if (gear.Sideboard is { } side) bits.Add($"{side} treasure cards");
        return bits.Count == 0 ? null : "Deck holds " + string.Join(", ", bits);
    }

    /// <summary>The item cards a piece brings, as words: "Fire Cat x2".</summary>
    public static IReadOnlyList<string> Cards(Gear gear, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(gear);
        ArgumentNullException.ThrowIfNull(pack);
        return gear.ItemCards.Select(c => c.Copies == 1 ? pack.Spell(c.SpellId).Name : $"{pack.Spell(c.SpellId).Name} x{c.Copies}").ToArray();
    }
}
