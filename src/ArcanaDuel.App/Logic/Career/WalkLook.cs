using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Career;

/// <summary>How the place one walks in is drawn: flat (<see cref="WalkLook"/>), or in three dimensions in the program that has it.</summary>
/// <summary>The spell that colours the next part of a deep place, from one end of the colours to the next. <see cref="Time"/>: the seconds since the wand went up.</summary>
internal readonly record struct ColourWave(double From, double To, double Time)
{
    /// <summary>All of it is coloured after so many seconds (the sound has its bright end there), and the wizard walks on after so many.</summary>
    public const double Arrives = 1.5, Takes = 1.9;
    /// <summary>How far along the place the border is.</summary>
    public double Front => From + (To - From) * Math.Pow(Math.Clamp(Time / Arrives, 0, 1), 1.6);
    /// <summary>How strong the border is seen.</summary>
    public double Strength => Math.Clamp(Time / .18, 0, 1) * Math.Clamp((Takes - Time) / (Takes - Arrives), 0, 1);
}

internal interface IWalkLook
{
    /// <summary>Keeps the view at the wizard.</summary>
    void Follow(CareerKit kit, string place, Walker me, double seconds);
    /// <summary>The ground under a point of the screen.</summary>
    (double X, double Z) Ground(double x, double y);
    /// <summary>A totem was used: it shines for a moment.</summary>
    void Rested(WalkSpot spot);
    void Paint(CareerKit kit, CareerGame game, WalkSpot? near, Action<WalkSpot> use);
    /// <summary>Nearer or farther, higher or lower; the flat one stays as it is.</summary>
    void Zoom(int notches) { }
    void Tilt(double down) { }
    /// <summary>Turns the view round the wizard, and whether the button for it is held: when it is not, the view comes back behind a wizard that walks.</summary>
    void Orbit(double degrees) { }
    bool Orbiting { set { } }
    /// <summary>The next part of the place is being coloured; null = nothing is.</summary>
    ColourWave? Wave { get => null; set { } }
}

/// <summary>A board that puts names and marks where they belong by itself: in three dimensions they lie over everything and stay readable.</summary>
internal interface INameBoard
{
    /// <param name="draw">Draws it with its place at 0 0.</param>
    void Hang(double x, double y, Action<CareerKit> draw);
}

/// <summary>A place of career mode with everybody in it: the long picture, in pencil where nobody has been, and on it enemies, chests, houses' owners, friends and the own wizard, the farther ones first.</summary>
internal sealed class WalkLook : IWalkLook
{
    private static readonly IReadOnlyDictionary<string, string> Pictures = new Dictionary<string, string>
    {
        ["square"] = "village", ["toaster-peak"] = "fire", ["freezer-fjord"] = "ice", ["bathtub-bay"] = "storm", ["prop-attic"] = "myth", ["salad-garden"] = "life", ["snoozing-hollow"] = "death",
        ["sandbox-desert"] = "balance", ["teapot-terrace"] = "teapot", ["rusty-fairground"] = "fair", ["crooked-fence-farm"] = "farm", ["hand-me-down-market"] = "market", ["penny-wish-fountain"] = "penny",
        ["arc-1"] = "manor", ["arc-2"] = "cellar", ["arc-3"] = "kitchen", ["arc-4"] = "moon", ["arc-5"] = "cover",
    };

    /// <summary>The picture of a place, as in <see cref="Places"/> and <see cref="WalkPictures"/>.</summary>
    public static string PictureOf(string place) => CareerWalk.IsRoom(place) ? place : Pictures[place];

    public const double WizardSize = 1.5, FoeSize = 2.15, BossSize = 3.1, PersonSize = 2.5, DoorSize = 5;

    /// <summary>The place along the road the screen looks at, how large a unit is, and how far everything is moved up for it.</summary>
    public double Camera { get; private set; }
    public double Zoom { get; private set; } = 1;
    private double _half, _down, _closer = 1;
    private string _at = "";
    private byte[] _floor = Array.Empty<byte>();
    private (WalkSpot Spot, double At)? _rested;

    /// <summary>Keeps the wizard near the middle, and goes a little nearer when it does.</summary>
    public void Follow(CareerKit kit, string place, Walker me, double seconds)
    {
        double goal = Math.Clamp(me.X + (me.LooksLeft ? -120 : 120), 830, CareerWalk.Right - 700), near = 1 + .1 * (CareerWalk.Far - me.Z) / (CareerWalk.Far - CareerWalk.Near);
        bool jump = _at != place;
        Camera = jump ? goal : Camera + (goal - Camera) * Math.Min(1, seconds * 3.4);
        _closer = jump ? near : _closer + (near - _closer) * Math.Min(1, seconds * 2.5);
        _at = place;
        Fit(kit);
    }

    private void Fit(CareerKit kit)
    {
        double whole = kit.H / CareerWalk.High;
        (Zoom, _half, _down) = (whole * _closer, kit.W / 2, whole * 860 * (1 - _closer));
    }

    /// <summary>The ground under a point of the screen, on the part one can walk on.</summary>
    public (double X, double Z) Ground(double x, double y)
    {
        double z = Math.Clamp(CareerWalk.ZOf((y - _down) / Zoom), CareerWalk.Near, CareerWalk.Far);
        return (Camera + (x - _half) / Zoom / CareerWalk.SizeAt(z), z);
    }

    /// <summary>Where something is, from the middle of the screen, before <see cref="Zoom"/>.</summary>
    private double XOf(double x, double z) => (x - Camera) * CareerWalk.SizeAt(z);

    /// <summary>A totem was used: it shines for a moment.</summary>
    public void Rested(WalkSpot spot) => _rested = (spot, -1);

    /// <summary>Draws the place. <paramref name="use"/> is called with a thing that is clicked.</summary>
    public void Paint(CareerKit kit, CareerGame game, WalkSpot? near, Action<WalkSpot> use)
    {
        Fit(kit);
        var on = kit.On;
        var me = game.Walker;
        double seen = game.Place.Kind == PlaceKind.Square || game.World.IsCleared(game.World.At) ? CareerWalk.Wide * 2 : game.World.StateOf(game.World.At).Seen, half = kit.W / Zoom / 2;
        on.Clip(0, 0, kit.W, kit.H);
        on.Push(_half, _down, Zoom);
        var things = new List<(double Z, Action Draw)>();
        Place(kit, WalkScene.Of(PictureOf(game.World.At)), seen, half, me, things);

        // Somebody or something that stands on the ground: drawn with its feet at 0 0, a unit there as large as it is at that distance.
        void Stand(double x, double z, Action draw)
        {
            double sx = XOf(x, z);
            if (Math.Abs(sx) > half + 420) return;
            things.Add((z, () => { on.Push(sx, CareerWalk.RowOf(z), CareerWalk.SizeAt(z)); draw(); on.Pop(); }));
        }
        foreach (var fight in game.Running.Where(f => f.Place == game.World.At && Math.Abs(XOf(f.X, f.Z)) < half + 500))
        {
            Circle(kit, fight);
            things.Add((fight.Z + 60, () =>
            {
                on.Push(XOf(fight.X, fight.Z), CareerWalk.RowOf(fight.Z), CareerWalk.SizeAt(fight.Z));
                Name(kit, CareerWords.FightOf(fight.Who), CareerWords.FightNote(fight), 0, -330 + Math.Sin(kit.Time * 2) * 5, "#ffffff", fight.CanJoin ? "#ffd021" : null);
                on.Pop();
            }));
        }
        foreach (var spot in game.Spots.Where(s => CareerWalk.IsThere(game.World, game.Mine, s)))
        {
            Stand(spot.X, spot.Z, () => Thing(kit, game, spot, ReferenceEquals(spot, near), spot.X > seen));
            var (w, h) = SizeOf(spot);
            double k = CareerWalk.SizeAt(spot.Z) * Zoom, sx = _half + XOf(spot.X, spot.Z) * Zoom, sy = _down + spot.Y * Zoom;
            if (sx > -w * k && sx < kit.W + w * k) kit.Spot($"Spot_{spot.Kind}_{spot.Number}", sx - w / 2 * k, sy - (h + 6) * k, w * k, (h + 26) * k, () => use(spot));
        }
        foreach (var friend in game.Friends.Where(f => f.At == game.World.At))
            Stand(friend.X, friend.Z, () =>
            {
                Walking(kit, friend.School, string.Join('|', friend.Wearing), friend.LooksLeft, friend.Walks, friend.X + friend.Z, friend.InFight);
                Name(kit, friend.Name, friend.InFight ? "in a fight" : $"Level {friend.Level}", 0, -262, "#ffffff", badge: friend.Badge);
            });
        foreach (var wisp in game.Wisps.All.Where(w => w.Shown > 0))
            Stand(wisp.X, wisp.Z, () =>
            {
                double up = 40 + Math.Sin(wisp.Time * 2.3) * 12;
                kit.Shadow(0, 0, 25, 7);
                on.Glow(0, -up - 45, 130, 130, wisp.IsMana ? "#5ab4ff" : "#ff7080", .55 * wisp.Shown);
                on.Push(0, -up, 1, Math.Sin(wisp.Time * 1.7) * 7, wisp.Shown);
                on.Piece(wisp.IsMana ? "rogue.wisp.mana" : "rogue.wisp.health", Palette.SchoolColour(wisp.IsMana ? "ice" : "fire"), -60 * 1.2, -80 * 1.2, 1.2);
                on.Pop();
            });
        Stand(me.X, me.Z - .5, () =>
        {
            on.Shape(PaperLook.Dashes(0, 2, 62, 17, 12), null, "#fff48a", 5);
            Walking(kit, game.Mine.School, CareerKit.Wearing(game.Mine.Wizard, game.Pack), me.LooksLeft, me.Walks, me.Way, false);
        });
        foreach (var (_, draw) in things.OrderByDescending(t => t.Z)) draw();
        on.Pop();
        on.Pop();
    }

    /// <summary>Sky, hills and floor, at once; what stands on the floor goes among the <paramref name="things"/>. In pencil from <paramref name="seen"/> on.</summary>
    private void Place(CareerKit kit, WalkScene? scene, double seen, double half, Walker me, List<(double Z, Action Draw)> things)
    {
        var on = kit.On;
        if (scene is null) { on.Shape(FormattableString.Invariant($"M{-half - 2:0} -200 H{half + 2:0} V1100 H{-half - 2:0} Z"), "#e9ddc0"); return; }
        double wide = 2 * half + 260, sky = 1 - Math.Min(1, seen / CareerWalk.Wide) * .85;      // the sky gets its colours little by little
        void Sky(Picture p, double strength) => on.Photo(p, -wide / 2 - (Camera - CareerWalk.Wide / 2) * .025, -20, wide, 470, strength);
        if (seen < CareerWalk.Wide) { Sky(scene.SkyPencil!, 1); Sky(scene.Sky!, 1 - sky); }
        else Sky(scene.Sky!, 1);

        void Put(WalkStand s, double sx, double strength)
        {
            double k = CareerWalk.SizeAt(s.Z), q = k * s.Scale / s.Thing.Points, y = CareerWalk.Horizon + (CareerWalk.RoadRow - CareerWalk.Horizon - s.Up) * k;
            double colour = Math.Clamp((seen - s.X) / WalkScene.Edge, 0, 1);
            on.Push(sx, y, q, s.Turn, strength);
            if (colour < 1) on.Photo(s.Thing.Pencil!, -s.Thing.FootX, -s.Thing.FootY, s.Thing.Pencil!.Width, s.Thing.Pencil.Height);
            if (colour > 0) on.Photo(s.Thing.Colour, -s.Thing.FootX, -s.Thing.FootY, s.Thing.Colour.Width, s.Thing.Colour.Height, colour);
            on.Pop();
        }
        foreach (var s in scene.Stands)
        {
            double sx = XOf(s.X, s.Z), size = s.Thing.Colour.Width * CareerWalk.SizeAt(s.Z) * s.Scale / s.Thing.Points;
            if (Math.Abs(sx) - size > half) continue;
            if (s.Kind is 's' or 'h') { Put(s, sx, 1); continue; }
            things.Add((s.Z, () =>
            {
                double row = CareerWalk.RowOf(s.Z);
                if (s.Up == 0) kit.Shadow(sx + size * .06, row, size * .36, size * .07);
                if (s.Kind == 'l' && s.X < seen) on.Glow(sx, row - size * 1.6, size * 2.6, size * 2.6, "#ffb446", .5);
                bool hides = s.Z < me.Z && Math.Abs(sx - XOf(me.X, me.Z)) < size / 2 + 60;
                Put(s, sx, hides ? .45 : 1);
            }));
        }
        int points = (int)Math.Ceiling(2 * half) + 2;
        if (_floor.Length != points * WalkScene.FloorHigh * 4) _floor = new byte[points * WalkScene.FloorHigh * 4];
        scene.Floor(_floor, points, Camera, seen, row => (row - CareerWalk.Horizon) / (CareerWalk.RoadRow - CareerWalk.Horizon));
        on.Moving(_floor, points, WalkScene.FloorHigh, -points / 2.0, WalkScene.FloorTop, points, WalkScene.FloorHigh);
    }

    /// <summary>The circle of a running fight on the ground, as wide as it is to walk into: a ring that turns, open for others or closed.</summary>
    private void Circle(CareerKit kit, RunningFight fight)
    {
        string Arc(double from, double to, double r)
        {
            var path = new System.Text.StringBuilder();
            int steps = Math.Max(2, (int)((to - from) / .09));
            for (int i = 0; i <= steps; i++)
            {
                double a = from + (to - from) * i / steps, x = fight.X + Math.Cos(a) * r, z = Math.Max(420, fight.Z + Math.Sin(a) * r);
                path.Append(System.Globalization.CultureInfo.InvariantCulture, $"{(i == 0 ? 'M' : 'L')}{XOf(x, z):0.0} {CareerWalk.RowOf(z):0.0} ");
            }
            return path.ToString();
        }
        string colour = fight.CanJoin ? "#ffd021" : "#b8a8c8";
        const double r = CareerWalk.Circle;
        kit.On.Shape(Arc(0, Math.PI * 2, r) + "Z", fight.CanJoin ? "#ffd02130" : "#6a5a8030", "#2a1230", 9);
        kit.On.Shape(Arc(0, Math.PI * 2, r) + "Z", null, colour, 5);
        double turn = kit.Time * .35;
        for (int i = 0; i < 8; i++)
        {
            double a = turn + i * Math.PI / 4;
            kit.On.Shape(Arc(a, a + .42, r * .86), null, colour, 8);
        }
    }

    /// <summary>How much of the screen a thing takes, for clicking on it.</summary>
    internal static (double W, double H) SizeOf(WalkSpot s) => s.Kind switch
    {
        SpotKind.Enemy => (230 * s.Scale, 210 * s.Scale), SpotKind.Boss => (330, 330), SpotKind.Trainer or SpotKind.SecretTrainer or SpotKind.SecretSeller => (190, 270), SpotKind.Door => (260, 360), SpotKind.Chest => (150 * s.Scale, 120 * s.Scale),
        SpotKind.Totem => (200, 280), SpotKind.Hidden => (120, 170), SpotKind.Exit => (190, 260), _ => (320, 380),
    };

    private static void Walking(CareerKit kit, string school, string wear, bool left, bool walks, double way, bool dim)
    {
        double step = way / 34, hop = walks ? Math.Abs(Math.Sin(step)) * 9 : Math.Sin(kit.Time * 2.2) * 1.4, turn = walks ? Math.Sin(step) * 2.6 : 0;
        kit.Wizard(school, wear, 0, 0, WizardSize, left, hop, turn, dim);
    }

    /// <summary>A name with a line under it, on a dark slip so it can be read over any picture.</summary>
    internal static void Name(CareerKit kit, string name, string note, double x, double y, string colour, string? edge = null, string? noteColour = null, string? badge = null)
    {
        if (kit.On is INameBoard over) { over.Hang(x, y, k => Name(k, name, note, 0, 0, colour, edge, noteColour, badge)); return; }
        double w = Math.Max(Math.Max(kit.On.TextWide(name, 23), kit.On.TextWide(note, 18)), badge is null ? 0 : kit.On.TextWide(badge, 17)) + 28, h = (note.Length > 0 ? 54 : 34) + (badge is null ? 0 : 20);
        PaperLook.Box(kit.On, x - w / 2, y - h, w, h, 9, "#2a1230d8", edge ?? "#ffffff30", edge is null ? 1.5 : 3);
        kit.Line(name, x, y - h + 24, 23, colour, .5);
        if (badge is not null) kit.Line(badge, x, y - h + 44, 17, "#d8c0ff", .5);
        if (note.Length > 0) kit.Line(note, x, y - 9, 18, noteColour ?? edge ?? "#ffe9b0", .5);
    }

    internal void Thing(CareerKit kit, CareerGame game, WalkSpot spot, bool near, bool unseen)
    {
        if (_rested is { At: < 0 } now) _rested = (now.Spot, kit.Time);
        var (world, mine, place) = (game.World, game.Mine, game.Place);
        // Everybody sways in a rhythm of their own. It hangs on who they are, never on where they are: a walking enemy would jump from one end of its sway to the other in every picture.
        double t = kit.Time + spot.Number * 2.3 + (int)spot.Kind;
        switch (spot.Kind)
        {
            case SpotKind.Enemy or SpotKind.Boss when game.LeadOf(spot) is { } who:
            {
                bool boss = spot.Kind == SpotKind.Boss, waits = boss && world.StateOf(place.Id).Rooms < CareerLevels.DungeonRooms, below = !boss && !CareerWalk.Blocks(world, mine, spot);
                double size = (boss ? BossSize : who.Elite ? FoeSize * 1.15 : FoeSize) * spot.Scale, hop = Math.Abs(Math.Sin(t * 1.7)) * 7 * spot.Scale;
                if (who.Elite) kit.On.Glow(0, -80, 190, 130, "#ffd021", .7);
                string drawing = CareerKit.DrawingOf(who);
                if (drawing.StartsWith("wizard.", StringComparison.Ordinal)) kit.Wizard(who.School, "", 0, 0, WizardSize * spot.Scale, left: true, hop: hop);
                else kit.Creature(drawing, who.School, 0, 0, size, hop: hop, turn: Math.Sin(t * 1.7) * 1.5, dim: unseen || waits, lighter: below ? .35 : 0);
                double top = -(boss ? 250 : 184) * spot.Scale;
                string edge = below ? "#b8b0a8" : who.Elite || boss ? "#ffd021" : who.Level > mine.Level + 4 ? "#ff6a4a" : "#ffffff40";
                if (near || boss || Math.Abs(game.Walker.X - spot.X) < 620) Name(kit, who.Name ?? $"{Palette.SchoolName(who.School)} wizard", $"{(boss ? "Boss, l" : who.Elite ? "Elite, l" : "L")}evel {who.Level}", 0, top, "#ffffff", edge, edge == "#ffffff40" ? "#ffe9b0" : null);
                break;
            }
            case SpotKind.Trainer:
                Person(kit, spot, 0, 0, PersonSize * spot.Scale, left: game.Feet.X < spot.X, hop: Math.Abs(Math.Sin(t * 1.3)) * 3);
                if (near) Name(kit, CareerWords.Trainer(spot.School!), Palette.SchoolName(spot.School!), 0, -236, "#ffffff");
                if (CareerSpells.Next(mine, game.Pack, spot.School!) is { WhyNot: null } && (CareerSpells.IsOwn(mine, spot.School!))) Mark(kit, 70, -205 + Math.Sin(t * 3) * 6);
                break;
            case SpotKind.Chest:
                bool free = CareerRules.WhyNotChest(mine, world, place.Id, spot.Number) is null;
                if (free) kit.On.Glow(0, -45, 130, 90, "#ffe27a", .55 + .2 * Math.Sin(t * 3));
                kit.Creature("rogue.chest", "balance", 0, 0, 1.35 * spot.Scale, left: false, dim: unseen);
                break;
            case SpotKind.Totem:
                int left = CareerRules.TotemLeft(mine, place.Id, spot.Number, game.Numbers), lights = (int)Math.Ceiling(3.0 * left / game.Numbers.TotemUses);
                if (left > 0) kit.On.Glow(0, -160, 300, 300, "#fff2a0", .35 + .1 * Math.Sin(t * 2));
                kit.Creature($"rogue.totem.{lights}", "life", 0, 0, 3.4, left: false);
                if (_rested is { } r && ReferenceEquals(r.Spot, spot) && kit.Time - r.At < 1.1) kit.On.Glow(0, -150, 420, 420, "#ffffff", 1 - (kit.Time - r.At) / 1.1);
                if (near) Name(kit, left > 0 ? "Totem" : "Empty for you", left > 0 ? $"{left} of {game.Numbers.TotemUses} uses left" : "", 0, -285, "#ffffff");
                break;
            case SpotKind.Door:
                int rooms = world.StateOf(place.Id).Rooms;
                bool arc = place.Kind == PlaceKind.Arc, done = arc ? spot.Number < rooms : rooms >= CareerLevels.DungeonRooms, open = CareerWalk.FightOf(world, spot) is var (kind, number) && CareerRules.WhyNotFight(world, mine.Level, place.Id, kind, number) is null;
                if (open) kit.On.Glow(0, -150, 210, 210, "#ffd021", .4 + .15 * Math.Sin(t * 2.4));
                kit.Creature("rogue.dungeon", place.School ?? "myth", 0, 10, arc ? 2.7 : 3.1, left: false, dim: !open && !done || unseen);
                Name(kit, done ? "Cleared" : $"Room {(arc ? spot.Number : rooms) + 1}", done ? "" : $"Level {CareerDuels.LevelOf(world, place.Id, CareerFightKind.Room, arc ? spot.Number : rooms)}", 0, -262, "#ffffff", open ? "#ffd021" : null);
                break;
            case SpotKind.Hidden:
                bool found = mine.Found.Contains(place.Stretch);
                kit.Creature(HiddenDrawing[place.Stretch - 1], "balance", 0, 0, 1.5 * spot.Scale, hop: found ? Math.Abs(Math.Sin(t)) * 4 : 0, dim: !found, lighter: found ? 0 : near ? .15 : .45);
                if (near) Name(kit, found ? CareerWords.Hidden[place.Stretch - 1] : "Psst!", "", 0, -100, "#ffffff");
                break;
            case SpotKind.SecretTrainer or SpotKind.SecretSeller:
                kit.On.Glow(0, -130, 190, 190, "#b48aff", .35 + .1 * Math.Sin(t * 2));
                Person(kit, spot, 0, 0, PersonSize, left: game.Feet.X < spot.X, hop: Math.Abs(Math.Sin(t * 1.3)) * 3);
                if (near) Name(kit, CareerWords.Secret(spot), spot.Kind == SpotKind.SecretTrainer ? "Secret trainer" : "Secret seller", 0, -290, "#ffffff", "#d8b8ff");
                break;
            case SpotKind.Exit or SpotKind.Board when CareerWalk.Deep:
                kit.On.Glow(0, -200, 340, 330, "#8ad8ff", .35 + .12 * Math.Sin(t * 1.6));
                kit.Creature("place.world-door", "myth", 0, 0, DoorSize, left: false);
                Name(kit, "World door", "", 0, -430, "#ffffff", near ? "#ffd021" : null);
                break;
            case SpotKind.Exit:
                Post(kit, 0, 0, "Square", left: true);
                break;
            default:
                Person(kit, spot, 0, 0, PersonSize, left: game.Feet.X < spot.X, hop: Math.Abs(Math.Sin(t * 1.3)) * 3);
                Post(kit, 118, 6, SignOf(spot.Kind), left: true);
                break;
        }
    }

    /// <summary>The drawing of somebody who teaches or sells: none of them is a wizard (user, 2026-12-25). Null = there is nobody at such a thing.</summary>
    internal static string? PersonOf(WalkSpot spot) => spot.Kind switch
    {
        SpotKind.Trainer => "npc." + spot.School, SpotKind.Bazaar => "npc.bazaar", SpotKind.Potions => "npc.potions", SpotKind.Decks => "npc.decks", SpotKind.Bets => "npc.bets", SpotKind.Library => "npc.library",
        SpotKind.SecretTrainer => $"npc.secret-trainer.{spot.Number}", SpotKind.SecretSeller => $"npc.secret-seller.{spot.Number}", _ => null,
    };

    /// <summary>Draws them with their feet there; they look to the right as drawn, all in one scale.</summary>
    internal static void Person(CareerKit kit, WalkSpot spot, double x, double y, double size, bool left, double hop)
    {
        if (PersonOf(spot) is not { } name) return;
        kit.Creature(name, spot.School ?? "balance", x, y, size, left, hop);
    }

    internal static string SignOf(SpotKind kind) => kind switch { SpotKind.Exit => "Square", SpotKind.Board => "Islands", SpotKind.Bazaar => "Bazaar", SpotKind.Potions => "Potions", SpotKind.Decks => "Decks", SpotKind.Bets => "Bets", _ => "Library" };

    /// <summary>Who hides in each arc: one of our small drawings.</summary>
    internal static readonly IReadOnlyList<string> HiddenDrawing = new[] { "shape.candle", "minion.moth", "minion.egg", "minion.fairy", "minion.librarian" };

    /// <summary>A yellow mark over somebody who has something for the wizard.</summary>
    internal static void Mark(CareerKit kit, double x, double y)
    {
        if (kit.On is INameBoard over) over.Hang(x, y, k => Mark(k, 0, 0));
        else kit.On.Words("!", x, y - 24, 46, Inked.Title);
    }

    /// <summary>A signpost.</summary>
    internal static void Post(CareerKit kit, double x, double y, string text, bool left)
    {
        var on = kit.On;
        on.Shape(FormattableString.Invariant($"M{x - 6} {y} L{x - 5} {y - 120} L{x + 6} {y - 120} L{x + 7} {y} Z"), "#8a5a2a>#5a3416", ArtColours.WildInk, 3);
        double w = on.Wide(text, 21) + 46, l = x - w / 2, r = x + w / 2, t = y - 142, b = y - 98;
        on.Shape(left ? FormattableString.Invariant($"M{l} {(t + b) / 2} L{l + 20} {t} L{r} {t + 2} L{r - 3} {b} L{l + 20} {b - 1} Z") : FormattableString.Invariant($"M{r} {(t + b) / 2} L{r - 20} {t} L{l} {t + 2} L{l + 3} {b} L{r - 20} {b - 1} Z"),
            "#e0a85a>#a8682a", ArtColours.WildInk, 3.4);
        on.Words(text, x + (left ? 6 : -6), t + 12, 21, Inked.Cream);
    }
}
