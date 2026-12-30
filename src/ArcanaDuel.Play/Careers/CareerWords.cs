using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Careers;

/// <summary>The words of career mode. Both versions show these.</summary>
public static class CareerWords
{
    public const string Title = "Career", Lead = "One wizard that grows from level 1 to 180. Walk the islands, beat their bosses, clear five arcs. Alone or with up to three friends.";
    public const string EmptySlot = "Empty", NewWizard = "Choose a school", DeleteQuestion = "Delete this wizard? It is gone for good.";
    /// <summary>Where the colours of a deep place end.</summary>
    public const string ColourOffer = "The world is only a pencil drawing from here on. Your magic can colour it in.";
    public const string DeepWalkHelp = "W and S walk, A and D turn. The right mouse button turns you, the left one looks round you, both together run. X uses what is near, N is the map, Esc the settings.";
    public const string Marked = "You marked this spot. Recall brings you back here from anywhere.";
    public const string WalkHelp = "Walk with the arrow keys or W, A, S and D, or click where you want to go. X uses what is near.";
    public const string HeldElsewhere = "This wizard is being played in another window.", NotSaved = "Your career could not be saved. You can go on, but a quit now may lose the last steps.";
    public const string FromCopy = "The save of this wizard was damaged. The copy from just before it was opened instead.";
    public const string LostWords = "You wake up in Inkwell Square, well again. You keep your level, gold and items.";
    public const string SaveLead = "Your career is written down after every step: every fight, every spell, every piece.", Leave = "Leave to the menu";
    public const string FleeFight = "Flee this fight? You wake up in Inkwell Square, and the enemies of this place come back.", FleeBet = "Flee this duel? You lose your bet.";
    public const string FleeParty = "Flee this fight? You wake up in Inkwell Square. The computer plays your wizard on for your friends.";
    public const string FriendsLeave = "Your world closes and your friends go home. Everybody's wizard is saved.";
    public const string HostLead = "Friends come in with a wizard of their own: Career, then \"Friends\" and \"I go to a friend\". They type this address:";
    public const string NoAddress = "This computer is in no network now.";
    public static string GuestLead(string host) => $"You are in {host}'s world. XP, gold and items are yours. A place counts at home when it is open in your own world. Stand close together and you fight together.";
    public static string Goes(Career career) => $"Your level {career.Level} {career.School} wizard goes to a friend's world.";

    public const string CardGone = "Somebody was faster: this card is sold.";

    public const string HostOnly = "Only the wizard whose world this is can do that.";

    /// <summary>The hidden characters who raise islands, one in each arc.</summary>
    public static readonly IReadOnlyList<string> Hidden = new[] { "Old Candle-Stub", "Cork the Forgotten", "Crumb Under-the-Stove", "Nobody in Particular", "The Last Price Tag" };

    public static string HiddenLead(int arc) => $"\"Shh. I can make a cleared place of these parts as strong as you are: stronger enemies, more XP and full chests. It stays cleared.\" {Hidden[arc - 1]} wants gold for it.";

    private static readonly IReadOnlyDictionary<string, string> Trainers = new Dictionary<string, string>
    {
        ["fire"] = "Professor Burnt-Sleeve", ["ice"] = "Madame Chillblain", ["storm"] = "Captain Static", ["myth"] = "Doctor Tall-Tale", ["life"] = "Granny Rootwise", ["death"] = "Mister Mumblegrave", ["balance"] = "Judge Middling",
    };
    public static string Trainer(string school) => Trainers[school];
    public static string TrainerLead(Career career, string school) => CareerSpells.IsOwn(career, school)
        ? "Your own school: these spells cost no points. You learn them in order, each at its level."
        : $"Another school: each spell costs {CareerSpells.OtherSchoolPoints} spell point. You learn them in order, each at its level. Spells for every school wait for no other spell.";
    public const string LibraryLead = "Four shelves of no school. Each spell costs 1 spell point. Learn the ones you like in any order, each at its level.";
    public static string ShelfName(string shelf) => char.ToUpperInvariant(shelf[0]) + shelf[1..];
    public static string Points(int points) => points == 1 ? "1 spell point" : $"{points} spell points";

    private static readonly IReadOnlyList<string> SecretTrainers = new[] { "Grandfather Toadstool", "Old Steam", "The Penny Diver" }, SecretSellers = new[] { "Pokey the Peddler", "The Night Shift", "Baron Pinch" };
    /// <summary>The name of a secret trainer or seller.</summary>
    public static string Secret(WalkSpot who) => (who.Kind == SpotKind.SecretTrainer ? SecretTrainers : SecretSellers)[who.Number - 1];
    public const string SecretTrainerLead = "\"You found me. So I show you what no school teaches: other ways to cast spells you know already.\" Each costs 1 spell point.";
    public const string SecretSellerLead = "\"Not so loud. The bazaar does not have these.\" Four rare cards, other ones after every trip.";
    public const string NoSecretLessons = "\"You know no spell yet that I could show you another way. Learn more from your trainers and come back.\"";

    /// <summary>What stands on a card of a trainer.</summary>
    public static string OnCard(Career career, ContentPack pack, string school, Spell spell)
    {
        if (CareerSpells.IsTrained(career, spell.Id)) return "Learned";
        var lesson = CareerSpells.LessonOf(career, pack, spell)!;
        if (lesson.WhyNot is null) return lesson.Points == 0 ? "Learn" : $"Learn: {lesson.Points} point";
        if (spell.Level > career.Level) return $"From level {spell.Level}";
        if (CareerSpells.AnyTime(career, pack, spell)) return "1 point needed";
        return CareerSpells.Next(career, pack, school) is { } next && next.Spell.Id != spell.Id ? $"{next.Spell.Name} first" : "1 point needed";
    }

    public static string KindOf(CareerPlace place) => place.Kind switch
    {
        PlaceKind.Square => "Where everybody meets", PlaceKind.Arc => $"Arc {place.Stretch}", PlaceKind.Universal => place.Optional ? "Any school, optional" : "Any school",
        _ => $"{char.ToUpperInvariant(place.School![0]) + place.School[1..]} island",
    };

    /// <summary>What the board says about a place.</summary>
    public static string About(Career world, string place)
    {
        var at = CareerMap.For(place);
        if (at.Kind == PlaceKind.Square) return "Trainers, library, bazaar, potions, decks and bets. You are well again when you come back.";
        if (CareerRules.WhyNotEnter(world, place) is { } why) return why;
        var state = world.StateOf(place);
        if (at.Kind == PlaceKind.Arc) return $"Level {CareerLevels.BossLevel(at.Stretch)}. {(state.Cleared ? "Cleared." : $"Three rooms and a boss. Clearing it brings you to level {CareerLevels.EndLevel(at.Stretch)} and gives you one more bottle.")}";
        int from = Math.Max(state.Level, at.Level), to = CareerLevels.EnemyLevel(from, at.Stretch, CareerLevels.Limit(world), CareerLevels.Fights - 1);
        string levels = to > from ? $"Level {from} to {to}." : $"Level {from}.";
        return state.Cleared ? levels + " Cleared." : levels;
    }

    /// <summary>What the thing near the wizard offers, for the line at the bottom. null = nothing to say.</summary>
    public static string? Offer(Career world, Career mine, WalkSpot spot, FightSeatInfo? lead, CareerNumbers numbers, Func<int, string?>? who = null)
    {
        string place = world.At;
        int stretch = CareerMap.For(place).Stretch;
        switch (spot.Kind)
        {
            case SpotKind.Enemy:
                return $"Fight {lead?.Name ?? "them"}, level {CareerDuels.LevelOf(world, place, CareerFightKind.Path, spot.Number)}";
            case SpotKind.Chest:
                return CareerRules.WhyNotChest(mine, world, place, spot.Number) ?? "Open the chest";
            case SpotKind.Totem:
                return CareerRules.WhyNotTotem(mine, place, spot.Number, numbers) ?? $"Rest: {Full(mine)} again. {TotemUses(CareerRules.TotemLeft(mine, place, spot.Number, numbers))} left for you";
            case SpotKind.Door:
            {
                if (world.StateOf(place).Rooms >= CareerLevels.DungeonRooms) return "The dungeon is cleared";
                var (kind, number) = CareerWalk.FightOf(world, spot)!.Value;
                return CareerRules.WhyNotFight(world, mine.Level, place, kind, number, who) ?? $"Room {number + 1} of {CareerLevels.DungeonRooms}: {RunWords.DungeonFightNames[number].ToLowerInvariant()}, level {CareerDuels.LevelOf(world, place, kind, number)}";
            }
            case SpotKind.Boss:
                return CareerRules.WhyNotFight(world, mine.Level, place, CareerFightKind.Boss, 0) ?? $"Fight the boss, level {CareerDuels.LevelOf(world, place, CareerFightKind.Boss, 0)}";
            case SpotKind.Exit or SpotKind.Board when CareerWalk.Deep: return "Through the world door to another world";
            case SpotKind.SecretTrainer or SpotKind.SecretSeller: return $"Talk to {Secret(spot)}";
            case SpotKind.Exit: return "Back to Inkwell Square";
            case SpotKind.Hidden: return mine.Found.Contains(stretch) ? $"Talk to {Hidden[stretch - 1]}" : "Somebody is hiding here";
            case SpotKind.Board: return "Look at the map of the islands";
            case SpotKind.Bazaar: return "Visit the bazaar";
            case SpotKind.Potions: return "Fill your bottles";
            case SpotKind.Decks: return "Change your deck";
            case SpotKind.Bets: return "Duel for gold";
            case SpotKind.Library: return "Read in the spell library";
            default: return $"Learn from {Trainer(spot.School!)}";
        }
    }

    public static string Full(Career mine) => mine.Wizard.ManaOff ? "health is full" : "health and mana are full";
    public static string TotemUses(int left) => left == 1 ? "1 use" : $"{left} uses";
    /// <summary>What is said after a totem was used.</summary>
    public static string TotemUsed(Career mine, int left) => $"{char.ToUpperInvariant(Full(mine)[0])}{Full(mine)[1..]}. {(left == 0 ? "That was your last use of this totem." : $"{TotemUses(left)} left here for you.")}";
    public static string WispCaught(bool mana, CareerNumbers numbers) => mana ? $"A blue wisp: {numbers.WispPercent}% mana." : $"A red wisp: {numbers.WispPercent}% health.";

    public const string MarketLead = "New cards after every trip, and what others sold here. A bought card goes into your deck without a spell point.";
    public const string MarketSellLead = "Cards you found or bought. You get the small price, and the card lies here for others at the full one.";

    /// <summary>The sign over a running fight of friends, and the line under it.</summary>
    public static string FightOf(IReadOnlyList<string> who) => $"{CareerRules.And(who)} {(who.Count == 1 ? "fights" : "fight")} here";
    public static string FightNote(RunningFight fight) => fight.CanJoin ? "Walk into the circle to join" : "Nobody can join any more";

    /// <summary>What a finished fight gave, line by line.</summary>
    public static IReadOnlyList<string> Result(CareerResult r, CareerFight fight, ContentPack pack)
    {
        if (fight.Kind == CareerFightKind.Bet) return new[] { r.Won ? $"You won the bet: {r.Gold} gold." : r.Gold == 0 ? "You lost the bet." : $"You lost the bet: {-r.Gold} gold." };
        if (!r.Won) return new[] { LostWords };
        var lines = new List<string> { r.Xp > 0 ? $"{r.Xp:N0} XP and {r.Gold} gold." : $"{r.Gold} gold. They are too far below you for XP." };
        if (r.Levels.Count > 0) lines.Add($"You are level {r.Levels[^1]} now.");
        int points = r.Levels.Count(l => l % CareerSpells.LevelsPerPoint == 0);
        if (points > 0) lines.Add($"You got {Points(points)}.");
        if (r.Card is { } card && r.Career.Cards.ContainsKey(card)) lines.Add($"You found a spell card: {pack.AnySpell(card)?.Name}. Put it in your deck or sell it in the bazaar.");
        if (r.Cleared)
        {
            var place = CareerMap.For(fight.Place);
            lines.Add(r.Counts ? $"{place.Name} is cleared!" : $"{place.Name} is cleared in this world. In your own world it is still to be done.");
            if (place.Kind == PlaceKind.Arc && r.Counts) lines.Add($"{RunWords.Bottles(r.Career.Wizard)}.");
            if (r.Opened.Count > 0) lines.Add($"Open now: {CareerRules.And(r.Opened.Select(p => p.Name))}.");
            if (r.Counts && fight.Place == CareerMap.ArcId(5)) lines.Add("You reached the back cover. The whole book is yours.");
        }
        return lines;
    }

    public static string BetLead(Career career) => $"A duel against a wizard within {CareerDuels.LevelsApart} levels of yours. Win and you get your bet on top, lose or flee and it is gone. You may bet up to {CareerDuels.MostBet(career)} gold.";
}
