using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What a fight did to one wizard's career. <see cref="Opened"/>: places that opened with it. <see cref="GearPicks"/>: lists of pieces, one to take from each.
/// <see cref="Counts"/>: false when a cleared place stays open at home (its islands are missing there).</summary>
public sealed record CareerResult(Career Career, bool Won, long Xp, int Gold, IReadOnlyList<int> Levels, IReadOnlyList<CareerPlace> Opened, IReadOnlyList<IReadOnlyList<string>> GearPicks, bool Cleared, bool Counts);

/// <summary>The steps of a career. Every one gives a new career and leaves the old as it was. In a world with friends the place's state is the host's (<c>world</c>); XP, gold and gear go to everybody's own wizard.</summary>
public static class CareerRules
{
    /// <summary>One in so many won path fights drops a piece of gear.</summary>
    public const double DropChance = 0.20;

    // ---- going somewhere ----

    /// <summary>Why the place can not be entered, or null.</summary>
    public static string? WhyNotEnter(Career career, string place) => CareerMap.Missing(career, place) is { Count: > 0 } missing ? $"Clear {And(missing.Select(m => m.Name))} first." : null;

    /// <summary>What to ask before an arc is entered below its level, or null.</summary>
    public static string? Warning(Career career, string place) =>
        CareerMap.For(place) is { Kind: PlaceKind.Arc } arc && career.Level < CareerLevels.BossLevel(arc.Stretch)
            ? $"{arc.Name} is made for level {CareerLevels.BossLevel(arc.Stretch)} and you are level {career.Level}. Go in anyway?" : null;

    /// <summary>What to say to somebody who joins a world that is further along than their own, or null.</summary>
    public static string? JoinWarning(Career mine, Career world, string place)
    {
        if (CareerMap.IsOpen(mine, place)) return null;
        string name = CareerMap.For(place).Name;
        return $"This world is further along than yours. You keep the XP, gold and items you earn, but {name} won't be cleared in your own world. You still have to clear {And(CareerMap.Missing(mine, place).Select(m => m.Name))} there.";
    }

    /// <summary>The world after its owner walked into a place: a new visit, with everybody back on the paths. The first visit sets the island's level by <paramref name="party"/> (the owner first).</summary>
    public static Career Enter(Career world, string place, IReadOnlyList<int>? party = null, PartyLevel choice = PartyLevel.Average)
    {
        if (place == CareerMap.Square) return ToSquare(world);
        if (WhyNotEnter(world, place) is { } why) throw new InvalidOperationException(why);
        var state = world.StateOf(place);
        int level = state.Level > 0 ? state.Level : CareerMap.For(place).Kind == PlaceKind.Arc ? CareerLevels.BossLevel(CareerMap.For(place).Stretch)
            : CareerLevels.IslandLevel(party ?? new[] { world.Level }, choice, CareerLevels.Limit(world));
        return (world with { At = place, Trips = world.Trips + 1, Rerolls = 0, X = 0 }).With(place, state with { Level = level, Visit = state.Visit + 1, Beaten = Array.Empty<int>(), Rooms = 0 });
    }

    /// <summary>Back in Inkwell Square, where everybody gets well: health and mana are full.</summary>
    public static Career ToSquare(Career career) =>
        Rest(career) with { At = CareerMap.Square, X = 0 };

    // ---- on an island ----

    public static bool IsBeaten(Career world, string place, int spot) => world.StateOf(place).Beaten.Contains(spot);

    /// <summary>True when nobody stands in the way at this spot: beaten, or far enough below the wizard to let it walk past.</summary>
    public static bool IsClear(Career world, int wizardLevel, string place, int spot) =>
        IsBeaten(world, place, spot) || CareerLevels.WalksPast(wizardLevel, CareerDuels.LevelOf(world, place, CareerFightKind.Path, spot));

    /// <summary>True when nobody stands on the way to the dungeon. An arc has no road.</summary>
    public static bool RoadIsClear(Career world, int wizardLevel, string place) => CareerMap.For(place).Kind == PlaceKind.Arc
        || Enumerable.Range(0, CareerLevels.PathSpots).All(s => CareerDuels.Branches.Contains(s) || IsClear(world, wizardLevel, place, s));

    /// <summary>In <see cref="PlaceState.Beaten"/>: the boss was beaten in this visit.</summary>
    public const int BossSpot = 200;

    /// <summary>Why the wizard can not rest at the campfire, or null. It burns at the end of the road before the dungeon is begun, and again before the boss. (Ours: without it the wounds of a whole island meet the boss.)</summary>
    public static string? WhyNotRest(Career world, int wizardLevel, string place)
    {
        var state = world.StateOf(place);
        if (state.Rooms >= CareerLevels.DungeonRooms) return null;
        return state.Rooms > 0 ? "It burns again when the dungeon is cleared." : RoadIsClear(world, wizardLevel, place) ? null : "Somebody still stands on the road.";
    }

    /// <summary>A wizard after the campfire: health and mana are full.</summary>
    public static Career Rest(Career mine) => mine with { Wizard = mine.Wizard with { Health = RunGear.MaxHealth(mine.Wizard), Mana = null } };

    /// <summary>Why this fight can not start, or null.</summary>
    public static string? WhyNotFight(Career world, int wizardLevel, string place, CareerFightKind kind, int number)
    {
        var state = world.StateOf(place);
        var at = CareerMap.For(place).Kind;
        if (at == PlaceKind.Square) return "Nobody is there.";
        bool island = at != PlaceKind.Arc;
        switch (kind)
        {
            case CareerFightKind.Path:
                return !island || number is < 0 or >= CareerLevels.PathSpots ? "Nobody is there." : IsBeaten(world, place, number) ? "They are beaten already." : null;
            case CareerFightKind.Room:
                if (number != state.Rooms) return number < state.Rooms ? "This room is empty." : "The room before it comes first.";
                return RoadIsClear(world, wizardLevel, place) ? null : "Somebody still stands on the road.";
            case CareerFightKind.Boss:
                return state.Rooms < CareerLevels.DungeonRooms ? "Clear the dungeon first." : IsBeaten(world, place, BossSpot) ? "They are beaten already." : null;
            default:
                return null;
        }
    }

    /// <summary>The world with one fight more started: its dice are used up, also when the game closes in the middle.</summary>
    public static Career Started(Career world) => world with { Fights = world.Fights + 1 };

    /// <summary>The world after a won fight: who was beaten, the rooms done, the place cleared.</summary>
    public static Career Beat(Career world, CareerFight fight)
    {
        var state = world.StateOf(fight.Place);
        return fight.Kind switch
        {
            CareerFightKind.Path => world.With(fight.Place, state with { Beaten = state.Beaten.Append(fight.Number).Distinct().ToArray() }),
            CareerFightKind.Room => world.With(fight.Place, state with { Rooms = Math.Max(state.Rooms, fight.Number + 1) }),
            CareerFightKind.Boss => world.With(fight.Place, state with { Beaten = state.Beaten.Append(BossSpot).Distinct().ToArray() }),
            _ => world,
        };
    }

    /// <summary>What a finished fight gives <paramref name="mine"/>, one wizard who fought in it. The place counts for it only when it is open in its own world. A lost fight or one that was fled ends in the square,
    /// at full health and with all its gold; only a bet can lose gold.</summary>
    public static CareerResult After(Career mine, CareerFight fight, bool won, int? healthLeft, int? manaLeft, ContentPack pack)
    {
        var none = Array.Empty<CareerPlace>();
        var noGear = Array.Empty<IReadOnlyList<string>>();
        if (fight.Kind == CareerFightKind.Bet)
        {
            int moved = won ? fight.Bet : -Math.Min(fight.Bet, mine.Wizard.Gold);
            return new CareerResult(ToSquare(mine with { Wizard = mine.Wizard with { Gold = mine.Wizard.Gold + moved } }), won, 0, moved, Array.Empty<int>(), none, noGear, false, true);
        }
        if (!won) return new CareerResult(ToSquare(mine), false, 0, 0, Array.Empty<int>(), none, noGear, false, true);

        var place = CareerMap.For(fight.Place);
        bool boss = fight.Kind == CareerFightKind.Boss;
        int most = RunGear.MaxHealth(mine.Wizard);
        int health = healthLeft is not { } left ? mine.Wizard.Health : left > 0 ? Math.Min(left, most) : RunCoop.ReturnHealth(most);
        var wizard = RunGear.WithManaBack(mine.Wizard with { Health = health, Mana = manaLeft ?? mine.Wizard.Mana }, pack);
        long xp = CareerLevels.Xp(place.Stretch, fight.Level, mine.Level, boss);
        if (fight.Elite) xp += xp / 2;                         // as in the roguelike: an elite is worth half as much again
        int gold = (int)Math.Round((RunEvents.GoldBase + fight.Level) * fight.Paid * RunEvents.GoldMultiplier, MidpointRounding.AwayFromZero);
        var (gained, levels) = RunLevels.Gain(wizard, xp);
        gained = gained with { Gold = gained.Gold + gold };

        var after = mine with { Wizard = gained };
        bool counts = CareerMap.IsOpen(mine, fight.Place), first = boss && counts && !mine.IsCleared(fight.Place);
        IReadOnlyList<CareerPlace> opened = none;
        if (first)
        {
            var before = CareerMap.All.Where(p => CareerMap.IsOpen(mine, p.Id)).Select(p => p.Id).ToHashSet();
            var state = after.StateOf(fight.Place);
            after = after.With(fight.Place, state with { Cleared = true, Level = Math.Max(1, state.Level) });
            if (place.Kind == PlaceKind.Arc)
            {
                while (after.Level < CareerLevels.EndLevel(place.Stretch))
                {
                    var (up, more) = RunLevels.Gain(after.Wizard, RunLevels.XpFor(after.Level) - after.Wizard.Xp);
                    after = after with { Wizard = up };
                    levels = levels.Concat(more).ToArray();
                }
                after = after with { Wizard = RunPotion.WithOneMore(after.Wizard) };
            }
            opened = CareerMap.All.Where(p => !before.Contains(p.Id) && CareerMap.IsOpen(after, p.Id)).ToArray();
        }
        return new CareerResult(after, true, xp, gold, levels, opened, Gear(after, fight, pack), boss, counts);
    }

    /// <summary>The gear a won fight offers: a piece now and then on the path, two picks of three after the last room of a dungeon, one of three from a boss.</summary>
    private static IReadOnlyList<IReadOnlyList<string>> Gear(Career mine, CareerFight fight, ContentPack pack)
    {
        var run = mine.Wizard with { Seed = RunSeeds.For(mine.Wizard.Seed, 0, fight.Duel.Plan.Seed, "careergear") };
        var node = new MapNode(0, 2, 0, EventKind.Dungeon, fight.Level, Array.Empty<int>());
        return fight.Kind switch
        {
            CareerFightKind.Path when new SeededRandom(RunSeeds.For(run.Seed, 0, 0, "drop")).NextDouble() < DropChance => Some(RunGear.ChestPieces(run, node, pack).Take(1).ToArray()),
            CareerFightKind.Room when fight.Number == CareerLevels.DungeonRooms - 1 => RunGear.DungeonPieces(run, node, pack).Where(l => l.Count > 0).ToArray(),
            CareerFightKind.Boss => Some(RunGear.DungeonPieces(run, node, pack)[0]),
            _ => Array.Empty<IReadOnlyList<string>>(),
        };

        static IReadOnlyList<IReadOnlyList<string>> Some(IReadOnlyList<string> list) => list.Count == 0 ? Array.Empty<IReadOnlyList<string>>() : new[] { list };
    }

    // ---- chests, the hidden characters ----

    /// <summary>Why the chest behind branch spot <paramref name="spot"/> can not be opened, or null.</summary>
    public static string? WhyNotChest(Career mine, Career world, string place, int spot) =>
        !CareerDuels.Branches.Contains(spot) ? "There is no chest." : mine.StateOf(place).Chests.Contains(spot) ? "This chest is empty." : IsClear(world, mine.Level, place, spot) ? null : "Somebody guards this chest.";

    /// <summary>The two pieces in a chest, of which one is taken; the same ones however often it is looked into.</summary>
    public static IReadOnlyList<string> ChestPieces(Career mine, Career world, string place, int spot, ContentPack pack)
    {
        int at = CareerMap.All.TakeWhile(p => p.Id != place).Count();
        return RunGear.ChestPieces(mine.Wizard with { Seed = RunSeeds.For(mine.Wizard.Seed, at, mine.StateOf(place).Level, "careerchest") },
            new MapNode(spot, 2, 0, EventKind.Treasure, CareerDuels.LevelOf(world, place, CareerFightKind.Path, spot), Array.Empty<int>()), pack);
    }

    public static Career TakeChest(Career mine, string place, int spot, string? gear, ContentPack pack, bool equip = false)
    {
        var state = mine.StateOf(place);
        var open = mine.With(place, state with { Chests = state.Chests.Append(spot).Distinct().ToArray() });
        return gear is null ? open : TakeGear(open, gear, pack, equip);
    }

    public static Career TakeGear(Career mine, string gear, ContentPack pack, bool equip = false) => mine with { Wizard = RunGear.Gain(mine.Wizard, pack, gear, equip) };

    public static Career Find(Career career, int arc) => career.Found.Contains(arc) ? career : career with { Found = career.Found.Append(arc).Order().ToArray() };

    public static int RaisePrice(int level) => 100 + 5 * level;

    /// <summary>Why the hidden character of this island's arc can not raise it to the wizard's level, or null.</summary>
    public static string? WhyNotRaise(Career career, string place)
    {
        var at = CareerMap.For(place);
        if (at.Kind is not (PlaceKind.School or PlaceKind.Universal) || !career.Found.Contains(at.Stretch)) return "Nobody here can raise this place.";
        if (!career.IsCleared(place)) return "Clear it first.";
        if (career.StateOf(place).Level >= Math.Min(career.Level, CareerLevels.Limit(career))) return "It is as high as you are.";
        return career.Wizard.Gold < RaisePrice(career.Level) ? $"This costs {RaisePrice(career.Level)} gold and you have {career.Wizard.Gold}." : null;
    }

    /// <summary>A cleared island at the wizard's level: stronger enemies, full chests. It stays cleared.</summary>
    public static Career Raise(Career career, string place) => WhyNotRaise(career, place) is not null ? career
        : (career with { Wizard = career.Wizard with { Gold = career.Wizard.Gold - RaisePrice(career.Level) } })
            .With(place, career.StateOf(place) with { Level = Math.Min(career.Level, CareerLevels.Limit(career)), Chests = Array.Empty<int>() });

    // ---- the bazaar of the square ----

    /// <summary>The room the bazaar of the square is for the roguelike's rules: new goods after every trip, of the wizard's level.</summary>
    public static MapNode BazaarNode(Career career) => new(1000 + career.Trips, 2, 0, EventKind.Bazaar, career.Level, Array.Empty<int>());

    /// <summary>The gear of the bazaar. It sells no cards: spells come from the trainers.</summary>
    public static BazaarStock Stock(Career career, ContentPack pack) => Bazaar.Stock(ForBazaar(career), BazaarNode(career), pack, career.Rerolls) with
    {
        Spells = Array.Empty<BazaarOffer>(), SchoolSpells = Array.Empty<BazaarOffer>(), UniversalSpells = Array.Empty<BazaarOffer>(), OtherSpells = Array.Empty<BazaarOffer>(),
    };

    private static Run ForBazaar(Career career) => career.Wizard with { Arc = CareerMap.NextArc(career) };

    internal static string And(IEnumerable<string> names)
    {
        var all = names.ToArray();
        return all.Length < 2 ? all.FirstOrDefault() ?? "" : string.Join(", ", all[..^1]) + " and " + all[^1];
    }
}
