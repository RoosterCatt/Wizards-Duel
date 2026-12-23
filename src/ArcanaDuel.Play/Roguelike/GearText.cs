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

/// <summary>One line of the comparison with the worn piece: its words and the way it goes (1 better, -1 worse, 0 the same).</summary>
public sealed record GearLine(string Text, int Way);

/// <summary>
/// The words of gear for the screens of both games (C7, W4): a piece's stats as lines, and what changes when a piece replaces the one worn in its slot. It decides nothing
/// and adds no number: every value is one the piece holds, a percent only shown as a whole percent.
/// </summary>
public static class GearText
{
    /// <summary>What a tip says of the comparison with the worn piece.</summary>
    public const string HoldShift = "Hold Shift to compare it with what you wear", YouWear = "You wear", ThisOne = "This one";

    /// <summary>"Hat", "Wand": the slot as a word.</summary>
    public static string SlotName(string slot) => string.IsNullOrEmpty(slot) ? slot : char.ToUpperInvariant(slot[0]) + slot[1..];

    /// <summary>"Uncommon hat": the kind and the slot, for the popup (the colour of the frame says it too, but not to everybody).</summary>
    public static string KindAndSlot(Gear gear) => $"{gear.Tier} {gear.Slot}";

    /// <summary>"12%" / "120", no sign.</summary>
    public static string Plain(double value, bool percent) => value.ToString("0.#", CultureInfo.InvariantCulture) + (percent ? "%" : "");

    /// <summary>"+12%" / "&#x2212;12%" / "+120".</summary>
    public static string Signed(double value, bool percent)
    {
        string n = Math.Abs(value).ToString("0.#", CultureInfo.InvariantCulture) + (percent ? "%" : "");
        return (value < 0 ? TextBits.Minus : "+") + n;
    }

    /// <summary>A rating and the chance it stands for: "55 (38%)"; a plain percent when there is no rating, only the rating when there is no chance to say.</summary>
    public static string RatingAndChance(double rating, double chance) =>
        rating == 0 ? Plain(Pct(chance), true) : chance == 0 ? Plain(rating, false) : $"{Plain(rating, false)} ({Plain(Math.Round(chance * 100.0, MidpointRounding.AwayFromZero), true)})";

    private static double Pct(double fraction) => Math.Round(fraction * 100.0, 1, MidpointRounding.AwayFromZero);

    /// <summary>The stats a piece gives, in a fixed order (health, damage, accuracy, critical, critical rating, block, block rating, armor piercing, power pips, healing, resists, starting pips, stun resist, archmastery, shadow pip rating, pip conversion). Zero ones are left out.</summary>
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

        void Rating(string key, string label, double rating, IReadOnlyDictionary<string, double> bySchool)      // a rating is a number, no percent
        {
            Flat(key, label, rating);
            foreach (var (school, v) in bySchool.OrderBy(p => p.Key, StringComparer.Ordinal)) Flat($"{key}.{school}", $"{TextBits.School(school)} {label.ToLowerInvariant()}", v);
        }

        Flat("health", "Health", gear.MaxHealth);
        Flat("mana", "Mana", gear.MaxMana);
        ByWord("damage", "Damage", gear.DamageBoost, gear.DamageBySchool);
        ByWord("accuracy", "Accuracy", gear.AccuracyBonus, gear.AccuracyBySchool);
        ByWord("crit", "Critical", gear.CritChance, gear.CritBySchool);
        Rating("critrating", "Critical rating", gear.CritRating, gear.CritRatingBySchool);
        ByWord("block", "Block", gear.BlockChance, gear.BlockBySchool);
        Rating("blockrating", "Block rating", gear.BlockRating, gear.BlockRatingBySchool);
        ByWord("pierce", "Armor piercing", gear.Pierce, gear.PierceBySchool);
        Percent("powerpip", "Power pip chance", gear.PowerPipChance);
        Percent("healout", "Healing given", gear.HealingOut);
        Percent("healin", "Healing received", gear.HealingIn);
        foreach (var (school, v) in gear.Resist.OrderBy(p => p.Key, StringComparer.Ordinal)) Percent($"resist.{school}", $"{TextBits.School(school)} resist", v);
        Flat("startpips", "Starting pips", gear.StartingPips);
        Flat("startpower", "Starting power pips", gear.StartingPowerPips);
        Percent("stunresist", "Stun resist", gear.StunResist);
        Flat("archmastery", "Archmastery", gear.Archmastery);
        Flat("shadowrating", "Shadow pip rating", gear.ShadowRating);
        Rating("pipconversion", "Pip conversion", gear.PipConversion, gear.PipConversionBySchool);
        return list;
    }

    /// <summary>What changes when <paramref name="piece"/> takes the place of <paramref name="worn"/> (null = nothing is worn there): one line for every stat either has, in the
    /// order of <see cref="Stats"/>, the ones that do not change left out.</summary>
    public static IReadOnlyList<GearChange> Compare(Gear? worn, Gear piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        return Changes(worn, piece).Where(c => c.Delta != 0).ToArray();
    }

    /// <summary>[user, playtest of 0.8.4.4: Shift] The lines of <paramref name="piece"/> beside the worn one: every stat either has, with what it changes; for a deck piece also what it holds.</summary>
    public static IReadOnlyList<GearLine> Against(Gear worn, Gear piece)
    {
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(piece);
        GearLine Line(GearChange c, string now) => new($"{c.Label} {now}{(c.Delta == 0 ? "" : $" ({c.Text})")}", Math.Sign(c.Delta));
        var lines = Changes(worn, piece).Select(c => Line(c, c.After == 0 ? "none" : Signed(c.After, c.Percent))).ToList();
        if (piece.Slot != "deck") return lines;
        var (before, after) = (RunGear.DeckLimitsOf(new[] { worn }), RunGear.DeckLimitsOf(new[] { piece }));
        foreach (var (label, b, a) in new[] { ("Cards in the deck", before.Cards, after.Cards), ("Copies of one card", before.Copies, after.Copies),
                     ("Copies of a card of its school", before.SchoolCopies, after.SchoolCopies), ("Treasure cards", before.Treasure, after.Treasure) })
            lines.Add(Line(new GearChange(label, b, a, false), Plain(a, false)));
        return lines;
    }

    private static List<GearChange> Changes(Gear? worn, Gear piece)
    {
        var before = (worn is null ? Array.Empty<GearStat>() : Stats(worn)).ToDictionary(s => s.Key);
        var after = Stats(piece).ToDictionary(s => s.Key);
        var keys = after.Keys.Concat(before.Keys).Distinct().OrderBy(Rank).ThenBy(k => k, StringComparer.Ordinal).ToArray();
        var changes = new List<GearChange>();
        foreach (var key in keys)
        {
            var (b, a) = (before.GetValueOrDefault(key), after.GetValueOrDefault(key));
            var shape = a ?? b!;
            changes.Add(new GearChange(shape.Label, b?.Value ?? 0, a?.Value ?? 0, shape.Percent));
        }
        return changes;
    }

    private static readonly string[] Kinds = { "health", "mana", "damage", "accuracy", "crit", "critrating", "block", "blockrating", "pierce", "powerpip", "healout", "healin", "resist", "startpips", "startpower",
        "stunresist", "archmastery", "shadowrating", "pipconversion" };

    /// <summary>Where a stat stands in a listing: by kind (<see cref="Stats"/>'s order), the all-school one before the per-school ones.</summary>
    private static int Rank(string key) => Array.IndexOf(Kinds, key.Split('.')[0]);

    /// <summary>What a deck piece lets the editor hold, as a line ("Deck: 60 cards, 4 of one card, 6 of one card of its school, 25 treasure cards"), or null for a piece of another slot.</summary>
    public static string? DeckLine(Gear gear)
    {
        ArgumentNullException.ThrowIfNull(gear);
        var bits = new List<string>();
        if (gear.Slot != "deck") return null;
        var (cards, side) = RunGear.RoomOf(gear);
        bits.Add($"{cards} cards");
        if (gear.MaxCopies is { } copies) bits.Add($"{copies} of one card");
        if (gear.MaxSchoolCopies is { } school) bits.Add($"{school} of one card of its school");
        bits.Add($"{side} treasure cards");
        return "Deck holds " + string.Join(", ", bits);
    }

    /// <summary>The item cards a piece brings, as words: "Fire Cat x2", with the letter of a version ("Jury Duty B"). [ours] Item cards made from two versions of one spell have the same name
    /// and no letter: the second one of a piece is "Orchard Warden (another version)".</summary>
    public static IReadOnlyList<string> Cards(Gear gear, ContentPack pack)
    {
        ArgumentNullException.ThrowIfNull(gear);
        ArgumentNullException.ThrowIfNull(pack);
        var names = new HashSet<string>();
        return gear.ItemCards.Select(c =>
        {
            string name = pack.Spell(c.SpellId).FullName;
            if (!names.Add(name)) name += " (another version)";
            return c.Copies == 1 ? name : $"{name} x{c.Copies}";
        }).ToArray();
    }
}
