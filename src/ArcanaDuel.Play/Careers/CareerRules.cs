using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>What a fight did to one wizard's career. <see cref="Opened"/>: places that opened with it. <see cref="GearPicks"/>: lists of pieces, one to take from each.
/// <see cref="Counts"/>: false when a cleared place stays open at home (its islands are missing there).</summary>
public sealed record CareerResult(Career Career, bool Won, long Xp, int Gold, IReadOnlyList<int> Levels, IReadOnlyList<CareerPlace> Opened, IReadOnlyList<IReadOnlyList<string>> GearPicks, bool Cleared, bool Counts)
{
    /// <summary>The spell card that was found, or null.</summary>
    public string? Card { get; init; }
}

/// <summary>The steps of a career. Every one gives a new career and leaves the old as it was. In a world with friends the place's state is the host's (<c>world</c>); XP, gold and gear go to everybody's own wizard.</summary>
public static class CareerRules
{
    // ---- going somewhere ----

    /// <summary>Why the place can not be entered, or null.</summary>
    public static string? WhyNotEnter(Career career, string place) => CareerMap.Missing(career, place) is { Count: > 0 } missing ? $"Clear {And(missing.Select(m => m.Name))} first." : null;

    /// <summary>So many levels below an island nobody is asked: one comes from the island before a little early.</summary>
    public const int NearEnough = 3;

    /// <summary>What to ask before a place is entered below its level, or null.</summary>
    public static string? Warning(Career career, string place) =>
        CareerMap.For(place) is { Kind: not PlaceKind.Square } at && career.Level < at.Level - (at.Kind == PlaceKind.Arc ? 0 : NearEnough)
            ? $"{at.Name} is made for level {at.Level} and you are level {career.Level}. Go in anyway?" : null;

    /// <summary>What to say to somebody who joins a world that is further along than their own, or null.</summary>
    public static string? JoinWarning(Career mine, Career world, string place)
    {
        if (CareerMap.IsOpen(mine, place)) return null;
        string name = CareerMap.For(place).Name;
        return $"This world is further along than yours. You keep the XP, gold and items you earn, but {name} won't be cleared in your own world. You still have to clear {And(CareerMap.Missing(mine, place).Select(m => m.Name))} there.";
    }

    /// <summary>The world after its owner walked into a place: a new visit, with everybody back on the paths. It has its set level, or the one it was raised to.</summary>
    public static Career Enter(Career world, string place)
    {
        if (place == CareerMap.Square) return ToSquare(world);
        if (WhyNotEnter(world, place) is { } why) throw new InvalidOperationException(why);
        var state = world.StateOf(place);
        int level = state.Cleared ? Math.Max(state.Level, CareerMap.For(place).Level) : CareerMap.For(place).Level;
        return (world with { At = place, Trips = world.Trips + 1, Rerolls = 0, X = 0, Z = 0 }).With(place, state with { Level = level, Visit = state.Visit + 1, Beaten = Array.Empty<int>(), Rooms = 0 });
    }

    /// <summary>Back in Inkwell Square, where everybody gets well: health and mana are full, and every totem has all its uses again.</summary>
    public static Career ToSquare(Career career) =>
        Rest(career) with { At = CareerMap.Square, X = 0, Z = 0, Totems = new Dictionary<string, int>() };

    // ---- on an island ----

    public static bool IsBeaten(Career world, string place, int spot) => world.StateOf(place).Beaten.Contains(spot);

    /// <summary>True when nobody stands in the way at this spot: beaten, or far enough below the wizard to let it walk past.</summary>
    public static bool IsClear(Career world, int wizardLevel, string place, int spot) =>
        IsBeaten(world, place, spot) || CareerLevels.WalksPast(wizardLevel, CareerDuels.LevelOf(world, place, CareerFightKind.Path, spot));

    /// <summary>The last enemies of an island's road, where the colours of the dungeon's part begin: only they keep its door (user, 2026-12-27: "you just have to clear like the 3 or 4 enemies ... from the dungeon area and on").</summary>
    public static readonly IReadOnlyList<int> Guards = new[] { 7, 8, 10 };

    /// <summary>The guards of the dungeon who still stand. The dungeons of an arc have none.</summary>
    public static IReadOnlyList<int> StillThere(Career world, int wizardLevel, string place) => CareerMap.For(place).Kind == PlaceKind.Arc
        ? Array.Empty<int>() : Guards.Where(s => !IsClear(world, wizardLevel, place, s)).ToArray();

    /// <summary>In <see cref="PlaceState.Beaten"/>: the boss was beaten in this visit.</summary>
    public const int BossSpot = 200;

    private static Career Rest(Career mine) => mine with { Wizard = mine.Wizard with { Health = RunGear.MaxHealth(mine.Wizard), Mana = null } };

    // ---- totems and wisps [user 2026-12-23: instead of campfires] ----

    public static bool NeedsHealth(Career mine) => mine.Wizard.Health < RunGear.MaxHealth(mine.Wizard);
    public static bool NeedsMana(Career mine) => !mine.Wizard.ManaOff && mine.Wizard.Mana is not null;

    /// <summary>The uses a totem has left for this wizard. Everybody has their own.</summary>
    public static int TotemLeft(Career mine, string place, int number, CareerNumbers numbers) => Math.Max(0, numbers.TotemUses - mine.Totems.GetValueOrDefault($"{place}/{number}"));

    /// <summary>Why the totem does nothing now, or null.</summary>
    public static string? WhyNotTotem(Career mine, string place, int number, CareerNumbers numbers) =>
        TotemLeft(mine, place, number, numbers) == 0 ? "This totem is empty for you. It fills up when you go back to Inkwell Square."
        : NeedsHealth(mine) || NeedsMana(mine) ? null : "You are full already.";

    /// <summary>The wizard after a totem: health and mana are full, and one use is gone.</summary>
    public static Career UseTotem(Career mine, string place, int number, CareerNumbers numbers) => WhyNotTotem(mine, place, number, numbers) is not null ? mine
        : Rest(mine) with { Totems = new Dictionary<string, int>(mine.Totems) { [$"{place}/{number}"] = mine.Totems.GetValueOrDefault($"{place}/{number}") + 1 } };

    /// <summary>The wizard after it caught a wisp.</summary>
    public static Career Catch(Career mine, bool mana, CareerNumbers numbers, ContentPack pack)
    {
        var run = mine.Wizard;
        if (!mana)
        {
            int most = RunGear.MaxHealth(run);
            return mine with { Wizard = run with { Health = Math.Min(most, run.Health + (most * numbers.WispPercent + 50) / 100) } };
        }
        if (!NeedsMana(mine)) return mine;
        int all = RunGear.MaxMana(run, pack), then = RunGear.ManaOf(run, pack) + (all * numbers.WispPercent + 50) / 100;
        return mine with { Wizard = run with { Mana = then >= all ? null : then } };
    }

    /// <summary>Why this fight can not start, or null.</summary>
    /// <param name="who">The name of who stands on a spot, so that it can be said who keeps the dungeon.</param>
    public static string? WhyNotFight(Career world, int wizardLevel, string place, CareerFightKind kind, int number, Func<int, string?>? who = null)
    {
        var state = world.StateOf(place);
        var at = CareerMap.For(place).Kind;
        if (at == PlaceKind.Square) return "Nobody is there.";
        switch (kind)
        {
            case CareerFightKind.Path:
                return number < 0 || number >= CareerLevels.SpotsOf(at) ? "Nobody is there." : IsBeaten(world, place, number) ? "They are beaten already." : null;
            case CareerFightKind.Room:
                if (number != state.Rooms) return number < state.Rooms ? "This room is empty." : "The room before it comes first.";
                return StillThere(world, wizardLevel, place) is not { Count: > 0 } there ? null : $"Still in front of the dungeon: {And(there.Select(s => who?.Invoke(s) ?? "somebody"))}.";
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
    public static CareerResult After(Career mine, CareerFight fight, bool won, int? healthLeft, int? manaLeft, ContentPack pack, CareerNumbers? numbers = null)
    {
        numbers ??= CareerNumbers.Of(pack);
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
            if (fight.Duel.Plan is { BossCheats: false } or { NoMana: true }) after = after with { ClearedEasy = after.ClearedEasy.Append(fight.Place).ToArray() };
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
        string? card = Card(after, fight, pack, numbers);
        if (card is not null) after = CareerMarket.Gain(after, card);
        return new CareerResult(after, true, xp, gold, levels, opened, Gear(after, fight, pack, numbers), boss, counts) { Card = card };
    }

    /// <summary>How many of the strongest cards a wizard could use one is picked from.</summary>
    public const int CardsNear = 8;

    /// <summary>The spell card a won path fight drops, or null: now and then one of the enemy's school, no higher than the wizard's level (which ones: ours).</summary>
    private static string? Card(Career mine, CareerFight fight, ContentPack pack, CareerNumbers numbers)
    {
        if (fight.Kind != CareerFightKind.Path) return null;
        var dice = new SeededRandom(RunSeeds.For(mine.Wizard.Seed, 0, fight.Duel.Plan.Seed, "careercard"));
        if (dice.NextDouble() * 100 >= numbers.CardDrop) return null;
        var some = CareerSpells.Shelf(pack, fight.Duel.Plan.SideB[0].School ?? "").Where(s => s.Level <= mine.Level).TakeLast(CardsNear).ToArray();
        return some.Length == 0 ? null : some[(int)(dice.NextDouble() * some.Length)].Id;
    }

    /// <summary>The gear a won fight offers: a piece now and then on the path, two picks of three after the last room of a dungeon, one of three from a boss.</summary>
    private static IReadOnlyList<IReadOnlyList<string>> Gear(Career mine, CareerFight fight, ContentPack pack, CareerNumbers numbers)
    {
        var run = mine.Wizard with { Seed = RunSeeds.For(mine.Wizard.Seed, 0, fight.Duel.Plan.Seed, "careergear") };
        var node = new MapNode(0, 2, 0, EventKind.Dungeon, fight.Level, Array.Empty<int>());
        return fight.Kind switch
        {
            CareerFightKind.Path when new SeededRandom(RunSeeds.For(run.Seed, 0, 0, "drop")).NextDouble() * 100 < numbers.GearDrop => Some(RunGear.ChestPieces(run, node, pack).Take(1).ToArray()),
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
