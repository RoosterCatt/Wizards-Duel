using ArcanaDuel.Art;

namespace ArcanaDuel.App.Logic;

/// <summary>What a page of the new look stands on: one of our places, or the desk in a colour.</summary>
public readonly record struct PageGround(Place? Place, string Desk = PageLook.Desk);

/// <summary>Which page stands where, for both versions, as on the pictures of the new look (docs/new-look-art/tabs). The old look has its felt everywhere.</summary>
public static class PageGrounds
{
    /// <summary>How far down the head of a page is darker, so that its words can be read on a picture.</summary>
    public const double Head = 74;

    public static readonly PageGround Tournament = new(null, "#5a2a3a"), Bazaar = new(null, "#5a3a5a"), Online = new(null, "#2a5a7a"), Road = new(null, "#3a5a6a"),
        Backpack = new(null, "#6a4a34"), RunDeck = new(null, "#3a5a4a"), Bosses = At("cover"), LineLost = At("storm");

    private static PageGround At(string place) => new(Places.Of(place));

    /// <summary>A page of a run by its heading: what stands there changes with it ("Mystery: a campfire" is a campfire).</summary>
    public static PageGround OfRun(string heading)
    {
        bool Has(string word) => heading.Contains(word, StringComparison.OrdinalIgnoreCase);
        if (Has("bazaar")) return Bazaar;
        if (heading == "Roguelike") return Road;
        if (Has("floor")) return Has("cleared") ? At("village") : Road;
        if (Has("campfire")) return At("balance");
        if (Has("chest") || Has("PvP") || heading == "Starting gear") return At("moon");
        if (Has("dungeon")) return At("farm");
        if (Has("story")) return At("teapot");
        if (Has("mystery") || heading is "Run over" or "The run is over") return At("fair");
        if (Has("a pack of")) return At("cellar");
        if (Has("boons")) return At("cover");
        if (heading is "Final standings" or "Victory" || Has("level ")) return At("fire");
        return heading == "Your run is over" ? At("market") : At("life");           // waiting for the others
    }

    /// <summary>The part that is left, from our own words "Mana 80 of 120"; null when they say nothing.</summary>
    public static double? Share(string words)
    {
        var p = words.Split(' ');
        return p.Length >= 4 && double.TryParse(p[1], System.Globalization.CultureInfo.InvariantCulture, out double now) && double.TryParse(p[3], System.Globalization.CultureInfo.InvariantCulture, out double all) && all > 0
            ? Math.Clamp(now / all, 0, 1) : null;
    }

    /// <summary>The bars of a run in the new look: health is red, mana blue, somebody who is down grey.</summary>
    public const string Health = "#d8432a", Mana = "#3a8fcb", Down = "#9a8a92";
}
