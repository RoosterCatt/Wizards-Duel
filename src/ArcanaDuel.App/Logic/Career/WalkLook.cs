using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Career;

/// <summary>A place of career mode with everybody in it: the long picture, in pencil where nobody has been, and on it enemies, chests, houses' owners, friends and the own wizard, the farther ones first.</summary>
internal sealed class WalkLook
{
    private static readonly IReadOnlyDictionary<string, string> Pictures = new Dictionary<string, string>
    {
        ["square"] = "village", ["toaster-peak"] = "fire", ["freezer-fjord"] = "ice", ["bathtub-bay"] = "storm", ["prop-attic"] = "myth", ["salad-garden"] = "life", ["snoozing-hollow"] = "death",
        ["sandbox-desert"] = "balance", ["teapot-terrace"] = "teapot", ["rusty-fairground"] = "fair", ["crooked-fence-farm"] = "farm", ["hand-me-down-market"] = "market", ["penny-wish-fountain"] = "penny",
        ["arc-1"] = "manor", ["arc-2"] = "cellar", ["arc-3"] = "kitchen", ["arc-4"] = "moon", ["arc-5"] = "cover",
    };

    /// <summary>The picture of a place, as in <see cref="Places"/> and <see cref="WalkPictures"/>.</summary>
    public static string PictureOf(string place) => Pictures[place];

    public const double WizardSize = 1.5, FoeSize = 2.15, BossSize = 3.1;

    /// <summary>The left edge of what is on the screen, in the picture's units, and how large a unit is.</summary>
    public double Left { get; private set; }
    public double Zoom { get; private set; } = 1;
    private string _at = "";

    /// <summary>Keeps the wizard a little left of the middle; the picture never ends inside the screen.</summary>
    public void Follow(CareerKit kit, string place, double x, bool looksLeft, double seconds)
    {
        Zoom = kit.H / CareerWalk.High;
        double wide = kit.W / Zoom, goal = Math.Clamp(x - wide * (looksLeft ? .58 : .42), 0, Math.Max(0, CareerWalk.Wide - wide));
        Left = _at != place ? goal : Left + (goal - Left) * Math.Min(1, seconds * 3.5);
        _at = place;
    }

    public double ToX(double screen) => Left + screen / Zoom;

    /// <summary>Draws the place. <paramref name="use"/> is called with a thing that is clicked.</summary>
    public void Paint(CareerKit kit, CareerGame game, WalkSpot? near, Action<WalkSpot> use)
    {
        var on = kit.On;
        string picture = PictureOf(game.World.At);
        double seen = game.Place.Kind == PlaceKind.Square || game.World.IsCleared(game.World.At) ? CareerWalk.Wide : game.World.StateOf(game.World.At).Seen;
        on.Clip(0, 0, kit.W, kit.H);
        on.Push(-Left * Zoom, 0, Zoom);
        Ground(on, picture, seen, kit.W / Zoom);

        var things = new List<(double Y, Action Draw)>();
        foreach (var spot in CareerWalk.Spots(game.World.At).Where(s => CareerWalk.IsThere(game.World, game.Mine, s) && s.X > Left - 300 && s.X < Left + kit.W / Zoom + 300))
        {
            things.Add((spot.Y, () => Thing(kit, game, spot, ReferenceEquals(spot, near), spot.X > seen)));
            var (w, h) = SizeOf(spot);
            kit.Spot($"Spot_{spot.Kind}_{spot.Number}", (spot.X - w / 2 - Left) * Zoom, (spot.Y - h - 6) * Zoom, w * Zoom, (h + 26) * Zoom, () => use(spot));
        }
        foreach (var friend in game.Friends.Where(f => f.At == game.World.At))
        {
            var (y, scale) = CareerWalk.At(friend.Branch, friend.Depth);
            things.Add((y - .5, () =>
            {
                Walking(kit, friend.School, string.Join('|', friend.Wearing), friend.X, y, scale, friend.LooksLeft, friend.Walks, friend.X, friend.InFight);
                Name(kit, friend.Name, friend.InFight ? "in a fight" : $"Level {friend.Level}", friend.X, y - 262 * scale, "#ffffff");
            }));
        }
        var me = game.Walker;
        things.Add((me.Y, () =>
        {
            on.Shape(PaperLook.Dashes(me.X, me.Y + 2, 62 * me.Scale, 17 * me.Scale, 12), null, "#fff48a", 5);
            Walking(kit, game.Mine.School, CareerKit.Wearing(game.Mine.Wizard, game.Pack), me.X, me.Y, me.Scale, me.LooksLeft, me.Walks, me.Way, false);
        }));
        foreach (var (_, draw) in things.OrderBy(t => t.Y)) draw();
        on.Pop();
        on.Pop();
    }

    /// <summary>The picture: in colour as far as somebody walked, in pencil from there, with a soft edge between.</summary>
    private void Ground(IWideBoard on, string picture, double seen, double wide)
    {
        const double edge = 360;
        const int steps = 12;
        for (int i = 0; i < WalkPictures.Tiles; i++)
        {
            double x = i * WalkPictures.TileWide, right = x + WalkPictures.TileWide;
            if (right < Left || x > Left + wide) continue;
            bool grey = right > seen - edge, coloured = x < seen;
            if (grey)
            {
                if (WalkPictures.Of(picture, i, pencil: true) is { } drawing) on.Photo(drawing, x, 0, WalkPictures.TileWide + .6, WalkPictures.TileHigh);
                else on.Shape(FormattableString.Invariant($"M{x} 0 h{WalkPictures.TileWide} v{WalkPictures.TileHigh} h-{WalkPictures.TileWide} Z"), "#e9ddc0");
            }
            if (!coloured || WalkPictures.Of(picture, i, pencil: false) is not { } photo) continue;
            if (!grey) { on.Photo(photo, x, 0, WalkPictures.TileWide + .6, WalkPictures.TileHigh); continue; }
            void Slice(double from, double to, double strength)
            {
                (from, to) = (Math.Max(from, Math.Max(x, Left)), Math.Min(to, Math.Min(right, Left + wide)));
                if (to <= from) return;
                on.Clip(from, 0, to - from, WalkPictures.TileHigh);
                on.Photo(photo, x, 0, WalkPictures.TileWide + .6, WalkPictures.TileHigh, strength);
                on.Pop();
            }
            Slice(x, seen - edge, 1);
            for (int s = 0; s < steps; s++) Slice(seen - edge + s * edge / steps, seen - edge + (s + 1) * edge / steps, 1 - (s + 1.0) / (steps + 1));
        }
    }

    /// <summary>How much of the screen a thing takes, for clicking on it.</summary>
    private static (double W, double H) SizeOf(WalkSpot s) => s.Kind switch
    {
        SpotKind.Enemy => (230 * s.Scale, 210 * s.Scale), SpotKind.Boss => (330, 330), SpotKind.Trainer => (190, 270), SpotKind.Door => (260, 360), SpotKind.Chest => (150 * s.Scale, 120 * s.Scale),
        SpotKind.Camp => (190, 150), SpotKind.Hidden => (120, 170), SpotKind.Exit => (190, 260), _ => (320, 380),
    };

    private static void Walking(CareerKit kit, string school, string wear, double x, double y, double scale, bool left, bool walks, double way, bool dim)
    {
        double step = way / 34, hop = walks ? Math.Abs(Math.Sin(step)) * 9 * scale : Math.Sin(kit.Time * 2.2) * 1.4, turn = walks ? Math.Sin(step) * 2.6 : 0;
        kit.Wizard(school, wear, x, y, WizardSize * scale, left, hop, turn, dim);
    }

    /// <summary>A name with a line under it, on a dark slip so it can be read over any picture.</summary>
    private static void Name(CareerKit kit, string name, string note, double x, double y, string colour, string? edge = null, string? noteColour = null)
    {
        double w = Math.Max(kit.On.TextWide(name, 23), kit.On.TextWide(note, 18)) + 28, h = note.Length > 0 ? 54 : 34;
        PaperLook.Box(kit.On, x - w / 2, y - h, w, h, 9, "#2a1230d8", edge ?? "#ffffff30", edge is null ? 1.5 : 3);
        kit.Line(name, x, y - h + 24, 23, colour, .5);
        if (note.Length > 0) kit.Line(note, x, y - 9, 18, noteColour ?? edge ?? "#ffe9b0", .5);
    }

    private static void Thing(CareerKit kit, CareerGame game, WalkSpot spot, bool near, bool unseen)
    {
        var (world, mine, place) = (game.World, game.Mine, game.Place);
        double t = kit.Time + spot.X * .01;
        switch (spot.Kind)
        {
            case SpotKind.Enemy or SpotKind.Boss when game.LeadOf(spot) is { } who:
            {
                bool boss = spot.Kind == SpotKind.Boss, waits = boss && world.StateOf(place.Id).Rooms < CareerLevels.DungeonRooms, below = !boss && !CareerWalk.Blocks(world, mine, spot);
                double size = (boss ? BossSize : who.Elite ? FoeSize * 1.15 : FoeSize) * spot.Scale, hop = Math.Abs(Math.Sin(t * 1.7)) * 7 * spot.Scale;
                if (who.Elite) kit.On.Glow(spot.X, spot.Y - 80, 190, 130, "#ffd021", .7);
                string drawing = CareerKit.DrawingOf(who);
                if (drawing.StartsWith("wizard.", StringComparison.Ordinal)) kit.Wizard(who.School, "", spot.X, spot.Y, WizardSize * spot.Scale, left: true, hop: hop);
                else kit.Creature(drawing, who.School, spot.X, spot.Y, size, hop: hop, turn: Math.Sin(t * 1.7) * 1.5, dim: unseen || waits, lighter: below ? .35 : 0);
                double top = spot.Y - (boss ? 250 : 184) * spot.Scale;
                string edge = below ? "#b8b0a8" : who.Elite || boss ? "#ffd021" : who.Level > mine.Level + 4 ? "#ff6a4a" : "#ffffff40";
                if (near || boss || Math.Abs(game.Walker.X - spot.X) < 620) Name(kit, who.Name ?? $"{Palette.SchoolName(who.School)} wizard", $"{(boss ? "Boss, l" : who.Elite ? "Elite, l" : "L")}evel {who.Level}", spot.X, top, "#ffffff", edge, edge == "#ffffff40" ? "#ffe9b0" : null);
                break;
            }
            case SpotKind.Trainer:
                kit.Wizard(spot.School!, string.Join('|', new[] { "hat", "robe" }.Select(s => $"gear.{s}.{spot.School}")), spot.X, spot.Y, 1.3 * spot.Scale, left: game.Walker.X < spot.X, hop: Math.Abs(Math.Sin(t * 1.3)) * 3);
                if (near) Name(kit, CareerWords.Trainer(spot.School!), Palette.SchoolName(spot.School!), spot.X, spot.Y - 236, "#ffffff");
                if (CareerSpells.Next(mine, game.Pack, spot.School!) is { WhyNot: null } && (CareerSpells.IsOwn(mine, spot.School!))) Mark(kit, spot.X + 70, spot.Y - 205 + Math.Sin(t * 3) * 6);
                break;
            case SpotKind.Chest:
                bool free = CareerRules.WhyNotChest(mine, world, place.Id, spot.Number) is null;
                if (free) kit.On.Glow(spot.X, spot.Y - 45, 130, 90, "#ffe27a", .55 + .2 * Math.Sin(t * 3));
                kit.Creature("rogue.chest", "balance", spot.X, spot.Y, 1.35 * spot.Scale, left: false, dim: unseen);
                break;
            case SpotKind.Camp:
                bool burns = CareerRules.WhyNotRest(world, mine.Level, place.Id) is null;
                if (burns) kit.On.Glow(spot.X, spot.Y - 50, 210, 150, "#ff9a2e", .6 + .12 * Math.Sin(t * 7));
                kit.Creature("rogue.campfire", "fire", spot.X, spot.Y, 1.6, left: false, dim: !burns);
                break;
            case SpotKind.Door:
                int rooms = world.StateOf(place.Id).Rooms;
                bool arc = place.Kind == PlaceKind.Arc, done = arc ? spot.Number < rooms : rooms >= CareerLevels.DungeonRooms, open = CareerWalk.FightOf(world, spot) is var (kind, number) && CareerRules.WhyNotFight(world, mine.Level, place.Id, kind, number) is null;
                if (open) kit.On.Glow(spot.X, spot.Y - 150, 210, 210, "#ffd021", .4 + .15 * Math.Sin(t * 2.4));
                kit.Creature("rogue.dungeon", place.School ?? "myth", spot.X, spot.Y + 10, arc ? 2.7 : 3.1, left: false, dim: !open && !done || unseen);
                Name(kit, done ? "Cleared" : $"Room {(arc ? spot.Number : rooms) + 1}", done ? "" : $"Level {CareerDuels.LevelOf(world, place.Id, CareerFightKind.Room, arc ? spot.Number : rooms)}", spot.X, spot.Y - 262, "#ffffff", open ? "#ffd021" : null);
                break;
            case SpotKind.Hidden:
                bool found = mine.Found.Contains(place.Stretch);
                kit.Creature(HiddenDrawing[place.Stretch - 1], "balance", spot.X, spot.Y, 1.5 * spot.Scale, hop: found ? Math.Abs(Math.Sin(t)) * 4 : 0, dim: !found, lighter: found ? 0 : near ? .15 : .45);
                if (near) Name(kit, found ? CareerWords.Hidden[place.Stretch - 1] : "Psst!", "", spot.X, spot.Y - 100, "#ffffff");
                break;
            case SpotKind.Exit:
                Post(kit, spot.X, spot.Y, "Square", left: true);
                break;
            default:
                string sign = spot.Kind switch { SpotKind.Board => "Islands", SpotKind.Bazaar => "Bazaar", SpotKind.Potions => "Potions", SpotKind.Decks => "Decks", SpotKind.Bets => "Bets", _ => "Library" };
                Post(kit, spot.X + 118, spot.Y + 6, sign, left: true);
                break;
        }
    }

    /// <summary>Who hides in each arc: one of our small drawings.</summary>
    internal static readonly IReadOnlyList<string> HiddenDrawing = new[] { "shape.candle", "minion.moth", "minion.egg", "minion.fairy", "minion.librarian" };

    /// <summary>A yellow mark over somebody who has something for the wizard.</summary>
    private static void Mark(CareerKit kit, double x, double y) => kit.On.Words("!", x, y - 24, 46, Inked.Title);

    /// <summary>A signpost.</summary>
    private static void Post(CareerKit kit, double x, double y, string text, bool left)
    {
        var on = kit.On;
        on.Shape(FormattableString.Invariant($"M{x - 6} {y} L{x - 5} {y - 120} L{x + 6} {y - 120} L{x + 7} {y} Z"), "#8a5a2a>#5a3416", ArtColours.WildInk, 3);
        double w = on.Wide(text, 21) + 46, l = x - w / 2, r = x + w / 2, t = y - 142, b = y - 98;
        on.Shape(left ? FormattableString.Invariant($"M{l} {(t + b) / 2} L{l + 20} {t} L{r} {t + 2} L{r - 3} {b} L{l + 20} {b - 1} Z") : FormattableString.Invariant($"M{r} {(t + b) / 2} L{r - 20} {t} L{l} {t + 2} L{l + 3} {b} L{r - 20} {b - 1} Z"),
            "#e0a85a>#a8682a", ArtColours.WildInk, 3.4);
        on.Words(text, x + (left ? 6 : -6), t + 12, 21, Inked.Cream);
    }
}
