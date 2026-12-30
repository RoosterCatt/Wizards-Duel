using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>Somebody else in the same world, as the screen shows them.</summary>
public sealed record CareerFriend(int Id, string Name, string School, int Level, string At, double X, double Z, bool LooksLeft, bool Walks, bool InFight, IReadOnlyList<string> Wearing)
{
    /// <summary>Their line was lost, and their place is kept for a while.</summary>
    public bool IsAway { get; init; }
    /// <summary>The badge they wear under their name, or null.</summary>
    public string? Badge { get; init; }
}

/// <summary>A fight with friends that is on in this world: others see its circle and come into it by walking in (user, 2026-12-23).</summary>
/// <param name="CanJoin">A place is free, and the fight takes others in.</param>
public sealed record RunningFight(int Id, string Place, double X, double Z, IReadOnlyList<string> Who, bool CanJoin);

/// <summary>One career while it is played: the world, the own wizard in it, where it walks, and what it does there. Alone (<see cref="SoloCareer"/>) world and wizard are the same career; with friends the world is the
/// host's. The screens show it and pass on keys and clicks.</summary>
public abstract class CareerGame : ISpeedVotes
{
    private readonly Dictionary<(string Place, int Visit, int Level, int Spot), FightSeatInfo> _leads = new();

    protected CareerGame(Career mine, ContentPack pack)
    {
        (Mine, Pack) = (mine, CareerGear.Packed(pack));
        Walker = new Walker(mine.X, mine.Z) { Totems = CareerNumbers.Of(pack).Totems, Moves = _rounds.Of };
        if (CareerWalk.Deep) Walker.PutDeep(mine.At, mine.X, mine.Z);
    }

    public ContentPack Pack { get; }
    /// <summary>The cards and creatures of the world: the host's.</summary>
    public virtual ContentPack WorldPack => Pack;
    /// <summary>The own career: the wizard, and what is cleared at home.</summary>
    public Career Mine { get; protected set; }
    /// <summary>The world as the own wizard stands in it: its <see cref="Career.At"/> is where this wizard is.</summary>
    public abstract Career World { get; }
    public abstract bool OwnsWorld { get; }
    public virtual IReadOnlyList<CareerFriend> Friends => Array.Empty<CareerFriend>();
    /// <summary>The badge this player wears, shown on their own plate. The window says it. Null = none.</summary>
    public string? Badge { get; set; }
    public Walker Walker { get; protected init; }
    /// <summary>The wisps of the place, for this wizard only.</summary>
    public CareerWisps Wisps { get; } = new();
    /// <summary>The numbers of this world: the host's.</summary>
    public CareerNumbers Numbers => CareerNumbers.Of(WorldPack);
    /// <summary>What stands in the place, where it is now.</summary>
    public IReadOnlyList<WalkSpot> Spots => CareerWalk.Deep ? CareerWalk.Spots(World.At, Numbers.Totems).Select(_rounds.Of).ToArray() : CareerWalk.Spots(World.At, Numbers.Totems);
    private protected readonly FoeRounds _rounds = new();
    /// <summary>A wisp was caught; true = a blue one, for mana.</summary>
    public event Action<bool>? Caught;
    public CareerPlace Place => CareerMap.For(World.At);

    /// <summary>A fight starts; the window plays it and gives back <see cref="Ended"/>.</summary>
    public event Action<CareerFight>? FightWanted;
    protected void WantFight(CareerFight fight, DuelSession? session = null)
    {
        Session = session;
        FightWanted?.Invoke(fight);
    }
    /// <summary>The duel of the fight that was wanted last, when others are in it too; null = the window starts it itself.</summary>
    public DuelSession? Session { get; private set; }

    /// <summary>The fights of others that are on.</summary>
    public virtual IReadOnlyList<RunningFight> Running => Array.Empty<RunningFight>();
    /// <summary>Goes into a running fight. Gives why not, or null; with friends the answer may come later (<see cref="Trouble"/>).</summary>
    public virtual string? Join(RunningFight fight) => "Nobody fights here.";
    private readonly Dictionary<int, bool> _inside = new();

    /// <summary>Walking into the circle of a fight joins it. Whoever stands in it when it begins has to step out first.</summary>
    private void WalkIn()
    {
        var here = Running.Where(f => f.Place == World.At).ToArray();
        foreach (int over in _inside.Keys.Where(id => here.All(f => f.Id != id)).ToArray()) _inside.Remove(over);
        foreach (var fight in here)
        {
            bool now = Walker.Away(fight.X, fight.Z) < CareerWalk.Circle, was = _inside.GetValueOrDefault(fight.Id, true);
            _inside[fight.Id] = now;
            if (now && !was && Join(fight) is { Length: > 0 } why) Trouble = why;
        }
    }

    /// <summary>What the friends say about the speed of the fight here (<see cref="LobbyEvent.SpeedProposed"/>, <see cref="LobbyEvent.SpeedSettled"/>, <see cref="LobbyEvent.SpeedsDiffer"/>).</summary>
    public event Action<LobbyEvent>? SpeedSaid;
    private protected void HeardSpeed(NetMessage message)
    {
        if (SpeedTable.Heard(message) is { } said) SpeedSaid?.Invoke(said);
    }
    public void ShowsAt(PlaySpeed speed) => AboutSpeed(id => new NetMessage.SpeedShown(id, speed));
    public void PickSpeed(PlaySpeed speed) => AboutSpeed(id => new NetMessage.SpeedPick(id, speed));
    public void ProposeSpeed(PlaySpeed speed) => AboutSpeed(id => new NetMessage.SpeedWish(id, speed));
    public void VoteSpeed(bool yes) => AboutSpeed(id => new NetMessage.SpeedVote(id, yes));
    /// <summary>Tells the host about the speed of the fight with friends that is on; alone there is nobody to tell.</summary>
    private protected virtual void AboutSpeed(Func<int, NetMessage> says) { }

    /// <summary>Something lies over the world here (a page, a question), so no friend's fight pulls this wizard in.</summary>
    public bool Busy { get => _busy || Room is not null; set => _busy = value; }       // nobody is pulled out of a house into a fight
    private bool _busy;
    /// <summary>Takes what came from the others. The window calls it often, whatever it shows; every event comes out of it.</summary>
    public virtual void Pump() { }

    /// <summary>What is told to the player once: a career that could not be saved.</summary>
    public virtual string? Trouble { get; set; }

    /// <summary>Goes to a place of the map. Gives why not, or null.</summary>
    public abstract string? Travel(string place);
    /// <summary>Starts the fight a spot stands for. Gives why not, or null.</summary>
    public abstract string? Fight(WalkSpot spot);
    public abstract string? Bet(int gold, bool hard);
    /// <summary>The own wizard changed: something learned, worn, bought, filled.</summary>
    public abstract void Change(Career mine);
    /// <summary>Writes the career down with the place it stands at.</summary>
    public abstract void Keep();

    /// <summary>A moment of walking. Gives the thing it ran into or was sent to.</summary>
    public virtual WalkSpot? Step(double seconds, int right, int down)
    {
        var (world, numbers) = (World, Numbers);
        var state = world.StateOf(world.At);
        _pushes = null;
        if (Room is { } room) { _rounds.Calm(); room.StepRoom(seconds, right, down, Mine); return null; }
        var caught = _rounds.Step(seconds, world, Mine, Walker, numbers.Totems, Running);
        // Whoever stands still is caught by an enemy that came for them.
        var met = Walker.Step(seconds, right, down, world, Mine) ?? caught;
        if (CareerWalk.Deep && down < 0 && met is null) _pushes = PlaceLayout.Of(world.At).Entrance(Walker.X, Walker.Z, Math.Cos(Walker.Turn * Math.PI / 180), Math.Sin(Walker.Turn * Math.PI / 180));
        Wisps.In($"{world.At} {state.Visit}", Place.Kind == PlaceKind.Square ? 0 : numbers.Wisps, RunSeeds.For(Mine.Wizard.Seed, state.Visit, CareerMap.All.TakeWhile(p => p.Id != world.At).Count(), "careerwisps"), !Mine.Wizard.ManaOff, world.At);
        foreach (var wisp in Wisps.Step(seconds, Walker.X, Walker.Z, CareerRules.NeedsHealth(Mine), CareerRules.NeedsMana(Mine)))
        {
            Change(CareerRules.Catch(Mine, wisp.IsMana, numbers, Pack));
            Caught?.Invoke(wisp.IsMana);
        }
        WalkIn();
        return met;
    }

    public WalkSpot? Near => Room is not { } room ? Walker.Near(World, Mine) : Resident is { } who && room.Away(who.X, who.Z) <= CareerWalk.Reach ? who : null;

    /// <summary>The one who lives in the house the wizard is in, or null.</summary>
    public WalkSpot? Resident => House is { } house ? CareerPeople.In(house.Inside!, house.Home, World.At) : null;

    // ---- houses to walk into. The wizard stays before the door for the world and everybody in it; only here it walks in the room.

    /// <summary>The wizard in a house, whose room is its <see cref="Walker.Place"/>; null = it is outside.</summary>
    public Walker? Room { get; private protected set; }
    /// <summary>The house the wizard is in, or null.</summary>
    public LaidThing? House { get; private protected set; }
    /// <summary>The wizard where it is seen: in the house, or outside.</summary>
    public Walker Feet => Room ?? Walker;

    /// <summary>The wizard has walked to a door: that of a house, or the way out.</summary>
    public bool AtDoor => CareerWalk.Deep && (Room is { } room ? room.X < -960 && Math.Abs(room.Z) < 260 : DoorHere is not null);
    private LaidThing? DoorHere => PlaceLayout.Of(World.At).DoorAt(Walker.X, Walker.Z) ?? _pushes;
    /// <summary>The house whose front it walks against now.</summary>
    private LaidThing? _pushes;

    /// <summary>Comes into a place.</summary>
    /// <param name="through">By a world door: the wizard comes out of the world door of that place, in its big building (user, 2026-12-25: "it should take you to that world door", not "in the middle of the street").</param>
    protected void PutIn(string place, bool through = false)
    {
        (Room, House, _pushes) = (null, null, null);
        _rounds.Calm();
        if (!CareerWalk.Deep) { Walker.Put(place == CareerMap.Square ? 520 : 0); return; }
        Walker.PutAtHall(place);
        if (!through || PlaceLayout.Of(place).Things.FirstOrDefault(t => t.Home == "world-door") is not { Inside: { } inside } hall || CareerPeople.In(inside, hall.Home, place) is not { } door) return;
        double way = Math.Atan2(-door.Z, -door.X);           // to the middle of the room
        var room = new Walker();
        room.PutDeep(inside, door.X + Math.Cos(way) * CareerWalk.Reach * .85, door.Z + Math.Sin(way) * CareerWalk.Reach * .85);
        room.TurnTo(way * 180 / Math.PI, 360);
        (Room, House) = (room, hall);
    }

    /// <summary>Goes through the door it stands at. False when there is none.</summary>
    public bool Pass()
    {
        if (!AtDoor) return false;
        if (Room is not null) { (Room, House) = (null, null); return true; }
        var house = DoorHere!;
        _pushes = null;
        var (x, z) = house.Before(230);
        Walker.PutDeep(World.At, x, z);
        Walker.TurnTo(house.Turn, 360);                 // it comes out looking away from the house
        var room = new Walker();
        room.PutDeep(house.Inside!);
        (Room, House) = (room, house);
        return true;
    }

    /// <summary>The wizard stands where the colours of a deep place end, and can colour the next part.</summary>
    public bool CanColour => CareerWalk.Deep && Room is null && CareerWalk.Coloured(World) is var end && end < PlaceLayout.Of(World.At).MaxX && Walker.X >= end - CareerWalk.Before - 200;

    /// <summary>Colours the next part of the place. Gives from where to where, or null when the wizard does not stand there.</summary>
    public (double From, double To)? Colour()
    {
        if (!CanColour) return null;
        double from = CareerWalk.Coloured(World), to = PlaceLayout.Of(World.At).Parts.First(p => p > from + 1000 || p > PlaceLayout.Of(World.At).MaxX);
        SeenTo(to);
        Keep();
        return (from, to);
    }

    /// <summary>The place of the wizard has its colours up to there.</summary>
    protected abstract void SeenTo(double x);

    /// <summary>Who stands on a spot of the path, or null.</summary>
    public FightSeatInfo? LeadOf(WalkSpot spot)
    {
        if (spot.Kind == SpotKind.Boss && Place.Boss is { } boss)
        {
            var who = WorldPack.CharacterById(boss);
            return new FightSeatInfo(who.Build.SchoolId, CareerDuels.LevelOf(World, Place.Id, CareerFightKind.Boss, 0), who.Build.Name, boss, RoguelikeKind.Boss, false, who.Roguelike?.Looks);
        }
        if (spot.Kind == SpotKind.Boss)
        {
            string id = RunEnemies.BossSeats(Arcs.For(Place.Stretch), 1)[0];
            var who = WorldPack.CharacterById(id);
            return new FightSeatInfo(who.Build.SchoolId, CareerLevels.BossLevel(Place.Stretch), who.Build.Name, id, RoguelikeKind.Boss, false, who.Roguelike?.Looks);
        }
        return spot.Kind == SpotKind.Enemy ? LeadAt(spot.Number) : null;
    }

    private FightSeatInfo LeadAt(int spot)
    {
        var state = World.StateOf(World.At);
        var key = (World.At, state.Visit, state.Level, spot);
        if (_leads.TryGetValue(key, out var known)) return known;
        if (_leads.Count > 60) _leads.Clear();
        return _leads[key] = CareerDuels.Lead(World, World.At, spot, WorldPack);
    }

    /// <summary>The name of who stands on a spot of the road.</summary>
    public string? NameAt(int spot) => LeadAt(spot).Name;

    // ---- mark and recall (user, 2026-12-27) ----

    /// <summary>The spell that marks where the wizard stands. Gives why not, or null.</summary>
    public string? SetMark()
    {
        if (CareerRecall.WhyNotPay(Mine, CareerRecall.MarkPercent, Pack) is { } why) return why;
        Change(CareerRecall.Pay(Mine, CareerRecall.MarkPercent, Pack) with { Mark = new CareerMark(World.At, Math.Round(Walker.X), Math.Round(Walker.Z)) });
        return null;
    }

    /// <summary>The spell that brings the wizard to its mark, or home to Inkwell Square. Gives why not, or null.</summary>
    public string? Recall(bool home)
    {
        if (WhyNotRecall(home) is { } why) return why;
        var mark = home ? null : Mine.Mark;
        string place = mark?.Place ?? CareerMap.Square;
        bool far = place != World.At;
        if (far && Travel(place) is { } shut) return shut;
        PutIn(place);
        // A friend's world may not have its colours there yet: then it stays where one comes in.
        if (mark is not null && (!CareerWalk.Deep || mark.X <= CareerWalk.Coloured(World) - CareerWalk.Before)) Walker.Put(mark.X, mark.Z);
        Change(CareerRecall.Pay(Mine, CareerRecall.RecallPercent, Pack));          // also home, after the square has made everybody well (user, 2026-12-30: "it should cost mana to return back home or to a marked spot")
        return null;
    }

    public string? WhyNotRecall(bool home) => !home && (Mine.Mark is not { } mark || !CareerMap.Knows(mark.Place)) ? "You have not marked a place yet."
        : CareerRules.WhyNotEnter(World, home ? CareerMap.Square : Mine.Mark!.Place) ?? CareerRecall.WhyNotPay(Mine, CareerRecall.RecallPercent, Pack);

    /// <summary>Drinks a bottle between fights. Gives what to say.</summary>
    public string Drink()
    {
        if (RunPotion.WhyNot(Mine.Wizard, Pack) is { } why) return why;
        Change(Mine with { Wizard = RunPotion.Drink(Mine.Wizard, Pack) });
        return RunWords.PotionDrunk(Mine.Wizard);
    }

    /// <summary>Rests at a totem. Gives why not, or null.</summary>
    public string? Rest(int totem)
    {
        if (CareerRules.WhyNotTotem(Mine, World.At, totem, Numbers) is { } why) return why;
        Change(CareerRules.UseTotem(Mine, World.At, totem, Numbers));
        return null;
    }

    // ---- spell cards in the bazaar ----

    /// <summary>What others (and the wizard itself) sold in this world.</summary>
    public IReadOnlyList<MarketCard> Market => World.Market.Where(m => WorldPack.AnySpell(m.Spell) is { Level: not null } && Pack.AnySpell(m.Spell) is not null).ToArray();

    /// <summary>Buys one of the bazaar's own cards. Gives why not, or null.</summary>
    public string? Buy(MarketOffer offer)
    {
        if (CareerMarket.WhyNotPay(Mine, offer.Price) is { } why) return why;
        Change(CareerMarket.Buy(Mine, offer));
        return null;
    }

    /// <summary>Buys a card somebody sold. Gives why not, or null; with friends it may turn out later that somebody was faster (<see cref="Trouble"/>).</summary>
    public abstract string? Buy(MarketCard card);
    /// <summary>Sells a card: it lies in this world's bazaar then.</summary>
    public abstract string? Sell(string spell);

    /// <summary>The hidden character of this arc was found.</summary>
    public void Find(int arc)
    {
        if (!Mine.Found.Contains(arc)) Change(CareerRules.Find(Mine, arc));
    }
}

/// <summary>A career of a slot: its wizard is written down after every step, and nobody waits for the disk (<see cref="CareerStore.SaveSoon"/>).</summary>
public abstract class SlotCareer : CareerGame, IDisposable
{
    private readonly CareerStore _store;
    private readonly IDisposable _held;

    /// <summary>A slot that was opened: what the window needs to play it.</summary>
    protected internal sealed record Opened(CareerStore Store, string Player, int Slot, Career Career, IDisposable Held, bool IsFresh, bool FromCopy);

    private protected SlotCareer(Opened slot, ContentPack pack) : base(CareerGear.Ruled(slot.Career, pack), pack)
    {
        (_store, _held, Player, Slot) = (slot.Store, slot.Held, slot.Player, slot.Slot);
        if (slot.FromCopy) Trouble = CareerWords.FromCopy;
    }

    public string Player { get; }
    public int Slot { get; }

    /// <summary>The fight that is on, until its end is told.</summary>
    public CareerFight? Fighting { get; protected set; }
    public bool InFight => Fighting is not null;

    /// <summary>Takes a slot, or says why not: it is broken, or played in another window.</summary>
    private protected static (Opened? Slot, string? WhyNot) Take(CareerStore store, string player, int slot, Career? fresh = null)
    {
        if (store.Hold(player, slot) is not { } held) return (null, CareerWords.HeldElsewhere);
        var there = store.Load(player, slot);
        if ((fresh ?? there.Career) is { } career) return (new Opened(store, player, slot, career, held, fresh is not null, fresh is null && there.FromCopy), null);
        held.Dispose();
        return (null, there.Problem ?? "This slot is empty.");
    }

    private int _notSaved;       // set by the thread that writes

    private protected void Save() => _store.SaveSoon(Player, Slot, Mine, saved => { if (!saved) Interlocked.Exchange(ref _notSaved, 1); });

    public override string? Trouble
    {
        get
        {
            if (Interlocked.Exchange(ref _notSaved, 0) == 1) base.Trouble = CareerWords.NotSaved;
            return base.Trouble;
        }
        set => base.Trouble = value;
    }

    public override void Change(Career mine)
    {
        Mine = mine;
        Keep();
    }

    public override string? Bet(int gold, bool hard) => InFight ? "" : gold < 1 || gold > CareerDuels.MostBet(Mine) ? "You do not have that much to bet." : Begin(() => CareerDuels.BetFight(Mine, gold, hard, Pack));

    /// <summary>The dice of this fight are used up and written down before it begins, so closing the game does not bring the same one back.</summary>
    private protected string? Begin(Func<CareerFight> make)
    {
        if (Runs.DeckIsEmpty(Mine.Wizard, Pack)) return Runs.EmptyDeckWhy;
        var fight = make();
        Mine = CareerRules.Started(Mine);
        Fighting = fight;
        Keep();
        WantFight(fight);
        return null;
    }

    /// <summary>The fight is over here: won, or lost or fled. <paramref name="counts"/>: false when it was fled or broke off, so friends who are still in it may end it otherwise.</summary>
    public abstract CareerResult Ended(bool won, int? healthLeft, int? manaLeft, bool counts = true);

    /// <summary>Where the wizard stands when it comes back to the square: at the bets after a bet, else at the bell.</summary>
    private protected static double Home(CareerFight fight) => fight.Kind == CareerFightKind.Bet ? 2360 : 520;

    /// <summary>Comes back to the square after a fight.</summary>
    private protected void PutHome(CareerFight fight)
    {
        (Room, House) = (null, null);
        if (CareerWalk.Deep && fight.Kind == CareerFightKind.Bet) Walker.PutBefore(CareerMap.Square, SpotKind.Bets);
        else if (CareerWalk.Deep) Walker.PutAtHall(CareerMap.Square);
        else Walker.Put(Home(fight));
    }

    /// <summary>What a fight gives the own wizard (<see cref="CareerRules.After"/>). Whoever walked into a running fight sits behind those it began with.</summary>
    private protected CareerResult After(CareerFight fight, bool won, int? healthLeft, int? manaLeft)
    {
        _rounds.Calm();
        var result = CareerRules.After(Mine, fight, won, healthLeft, manaLeft, Pack, Numbers);
        bool joined = fight.Kind != CareerFightKind.Bet && Session is { } session && session.Own.Position >= fight.Duel.Plan.SideA.Count;
        return won && joined ? result with { Career = result.Career with { WonLate = true } } : result;
    }

    public virtual void Dispose()
    {
        Keep();
        _store.Settle(Player, Slot);
        _held.Dispose();
    }
}

/// <summary>A career played in its own world.</summary>
public class SoloCareer : SlotCareer
{
    private protected SoloCareer(Opened slot, ContentPack pack) : base(slot, pack)
    {
        if (slot.IsFresh) Save();
    }

    /// <summary>Opens a slot, or says why not: it is broken, or played in another window.</summary>
    public static (SoloCareer? Game, string? WhyNot) Open(CareerStore store, string player, int slot, ContentPack pack, Career? fresh = null) =>
        Take(store, player, slot, fresh) is var (opened, why) && opened is not null ? (new SoloCareer(opened, pack), null) : (null, why);

    public override Career World => Mine;
    public override bool OwnsWorld => true;

    public override void Keep()
    {
        Mine = Walker.Seen(Mine) with { X = Walker.X, Z = Walker.Z };
        Save();
    }

    public override string? Travel(string place)
    {
        if (CareerRules.WhyNotEnter(Mine, place) is { } why) return why;
        Mine = Enter(place);
        PutIn(place, through: true);
        Keep();
        return null;
    }

    /// <summary>The world after its owner went to a place.</summary>
    private protected virtual Career Enter(string place) => CareerRules.Enter(Mine, place);

    protected override void SeenTo(double x) => Mine = Mine.With(Mine.At, Mine.StateOf(Mine.At) with { Seen = x });

    public override WalkSpot? Step(double seconds, int right, int down)
    {
        var met = base.Step(seconds, right, down);
        Mine = Walker.Seen(Mine);
        return met;
    }

    public override string? Buy(MarketCard card)
    {
        if (Mine.Market.All(m => m.Id != card.Id)) return CareerWords.CardGone;
        int price = CareerMarket.BuyPrice(Mine, Pack, Pack.AnySpell(card.Spell)!);
        if (CareerMarket.WhyNotPay(Mine, price) is { } why) return why;
        Change(CareerMarket.Pay(CareerMarket.Take(Mine, card.Id), card.Spell, price));
        return null;
    }

    public override string? Sell(string spell)
    {
        if (CareerMarket.WhyNotSell(Mine, spell, Pack) is { } why) return why;
        Change(CareerMarket.Put(CareerMarket.Sell(Mine, spell, Pack), spell, Player));
        return null;
    }

    public override string? Fight(WalkSpot spot)
    {
        if (CareerWalk.FightOf(Mine, spot) is not var (kind, number)) return "Nobody is there.";
        if (CareerRules.WhyNotFight(Mine, Mine.Level, Mine.At, kind, number, NameAt) is { } why) return why;
        return Begin(() => CareerDuels.Fight(Mine, new[] { new CoopPlayer(Mine.Wizard, Player) }, Mine.At, kind, number, Pack));
    }

    public override CareerResult Ended(bool won, int? healthLeft, int? manaLeft, bool counts = true)
    {
        var fight = Fighting ?? throw new InvalidOperationException("There is no fight.");
        Fighting = null;
        if (won && fight.Kind != CareerFightKind.Bet) Mine = CareerRules.Beat(Mine, fight);
        var result = After(fight, won, healthLeft, manaLeft);
        Mine = result.Career;
        if (Mine.At == CareerMap.Square) PutHome(fight);
        Keep();
        return result with { Career = Mine };
    }
}
