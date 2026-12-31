using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play.Lanes;

public enum LaneState
{
    /// <summary>It comes out of its card.</summary>
    Coming,
    Walking,
    /// <summary>It walks past a duel that has no place left, slowly.</summary>
    Passing,
    /// <summary>It stands at a duel and comes in with the next round, or waits until that duel is over.</summary>
    Waiting,
    Fighting,
}

/// <summary>A monster on the board.</summary>
public sealed class LaneMonster
{
    internal LaneMonster(int id, int player, int lane, LaneCard card, int now)
    {
        int side = LaneMatch.SideOf(player);
        (Id, Player, Side, Lane, Card, Health, Since) = (id, player, side, lane, card, card.Health, now);
        At = side == 0 ? LaneRules.Start : LaneRules.Length - LaneRules.Start;
    }

    public int Id { get; }
    /// <summary>0 walks up the board, 1 down.</summary>
    public int Side { get; }
    /// <summary>Whose card it was.</summary>
    public int Player { get; }
    public int Lane { get; }
    public LaneCard Card { get; }
    public int MaxHealth => Card.Health;
    public int Health { get; internal set; }
    /// <summary>0 = at the wizard of side 0, <see cref="LaneRules.Length"/> = at the other one.</summary>
    public int At { get; internal set; }
    public LaneState State { get; internal set; }
    /// <summary>The step this state began.</summary>
    public int Since { get; internal set; }
    /// <summary>The duel it stands in or at, or walks past.</summary>
    public LaneFight? Fight { get; internal set; }
    /// <summary>The full duels it walks past or has passed. A place never comes free, so it does not look at them again.</summary>
    internal readonly HashSet<LaneFight> Passed = new();
    public bool HasPassed(LaneFight f) => Passed.Contains(f);

    /// <summary>How far it has come, from its own wizard.</summary>
    public int Way => Side == 0 ? At : LaneRules.Length - At;
    internal int Forward => Side == 0 ? 1 : -1;
}

/// <summary>One who fights beside the wizard: a guard, or the wizard itself.</summary>
public sealed class LaneDefender
{
    internal LaneDefender(int id, string? minion, int health) => (Id, Minion, MaxHealth, Health) = (id, minion, health, health);
    public int Id { get; }
    /// <summary>The minion it is, null = the wizard.</summary>
    public string? Minion { get; }
    public int MaxHealth { get; }
    public int Health { get; internal set; }
    /// <summary>What it can be healed to: less than <see cref="MaxHealth"/> once it is tired.</summary>
    public int Most => Math.Max(0, MaxHealth - Worn);
    internal int Worn;
}

/// <summary>A small duel on the board.</summary>
public sealed class LaneFight
{
    internal readonly List<LaneFighter> Fighters = new();
    internal readonly List<LaneThrow> Thrown = new();
    internal readonly int Seed;
    internal Task<LaneDuelResult>? Work;
    internal int Asked;

    internal LaneFight(int id, int lane, int at, int? wizard, int seed, int now) => (Id, Lane, At, Wizard, Seed, Since, Ends) = (id, lane, at, wizard, seed, now, now + LaneRules.Begins);

    public int Id { get; }
    /// <summary>-1 at a wizard.</summary>
    public int Lane { get; }
    public int At { get; }
    /// <summary>The side whose wizard is attacked, null = a duel in a lane.</summary>
    public int? Wizard { get; }
    /// <summary>The round going on, 0 = it has not begun.</summary>
    public int Round { get; internal set; }
    /// <summary>The steps between which this round (or the beginning) goes on.</summary>
    public int Since { get; internal set; }
    public int Ends { get; internal set; }
    /// <summary>What happens in the round going on, null before the first.</summary>
    public LaneRound? Now { get; internal set; }
    /// <summary>Who has a place in it: whom, their side and their place. The beaten ones too: their place stays locked (user).</summary>
    public IEnumerable<(int Id, int Side, int Place, bool Inside)> Places => Fighters.Select(f => (f.Id, f.Side, f.Place, f.FromRound <= Math.Max(1, Round)));
    /// <summary>The side spells that hang over it until its next round: whose, which, and at whom (0 = whoever needs it most).</summary>
    public IEnumerable<(int Side, string Spell, int Who)> Waiting => Thrown.Where(t => t.FromRound > Round).Select(t => (t.Side, t.Spell, t.Who));
    internal int Taken(int side) => Fighters.Count(f => f.Side == side);
}

/// <summary>What a player has: pips, hand, wizard and guards. With one player a side it is the whole side.</summary>
public sealed class LaneSide
{
    internal readonly Queue<LaneCard> Pile = new();
    internal readonly Queue<LaneSpell> SpellPile = new();

    internal LaneSide(int player, LaneDeck deck, ContentPack pack, int seed)
    {
        Deck = deck;
        int first = -1 - 10 * player;
        Wizard = new LaneDefender(first, null, LanePack.WizardHealth(deck.School));
        Guards = deck.Guards.Select((g, i) => new LaneDefender(first - 1 - i, g, LanePack.GuardHealth(pack.Minions.First(m => m.Id == g)))).ToArray();
        var dice = new SeededRandom(seed);
        var cards = deck.Monsters.Select(LaneCards.Of).ToArray();
        for (int i = cards.Length - 1; i > 0; i--)
        {
            int j = Math.Min((int)(dice.NextDouble() * (i + 1)), i);
            (cards[i], cards[j]) = (cards[j], cards[i]);
        }
        // Nobody begins by waiting: something cheap is in the first hand, the cheapest there is when nothing is.
        if (cards.Take(LaneRules.Hand).All(c => c.Cost > LaneRules.CheapStart))
        {
            int cheap = Array.FindIndex(cards, c => c.Cost <= LaneRules.CheapStart);
            if (cheap < 0) cheap = Array.IndexOf(cards, cards.MinBy(c => c.Cost));
            (cards[0], cards[cheap]) = (cards[cheap], cards[0]);
        }
        Hand = cards.Take(LaneRules.Hand).ToArray();
        foreach (var c in cards.Skip(LaneRules.Hand)) Pile.Enqueue(c);
        // Dice of their own: the monsters come as they did before there were side spells.
        dice = new SeededRandom(unchecked(seed * 131 + 77));
        var spells = deck.Spells.Select(LaneSpells.Of).ToArray();
        for (int i = spells.Length - 1; i > 0; i--)
        {
            int j = Math.Min((int)(dice.NextDouble() * (i + 1)), i);
            (spells[i], spells[j]) = (spells[j], spells[i]);
        }
        Spells = spells.Take(LaneSpells.Hand).ToArray();
        foreach (var s in spells.Skip(LaneSpells.Hand)) SpellPile.Enqueue(s);
    }

    public LaneDeck Deck { get; }
    /// <summary>The step from which on the next side spell can be thrown.</summary>
    internal int Rested;
    /// <summary>In thousandths.</summary>
    public int Pips { get; internal set; } = LaneRules.FirstPips;
    public LaneCard[] Hand { get; }
    /// <summary>The side spells in the hand.</summary>
    public LaneSpell[] Spells { get; }
    /// <summary>The id of what is at this place of the whole hand, null = there is no such place.</summary>
    public string? CardAt(int hand) => hand is >= 0 and < LaneRules.Hand ? Hand[hand].Id : hand is >= LaneRules.Hand and < LaneRules.WholeHand ? Spells[hand - LaneRules.Hand].Id : null;
    public int CostAt(int hand) => hand < LaneRules.Hand ? Hand[hand].Cost : Spells[hand - LaneRules.Hand].Cost;
    /// <summary>The card that comes when one is played.</summary>
    public LaneCard Next => Pile.Peek();
    public LaneDefender Wizard { get; }
    public IReadOnlyList<LaneDefender> Guards { get; }
}

public enum LaneNewsKind { Came, Met, Joined, Passes, RoundBegan, Fell, GuardFell, WizardOpen, WizardHurt, FightOver, LastMinute, MoreTime, Over, Thrown, PipsBack, GuardHealed, Tired, GuardTired }

/// <summary>Something that happened in a step, for the sounds and the picture. <paramref name="Who"/>: a monster or a defender, or 0 (<see cref="LaneNewsKind.PipsBack"/>: the player). <paramref name="Fight"/>: a duel, or 0.</summary>
public readonly record struct LaneNews(LaneNewsKind Kind, int Side, int Who = 0, int Fight = 0);

/// <summary>
/// A match of Monster Lanes without a screen (user, 2026-12-29): two wizards, three lanes, monsters that walk by themselves and duel when they meet. It goes on in steps of a tenth of a second (<see cref="Step"/>), all in whole
/// numbers, and only <see cref="Play"/> comes from outside: the same decks, the same seed and the same plays at the same steps give the same match. The small duels are worked out in the background
/// (<see cref="LaneDuel"/>); a step that needs one that is not ready does not happen.
/// </summary>
public sealed class LaneMatch
{
    /// <summary><see cref="Result"/> of a match nobody won.</summary>
    public const int Draw = 2;

    private readonly ContentPack _pack;
    private readonly int _seed;
    private readonly bool _inline;
    private readonly LaneSide[] _sides;
    private readonly List<LaneMonster> _monsters = new();
    private readonly List<LaneFight> _fights = new();
    private readonly List<LaneNews> _news = new();
    private readonly int[] _came = new int[2];
    private int _lastFight;

    /// <param name="pack">The card file of the lanes (<see cref="LanePack.Make(ContentPack)"/>).</param>
    /// <param name="inline">Work the duels out at once and here, not in the background: for measuring. The match is the same.</param>
    public LaneMatch(ContentPack pack, LaneDeck a, LaneDeck b, int seed, bool inline = false, bool saved = false) : this(pack, [a, b], seed, inline, saved) { }

    /// <summary>A match of two players, or of four: 0 and 2 are one team, 1 and 3 the other (user, 2026-12-29).</summary>
    /// <param name="saved">One against one: a guard point that was not spent is one more pip at the start. In a team it is always so.</param>
    public LaneMatch(ContentPack pack, IReadOnlyList<LaneDeck> decks, int seed, bool inline = false, bool saved = false)
    {
        ArgumentNullException.ThrowIfNull(pack);
        if (decks.Count is not (2 or 4)) throw new ArgumentException("A match has two or four players.");
        if ((decks.Select(d => d.WhyNot(pack)).FirstOrDefault(w => w is not null) ?? (decks.Count == 4 && decks.Any(d => d.Guards.Count > 1) ? "In a team everybody brings one minion." : null)) is { } why) throw new ArgumentException(why);
        (_pack, _seed, _inline) = (pack, seed, inline);
        _sides = decks.Select((d, i) => new LaneSide(i, d, pack, unchecked(seed * 31 + 7 + i))).ToArray();
        foreach (var p in _sides) p.Pips = p.Deck.FirstPips(pack, IsTeams, saved);
    }

    /// <summary>The side a player is on.</summary>
    public static int SideOf(int player) => player & 1;
    /// <summary>Whose wizard or guard this is.</summary>
    public static int PlayerOf(int defender) => (-defender - 1) / 10;
    public static bool IsWizard(int id) => id < 0 && (-id - 1) % 10 == 0;
    /// <summary>Two, or four.</summary>
    public int Players => _sides.Length;
    public bool IsTeams => _sides.Length > 2;
    /// <summary>The players of a side.</summary>
    public IEnumerable<LaneSide> Team(int side) => _sides.Where((_, i) => SideOf(i) == side);
    /// <summary>The wizards of a side, then their guards: so they stand in their circle.</summary>
    public IEnumerable<LaneDefender> Defenders(int side) => Team(side).Select(p => p.Wizard).Concat(Team(side).SelectMany(p => p.Guards));

    /// <summary>The steps that have gone by.</summary>
    public int Now { get; private set; }
    /// <summary>The steps left on the clock, 0 in overtime.</summary>
    public int Left => Math.Max(0, LaneRules.MatchSteps - Now);
    /// <summary>The last minute, or overtime: pips come faster.</summary>
    public bool IsFast => Left <= LaneRules.FastSteps;
    /// <summary>The time is up and both wizards stand: it goes on until one falls.</summary>
    public bool IsOvertime => Left == 0;
    /// <summary>How many times as fast the pips come.</summary>
    public int PipSpeed => IsOvertime ? LaneRules.OvertimePips : IsFast ? LaneRules.FastPips : 1;
    /// <summary>null while it goes on, else the side that won, or <see cref="Draw"/>.</summary>
    public int? Result { get; private set; }
    /// <summary>What this player has.</summary>
    public LaneSide Side(int player) => _sides[player];
    public IReadOnlyList<LaneMonster> Monsters => _monsters;
    public IReadOnlyList<LaneFight> Fights => _fights;
    /// <summary>What happened in the last step.</summary>
    public IReadOnlyList<LaneNews> News => _news;
    public LaneMonster? Monster(int id) => _monsters.FirstOrDefault(m => m.Id == id);
    public LaneFight? FightAt(int wizard) => _fights.FirstOrDefault(f => f.Wizard == wizard);

    // ---- playing a card

    /// <summary>Why this card can not go into this lane now, in plain words, or null. A side spell (from <see cref="LaneRules.Hand"/> on) goes to a duel in place of a lane: <paramref name="lane"/> is its
    /// <see cref="LaneFight.Id"/>, or 0 for the own guards while nobody attacks them.</summary>
    public string? WhyNot(int player, int hand, int lane)
    {
        if (Result is not null) return "The match is over.";
        if (hand is >= LaneRules.Hand and < LaneRules.WholeHand) return WhyNotThrow(player, _sides[player].Spells[hand - LaneRules.Hand], lane);
        if (hand is < 0 or >= LaneRules.Hand || lane is < 0 or >= LaneRules.Lanes) return "There is no such card or lane.";
        int cost = _sides[player].Hand[hand].Cost, most = IsTeams ? LaneRules.TeamMostInPlay : LaneRules.MostInPlay;
        if (_sides[player].Pips < cost * LaneRules.Pip) return $"You need {cost} pips.";
        if (_monsters.Count(m => m.Player == player) >= most) return $"You have {most} monsters out already.";
        return _monsters.Count(m => m.Side == SideOf(player) && m.Lane == lane) >= LaneRules.MostInLane ? $"This lane has {LaneRules.MostInLane} of your {(IsTeams ? "team's " : "")}monsters already." : null;
    }

    /// <summary>How much of the rest after a side spell is left for this player, 1 to 0.</summary>
    public double Rests(int player) => Math.Clamp((_sides[player].Rested - Now) / (double)LaneRules.SpellRest, 0, 1);

    private string? WhyNotThrow(int player, LaneSpell spell, int fight)
    {
        int side = SideOf(player);
        if (_sides[player].Pips < spell.Cost * LaneRules.Pip) return $"You need {spell.Cost} {(spell.Cost == 1 ? "pip" : "pips")}.";
        if (Now < _sides[player].Rested) return "One moment: a side spell needs a second.";
        if (fight != 0)
            return _fights.FirstOrDefault(f => f.Id == fight) is not { } there ? "That duel is over."
                : there.Thrown.Count(t => t.Player == player && t.FromRound > there.Round) >= LaneRules.MostThrown ? $"Only {LaneRules.MostThrown} side spells a round. Wait for the next one." : null;
        if (!spell.Heals) return "Throw this at a duel.";
        if (FightAt(side) is not null) return "Throw this at the duel at your wizard.";
        return CanHelp(side, spell).Any(d => d.Health < d.Most) ? null : "Nobody there is hurt.";
    }

    /// <summary>The guards that stand, and the wizards once there are none. Nobody who is down comes back.</summary>
    private IEnumerable<LaneDefender> CanHelp(int side, LaneSpell spell)
    {
        var up = Defenders(side).Where(d => d.Health > 0).ToArray();
        return spell.Everyone || up.All(d => d.Minion is null) ? up : up.Where(d => d.Minion is not null);
    }

    /// <summary>A side spell: it hangs over the duel until its next round, or heals the guards at once.</summary>
    private void Throw(int player, int hand, int fight, int who)
    {
        int side = SideOf(player);
        var me = _sides[player];
        var spell = me.Spells[hand];
        me.Pips -= spell.Cost * LaneRules.Pip;
        me.Rested = Now + LaneRules.SpellRest;
        me.SpellPile.Enqueue(spell);
        me.Spells[hand] = me.SpellPile.Dequeue();
        if (fight == 0)
        {
            var hurt = CanHelp(side, spell).ToArray();
            if (!spell.Everyone) hurt = [hurt.FirstOrDefault(d => d.Id == who && d.Health < d.Most) ?? hurt.Where(d => d.Health < d.Most).OrderBy(d => (double)d.Health / d.MaxHealth).First()];
            foreach (var d in hurt) d.Health = Math.Min(d.Most, d.Health + ((HealEffect)spell.Effect).Amount);
            Put(_played, new(LaneNewsKind.GuardHealed, side, hurt[0].Id), n => n.Side > side);
            return;
        }
        var f = _fights.First(f => f.Id == fight);
        // The first one lands first; in the same step in the order of the sides, so two computers that hear of two plays the other way round have the same duel.
        Put(f.Thrown, new LaneThrow(f.Round + 1, side, spell.Id, who, Now) { Player = player }, t => t.At == Now && t.Side > side);
        Put(_played, new(LaneNewsKind.Thrown, side, who, f.Id), n => n.Side > side);
        Ask(f);
    }

    /// <summary>Plays the card of this place of the hand into a lane, or throws a side spell at a duel (<see cref="WhyNot"/>), there at <paramref name="who"/> if they can be reached. False when it can not be done: then
    /// nothing changed.</summary>
    public bool Play(int player, int hand, int lane, int who = 0)
    {
        if (WhyNot(player, hand, lane) is not null) return false;
        if (hand >= LaneRules.Hand)
        {
            Throw(player, hand - LaneRules.Hand, lane, who);
            Played?.Invoke(player, hand, lane, who);
            return true;
        }
        int side = SideOf(player);
        var me = _sides[player];
        var card = me.Hand[hand];
        me.Pips -= card.Cost * LaneRules.Pip;
        me.Pile.Enqueue(card);
        me.Hand[hand] = me.Pile.Dequeue();
        // The number says the side, and who comes in the same step stands in the order of the sides: so it makes no difference which of two computers hears of which play first.
        var monster = new LaneMonster(2 * _came[side]++ + side + 1, player, lane, card, Now);
        Put(_monsters, monster, m => m.Side > side && m.Since == Now && m.State == LaneState.Coming);
        Put(_played, new(LaneNewsKind.Came, side, monster.Id), n => n.Side > side);
        Played?.Invoke(player, hand, lane, 0);
        return true;
    }
    private static void Put<T>(List<T> list, T one, Predicate<T> after)
    {
        int at = list.Count;
        while (at > 0 && after(list[at - 1])) at--;
        list.Insert(at, one);
    }
    private readonly List<LaneNews> _played = new();
    /// <summary>A card was played: the player, its place in the hand, the lane or duel, and at whom.</summary>
    internal event Action<int, int, int, int>? Played;

    // ---- time

    /// <summary>One step. False when it did not happen: the match is over, or a duel is not worked out yet and the match waits for it.</summary>
    public bool Step()
    {
        if (Result is not null) return false;
        foreach (var f in _fights)
            if (!f.Work!.IsCompleted && (f.Ends <= Now + 1 || _monsters.Any(m => Comes(m, f)))) return false;
        _news.Clear();
        _news.AddRange(_played);
        _played.Clear();
        Now++;
        foreach (var side in _sides) side.Pips = Math.Min(LaneRules.MostPips, side.Pips + (IsTeams ? LaneRules.TeamPipsPerStep : LaneRules.PipsPerStep) * PipSpeed);
        if (Left == LaneRules.FastSteps) _news.Add(new(LaneNewsKind.LastMinute, 0));
        if (Now == LaneRules.MatchSteps) _news.Add(new(LaneNewsKind.MoreTime, 0));
        Walk();
        Begin();
        foreach (var f in _fights.ToArray())
            if (f.Ends <= Now) Turn(f);
        Tire();
        Judge();
        return true;
    }

    private readonly int[] _tired = new int[2];
    /// <summary>Late in overtime (<see cref="LaneRules.TiredFrom"/>). While a side is in a duel it waits: that duel is worked out with the health they have.</summary>
    private void Tire()
    {
        if (Now < LaneRules.TiredFrom) return;
        if (Now == LaneRules.TiredFrom) _news.Add(new(LaneNewsKind.Tired, 0));
        bool time = (Now - LaneRules.TiredFrom) % LaneRules.TiredEvery == 0;
        for (int side = 0; side < 2; side++)
        {
            if (time) _tired[side]++;
            if (FightAt(side) is not null) continue;
            foreach (var d in Defenders(side)) d.Health = Math.Min(d.Health, d.Most);       // healed in a duel that is over now
            if (_tired[side] == 0) continue;
            var up = Defenders(side).Where(d => d.Health > 0).ToArray();
            bool guarded = up.Any(d => d.Minion is not null);
            foreach (var d in up.Where(d => d.Minion is not null == guarded))
            {
                int less = _tired[side] * Math.Max(1, d.MaxHealth / LaneRules.TiredPart);
                d.Worn += less;                                                          // no spell gives it back: without this healers made a match go on for ever
                d.Health = Math.Max(0, d.Health - less);
                _news.Add(new(d.Health == 0 && guarded ? LaneNewsKind.GuardFell : LaneNewsKind.GuardTired, side, d.Id));
            }
            if (guarded && Defenders(side).All(d => d.Minion is null || d.Health == 0)) _news.Add(new(LaneNewsKind.WizardOpen, side));
            _tired[side] = 0;
        }
    }

    /// <summary>It may ask for a place in the duel in the next step, and then it has to be known if there is a next round.</summary>
    private static bool Comes(LaneMonster m, LaneFight f) => m.State is LaneState.Walking or LaneState.Passing
        && (f.Wizard is { } side ? m.Side != side && m.Way >= LaneRules.Length - LaneRules.Gate - LaneRules.OvertimeWalk : m.Lane == f.Lane && Math.Abs(f.At - m.At) <= LaneRules.Ring + LaneRules.OvertimeWalk);

    private void Walk()
    {
        foreach (var m in _monsters.Where(m => m.State == LaneState.Coming && Now - m.Since >= LaneRules.ComesOut)) Be(m, LaneState.Walking);
        // Whoever is ahead walks first, so those behind know how far they can go.
        foreach (var m in _monsters.OrderByDescending(m => m.Way).ThenBy(m => m.Id).ToArray())
        {
            if (m.State is not (LaneState.Walking or LaneState.Passing)) continue;
            if (m.State == LaneState.Passing && (m.Fight is null || !_fights.Contains(m.Fight) || (m.At - m.Fight.At) * m.Forward > LaneRules.Ring)) Be(m, LaneState.Walking);

            var ahead = _fights.Where(f => f.Lane == m.Lane && !m.Passed.Contains(f) && (f.At - m.At) * m.Forward is >= 0 and <= LaneRules.Ring).MinBy(f => Math.Abs(f.At - m.At));
            if (ahead is not null) { Reach(m, ahead); continue; }
            if (m.Way >= LaneRules.Length - LaneRules.Gate) { Reach(m, FightAt(1 - m.Side)); continue; }

            int step = IsOvertime ? LaneRules.OvertimeWalk : LaneRules.Walk;
            if (m.State == LaneState.Passing) step /= 2;
            var front = _monsters.Where(o => o != m && o.Side == m.Side && o.Lane == m.Lane && o.State is LaneState.Walking or LaneState.Passing && o != m && o.Side == m.Side && o.Lane == m.Lane && (o.Way > m.Way || o.Way == m.Way && o.Id < m.Id)).MinBy(o => o.Way);
            if (front is not null && front.State == m.State) step = Math.Clamp(front.Way - m.Way - LaneRules.Gap, 0, step);
            m.At += m.Forward * Math.Min(step, LaneRules.Length - LaneRules.Gate - m.Way);
        }
    }

    private void Be(LaneMonster m, LaneState state, LaneFight? fight = null) => (m.State, m.Since, m.Fight) = (state, Now, fight);

    /// <summary>A monster has come to a duel (null: to a wizard nobody attacks yet): it comes in with the next round, waits when that one is the last, or walks past when there is no place.</summary>
    private void Reach(LaneMonster m, LaneFight? fight)
    {
        if (fight is null) { Be(m, LaneState.Waiting); return; }
        // A round ends in this very step: it asks again in the next one, so nobody has to wait for a duel that is worked out anew.
        if (fight.Round > 0 && fight.Ends <= Now) return;
        if (fight.Taken(m.Side) >= LaneRules.Places)
        {
            // At the wizard there is no past: the next ones wait their turn.
            if (fight.Wizard is not null) { Be(m, LaneState.Waiting, fight); return; }
            Be(m, LaneState.Passing, fight);
            m.Passed.Add(fight);
            _news.Add(new(LaneNewsKind.Passes, m.Side, m.Id, fight.Id));
            return;
        }
        Be(m, LaneState.Waiting, fight);
        Enter(m, fight);
    }

    /// <summary>Gives it a place from the next round on, if there is a next round.</summary>
    private bool Enter(LaneMonster m, LaneFight fight)
    {
        if (fight.Round > 0 && IsLast(fight)) return false;
        fight.Fighters.Add(new LaneFighter(m.Id, m.Side, fight.Taken(m.Side), LanePack.MonsterSeat(m.Card.Id, m.Health), fight.Round == 0 ? 1 : fight.Round + 1));
        if (fight.Round == 0) Be(m, LaneState.Fighting, fight);
        _news.Add(new(LaneNewsKind.Joined, m.Side, m.Id, fight.Id));
        Ask(fight);
        return true;
    }

    /// <summary>With somebody already on the way in there is a next round, whatever is still being worked out.</summary>
    private static bool IsLast(LaneFight f) => f.Fighters.All(x => x.FromRound <= f.Round) && f.Work!.Result is { Winner: not null } r && f.Round >= r.Rounds.Count;

    /// <summary>New duels: enemies that are near to each other in a lane, and whoever waits before a wizard nobody attacks.</summary>
    private void Begin()
    {
        for (int lane = 0; lane < LaneRules.Lanes; lane++)
        {
            LaneMonster[] Free(int side) => _monsters.Where(m => m.Side == side && m.Lane == lane && m.State is LaneState.Walking or LaneState.Passing && m.Side == side && m.Lane == lane).OrderByDescending(m => m.Way).ThenBy(m => m.Id).ToArray();
            foreach (var a in Free(0))
            {
                if (_fights.Count(f => f.Lane == lane) >= LaneRules.MostDuels) break;
                if (Free(1).Where(b => Math.Abs(b.At - a.At) <= LaneRules.Meet).MinBy(b => Math.Abs(b.At - a.At)) is not { } b) continue;
                var fight = New(lane, Room(lane, (a.At + b.At) / 2), null);
                foreach (var m in new[] { a, b }) Enter(m, fight);
                _news.Add(new(LaneNewsKind.Met, 0, 0, fight.Id));
            }
        }
        for (int side = 0; side < 2; side++)
        {
            if (FightAt(side) is not null) continue;
            var come = _monsters.Where(m => m.Side != side && m.State == LaneState.Waiting && m.Fight is null).OrderBy(m => m.Since).ThenBy(m => m.Id).Take(LaneRules.Places).ToArray();
            if (come.Length == 0) continue;
            var fight = New(-1, side == 0 ? 0 : LaneRules.Length, side);
            foreach (var me in Team(side).Where(p => p.Wizard.Health > 0)) fight.Fighters.Add(new LaneFighter(me.Wizard.Id, side, fight.Taken(side), LanePack.WizardSeat(_pack, me.Deck.School, me.Wizard.Health), 1));
            foreach (var g in Defenders(side).Where(d => d.Minion is not null && d.Health > 0)) fight.Fighters.Add(new LaneFighter(g.Id, side, fight.Taken(side), LanePack.GuardSeat(g.Minion!, g.Health), 1));
            foreach (var m in come) Enter(m, fight);
            _news.Add(new(LaneNewsKind.Met, 1 - side, 0, fight.Id));
        }
    }

    /// <summary>The place nearest to this one where a duel does not lie on another one of the lane, or the one with the most room.</summary>
    private int Room(int lane, int at)
    {
        var others = _fights.Where(f => f.Lane == lane).Select(f => f.At).ToArray();
        int Free(int x) => others.Length == 0 ? LaneRules.Apart : Math.Min(LaneRules.Apart, others.Min(o => Math.Abs(o - x)));
        return others.SelectMany(o => new[] { o - LaneRules.Apart, o + LaneRules.Apart }).Where(x => x is >= LaneRules.Edge and <= LaneRules.Length - LaneRules.Edge).Append(at)
            .OrderByDescending(Free).ThenBy(x => Math.Abs(x - at)).ThenBy(x => x).First();
    }

    private LaneFight New(int lane, int at, int? wizard)
    {
        int id = ++_lastFight;
        var fight = new LaneFight(id, lane, at, wizard, unchecked(_seed * 397 ^ id * 7919 ^ Now), Now);
        _fights.Add(fight);
        return fight;
    }

    /// <summary>Has the duel worked out (again): somebody came in, or it goes on past what is known.</summary>
    private void Ask(LaneFight f)
    {
        const int ahead = 8;
        f.Asked = Math.Max(f.Asked, f.Round + ahead);
        var fighters = f.Fighters.ToArray();
        // Those who start it have to be there before it is worked out.
        if (fighters.All(x => x.Side == 0) || fighters.All(x => x.Side == 1)) return;
        var (pack, seed, wizard, upTo, thrown) = (_pack, f.Seed, f.Wizard is not null, f.Asked, f.Thrown.ToArray());
        LaneDuelResult Do() => LaneDuel.WorkOut(pack, seed, fighters, wizard, upTo, thrown);
        f.Work = _inline ? Task.FromResult(Do()) : Task.Run(Do);
    }

    /// <summary>A round of a duel is over (or its beginning): its health counts, and the next round goes on.</summary>
    private void Turn(LaneFight f)
    {
        var known = f.Work!.Result;
        if (f.Round > 0)
        {
            Land(f, f.Now!.Health);
            if (known.Winner is not null && f.Round >= known.Rounds.Count) { Finish(f); return; }
        }
        f.Round++;
        f.Now = known.Rounds[f.Round - 1];
        (f.Since, f.Ends) = (Now, Now + LaneRules.RoundSteps(f.Fighters.Count(x => x.FromRound <= f.Round && HealthOf(x.Id) > 0)));
        foreach (var x in f.Fighters.Where(x => x.FromRound == f.Round && x.Id > 0)) if (Monster(x.Id) is { State: LaneState.Waiting } m) Be(m, LaneState.Fighting, f);
        _news.Add(new(LaneNewsKind.RoundBegan, 0, 0, f.Id));
        // At a wizard there is no last round: the next ones are asked for in time.
        if (known.Winner is null && f.Round >= known.Rounds.Count - 2) Ask(f);
    }

    internal int HealthOf(int id) => id > 0 ? Monster(id)?.Health ?? 0 : Defender(id).Health;
    /// <summary>It heals its friends: a healer, or a minion with a heal among its spells.</summary>
    internal bool Heals(int id) => id > 0 ? Monster(id)?.Card.Kind == LaneKind.Heal
        : Defender(id).Minion is { } minion && _pack.Minions.First(m => m.Id == minion).Ways.SelectMany(w => w).SelectMany(s => s.Spells).Any(s => s.Effects.Any(e => e is HealEffect or HotEffect));
    public LaneDefender Defender(int id)
    {
        var side = _sides[PlayerOf(id)];
        return side.Wizard.Id == id ? side.Wizard : side.Guards.First(g => g.Id == id);
    }

    private void Land(LaneFight f, IReadOnlyDictionary<int, int> health)
    {
        foreach (var x in f.Fighters)
        {
            if (!health.TryGetValue(x.Id, out int left)) continue;
            left = Math.Max(0, left);
            if (x.Id > 0)
            {
                if (Monster(x.Id) is not { } m) continue;
                m.Health = left;
                if (left == 0) Fell(m, f);
                continue;
            }
            var d = Defender(x.Id);
            if (d.Health > left && d.Minion is null) _news.Add(new(LaneNewsKind.WizardHurt, x.Side, d.Id, f.Id));
            if (d.Health > 0 && left == 0 && d.Minion is not null)
            {
                d.Health = 0;
                _news.Add(new(LaneNewsKind.GuardFell, x.Side, d.Id, f.Id));
                if (Defenders(x.Side).All(g => g.Minion is null || g.Health == 0)) _news.Add(new(LaneNewsKind.WizardOpen, x.Side, 0, f.Id));
            }
            d.Health = left;
        }
    }

    private void Fell(LaneMonster m, LaneFight f)
    {
        _monsters.Remove(m);
        _news.Add(new(LaneNewsKind.Fell, m.Side, m.Id, f.Id));
    }

    /// <summary>A duel is over: whoever lost it is gone, also when only the last round decided it, and the winners walk on one after the other with the health they have left.</summary>
    private void Finish(LaneFight f)
    {
        int won = f.Work!.Result.Winner!.Value;
        _fights.Remove(f);
        _news.Add(new(LaneNewsKind.FightOver, won, 0, f.Id));
        foreach (var x in f.Fighters.Where(x => x.Side != won && x.Id > 0)) if (Monster(x.Id) is { } m) { m.Health = 0; Fell(m, f); }
        // A side spell that came too late, or behind one that ended the duel: the pips come back.
        var landed = f.Now!.Casts.Where(c => c.Thrower is not null).Select(c => (c.Thrower!.Value, c.SpellId)).ToList();
        foreach (var t in f.Thrown.Where(t => t.FromRound >= f.Round))
        {
            if (t.FromRound == f.Round && landed.Remove((t.Side, t.Spell))) continue;
            _sides[t.Player].Pips = Math.Min(LaneRules.MostPips, _sides[t.Player].Pips + LaneSpells.Of(t.Spell).Cost * LaneRules.Pip);
            _news.Add(new(LaneNewsKind.PipsBack, t.Side, t.Player, f.Id));
        }
        int i = 0;
        foreach (var x in f.Fighters.Where(x => x.Side == won && x.Id > 0))
            if (Monster(x.Id) is { } m)
            {
                m.At = Math.Clamp(f.At - m.Forward * LaneRules.Gap * i++, LaneRules.Start, LaneRules.Length - LaneRules.Start);
                Be(m, LaneState.Walking);
            }
        // Whoever stood waiting at it goes on, or attacks the wizard next.
        foreach (var m in _monsters.Where(m => m.Fight == f)) Be(m, f.Wizard is null ? LaneState.Walking : LaneState.Waiting);
    }

    private void Judge()
    {
        bool a = Team(0).All(p => p.Wizard.Health <= 0), b = Team(1).All(p => p.Wizard.Health <= 0);
        if (a || b) Over(a && b ? Draw : a ? 1 : 0);
    }

    private void Over(int result)
    {
        Result = result;
        _news.Add(new(LaneNewsKind.Over, result));
    }

    /// <summary>Somebody gives up, and their team with them.</summary>
    public void GiveUp(int player)
    {
        if (Result is null) Result = 1 - SideOf(player);
    }

    /// <summary>A number for the board as it is: two boards that differ have different ones.</summary>
    internal ulong Print()
    {
        ulong print = 14695981039346656037;
        foreach (char c in Text()) print = unchecked((print ^ c) * 1099511628211);
        return print;
    }

    /// <summary>Everything that decides how it goes on, as text: two matches with the same text are the same.</summary>
    internal string Text()
    {
        var s = new StringBuilder($"{Now} {Result}");
        foreach (var side in _sides) s.Append($" | {side.Pips} {side.Rested} {string.Join(',', side.Hand.Select(c => c.Id))} {string.Join(',', side.Pile.Select(c => c.Id))} {string.Join(',', side.Spells.Concat(side.SpellPile).Select(c => c.Id))} {side.Wizard.Health} {string.Join(',', side.Guards.Select(g => g.Health))}");
        foreach (var m in _monsters) s.Append($" | {m.Id} {m.Player} {m.Lane} {m.Card.Id} {m.Health} {m.At} {m.State} {m.Fight?.Id}");
        foreach (var f in _fights) s.Append($" | {f.Id} {f.Lane} {f.At} {f.Round} {f.Ends} {string.Join(',', f.Fighters.Select(x => $"{x.Id}:{x.Place}:{x.FromRound}"))} {string.Join(',', f.Thrown.Select(t => $"{t.FromRound}:{t.Player}:{t.Spell}:{t.Who}"))}");
        return s.ToString();
    }
}
