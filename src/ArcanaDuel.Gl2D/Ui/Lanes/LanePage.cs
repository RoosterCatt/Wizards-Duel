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
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A match of Monster Lanes on the screen (user, 2026-12-29): the board tilted from above, my hand below. It decides nothing: <see cref="LaneMatch"/> does, and this page never shows what a duel will bring.</summary>
internal sealed partial class LanePage : CareerPage
{
    private readonly LaneLook _look;
    private readonly LaneComputer[] _computers = [];
    private string _against;
    /// <summary>The badges of both sides, and the one that hangs under who I play against.</summary>
    private readonly string?[] _badges = [null, null];
    private const string BadgeInk = "#5a34a8";
    private readonly Dictionary<int, (double X, double Y, double Size)> _shown = new();
    private readonly Dictionary<int, int> _before = new();                 // where a monster was a step ago
    private readonly List<Gone> _gone = new();
    private readonly List<Number> _numbers = new();
    private readonly Dictionary<int, int> _landed = new();                 // of each duel: the spells of this round that are over
    private double _rest;
    private int? _picked, _grabbed;
    private (string Text, double Until, bool Bad)? _said;
    private double _overtime = double.NegativeInfinity;
    private bool _menu;

    private sealed record Gone(string Card, int Side, double X, double Y, double Size, double From);
    private sealed record Number(string Text, bool Heals, double X, double Y, double From);

    public LanePage(ContentPack lanePack, LaneDeck mine, LaneDeck theirs, Difficulty difficulty, int seed, Place? place = null) : this(lanePack, [mine, theirs], difficulty, seed, place) { }

    /// <summary>Alone against the computer: my deck first. Of four, the third one plays with me (user, 2026-12-29: "if there aren't 4 players, computer will fill in").</summary>
    /// <param name="saved">One against one: guard points that were not spent are pips.</param>
    public LanePage(ContentPack lanePack, IReadOnlyList<LaneDeck> decks, Difficulty difficulty, int seed, Place? place = null, bool saved = false)
    {
        Match = new LaneMatch(lanePack, decks, seed, saved: saved);
        _names = ["You", "The enemy", "Your partner", "The other enemy"];
        // A partner always does its best.
        _computers = Enumerable.Range(1, decks.Count - 1).Select(p => new LaneComputer(p, p == 2 && difficulty == Difficulty.Easy ? Difficulty.Medium : difficulty, unchecked(seed + p * 7))).ToArray();
        _against = $"Computer: {difficulty}";
        Place = place ?? Places.For(seed);
        _look = new LaneLook(Kit, lanePack, Place);
        Next = After(Place, seed);
        Say($"{Place.Name}: pick a card, then a lane.", 6);
    }

    /// <summary>A match with friends: it goes on at the host, and this page follows it (<see cref="LaneFollow"/>). My own end is always the near one. <paramref name="player"/> null: I watch.</summary>
    public LanePage(ContentPack lanePack, LaneFollow follow, LaneStart start, int? player)
    {
        (_follow, Match, _me, Watches, _names) = (follow, follow.Match, player ?? 0, player is null, start.Seats.Select(s => s.Name).ToArray());
        if (!Match.IsTeams) _badges = start.Seats.Select(s => s.Badge).ToArray();        // four names have no room for them
        _against = Watches ? "You watch" : Match.IsTeams ? $"With {_names[_me ^ 2]}" : $"Against {_names[1 - _me]}";
        Place = Places.All.FirstOrDefault(p => p.Id == start.Place) ?? Places.For(start.Seed);
        _look = new LaneLook(Kit, lanePack, Place);
        Next = Place;
        Say(Watches ? $"{Place.Name}: {TeamName(0)} against {TeamName(1)}" : $"{Place.Name}: pick a card, then a lane.", 6);
    }

    internal static Place After(Place place, int seed) => Places.All[(Enumerable.Range(0, Places.All.Count).First(i => Places.All[i] == place) + 1 + (int)((uint)seed % (uint)(Places.All.Count - 1))) % Places.All.Count];

    // ---- with friends
    private readonly LaneFollow? _follow;
    private readonly int _me;
    private readonly string[] _names;
    /// <summary>The side I play on, or look from.</summary>
    private int Mine => LaneMatch.SideOf(_me);
    private string TeamName(int side) => Match.IsTeams ? $"{_names[side]} and {_names[side + 2]}" : _names[side];
    private string? _ended;                                                 // it ended before its time: why
    private (string Name, double Until, bool Computer)? _away;
    private (int Hand, string Card, int Lane, double Until)? _sent;                   // a card on its way to the host
    private double _still;                                                  // the seconds since the host was heard last
    private bool _over;

    /// <summary>I play nothing, I only see it.</summary>
    public bool Watches { get; private set; }
    internal bool IsOnline => _follow is not null;
    internal LaneFollow? Following => _follow;
    /// <summary>With friends: a card for the host (its id, its place in the hand, the lane), and that I give up. A side spell: the duel in place of the lane, and at whom.</summary>
    public event Action<string, int, int, int>? PlayWanted;
    public event Action? GiveUpWanted;

    /// <summary>The side as it is seen: 0 = the near one, 1 = the far one.</summary>
    private int Seen(int side) => side ^ Mine;
    /// <summary>A place in a lane as it is seen: 0 = at my end, 1 = at the other.</summary>
    private double Along(double at) => Mine == 0 ? at / LaneRules.Length : 1 - at / LaneRules.Length;
    /// <summary>The whole side, in a few words.</summary>
    private string Whose(int side) => Watches ? $"{TeamName(side)}'s" : side == Mine ? "Your" : "The enemy's";
    /// <summary>What belongs to this player.</summary>
    private string Of(int player) => !Watches && player == _me ? "Your" : !Watches && !IsOnline && !Match.IsTeams ? "The enemy's" : $"{_names[player]}'s";

    /// <summary>Somebody's line is lost, the computer plays for them, or they are back.</summary>
    public void Hear(LaneAway away)
    {
        _away = away.Seconds > 0 ? (away.Name, Kit.Time + away.Seconds, false) : _away?.Name == away.Name ? null : _away;
        if (away.Left) _names[away.Player] = "Computer";
        if (away.Left && away.Player == _me && !Watches)
        {
            // I gave up beside a friend: the match goes on without me, and the menu lets me go.
            (Watches, _against, _picked, _grabbed, _sent) = (true, "You watch", null, null, null);
            Say("The computer plays on for you.", 5);
            return;
        }
        if (away.Seconds == 0) Say(away.Left ? $"{away.Name} has left. The computer takes over." : away.Computer ? $"The computer plays for {away.Name}." : $"{away.Name} is back.", 5);
    }

    /// <summary>The match ended before its time.</summary>
    public void EndNow(string why) => _ended ??= why;
    internal bool IsOver => _ended is not null || Match.Result is not null;

    /// <summary>Goes the steps the host has gone: a little faster when it is behind, and at once when it is far behind.</summary>
    private void Follow(double seconds)
    {
        var follow = _follow!;
        int behind = follow.Behind;
        _still = behind > 0 ? 0 : _still + seconds;
        int rate = Rate;
        if (behind > 3 * LaneRules.StepsPerSecond * rate)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 8 && follow.Behind > 2 * rate && follow.Step()) { }
            (_rest, _still) = (0, 0);
            _before.Clear();
            return;
        }
        _rest = Math.Min(_rest + seconds * LaneRules.StepsPerSecond * rate * (behind <= rate ? .94 : behind <= 3 * rate ? 1.03 : 1.3), 4 * rate);
        while (_rest >= 1 && Match.Result is null) if (!Step(follow.Step)) break;
        if (Match.Result is { } result && !_over) Finish(result);
    }

    private void Finish(int winner)
    {
        (_over, _picked, _grabbed, _away) = (true, null, null, null);
        Sound?.Invoke(winner is not (0 or 1) ? Sfx.Drawn : winner == Mine || Watches ? Sfx.Won : Sfx.Lost, null);
    }

    public LaneMatch Match { get; }
    /// <summary>The island it is on.</summary>
    public Place Place { get; }
    /// <summary>Another island, for the next match.</summary>
    public Place Next { get; }
    /// <summary>The settings lie over the page, or its own menu: alone, everything stands still.</summary>
    public bool Covered { get; set; }
    internal bool Stands => !IsOnline && Busy;
    private bool Busy => Covered || _menu;
    internal int? Picked => _picked;
    internal string? Said => _said?.Text;

    public event Action? AgainWanted, DeckWanted, Left, SettingsWanted;
    public event Action<Sfx, string?>? Sound;

    // ---- time

    public override bool Tick(double seconds)
    {
        if (Stands) return base.Tick(0);
        base.Tick(seconds);
        if (IsOnline) Follow(_ended is null ? seconds : 0);
        else
        {
            _rest = Math.Min(_rest + seconds * LaneRules.StepsPerSecond * Rate, 4 * Rate);
            while (_rest >= 1 && Match.Result is null)
            {
                if (!Step(Match.Step)) break;
                foreach (var computer in _computers) computer.Think(Match);
            }
        }
        // The card that was sent is on the board, or the host said no.
        if (_sent is { } gone && (gone.Until < Kit.Time || Match.Side(_me).CardAt(gone.Hand) != gone.Card)) _sent = null;
        else if (_sent is { } on && Match.WhyNot(_me, on.Hand, on.Lane) is { } not)
        {
            // It can not come down any more: the duel is over, or the lane is full.
            _sent = null;
            Say(not, 2.5, bad: true);
        }
        MakeRoom(seconds);
        Healed();
        foreach (var f in Match.Fights) Land(f);
        foreach (var m in Match.Monsters) Move(m, seconds);
        _gone.RemoveAll(g => Kit.Time - g.From > .9);
        _numbers.RemoveAll(n => Kit.Time - n.From > 1.1);
        _near.RemoveAll(n => Kit.Time - n.From > 1.1);
        if (Zoomed is { } close && (IsOver || Match.Fights.All(f => f.Id != close))) Zoomed = null;
        foreach (int id in _shown.Keys.Where(id => Match.Monster(id) is null).ToArray()) _shown.Remove(id);
        foreach (int id in _landed.Keys.Where(id => Match.Fights.All(f => f.Id != id)).ToArray()) _landed.Remove(id);
        return true;
    }

    /// <summary>One step of the match, and what is to be heard of it. False: it can not go on yet (a duel is not worked out, or the host is not there yet).</summary>
    private bool Step(Func<bool> step)
    {
        var were = Match.Monsters.Select(m => (m.Id, m.At)).ToArray();
        if (!step()) { _rest = 1; return false; }
        _before.Clear();
        foreach (var (id, at) in were) _before[id] = at;
        _rest--;
        foreach (var news in Match.News) Hear(news);
        return true;
    }

    private string Wizards(int side) => Match.Team(side).Count(p => p.Wizard.Health > 0) > 1 ? "wizards" : "wizard";

    private void Say(string text, double seconds = 3, bool bad = false) => _said = (text, Kit.Time + seconds, bad);

    private void Hear(LaneNews news)
    {
        switch (news.Kind)
        {
            case LaneNewsKind.Came: Sound?.Invoke(Seen(news.Side) == 0 ? Sfx.CardThrown : Sfx.MinionCame, null); break;
            case LaneNewsKind.Met: Sound?.Invoke(Sfx.DuelStart, null); break;
            case LaneNewsKind.RoundBegan: _landed[news.Fight] = 0; break;
            case LaneNewsKind.Thrown: Sound?.Invoke(Sfx.CardThrown, null); break;
            case LaneNewsKind.GuardHealed: _healed = true; Sound?.Invoke(Sfx.Heal, null); break;
            case LaneNewsKind.PipsBack when news.Who == _me && !Watches: Say("That duel was over first: your pips are back.", 3); break;
            case LaneNewsKind.Fell: Sound?.Invoke(Sfx.Defeated, null); break;
            case LaneNewsKind.GuardFell: Sound?.Invoke(Sfx.MinionLeft, null); break;
            case LaneNewsKind.Passes when !Watches && Match.Monster(news.Who) is { } past: Say($"{(news.Side == Mine ? "Your" : "An enemy")} monster walks past the duel in the {LaneNames[past.Lane].ToLowerInvariant()}!", 3, bad: news.Side != Mine); break;
            case LaneNewsKind.GuardTired: _healed = true; break;
            case LaneNewsKind.Tired: Say("Everybody gets tired and loses health!", 5, bad: true); Sound?.Invoke(Sfx.Tired, null); break;
            case LaneNewsKind.WizardOpen:
                if (Watches) Say($"{TeamName(news.Side)}: the minions are down!", 4);
                else if (news.Side == Mine) Say($"Your minions are down! Your {Wizards(news.Side)} can be hurt now.", 4, bad: true);
                else Say($"The enemy's minions are down! Hit the {Wizards(news.Side)} now.", 4);
                break;
            case LaneNewsKind.LastMinute: Say("Last minute: pips come twice as fast.", 4); Sound?.Invoke(Sfx.RoundStart, null); break;
            case LaneNewsKind.MoreTime: Say("Overtime! Four times the pips.", 5); _overtime = Kit.Time; Sound?.Invoke(Sfx.Overtime, null); break;
            case LaneNewsKind.Over: Finish(news.Side); break;
        }
        // Whoever fell is off the board already: it was seen here last.
        if (news.Kind == LaneNewsKind.Fell && _shown.TryGetValue(news.Who, out var at) && _cards.Remove(news.Who, out string? card)) _gone.Add(new Gone(card, news.Side, at.X, at.Y, at.Size, Kit.Time));
    }
    private readonly Dictionary<int, string> _cards = new();

    /// <summary>How much of the round of a duel is over, 0 to 1.</summary>
    private double Part(LaneFight f) => Math.Clamp((Match.Now + Math.Min(_rest, 1) - f.Since) / Math.Max(1, f.Ends - f.Since), 0, 1);

    /// <summary>The spells of a round come one after the other; each lands past the middle of its time.</summary>
    private const double Lands = .5;

    private void Land(LaneFight f)
    {
        if (f.Now is not { Casts.Count: > 0 } round) return;
        int done = (int)Math.Floor(Part(f) * round.Casts.Count + (1 - Lands));
        for (int i = _landed.GetValueOrDefault(f.Id); i < Math.Min(done, round.Casts.Count); i++)
        {
            var cast = round.Casts[i];
            var was = i == 0 ? null : round.Casts[i - 1].Health;
            if (cast.Thrower is not null) Sound?.Invoke(!cast.Landed ? Sfx.StunBlocked : SoundOf(LaneSpells.Of(cast.SpellId)), _look.SideSpell(cast.SpellId).SchoolId);
            else Sound?.Invoke(cast.Landed ? Sfx.Impact : Sfx.Fizzle, SchoolOf(f, cast.Who));
            foreach (var (id, now) in cast.Health)
            {
                int change = now - (was?.GetValueOrDefault(id, now) ?? Health(id));
                if (change == 0) continue;
                var (x, y, size) = Where(f, id);
                if (Zoomed == f.Id && Near(f, id) is { } near) _near.Add(new Number(change < 0 ? $"{change}" : $"+{change}", change > 0, near.X, near.Y - 120, Kit.Time));
                _numbers.Add(new Number(change < 0 ? $"{change}" : $"+{change}", change > 0, x, y - (id < 0 ? 84 : Match.Monsters.Any(m => m.Id == id && Seen(m.Side) == 0) ? 50 : 104) * size, Kit.Time));
            }
        }
        _landed[f.Id] = done;
    }

    private static Sfx SoundOf(LaneSpell spell) => spell.Effect switch
    {
        HealEffect => Sfx.Heal, AbsorbEffect => Sfx.Absorb, ShieldEffect => Sfx.Shield, BladeEffect => Sfx.Blade, TrapEffect => Sfx.Trap, WeaknessEffect => Sfx.Weakness, StunEffect => Sfx.Stun, _ => Sfx.Impact,
    };

    /// <summary>The guards and wizards as they were a moment ago: a heal between two duels is seen by that.</summary>
    private readonly Dictionary<int, int> _homes = new();
    private bool _healed;
    private void Healed()
    {
        for (int side = 0; side < 2; side++)
            foreach (var d in Match.Defenders(side))
            {
                if (_homes.TryGetValue(d.Id, out int was) && d.Health != was && _healed && Match.FightAt(side) is null)
                {
                    var (x, y, size) = HomeOf(d.Id);
                    _numbers.Add(new Number(d.Health > was ? $"+{d.Health - was}" : $"{d.Health - was}", d.Health > was, x, y - 84 * size, Kit.Time));
                }
                _homes[d.Id] = d.Health;
            }
        _healed = false;
    }

    private string SchoolOf(LaneFight f, int id)
    {
        if (id > 0) return Match.Monster(id) is { } m ? _look.SchoolOf(m.Card.Id) : "balance";
        var d = Match.Defender(id);
        return d.Minion is { } minion ? _look.Minion(minion).SchoolId : Match.Side(LaneMatch.PlayerOf(id)).Deck.School;
    }

    private int Health(int id) => id > 0 ? Match.Monster(id)?.Health ?? 0 : Match.Defender(id).Health;

    /// <summary>The health that is shown: as after the last spell that has landed, nothing of what is still to come.</summary>
    internal int ShownHealth(LaneFight? f, int id)
    {
        int done = f is null ? 0 : _landed.GetValueOrDefault(f.Id);
        return f?.Now is { } round && done > 0 && done <= round.Casts.Count && round.Casts[done - 1].Health.TryGetValue(id, out int now) ? Math.Max(0, now) : Health(id);
    }

    // ---- where everybody stands

    /// <summary>The height on the screen and the size of every duel in a lane: they slide apart when another one begins.</summary>
    private readonly Dictionary<int, (double Y, double Small)> _middles = new();

    internal (double X, double Y, double Size) Middle(LaneFight f)
    {
        var (y, small) = _middles.TryGetValue(f.Id, out var at) ? at : (_look.At(f.Lane, Along(f.At)).Y, 1);
        var (along, size) = LaneRoom.Depth(y);
        return (_look.At(f.Lane, along).X, y, size * small);
    }

    private void MakeRoom(double seconds)
    {
        double k = 1 - Math.Exp(-seconds * 6);
        for (int lane = 0; lane < LaneRules.Lanes; lane++)
        {
            int l = lane;
            var duels = Match.Fights.Where(f => f.Wizard is null && f.Lane == l).OrderBy(f => Along(f.At)).ThenBy(f => f.Id).ToArray();
            if (duels.Length == 0) continue;
            // The duels of the wizards stand before the lane in the middle.
            var (y, small) = LaneRoom.Spread(duels.Select(f => _look.At(l, Along(f.At)).Y).ToArray(), l == 1 && Match.FightAt(Mine) is not null, l == 1 && Match.FightAt(1 - Mine) is not null);
            for (int i = 0; i < duels.Length; i++)
                _middles[duels[i].Id] = _middles.TryGetValue(duels[i].Id, out var now) ? (now.Y + (y[i] - now.Y) * k, now.Small + (small - now.Small) * k) : (y[i], small);
        }
        foreach (int id in _middles.Keys.Where(id => Match.Fights.All(f => f.Id != id)).ToArray()) _middles.Remove(id);
    }

    private (double X, double Y, double Size) Where(LaneFight f, int id)
    {
        var place = f.Places.FirstOrDefault(p => p.Id == id);
        if (f.Wizard is { } side) return id < 0 ? HomeOf(id) : _look.Attack(Seen(side), place.Place);
        var (x, y, size) = Middle(f);
        var (dx, dy) = LaneLook.Place(place.Place, Seen(place.Side) == 0, size);
        return (x + dx, y + dy, size);
    }

    /// <summary>A defender keeps the same place all match long: the wizards in the middle.</summary>
    private int HomePlace(int id) => Match.Defenders(LaneMatch.SideOf(LaneMatch.PlayerOf(id))).TakeWhile(d => d.Id != id).Count();
    private (double X, double Y, double Size) HomeOf(int id) => _look.Home(Seen(LaneMatch.SideOf(LaneMatch.PlayerOf(id))), HomePlace(id), Match.IsTeams);

    /// <summary>Where a monster stands on the screen (for tests).</summary>
    internal (double X, double Y) SpotOf(LaneMonster m) => (Goal(m).X, Goal(m).Y);

    /// <summary>Where a monster was drawn last: on its way to <see cref="SpotOf"/> when somebody has just joined its duel.</summary>
    internal (double X, double Y) SeenAt(LaneMonster m) => (_shown[m.Id].X, _shown[m.Id].Y);

    private (double X, double Y, double Size) Goal(LaneMonster m)
    {
        if (m.Fight is { } f && m.State == LaneState.Fighting) return Where(f, m.Id);
        double at = _before.TryGetValue(m.Id, out int was) ? was + (m.At - was) * Math.Clamp(_rest, 0, 1) : m.At;
        var (x, y, size) = _look.At(m.Lane, Along(at));
        // Those of one side that are close together walk beside each other, so that each is seen, with its health.
        double Off(LaneMonster o) => Math.Abs(_look.At(o.Lane, Along(o.At)).Y - y);
        var row = Match.Monsters.Where(o => o.Lane == m.Lane && o.Side == m.Side && o.State != LaneState.Fighting && (o.Id == m.Id || Off(o) < 74 * size)).OrderBy(o => o.Id).ToArray();
        if (row.Length > 1) x += (Array.FindIndex(row, o => o.Id == m.Id) - (row.Length - 1) / 2.0) * Math.Min(76, 150.0 / (row.Length - 1)) * size;
        return (x, y, size);
    }

    /// <summary>
    /// How much of a ghost a monster is now, 0 to 1: one that finds no place in a duel walks straight through it and is seen through meanwhile (user, 2026-12-29: "instead of going around, they should become kind of
    /// transparent and move through the duel"). One that will join stays as it is.
    /// </summary>
    internal double Ghost(LaneMonster m)
    {
        if (m.State == LaneState.Fighting || !_shown.TryGetValue(m.Id, out var at)) return 0;
        double most = 0;
        foreach (var f in Match.Fights)
        {
            if (f.Wizard is not null || f.Lane != m.Lane || (!m.HasPassed(f) && f.Places.Count(p => p.Side == m.Side) < LaneRules.Places)) continue;
            var (_, middle, wide) = Middle(f);
            double near = Math.Clamp(2.4 * (1 - Math.Abs(at.Y - middle) / (170 * wide)), 0, 1);
            most = Math.Max(most, near * near * (3 - 2 * near));
        }
        return most;
    }

    private void Move(LaneMonster m, double seconds)
    {
        _cards[m.Id] = m.Card.Id;
        var to = Goal(m);
        if (!_shown.TryGetValue(m.Id, out var now)) { _shown[m.Id] = to; return; }
        double k = 1 - Math.Exp(-seconds * 9);
        _shown[m.Id] = (now.X + (to.X - now.X) * k, now.Y + (to.Y - now.Y) * k, now.Size + (to.Size - now.Size) * k);
    }

    // ---- playing

    internal void Pick(int hand)
    {
        if (Busy || IsOver || Watches || _sent?.Hand == hand) return;
        _picked = _picked == hand ? null : hand;
        if (_said?.Text == PickFirst) _said = null;
        Sound?.Invoke(_picked is null ? Sfx.CardBack : Sfx.CardPicked, null);
    }

    private const string PickFirst = "Pick a card first.";
    /// <summary>A side spell is picked: it goes to a duel, not into a lane.</summary>
    internal bool Throws => _picked >= LaneRules.Hand;

    /// <summary>The duel under this point of the screen, 0 = my own wizard while nobody attacks it, -1 = none.</summary>
    internal int DuelAt(double x, double y)
    {
        foreach (var f in Match.Fights.Where(f => f.Wizard is null).OrderByDescending(f => Middle(f).Y))
        {
            var (mx, my, size) = Middle(f);
            if (Math.Abs(x - mx) < 170 * size && y > my - 130 * size && y < my + 96 * size) return f.Id;
        }
        if (Math.Abs(x - Kit.W / 2) < 350 && y > LaneLook.MyRing - 200 && y < HandTop - 26) return Match.FightAt(Mine)?.Id ?? 0;
        if (Math.Abs(x - Kit.W / 2) < 240 && y < LaneLook.TheirRing + 90 && Match.FightAt(1 - Mine) is { } far) return far.Id;
        return -1;
    }

    /// <summary>Where a side spell goes that is dropped here: the duel (as <see cref="DuelAt"/>) and whoever stands there, 0 = nobody. Over the close-up it is that duel, never what lies behind the sheet.</summary>
    internal (int Fight, int Who) TargetAt(double x, double y)
    {
        if (Near() is { } near)
        {
            foreach (var c in CloseUp(near)) if (ShownHealth(near, c.Id) > 0 && Math.Abs(x - c.X) < 78 && y > c.Y - 160 && y < c.Y + 30) return (near.Id, c.Id);
            return Math.Abs(x - Kit.W / 2) < SheetW / 2 && y is > SheetTop and < SheetTop + SheetH ? (near.Id, 0) : (-1, 0);
        }
        // Who stands in front is drawn last.
        foreach (var m in Match.Monsters.Where(m => m.State == LaneState.Fighting && m.Health > 0 && _shown.ContainsKey(m.Id)).OrderByDescending(m => _shown[m.Id].Y))
        {
            var (mx, my, size) = _shown[m.Id];
            if (Math.Abs(x - mx) < 36 * size && y > my - 90 * size && y < my + 10 * size) return (m.Fight!.Id, m.Id);
        }
        int fight = DuelAt(x, y);
        for (int side = 0; side < 2; side++)
        {
            if (fight != (Match.FightAt(side)?.Id ?? (side == Mine ? 0 : -2))) continue;
            foreach (var d in Match.Defenders(side).Where(d => d.Health > 0))
            {
                var (hx, hy, size) = HomeOf(d.Id);
                if (Math.Abs(x - hx) < 40 * size && y > hy - 90 * size && y < hy + 20 * size) return (fight, d.Id);
            }
        }
        return (fight, 0);
    }

    private void ThrowInto(int lane)
    {
        // Close up there is one duel only.
        if (Near() is { } near) { PlayInto(near.Id); return; }
        var there = Match.Fights.Where(f => f.Lane == lane).MinBy(f => Along(f.At)) ?? (lane == 1 ? Match.FightAt(1 - Mine) : null);
        if (there is null) Say("There is no duel.", 2.5, bad: true); else PlayInto(there.Id);
    }

    /// <summary>The picked card into this lane; a side spell into this duel, at <paramref name="who"/> (0 = whoever needs it most).</summary>
    internal bool PlayInto(int lane, int who = 0)
    {
        if (Busy || IsOver || Watches) return false;
        if (lane < 0) { if (Throws) Say("Throw this at a duel.", 2.5, bad: true); return false; }
        if (_picked is not { } hand) { Say(PickFirst); return false; }
        if ((_sent is not null ? "One moment." : Match.WhyNot(_me, hand, lane)) is { } why) { Say(why, 2.5, bad: true); return false; }
        if (IsOnline)
        {
            string card = Match.Side(_me).CardAt(hand)!;
            _sent = (hand, card, lane, Kit.Time + 2);
            PlayWanted?.Invoke(card, hand, lane, who);
        }
        else Match.Play(0, hand, lane, who);
        _picked = null;
        return true;
    }

    protected override void KeyPressed(CareerKey key)
    {
        switch (key)
        {
            case CareerKey.Back:
                if (IsOver) { Left?.Invoke(); break; }
                if (_picked is not null) _picked = null; else if (Zoomed is not null && !_menu) Zoomed = null; else _menu = !_menu;
                break;
            case CareerKey.Down when Throws && Near() is null: PlayInto(Match.FightAt(Mine)?.Id ?? 0); break;
            case CareerKey.Left or CareerKey.Up or CareerKey.Right or CareerKey.Down when Throws: ThrowInto(key == CareerKey.Left ? 0 : key == CareerKey.Right ? 2 : 1); break;
            case CareerKey.Left when _picked is not null: PlayInto(0); break;
            case CareerKey.Up or CareerKey.Down when _picked is not null: PlayInto(1); break;
            case CareerKey.Right when _picked is not null: PlayInto(2); break;
        }
    }

    // ---- the picture

    protected override void Draw()
    {
        var on = Kit.On;
        _look.Warm(Enumerable.Range(0, Match.Players).Select(p => Match.Side(p).Deck).ToArray());
        PageLook.DeskOf(on, Kit.W, Kit.H, "#25323f");
        // A card is dragged: it was pressed and the mouse has left the hand.
        if (Kit.Down && _grabbed is null && !Busy && !Watches && !IsOver && Kit.MouseY >= HandTop)
            for (int i = 0; i < LaneRules.WholeHand; i++) if (Kit.IsOver(HandX(i), HandTop, LaneLook.CardW * HandK(i), LaneLook.CardH * HandK(i))) _grabbed = i;
        bool drags = _grabbed is not null && Kit.MouseY < HandTop - 10;
        if (drags) _picked = _grabbed;
        var (aim, whom) = Throws ? TargetAt(Kit.MouseX, Kit.MouseY) : (-1, 0);
        int over = Throws ? aim : _look.LaneAt(Kit.MouseX, Kit.MouseY);
        if (!Kit.Down && _grabbed is not null)
        {
            _grabbed = null;
            if (drags && !PlayInto(over, whom)) _picked = null;
            drags = false;
        }

        _look.Ground(l => _picked is { } p && !Throws && Match.WhyNot(_me, p, l) is null, _picked is null || Throws ? -1 : over);
        if (Throws && !IsOver && !Busy) Kit.Spot("Board", 0, 0, Kit.W, HandTop - 30, () => PlayInto(DuelAt(Kit.MouseX, Kit.MouseY)));
        else if (!IsOver && !Busy && !Watches)
            for (int l = 0; l < 3; l++)
            {
                int lane = l;
                var (x, _, size) = _look.At(l, .5);
                Kit.Spot($"Lane_{l}", x - LaneLook.LaneWide * size / 2.7, LaneLook.Far, LaneLook.LaneWide * size / 1.35, LaneLook.Near - LaneLook.Far, () => PlayInto(_look.LaneAt(Kit.MouseX, Kit.MouseY) is >= 0 and var at ? at : lane));
            }

        _look.HomeRing(1);
        _look.HomeRing(0);
        if (Throws) Aims(over);
        Home(1 - Mine);
        foreach (var f in Match.Fights) Under(f);
        var tips = new List<(double Y, Action Draw)>();
        foreach (var m in Match.Monsters) tips.Add((_shown.GetValueOrDefault(m.Id).Y, () => Monster(m)));
        foreach (var g in _gone) tips.Add((g.Y, () => Fallen(g)));
        foreach (var (_, draw) in tips.OrderBy(t => t.Y)) draw();
        foreach (var m in Match.Monsters) Bar(m);                       // after all figures: in a full duel one hid the bar of another
        Home(Mine);
        foreach (var f in Match.Fights) Over(f);
        foreach (var n in _numbers)
        {
            double t = (Kit.Time - n.From) / 1.1;
            on.Push(n.X, n.Y - 46 * t, 1, 0, Math.Min(1, 2.2 - 2.2 * t));
            _look.Flying(n.Text, 0, 0, n.Heals);
            on.Pop();
        }

        DrawZoom();
        if (Watches) Audience(); else Hand(drags);
        Clock();
        Waiting();
        // Large and in the middle: nobody misses it.
        if (Kit.Time - _overtime is >= 0 and < 2.6 and var since && Near() is null)
        {
            double pop = Math.Min(1, since * 5);
            on.Push(Kit.W / 2, 400, 1.2 - .2 * pop, 0, Math.Min(pop, (2.6 - since) * 2));
            Kit.Heading("Overtime!", 0, -60, 110, .5);
            on.Pop();
        }
        if (_said is { } said && said.Until > Kit.Time)
        {
            double wide = Math.Min(Kit.W - 80, on.TextWide(said.Text, 30) + 70);
            PaperLook.Box(on, Kit.W / 2 - wide / 2, 462, wide, 58, 18, said.Bad ? "#8a1f1ae6" : "#2a1230e0", said.Bad ? "#ffb09a" : "#ffe27a", 3);
            Kit.Line(said.Text, Kit.W / 2, 501, 30, "#fff8e6", .5, room: wide - 40);
        }
        if (drags && _grabbed >= LaneRules.Hand) _look.SideCard(Match.Side(_me).Spells[_grabbed.Value - LaneRules.Hand], Kit.MouseX - 60, Kit.MouseY - 60, .72, chosen: true);
        else if (drags) _look.Card(Match.Side(_me).Hand[_grabbed!.Value], Kit.MouseX - 60, Kit.MouseY - 60, .72, chosen: true);
        Tip();
        AboutHand(drags);
        if (_menu) Menu();
        else if (IsOver) End();
    }

    /// <summary>Where the picked side spell can go: these glow, the one under the mouse more.</summary>
    private void Aims(int over)
    {
        double beat = .5 + .25 * Math.Sin(Kit.Time * 5);
        foreach (var f in Match.Fights.Where(f => Match.WhyNot(_me, _picked!.Value, f.Id) is null))
        {
            var (x, y, rx, ry) = f.Wizard is { } side ? Ring(Seen(side)) : Middle(f) is var (mx, my, size) ? (mx, my + 4 * size, 174 * size, 80 * size) : default;
            Aim(x, y, rx, ry, over == f.Id);
        }
        if (Match.WhyNot(_me, _picked!.Value, 0) is null) { var (x, y, rx, ry) = Ring(0); Aim(x, y, rx, ry, over == 0); }

        (double, double, double, double) Ring(int seen) => seen == 0 ? (Kit.W / 2 - 22, LaneLook.MyRing, 344, 114) : (Kit.W / 2 - 12, LaneLook.TheirRing, 232, 72);
        void Aim(double x, double y, double rx, double ry, bool now)
        {
            Kit.On.Push(x, y, 1, 0, now ? 1 : beat);
            Kit.On.Shape(LaneLook.Oval(rx, ry), "#ffe27a33", "#ffe27a", 7);
            Kit.On.Pop();
        }
    }

    /// <summary>A wizard with its guards.</summary>
    private void Home(int side)
    {
        var on = Kit.On;
        int seen = Seen(side);
        var fight = Match.FightAt(side);
        var all = Match.Defenders(side).ToArray();
        bool open = all.All(g => g.Minion is null || ShownHealth(fight, g.Id) == 0);
        foreach (var d in all.Reverse())                                // the wizards in front
        {
            var (x, y, size) = HomeOf(d.Id);
            int player = LaneMatch.PlayerOf(d.Id);
            int health = ShownHealth(fight, d.Id);
            double hop = Casting(fight, d.Id) * 16 * size;
            _look.Ring(x, y, size, seen);
            if (d.Minion is { } minion) _look.Guard(minion, x, y, size * (health > 0 ? 1 : .8), seen == 0, hop, down: health == 0);
            else
            {
                // It can not be hurt while a guard stands: the bubble says so.
                string pose = health == 0 ? "down" : seen == 0 ? "back" : Casting(fight, d.Id) > .2 ? "cast" : "stand";
                Kit.Wizard(Match.Side(player).Deck.School, "", x, y, size * .62, left: seen == 1, hop: hop, pose: pose);
                if (!open)
                {
                    double round = seen == 0 ? size : size * .86;                 // the far one stays inside the window
                    on.Push(x, y - (seen == 0 ? 50 : 41) * size, round, 0, .75 + .2 * Math.Sin(Kit.Time * 2));
                    on.Shape(LaneLook.Oval(47, 64), null, "#2a5a8a66", 7);
                    on.Shape(LaneLook.Oval(45, 62), "#9fdcff4a", "#e4f8ff", 3.4);
                    on.Pop();
                }
            }
            if (health == 0 && d.Minion is not null) _look.Cross(x, y - 4 * size, size);
            // In a fight for the wizard the number is there too.
            double bar = y + 17 * size;
            if (health > 0) _look.Bar(x, bar, d.Minion is null ? 104 : 76, 13, size, health, d.MaxHealth, seen);
            if (health > 0 && fight is not null) HealthTag(health, x, bar + 6.5 * size + 6);
            // Which of the two is whose.
            if (Match.IsTeams && d.Minion is null) Label(_names[player], x, seen == 0 ? y - 108 * size : y + 50 * size, player == _me && !Watches, seen == 0 ? 150 : 104);
            if (Throws && health > 0) Kit.Spot($"Who_{d.Id}", x - 40 * size, y - 90 * size, 80 * size, 110 * size, () => PlayInto(fight?.Id ?? (side == Mine ? 0 : -1), d.Id));
            if (_picked is null) Kit.Spot($"Who_{d.Id}", x - 40 * size, y - 90 * size, 80 * size, 110 * size, () => ZoomTo(Match.FightAt(side)), $"{(d.Minion is { } g ? $"{_look.Minion(g).Name}, minion" : $"{Of(player)} wizard")}: {health} of {d.MaxHealth} health{(d.Minion is null && !open ? ", safe while a minion stands" : "")}");
        }
    }

    private void HealthTag(int health, double x, double y)
    {
        double wide = Kit.On.TextWide($"{health}", 17) + 14;
        PaperLook.Box(Kit.On, x - wide / 2, y - 17, wide, 21, 7, "#fffaf0e6", PaperLook.Ink, 1.8);
        Kit.Line($"{health}", x, y, 17, align: .5);
    }

    private void Label(string name, double x, double y, bool mine, double most)
    {
        double wide = Math.Min(most, Kit.On.TextWide(name, 18) + 20);
        PaperLook.Box(Kit.On, x - wide / 2, y - 19, wide, 26, 8, mine ? "#ffe27a" : "#fffaf0e0", PaperLook.Ink, 2);
        Kit.Line(name, x, y, 18, align: .5, room: wide - 12);
    }

    /// <summary>0 = does nothing, 1 = in the middle of its spell.</summary>
    private double Casting(LaneFight? f, int id)
    {
        if (f?.Now is not { Casts.Count: > 0 } round) return 0;
        double at = Part(f) * round.Casts.Count;
        int i = (int)at;
        return i < round.Casts.Count && round.Casts[i].Who == id ? Math.Sin((at - i) * Math.PI) : 0;
    }

    private void Under(LaneFight f)
    {
        if (f.Wizard is { } side)
        {
            var (_, from, wide) = _look.Attack(Seen(side), 0);
            if (_picked is null) Kit.Spot($"Duel_{f.Id}", Kit.W / 2 - 240 * wide, from - 70 * wide, 480 * wide, 90 * wide, () => ZoomTo(f), CloseTip);
            Fallen(f);
            return;
        }
        var (x, y, size) = Middle(f);
        if (_picked is null) Kit.Spot($"Duel_{f.Id}", x - 166 * size, y - 74 * size, 332 * size, 156 * size, () => ZoomTo(f), CloseTip);
        if (Throws) Kit.Spot($"Duel_{f.Id}", x - 166 * size, y - 74 * size, 332 * size, 156 * size, () => PlayInto(f.Id));
        double grown = f.Round == 0 ? Part(f) : 1;
        _look.Circle(x, y + 4 * size, size, .2 + .8 * grown);
        Fallen(f);
    }

    /// <summary>Whoever was beaten in a duel keeps the place there: nobody else comes in, so an X lies on it until the duel is over.</summary>
    internal IReadOnlyList<(int Side, int Place)> OutOf(LaneFight f) => f.Places.Where(p => p.Id > 0 && p.Inside && Match.Monster(p.Id) is null).Select(p => (p.Side, p.Place)).ToArray();

    private void Fallen(LaneFight f)
    {
        foreach (var (side, place) in OutOf(f))
        {
            var (x, y, size) = f.Wizard is { } home ? _look.Attack(Seen(home), place) : Middle(f);
            var (dx, dy) = f.Wizard is null ? LaneLook.Place(place, Seen(side) == 0, size) : default;
            _look.Cross(x + dx, y + dy, size);
        }
    }

    /// <summary>The spell that is cast in a duel now, as one large picture over it.</summary>
    private void Over(LaneFight f)
    {
        // Side spells that are on their way hang over it until its next round: mine on the left, theirs on the right.
        int[] many = [0, 0];
        foreach (var w in f.Waiting)
        {
            int seen = Seen(w.Side), number = many[seen]++;
            double sway = Math.Sin(Kit.Time * 4 + w.Spell.Length) * 6;
            if (f.Wizard is { } home)
            {
                var (hx, hy, hs) = _look.WaitsAt(Seen(home), seen, number, f.Waiting.Count(o => o.Side == w.Side));
                _look.Spell(w.Spell, hx, hy + sway / 2, .52 * hs, 1, true);
                continue;
            }
            var (wx, wy, ws) = Middle(f);
            double dx = (168 + 58 * number) * ws;
            _look.Spell(w.Spell, wx + (seen == 0 ? -dx : dx), wy - 34 * ws + sway, .52 * ws, 1, true);
        }
        if (f.Now is not { Casts.Count: > 0 } round) return;
        double at = Part(f) * round.Casts.Count;
        int i = Math.Min((int)at, round.Casts.Count - 1);
        double t = at - i;
        if (t >= 1) return;
        var cast = round.Casts[i];
        var (x, y, size) = f.Wizard is { } side ? _look.Attack(Seen(side), 0) : Middle(f);
        if (f.Wizard is not null) x = Kit.W / 2 + (f.Wizard == Mine ? -330 : 300);
        double pop = Math.Min(1, t * 5), leave = t > .82 ? (1 - t) / .18 : 1;
        Kit.On.Push(x, y - (f.Wizard is null ? 104 * size : 40), 1, 0, leave);
        _look.Spell(cast.SpellId, 0, 0, size * (f.Wizard is null ? .8 : .95), pop, t < Lands || cast.Landed);
        if (t >= Lands && !cast.Landed) Kit.On.Words(cast.Thrower is null ? "Fizzle" : "Blocked", 0, -12, 26, Inked.Grey);
        Kit.On.Pop();
    }

    private void Monster(LaneMonster m)
    {
        if (!_shown.TryGetValue(m.Id, out var at)) return;
        var (x, y, size) = at;
        bool walks = m.State is LaneState.Walking or LaneState.Passing;
        double came = m.State == LaneState.Coming ? Math.Clamp((Match.Now + _rest - m.Since) / LaneRules.ComesOut, .1, 1) : 1, own = size * came;
        double hop = walks ? Math.Abs(Math.Sin(Kit.Time * 7 + m.Id)) * 9 * size : Casting(m.Fight, m.Id) * 18 * size;
        int health = ShownHealth(m.State == LaneState.Fighting ? m.Fight : null, m.Id);
        double ghost = Ghost(m);
        if (ghost > 0) Kit.On.Push(0, 0, 1, 0, 1 - .6 * ghost);
        _look.Ring(x, y, size, Seen(m.Side));
        _look.Monster(m.Card.Id, x, y, own, back: Seen(m.Side) == 0, hop: hop, turn: walks ? Math.Sin(Kit.Time * 7 + m.Id) * 4 : 0, dim: health == 0, lighter: health == 0 ? .4 : 0);
        if (ghost > 0) Kit.On.Pop();
        if (Throws && m.State == LaneState.Fighting && m.Fight is { } duel) Kit.Spot($"Monster_{m.Id}", x - 36 * size, y - 90 * size, 72 * size, 100 * size, () => PlayInto(duel.Id, m.Id));
        if (_picked is null) Kit.Spot($"Monster_{m.Id}", x - 36 * size, y - 90 * size, 72 * size, 100 * size, () => ZoomTo(m.State == LaneState.Fighting ? m.Fight : null), $"{_look.NameOf(m.Card.Id)}, {LaneLook.KindName(m.Card.Kind).ToLowerInvariant()}, cost {m.Card.Cost}: {health} of {m.MaxHealth} health");
    }

    /// <summary>Theirs over the head, mine under the feet: so the two rows of a duel do not cover each other's.</summary>
    private void Bar(LaneMonster m)
    {
        if (!_shown.TryGetValue(m.Id, out var at)) return;
        int health = ShownHealth(m.State == LaneState.Fighting ? m.Fight : null, m.Id);
        if (health <= 0) return;
        double ghost = Ghost(m);
        if (ghost > 0) Kit.On.Push(0, 0, 1, 0, 1 - .6 * ghost);
        _look.Bar(at.X, at.Y + (Seen(m.Side) == 0 ? 15 : -94) * at.Size, 70, 12, at.Size, health, m.MaxHealth, Seen(m.Side));
        if (ghost > 0) Kit.On.Pop();
    }

    private void Fallen(Gone g)
    {
        double t = Math.Clamp((Kit.Time - g.From) / .9, 0, 1);
        _look.Monster(g.Card, g.X, g.Y, g.Size, back: Seen(g.Side) == 0, turn: 85 * Math.Min(1, t * 2), dim: true, lighter: t);
    }

    private const double HandTop = 910, HandStep = LaneLook.CardW + 14;
    // The side spells stand a little apart and are a little smaller: six cards fit on a narrow window too.
    private const double SpellK = .86, SpellStep = LaneLook.CardW * SpellK + 12, CardsWide = LaneRules.Hand * HandStep + 10 + LaneSpells.Hand * SpellStep;
    private double HandLeft => Kit.W / 2 - (CardsWide - 14) / 2;
    private static double HandK(int hand) => hand < LaneRules.Hand ? 1 : SpellK;
    private double HandX(int hand) => HandLeft + (hand < LaneRules.Hand ? hand * HandStep : LaneRules.Hand * HandStep + 10 + (hand - LaneRules.Hand) * SpellStep);

    private void Hand(bool drags)
    {
        var me = Match.Side(_me);
        double left = HandLeft;
        // A wooden tray with felt in it.
        double tray = CardsWide + 372;
        Kit.On.Glow(Kit.W / 2, HandTop + 90, tray * .62, 170, "#12081a", .55);
        PaperLook.Box(Kit.On, left - 186, HandTop - 26, tray, 260, 30, "#a8683a>#6a3a1e", PaperLook.Ink, 6);
        PaperLook.Box(Kit.On, left - 178, HandTop - 19, tray - 16, 250, 25, "#00000000", "#e0a86a88", 2.5);
        PaperLook.Box(Kit.On, left - 170, HandTop - 12, tray - 32, 250, 20, "#4a2a5c>#2e1840", PaperLook.Ink, 4);
        for (int i = 0; i < me.Hand.Length; i++)
        {
            int one = i;
            var card = me.Hand[i];
            bool can = me.Pips >= card.Cost * LaneRules.Pip && _sent?.Hand != i, chosen = _picked == i;
            if (!(drags && _grabbed == i)) _look.Card(card, left + i * HandStep, HandTop, dim: !can, chosen: chosen, key: $"{i + 1}", lift: chosen ? 16 : Kit.IsOver(left + i * HandStep, HandTop, LaneLook.CardW, LaneLook.CardH) ? 8 : 0);
            if (!IsOver) Kit.Spot($"Hand_{i}", left + i * HandStep, HandTop, LaneLook.CardW, LaneLook.CardH, () => { _grabbed = null; Pick(one); }, $"{_look.NameOf(card.Id)}: {LaneLook.KindName(card.Kind).ToLowerInvariant()}, cost {card.Cost}, {card.Health} health, {card.Damage} power");
        }
        for (int i = LaneRules.Hand; i < LaneRules.WholeHand; i++)
        {
            int one = i;
            var card = me.Spells[i - LaneRules.Hand];
            double x = HandX(i), w = LaneLook.CardW * SpellK, h = LaneLook.CardH * SpellK;
            double rests = Match.Rests(_me);
            bool can = me.Pips >= card.Cost * LaneRules.Pip && _sent?.Hand != i && rests == 0, chosen = _picked == i;
            if (!(drags && _grabbed == i)) _look.SideCard(card, x, HandTop + 14, SpellK, dim: !can, chosen: chosen, key: $"{i + 1}", lift: chosen ? 16 : Kit.IsOver(x, HandTop, w, h + 14) ? 8 : 0);
            // The second after a side spell runs down over the card.
            if (rests > 0) PaperLook.Box(Kit.On, x + 3, HandTop + 14 + h * (1 - rests), w - 6, h * rests, 10, "#2a12306a", "#00000000", 0);
            if (!IsOver) Kit.Spot($"Hand_{i}", x, HandTop, w, h + 14, () => { _grabbed = null; Pick(one); }, $"{_look.SideSpell(card.Id).Name}: {card.Does}, {card.For}");
        }
        Kit.Line("Next", left - 88, HandTop + 24, 24, "#fff0c8", .5);
        _look.Card(me.Next, left - 150, HandTop + 36, .74);
        // The pips stand at the right of the hand, two rows of five.
        double px = left + CardsWide + 20;
        Kit.Line("Pips", px + 58, HandTop + 24, 24, "#fff0c8", .5);
        Kit.On.Words($"{me.Pips / LaneRules.Pip}", px + 58, HandTop + 42, 46, Inked.Gold);
        for (int row = 0; row < 2; row++) PipRow(px - 2, HandTop + 118 + row * 30, me.Pips - row * 5 * LaneRules.Pip);

        void PipRow(double x, double y, int pips)
        {
            for (int i = 0; i < 5; i++)
            {
                double part = Math.Clamp(pips / (double)LaneRules.Pip - i, 0, 1);
                PaperLook.Disc(Kit.On, x + 10 + i * 27, y, 11.5, "#3a2140", "#7a5a80", 2);
                if (part > 0) PaperLook.Disc(Kit.On, x + 10 + i * 27, y, Math.Round(9.5 * Math.Sqrt(part), 1), part >= 1 ? "#fff08a>#f0a21c" : "#b8782a");
            }
        }
    }

    /// <summary>For whoever watches: both players, in place of a hand.</summary>
    private void Audience()
    {
        for (int side = 0; side < 2; side++)
        {
            double x = Kit.W / 2 + (side == 0 ? -470 : 30);
            Kit.Sheet(x, HandTop + 30, 440, 116, PaperLook.Pale);
            Kit.Line(TeamName(side), x + 24, HandTop + (_badges[side] is null ? 78 : 68), 32, room: 290);
            if (_badges[side] is { } badge) Kit.Line(badge, x + 24, HandTop + 94, 20, BadgeInk, room: 290);
            Kit.Line(side == 0 ? "at the front" : "at the back", x + 24, HandTop + (_badges[side] is null ? 116 : 122), 21, CareerKit.Quiet, room: 300);
            Kit.Line($"{string.Join(" + ", Match.Team(side).Select(p => p.Pips / LaneRules.Pip))} pips", x + 416, HandTop + 98, 26, align: 1);
        }
    }

    internal string? WaitingWords => _away is { } away ? $"The line to {away.Name} was lost. The match waits: {Math.Max(1, (int)Math.Ceiling(away.Until - Kit.Time))}" : _still > 1.5 ? "Waiting for the host's computer..." : null;

    /// <summary>Somebody is waited for, or nothing comes from the host.</summary>
    private void Waiting()
    {
        if (!IsOnline || IsOver) return;
        if (WaitingWords is not { } words) return;
        double wide = Kit.On.TextWide(words, 30) + 80;
        PaperLook.Box(Kit.On, Kit.W / 2 - wide / 2, 380, wide, 62, 18, "#2a1230ee", "#ffe27a", 3);
        Kit.Line(words, Kit.W / 2, 421, 30, "#fff8e6", .5, room: wide - 40);
    }

    private void Clock()
    {
        // Overtime counts up: it goes on until somebody wins (user, 2026-12-29).
        bool over = Match.IsOvertime;
        int left = over ? (Match.Now - LaneRules.MatchSteps) / LaneRules.StepsPerSecond : (Match.Left + LaneRules.StepsPerSecond - 1) / LaneRules.StepsPerSecond;
        double x = 26, down = over ? 26 : 0;
        Kit.Sheet(x, 24, 236, Match.IsFast ? 142 + down : 112, over ? "#ffd9c8" : PaperLook.Pale, tape: 1);
        if (over) Kit.Line("Overtime", x + 118, 66, 25, CareerKit.Bad, .5);
        Kit.On.Words($"{(over ? "+" : "")}{left / 60}:{left % 60:00}", x + 118, 48 + down, 52, over || left <= 30 ? Inked.Red : Inked.Title);
        if (Match.IsFast) Kit.Line($"Pips {(over ? "four times" : "twice")} as fast", x + 118, 148 + down, 21, CareerKit.Bad, .5, room: 220);
        Kit.Button("LanesMenu", "Menu", Kit.W - 196, 28, 170, 58, () => _menu = true, colour: PaperLook.Purple);
        string? badge = Watches ? null : _badges[1 - (_me & 1)];
        PaperLook.Box(Kit.On, Kit.W - 214, 94, 188, badge is null ? 34 : 58, 9, PaperLook.Pale, PaperLook.Ink, 3);
        Kit.Line(_against, Kit.W - 120, 118, 20, align: .5, room: 176);
        if (badge is not null) Kit.Line(badge, Kit.W - 120, 142, 17, BadgeInk, .5, room: 172);
        Speeds();
    }

    private PlaySpeed? _clicked;
    /// <summary>Whoever comes back into a match still has the speed they had picked: the host knows it.</summary>
    private PlaySpeed _pick => _clicked ?? (_follow?.Pace.Picks is { } picks && _me < picks.Count ? picks[_me] : null) ?? PlaySpeed.Normal;
    /// <summary>The speed I would like. Alone it counts at once; with friends the slowest pick does (user, 2026-12-29).</summary>
    public PlaySpeed Speed
    {
        get => _pick;
        set => _clicked = value;
    }
    public event Action<PlaySpeed>? SpeedPicked;
    private int Rate => LaneRules.Rate(_follow?.Pace.Counts ?? _pick);

    internal void PickSpeed(PlaySpeed speed)
    {
        if (Watches || IsOver) return;
        _clicked = speed;
        SpeedPicked?.Invoke(speed);
    }

    /// <summary>What the friends would like when it goes slower than I picked, or null.</summary>
    internal string? SpeedWords
    {
        get
        {
            if (_follow?.Pace is not { } pace || Watches || pace.Counts >= _pick) return null;
            for (int p = 0; p < pace.Picks.Count; p++) if (p != _me && pace.Picks[p] == pace.Counts) return $"{_names[p]} wants {pace.Counts}";
            return null;
        }
    }

    /// <summary>Where they stand in a duel: at the top on the right, beside the menu.</summary>
    private void Speeds()
    {
        const double w = 96, step = 108;
        double x = Kit.W - 214 - 3 * step;
        var counts = _follow?.Pace.Counts ?? _pick;
        for (int i = 0; i < 3; i++)
        {
            var one = (PlaySpeed)i;
            string? not = Watches ? "Whoever plays picks the speed." : null;
            if (one == (Watches ? counts : _pick)) PaperLook.Box(Kit.On, x + i * step - 7, 20, w + 14, 74, 15, "#f0a21c", PaperLook.Ink, 3);
            Kit.Button($"LanesSpeed_{one}", one.ToString(), x + i * step, 28, w, 58, () => PickSpeed(one), not, one == (Watches ? counts : _pick) ? PageLook.Button(true, true) : PaperLook.Purple, tip: $"{LaneRules.Rate(one)} times as fast");
        }
        if (SpeedWords is not { } words) return;
        PaperLook.Box(Kit.On, x, 94, 3 * step - 8, 34, 9, PaperLook.Pale, PaperLook.Ink, 3);
        Kit.Line(words, x + (3 * step - 8) / 2, 118, 20, align: .5, room: 3 * step - 24);
    }

    private const string CloseTip = "Click to see this duel close up";

    private void Tip()
    {
        if (_picked is not null || Busy || IsOver || Kit.Over is not { Tip: { } tip } over || !(over.Id.StartsWith("Monster_", StringComparison.Ordinal) || over.Id.StartsWith("Who_", StringComparison.Ordinal) || over.Id.StartsWith("Duel_", StringComparison.Ordinal))) { _rests = null; return; }
        if (_rests?.Id != over.Id) _rests = (over.Id, Kit.Time);
        // Resting on somebody tells all about them, as in the hand.
        if (Kit.Time - _rests!.Value.From >= .9 && Of(over.Id) is { } told) { _look.AboutBeside(told, over.X, over.Y, over.W, over.H); return; }
        double wide = Kit.On.TextWide(tip, 22) + 32, x = Math.Clamp(over.X + over.W / 2 - wide / 2, 8, Kit.W - wide - 8), y = Math.Max(4, over.Y - 48);
        PaperLook.Box(Kit.On, x, y, wide, 40, 10, "#fffaf0", PaperLook.Ink, 3);
        Kit.Line(tip, x + wide / 2, y + 28, 22, align: .5);
    }

    private (string Id, double From)? _rests;
    private LaneLook.Told? Of(string spot)
    {
        int cut = spot.IndexOf('_', StringComparison.Ordinal);
        if (spot.StartsWith("Duel_", StringComparison.Ordinal) || !int.TryParse(spot[(cut + 1)..], out int id)) return null;
        if (id > 0) return Match.Monster(id) is { } m ? _look.Of(m.Card) : null;
        return Match.Defender(id).Minion is { } minion ? _look.Of(_look.Minion(minion)) : _look.OfWizard(Match.Side(LaneMatch.PlayerOf(id)).Deck.School);
    }

    private (string Card, double From, bool Left)? _asks;
    /// <summary>What a monster of the hand does, once the mouse has rested on it for a moment.</summary>
    private void AboutHand(bool drags)
    {
        int i = Kit.Over is { } hot && hot.Id.StartsWith("Hand_", StringComparison.Ordinal) ? hot.Id[^1] - '0' : -1;
        if (i < 0 || i >= LaneRules.Hand || drags || _picked is not null || Busy || IsOver || Watches) { _asks = null; return; }
        var card = Match.Side(_me).Hand[i];
        if (_asks?.Card != card.Id) _asks = (card.Id, Kit.Time, TipLeft(HandX(i) + LaneLook.CardW / 2, Kit.W, Match.Monsters.Where(m => _shown.ContainsKey(m.Id)).Select(m => _shown[m.Id].X)));
        if (Kit.Time - _asks!.Value.From < .7) return;
        var told = _look.Of(card);
        _look.About(told, HandTipX(_asks.Value.Left, Kit.W), HandTop - 34 - told.H);
    }
    /// <summary>At the edge of the screen: over the cards it covered the lanes and a duel in them. Where fewer monsters are, or else on the side of the card.</summary>
    internal static bool TipLeft(double card, double wide, IEnumerable<double> monsters)
    {
        int more = 0;
        foreach (double x in monsters) more += x < wide / 2 - 150 ? 1 : x > wide / 2 + 150 ? -1 : 0;
        return more == 0 ? card < wide / 2 : more < 0;
    }
    internal static double HandTipX(bool left, double wide) => left ? 8 : wide - LaneLook.AboutW - 8;

    private void Shade()
    {
        Kit.Cover();
        PaperLook.Box(Kit.On, -10, -10, Kit.W + 20, Kit.H + 20, 2, "#12081ab0");
    }

    private void Menu()
    {
        Shade();
        double w = 560, h = 460, x = (Kit.W - w) / 2, y = (Kit.H - h) / 2;
        Kit.Sheet(x, y, w, h, tape: 2, lift: 14);
        Kit.Heading(IsOnline ? "The match goes on" : "Paused", x + w / 2, y + 44, 44, .5);
        Kit.Button("LanesGoOn", "Go on", x + 90, y + 122, w - 180, 74, () => _menu = false);
        Kit.Button("LanesSettings", "Settings", x + 90, y + 214, w - 180, 74, () => SettingsWanted?.Invoke(), colour: PaperLook.Blue);
        if (Watches) Kit.Button("LanesLeave", "Leave", x + 90, y + 306, w - 180, 74, () => Left?.Invoke(), colour: PaperLook.Purple);
        else Kit.Button("LanesGiveUp", "Give up", x + 90, y + 306, w - 180, 74, () => { _menu = false; if (IsOnline) { GiveUpWanted?.Invoke(); return; } Match.GiveUp(0); Sound?.Invoke(Sfx.Lost, null); }, colour: PaperLook.Purple);
    }

    /// <summary>Why it ended, in plain words.</summary>
    internal string EndWords()
    {
        if (_ended is not null) return _ended;
        if (Match.Result is not (0 or 1) || Match.Result is not { } winner) return Match.IsTeams ? "All four wizards are down." : "Both wizards fell at the same moment.";
        bool out_ = Match.Team(1 - winner).All(p => p.Wizard.Health <= 0);
        if (Watches) return $"{TeamName(winner)} {(Match.IsTeams ? "have" : "has")} won.";
        if (winner == Mine) return out_ ? Match.IsTeams ? "You knocked out both wizards of the enemy." : "You knocked out the enemy's wizard." : $"{TeamName(1 - Mine)} gave up.";
        return out_ ? Match.IsTeams ? "Both of your wizards were knocked out." : "Your wizard was knocked out." : Match.IsTeams && IsOnline ? "Your team gave up." : "You gave up.";
    }

    private void End()
    {
        if (!IsOnline) LaneBoard.Of(Next.Id, Kit.W, Kit.Scale);                        // painted while one reads
        Shade();
        double w = 760, h = 470, x = (Kit.W - w) / 2, y = (Kit.H - h) / 2;
        Kit.Sheet(x, y, w, h, tape: 2, lift: 14);
        int? won = Match.Result is 0 or 1 ? Seen(Match.Result.Value) : null;
        Kit.On.Words(_ended is not null || Watches ? "The match is over" : won switch { 0 => "You won!", 1 => "You lost", _ => "A draw" }, x + w / 2, y + 52, Watches || _ended is not null ? 54 : 68, won == 1 && !Watches ? Inked.Red : Inked.Title);
        Kit.Words(EndWords(), x + 60, y + 154, w - 120, 28, align: .5);
        int time = Match.Now / LaneRules.StepsPerSecond;
        Kit.Line($"The match took {time / 60}:{time % 60:00}.", x + w / 2, y + 262, 24, CareerKit.Quiet, .5);
        if (IsOnline)
        {
            Kit.Button("LanesLeave", "Back to the lobby", x + w / 2 - 190, y + h - 130, 380, 78, () => Left?.Invoke());
            return;
        }
        double b = (w - 120) / 3;
        Kit.Button("LanesAgain", "Play again", x + 40, y + h - 130, b, 78, () => AgainWanted?.Invoke());
        Kit.Button("LanesDeck", "Change deck", x + 60 + b, y + h - 130, b, 78, () => DeckWanted?.Invoke(), colour: PaperLook.Blue);
        Kit.Button("LanesLeave", "Leave", x + 80 + 2 * b, y + h - 130, b, 78, () => Left?.Invoke(), colour: PaperLook.Purple);
    }
}
