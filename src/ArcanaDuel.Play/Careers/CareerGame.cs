using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>Somebody else in the same world, as the screen shows them.</summary>
public sealed record CareerFriend(int Id, string Name, string School, int Level, string At, double X, int? Branch, double Depth, bool LooksLeft, bool Walks, bool InFight, IReadOnlyList<string> Wearing);

/// <summary>One career while it is played: the world, the own wizard in it, where it walks, and what it does there. Alone (<see cref="SoloCareer"/>) world and wizard are the same career; with friends the world is the
/// host's. The screens show it and pass on keys and clicks.</summary>
public abstract class CareerGame
{
    private readonly Dictionary<(string Place, int Visit, int Level, int Spot), FightSeatInfo> _leads = new();

    protected CareerGame(Career mine, ContentPack pack)
    {
        (Mine, Pack) = (mine, pack);
        Walker = new Walker(mine.X);
    }

    public ContentPack Pack { get; }
    /// <summary>The own career: the wizard, and what is cleared at home.</summary>
    public Career Mine { get; protected set; }
    /// <summary>The world as the own wizard stands in it: its <see cref="Career.At"/> is where this wizard is.</summary>
    public abstract Career World { get; }
    public abstract bool OwnsWorld { get; }
    public virtual IReadOnlyList<CareerFriend> Friends => Array.Empty<CareerFriend>();
    public Walker Walker { get; }
    public CareerPlace Place => CareerMap.For(World.At);

    /// <summary>A fight starts; the window plays it and gives back <see cref="Ended"/>.</summary>
    public event Action<CareerFight>? FightWanted;
    protected void WantFight(CareerFight fight) => FightWanted?.Invoke(fight);

    /// <summary>What is told to the player once: a career that could not be saved.</summary>
    public string? Trouble { get; set; }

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
    public virtual WalkSpot? Step(double seconds, int right, int down) => Walker.Step(seconds, right, down, World, Mine);

    public WalkSpot? Near => Walker.Near(World, Mine);

    /// <summary>Who stands on a spot of the path, or null.</summary>
    public FightSeatInfo? LeadOf(WalkSpot spot)
    {
        if (spot.Kind == SpotKind.Boss && Place.Boss is { } boss)
        {
            var who = Pack.CharacterById(boss);
            return new FightSeatInfo(who.Build.SchoolId, CareerDuels.LevelOf(World, Place.Id, CareerFightKind.Boss, 0), who.Build.Name, boss, RoguelikeKind.Boss, false, who.Roguelike?.Looks);
        }
        if (spot.Kind == SpotKind.Boss)
        {
            string id = RunEnemies.BossSeats(Arcs.For(Place.Stretch), 1)[0];
            var who = Pack.CharacterById(id);
            return new FightSeatInfo(who.Build.SchoolId, CareerLevels.BossLevel(Place.Stretch), who.Build.Name, id, RoguelikeKind.Boss, false, who.Roguelike?.Looks);
        }
        if (spot.Kind != SpotKind.Enemy) return null;
        var state = World.StateOf(World.At);
        var key = (World.At, state.Visit, state.Level, spot.Number);
        if (_leads.TryGetValue(key, out var known)) return known;
        if (_leads.Count > 60) _leads.Clear();
        return _leads[key] = CareerDuels.Lead(World, World.At, spot.Number, Pack);
    }

    /// <summary>Drinks a bottle between fights. Gives what to say.</summary>
    public string Drink()
    {
        if (RunPotion.WhyNot(Mine.Wizard, Pack) is { } why) return why;
        Change(Mine with { Wizard = RunPotion.Drink(Mine.Wizard, Pack) });
        return RunWords.PotionDrunk(Mine.Wizard);
    }

    public string? Rest()
    {
        if (CareerRules.WhyNotRest(World, Mine.Level, World.At) is { } why) return why;
        Change(CareerRules.Rest(Mine));
        return null;
    }

    /// <summary>The hidden character of this arc was found.</summary>
    public void Find(int arc)
    {
        if (!Mine.Found.Contains(arc)) Change(CareerRules.Find(Mine, arc));
    }
}

/// <summary>A career played alone: every step is written down at once.</summary>
public sealed class SoloCareer : CareerGame, IDisposable
{
    private readonly CareerStore _store;
    private readonly string _player;
    private readonly int _slot;
    private readonly IDisposable _held;
    private CareerFight? _fight;

    private SoloCareer(CareerStore store, string player, int slot, Career career, ContentPack pack, IDisposable held) : base(career, pack) =>
        (_store, _player, _slot, _held) = (store, player, slot, held);

    /// <summary>Opens a slot, or says why not: it is broken, or played in another window.</summary>
    public static (SoloCareer? Game, string? WhyNot) Open(CareerStore store, string player, int slot, ContentPack pack, Career? fresh = null)
    {
        if (store.Hold(player, slot) is not { } held) return (null, CareerWords.HeldElsewhere);
        var there = store.Load(player, slot);
        if ((fresh ?? there.Career) is not { } career)
        {
            held.Dispose();
            return (null, there.Problem ?? "This slot is empty.");
        }
        var game = new SoloCareer(store, player, slot, career, pack, held);
        if (fresh is not null) game.Save();
        else if (there.FromCopy) game.Trouble = CareerWords.FromCopy;
        return (game, null);
    }

    public int Slot => _slot;
    public override Career World => Mine;
    public override bool OwnsWorld => true;

    private void Save()
    {
        if (!_store.Save(_player, _slot, Mine)) Trouble = CareerWords.NotSaved;
    }

    public override void Change(Career mine)
    {
        Mine = mine;
        Keep();
    }

    public override void Keep()
    {
        Mine = Walker.Seen(Mine) with { X = Walker.Branch is { } b ? CareerWalk.SpotX(b) : Walker.X };
        Save();
    }

    public override string? Travel(string place)
    {
        if (CareerRules.WhyNotEnter(Mine, place) is { } why) return why;
        Mine = CareerRules.Enter(Mine, place);
        Walker.Put(place == CareerMap.Square ? 520 : 0);
        Keep();
        return null;
    }

    public override WalkSpot? Step(double seconds, int right, int down)
    {
        var met = base.Step(seconds, right, down);
        Mine = Walker.Seen(Mine);
        return met;
    }

    public override string? Fight(WalkSpot spot)
    {
        if (CareerWalk.FightOf(Mine, spot) is not var (kind, number)) return "Nobody is there.";
        if (CareerRules.WhyNotFight(Mine, Mine.Level, Mine.At, kind, number) is { } why) return why;
        return Begin(() => CareerDuels.Fight(Mine, new[] { new CoopPlayer(Mine.Wizard, _player) }, Mine.At, kind, number, Pack));
    }

    public override string? Bet(int gold, bool hard) => gold < 1 || gold > CareerDuels.MostBet(Mine) ? "You do not have that much to bet." : Begin(() => CareerDuels.BetFight(Mine, gold, hard, Pack));

    /// <summary>The dice of this fight are used up and written down before it begins, so closing the game does not bring the same one back.</summary>
    private string? Begin(Func<CareerFight> make)
    {
        if (Runs.DeckIsEmpty(Mine.Wizard, Pack)) return Runs.EmptyDeckWhy;
        var fight = make();
        Mine = CareerRules.Started(Mine);
        Keep();
        _fight = fight;
        WantFight(fight);
        return null;
    }

    /// <summary>The fight is over: won, or lost or fled.</summary>
    public CareerResult Ended(bool won, int? healthLeft, int? manaLeft)
    {
        var fight = _fight ?? throw new InvalidOperationException("There is no fight.");
        _fight = null;
        if (won && fight.Kind != CareerFightKind.Bet) Mine = CareerRules.Beat(Mine, fight);
        var result = CareerRules.After(Mine, fight, won, healthLeft, manaLeft, Pack);
        Mine = result.Career;
        if (Mine.At == CareerMap.Square) Walker.Put(fight.Kind == CareerFightKind.Bet ? 2360 : 520);
        Keep();
        return result with { Career = Mine };
    }

    public void Dispose()
    {
        Keep();
        _held.Dispose();
    }
}
