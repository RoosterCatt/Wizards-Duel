using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Lanes;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Before a match of Monster Lanes: the school of the wizard, up to three guards for ten points, eight monsters and six side spells (user, 2026-12-29). Left what one has, right what there is.</summary>
internal sealed class LaneSetup : CareerPage
{
    internal enum Shelf { Monsters, Guards, Spells }

    private readonly ContentPack _pack;
    private readonly LaneLook _look;
    private readonly List<string> _monsters, _guards, _spells;
    private readonly MinionKind[] _allGuards;
    private string _school;
    private Shelf _shelf;
    private int _page, _pages = 1, _seed = Environment.TickCount;
    private int? _cost;                             // only monsters of this cost, null = all
    private LaneKind? _kind;                        // and of this type
    private LaneKind? _guardKind;                   // the minions have their own
    private static readonly LaneKind[] s_guardKinds = [.. LaneKinds.InOrder.Where(k => k is not (LaneKind.Boss or LaneKind.Miniboss))];
    private string _team;                           // the one guard for two against two, "" = none
    private (string Text, double Until)? _said;

    public LaneSetup(ContentPack lanePack, LaneDeck? last, Difficulty difficulty)
    {
        _pack = lanePack;
        _look = new LaneLook(Kit, lanePack);
        (_monsters, _spells, _guards) = (new(), new(), new());
        var deck = last ?? LaneDeck.Starter();
        _school = Palette.SchoolOrder.Contains(deck.School) ? deck.School : "fire";
        Fill(deck);
        // By type (user, 2026-12-30: "separate minions from if they attack, they heal, they defend, or if they support"), the cheapest first.
        _allGuards = lanePack.Minions.OrderBy(LaneCards.GuardCost).ThenBy(m => LaneMinions.Of(m.Id).Kind).ThenBy(m => m.Name, StringComparer.Ordinal).ToArray();
        Difficulty = difficulty;
    }

    /// <summary>What was kept may be of another version: only what still can be played.</summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_team))]
    private void Fill(LaneDeck deck)
    {
        _team = deck.TeamGuard ?? deck.Guards.FirstOrDefault() ?? "";
        if (_team.Length > 0 && _pack.Minions.All(m => m.Id != _team)) _team = "";
        _monsters.Clear(); _monsters.AddRange(deck.Monsters.Where(LaneCards.Has).Distinct().Take(LaneCards.DeckSize));
        _spells.Clear(); _spells.AddRange(deck.Spells.Where(LaneSpells.Has).Distinct().Take(LaneSpells.DeckSize));
        _guards.Clear();
        foreach (string g in deck.Guards.Distinct()) if (WhyNoGuard(g) is null) _guards.Add(g);
    }

    /// <summary>The deck every wizard was left with (user, 2026-12-30: "like you click on fire and then it goes to a different one"). One without a deck begins with the one that is open.</summary>
    public IReadOnlyDictionary<string, LaneDeck> Kept { init => _kept = new(value); }
    private readonly Dictionary<string, LaneDeck> _kept = new();

    private void PickWizard(string school)
    {
        if (school == _school) return;
        _kept[_school] = Deck;
        (_school, _undo) = (school, null);
        if (_kept.TryGetValue(school, out var own)) Fill(own);
        Changed?.Invoke();
    }

    /// <summary>The deck before "Starter deck", "Surprise me" or "Clear": a deck one worked on is not gone with one click.</summary>
    private LaneDeck? _undo;

    public LaneDeck Deck => new(_school, _guards.ToArray(), _monsters.ToArray()) { Spells = _spells.ToArray(), TeamGuard = _team };
    /// <summary>Two against two: four players, each with one guard of their own and the points left over as pips (user, 2026-12-29: "Own points").</summary>
    public bool Teams { get; set; }
    /// <summary>One against one: guard points that are not spent are pips too (user: "we should also make that a setting in 1v1s").</summary>
    public bool Saved { get; set; } = true;
    /// <summary>The monsters this player has: starters, and whoever they have beaten.</summary>
    public Func<string, bool> Owns { get; init; } = _ => true;
    private int FirstPips => (Teams ? Deck.ForTeam() : Deck).FirstPips(_pack, Teams, Saved) / LaneRules.Pip;
    public Difficulty Difficulty { get; private set; }
    internal Shelf Open => _shelf;

    /// <summary>For the next match of a lobby: no computer to choose, and back to the lobby.</summary>
    public bool ForLobby { get; init; }

    public event Action? FightWanted, Closed;
    /// <summary>Something was chosen: it is kept.</summary>
    public event Action? Changed;

    private IReadOnlyList<string> Chosen => !Teams ? _guards : _team.Length > 0 ? [_team] : [];
    private int Points => Chosen.Sum(g => LaneCards.GuardCost(_look?.Minion(g) ?? _pack.Minions.First(m => m.Id == g)));

    private string? WhyNoGuard(string id)
    {
        if (_pack.Minions.FirstOrDefault(m => m.Id == id) is not { } kind) return "This minion does not exist.";
        if (_guards.Count >= LaneCards.GuardPlaces) return $"You have {LaneCards.GuardPlaces} minions. Take one out first.";
        int left = LaneCards.GuardPoints - Points;
        return LaneCards.GuardCost(kind) > left ? $"It costs {LaneCards.GuardCost(kind)} points. You have {left} left." : null;
    }

    internal void Toggle(string id)
    {
        if (_shelf == Shelf.Guards && Teams)
        {
            _team = _team == id ? "" : id;                      // there is one place: another one takes it
            Changed?.Invoke();
            return;
        }
        if (_shelf == Shelf.Monsters && !_monsters.Contains(id) && !Owns(id)) { Say(LockedWords); return; }
        _undo = null;
        var list = _shelf switch { Shelf.Guards => _guards, Shelf.Spells => _spells, _ => _monsters };
        if (list.Remove(id)) { Changed?.Invoke(); return; }
        string? why = _shelf == Shelf.Guards ? WhyNoGuard(id) : _shelf == Shelf.Spells ? _spells.Count >= LaneSpells.DeckSize ? $"Your side deck is full: {LaneSpells.DeckSize} spells. Take one out first." : null : _monsters.Count >= LaneCards.DeckSize ? $"Your deck is full: {LaneCards.DeckSize} monsters. Take one out first." : null;
        if (why is not null) { Say(why); return; }
        list.Add(id);
        Changed?.Invoke();
    }

    /// <summary>Another deck for this wizard.</summary>
    private void Take(LaneDeck deck, bool back = false)
    {
        _undo = back ? null : Deck;
        Fill(deck);
        Changed?.Invoke();
    }

    internal const string LockedWords = "Beat it once to own it.";
    private void Say(string text) => _said = (text, Kit.Time + 3.5);

    public override void Wheel(int notches) => _page = Math.Clamp(_page - notches, 0, _pages - 1);

    protected override void KeyPressed(CareerKey key)
    {
        switch (key)
        {
            case CareerKey.Back: Closed?.Invoke(); break;
            case CareerKey.Left or CareerKey.Up: Wheel(1); break;
            case CareerKey.Right or CareerKey.Down: Wheel(-1); break;
        }
    }

    protected override void Draw()
    {
        var on = Kit.On;
        // The island of the next match lies behind the page, so it is painted when the match starts.
        if (LaneBoard.Of(Place.Id, Kit.W, Kit.Scale) is { } board)
        {
            on.Photo(board, 0, 0, Math.Ceiling(Kit.W), Kit.H);
            PaperLook.Box(on, -10, -10, Kit.W + 20, Kit.H + 20, 2, "#1a0c2a80");
        }
        else PageLook.DeskOf(on, Kit.W, Kit.H);
        Kit.Heading("Monster Duels", 48, 34, 50);
        Kit.Button("LaneBack", "Back", Kit.W - 214, 34, 176, 60, () => Closed?.Invoke(), colour: PaperLook.Purple);
        Kit.Button("LaneSettings", "Settings", Kit.W - 420, 34, 192, 60, () => SettingsWanted?.Invoke(), colour: PaperLook.Blue);
        Kit.Button("LaneStarter", "Starter deck", 462, 36, 152, 54, () => Take(LaneDeck.Starter(_school)), colour: PaperLook.Blue);
        Kit.Button("LaneSurprise", "Surprise me", 622, 36, 152, 54, () => Take(LaneDeck.Random(_pack, ++_seed, owns: Owns) with { TeamGuard = LaneDeck.RandomGuard(_pack, _seed) }), colour: PaperLook.Blue);
        Kit.Button("LaneClear", "Clear", 782, 36, 100, 54, () => Take(new LaneDeck(_school, [], []) { Spells = [], TeamGuard = "" }), colour: PaperLook.Purple);
        if (_undo is { } before) Kit.Button("LaneUndo", "Undo", 890, 36, 108, 54, () => Take(before, back: true), colour: PaperLook.Green);
        Mine(36, 116, 640, 944);
        Shelves(700, 116, Kit.W - 736, 944);
        About();
        if (_said is { } said && said.Until > Kit.Time)
        {
            double wide = Math.Min(Kit.W - 80, on.TextWide(said.Text, 28) + 70);
            PaperLook.Box(on, Kit.W / 2 - wide / 2, 500, wide, 58, 18, "#8a1f1af0", "#ffb09a", 3);
            Kit.Line(said.Text, Kit.W / 2, 538, 28, "#fff8e6", .5, room: wide - 40);
        }
    }

    private (string Id, double From)? _over;
    /// <summary>What the mouse is told about now: the id of its spot (for tests).</summary>
    internal string? Told { get; private set; }
    /// <summary>What the monster, the minion or the wizard under the mouse does, beside it, after a moment.</summary>
    private void About()
    {
        Told = null;
        if (Kit.Over is not { } hot || Of(hot.Id) is not { } told) { _over = null; return; }
        if (_over?.Id != hot.Id) _over = (hot.Id, Kit.Time);
        if (Kit.Time - _over!.Value.From < .2) return;
        Told = hot.Id;
        _look.AboutBeside(told.What, hot.X, hot.Y, hot.W, hot.H, told.Note);
    }

    private (LaneLook.Told What, string? Note)? Of(string spot)
    {
        if (Rest("LaneCard_") is { } card) return (_look.Of(LaneCards.Of(card)), Owns(card) ? null : LockedWords);
        if (Rest("LaneMine_") is { } mine) return int.Parse(mine) is var i && i < _monsters.Count ? (_look.Of(LaneCards.Of(_monsters[i])), null) : null;
        if (Rest("LaneGuard_") is { } guard) return (_look.Of(_look.Minion(guard)), null);
        if (Rest("LaneMyGuard_") is { } own) return int.Parse(own) is var g && g < Chosen.Count ? (_look.Of(_look.Minion(Chosen[g])), null) : null;
        return Rest("LaneSchool_") is { } school ? (_look.OfWizard(school), null) : null;
        string? Rest(string start) => spot.StartsWith(start, StringComparison.Ordinal) ? spot[start.Length..] : null;
    }

    public event Action? SettingsWanted;
    /// <summary>Where the next match is.</summary>
    public Place Place { get; init; } = Places.Square;
    /// <summary>"3 changed by you" when the player has numbers of their own (<see cref="LaneNumbers"/>), else empty.</summary>
    public string OwnNumbers { get; init; } = "";

    private void Mine(double x, double y, double w, double h)
    {
        Kit.Sheet(x, y, w, h, tape: 1);
        // The wizard: seven schools, each with its own ready-made deck.
        Kit.Line("Your wizard", x + 26, y + 38, 26);
        double step = (w - 40) / Palette.SchoolOrder.Count;
        for (int i = 0; i < Palette.SchoolOrder.Count; i++)
        {
            string school = Palette.SchoolOrder[i];
            double cx = x + 20 + step * (i + .5);
            bool chosen = school == _school;
            if (chosen) PaperLook.Box(Kit.On, cx - step / 2 + 2, y + 46, step - 4, 124, 12, PageLook.Tile(Palette.SchoolColour(school), false), PageLook.PosterChosen, 4);
            Kit.Wizard(school, "", cx, y + 144, .6, hop: chosen ? Math.Abs(Math.Sin(Kit.Time * 4)) * 5 : 0);
            Kit.Line(Palette.SchoolName(school), cx, y + 164, 18, align: .5);
            Kit.Spot($"LaneSchool_{school}", cx - step / 2, y + 46, step, 124, () => PickWizard(school), $"{Palette.SchoolName(school)}: {LanePack.WizardHealth(school)} health");
        }

        // The guards.
        Kit.Line("Your minions", x + 26, y + 202, 26);
        int left = LaneCards.GuardPoints - Points;
        foreach (bool teams in new[] { false, true })
        {
            double bx = x + 178 + (teams ? 78 : 0);
            PaperLook.Box(Kit.On, bx, y + 176, 74, 34, 9, teams == Teams ? "#f0a21c" : "#f3e4c4", PaperLook.Ink, 2.6);
            Kit.Line(teams ? "2 v 2" : "1 v 1", bx + 37, y + 200, 20, align: .5);
            Kit.Spot(teams ? "LaneTwo" : "LaneOne", bx, y + 176, 74, 34, () => { Teams = teams; Changed?.Invoke(); }, teams ? "One minion each" : "Up to three minions");
        }
        Kit.Line($"{left} points left, {FirstPips} pips to start", x + w - 26, y + 202, 19, CareerKit.Quiet, 1, room: w - 370);
        double gw = (w - 52 - 28) / 3;
        if (Teams)
            Kit.Words("One minion each.\nUnspent points become pips.", x + 26 + gw + 20, y + 250, w - gw - 72, 23, CareerKit.Quiet);
        for (int i = 0; i < (Teams ? 1 : LaneCards.GuardPlaces); i++)
        {
            double gx = x + 26 + i * (gw + 14), gy = y + 212;
            if (i >= Chosen.Count) { Empty($"LaneNoGuard_{i}", gx, gy, gw, 134, Shelf.Guards, "Pick a minion"); continue; }
            var kind = _look.Minion(Chosen[i]);
            Guard(kind, gx, gy, gw, 134, true, $"LaneMyGuard_{i}", () => { if (Teams) _team = ""; else _guards.Remove(kind.Id); Changed?.Invoke(); });
        }

        // The monsters.
        Kit.Line("Your monsters", x + 26, y + 378, 26);
        Kit.Line($"{_monsters.Count} of {LaneCards.DeckSize}", x + w - 26, y + 378, 22, CareerKit.Quiet, 1);
        double k = .74, cw = LaneLook.CardW * k, ch = LaneLook.CardH * k, gap = (w - 52 - 4 * cw) / 3;
        for (int i = 0; i < LaneCards.DeckSize; i++)
        {
            double cx = x + 26 + i % 4 * (cw + gap), cy = y + 388 + i / 4 * (ch + 8);
            if (i >= _monsters.Count) { Empty($"LaneNoMonster_{i}", cx, cy, cw, ch, Shelf.Monsters, "Pick a monster"); continue; }
            string id = _monsters[i];
            _look.Card(LaneCards.Of(id), cx, cy, k, lift: Kit.IsOver(cx, cy, cw, ch) ? 5 : 0);
            Kit.Spot($"LaneMine_{i}", cx, cy, cw, ch, () => { _monsters.Remove(id); Changed?.Invoke(); }, "Take it out");
        }

        // The side spells.
        Kit.Line("Your side spells", x + 26, y + 678, 26);
        Kit.Line($"{_spells.Count} of {LaneSpells.DeckSize}", x + w - 26, y + 678, 22, CareerKit.Quiet, 1);
        double sw = (w - 52 - 20) / 3;
        for (int i = 0; i < LaneSpells.DeckSize; i++)
        {
            double sx = x + 26 + i % 3 * (sw + 10), sy = y + 688 + i / 3 * 66;
            if (i >= _spells.Count) { Empty($"LaneNoSpell_{i}", sx, sy, sw, 60, Shelf.Spells, "Pick a spell"); continue; }
            string id = _spells[i];
            var spell = LaneSpells.Of(id);
            var card = _look.SideSpell(id);
            string colour = Palette.SchoolColour(card.SchoolId);
            Kit.Sheet(sx, sy, sw, 60, PageLook.Tile(colour, false), edge: spell.Harms ? "#c0392b" : "#2f9a4a", lift: Kit.IsOver(sx, sy, sw, 60) ? 8 : 3);
            Kit.On.Piece(id, colour, sx + 8, sy + 9, .56, new Placed());
            _look.Cost(spell.Cost, sx + 14, sy + 14, 13);
            Kit.Line(card.Name, sx + 80, sy + 27, 17, room: sw - 88);
            Kit.SignLine(LaneWords.Signs(card), sx + 80, sy + 49, 18, room: sw - 88);
            Kit.Spot($"LaneMySpell_{i}", sx, sy, sw, 60, () => { _spells.Remove(id); Changed?.Invoke(); }, "Take it out");
        }

        double by = y + 748;
        if (!ForLobby) Kit.Line("Computer", x + 26, by + 106, 22);
        for (int i = 0; i < (ForLobby ? 0 : 3); i++)
        {
            var one = (Difficulty)i;
            Choice($"LaneLevel_{one}", one.ToString(), x + 26 + i * 104, by + 118, 98, 56, one == Difficulty, () => { Difficulty = one; Changed?.Invoke(); });
        }
        Kit.Button("LaneFight", ForLobby ? "Done" : "Fight", x + 356, by + 90, w - 382, 86, () => FightWanted?.Invoke(), Deck.WhyNot(_pack));
        if (Deck.WhyNot(_pack) is { } why) Kit.Line(why, x + w - 26, by + 84, 16, CareerKit.Bad, 1, room: w - 200);
    }

    private void Empty(string id, double x, double y, double w, double h, Shelf shelf, string words)
    {
        PaperLook.Box(Kit.On, x + 3, y + 3, w - 6, h - 6, 12, "#2a123014", "#2a123066", 3);
        Kit.Words(words, x + 10, y + h / 2 - 22, w - 20, 19, CareerKit.Quiet, .5);
        Kit.Spot(id, x, y, w, h, () => Show(shelf));
    }

    internal void Show(Shelf shelf)
    {
        if (_shelf == shelf) return;
        (_shelf, _page) = (shelf, 0);
    }

    private void Guard(MinionKind kind, double x, double y, double w, double h, bool mine, string id, Action click)
    {
        bool over = Kit.IsOver(x, y, w, h), chosen = !mine && Chosen.Contains(kind.Id);
        Kit.Sheet(x, y, w, h, PageLook.Tile(Palette.SchoolColour(kind.SchoolId), false), edge: chosen ? PageLook.PosterChosen : null, lift: over ? 9 : 4);
        Kit.Creature(kind.Id, kind.SchoolId, x + 42, y + h - 12, .76, left: false);
        double left = x + 86, room = w - 94;
        double at = y + 12;
        double size = Math.Min(17, 17 * room / kind.Name.Split(' ').Max(one => Kit.On.TextWide(one, 17)));       // the longest word fits
        at += Kit.Words(kind.Name, left, at, room, size);
        Kit.SignLine($"{LanePack.GuardHealth(kind)}\u00a0{{heal}}", left, at + 18, 19, room: room);
        var type = LaneMinions.Of(kind.Id).Kind;
        _look.Kind(type, left + 11, at + 34, .58);
        Kit.Line(LaneLook.KindName(type), left + 27, at + 40, 17, type == LaneKind.Attack ? CareerKit.Bad : CareerKit.Good, room: room - 27);
        _look.Cost(LaneCards.GuardCost(kind), x + 20, y + 20, 16);
        Kit.Spot(id, x, y, w, h, click, mine ? "Take it out" : kind.Name);
    }

    /// <summary>One of several to pick from, orange when it is the one (the painted buttons looked nearly the same picked or not).</summary>
    private void Choice(string id, string words, double x, double y, double w, double h, bool on, Action pick)
    {
        PaperLook.Box(Kit.On, x, y, w, h, 11, on ? "#f0a21c" : "#f3e4c4", PaperLook.Ink, on ? 4 : 2.6);
        Kit.Line(words, x + w / 2, y + h / 2 + 8, 24, align: .5, room: w - 12);
        Kit.Spot(id, x, y, w, h, pick);
    }

    private void Shelves(double x, double y, double w, double h)
    {
        Kit.Sheet(x, y, w, h, PaperLook.Pale, tape: 2);
        foreach (var (shelf, i) in new[] { (Shelf.Monsters, 0), (Shelf.Guards, 1), (Shelf.Spells, 2) })
            Choice($"LaneShelf_{shelf}", shelf == Shelf.Spells ? "Side spells" : shelf == Shelf.Guards ? "Minions" : "Monsters", x + 24 + i * 156, y + 26, 148, 60, shelf == _shelf, () => Show(shelf));
        if (_shelf == Shelf.Monsters)
        {
            // Only those of one cost.
            double cx = x + 500;
            Kit.Line("Cost", cx, y + 64, 22);
            foreach (int? cost in new int?[] { null, 1, 2, 3, 4, 5, 6, 7, 8, 9 })
            {
                double bw = cost is null ? 54 : 38, bx = cost is null ? cx + 52 : cx + 70 + cost.Value * 42;
                if (bx + bw > x + w - 14) break;
                bool on = cost == _cost;
                PaperLook.Box(Kit.On, bx, y + 34, bw, 44, 10, on ? "#f0a21c" : "#f3e4c4", PaperLook.Ink, 2.6);
                Kit.Line(cost?.ToString() ?? "All", bx + bw / 2, y + 64, 22, align: .5);
                Kit.Spot($"LaneCost_{cost?.ToString() ?? "all"}", bx, y + 34, bw, 44, () => (_cost, _page) = (cost, 0));
            }
            Types(LaneKinds.InOrder, _kind, "LaneKind", kind => (_kind, _page) = (kind, 0));
        }
        else
        {
            if (_shelf == Shelf.Guards && !Teams && !ForLobby)
            {
                Kit.Button("LaneSaved", Saved ? "On" : "Off", x + 500, y + 33, 96, 46, () => { Saved = !Saved; Changed?.Invoke(); }, colour: Saved ? PaperLook.Green : PaperLook.Purple);
                Kit.Line("Unspent points become pips", x + 610, y + 64, 21, room: w - 636);
            }
            else Kit.Words(_shelf == Shelf.Guards ? "They protect your wizard." : "Throw them at a duel. They land next round.", x + 500, y + 46, w - 526, 23, CareerKit.Quiet);
            if (_shelf == Shelf.Guards) Types(s_guardKinds, _guardKind, "LaneGuardKind", kind => (_guardKind, _page) = (kind, 0));
        }

        double top = y + (_shelf == Shelf.Spells ? 108 : 154), foot = y + h - 78;
        if (_shelf == Shelf.Monsters)
        {
            double k = .94, cw = LaneLook.CardW * k, ch = LaneLook.CardH * k;
            var all = LaneCards.All.Where(c => (_cost is null || c.Cost == _cost) && (_kind is null || c.Kind == _kind)).ToArray();
            Grid(all.Length, cw, ch, 12, (i, gx, gy) =>
            {
                var card = all[i];
                bool have = _monsters.Contains(card.Id), mine = have || Owns(card.Id);
                _look.Card(card, gx, gy, k, dim: !mine, chosen: have, lift: Kit.IsOver(gx, gy, cw, ch) ? 5 : 0);
                if (have) Tick(gx + cw - 16, gy + ch * .3);
                if (!mine) _look.Lock(gx + cw - 26, gy + ch * .42, .8);
                Kit.Spot($"LaneCard_{card.Id}", gx, gy, cw, ch, () => Toggle(card.Id), have ? "Take it out" : mine ? "Put it into your deck" : LockedWords);
            });
        }
        else if (_shelf == Shelf.Spells)
        {
            // One row for each type (user, 2026-12-30: "organize the side spells by type"), as many as fit; on a narrow page a long row goes on in the next line.
            const double gap = 10;
            double name = w > 900 ? 128 : 0, head = name > 0 ? 0 : 26, k = name > 0 ? Math.Min(.88, ((foot - top + gap) / 5 - gap) / LaneLook.CardH) : .8, cw = LaneLook.CardW * k, ch = LaneLook.CardH * k;
            int across = Math.Max(1, (int)((w - 48 - name + gap) / (cw + gap)));
            var pages = new List<List<(LaneSpellType Type, LaneSpell[] Row, bool First)>> { new() };
            double used = 0;
            foreach (var type in Enum.GetValues<LaneSpellType>())
            {
                bool first = true;
                foreach (var row in LaneSpells.In(type).Chunk(across))
                {
                    double high = ch + gap + (first ? head : 0);
                    if (used + high > foot - top + gap + .5) { pages.Add(new()); used = 0; }
                    pages[^1].Add((type, row, first));
                    (used, first) = (used + high, false);
                }
            }
            _pages = pages.Count;
            _page = Math.Clamp(_page, 0, _pages - 1);
            double gy = top;
            foreach (var (type, row, first) in pages[_page])
            {
                if (first && head > 0) { Kit.Line(type.ToString(), x + 24, gy + 20, 22); gy += head; }
                else if (first) Kit.Line(type.ToString(), x + 24, gy + ch / 2 + 8, 26, room: name - 12);
                for (int i = 0; i < row.Length; i++)
                {
                    var spell = row[i];
                    double gx = x + 24 + name + i * (cw + gap), ty = gy;
                    bool have = _spells.Contains(spell.Id);
                    _look.SideCard(spell, gx, ty, k, chosen: have, lift: Kit.IsOver(gx, ty, cw, ch) ? 5 : 0);
                    if (have) Tick(gx + cw - 18, ty + 58 * k);
                    Kit.Spot($"LaneSpell_{spell.Id}", gx, ty, cw, ch, () => Toggle(spell.Id), have ? "Take it out" : "Put it into your side deck");
                }
                gy += ch + gap;
            }
        }
        else
        {
            var all = _guardKind is { } only ? _allGuards.Where(m => LaneMinions.Of(m.Id).Kind == only).ToArray() : _allGuards;
            Grid(all.Length, 206, 134, 12, (i, gx, gy) => Guard(all[i], gx, gy, 206, 134, false, $"LaneGuard_{all[i].Id}", () => Toggle(all[i].Id)));
        }

        Kit.Button("LaneLess", "Before", x + 24, foot + 12, 150, 52, () => Wheel(1), _page > 0 ? null : "This is the first page.");
        int owned = LaneCards.All.Count(c => Owns(c.Id));
        Kit.Line($"Page {_page + 1} of {_pages}" + (_shelf == Shelf.Monsters && owned < LaneCards.All.Count ? $", {owned} of {LaneCards.All.Count} monsters are yours" : "") + (_shelf != Shelf.Spells && OwnNumbers.Length > 0 ? $", {OwnNumbers}" : ""), x + w / 2, foot + 46, 23, align: .5, room: w - 380);
        Kit.Button("LaneMore", "More", x + w - 174, foot + 12, 150, 52, () => Wheel(-1), _page < _pages - 1 ? null : "This is the last page.");

        // A button for every type, and one for all of them.
        void Types(IReadOnlyList<LaneKind> kinds, LaneKind? picked, string id, Action<LaneKind?> pick)
        {
            double tw = Math.Min(160, (w - 48 - 6 * 8) / 7);
            for (int i = -1; i < kinds.Count; i++)
            {
                LaneKind? kind = i < 0 ? null : kinds[i];
                double bx = x + 24 + (i + 1) * (tw + 8);
                PaperLook.Box(Kit.On, bx, y + 98, tw, 44, 10, kind == picked ? "#f0a21c" : "#f3e4c4", PaperLook.Ink, 2.6);
                if (kind is { } one) _look.Kind(one, bx + 26, y + 120, .84);
                Kit.Line(kind is { } named ? LaneLook.KindName(named) : "All types", bx + (kind is null ? tw / 2 : 48), y + 128, 21, align: kind is null ? .5 : 0, room: tw - (kind is null ? 12 : 54));
                Kit.Spot($"{id}_{kind?.ToString() ?? "all"}", bx, y + 98, tw, 44, () => pick(kind), kind is { } said ? LaneLook.KindDoes(said) : null);
            }
        }

        void Grid(int many, double cw, double ch, double gap, Action<int, double, double> draw)
        {
            int across = Math.Max(1, (int)((w - 48 + gap) / (cw + gap))), down = Math.Max(1, (int)((foot - top + gap) / (ch + gap))), on = across * down;
            double wide = across * cw + (across - 1) * gap, left = x + (w - wide) / 2;
            _pages = Math.Max(1, (many + on - 1) / on);
            _page = Math.Clamp(_page, 0, _pages - 1);
            for (int i = _page * on; i < Math.Min(many, (_page + 1) * on); i++) draw(i, left + (i % on) % across * (cw + gap), top + (i % on) / across * (ch + gap));
        }
    }

    /// <summary>It is in the deck: a small tick, so that the drawing stays free.</summary>
    private void Tick(double x, double y)
    {
        Kit.On.Push(x, y, 1);
        Kit.On.Shape(LaneLook.Oval(15, 15), "#3f9a4a", "#2a1230", 3);
        Kit.On.Shape("M-7 0 L-2 6 L8 -6", null, "#fff8e6", 4);
        Kit.On.Pop();
    }
}
