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
public enum CareerDoor { Bazaar, Potions, Deck, Backpack, Menu, Stats, Settings, MainMenu, QuitGame, Map, Save }

/// <summary>Walking in a place, with what stands along the way: the map of the islands, trainers, library, bets, totems, chests, gear to pick, and what a fight gave.</summary>
internal sealed class CareerWorld : CareerPage
{
    private enum Page { None, Friends, Board, Trainer, Library, Market, Bet, Hidden, Ask, Gear, Won, Chest, Here, Doors, Secret }

    private readonly CareerGame _game;
    private readonly IWalkLook _look;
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
    /// <summary>A moment went by: how long, and whether one is in the place (nothing lies over it).</summary>
    public event Action<double, bool>? Went;
    /// <summary>The wizard came to another place of the map.</summary>
    public event Action? Moved;

    public CareerWorld(CareerGame game, double speed = 1, IWalkLook? look = null)
    {
        (_game, _speed, _look) = (game, speed, look ?? new WalkLook());
        game.Caught += mana =>
        {
            Say(CareerWords.WispCaught(mana, game.Numbers), 2.5);
            Heard(mana ? Sfx.ManaWispCaught : Sfx.WispCaught);
        };
        if (game.Trouble is { } trouble) Say(trouble, 9);
        else if (game.Mine.Fights == 0 && game.Mine.At == CareerMap.Square) Say(CareerWalk.Deep ? CareerWords.DeepWalkHelp : CareerWords.WalkHelp, 12);
    }

    public CareerGame Game => _game;
    /// <summary>Something lies over the place, so nobody walks.</summary>
    public bool IsBusy => _page != Page.None;
    /// <summary>The wizard can walk: nothing lies over the place, or only the map (user, 2026-12-27: "You should also be able to move with the map open").</summary>
    public bool CanWalk => _page == Page.None || CareerWalk.Deep && (_page is Page.Here or Page.Board);
    /// <summary>Another page of the game lies over this one.</summary>
    public bool Paused { get; set; }
    public bool Equip { get; set; } = true;
    internal string Note => _noteLeft > 0 ? _note : "";
    internal string Shown => _page.ToString();
    internal IWalkLook Look => _look;

    public void Say(string text, double seconds = 5) => (_note, _noteLeft) = (text, seconds);

    // ---- time

    public override bool Tick(double seconds)
    {
        base.Tick(seconds);
        _noteLeft -= seconds;
        _titleLeft -= seconds;
        if (_game.Trouble is { } trouble) { Say(trouble, 9); _game.Trouble = null; }
        _game.Busy = !CanWalk || Paused;
        string at = _game.World.At;
        if (at != _stands) { _stands = at; Moved?.Invoke(); }
        WalkSpot? met = null;
        bool passing = Passing(seconds), casting = Casting(seconds);
        if (CanWalk && !Paused && !passing && !casting)
        {
            int right = (Holds(CareerKey.Right) ? 1 : 0) - (Holds(CareerKey.Left) ? 1 : 0), down = BothDown ? -1 : (Holds(CareerKey.Down) ? 1 : 0) - (Holds(CareerKey.Up) ? 1 : 0);
            met = _game.Step(seconds * _speed, right, down);
            if (_game.Walker.Walks && (_walk += seconds) > 6) { _walk = 0; _game.Keep(); }
            if (met is null && down != 0 && _game.AtDoor) { if (IsBusy) Close(); _door = 0; Once?.Invoke("door open"); }
        }
        _look.Follow(Kit, _game.Room?.Place ?? at, _game.Feet, seconds);
        Went?.Invoke(seconds, CanWalk && !Paused);
        // Whoever stands in the way is touched once; walking away and back touches them again.
        if (met is null) { if (_touched is not null && _game.Walker.Away(_touched.X, _touched.Z) > CareerWalk.Touch + 40) _touched = null; }
        else if (!CareerPeople.Same(met, _touched)) { _touched = met; if (IsBusy) Close(); Use(met); }
        return true;
    }

    // ---- through a door, and the spell that colours

    /// <summary>What is heard once while walking: "door open", "door shut", "colour".</summary>
    public event Action<string>? Once;
    /// <summary>Recall is a spell, not a door: one is gone at half a second and there again at 0.7, as it sounds.</summary>
    private double DoorTakes => _quiet ? 1.2 : .9;
    private double _door = -1;
    private ColourWave? _wave;

    /// <summary>The way through a door: the picture goes to the colour of paper, the wizard is on the other side, and it comes back.</summary>
    private bool Passing(double seconds)
    {
        if (_door < 0) return false;
        double was = _door;
        _door += seconds;
        if (was < DoorTakes / 2 && _door >= DoorTakes / 2)
        {
            var spell = _spell;
            _spell = null;
            if (IsBusy || Paused) { }
            else if (spell is not null) spell();
            else _game.Pass();
        }
        if (_door < DoorTakes) return true;
        _door = -1;
        if (_quiet) _quiet = false;
        else Once?.Invoke("door shut");
        return false;
    }

    /// <summary>The spell runs: the wizard turns to where the road goes and holds up its wand.</summary>
    private bool Casting(double seconds)
    {
        if (_wave is not { } wave) return false;
        wave = wave with { Time = wave.Time + seconds };
        _look.Wave = _wave = wave.Time < ColourWave.Takes ? wave : null;
        _game.Walker.TurnTo(_face, 200 * seconds);
        return _wave is not null;
    }

    /// <summary>Colours the next part of the place, when the wizard stands where the colours end.</summary>
    internal bool Colour()
    {
        if (_wave is not null || IsBusy || Paused || _game.Colour() is not { } part) return false;
        LetGo();
        var laid = PlaceLayout.Of(_game.World.At);
        var me = _game.Walker;
        _look.Wave = _wave = new ColourWave(part.From, Math.Min(part.To, laid.MaxX + 1500), 0);
        double ahead = Math.Min(me.X + 1500, laid.MaxX - 600);
        _face = me.Turn;
        if (ahead > me.X + 200) _face = Math.Atan2(laid.MiddleAt(ahead) - me.Z, ahead - me.X) * 180 / Math.PI;
        Once?.Invoke("colour");
        return true;
    }
    private double _face;

    // ---- mark and recall (user, 2026-12-27)

    private Action? _spell;            // what happens when the picture is all paper
    private bool _quiet;               // that is no door

    internal void Mark()
    {
        if (!CanWalk || Paused || _door >= 0 || _wave is not null) return;
        if (_game.SetMark() is { } why) { Say(why); return; }
        Once?.Invoke("mark");
        Say(CareerWords.Marked);
    }

    internal void Recall(bool home)
    {
        if (!CanWalk || Paused || _door >= 0 || _wave is not null) return;
        if (_game.WhyNotRecall(home) is { } why) { Say(why); return; }
        Close();
        LetGo();
        Once?.Invoke("recall");
        (_door, _quiet, _spell) = (0, true, () =>
        {
            string from = _game.World.At;
            if (_game.Recall(home) is { } no) { Say(no); return; }
            _touched = null;
            if (_game.World.At != from) _titleLeft = 3.4;
        });
    }

    /// <summary>The three boards of these spells, under the wizard's plate.</summary>
    private void Spells(double y)
    {
        var (mine, pack) = (_game.Mine, _game.Pack);
        string Cost(int percent) => CareerRecall.Cost(mine, percent, pack) is > 0 and var cost ? $" It costs {cost} mana." : "";
        double x = 20;
        foreach (var (id, text, act, why, tip) in new (string, string, Action, string?, string)[]
        {
            ("Mark", "Mark", () => Mark(), CareerRecall.WhyNotPay(mine, CareerRecall.MarkPercent, pack), "Remember this spot (Page Down)." + Cost(CareerRecall.MarkPercent)),
            ("Recall", "Recall", () => Recall(false), _game.WhyNotRecall(false), $"Back to the spot you marked{(mine.Mark is { } m && CareerMap.Knows(m.Place) ? " in " + CareerMap.For(m.Place).Name : "")} (Page Up).{Cost(CareerRecall.RecallPercent)}"),
            ("Home", "Home", () => Recall(true), _game.WhyNotRecall(true), $"Back to Inkwell Square (Home key).{Cost(CareerRecall.RecallPercent)}"),
        })
        {
            Kit.Button(id, text, x, y, 132, 46, act, why, PaperLook.Blue, tip: tip);
            x += 140;
        }
    }

    // ---- using things

    /// <summary>Uses a thing the wizard stands at.</summary>
    internal void Use(WalkSpot spot)
    {
        LetGo();
        var (world, mine, place) = (_game.World, _game.Mine, _game.Place);
        if (CareerWalk.Deep && WalkLook.PersonOf(spot) is { } person) Once?.Invoke("hello:" + person);
        switch (spot.Kind)
        {
            case SpotKind.Enemy: Fight(spot); break;
            case SpotKind.Boss or SpotKind.Door:
                var (kind, number) = CareerWalk.FightOf(world, spot)!.Value;
                if (spot.Kind == SpotKind.Door && world.StateOf(place.Id).Rooms >= CareerLevels.DungeonRooms) Say("The dungeon is cleared. The boss waits.");
                else if (CareerRules.WhyNotFight(world, mine.Level, place.Id, kind, number, _game.NameAt) is { } why) Say(why);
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
            case SpotKind.Exit or SpotKind.Board when CareerWalk.Deep: OpenDoors(); break;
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
            case SpotKind.SecretTrainer or SpotKind.SecretSeller: _spot = spot; Open(Page.Secret); break;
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
        (_wave, _look.Wave, _door) = (null, null, -1);
        if (_game.Travel(place) is { } why) { Say(why); return; }
        if (CareerWalk.Deep) Once?.Invoke("world door");
        _titleLeft = 3.4;
    }

    /// <summary>A fight ended: what it gave, then the gear to pick.</summary>
    public void Finished(CareerResult result, CareerFight fight)
    {
        LetGo();
        (_touched, _titleLeft) = (null, 0);          // one knows where one is
        _won = (fight.Kind == CareerFightKind.Bet ? result.Won ? "You won the bet" : "You lost the bet" : result.Won ? result.Cleared ? $"{CareerMap.For(fight.Place).Name} cleared" : "You won" : "You lost", CareerWords.Result(result, fight, _game.Pack));
        foreach (var list in result.GearPicks) _picks.Enqueue(list);
        _page = Page.Won;
    }

    // ---- drawing

    protected override void Draw()
    {
        var near = IsBusy ? null : _game.Near;
        _look.Paint(Kit, _game, near, spot =>
        {
            if (Paused) return;
            if (!CareerWalk.Deep) _game.Walker.GoTo(spot);
            else if (spot == near) Use(spot);              // a click uses what is in reach, it never walks there
        });
        Plate();
        Corner();
        if (_titleLeft > 0 && _page == Page.None) Title();          // never behind a board
        Foot(near);
        if (_door >= 0)
        {
            double share = 1 - Math.Abs(_door / DoorTakes * 2 - 1);
            Kit.On.Push(0, 0, 1, 0, Math.Clamp(share * 1.6, 0, 1));
            Kit.On.Shape(FormattableString.Invariant($"M0 0 H{Kit.W:0} V{Kit.H:0} H0 Z"), "#2a1a14");
            Kit.On.Pop();
        }
        switch (_page)
        {
            case Page.Friends: Shade(); Friends(); break;
            case Page.Board: Shade(); Board(); break;
            case Page.Here: if (!CareerWalk.Deep) Shade(); Here(); break;         // one walks on under it
            case Page.Doors: Shade(); Doors(); break;
            case Page.Secret: Shade(); Secret(); break;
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
        double w = 540, badge = _game.Badge is null ? 0 : 26, h = (run.ManaOff ? 132 : 158) + badge;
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

        if (_game.Badge is { } worn) Kit.Line(worn, x, y + 46, 20, Pages.PagePieces.BadgeInk, room: 400);

        void Bar(string name, int now, int of, string colour)
        {
            PaperLook.Bar(Kit.On, x, y, 290, 22, (double)now / Math.Max(1, of), colour);
            Kit.On.Text($"{now} / {of}", x + 145, y + 17, 17, "#ffffff", .5);
            Kit.Line(name, x + 300, y + 18, 18, CareerKit.Quiet);
            y += 28;
        }

        Spells(18 + h + 12);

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
            ("Menu", "Menu", PaperLook.Purple, () => Menu()), ("Map", "Map", PaperLook.Blue, () => OpenMap()), ("Backpack", "Backpack", PaperLook.Green, () => DoorWanted?.Invoke(CareerDoor.Backpack)),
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
            double more = friend.Badge is null ? 0 : 20;
            Kit.Sheet(Kit.W - 330, y, 310, 58 + more, PageLook.Tile(Palette.SchoolColour(friend.School), false), lift: 4);
            DuelLook.Medal(Kit.On, friend.School, Kit.W - 300, y + 29 + more / 2, 20);
            Kit.Line(friend.Name, Kit.W - 270, y + 27, 21, room: 180);
            Kit.Line(friend.IsAway ? "Lost the line" : friend.InFight ? "In a fight" : friend.At == _game.World.At ? "Here" : CareerMap.For(friend.At).Name, Kit.W - 270, y + 48 + more, 16, CareerKit.Quiet, room: 236);
            if (friend.Badge is { } badge) Kit.Line(badge, Kit.W - 270, y + 48, 16, Pages.PagePieces.BadgeInk, room: 236);
            Kit.Line($"{friend.Level}", Kit.W - 36, y + 28, 22, align: 1);
            y += 66 + more;
        }
    }

    /// <summary>Leaves the world; with friends in it that is asked first.</summary>
    internal void Menu(CareerDoor to = CareerDoor.Menu)
    {
        if (_game is not HostCareer || _game.Friends.Count == 0) { DoorWanted?.Invoke(to); return; }
        _ask = ("Close your world?", CareerWords.FriendsLeave, "Close it", () => DoorWanted?.Invoke(to));
        Open(Page.Ask);
    }

    public void ShowFriends() => Open(Page.Friends);

    private IReadOnlyList<string>? _addresses;
    private string? _copied;
    /// <summary>Copies an address for a friend; false when that did not work, null where the version can not.</summary>
    internal static Func<string, bool>? TakeAlong { get; set; }
    /// <summary>For pictures and tests: the addresses to show instead of this computer's.</summary>
    internal static IReadOnlyList<string>? AddressesForTest { get; set; }

    /// <summary>Who is in this world; the host also sees the address for the others.</summary>
    private void Friends()
    {
        var host = _game as HostCareer;
        var (x, y, w, h) = Paper(1060, host is null ? 560 : 740);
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
                if (TakeAlong is { } take)
                {
                    string address = _addresses[i];
                    Kit.Button($"CopyAddress{i}", _copied == address ? "Copied" : "Copy", x + w - 200, at + 6, 140, 50, () => { if (take(address.Split(' ')[^1])) _copied = address; }, colour: PaperLook.Blue);
                }
                at += 72;
            }
            at += 12;
        }
        else if (_game is GuestCareer guest) at += Kit.Words(CareerWords.GuestLead(guest.Host), x + 50, at, w - 100, 25) + 20;
        var friends = _game.Friends;
        if (friends.Count == 0) Kit.Line(host is null ? "Nobody else is here." : "Nobody is here yet. You can walk and fight meanwhile.", x + 50, at + 30, 25, CareerKit.Quiet);
        foreach (var f in friends)
        {
            Kit.Sheet(x + 50, at, w - 100, 64, PageLook.Tile(Palette.SchoolColour(f.School), false), lift: 3);
            DuelLook.Medal(Kit.On, f.School, x + 88, at + 32, 22);
            Kit.Line($"{f.Name}, level {f.Level}", x + 126, at + (f.Badge is null ? 41 : 31), f.Badge is null ? 26 : 24, room: w / 2 - 100);
            if (f.Badge is { } badge) Kit.Line(badge, x + 126, at + 54, 18, Pages.PagePieces.BadgeInk, room: w / 2 - 100);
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
        string? offer = near is null ? null : CareerWords.Offer(_game.World, _game.Mine, near, _game.LeadOf(near), _game.Numbers, _game.NameAt);
        bool colour = offer is null && !IsBusy && _wave is null && _game.CanColour;
        if (colour) offer = CareerWords.ColourOffer;
        // The help of the first seconds makes room for what one can do here.
        string note = near is not null && _note is (CareerWords.DeepWalkHelp or CareerWords.WalkHelp) ? "" : Note;
        string? text = colour ? tip ?? offer : note.Length > 0 ? note : tip ?? offer;          // the way on is told before anything else
        if (text is null) return;
        bool use = (colour || note.Length == 0) && (tip is null || colour && Kit.Over?.Id == "Colour") && (near is not null || colour);
        if (use) text = offer!;
        const double size = 28;
        double w = Math.Min(Kit.W - 80, Kit.On.TextWide(text, size) + (use ? 216 : 70)), x = (Kit.W - w) / 2, room = w - (use ? 210 : 60);
        var lines = Kit.Wrap(text, room, size);
        double h = 34 + lines.Count * size * 1.3, y = Kit.H - h - 24;
        Kit.Sheet(x, y, w, h, "#fff6dc", lift: 8);
        Kit.Words(text, x + 30, y + 15, room, size, align: use ? 0 : .5);
        if (use && colour) Kit.Button("Colour", "X", x + w - 164, y + (h - 52) / 2, 140, 52, () => Colour(), colour: PaperLook.Green);
        else if (use) Kit.Button("Use", "X", x + w - 164, y + (h - 52) / 2, 140, 52, () => Use(near!), colour: PaperLook.Green);
    }

    // ---- the sheets

    private void Shade(bool close = true)
    {
        Kit.Cover();
        Kit.On.Shape(FormattableString.Invariant($"M0 0 H{Kit.W:0} V{Kit.H:0} H0 Z"), "#140a1ca0");
        Kit.Spot("Shade", 0, 0, Kit.W, Kit.H, close ? Close : () => { });
    }

    internal void Close()
    {
        (_page, _ask) = (Page.None, null);
        _game.Walker.Stop();
    }

    private (double X, double Y, double W, double H) Paper(double w, double h, string colour = PaperLook.Paper, bool cross = true, bool aside = false)
    {
        (w, h) = (Math.Min(w, Kit.W - 40), Math.Min(h, Kit.H - 40));
        double x = aside ? Kit.W - w - 20 : (Kit.W - w) / 2, y = (Kit.H - h) / 2;
        Kit.Sheet(x, y, w, h, colour, tape: 2, lift: 14);
        Kit.Spot("Paper", x, y, w, h, () => { });
        if (cross) Kit.Button("Close", "Close", x + w - 190, y + 26, 160, 54, Close, colour: PaperLook.Purple);
        return (x, y, w, h);
    }

    /// <summary>The map of the islands: a drawn sheet with a stamp for every place and the roads between.</summary>
    private void Board()
    {
        var world = _game.World;
        var (x, y, w, h) = Paper(1880, 1040, "#f4e2b8");
        Kit.Heading(CareerWalk.Deep ? "All worlds" : "The islands", x + 46, y + 32, 38);
        double text = x + 70 + Kit.On.Wide(CareerWalk.Deep ? "All worlds" : "The islands", 38);
        Kit.Line("Follow the arrows. Where two meet, clear both islands first. Dashes lead to islands you may leave out.", text, y + 64, 21, CareerKit.Quiet, room: x + w - 450 - text);
        if (CareerWalk.Deep) Kit.Button("MapHere", "This place", x + w - 420, y + 26, 210, 54, () => _page = Page.Here, colour: PaperLook.Blue);
        double side = 380, mx = x + 30, my = y + 96, mw = w - side - 80, mh = h - 126;
        Kit.Sheet(mx, my, mw, mh, "#bfe3ee", lift: 0);
        (double X, double Y) At(CareerPlace p) => CareerIslands.Of(p) is var at ? (mx + 70 + at.X * (mw - 140), my + 52 + at.Y * (mh - 156)) : default;
        static double Round(CareerPlace p) => p.Kind is PlaceKind.Arc ? 42 : p.Kind is PlaceKind.Square ? 38 : p.Optional ? 27 : 32;
        // The roads that are open last, those of the chosen place over all.
        foreach (var (from, to) in CareerIslands.Roads.OrderBy(r => r.To.Id == _place ? 2 : world.IsCleared(r.From.Id) || r.From.Kind == PlaceKind.Square ? 1 : 0))
        {
            var ((ax, ay), (bx, by)) = (At(from), At(to));
            CareerIslands.Road(Kit.On, ax, ay, Round(from), bx, by, Round(to), world.IsCleared(from.Id) || from.Kind == PlaceKind.Square ? "#ff9a2a" : "#a9a3b4", to.Optional ? 5 : 8, to.Optional, to.Id == _place);
        }
        foreach (var p in CareerMap.All)
        {
            var (px, py) = At(p);
            bool open = CareerRules.WhyNotEnter(world, p.Id) is null, cleared = world.IsCleared(p.Id), here = p.Id == world.At, chosen = p.Id == _place;
            double r = Round(p);
            if (chosen) Kit.On.Glow(px, py, r * 2.3, r * 2.1, "#ffffff", 1);
            PaperLook.Disc(Kit.On, px + 3, py + 5, r, "#1a081c50");
            PaperLook.Disc(Kit.On, px, py, r, open ? cleared ? "#d6f0b8" : "#fffaf0" : "#b9b0b4", chosen ? "#e0452c" : ArtColours.WildInk, chosen ? 6 : 3.4);
            if (p.School is { } school) Kit.On.Piece("ui/medal/" + school, Palette.SchoolColour(school), px, py, r / 24, new Placed(!open));
            else Kit.On.Piece(p.Kind == PlaceKind.Square ? "place.bell" : p.Kind == PlaceKind.Arc ? "place.crown" : "place.star", p.Kind == PlaceKind.Arc ? "#d8432a" : "#d3a013", px, py, r / 24, new Placed(!open));
            int level = world.StateOf(p.Id).Level is var known && known > 0 ? known : p.Level;
            string note = here ? "You are here" : cleared ? "Cleared" : p.Kind == PlaceKind.Square ? "Home" : p.Kind == PlaceKind.Arc ? $"Arc {p.Stretch}, level {level}" : $"Level {level}";
            double letters = mw < 1200 ? 15 : 19, nw = Math.Max(Kit.On.TextWide(p.Name, letters), Kit.On.TextWide(note, letters - 3)) + 20;            // a narrow window
            PaperLook.Box(Kit.On, px - nw / 2, py + r + 4, nw, 45, 8, here ? "#ffe06a" : open ? "#fffaf0" : "#e2dcd6", ArtColours.WildInk, chosen ? 3 : 1.6);
            Kit.Line(p.Name, px, py + r + 23, letters, open ? CareerKit.Ink : CareerKit.Quiet, .5);
            Kit.Line(note, px, py + r + 42, letters - 3, cleared && !here ? CareerKit.Good : CareerKit.Quiet, .5);
            Kit.Spot($"Place_{p.Id}", px - Math.Max(r, nw / 2), py - r, Math.Max(r * 2, nw), r * 2 + 50, () => _place = p.Id);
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
        // In three dimensions one goes there through a world door.
        if (CareerWalk.Deep) Kit.Words(place.Id == world.At ? "You are here." : why ?? "A world door takes you there.", sx + 24, sy + mh - 84, sw - 48, 22, CareerKit.Blue, .5);
        else Kit.Button("Go", place.Id == world.At ? "Here" : "Go there", sx + 40, sy + mh - 96, sw - 80, 70, () => Travel(place.Id), why);
    }

    private void Trainer()
    {
        var (x, y, w, h) = Paper(1660, 960);
        Kit.On.Glow(x + 170, y + h - 270, 210, 260, Palette.SchoolColour(_shelf), .45);
        WalkLook.Person(Kit, new WalkSpot(SpotKind.Trainer, 0, 0, 0, School: _shelf), x + 176, y + h - 160, 3.2, left: false, hop: Math.Abs(Math.Sin(Kit.Time * 1.5)) * 4);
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
            bool can = CareerSpells.LessonOf(mine, pack, spell) is { WhyNot: null };
            Kit.Card(spell, cx, cy, k, dim: !learned && !can, chosen: can);
            string words = CareerWords.OnCard(mine, pack, shelf, spell);
            if (can) Kit.Button($"Learn_{spell.Id}", words, cx - 4, cy + ch + 9, cw + 8, 48, () => { _game.Change(CareerSpells.LearnThis(_game.Mine, pack, spell)); Heard(Sfx.Enchanted); Say($"You learned {spell.Name}. Put it in your deck."); }, colour: PaperLook.Green);
            else
            {
                Kit.Sheet(cx + 8, cy + ch + 11, cw - 16, 40, learned ? "#cfe8c4" : "#eee2cc", lift: 0);
                Kit.Line(words, cx + cw / 2, cy + ch + 38, 20, learned ? CareerKit.Good : CareerKit.Quiet, .5, room: cw - 32);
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

    /// <summary>The map (N or M): in three dimensions the place one is in, seen from above, and the sheet of all worlds; in the flat place that sheet, from which one also travels.</summary>
    internal void OpenMap(bool all = false)
    {
        _place = _game.World.At;
        Open(CareerWalk.Deep && !all ? Page.Here : Page.Board);
    }

    /// <summary>The place from above: its roads as far as they have colours, houses with light in them, world doors, shops, the boss, friends and the own wizard.</summary>
    private void Here()
    {
        var (world, place, me) = (_game.World, _game.Place, _game.Walker);
        var laid = PlaceLayout.Of(world.At);
        // On a wide screen it lies beside the wizard, who can be seen walking.
        double beside = Kit.W / 2 - 120;
        bool aside = CareerWalk.Deep && beside >= 1000;
        var (x, y, w, h) = Paper(aside ? Math.Min(1620, beside) : 1620, aside ? 860 : 1010, "#f4e2b8", aside: aside);
        Kit.Heading(place.Name, x + 46, y + 32, 38, room: w - 620);
        Kit.Button("MapAll", "All worlds", x + w - 420, y + 26, 210, 54, () => _page = Page.Board, colour: PaperLook.Blue);
        double mx = x + 40, my = y + 100, mw = w - 80, mh = h - 140, seen = CareerWalk.Coloured(world);
        Kit.Sheet(mx, my, mw, mh, "#fffaf0", lift: 0);
        var ends = laid.Roads.SelectMany(r => r.Line.Select(p => (p.X, p.Z, r.Half))).Concat(laid.Rounds.Select(r => (r.X, r.Z, Half: r.R))).ToArray();
        double x0 = ends.Min(e => e.X - e.Half) - 500, x1 = ends.Max(e => e.X + e.Half) + 500, z0 = ends.Min(e => e.Z - e.Half) - 900, z1 = ends.Max(e => e.Z + e.Half) + 900;
        double k = Math.Min((mw - 40) / (x1 - x0), (mh - 40) / (z1 - z0)), left = mx + (mw - (x1 - x0) * k) / 2, top = my + (mh - (z1 - z0) * k) / 2;
        (double X, double Y) At(double px, double pz) => (left + (px - x0) * k, top + (pz - z0) * k);

        void Ground(double wider, string colour)
        {
            foreach (var r in laid.Roads)
            {
                var path = new System.Text.StringBuilder();
                for (int i = 0; i < r.Line.Count; i++)
                {
                    var (px, py) = At(r.Line[i].X, r.Line[i].Z);
                    path.Append(System.Globalization.CultureInfo.InvariantCulture, $"{(i == 0 ? 'M' : 'L')}{px:0.0} {py:0.0} ");
                    PaperLook.Disc(Kit.On, px, py, r.Half * k + wider, colour);
                }
                if (r.Line.Count > 1) Kit.On.Shape(path.ToString(), null, colour, 2 * (r.Half * k + wider));
            }
            foreach (var r in laid.Rounds) { var (px, py) = At(r.X, r.Z); PaperLook.Disc(Kit.On, px, py, r.R * k + wider, colour); }
        }
        // In pencil where nobody has been.
        Ground(3, "#8d8a99");
        Ground(0, "#efe8d8");
        double colours = Math.Clamp(left + (seen - x0) * k, mx, mx + mw);
        Kit.On.Clip(mx, my, colours - mx, mh);
        Ground(4, ArtColours.WildInk);
        Ground(0, "#ffd98a");
        Kit.On.Pop();

        foreach (var t in laid.Things.Where(t => (t.Inside is not null || t.Shut) && t.X < seen))
        {
            var (px, py) = At(t.X, t.Z);
            double s = Math.Clamp(420 * k, 11, 26);
            PaperLook.Box(Kit.On, px - s / 2, py - s / 2, s, s, 3, t.Inside is not null ? "#ffe14a" : "#a59aa8", ArtColours.WildInk, 2);
        }
        var names = new List<(double X, double Y, double W)>();
        void Mark(double px, double pz, string text, string colour, string? school = null)
        {
            var (ax, ay) = At(px, pz);
            double tw = Kit.On.TextWide(text, 17) + 16;
            if (school is not null) DuelLook.Medal(Kit.On, school, ax, ay, 15);
            else { PaperLook.Disc(Kit.On, ax, ay, 11, colour, ArtColours.WildInk, 2.4); }
            // Under its dot, or where no other name lies.
            var (nx, ny) = new[] { (ax - tw / 2, ay + 15), (ax - tw / 2, ay - 39), (ax + 16, ay - 12), (ax - tw - 16, ay - 12), (ax - tw / 2, ay + 41) }
                .Cast<(double X, double Y)?>().FirstOrDefault(p => names.All(n => p!.Value.X + tw < n.X || n.X + n.W < p.Value.X || p.Value.Y + 24 < n.Y || n.Y + 24 < p.Value.Y)) ?? (ax - tw / 2, ay + 15);
            names.Add((nx, ny, tw));
            PaperLook.Box(Kit.On, nx, ny, tw, 24, 7, "#fffaf0e8", ArtColours.WildInk, 1.4);
            Kit.Line(text, nx + tw / 2, ny + 17, 17, align: .5);
        }
        foreach (var t in laid.Things.Where(t => t.X < seen))
            if (t.Home == "world-door") Mark(t.X, t.Z, "World door", "#7a5ae0");
            else if (CareerPeople.Of(t.Home) is { Kind: SpotKind.Trainer or SpotKind.Library or SpotKind.Decks or SpotKind.Potions } who)
                Mark(t.X, t.Z, who.Kind == SpotKind.Trainer ? CareerWords.ShelfName(who.School!) : WalkLook.SignOf(who.Kind), "#5a9ae0", who.School);
        if (_game.Mine.Mark is { } mark && mark.Place == world.At) Mark(mark.X, mark.Z, "Your mark", "#3a7ad8");
        var keep = place.Kind == PlaceKind.Square ? Array.Empty<int>() : CareerRules.StillThere(world, _game.Mine.Level, world.At);         // who keeps the dungeon
        foreach (var s in _game.Spots.Where(s => CareerWalk.IsThere(world, _game.Mine, s) && s.X < seen))
            if (s.Kind is SpotKind.Exit or SpotKind.Board) Mark(s.X, s.Z, "World door", "#7a5ae0");
            else if (s.Kind is SpotKind.Bazaar or SpotKind.Potions or SpotKind.Bets or SpotKind.Library or SpotKind.Decks) Mark(s.X, s.Z, WalkLook.SignOf(s.Kind), "#3f9e49");
            else if (s.Kind == SpotKind.Boss) Mark(s.X, s.Z, "Boss", "#d8432a");
            else if (s.Kind == SpotKind.Door) Mark(s.X, s.Z, "Dungeon", "#b0702a");
            else if (s.Kind == SpotKind.Enemy && keep.Contains(s.Number)) Mark(s.X, s.Z, _game.NameAt(s.Number) ?? "Enemy", "#ff6a4a");
            else if (s.Kind == SpotKind.Totem) Mark(s.X, s.Z, "Totem", "#5ad0a0");
        foreach (var f in _game.Friends.Where(f => f.At == world.At)) Mark(f.X, f.Z, f.Name, "#ffffff", f.School);

        // The own wizard: an arrow that points where it looks.
        var (wx, wy) = At(me.X, me.Z);
        Kit.On.Push(wx, wy, 1 + .08 * Math.Sin(Kit.Time * 4), me.Turn);
        Kit.On.Shape("M24 0 L-15 -15 L-7 0 L-15 15 Z", "#e0452c", "#ffffff", 7);
        Kit.On.Shape("M24 0 L-15 -15 L-7 0 L-15 15 Z", "#e0452c", ArtColours.WildInk, 3);
        Kit.On.Pop();
        Kit.Line("Yellow houses are open, grey ones are dark. Whoever stands in front of a dungeon has a red mark. You can walk on with the map open.", x + w / 2, y + h - 14, 20, CareerKit.Quiet, .5, room: w - 80);
    }

    /// <summary>The world door: a photo of every world, the open ones in colour. The arrows choose, X goes.</summary>
    private void Doors()
    {
        var world = _game.World;
        var (x, y, w, h) = Paper(1700, 1010, "#f4e2b8");
        Kit.Heading("Where to?", x + 46, y + 32, 38);
        const int across = DoorsAcross;
        double gap = 16, tw = (w - 80 - gap * (across - 1)) / across, ph = tw * 9 / 16, th = ph + 58, top = y + 104;
        int i = 0;
        foreach (var p in CareerMap.All)
        {
            double tx = x + 40 + i % across * (tw + gap), ty = top + i / across * (th + gap);
            i++;
            bool open = CareerRules.WhyNotEnter(world, p.Id) is null, here = p.Id == world.At, chosen = p.Id == _place, over = Kit.IsOver(tx, ty, tw, th);
            if (chosen) Kit.On.Glow(tx + tw / 2, ty + th / 2, tw * .62, th * .72, "#ffe27a", 1);
            Kit.Sheet(tx, ty, tw, th, here ? "#ffe06a" : chosen || over ? "#fff6c8" : "#fffaf0", edge: chosen ? PageLook.PosterChosen : null, lift: chosen ? 9 : 4);
            if (WalkScene.Stamp(WalkLook.PictureOf(p.Id), pencil: !open) is { } photo) Kit.On.Photo(photo, tx + 8, ty + 8, tw - 16, (tw - 16) * 9 / 16, open ? 1 : .55);
            Kit.Line(p.Name, tx + tw / 2, ty + ph + 20, 21, open ? CareerKit.Ink : CareerKit.Quiet, .5, room: tw - 20);
            string note = here ? "You are here" : !open ? "Still closed" : world.IsCleared(p.Id) ? "Cleared" : p.Kind == PlaceKind.Square ? "Home" : world.StateOf(p.Id).Level is var level && level == 0 ? $"New, level {p.Level}" : $"Level {level}";
            Kit.Line(note, tx + tw / 2, ty + ph + 44, 17, note.StartsWith("New", StringComparison.Ordinal) ? CareerKit.Good : CareerKit.Quiet, .5, room: tw - 20);
            Kit.Spot($"World_{p.Id}", tx, ty, tw, th, () => _place = p.Id);
        }
        var to = CareerMap.For(_place);
        double sy = top + (i + across - 1) / across * (th + gap) + 6, sh = y + h - sy - 30;
        Kit.Sheet(x + 40, sy, w - 80, sh, "#fffaf0", lift: 4);
        Kit.Heading(to.Name, x + 66, sy + 16, 30, room: w - 480);
        Kit.Line(CareerWords.KindOf(to), x + 68, sy + 76, 21, CareerKit.Quiet);
        Kit.Words(CareerWords.About(world, to.Id), x + 68, sy + 86, w - 470, 22);
        Kit.Button("WorldGo", "Go through", x + w - 360, sy + (sh - 74) / 2, 290, 74, () => Travel(_place), WhyNotThrough(), PaperLook.Green);
    }
    private const int DoorsAcross = 6;
    private string? WhyNotThrough() => _place == _game.World.At ? "You are here." : CareerRules.WhyNotEnter(_game.World, _place);

    /// <summary>At the world door the next world that waits for this wizard is chosen already; on an island whose boss still stands, the way home.</summary>
    private void OpenDoors()
    {
        var world = _game.World;
        var next = CareerMap.All.FirstOrDefault(p => p.Kind != PlaceKind.Square && p.Id != world.At && !p.Optional && CareerRules.WhyNotEnter(world, p.Id) is null && !world.IsCleared(p.Id));
        _place = world.At == CareerMap.Square || world.IsCleared(world.At) ? next?.Id ?? CareerMap.Square : CareerMap.Square;
        Open(Page.Doors);
    }

    /// <summary>The arrow keys choose a world.</summary>
    private void ChooseWorld(int step)
    {
        int now = CareerMap.All.TakeWhile(p => p.Id != _place).Count(), to = now + step;
        if (to >= 0 && to < CareerMap.All.Count) _place = CareerMap.All[to].Id;
    }

    /// <summary>A secret trainer or seller: cards with a board under each.</summary>
    private void Secret()
    {
        var (mine, pack, who) = (_game.Mine, _game.Pack, _spot!);
        bool sells = who.Kind == SpotKind.SecretSeller;
        var (x, y, w, h) = Paper(1660, 960, "#e9ddf4");
        Kit.On.Glow(x + 180, y + h - 330, 210, 260, "#b48aff", .5);
        WalkLook.Person(Kit, who, x + 180, y + h - 170, 3.2, left: false, hop: Math.Abs(Math.Sin(Kit.Time * 1.5)) * 4);
        Kit.Heading(CareerWords.Secret(who), x + 48, y + 34, 38, room: w - 300);
        Kit.Words(sells ? CareerWords.SecretSellerLead : CareerWords.SecretTrainerLead, x + 50, y + 96, w - 330, 24, CareerKit.Quiet);
        if (sells)
        {
            Kit.Sheet(x + 40, y + h - 108, 280, 78, "#ffe9a8", lift: 3);
            Kit.Line($"{mine.Wizard.Gold} gold", x + 180, y + h - 58, 30, "#8a5a00", .5);
        }
        else Levels(x + 40, y + h - 108, 280);
        var goods = new List<Good>();
        if (sells)
            foreach (var offer in CareerSecrets.Offers(mine, pack, who.Number))
                goods.Add(new($"BuyCard_{offer.Slot}", offer.Spell, offer.Spell.FullName, $"Buy for {offer.Price}", CareerMarket.WhyNotPay(mine, offer.Price), () => Bought(_game.Buy(offer), $"{offer.Spell.FullName} is yours. Put it in your deck.")));
        else
            foreach (var lesson in CareerSecrets.Lessons(mine, pack, who.Number))
            {
                bool known = CareerSpells.IsTrained(mine, lesson.Spell.Id);
                goods.Add(new($"Learn_{lesson.Spell.Id}", lesson.Spell, lesson.Spell.FullName, known ? "Learned" : $"Learn: {lesson.Points} point", lesson.WhyNot,
                    () => { _game.Change(CareerSecrets.Learn(_game.Mine, pack, who.Number, lesson.Spell.Id)); Heard(Sfx.Enchanted); Say($"You learned {lesson.Spell.FullName}. Put it in your deck."); }));
            }
        Goods(goods, x + 356, y + 150, w - 396, h - 174, y + h - 76, x + w, PaperLook.Green, sells ? "Everything is sold. Come back after your next trip." : CareerWords.NoSecretLessons);
    }

    private sealed record Good(string Id, Spell Spell, string Note, string Button, string? WhyNot, Action Do);

    private void Bought(string? why, string done)
    {
        Say(why ?? done);
        if (why is null) Heard(Sfx.Treasure);
    }

    /// <summary>Cards in rows with a board under each, and pages when there are many.</summary>
    private void Goods(List<Good> goods, double gx, double gy, double gw, double gh, double fy, double right, string colour, string empty)
    {
        if (goods.Count == 0) Kit.Words(empty, gx, gy + 40, gw, 27, CareerKit.Quiet);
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
            Kit.Button(g.Id, g.Button, cx - 4, cy + ch + 38, cw + 8, 46, g.Do, g.WhyNot, colour);
        }
        if (pages > 1)
        {
            Kit.Button("PageBack", "Before", right - 500, fy, 150, 50, () => _scroll = now - 1, now > 1 ? null : "This is the first page.", PaperLook.Purple);
            Kit.Line($"{now} of {pages}", right - 272, fy + 34, 24, align: .5);
            Kit.Button("PageOn", "More", right - 190, fy, 150, 50, () => _scroll = now + 1, now < pages ? null : "This is the last page.", PaperLook.Purple);
        }
        Kit.Button("ToDeck", "My deck", gx, fy, 170, 50, () => DoorWanted?.Invoke(CareerDoor.Deck), colour: PaperLook.Blue);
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

        var goods = new List<Good>();
        if (_selling)
            foreach (var (spell, copies) in CareerMarket.Own(mine, pack))
                goods.Add(new($"SellCard_{spell.Id}", spell, copies == 1 ? "You have 1" : $"You have {copies}", $"Sell for {CareerMarket.SellPrice(mine, pack, spell)}", CareerMarket.WhyNotSell(mine, spell.Id, pack),
                    () => { int price = CareerMarket.SellPrice(_game.Mine, pack, spell); Bought(_game.Sell(spell.Id), $"You sold {spell.Name} for {price} gold. It lies in the bazaar now."); }));
        else
        {
            foreach (var card in _game.Market.Reverse())
            {
                var spell = pack.AnySpell(card.Spell)!;
                int price = CareerMarket.BuyPrice(mine, pack, spell);
                goods.Add(new($"BuySold_{card.Id}", spell, $"From {card.Seller}", $"Buy for {price}", CareerMarket.WhyNotPay(mine, price), () => Bought(_game.Buy(card), $"{spell.Name} is yours. Put it in your deck.")));
            }
            foreach (var offer in CareerMarket.Offers(mine, pack))
                goods.Add(new($"BuyCard_{offer.Slot}", offer.Spell, offer.Spell.Level > mine.Level ? $"Level {offer.Spell.Level}" : "", $"Buy for {offer.Price}", CareerMarket.WhyNotPay(mine, offer.Price), () => Bought(_game.Buy(offer), $"{offer.Spell.Name} is yours. Put it in your deck.")));
        }
        Goods(goods, x + 356, y + 150, w - 396, h - 174, y + h - 76, x + w, _selling ? "#e0762c" : PaperLook.Green,
            _selling ? "You have no cards to sell. Enemies drop one now and then, and you can buy some here." : "Everything is sold. New cards come after your next trip.");
    }

    public override void Wheel(int notches)
    {
        if (_page is Page.Trainer or Page.Library or Page.Market or Page.Secret) _scroll = Math.Max(1, _scroll - Math.Sign(notches));
        else if (!IsBusy && !Paused) _look.Zoom(notches);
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
            Kit.Line(state.Level == 0 ? $"Level {p.Level}, not visited" : $"Level {state.Level}{(state.Cleared ? ", cleared" : "")}", x + 66, at + 66, 20, CareerKit.Quiet);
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
    internal void Next()
    {
        _won = null;
        _page = _picks.Count > 0 ? Page.Gear : Page.None;
    }

    private void Pick()
    {
        var ids = _picks.Peek();
        bool chest = _page == Page.Chest;
        double tw = 470, high = Math.Min(620, Kit.H - 40 - 330), w = Math.Max(720, 90 + ids.Count * (tw + 24));
        var (x, y, pw, h) = Paper(w, high + 330, cross: false);
        Kit.Heading(chest ? "In the chest" : ids.Count > 1 ? "Take one" : "They dropped something", x + pw / 2, y + 40, 40, .5);
        if (ids.Count > 1) Kit.Line("Choose one piece. Better pieces are put on at once, others go in your bag.", x + pw / 2, y + 122, 23, CareerKit.Quiet, .5, room: pw - 80);
        double left = x + (pw - ids.Count * tw - (ids.Count - 1) * 24) / 2;
        foreach (string id in ids)
        {
            var piece = _game.Pack.GearById(id);
            Kit.Gear(piece, _game.Pack, left, y + 146, tw, high, RunGear.WornFor(_game.Mine.Wizard, _game.Pack, piece));
            Kit.Button($"Take_{id}", "Take", left + 60, y + 160 + high, tw - 120, 60, () => Take(id), colour: PaperLook.Green);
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
        if (!IsBusy && !Paused && !CareerWalk.Deep) _game.Walker.GoTo(_look.Ground(x, y).X, _look.Ground(x, y).Z);
    }

    public override void Drag(double right, double down)
    {
        if (!CanWalk || Paused || !CareerWalk.Deep) return;
        if (_wave is null) _game.Feet.Look(right * .22);
        _look.Tilt(down);
    }

    /// <summary>The mouse goes over the ground with its left button down: the view turns round the wizard, who stays as it is.</summary>
    public override bool Orbit(double right, double down)
    {
        if (IsBusy || Paused || !CareerWalk.Deep) return false;
        _look.Orbit(right * .25);
        _look.Tilt(down);
        return true;
    }

    public override bool Orbiting { set => _look.Orbiting = value; }

    protected override void KeyPressed(CareerKey key)
    {
        if (Paused) return;
        // The keys of the books, over everything that can be closed.
        if (key is CareerKey.Mark) { Mark(); return; }
        if (key is CareerKey.Recall or CareerKey.Home) { Recall(key == CareerKey.Home); return; }
        if (key >= CareerKey.Map)
        {
            if (_page is Page.Won or Page.Gear or Page.Chest or Page.Ask || _door >= 0) return;
            bool was = key == CareerKey.Map ? _page is Page.Here or Page.Board : key == CareerKey.Friends && _page == Page.Friends;
            Close();
            if (was) return;
            if (key == CareerKey.Map) OpenMap();
            else if (key != CareerKey.Friends) DoorWanted?.Invoke(key switch { CareerKey.Spells => CareerDoor.Deck, CareerKey.Stats => CareerDoor.Stats, _ => CareerDoor.Backpack });
            else if (_game is HostCareer or GuestCareer) { _addresses = null; Open(Page.Friends); }
            return;
        }
        switch (key)
        {
            case CareerKey.Use when _page == Page.Doors: if (WhyNotThrough() is { } shut) { Say(shut); if (_place != _game.World.At) Once?.Invoke("door locked"); } else Travel(_place); break;
            case CareerKey.Left when _page == Page.Doors: ChooseWorld(-1); break;
            case CareerKey.Right when _page == Page.Doors: ChooseWorld(1); break;
            case CareerKey.Up when _page == Page.Doors: ChooseWorld(-DoorsAcross); break;
            case CareerKey.Down when _page == Page.Doors: ChooseWorld(DoorsAcross); break;
            case CareerKey.Use when _page == Page.None: if (_wave is null && _door < 0) { if (_game.Near is { } near) Use(near); else Colour(); } break;
            case CareerKey.Use when _page == Page.Won: Next(); break;
            case CareerKey.Use when _page == Page.Ask: _ask?.Do(); break;
            case CareerKey.Back when _page == Page.None: DoorWanted?.Invoke(CareerDoor.Settings); break;
            case CareerKey.Back when _page is not (Page.Won or Page.Gear or Page.Chest): Close(); break;
            case CareerKey.Left when _page is Page.Trainer or Page.Library or Page.Market or Page.Secret: _scroll = Math.Max(1, _scroll - 1); break;
            case CareerKey.Right when _page is Page.Trainer or Page.Library or Page.Market or Page.Secret: _scroll++; break;
        }
    }
}
