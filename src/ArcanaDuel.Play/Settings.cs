using System.Text.Json;
using System.Text.Json.Nodes;
using ArcanaDuel.Core;

namespace ArcanaDuel.Play;

/// <summary>How fast the screen shows what happens.</summary>
public enum PlaySpeed { Normal, Fast, Instant }

/// <summary>Rules that change a duel, one set for PvE and one for PvP (user, 2026-12-05, item 13: "The settings will eventually hold other
/// game changing rules"). For duels with others, the host's count.</summary>
public sealed record GameRules
{
    /// <summary>The choices for the time to choose, in seconds. 0 = no limit.</summary>
    public static readonly IReadOnlyList<int> TurnChoices = new[] { 0, 10, 15, 20, 30, 45, 60 };

    public int PvESeconds { get; init; } = 30;
    public int PvPSeconds { get; init; } = 20;

    public int SecondsFor(DuelFormat format) => format == DuelFormat.PvE ? PvESeconds : PvPSeconds;

    /// <summary>The nearest choice there is.</summary>
    public static int Fit(int seconds) => TurnChoices.MinBy(c => Math.Abs(c - seconds));

    /// <summary>The base stats of every wizard (the sandbox's second tab, 0.8.3).</summary>
    public WizardStats Stats { get; init; } = new();

    /// <summary>Fast PvP in duels against people (as Wizard101's Quick Match tournaments): 20% more pierce, damage 10% more each round up
    /// to 200%. Off by default.</summary>
    public bool FastPvP { get; init; }

    /// <summary>Whether a duel of this kind is Fast PvP: never against computers alone.</summary>
    public bool FastFor(DuelFormat format) => FastPvP && format != DuelFormat.PvE;

    /// <summary>Pet places (user, 0.8.4.1, item 8a, BC): every wizard has one place for a minion just behind it, so full sides (4 against 4,
    /// 8 against 8) can have minions too (Core <c>DuelState.PetPlaces</c>). Off by default.</summary>
    public bool PetPlaces { get; init; }

    /// <summary>Show the post-duel report on the end screen (user, 0.8.4.1, item 10a). On by default; a Sandbox Option turns it off.</summary>
    public bool ShowBattleReport { get; init; } = true;

    /// <summary>"Boss cheats" (spec 0.8.4.4, 5.1, OURS). On by default, also for a file of before. Off = no boss cheats in a boss fight (the challenge bosses and the bosses of the
    /// Roguelike), and that duel or run earns no badge (<see cref="DuelRecord.BossCheatsOff"/>, <see cref="Roguelike.Run.CheatsOff"/>). Online the host's counts.</summary>
    public bool BossCheats { get; init; } = true;

    /// <summary>What a lobby says when the host has turned boss cheats off; null when they are on.</summary>
    public string? CheatsOffWords => BossCheats ? null : "Boss cheats are off: the bosses do not cheat, and no badge is earned.";

    /// <summary>"Mana in the Roguelike" (user 2026-12-22). On by default, also for a file of before. Off = in a run that starts now spells cost no mana (<see cref="Roguelike.Run.ManaOff"/>). Online the host's counts.</summary>
    public bool RunMana { get; init; } = true;

    /// <summary>What a lobby says when the host has turned mana off; null when it is on.</summary>
    public string? ManaOffWords => RunMana ? null : "Mana is off: spells cost no mana in this run, and no badge is earned.";

    /// <summary>"Gear" (user, N-q24): people wear their gearset (<see cref="GearSets"/>) in duels, boss fights and tournaments. On by default, also for a file of before. Off = no gear for anybody,
    /// computer wizards included. A Roguelike run keeps its own gear either way. Online the host's counts.</summary>
    public bool Gear { get; init; } = true;

    /// <summary>"Gear for computer wizards" (user, N-q24, N-q26): they wear a set too (<see cref="DuelSetup.ComputerGear"/>). Off by default; nothing while <see cref="Gear"/> is off.</summary>
    public bool ComputerGear { get; init; }

    /// <summary>What a lobby says when the host has turned gear off; null when it is on.</summary>
    public string? GearOffWords => Gear ? null : "Gear is off: nobody wears any.";
}

/// <summary>
/// What is remembered between runs: the last start-screen choices, speed, window size and volume.
/// Kept in <c>settings.json</c> in a folder the caller gives (the screens pass their own; nothing here knows where that is).
/// A missing or broken file means defaults, never a crash; a file with some good fields keeps those and defaults the rest.
/// </summary>
public sealed record Settings
{
    public const string FileName = "settings.json";
    public const int MinWindowWidth = 640, MinWindowHeight = 360, MaxWindowSize = 10000;

    /// <summary>The choices from the last start screen.</summary>
    public DuelChoices LastChoices { get; init; } = new();
    public PlaySpeed Speed { get; init; } = PlaySpeed.Normal;
    public int WindowWidth { get; init; } = 1280;
    public int WindowHeight { get; init; } = 720;
    /// <summary>0 (off) to 1 (full).</summary>
    public double Volume { get; init; } = 0.8;
    /// <summary>The same for the music.</summary>
    public double MusicVolume { get; init; } = 0.5;
    /// <summary>The last tournament: how many entrants, its rules, and the schools of the player's three wizards (null = random).</summary>
    public int TournamentSize { get; init; } = 8;
    public TournamentRules TournamentRules { get; init; } = new();
    public IReadOnlyList<string?> TournamentSchools { get; init; } = new string?[TournamentRules.ManyLives];
    /// <summary>The username that was signed in last. null = nobody yet.</summary>
    public string? LastPlayer { get; init; }
    /// <summary>The address typed last to join somebody's lobby.</summary>
    public string? LastAddress { get; init; }
    /// <summary>The rules page: time to choose and, later, more.</summary>
    public GameRules Rules { get; init; } = new();

    /// <summary>Show the "Are you sure?" warning before finishing a draft deck (user, 0.8.4.1, item 7a/BA). True = show it; the player turns it
    /// off with the "Do not show again" box in that popup.</summary>
    public bool WarnOnDraftDone { get; init; } = true;

    /// <summary>"Add won cards to my deck" (user, 0.8.4.2, P1 note 7), in the Backpack's Settings tab of a roguelike run. True (the default, also for an old save with no such
    /// field) = a card won (a pick, a pack, a dungeon prize, a bazaar buy) joins the run's deck when its limits allow it, else only the collection; false = collection only
    /// (<see cref="Roguelike.Runs.GainCards"/>). Changes the state of a run, never a roll.</summary>
    public bool AddWonCardsToDeck { get; init; } = true;

    /// <summary>[user 2026-12-22, playtest] Where the player last sent won cards ("Where it goes" on a reward, a prize or the combine board): the next page starts there, in every run, until another place is
    /// picked. null = nothing picked since "Add won cards to my deck" was last switched, so that says it. Only the start of a page: nothing goes anywhere unasked.</summary>
    public Roguelike.CardDestination? LastCardPlace { get; init; }

    /// <summary>Where the choice of a page starts.</summary>
    public Roguelike.CardDestination CardPlace => LastCardPlace ?? Roguelike.Runs.DefaultDestination(AddWonCardsToDeck);

    /// <summary>"Equip new gear" (user, 0.8.4.3, U38), in the Backpack's Settings tab of a roguelike run, next to "Add won cards to my deck". True (the default, also for an old save with no such
    /// field) = a gear piece gained (a chest, a dungeon prize, a bazaar buy) is worn at once when it can be worn and its slot is empty or it is the same level or higher than the worn piece
    /// (<see cref="Roguelike.RunGear.Gain"/>); false = every gained piece goes to the bag. The gear pages start their per-reward "Equip" tick at this value; the tick never changes the setting.
    /// Changes where a piece sits, never a stat or a roll.</summary>
    public bool EquipNewGear { get; init; } = true;

    /// <summary>"Keep a copy of the run save at every reward pick" (user, 0.8.4.3, U40), in the Backpack's Settings tab of a roguelike run. False (the default, also for an old save with no such
    /// field) = nothing extra is written. True = each reward pick writes a timestamped COPY of the run beside the live save (<see cref="Roguelike.RunStore.SaveCopy"/>, the newest
    /// <see cref="Roguelike.RunStore.MaxCopies"/> kept), so a lost pick can be looked at afterwards. Never changes the run or a roll.</summary>
    public bool KeepRunSaveCopyAtEveryRewardPick { get; init; }

    /// <summary>Show the game in the new look (user 2026-12-23), on since 0.8.5; <c>--old-look</c> turns it off for one start. Only pictures, never a duel.</summary>
    public bool NewLook { get; init; } = true;

    /// <summary>[Monster Lanes, user 2026-12-29] What the player brings into a match, null = the starter set, and how well the computer plays there.</summary>
    public Lanes.LaneDeck? LaneDeck { get; init; }
    /// <summary>The deck made while everything was unlocked (<see cref="Unlocks"/>). It counts only then, so the other one stays as it was.</summary>
    public Lanes.LaneDeck? LaneDeckOpen { get; init; }

    /// <summary>[user 2026-12-30: "have it saved to each wizard"] The deck every wizard was left with, by school: the player's own, and those made while everything was unlocked. <see cref="LaneDeck"/> is the one played last.</summary>
    private static readonly IReadOnlyDictionary<string, Lanes.LaneDeck> s_noDecks = new Dictionary<string, Lanes.LaneDeck>();
    private IReadOnlyDictionary<string, Lanes.LaneDeck> LaneDecks { get; init; } = s_noDecks;
    private IReadOnlyDictionary<string, Lanes.LaneDeck> LaneDecksOpen { get; init; } = s_noDecks;
    public IReadOnlyDictionary<string, Lanes.LaneDeck> LaneDecksOf(bool open) => open ? LaneDecksOpen : LaneDecks;

    /// <summary>With this deck as the one played last, and kept for its wizard.</summary>
    public Settings WithLaneDeck(Lanes.LaneDeck deck, bool open)
    {
        ArgumentNullException.ThrowIfNull(deck);
        var all = new Dictionary<string, Lanes.LaneDeck>(LaneDecksOf(open)) { [deck.School] = deck };
        return open ? this with { LaneDeckOpen = deck, LaneDecksOpen = all } : this with { LaneDeck = deck, LaneDecks = all };
    }

    private static JsonObject DecksJson(IReadOnlyDictionary<string, Lanes.LaneDeck> decks) => new(decks.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => KeyValuePair.Create(d.Key, (JsonNode?)DeckJson(d.Value))));
    /// <summary>A file from before has only the last one: it is the deck of its wizard.</summary>
    private static IReadOnlyDictionary<string, Lanes.LaneDeck> DecksOf(JsonElement root, string name, Lanes.LaneDeck? last)
    {
        var all = new Dictionary<string, Lanes.LaneDeck>();
        if (last is not null) all[last.School] = last;
        if (root.TryGetProperty(name, out var decks) && decks.ValueKind == JsonValueKind.Object)
            foreach (var one in decks.EnumerateObject())
                if (one.Value.ValueKind == JsonValueKind.Object && DeckOf(decks, one.Name) is { } deck && deck.School == one.Name) all[one.Name] = deck;
        return all.Count == 0 ? s_noDecks : all;                    // a record compares them by reference
    }

    private static JsonObject? DeckJson(Lanes.LaneDeck? deck) => deck is { } lanes ? new JsonObject { ["school"] = lanes.School, ["guards"] = Names(lanes.Guards), ["monsters"] = Names(lanes.Monsters), ["spells"] = Names(lanes.Spells), ["teamGuard"] = lanes.TeamGuard } : null;
    private static Lanes.LaneDeck? DeckOf(JsonElement root, string name) =>
        root.TryGetProperty(name, out var lanes) && lanes.ValueKind == JsonValueKind.Object && Str(lanes, "school") is { } laneSchool ? new Lanes.LaneDeck(laneSchool, Names(lanes, "guards"), Names(lanes, "monsters")) { Spells = lanes.TryGetProperty("spells", out _) ? Names(lanes, "spells") : Lanes.LaneSpells.Starter, TeamGuard = Str(lanes, "teamGuard") } : null;

    public Difficulty LaneDifficulty { get; init; } = Difficulty.Medium;
    /// <summary>Two against two, guard points that are not spent as pips, and the speed.</summary>
    public bool LaneTeams { get; init; }
    public bool LaneSaved { get; init; } = true;
    public PlaySpeed LaneSpeed { get; init; }

    /// <summary>Reads the settings in <paramref name="folder"/>. Never throws.</summary>
    public static Settings Load(string folder)
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            return File.Exists(path) ? Parse(File.ReadAllText(path)) : new Settings();
        }
        catch (Exception)
        {
            return new Settings();
        }
    }

    /// <summary>Writes the settings to <paramref name="folder"/>, making the folder if needed. False = it could not be saved
    /// (the old file is left as it was). Never throws.</summary>
    public bool Save(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, FileName);
            string temp = path + ".tmp";
            File.WriteAllText(temp, ToJson());
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>The file's text.</summary>
    public string ToJson()
    {
        var c = LastChoices;
        var root = new JsonObject
        {
            ["speed"] = Speed.ToString(),
            ["windowWidth"] = WindowWidth,
            ["windowHeight"] = WindowHeight,
            ["volume"] = Volume,
            ["music"] = MusicVolume,
            ["lastPlayer"] = LastPlayer,
            ["lastAddress"] = LastAddress,
            ["warnOnDraftDone"] = WarnOnDraftDone,
            ["addWonCardsToDeck"] = AddWonCardsToDeck,
            ["lastCardPlace"] = LastCardPlace?.ToString(),
            ["equipNewGear"] = EquipNewGear,
            ["keepRunSaveCopyAtEveryRewardPick"] = KeepRunSaveCopyAtEveryRewardPick,
            ["newLook"] = NewLook,
            ["lanes"] = DeckJson(LaneDeck),
            ["lanesOpen"] = DeckJson(LaneDeckOpen),
            ["lanesOf"] = DecksJson(LaneDecks),
            ["lanesOpenOf"] = DecksJson(LaneDecksOpen),
            ["laneDifficulty"] = LaneDifficulty.ToString(),
            ["laneTeams"] = LaneTeams,
            ["laneSaved"] = LaneSaved,
            ["laneSpeed"] = LaneSpeed.ToString(),
            ["rules"] = new JsonObject
            {
                ["pveSeconds"] = Rules.PvESeconds, ["pvpSeconds"] = Rules.PvPSeconds, ["fastPvp"] = Rules.FastPvP,
                ["showBattleReport"] = Rules.ShowBattleReport, ["petPlaces"] = Rules.PetPlaces, ["bossCheats"] = Rules.BossCheats, ["runMana"] = Rules.RunMana,
                ["gear"] = Rules.Gear, ["computerGear"] = Rules.ComputerGear,
                ["stats"] = new JsonObject(WizardStats.Sliders.Select(s => KeyValuePair.Create(Camel(s.Id), (JsonNode?)s.Get(Rules.Stats)))),
            },
            ["tournament"] = new JsonObject
            {
                ["size"] = TournamentSize,
                ["lives"] = TournamentRules.Lives,
                ["randomWizards"] = TournamentRules.RandomWizards,
                ["teamSize"] = TournamentRules.TeamSize,
                ["schools"] = new JsonArray(TournamentSchools.Select(s => (JsonNode?)(s ?? "random")).ToArray()),
            },
            ["lastChoices"] = new JsonObject
            {
                ["playerSchool"] = c.PlayerSchool,
                ["opponentSchool"] = c.OpponentSchool,
                ["format"] = c.Format.ToString(),
                ["sideSize"] = c.SideSize,
                ["level"] = c.Level,
                ["seed"] = c.Seed,
                ["difficulty"] = c.Difficulty.ToString(),
            },
        };
        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>The opponent's difficulty of the saved choices: the <c>difficulty</c> name when it is one of the three; else the older <c>easyOpponent</c> flag
    /// (true = Easy, false = Medium); else <paramref name="otherwise"/> (Medium). A missing or unknown value is never Easy by accident.</summary>
    private static Difficulty ReadDifficulty(JsonElement lc, Difficulty otherwise)
    {
        if (Str(lc, "difficulty") is { } name && !int.TryParse(name, out _) && Enum.TryParse(name, ignoreCase: true, out Difficulty parsed) && Enum.IsDefined(parsed))
            return parsed;
        return Bool(lc, "easyOpponent") is { } easy ? (easy ? Difficulty.Easy : Difficulty.Medium) : otherwise;
    }

    /// <summary>Reads settings from text, field by field. Anything unreadable or out of range becomes its default.</summary>
    public static Settings Parse(string json)
    {
        var defaults = new Settings();
        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(json);
            root = doc.RootElement.Clone();
        }
        catch (JsonException)
        {
            return defaults;
        }
        if (root.ValueKind != JsonValueKind.Object) return defaults;

        var speed = defaults.Speed;
        if (Str(root, "speed") is { } s && Enum.TryParse(s, ignoreCase: true, out PlaySpeed parsed) && !int.TryParse(s, out _)
            && Enum.IsDefined(parsed))
            speed = parsed;

        int width = defaults.WindowWidth, height = defaults.WindowHeight;
        if (Int(root, "windowWidth") is { } w && Int(root, "windowHeight") is { } h
            && w >= MinWindowWidth && h >= MinWindowHeight && w <= MaxWindowSize && h <= MaxWindowSize)
        {
            width = w;
            height = h;
        }

        double Loud(string name, double otherwise) =>
            root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && d >= 0.0 && d <= 1.0 ? d : otherwise;

        var choices = defaults.LastChoices;
        if (root.TryGetProperty("lastChoices", out var lc) && lc.ValueKind == JsonValueKind.Object)
        {
            var format = choices.Format;
            if (Str(lc, "format") is { } f && Enum.TryParse(f, ignoreCase: true, out DuelFormat pf) && !int.TryParse(f, out _)
                && Enum.IsDefined(pf))
                format = pf;
            int side = Int(lc, "sideSize") is { } n && n is >= 1 and <= DuelChoices.MaxSide ? n : choices.SideSize;
            choices = choices with
            {
                PlayerSchool = Str(lc, "playerSchool"),
                OpponentSchool = Str(lc, "opponentSchool"),
                Format = format,
                SideSize = side,
                Level = Int(lc, "level") is { } level ? WizardLevels.Fit(level) : choices.Level,
                Seed = Int(lc, "seed"),
                Difficulty = ReadDifficulty(lc, choices.Difficulty),
            };
        }

        int size = defaults.TournamentSize;
        var rules = defaults.TournamentRules;
        var schools = new string?[TournamentRules.ManyLives];
        if (root.TryGetProperty("tournament", out var t) && t.ValueKind == JsonValueKind.Object)
        {
            // U14 (0.8.4.3): the size is the entrant count (solo) or the team count (team), DECOUPLED from the duel side size, so the whole 2..32
            // range is offered (was the discrete solo set {2,4,6,8,16}). Out of range keeps the default.
            if (Int(t, "size") is >= 2 and <= 32) size = Int(t, "size")!.Value;
            var read = new TournamentRules(Int(t, "lives") ?? 1, Bool(t, "randomWizards") ?? false)
            {
                TeamSize = Int(t, "teamSize") is >= 1 and <= 4 ? Int(t, "teamSize")!.Value : 1,
            };
            if (read.IsSane) rules = read;
            if (t.TryGetProperty("schools", out var all) && all.ValueKind == JsonValueKind.Array)
                foreach (var (one, i) in all.EnumerateArray().Take(schools.Length).Select((e, i) => (e, i)))
                    schools[i] = one.ValueKind == JsonValueKind.String && DuelSetup.IsMainSchool(one.GetString()) ? one.GetString() : null;
        }

        var game = defaults.Rules;
        if (root.TryGetProperty("rules", out var r) && r.ValueKind == JsonValueKind.Object)
            game = new GameRules
            {
                PvESeconds = Int(r, "pveSeconds") is { } pve && GameRules.TurnChoices.Contains(pve) ? pve : game.PvESeconds,
                PvPSeconds = Int(r, "pvpSeconds") is { } pvp && GameRules.TurnChoices.Contains(pvp) ? pvp : game.PvPSeconds,
                FastPvP = r.TryGetProperty("fastPvp", out var fast) && fast.ValueKind is JsonValueKind.True or JsonValueKind.False ? fast.GetBoolean() : game.FastPvP,
                ShowBattleReport = r.TryGetProperty("showBattleReport", out var rep) && rep.ValueKind is JsonValueKind.True or JsonValueKind.False ? rep.GetBoolean() : game.ShowBattleReport,
                PetPlaces = r.TryGetProperty("petPlaces", out var pets) && pets.ValueKind is JsonValueKind.True or JsonValueKind.False ? pets.GetBoolean() : game.PetPlaces,
                BossCheats = Bool(r, "bossCheats") ?? game.BossCheats, RunMana = Bool(r, "runMana") ?? game.RunMana,
                Gear = Bool(r, "gear") ?? game.Gear, ComputerGear = Bool(r, "computerGear") ?? game.ComputerGear,
                Stats = r.TryGetProperty("stats", out var st) && st.ValueKind == JsonValueKind.Object
                    ? WizardStats.Sliders.Aggregate(new WizardStats(), (s, slider) =>
                        Int(st, Camel(slider.Id)) is { } v && v >= slider.Min && v <= slider.Max ? slider.Set(s, v) : s)
                    : game.Stats,
            };

        return new Settings
        {
            Rules = game,
            TournamentSize = size, TournamentRules = rules, TournamentSchools = schools,
            LastChoices = choices, Speed = speed, WindowWidth = width, WindowHeight = height,
            Volume = Loud("volume", defaults.Volume), MusicVolume = Loud("music", defaults.MusicVolume),
            LastPlayer = Str(root, "lastPlayer"), LastAddress = Str(root, "lastAddress"),
            WarnOnDraftDone = Bool(root, "warnOnDraftDone") ?? defaults.WarnOnDraftDone,
            AddWonCardsToDeck = Bool(root, "addWonCardsToDeck") ?? defaults.AddWonCardsToDeck,
            LastCardPlace = Str(root, "lastCardPlace") is { } place && !int.TryParse(place, out _) && Enum.TryParse(place, ignoreCase: true, out Roguelike.CardDestination pile) ? pile : null,
            NewLook = Bool(root, "newLook") ?? defaults.NewLook,
            LaneDeck = DeckOf(root, "lanes"),
            LaneDeckOpen = DeckOf(root, "lanesOpen"),
            LaneDecks = DecksOf(root, "lanesOf", DeckOf(root, "lanes")),
            LaneDecksOpen = DecksOf(root, "lanesOpenOf", DeckOf(root, "lanesOpen")),
            LaneTeams = Bool(root, "laneTeams") ?? defaults.LaneTeams,
            LaneSaved = Bool(root, "laneSaved") ?? defaults.LaneSaved,
            LaneSpeed = Str(root, "laneSpeed") is { } laneSpeed && !int.TryParse(laneSpeed, out _) && Enum.TryParse(laneSpeed, ignoreCase: true, out PlaySpeed laneRate) ? laneRate : defaults.LaneSpeed,
            LaneDifficulty = Str(root, "laneDifficulty") is { } lane && !int.TryParse(lane, out _) && Enum.TryParse(lane, ignoreCase: true, out Difficulty how) ? how : defaults.LaneDifficulty,
            EquipNewGear = Bool(root, "equipNewGear") ?? defaults.EquipNewGear,
            KeepRunSaveCopyAtEveryRewardPick = Bool(root, "keepRunSaveCopyAtEveryRewardPick") ?? defaults.KeepRunSaveCopyAtEveryRewardPick,
        };
    }

    private static JsonArray Names(IEnumerable<string> names) => new(names.Select(n => (JsonNode?)n).ToArray());
    private static string[] Names(JsonElement o, string name) =>
        o.TryGetProperty(name, out var all) && all.ValueKind == JsonValueKind.Array ? all.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToArray() : [];

    private static string Camel(string id) => char.ToLowerInvariant(id[0]) + id[1..];

    private static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;

    private static int? Int(JsonElement o, string name) =>
        o.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out var n) ? n : null;

    private static bool? Bool(JsonElement o, string name) =>
        o.TryGetProperty(name, out var e) && e.ValueKind is JsonValueKind.True or JsonValueKind.False ? e.GetBoolean() : null;
}
