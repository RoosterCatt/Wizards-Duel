using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Logic.Career;

/// <summary>What of the game's other pages career mode opens.</summary>
public enum CareerDoor { Bazaar, Potions, Deck, Backpack, Menu }

/// <summary>Walking in a place, with what stands along the way: the map of the islands, trainers, library, bets, totems, chests, gear to pick, and what a fight gave.</summary>
internal sealed class CareerWorld : CareerPage
{
    private enum Page { None, Friends, Board, Trainer, Library, Market, Bet, Hidden, Ask, Gear, Won, Chest }

    private readonly CareerGame _game;
    private readonly WalkLook _look = new();
    private readonly Queue<IReadOnlyList<string>> _picks = new();
    private readonly double _speed;
    private Page _page;
    private string _shelf = "fire", _place = CareerMap.Square, _note = "";
    private double _noteLeft, _scroll, _titleLeft = 3, _walk;
    private WalkSpot? _spot, _touched;
    private string? _stands;
    private (string Title, string Text, string Yes, Action Do)? _ask;
    private (string Title, IReadOnlyList<string> Lines)? _won;
    private int _bet;
    private bool _hard, _selling;

    public event Action<CareerDoor>? DoorWanted;
    /// <summary>What is heard.</summary>
    public event Action<Sfx>? Sound;
    /// <summary>The wizard came to another place of the map.</summary>
    public event Action? Moved;

    public CareerWorld(CareerGame game, double speed = 1)
    {
        (_game, _speed) = (game, speed);
        game.Caught += mana =>
        {
            Say(CareerWords.WispCaught(mana, game.Numbers), 2.5);
            Heard(mana ? Sfx.ManaWispCaught : Sfx.WispCaught);
        };
        if (game.Trouble is { } trouble) Say(trouble, 9);
        else if (game.Mine.Fights == 0 && game.Mine.At == CareerMap.Square) Say(CareerWords.WalkHelp, 12);
    }

    public CareerGame Game => _game;
    /// <summary>Something lies over the place, so nobody walks.</summary>
    public bool IsBusy => _page != Page.None;
    /// <summary>Another page of the game lies over this one.</summary>
    public bool Paused { get; set; }
    public bool Equip { get; set; } = true;
    internal string Note => _noteLeft > 0 ? _note : "";
    internal string Shown => _page.ToString();
    internal WalkLook Look => _look;

    public void Say(string text, double seconds = 5) => (_note, _noteLeft) = (text, seconds);

    // ---- time

    public override bool Tick(double seconds)
    {
        base.Tick(seconds);
        _noteLeft -= seconds;
        _titleLeft -= seconds;
        if (_game.Trouble is { } trouble) { Say(trouble, 9); _game.Trouble = null; }
        _game.Busy = IsBusy || Paused;
        string at = _game.World.At;
        if (at != _stands) { _stands = at; Moved?.Invoke(); }
        WalkSpot? met = null;
        if (!IsBusy && !Paused)
        {
            int right = (Holds(CareerKey.Right) ? 1 : 0) - (Holds(CareerKey.Left) ? 1 : 0), down = (Holds(CareerKey.Down) ? 1 : 0) - (Holds(CareerKey.Up) ? 1 : 0);
            met = _game.Step(seconds * _speed, right, down);
            if (_game.Walker.Walks && (_walk += seconds) > 6) { _walk = 0; _game.Keep(); }
        }
        _look.Follow(Kit, at, _game.Walker, seconds);
        // Whoever stands in the way is touched once; walking away and back touches them again.
        if (met is null) { if (_touched is not null && _game.Walker.Away(_touched.X, _touched.Z) > CareerWalk.Touch + 40) _touched = null; }
        else if (!ReferenceEquals(met, _touched)) { _touched = met; Use(met); }
        return true;
    }

    // ---- using things

    /// <summary>Uses a thing the wizard stands at.</summary>
    internal void Use(WalkSpot spot)
    {
        LetGo();
        var (world, mine, place) = (_game.World, _game.Mine, _game.Place);
        switch (spot.Kind)
        {
            case SpotKind.Enemy: Fight(spot); break;
            case SpotKind.Boss or SpotKind.Door:
                var (kind, number) = CareerWalk.FightOf(world, spot)!.Value;
                if (spot.Kind == SpotKind.Door && world.StateOf(place.Id).Rooms >= CareerLevels.DungeonRooms) Say("The dungeon is cleared. The boss waits.");
                else if (CareerRules.WhyNotFight(world, mine.Level, place.Id, kind, number) is { } why) Say(why);
                else Fight(spot);
                break;
            case SpotKind.Chest:
                if (CareerRules.WhyNotChest(mine, world, place.Id, spot.Number) is { } shut) { Say(shut); break; }
                if (CareerRules.ChestPieces(mine, world, place.Id, spot.Number, _game.Pack) is not { Count: > 0 } pieces) { _game.Change(CareerRules.TakeChest(mine, place.Id, spot.Number, null, _game.Pack)); Say("The chest is empty."); break; }
                (_spot, _page) = (spot, Page.Chest);
                _picks.Enqueue(pieces);
                Heard(Sfx.Treasure);
                break;
            case SpotKind.Totem:
                if (_game.Rest(spot.Number) is { } empty) { Say(empty); break; }
                Say(CareerWords.TotemUsed(mine, CareerRules.TotemLeft(_game.Mine, place.Id, spot.Number, _game.Numbers)));
                _look.Rested(spot);
                Heard(Sfx.TotemRest);
                break;
            case SpotKind.Exit: Travel(CareerMap.Square); break;
            case SpotKind.Hidden:
                if (!mine.Found.Contains(place.Stretch)) { _game.Find(place.Stretch); Heard(Sfx.Treasure); }
                Open(Page.Hidden);
                break;
            case SpotKind.Board: _place = world.At; Open(Page.Board); break;
            case SpotKind.Bazaar: _selling = false; Open(Page.Market); break;
            case SpotKind.Potions: DoorWanted?.Invoke(CareerDoor.Potions); break;
            case SpotKind.Decks: DoorWanted?.Invoke(CareerDoor.Deck); break;
            case SpotKind.Bets: _bet = Math.Min(50, CareerDuels.MostBet(mine)); Open(Page.Bet); break;
            case SpotKind.Library: _shelf = CareerSpells.Shelves[0]; Open(Page.Library); break;
            case SpotKind.Trainer: _shelf = spot.School!; Open(Page.Trainer); break;
        }
    }

    private void Heard(Sfx what) => Sound?.Invoke(what);

    private void Open(Page page) => (_page, _scroll) = (page, 0);

    private void Fight(WalkSpot spot)
    {
        if (_game.Fight(spot) is { } why) Say(why);
    }

    private void Travel(string place)
    {
        if (CareerRules.WhyNotEnter(_game.World, place) is { } shut) { Say(shut); return; }
        string? further = _game.OwnsWorld || _game.World.At == place ? null : CareerRules.JoinWarning(_game.Mine, _game.World, place);
        if ((further ?? CareerRules.Warning(_game.Mine, place)) is { } warning && _ask is null)
        {
            _ask = (CareerMap.For(place).Name, warning, "Go in", () => Go(place));
            _page = Page.Ask;
            return;
        }
        Go(place);
    }

    private void Go(string place)
    {
        (_page, _ask, _touched) = (Page.None, null, null);
        if (_game.Travel(place) is { } why) { Say(why); return; }
        _titleLeft = 3.4;
    }

    /// <summary>A fight ended: what it gave, then the gear to pick.</summary>
    public void Finished(CareerResult result, CareerFight fight)
    {
        LetGo();
        _touched = null;
        _won = (fight.Kind == CareerFightKind.Bet ? result.Won ? "You won the bet" : "You lost the bet" : result.Won ? result.Cleared ? $"{CareerMap.For(fight.Place).Name} cleared" : "You won" : "You lost", CareerWords.Result(result, fight, _game.Pack));
        foreach (var list in result.GearPicks) _picks.Enqueue(list);
        _page = Page.Won;
    }

    // ---- drawing

    protected override void Draw()
    {
        var near = IsBusy ? null : _game.Near;
        _look.Paint(Kit, _game, near, spot => { if (!Paused) _game.Walker.GoTo(spot); });
        Plate();
        Corner();
        if (_titleLeft > 0) Title();
        Foot(near);
        switch (_page)
        {
            case Page.Friends: Shade(); Friends(); break;
            case Page.Board: Shade(); Board(); break;
            case Page.Trainer: Shade(); Trainer(); break;
            case Page.Library: Shade(); Library(); break;
            case Page.Market: Shade(); Market(); break;
            case Page.Bet: Shade(); Bet(); break;
            case Page.Hidden: Shade(); HiddenOne(); break;
            case Page.Ask when _ask is { } ask: Shade(); Ask(ask); break;
            case Page.Won when _won is { } won: Shade(close: false); Won(won); break;
            case Page.Gear or Page.Chest when _picks.Count > 0: Shade(close: false); Pick(); break;
        }
    }

    /// <summary>The own wizard's plate: level, health, mana, XP, gold and the bottles.</summary>
    private void Plate()
    {
        var mine = _game.Mine;
        var run = mine.Wizard;
        double w = 540, h = run.ManaOff ? 132 : 158;
        Kit.Sheet(20, 18, w, h, "#fff6dc", lift: 7);
        Kit.Spot("Plate", 20, 18, w, h, () => DoorWanted?.Invoke(CareerDoor.Backpack), "Open the backpack");
        DuelLook.Medal(Kit.On, mine.School, 68, 70, 36);
        Kit.On.Words($"{mine.Level}", 68, 106, 28, Inked.Title);
        int most = RunGear.MaxHealth(run);
        double x = 122, y = 38;
        Bar("Health", run.Health, most, "#d8322c");
        if (!run.ManaOff) Bar("Mana", RunGear.ManaOf(run, _game.Pack), RunGear.MaxMana(run, _game.Pack), "#3a7ad8");
        long need = RunLevels.XpFor(run.Level);
        if (run.Level < RunLevels.MaxLevel)
        {
            PaperLook.Bar(Kit.On, x, y + 3, 290, 16, need > 0 ? (double)run.Xp / need : 0, "#d3a013");
            Kit.Line($"{(need > 0 ? 100 * run.Xp / need : 0)}% to level {run.Level + 1}", x + 300, y + 18, 16, CareerKit.Quiet, room: 116);
        }
        y += 25;
        Kit.Line($"{run.Gold} gold", x, y + 20, 22, "#8a5a00");
        int points = CareerSpells.PointsLeft(mine);
        if (points > 0) Kit.Line(CareerWords.Points(points), x + 200, y + 20, 20, CareerKit.Blue);

        void Bar(string name, int now, int of, string colour)
        {
            PaperLook.Bar(Kit.On, x, y, 290, 22, (double)now / Math.Max(1, of), colour);
            Kit.On.Text($"{now} / {of}", x + 145, y + 17, 17, "#ffffff", .5);
            Kit.Line(name, x + 300, y + 18, 18, CareerKit.Quiet);
            y += 28;
        }

        // The bottles hang beside the plate.
        double px = 20 + w + 14;
        string? why = RunPotion.WhyNot(run, _game.Pack);
        bool over = why is null && Kit.IsOver(px, 22, 118, 104);
        if (over) Kit.On.Glow(px + 58, 74, 90, 80, "#ffe27a", .7);
        Kit.On.Piece($"rogue.potion.{run.FullBottles}of{run.Bottles}", Palette.SchoolColour(mine.School), px, 26, .98, new Placed(why is not null));
        Kit.Spot("Potion", px, 22, 118, 104, () =>
        {
            if (RunPotion.WhyNot(_game.Mine.Wizard, _game.Pack) is null) Heard(Sfx.Heal);
            Say(_game.Drink());
        }, RunWords.PotionTip(run, _game.Pack));
    }

    private void Corner()
    {
        double x = Kit.W - 20, w = 190, h = 58;
        foreach (var (id, text, colour, act) in new (string, string, string, Action)[]
        {
            ("Menu", "Menu", PaperLook.Purple, Menu), ("Map", "Islands", PaperLook.Blue, () => { _place = _game.World.At; Open(Page.Board); }), ("Backpack", "Backpack", PaperLook.Green, () => DoorWanted?.Invoke(CareerDoor.Backpack)),
        })
        {
            x -= w;
            Kit.Button(id, text, x, 18, w, h, act, colour: colour);
            x -= 8;
        }
        if (_game is HostCareer or GuestCareer) Kit.Button("Friends", "Friends", x - w, 18, w, h, () => { _addresses = null; Open(Page.Friends); }, colour: "#e0762c");
        double y = 92;
        foreach (var friend in _game.Friends)
        {
            Kit.Sheet(Kit.W - 330, y, 310, 58, PageLook.Tile(Palette.SchoolColour(friend.School), false), lift: 4);
            DuelLook.Medal(Kit.On, friend.School, Kit.W - 300, y + 29, 20);
            Kit.Line(friend.Name, Kit.W - 270, y + 27, 21, room: 180);
            Kit.Line(friend.IsAway ? "Lost the line" : friend.InFight ? "In a fight" : friend.At == _game.World.At ? "Here" : CareerMap.For(friend.At).Name, Kit.W - 270, y + 48, 16, CareerKit.Quiet, room: 236);
            Kit.Line($"{friend.Level}", Kit.W - 36, y + 28, 22, align: 1);
            y += 66;
        }
    }

    private void Menu()
    {
        if (_game is not HostCareer || _game.Friends.Count == 0) { DoorWanted?.Invoke(CareerDoor.Menu); return; }
        _ask = ("Close your world?", CareerWords.FriendsLeave, "Close it", () => DoorWanted?.Invoke(CareerDoor.Menu));
        Open(Page.Ask);
    }

    public void ShowFriends() => Open(Page.Friends);

    private IReadOnlyList<string>? _addresses;
    /// <summary>For pictures and tests: the addresses to show instead of this computer's.</summary>
    internal static IReadOnlyList<string>? AddressesForTest { get; set; }

    /// <summary>Who is in this world; the host also sees the address for the others, and chooses which level new islands get.</summary>
    private void Friends()
    {
        var host = _game as HostCareer;
        var (x, y, w, h) = Paper(1060, host is null ? 560 : 860);
        Kit.Heading(host is null ? "Friends" : "Your world is open", x + 48, y + 34, 38, room: w - 300);
        double at = y + 110;
        if (host is not null)
        {
            at += Kit.Words(CareerWords.HostLead, x + 50, at, w - 100, 25) + 12;
            _addresses ??= AddressesForTest ?? LocalAddresses.All().Take(3).Select(a => (a.IsHamachi ? "Hamachi  " : "") + a.Address + (host.Port == Lobby.DefaultPort ? "" : $":{host.Port}")).ToArray();
            if (_addresses.Count == 0) at += Kit.Words(CareerWords.NoAddress, x + 50, at, w - 100, 25, CareerKit.Bad);
            for (int i = 0; i < _addresses.Count; i++)
            {
                Kit.Sheet(x + 50, at, w - 100, 62, i == 0 ? "#ffe06a" : "#fffaf0", lift: 3);
                Kit.On.Words(_addresses[i], x + w / 2, at + 14, 30, Inked.Title);
                at += 72;
            }
            at += 12;
            at += Kit.Words(CareerWords.LevelLead, x + 50, at, w - 100, 25) + 10;
            double half = (w - 112) / 2;
            Kit.Button("LevelAverage", "Average of everybody", x + 50, at, half, 56, () => host.Choice = PartyLevel.Average, colour: host.Choice == PartyLevel.Average ? "#d8432a" : "#8d8a99");
            Kit.Button("LevelHost", "My level", x + 62 + half, at, half, 56, () => host.Choice = PartyLevel.Host, colour: host.Choice == PartyLevel.Host ? "#d8432a" : "#8d8a99");
            at += 84;
        }
        else if (_game is GuestCareer guest) at += Kit.Words(CareerWords.GuestLead(guest.Host), x + 50, at, w - 100, 25) + 20;
        var friends = _game.Friends;
        if (friends.Count == 0) Kit.Line(host is null ? "Nobody else is here." : "Nobody is here yet. You can walk and fight meanwhile.", x + 50, at + 30, 25, CareerKit.Quiet);
        foreach (var f in friends)
        {
            Kit.Sheet(x + 50, at, w - 100, 64, PageLook.Tile(Palette.SchoolColour(f.School), false), lift: 3);
            DuelLook.Medal(Kit.On, f.School, x + 88, at + 32, 22);
            Kit.Line($"{f.Name}, level {f.Level}", x + 126, at + 41, 26, room: w / 2 - 100);
            Kit.Line(f.IsAway ? "Lost the line" : f.InFight ? "In a fight" : CareerMap.For(f.At).Name, x + w - 76, at + 41, 23, CareerKit.Quiet, 1, room: w / 2 - 80);
            at += 74;
        }
    }

    /// <summary>The name of the place, large, for the first moments in it.</summary>
    private void Title()
    {
        var place = _game.Place;
        double show = Math.Clamp(_titleLeft / .6, 0, 1);
        Kit.On.Push(Kit.W / 2, 228, 1, 0, show);
        double size = Math.Min(64, 64 * (Kit.W - 200) / Kit.On.Wide(place.Name, 64));
        Kit.On.Words(place.Name, 0, 0, size, Inked.Title);
        int level = _game.World.StateOf(place.Id).Level;
        if (place.Kind != PlaceKind.Square) Kit.On.Words(place.Kind == PlaceKind.Arc ? $"Arc {place.Stretch}, level {CareerLevels.BossLevel(place.Stretch)}" : $"Level {level}", 0, size + 22, 28, Inked.Cream);
        Kit.On.Pop();
    }

    /// <summary>The line at the bottom: what was said, else what the thing in reach offers.</summary>
    private void Foot(WalkSpot? near)
    {
        string? tip = Kit.Over is { Tip: { Length: > 0 } t } ? t : null;
        string? offer = near is null ? null : CareerWords.Offer(_game.World, _game.Mine, near, _game.LeadOf(near), _game.Numbers);
        string? text = Note.Length > 0 ? Note : tip ?? offer;
        if (text is null) return;
        bool use = Note.Length == 0 && tip is null && near is not null;
        const double size = 28;
        double w = Math.Min(Kit.W - 80, Kit.On.TextWide(text, size) + (use ? 216 : 70)), x = (Kit.W - w) / 2, room = w - (use ? 210 : 60);
        var lines = Kit.Wrap(text, room, size);
        double h = 34 + lines.Count * size * 1.3, y = Kit.H - h - 24;
        Kit.Sheet(x, y, w, h, "#fff6dc", lift: 8);
        Kit.Words(text, x + 30, y + 15, room, size, align: use ? 0 : .5);
        if (use) Kit.Button("Use", "Enter", x + w - 164, y + (h - 52) / 2, 140, 52, () => Use(near!), colour: PaperLook.Green);
    }

    // ---- the sheets

    private void Shade(bool close = true)
    {
        Kit.Cover();
        Kit.On.Shape(FormattableString.Invariant($"M0 0 H{Kit.W:0} V{Kit.H:0} H0 Z"), "#140a1ca0");
        Kit.Spot("Shade", 0, 0, Kit.W, Kit.H, close ? Close : () => { });
    }

    private void Close()
    {
        (_page, _ask) = (Page.None, null);
        _game.Walker.Stop();
    }

    private (double X, double Y, double W, double H) Paper(double w, double h, string colour = PaperLook.Paper, bool cross = true)
    {
        (w, h) = (Math.Min(w, Kit.W - 40), Math.Min(h, Kit.H - 40));
        double x = (Kit.W - w) / 2, y = (Kit.H - h) / 2;
        Kit.Sheet(x, y, w, h, colour, tape: 2, lift: 14);
        Kit.Spot("Paper", x, y, w, h, () => { });
        if (cross) Kit.Button("Close", "Close", x + w - 190, y + 26, 160, 54, Close, colour: PaperLook.Purple);
        return (x, y, w, h);
    }

    /// <summary>The map of the islands: a drawn sheet with a stamp for every place and the roads between.</summary>
    private void Board()
    {
        var world = _game.World;
        var (x, y, w, h) = Paper(1620, 1010, "#f4e2b8");
        Kit.Heading("The islands", x + 46, y + 32, 38);
        double side = 380, mx = x + 40, my = y + 100, mw = w - side - 90, mh = h - 140;
        Kit.Sheet(mx, my, mw, mh, "#bfe3ee", lift: 0);
        (double X, double Y) At(CareerPlace p) => (mx + 70 + p.X * (mw - 140), my + 50 + p.Y * (mh - 110));
        foreach (var p in CareerMap.All)
            foreach (var need in p.Needs)
            {
                var (ax, ay) = At(CareerMap.For(need));
                var (bx, by) = At(p);
                bool done = world.IsCleared(need);
                Road(ax, ay, bx, by, done ? "#d8432a" : "#7a6a80", done ? 6 : 4);
            }
        foreach (var p in CareerMap.All)
        {
            var (px, py) = At(p);
            bool open = CareerRules.WhyNotEnter(world, p.Id) is null, cleared = world.IsCleared(p.Id), here = p.Id == world.At, chosen = p.Id == _place;
            double r = p.Kind == PlaceKind.Arc || p.Kind == PlaceKind.Square ? 38 : 31;
            if (chosen) Kit.On.Glow(px, py, r * 2.3, r * 2.1, "#ffffff", 1);
            PaperLook.Disc(Kit.On, px + 3, py + 5, r, "#1a081c50");
            PaperLook.Disc(Kit.On, px, py, r, open ? chosen ? "#fff6a0" : "#fffaf0" : "#b9b0b4", chosen ? "#e0452c" : ArtColours.WildInk, chosen ? 6 : 3.4);
            if (p.School is { } school) Kit.On.Piece("ui/medal/" + school, Palette.SchoolColour(school), px, py, r / 24, new Placed(!open));
            else Kit.On.Piece(p.Kind == PlaceKind.Square ? "place.bell" : p.Kind == PlaceKind.Arc ? "place.crown" : "place.star", p.Kind == PlaceKind.Arc ? "#d8432a" : "#d3a013", px, py, r / 24, new Placed(!open));
            if (cleared) Kit.On.Words("Done", px, py + r - 12, 15, Inked.Title);
            double nw = Kit.On.TextWide(p.Name, 18) + 16;
            PaperLook.Box(Kit.On, px - nw / 2, py + r + 5, nw, 25, 7, here ? "#ffe06a" : "#fffaf0e0", ArtColours.WildInk, 1.6);
            Kit.Line(p.Name, px, py + r + 23, 18, open ? CareerKit.Ink : CareerKit.Quiet, .5);
            Kit.Spot($"Place_{p.Id}", px - Math.Max(r, nw / 2), py - r, Math.Max(r * 2, nw), r * 2 + 32, () => _place = p.Id);
        }
        // The chosen place at the side.
        var place = CareerMap.For(_place);
        double sx = x + w - side - 30, sy = my, sw = side;
        Kit.Sheet(sx, sy, sw, mh, "#fffaf0", lift: 4);
        if (WalkScene.Stamp(WalkLook.PictureOf(place.Id), pencil: !CareerMap.IsOpen(world, place.Id)) is { } photo) Kit.On.Photo(photo, sx + 14, sy + 14, sw - 28, (sw - 28) * 9 / 16);
        double at = sy + 14 + (sw - 28) * 9 / 16 + 26;
        Kit.Heading(place.Name, sx + 24, at, 30, room: sw - 48);
        at += 62;
        Kit.Line(CareerWords.KindOf(place), sx + 24, at, 22, CareerKit.Quiet);
        at += 16;
        at += Kit.Words(CareerWords.About(world, place.Id), sx + 24, at, sw - 48, 23);
        if (place.Boss is not null || place.Kind == PlaceKind.Arc)
        {
            string id = place.Boss ?? RunEnemies.BossSeats(Arcs.For(place.Stretch), 1)[0];
            var boss = _game.Pack.CharacterById(id);
            string drawing = CareerKit.DrawingOf(new FightSeatInfo(boss.Build.SchoolId, 1, boss.Build.Name, id, null, false, boss.Roguelike?.Looks));
            Kit.Creature(drawing, boss.Build.SchoolId, sx + sw / 2, sy + mh - 128, Math.Min(1.7, (sy + mh - 128 - at) / 90), dim: !CareerMap.IsOpen(world, place.Id));
        }
        string? why = place.Id == world.At ? "You are here." : CareerRules.WhyNotEnter(world, place.Id);
        Kit.Button("Go", place.Id == world.At ? "Here" : "Go there", sx + 40, sy + mh - 96, sw - 80, 70, () => Travel(place.Id), why);
    }

    private void Road(double ax, double ay, double bx, double by, string colour, double wide)
    {
        double length = Math.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        int n = Math.Max(1, (int)((length - 90) / 26));
        var path = new System.Text.StringBuilder();
        for (int i = 0; i < n; i++)
        {
            double a = (45 + i * 26) / length, b = Math.Min(1, a + 15 / length);
            path.Append(System.Globalization.CultureInfo.InvariantCulture, $"M{ax + (bx - ax) * a:0.0} {ay + (by - ay) * a:0.0} L{ax + (bx - ax) * b:0.0} {ay + (by - ay) * b:0.0} ");
        }
        Kit.On.Shape(path.ToString(), null, colour, wide);
    }

    private void Trainer()
    {
        var (x, y, w, h) = Paper(1660, 960);
        Kit.On.Glow(x + 170, y + h - 270, 210, 260, Palette.SchoolColour(_shelf), .45);
        Kit.Wizard(_shelf, $"gear.hat.{_shelf}|gear.robe.{_shelf}", x + 176, y + h - 130, 2.4, hop: Math.Abs(Math.Sin(Kit.Time * 1.5)) * 4);
        Kit.Heading(CareerWords.Trainer(_shelf), x + 48, y + 34, 38, room: w - 300);
        Kit.Words(CareerWords.TrainerLead(_game.Mine, _shelf), x + 50, y + 96, w - 330, 24, CareerKit.Quiet);
        Levels(x + 40, y + h - 108, 280);
        Shelf(_shelf, x + 356, y + 140, w - 396, h - 164);
    }

    private void Levels(double x, double y, double w)
    {
        Kit.Sheet(x, y, w, 78, "#ffe9a8", lift: 3);
        Kit.Line($"You are level {_game.Mine.Level}", x + w / 2, y + 32, 23, align: .5, room: w - 24);
        Kit.Line(CareerWords.Points(CareerSpells.PointsLeft(_game.Mine)), x + w / 2, y + 62, 22, CareerKit.Blue, .5);
    }

    private void Library()
    {
        var (x, y, w, h) = Paper(1660, 960);
        Kit.Heading("The spell library", x + 48, y + 34, 38);
        Kit.Words(CareerWords.LibraryLead, x + 50, y + 96, w - 330, 24, CareerKit.Quiet);
        double at = y + 160;
        foreach (string shelf in CareerSpells.Shelves)
        {
            string captured = shelf;
            bool chosen = shelf == _shelf;
            Kit.Sheet(x + 40, at, 280, 92, chosen ? "#ffdf7a" : "#fffaf0", edge: chosen ? PageLook.PosterChosen : null, lift: 4);
            Kit.On.Piece("ui/medal/" + shelf, Palette.SchoolColour(shelf), x + 92, at + 46, 1.5);
            Kit.Line(CareerWords.ShelfName(shelf), x + 140, at + 44, 27);
            var all = CareerSpells.Shelf(_game.Pack, shelf);
            Kit.Line($"{all.Count(s => CareerSpells.IsTrained(_game.Mine, s.Id))} of {all.Count}", x + 140, at + 72, 20, CareerKit.Quiet);
            Kit.Spot($"Shelf_{shelf}", x + 40, at, 280, 92, () => { _shelf = captured; _scroll = 0; });
            at += 106;
        }
        Levels(x + 40, y + h - 108, 280);
        Shelf(_shelf, x + 356, y + 140, w - 396, h - 164);
    }

    /// <summary>The cards of a shelf with what can be learned now; the wheel turns the page.</summary>
    private void Shelf(string shelf, double x, double y, double w, double h)
    {
        var (mine, pack) = (_game.Mine, _game.Pack);
        var all = CareerSpells.Shelf(pack, shelf);
        const double k = 1.08, cw = CareerKit.CardW * k, ch = CareerKit.CardH * k, rowHigh = ch + 72;
        int across = Math.Max(1, (int)((w + 26) / (cw + 26))), down = Math.Max(1, (int)((h - 56) / rowHigh)), page = across * down, pages = Math.Max(1, (all.Count + page - 1) / page);
        if (_scroll == 0)       // opens where the next spell is
        {
            int next = Enumerable.Range(0, all.Count).FirstOrDefault(i => !CareerSpells.IsTrained(mine, all[i].Id), Math.Max(0, all.Count - 1));
            _scroll = 1 + next / page;
        }
        int now = (int)Math.Clamp(_scroll, 1, pages);
        _scroll = now;
        double gap = across > 1 ? (w - across * cw) / (across - 1) : 0;
        for (int i = (now - 1) * page; i < Math.Min(all.Count, now * page); i++)
        {
            var spell = all[i];
            int col = i % across, row = (i % page) / across;
            double cx = x + col * (cw + Math.Min(gap, 60)), cy = y + row * rowHigh;
            bool learned = CareerSpells.IsTrained(mine, spell.Id);
            var next = CareerSpells.Next(mine, pack, shelf);
            bool can = next is { WhyNot: null } && next.Spell.Id == spell.Id;
            Kit.Card(spell, cx, cy, k, dim: !learned && !can, chosen: can);
            string words = CareerWords.OnCard(mine, pack, shelf, spell);
            if (can) Kit.Button($"Learn_{spell.Id}", words, cx - 4, cy + ch + 9, cw + 8, 48, () => { _game.Change(CareerSpells.Learn(_game.Mine, pack, shelf)); Heard(Sfx.Enchanted); Say($"You learned {spell.Name}. Put it in your deck."); }, colour: PaperLook.Green);
            else
            {
                Kit.Sheet(cx + 8, cy + ch + 11, cw - 16, 40, learned ? "#cfe8c4" : "#eee2cc", lift: 0);
                Kit.Line(next is { WhyNot: { } why } && next.Spell.Id == spell.Id && spell.Level <= mine.Level ? "1 point needed" : words, cx + cw / 2, cy + ch + 38, 20, learned ? CareerKit.Good : CareerKit.Quiet, .5, room: cw - 32);
            }
        }
        double fy = y + h - 52;
        if (pages > 1)
        {
            Kit.Button("PageBack", "Before", x + w - 460, fy, 150, 50, () => _scroll = now - 1, now > 1 ? null : "This is the first page.", PaperLook.Purple);
            Kit.Line($"{now} of {pages}", x + w - 232, fy + 34, 24, align: .5);
            Kit.Button("PageOn", "More", x + w - 150, fy, 150, 50, () => _scroll = now + 1, now < pages ? null : "This is the last page.", PaperLook.Purple);
        }
        if (CareerSpells.IsOwn(mine, shelf) && CareerSpells.Next(mine, pack, shelf) is { WhyNot: null })
            Kit.Button("LearnAll", "Learn all you can", x, fy, 330, 50, () => { _game.Change(CareerSpells.LearnAllOwn(_game.Mine, pack)); Heard(Sfx.Enchanted); Say("You learned all your trainer can teach you now. Put the new spells in your deck."); }, colour: PaperLook.Green);
        Kit.Button("ToDeck", "My deck", x + 342, fy, 170, 50, () => DoorWanted?.Invoke(CareerDoor.Deck), colour: PaperLook.Blue);
    }

    /// <summary>The bazaar: spell cards to buy and to sell, and the door to gear and potions.</summary>
    private void Market()
    {
        var (mine, pack) = (_game.Mine, _game.Pack);
        var (x, y, w, h) = Paper(1660, 960);
        Kit.Heading("The bazaar", x + 48, y + 34, 38);
        Kit.Words(_selling ? CareerWords.MarketSellLead : CareerWords.MarketLead, x + 50, y + 96, w - 330, 24, CareerKit.Quiet);
        double at = y + 168;
        void Side(string id, string text, bool chosen, Action act)
        {
            Kit.Button(id, text, x + 40, at, 280, 70, act, colour: chosen ? "#d8432a" : PaperLook.Blue);
            at += 84;
        }
        Side("MarketGear", "Gear", false, () => { Close(); DoorWanted?.Invoke(CareerDoor.Bazaar); });
        Side("MarketBuy", "Buy cards", !_selling, () => (_selling, _scroll) = (false, 0));
        Side("MarketSell", "Sell cards", _selling, () => (_selling, _scroll) = (true, 0));
        Kit.Sheet(x + 40, y + h - 108, 280, 78, "#ffe9a8", lift: 3);
        Kit.Line($"{mine.Wizard.Gold} gold", x + 180, y + h - 58, 30, "#8a5a00", .5);

        var goods = new List<(string Id, Spell Spell, string Note, string Button, string? WhyNot, Action Do)>();
        void Said(string? why, string done)
        {
            Say(why ?? done);
            if (why is null) Heard(Sfx.Treasure);
        }
        if (_selling)
            foreach (var (spell, copies) in CareerMarket.Own(mine, pack))
                goods.Add(($"SellCard_{spell.Id}", spell, copies == 1 ? "You have 1" : $"You have {copies}", $"Sell for {CareerMarket.SellPrice(mine, pack, spell)}", CareerMarket.WhyNotSell(mine, spell.Id, pack),
                    () => { int price = CareerMarket.SellPrice(_game.Mine, pack, spell); Said(_game.Sell(spell.Id), $"You sold {spell.Name} for {price} gold. It lies in the bazaar now."); }));
        else
        {
            foreach (var card in _game.Market.Reverse())
            {
                var spell = pack.AnySpell(card.Spell)!;
                int price = CareerMarket.BuyPrice(mine, pack, spell);
                goods.Add(($"BuySold_{card.Id}", spell, $"From {card.Seller}", $"Buy for {price}", CareerMarket.WhyNotPay(mine, price), () => Said(_game.Buy(card), $"{spell.Name} is yours. Put it in your deck.")));
            }
            foreach (var offer in CareerMarket.Offers(mine, pack))
                goods.Add(($"BuyCard_{offer.Slot}", offer.Spell, offer.Spell.Level > mine.Level ? $"Level {offer.Spell.Level}" : "", $"Buy for {offer.Price}", CareerMarket.WhyNotPay(mine, offer.Price), () => Said(_game.Buy(offer), $"{offer.Spell.Name} is yours. Put it in your deck.")));
        }
        double gx = x + 356, gy = y + 150, gw = w - 396, gh = h - 174;
        if (goods.Count == 0) Kit.Words(_selling ? "You have no cards to sell. Enemies drop one now and then, and you can buy some here." : "Everything is sold. New cards come after your next trip.", gx, gy + 40, gw, 27, CareerKit.Quiet);
        const double k = .92, cw = CareerKit.CardW * k, ch = CareerKit.CardH * k, rowHigh = ch + 100;
        int across = Math.Max(1, (int)((gw + 26) / (cw + 26))), down = Math.Max(1, (int)((gh - 56) / rowHigh)), page = across * down, pages = Math.Max(1, (goods.Count + page - 1) / page), now = (int)Math.Clamp(_scroll, 1, pages);
        _scroll = now;
        double gap = across > 1 ? Math.Min(60, (gw - across * cw) / (across - 1)) : 0;
        for (int i = (now - 1) * page; i < Math.Min(goods.Count, now * page); i++)
        {
            var g = goods[i];
            double cx = gx + i % across * (cw + gap), cy = gy + i % page / across * rowHigh;
            Kit.Card(g.Spell, cx, cy, k, dim: g.WhyNot is not null);
            if (g.Note.Length > 0) Kit.Line(g.Note, cx + cw / 2, cy + ch + 30, 19, CareerKit.Quiet, .5, room: cw);
            Kit.Button(g.Id, g.Button, cx - 4, cy + ch + 38, cw + 8, 46, g.Do, g.WhyNot, _selling ? "#e0762c" : PaperLook.Green);
        }
        double fy = y + h - 76;
        if (pages > 1)
        {
            Kit.Button("PageBack", "Before", x + w - 500, fy, 150, 50, () => _scroll = now - 1, now > 1 ? null : "This is the first page.", PaperLook.Purple);
            Kit.Line($"{now} of {pages}", x + w - 272, fy + 34, 24, align: .5);
            Kit.Button("PageOn", "More", x + w - 190, fy, 150, 50, () => _scroll = now + 1, now < pages ? null : "This is the last page.", PaperLook.Purple);
        }
        Kit.Button("ToDeck", "My deck", gx, fy, 170, 50, () => DoorWanted?.Invoke(CareerDoor.Deck), colour: PaperLook.Blue);
    }

    public override void Wheel(int notches)
    {
        if (_page is Page.Trainer or Page.Library or Page.Market) _scroll = Math.Max(1, _scroll - Math.Sign(notches));
    }

    private void Bet()
    {
        var mine = _game.Mine;
        int most = CareerDuels.MostBet(mine);
        _bet = Math.Clamp(_bet, Math.Min(1, most), most);
        var (x, y, w, h) = Paper(980, 640);
        Kit.Heading("A duel for gold", x + 48, y + 34, 38);
        Kit.On.Piece("rogue.pvp", Palette.SchoolColour(mine.School), x + 40, y + 130, 2);
        double left = x + 320, room = w - 370, at = y + 116;
        at += Kit.Words(CareerWords.BetLead(mine), left, at, room, 25) + 24;
        Kit.On.Words($"{_bet} gold", left + room / 2, at, 46, Inked.Title);
        at += 80;
        double step = room / 5;
        int i = 0;
        foreach (var (id, text, to) in new[] { ("BetLeast", "-50", _bet - 50), ("BetLess", "-10", _bet - 10), ("BetMore", "+10", _bet + 10), ("BetMuch", "+50", _bet + 50), ("BetMost", "Most", most) })
            Kit.Button(id, text, left + step * i++ + 3, at, step - 6, 54, () => _bet = Math.Clamp(to, 1, Math.Max(1, most)), colour: PaperLook.Blue);
        at += 78;
        Kit.Button("BetMedium", "Medium", left, at, room / 2 - 6, 54, () => _hard = false, colour: _hard ? PaperLook.Purple : "#d8432a");
        Kit.Button("BetHard", "Hard", left + room / 2 + 6, at, room / 2 - 6, 54, () => _hard = true, colour: _hard ? "#d8432a" : PaperLook.Purple);
        Kit.Button("BetGo", "Duel", x + w / 2 - 170, y + h - 104, 340, 74, () =>
        {
            Close();
            if (_game.Bet(_bet, _hard) is { } why) Say(why);
        }, most < 1 ? "You have no gold to bet." : null, PaperLook.Green);
    }

    private void HiddenOne()
    {
        var place = _game.Place;
        var mine = _game.Mine;
        int arc = place.Stretch;
        var (x, y, w, h) = Paper(1160, 780, "#e9ddf4");
        Kit.Heading(CareerWords.Hidden[arc - 1], x + 48, y + 34, 38, room: w - 300);
        Kit.Creature(WalkLook.HiddenDrawing[arc - 1], "balance", x + 170, y + 330, 2.2, hop: Math.Abs(Math.Sin(Kit.Time * 2)) * 5);
        double at = y + 110;
        at += Kit.Words(CareerWords.HiddenLead(arc), x + 330, at, w - 380, 25);
        Kit.Line($"You have {mine.Wizard.Gold} gold. It costs {CareerRules.RaisePrice(mine.Level)}.", x + 330, at + 36, 24, "#8a5a00");
        at = y + 366;
        foreach (var p in CareerMap.All.Where(p => p.Stretch == arc && p.Kind is PlaceKind.School or PlaceKind.Universal && p.Stretch == arc))
        {
            Kit.Sheet(x + 40, at, w - 80, 84, "#fffaf0", lift: 3);
            Kit.Line(p.Name, x + 66, at + 36, 26);
            var state = mine.StateOf(p.Id);
            Kit.Line(state.Level == 0 ? "Not visited" : $"Level {state.Level}{(state.Cleared ? ", cleared" : "")}", x + 66, at + 66, 20, CareerKit.Quiet);
            string? why = _game.OwnsWorld ? CareerRules.WhyNotRaise(mine, p.Id) : CareerWords.HostOnly;
            if (why is not null) Kit.Line(why, x + w - 330, at + 52, 20, CareerKit.Quiet, 1, room: 380);
            Kit.Button($"Raise_{p.Id}", "Raise it", x + w - 300, at + 12, 230, 60, () => { _game.Change(CareerRules.Raise(_game.Mine, p.Id)); Heard(Sfx.Enchanted); Say($"{p.Name} is level {_game.Mine.StateOf(p.Id).Level} now."); }, why, PaperLook.Green);
            at += 98;
        }
    }

    private void Ask((string Title, string Text, string Yes, Action Do) ask)
    {
        double words = Kit.WordsHigh(ask.Text, 700, 27);
        var (x, y, w, h) = Paper(800, 250 + words, cross: false);
        Kit.Heading(ask.Title, x + w / 2, y + 44, 36, .5, room: w - 80);
        Kit.Words(ask.Text, x + 50, y + 108, w - 100, 27, align: .5);
        Kit.Button("AskYes", ask.Yes, x + w / 2 - 270, y + h - 100, 260, 68, ask.Do);
        Kit.Button("AskNo", "Stay here", x + w / 2 + 10, y + h - 100, 260, 68, Close, colour: PaperLook.Purple);
    }

    private void Won((string Title, IReadOnlyList<string> Lines) won)
    {
        double high = won.Lines.Sum(l => Kit.WordsHigh(l, 700, 29) + 8);
        var (x, y, w, h) = Paper(820, 270 + high, cross: false);
        Kit.Heading(won.Title, x + w / 2, y + 44, 46, .5, room: w - 80);
        double at = y + 128;
        foreach (string line in won.Lines) at += Kit.Words(line, x + 60, at, w - 120, 29, align: .5) + 8;
        Kit.Button("WonOn", "Go on", x + w / 2 - 140, y + h - 102, 280, 72, Next, colour: PaperLook.Green);
    }

    /// <summary>After what was won come the picks, one after the other.</summary>
    private void Next()
    {
        _won = null;
        _page = _picks.Count > 0 ? Page.Gear : Page.None;
    }

    private void Pick()
    {
        var ids = _picks.Peek();
        bool chest = _page == Page.Chest;
        double tw = 400, w = Math.Max(720, 90 + ids.Count * (tw + 24));
        var (x, y, pw, h) = Paper(w, 760, cross: false);
        Kit.Heading(chest ? "In the chest" : ids.Count > 1 ? "Take one" : "They dropped something", x + pw / 2, y + 40, 40, .5);
        if (ids.Count > 1) Kit.Line("Choose one piece. Better pieces are put on at once, others go in your bag.", x + pw / 2, y + 122, 23, CareerKit.Quiet, .5, room: pw - 80);
        double left = x + (pw - ids.Count * tw - (ids.Count - 1) * 24) / 2;
        foreach (string id in ids)
        {
            var piece = _game.Pack.GearById(id);
            Kit.Gear(piece, _game.Pack, left, y + 146, tw, 430, RunGear.WornFor(_game.Mine.Wizard, _game.Pack, piece));
            Kit.Button($"Take_{id}", "Take", left + 60, y + 590, tw - 120, 60, () => Take(id), colour: PaperLook.Green);
            left += tw + 24;
        }
        Kit.Button("TakeNone", "Leave it", x + pw / 2 - 120, y + h - 84, 240, 56, () => Take(null), colour: PaperLook.Purple);
    }

    private void Take(string? id)
    {
        _picks.Dequeue();
        var mine = _game.Mine;
        if (_page == Page.Chest && _spot is { } chest)
        {
            if (id is not null) _game.Change(CareerRules.TakeChest(mine, _game.World.At, chest.Number, id, _game.Pack, Equip));
            Close();
            return;
        }
        if (id is not null) _game.Change(CareerRules.TakeGear(mine, id, _game.Pack, Equip));
        Next();
    }

    // ---- keys and clicks

    protected override void PressedNothing(double x, double y)
    {
        if (!IsBusy && !Paused) _game.Walker.GoTo(_look.Ground(x, y).X, _look.Ground(x, y).Z);
    }

    protected override void KeyPressed(CareerKey key)
    {
        if (Paused) return;
        switch (key)
        {
            case CareerKey.Use when _page == Page.None: if (_game.Near is { } near) Use(near); break;
            case CareerKey.Use when _page == Page.Won: Next(); break;
            case CareerKey.Use when _page == Page.Ask: _ask?.Do(); break;
            case CareerKey.Back when _page == Page.None: DoorWanted?.Invoke(CareerDoor.Menu); break;
            case CareerKey.Back when _page is not (Page.Won or Page.Gear or Page.Chest): Close(); break;
            case CareerKey.Left when _page is Page.Trainer or Page.Library or Page.Market: _scroll = Math.Max(1, _scroll - 1); break;
            case CareerKey.Right when _page is Page.Trainer or Page.Library or Page.Market: _scroll++; break;
        }
    }
}
