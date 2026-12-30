using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Render.Scene;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The place one walks in, in three dimensions (test of 2026-12-25): the camera goes behind the wizard, <see cref="PaperWorld"/> draws the place and everybody as cut paper, names and marks lie over it.
/// Who looks how, glows and is named is <see cref="WalkLook.Thing"/>, the same as in the flat place.
/// </summary>
internal sealed class DeepLook : IWalkLook
{
    /// <summary>How far the camera is, and how it looks down, at first.</summary>
    public const double Away = 900, Down = 13;
    private const double Nearest = 560, Farthest = 1800, Angle = 50, NameAway = 4200, Aim = 250;
    private const double SignAside = 190, DoorBehind = 150;
    /// <summary>In a house the camera is nearer.</summary>
    private const double InRoom = 520;
    /// <summary>One step of the legs in this many units; the sound of the steps uses the same.</summary>
    public const double Step = ArcanaDuel.Play.Sound.WalkSounds.StepEvery;

    private readonly WalkLook _flat = new();
    private readonly CareerKit _thing = new();
    private readonly Dictionary<int, (double X, double Z, double Turn)> _friends = new();
    private readonly List<PaperFigure> _figures = new();
    private readonly List<GroundRing> _rings = new();
    private readonly List<(double Away, Action Draw)> _names = new();
    private string _at = "";
    private Walker? _who;
    private double _turn, _away = Away, _awayGoal = Away, _down = Down, _x, _z, _wide = 1920, _high = 1080;
    private Camera _camera = new(new Vector3(0, 300, 0), new Vector3(1000, 200, 0), 1, 1.7f, 40, 40000);

    /// <summary>The camera of the last picture.</summary>
    public Camera Camera => _camera;
    /// <summary>Who and what stood in the last picture beside the things of the place.</summary>
    internal IReadOnlyList<PaperFigure> Figures => _figures;
    /// <summary>Where the camera looks, in degrees as <see cref="Walker.Turn"/>.</summary>
    public double Turn => Walker.Angle(_turn + _orbit);
    /// <summary>How far the camera went round the wizard with the left button, in degrees.</summary>
    private double _orbit;
    private bool _orbiting, _back;
    private Career? _of;
    private string? _news;
    public bool Orbiting { set => _orbiting = value; }
    public void Orbit(double degrees) => _orbit = Walker.Angle(_orbit + degrees);
    /// <summary>How many cut-outs and figures the last picture had.</summary>
    public int Drawn { get; private set; }
    /// <summary>How many names and signs lay over the last picture.</summary>
    internal int Named => _names.Count;
    /// <summary>The house in the way that is seen the most, from 0 to 1.</summary>
    internal float Fading { get; private set; }
    /// <summary>What stands in the last picture and can not be seen through.</summary>
    internal IReadOnlyList<PaperThing> Solid { get; private set; } = Array.Empty<PaperThing>();

    public void Zoom(int notches) => _awayGoal = Math.Clamp(_awayGoal * Math.Pow(.88, notches), Nearest, Farthest);
    public void Tilt(double down) => _down = Math.Clamp(_down + down * .12, 5, 48);
    public ColourWave? Wave { get; set; }
    public void Rested(WalkSpot spot) => _flat.Rested(spot);

    public void Follow(CareerKit kit, string place, Walker me, double seconds)
    {
        // Another walker is another room: all world doors stand in rooms of the same kind.
        bool jump = _at != place || !ReferenceEquals(me, _who) || Math.Abs(me.X - _x) + Math.Abs(me.Z - _z) > 900;
        if (_at != place) _friends.Clear();
        (_at, _who) = (place, me);
        // The same share of the way in the same time, however long a picture takes.
        double Near(double fast) => jump ? 1 : 1 - Math.Exp(-fast * Math.Clamp(seconds, 0, .2));
        _x += (me.X - _x) * Near(14);
        _z += (me.Z - _z) * Near(14);
        _turn = Walker.Angle(_turn + Walker.Angle(me.Turn - _turn) * Near(8));
        if (jump) _orbit = 0;
        // One step is enough: then it goes all the way back behind the wizard.
        _back = !_orbiting && (_back || me.Walks) && Math.Abs(_orbit) > .05;
        if (_back) _orbit *= 1 - Near(5);
        double goal = CareerWalk.IsRoom(place) ? Math.Min(_awayGoal, InRoom) : _awayGoal;
        _away += (goal - _away) * Near(9);
        Aimed(kit);
    }

    private void Aimed(CareerKit kit)
    {
        (_wide, _high) = (kit.W, kit.H);
        double a = Turn * Math.PI / 180, d = _down * Math.PI / 180;
        var ahead = new Vector3((float)Math.Cos(a), 0, (float)Math.Sin(a));
        var aim = new Vector3((float)_x, (float)Aim, (float)_z);
        var eye = aim - ahead * (float)(_away * Math.Cos(d)) + Vector3.UnitY * (float)(_away * Math.Sin(d));
        _camera = new Camera(eye, aim + ahead * 60, (float)(Angle * Math.PI / 180), (float)(_wide / _high), 40, 40000);
    }

    /// <summary>The ground under a point of the screen; over the horizon it is the ground far ahead.</summary>
    public (double X, double Z) Ground(double x, double y)
    {
        var (look, right, up) = Axes();
        float tall = MathF.Tan(_camera.FovYRadians / 2);
        var ray = look + right * (float)((2 * x / _wide - 1) * tall * _camera.Aspect) + up * (float)((1 - 2 * y / _high) * tall);
        double far = ray.Y < -1e-4 ? -_camera.Eye.Y / ray.Y : 1e9, flat = Math.Sqrt(ray.X * ray.X + ray.Z * ray.Z);
        far = Math.Min(far, 5000 / Math.Max(.01, flat));
        return (_camera.Eye.X + ray.X * far, _camera.Eye.Z + ray.Z * far);
    }

    private (Vector3 Look, Vector3 Right, Vector3 Up) Axes()
    {
        var look = Vector3.Normalize(_camera.Target - _camera.Eye);
        var right = Vector3.Normalize(Vector3.Cross(look, Vector3.UnitY));
        return (look, right, Vector3.Cross(right, look));
    }

    /// <summary>Where a point of the world is on the page, how far away, and how large a unit is there. Null when it is behind the camera.</summary>
    public (double X, double Y, double Away, double Unit)? OnPage(Vector3 at)
    {
        var (look, right, up) = Axes();
        var to = at - _camera.Eye;
        double away = Vector3.Dot(to, look);
        if (away < 60) return null;
        double unit = _high / 2 / Math.Tan(_camera.FovYRadians / 2) / away;
        return (_wide / 2 + Vector3.Dot(to, right) * unit, _high / 2 - Vector3.Dot(to, up) * unit, away, unit);
    }

    /// <summary>Somebody who looks this way is seen from the side the camera has: true = towards the left.</summary>
    private bool LooksLeft(double turn, bool usual)
    {
        double side = Side(turn);
        return Math.Abs(side) < .18 ? usual : side < 0;
    }
    private double Side(double turn) => Math.Sin((turn - Turn) * Math.PI / 180);
    /// <summary>They walk away from the camera, so one sees their back.</summary>
    private bool IsBack(double turn) => Math.Cos((turn - Turn) * Math.PI / 180) > .35;

    /// <summary>An enemy that looks away shows its back, if one is drawn; else its front, as before.</summary>
    internal static string FoeSide(string name, bool back, Func<string, bool> has)
        => back && name.StartsWith("foe.", StringComparison.Ordinal) && !name.EndsWith(".back", StringComparison.Ordinal) && has(name + ".back") ? name + ".back" : name;

    /// <summary>For measuring: called with what a picture took on the processor, in milliseconds: figures, world, names.</summary>
    internal static Action<double, double, double, string>? Took;

    /// <summary>
    /// What one sees until a place is there, instead of an empty sheet (user, 2026-12-30): its painted picture, as large as the screen. Until that is read, and for a room, which has none,
    /// the place one comes from as it was; when there is none, what is outside of the room.
    /// </summary>
    private void Waiting(CareerKit kit, LookBoard board, string at, string outside)
    {
        var world = PaperWorld.On(board.Context.Canvas);
        bool held = _shown is { } was && world.Has(was.Place.Laid.Place);
        var painted = Places.All.FirstOrDefault(p => p.Id == WalkLook.PictureOf(at)) ?? (held ? null : Places.Of(WalkLook.PictureOf(outside)));
        if (painted is not null && PlaceBrush.PictureOf(painted, wait: !held) is { } picture)
        {
            double k = Math.Max(kit.W / picture.Width, kit.H / picture.Height), w = picture.Width * k, h = picture.Height * k;
            kit.On.Photo(picture, (kit.W - w) / 2, (kit.H - h) / 2, w, h);
        }
        else if (held)
        {
            var (place, camera, seen, me) = _shown!.Value;
            world.Draw(board.Context.Canvas, place, camera, seen, (float)kit.Time, me, Array.Empty<PaperFigure>(), Array.Empty<GroundRing>());
        }
        else kit.On.Shape(FormattableString.Invariant($"M0 0 H{kit.W:0} V{kit.H:0} H0 Z"), "#e9ddc0");
    }

    /// <summary>The place of the last picture and how it was seen.</summary>
    private (PaperPlace Place, Camera Camera, float Seen, Vector3 Me)? _shown;

    public void Paint(CareerKit kit, CareerGame game, WalkSpot? near, Action<WalkSpot> use)
    {
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        Aimed(kit);
        if (kit.On is not LookBoard board) throw new InvalidOperationException("Only the OpenGL version can draw this.");
        var me = game.Feet;
        bool room = game.Room is not null;
        string at = room ? me.Place : game.World.At;
        if (PaperPlace.Of(at) is not { } place || !PaperWorld.On(board.Context.Canvas).IsReady(place))
        {
            Waiting(kit, board, at, game.World.At);
            return;
        }
        var laid = place.Laid;
        double seen = room ? 1e6 : Wave is { } wave ? wave.Front : CareerWalk.Coloured(game.World);
        var world = PaperWorld.On(board.Context.Canvas);
        // What is behind the next door is made and sent before one goes through: the room of the nearest house, and from a room the street before it.
        string? behind = room ? game.World.At
            : laid.Things.Where(t => t.Inside is not null).MinBy(t => me.Away(t.X, t.Z)) is { } house && me.Away(house.X, house.Z) < 1500 ? house.Inside : null;
        if (!NewLook.Wait && behind is not null && PaperPlace.Of(behind) is { } next) world.Ahead(next);
        // And the square, whenever there is nothing else to do: from everywhere one comes home with one key.
        else if (!NewLook.Wait && !world.Has(CareerMap.Square) && PaperPlace.Of(CareerMap.Square) is { } square) world.Ahead(square);
        _figures.Clear();
        _rings.Clear();
        _names.Clear();
        double pixels = board.Context.Scale();        // of the screen for one unit of the page
        double unit = pixels * _high / 2 / Math.Tan(Angle * Math.PI / 360) / 900;
        var (_, right, _) = Axes();

        // Nobody who stands before the wizard hides it.
        void See(int first, double x, double z)
        {
            float part = (float)Through(_camera.Eye.X, _camera.Eye.Z, me.X, me.Z, x, z);
            if (part < 1) for (int i = first; i < _figures.Count; i++) _figures[i] = _figures[i] with { Strength = _figures[i].Strength * part };
        }

        void Stand(double x, double z, double turn, Action<CareerKit> draw, bool? left = null, bool back = false)
        {
            var foot = new Vector3((float)x, 0, (float)z);
            var on = new StandBoard(this, kit, foot, right, unit, left, back);
            _thing.Fit(1920, 1080);
            _thing.Time = kit.Time;
            _thing.Begin(on);
            int first = _figures.Count, names = _names.Count;
            draw(_thing);
            _thing.End();
            if (Through(_camera.Eye.X, _camera.Eye.Z, me.X, me.Z, x, z) <= 0) _names.RemoveRange(names, _names.Count - names);          // what one can not see has no name either
            See(first, x, z);
        }

        foreach (var fight in game.Running.Where(f => f.Place == at && !room))
        {
            _rings.Add(new GroundRing((float)fight.X, (float)fight.Z, (float)CareerWalk.Circle, fight.CanJoin ? new Vector3(1, .82f, .13f) : new Vector3(.72f, .66f, .78f), true));
            Stand(fight.X, fight.Z, 0, k => WalkLook.Name(k, CareerWords.FightOf(fight.Who), CareerWords.FightNote(fight), 0, -330 + Math.Sin(k.Time * 2) * 5, "#ffffff", fight.CanJoin ? "#ffd021" : null));
        }

        foreach (var spot in game.Spots.Where(s => !room && CareerWalk.IsThere(game.World, game.Mine, s)).OrderByDescending(s => (s.X - _camera.Eye.X) * (s.X - _camera.Eye.X) + (s.Z - _camera.Eye.Z) * (s.Z - _camera.Eye.Z)))
        {
            if (spot.Kind is SpotKind.Enemy or SpotKind.Boss or SpotKind.Trainer or SpotKind.Chest or SpotKind.Totem or SpotKind.Door or SpotKind.Hidden)
                Stand(spot.X, spot.Z, spot.Turn, k => _flat.Thing(k, game, spot, ReferenceEquals(spot, near), spot.X > seen), spot.Kind is SpotKind.Enemy or SpotKind.Boss or SpotKind.Trainer ? LooksLeft(spot.Turn, true) : null, spot.Kind is SpotKind.Enemy or SpotKind.Boss && IsBack(spot.Turn));
            else if (spot.Kind is SpotKind.Exit or SpotKind.Board)
            {
                // The door itself is a little behind the place where one uses it.
                double a = spot.Turn * Math.PI / 180;
                Stand(spot.X - Math.Cos(a) * DoorBehind, spot.Z - Math.Sin(a) * DoorBehind, spot.Turn, k => _flat.Thing(k, game, spot, ReferenceEquals(spot, near), spot.X > seen));
            }
            else
            {
                if (WalkLook.PersonOf(spot) is not null) Stand(spot.X, spot.Z, spot.Turn, k => _flat.Thing(k, game, spot, ReferenceEquals(spot, near), false), LooksLeft(Math.Atan2(me.Z - spot.Z, me.X - spot.X) * 180 / Math.PI, true));
                int first = _figures.Count;
                Sign(board, world, spot);
                See(first, _figures[first].Foot.X, _figures[first].Foot.Z);
            }
            if (OnPage(new Vector3((float)spot.X, 0, (float)spot.Z)) is not { Away: < 6000 } p) continue;
            var (w, h) = WalkLook.SizeOf(spot);
            kit.Spot($"Spot_{spot.Kind}_{spot.Number}", p.X - w / 2 * p.Unit, p.Y - (h + 6) * p.Unit, w * p.Unit, (h + 26) * p.Unit, () => use(spot));
        }

        // The one who lives in this house looks at whoever comes in.
        if (room && game.Resident is { } home)
        {
            Stand(home.X, home.Z, home.Turn, k => _flat.Thing(k, game, home, CareerPeople.Same(home, near), false), home.Kind is SpotKind.Exit or SpotKind.Board ? null : LooksLeft(Math.Atan2(me.Z - home.Z, me.X - home.X) * 180 / Math.PI, true));
            if (OnPage(new Vector3((float)home.X, 0, (float)home.Z)) is { } p)
            {
                var (w, h) = WalkLook.SizeOf(home);
                kit.Spot($"Spot_{home.Kind}_{home.Number}", p.X - w / 2 * p.Unit, p.Y - h * p.Unit, w * p.Unit, (h + 20) * p.Unit, () => use(home));
            }
        }

        foreach (var friend in game.Friends.Where(f => f.At == at && !room))
        {
            double turn = 180;
            if (_friends.TryGetValue(friend.Id, out var was))
            {
                turn = was.Turn;
                double dx = friend.X - was.X, dz = friend.Z - was.Z;
                if (dx * dx + dz * dz > 4) turn = Math.Atan2(dz, dx) * 180 / Math.PI;
            }
            _friends[friend.Id] = (friend.X, friend.Z, turn);
            Stand(friend.X, friend.Z, turn, k =>
            {
                Walking(k, friend.School, string.Join('|', friend.Wearing), IsBack(turn), friend.Walks, friend.X + friend.Z, friend.InFight);
                WalkLook.Name(k, friend.Name, friend.InFight ? "in a fight" : $"Level {friend.Level}", 0, -262, "#ffffff");
            }, LooksLeft(turn, false));
        }

        foreach (var wisp in game.Wisps.All.Where(w => w.Shown > 0 && !room))
            Stand(wisp.X, wisp.Z, 0, k =>
            {
                double up = 40 + Math.Sin(wisp.Time * 2.3) * 12;
                k.On.Glow(0, -up - 45, 130, 130, wisp.IsMana ? "#5ab4ff" : "#ff7080", .55 * wisp.Shown);
                k.On.Push(0, -up, 1, Math.Sin(wisp.Time * 1.7) * 7, wisp.Shown);
                k.On.Piece(wisp.IsMana ? "rogue.wisp.mana" : "rogue.wisp.health", Palette.SchoolColour(wisp.IsMana ? "ice" : "fire"), -60 * 1.2, -80 * 1.2, 1.2);
                k.On.Pop();
            });

        if (Wave is { } spell) Casting(spell, me, game, (x, z, turn, draw, left) => Stand(x, z, turn, draw, left));
        else Stand(me.X, me.Z, me.Turn, k => Walking(k, game.Mine.School, CareerKit.Wearing(game.Mine.Wizard, game.Pack), IsBack(me.Turn), me.Walks, me.Way, false), LooksLeft(me.Turn, false));

        long stood = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!ReferenceEquals(game.Mine, _of)) (_of, _news) = (game.Mine, CareerPeople.News(game.Mine, game.Pack));
        world.News = room ? null : _news;
        world.Feet = room ? Array.Empty<(float, float)>() : game.Friends.Where(f => f.At == at).Select(f => (f.X, f.Z)).Append((me.X, me.Z))
            .Concat(game.Spots.Where(s => s.Kind is SpotKind.Enemy or SpotKind.Boss && CareerWalk.IsThere(game.World, game.Mine, s)).Select(s => (s.X, s.Z)))
            .OrderBy(f => me.Away(f.Item1, f.Item2)).Take(8).Select(f => ((float)f.Item1, (float)f.Item2)).ToArray();
        world.Draw(board.Context.Canvas, place, _camera, (float)Math.Min(seen, 1e6), (float)kit.Time, new Vector3((float)me.X, 0, (float)me.Z), _figures, _rings, (float)(Wave?.Strength ?? 0));
        _shown = (place, _camera, (float)Math.Min(seen, 1e6), new Vector3((float)me.X, 0, (float)me.Z));
        Drawn = world.Drawn;
        Fading = world.Fading;
        Solid = world.Solid;
        long drawn = System.Diagnostics.Stopwatch.GetTimestamp();
        foreach (var (_, draw) in _names.OrderByDescending(n => n.Away)) draw();
        if (Took is not null) Took(Ms(began, stood), Ms(stood, drawn), Ms(drawn, System.Diagnostics.Stopwatch.GetTimestamp()), $"{world.Sent} pictures sent, {_figures.Count} figures, {world.Drawn} drawn");
        static double Ms(long from, long to) => (to - from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
    }

    /// <summary>The wizard holds up its wand, and stars fly ahead of it to where the colours go.</summary>
    private static void Casting(ColourWave spell, Walker me, CareerGame game, Action<double, double, double, Action<CareerKit>, bool?> stand)
    {
        string school = game.Mine.School, pose = ArtBook.Game.Has($"wizard.{school}.back.cast") ? "back.cast" : "back";
        double lit = spell.Strength, size = WalkLook.WizardSize;
        stand(me.X, me.Z, me.Turn, k =>
        {
            k.Wizard(school, CareerKit.Wearing(game.Mine.Wizard, game.Pack), 0, 0, size, false, 0, 0, false, pose: ArtBook.Game.Has($"wizard.{school}.{pose}") ? pose : "stand");
            k.On.Glow(41 * size, -82 * size, 120, 120, "#ffd86a", .9 * lit);
            k.On.Glow(41 * size, -82 * size, 42, 42, "#fff6d0", lit);
        }, null);
        double turn = me.Turn * Math.PI / 180;
        const int count = 30;
        for (int i = 0; i < count; i++)
        {
            double born = i * .035, age = spell.Time - born, share = age / .8;
            if (share is <= 0 or >= 1) continue;
            double spread = Math.Sin(i * 12.9898) * .5, far = 90 + share * (1500 + 420 * Math.Sin(i * 7.7)), a = turn + spread * Math.Min(1, share * 2);
            double high = 125 + Math.Sin(share * Math.PI) * (170 + 110 * Math.Sin(i * 3.3)), large = .5 + .35 * Math.Sin(i * 5.1), fade = Math.Min(1, (1 - share) * 3) * Math.Min(1, share * 8);
            stand(me.X + Math.Cos(a) * far, me.Z + Math.Sin(a) * far, 0, k =>
            {
                k.On.Glow(0, -high, 60, 60, "#ffd86a", .5 * fade);
                k.On.Push(0, -high, 1, i * 40 + spell.Time * 260, fade);
                k.On.Piece("star", "#ffd021", 0, 0, 3.4 * large);
                k.On.Pop();
            }, null);
        }
    }

    /// <summary>A wizard with its hat up: from behind with the drawings made for that, one leg and the other.</summary>
    private static void Walking(CareerKit kit, string school, string wear, bool back, bool walks, double way, bool dim)
    {
        double step = way * Math.PI / Step, hop = walks ? Math.Abs(Math.Sin(step)) * 12 : Math.Sin(kit.Time * 2.2) * 1.4, turn = walks ? Math.Sin(step) * 2 : 0;
        string pose = "stand";
        if (back && ArtBook.Game.Has($"wizard.{school}.back"))
        {
            bool swings = walks && Math.Abs(Math.Sin(step)) > .4;
            pose = !swings ? "back" : Math.Sin(step) > 0 ? "back.left" : "back.right";
            if (!ArtBook.Game.Has($"wizard.{school}.{pose}")) pose = "back";
        }
        kit.Wizard(school, wear, 0, 0, WalkLook.WizardSize, false, hop, turn, dim, pose: pose);
    }

    /// <summary>The signpost of a house or of the way home: drawn once, then it stands there like everything else.</summary>
    /// <summary>How much one sees of somebody at x z, 1 = all: less when they stand between the camera and the wizard, nothing right before the camera.</summary>
    internal static double Through(double eyeX, double eyeZ, double meX, double meZ, double x, double z)
    {
        double dx = meX - eyeX, dz = meZ - eyeZ, far = Math.Max(1, Math.Sqrt(dx * dx + dz * dz));
        double along = ((x - eyeX) * dx + (z - eyeZ) * dz) / far, aside = Math.Abs((x - eyeX) * dz - (z - eyeZ) * dx) / far;
        return (1 - .7 * Smooth(30, 150, far - along) * (1 - Smooth(100, 240, aside))) * Smooth(300, 460, along);
        static double Smooth(double from, double to, double at) { double t = Math.Clamp((at - from) / (to - from), 0, 1); return t * t * (3 - 2 * t); }
    }

    private void Sign(LookBoard board, PaperWorld world, WalkSpot spot)
    {
        string text = WalkLook.SignOf(spot.Kind);
        const int wide = 260, high = 180;
        uint picture = world.Stamp(board.Context.Canvas, text, wide * 2, high * 2, () =>
        {
            var kit = new CareerKit();
            kit.Begin(board);
            double k = 2 / board.Context.Scale();
            board.Push(wide * k / 2, (high - 8) * k, k);
            WalkLook.Post(kit, 0, 0, text, left: true);
            board.Pop();
        });
        // Beside the one who uses it, not in the way.
        double a = spot.Turn * Math.PI / 180;
        var foot = new Vector3((float)(spot.X + Math.Sin(a) * SignAside), 0, (float)(spot.Z - Math.Cos(a) * SignAside));
        _figures.Add(new PaperFigure(null, foot, -wide / 2f * 1.6f, (high - 8) * 1.6f, wide / 2f * 1.6f, -8 * 1.6f) { Stamp = picture });
    }

    // ---- what is drawn at 0 0 becomes figures that stand there

    /// <summary>Takes what <see cref="WalkLook.Thing"/> draws with the feet at 0 0: pieces and lights become figures of the world, names go over the picture.</summary>
    /// <param name="left">Where they look on the screen; null = as drawn.</param>
    private sealed class StandBoard(DeepLook look, CareerKit real, Vector3 foot, Vector3 right, double unit, bool? left, bool back) : IWideBoard, INameBoard
    {
        private readonly Stack<(double X, double Y, double K, double Turn, double Strength)> _before = new();
        private (double X, double Y, double K, double Turn, double Strength) _now = (0, 0, 1, 0, 1);

        public void Push(double x, double y, double scale = 1, double turn = 0, double strength = 1)
        {
            _before.Push(_now);
            var (px, py) = Put(x, y);
            _now = (px, py, _now.K * scale, _now.Turn + turn, _now.Strength * strength);
        }
        public void Pop() => _now = _before.Pop();

        private (double X, double Y) Put(double x, double y)
        {
            double a = _now.Turn * Math.PI / 180, c = Math.Cos(a), s = Math.Sin(a);
            return (_now.X + (x * c - y * s) * _now.K, _now.Y + (x * s + y * c) * _now.K);
        }

        private Vector3 At(double x, double y) => foot + right * (float)x - Vector3.UnitY * (float)y;

        public bool Piece(string name, string colour, double x, double y, double scale = 1, in Placed how = default)
        {
            double k = scale * _now.K;
            name = FoeSide(name, back, ArtBook.Game.Has);
            if (PaintedArt.Take(name, colour, k * unit, how.Dim, how.Wear ?? "") is not { } picture) return false;
            var (px, py, w, h) = picture.Place;
            bool flip = how.Flip;
            double l = flip ? x - (px + w) * scale : x + px * scale, t = y + py * scale;
            // Drawn for somebody who looks the other way: turned round their middle.
            if (left is { } want && want != flip) (flip, l) = (!flip, -l - w * scale);
            var (ox, oy) = (_now.X, _now.Y);
            float L = (float)(l * _now.K), T = (float)(-t * _now.K), R = L + (float)(w * k), B = T - (float)(h * k);
            look._figures.Add(new PaperFigure(picture, At(ox, oy), L, T, R, B, (float)_now.Strength, (float)how.Lighter, (float)(_now.Turn + how.Turn)) { Flip = flip });
            return true;
        }

        public void Glow(double x, double y, double rx, double ry, string colour, double strength)
        {
            if (colour == "#0a1a1b") return;                // the shadow at the feet: the world makes its own
            var c = Color.Parse(colour);
            var (gx, gy) = Put(x, y);
            float w = (float)(rx * _now.K), h = (float)(ry * _now.K);
            look._figures.Add(new PaperFigure(null, At(gx, gy), -w, h, w, -h, (float)(strength * _now.Strength), Glow: new Vector3(c.R, c.G, c.B) / 255f) { Behind = 14 });
        }

        public void Hang(double x, double y, Action<CareerKit> draw)
        {
            var (hx, hy) = Put(x, y);
            if (look.OnPage(At(hx, hy)) is not { Away: < NameAway } p) return;
            double size = Math.Clamp(p.Unit, .62, 1.25), strength = Math.Clamp((NameAway - p.Away) / 600, 0, 1);
            if (p.X < -200 || p.X > real.W + 200 || p.Y < -50 || p.Y > real.H + 100) return;
            look._names.Add((p.Away, () =>
            {
                real.On.Push(p.X, p.Y, size, 0, strength);
                draw(real);
                real.On.Pop();
            }));
        }

        public double Wide(string text, double size) => real.On.Wide(text, size);
        public double TextWide(string text, double size, bool bold = true) => real.On.TextWide(text, size, bold);
        public void Words(string text, double x, double y, double size, in Inked ink, double align = .5) { }
        public void Shape(string path, string? fill, string? line = null, double width = 0) { }
        public void Text(string text, double x, double y, double size, string colour, double align = 0, bool bold = true) { }
        public void Photo(Picture picture, double x, double y, double w, double h, double strength = 1) { }
        public void Moving(byte[] points, int wide, int high, double x, double y, double w, double h) { }
        public void Clip(double x, double y, double w, double h) => Push(0, 0);
    }
}
