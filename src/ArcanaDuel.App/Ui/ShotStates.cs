using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>Crafted <see cref="DuelView"/>s for the <c>--shot</c> set (app2d-spec §6). Built from the record snapshots
/// the player sees, with spells taken from the real starter pack, so the shots show the same controls and words.</summary>
internal static class ShotStates
{
    /// <summary>Three players at different speeds, one of whom has picked, for a picture of the vote.</summary>
    internal static readonly IReadOnlyList<ArcanaDuel.Play.Net.SpeedOf> Speeds = new ArcanaDuel.Play.Net.SpeedOf[]
    {
        new("Mira Stormscale", ArcanaDuel.Play.PlaySpeed.Fast, null), new("Ben", ArcanaDuel.Play.PlaySpeed.Instant, ArcanaDuel.Play.PlaySpeed.Fast), new("Cleo", ArcanaDuel.Play.PlaySpeed.Normal, null),
    };

    /// <summary>Only the pictures with a file name like this are drawn (<c>--shot &lt;folder&gt; --only page_19</c>); null = all of them.</summary>
    public static System.Text.RegularExpressions.Regex? Only { get; set; }

    /// <summary>Only pictures of career mode are asked for, so nothing else has to be made.</summary>
    public static bool OnlyCareer => Only?.ToString().StartsWith("career", StringComparison.Ordinal) == true;

    public static bool Wanted(string name) => Only is null || Only.IsMatch(name);

    public sealed record Shot(string Name, DuelView View, bool YourTurn, int? Selected,
        IReadOnlyList<Seat> Targetable, string? Info, IReadOnlyList<LogLine>? Log)
    {
        /// <summary>The enemies clicked so far for a card on several.</summary>
        public IReadOnlyList<Seat> Picked { get; init; } = Array.Empty<Seat>();
    }

    private static WizardView Wiz(int team, int pos, string name, string school, int hp, int max,
        int plain, int power, bool player, bool down, params CombatantEffect[] fx) =>
        new(new Seat(team, pos), name, school, 50, down ? 0 : hp, max, plain, power, fx, down, player) { Mana = 120 - 13 * pos, MaxMana = 120 };

    /// <summary>The longest numbers a wizard can have: level 180 with gear, five digits of health and three of mana.</summary>
    private static WizardView Longest(WizardView w) => w with { Level = 180, Health = 15234, MaxHealth = 15234, Mana = 290, MaxMana = 290 };

    private static CombatantEffect Fx(CombatantEffectKind kind, double pct = 0, int amount = 0, int remaining = 1,
        double incoming = 0, params string[] schools) =>
        new(kind, pct, schools, amount, remaining) 
        {
            SpellId = "x",
            Modifiers = kind == CombatantEffectKind.Aura ? new AuraEffect(pct, incoming, remaining).Modifiers : Array.Empty<Modifier>(),
        };

    private static DuelView View(IReadOnlyList<WizardView> wiz, IReadOnlyList<CardView> hand, int side,
        int round = 3, int mainCount = 9, int sideCount = 4, Seat? acting = null) =>
        new(round, 0, DuelFormat.PvPAlternating, wiz.Select(w => w.Seat).ToArray(), acting ?? new Seat(0, 0), wiz, hand, mainCount, sideCount);

    private static readonly ContentPackSpells Spells = new();

    public static IReadOnlyList<Shot> All()
    {
        return new[] { Fresh1v1(), Big3v3(), Big4v4(), GlobalAndCharms(), PrismsAndAbsorbs(), Choosing(), PickingSeveral(), Enchanting(), Fusing(), Minions(), Shadow(), HandShowcase(), Defeated(),
            MythMinions(), Pets4v4(), Pets8v8(), RunFoes(), RunFoesArc5(), RunHamster(), RunHamster(costume: true), RunQueen(), TreasureAndItems() };
    }

    /// <summary>A run's fight in the second arc (task 5.2): the player and a friend against Nutcracker Crab and Icicle Bugle, a variant that wears the Honking Bugle's
    /// drawing in ice colours. Each enemy stands as its own drawing.</summary>
    public static Shot RunFoes()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 3120, 3480, 2, 1, player: true, down: false) with { Level = 56 },
            Wiz(0, 1, "Dara Galecrest", "storm", 2950, 2950, 1, 0, player: false, down: false) with { Level = 56 },
            Wiz(1, 0, "Nutcracker Crab", "fire", 3600, 3600, 1, 0, player: false, down: false) with { Level = 52, Boss = "rogue.nutcracker-crab", Mana = null, MaxMana = 0 },
            Wiz(1, 1, "Icicle Bugle", "ice", 2410, 3350, 2, 0, player: false, down: false) with { Level = 52, Boss = "rogue.icicle-bugle", Looks = "rogue.honking-bugle", Mana = null, MaxMana = 0 },
        };
        return new Shot("run-foes-arc2", View(wiz, Spells.StarterHand(), side: 2, round: 2, mainCount: 10),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.",
            new[] { LogLine.Plain("Round 2."), LogLine.Plain("Your turn.") });
    }

    /// <summary>A run's fight in the fifth arc (task 5.2, second half): the player and a friend against Madame Thunderclap and Overheated Robot, a variant that wears
    /// the Overfriendly Robot's drawing in fire colours.</summary>
    public static Shot RunFoesArc5()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 5120, 5480, 3, 1, player: true, down: false) with { Level = 170 },
            Wiz(0, 1, "Dara Galecrest", "storm", 4950, 4950, 2, 0, player: false, down: false) with { Level = 170 },
            Wiz(1, 0, "Madame Thunderclap", "storm", 9800, 9800, 2, 0, player: false, down: false) with { Level = 174, Boss = "rogue.madame-thunderclap", Mana = null, MaxMana = 0 },
            Wiz(1, 1, "Overheated Robot", "fire", 4100, 5350, 1, 0, player: false, down: false) with { Level = 173, Boss = "rogue.overheated-robot", Looks = "rogue.overfriendly-robot", Mana = null, MaxMana = 0 },
        };
        return new Shot("run-foes-arc5", View(wiz, Spells.StarterHand(), side: 2, round: 3, mainCount: 9),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.",
            new[] { LogLine.Plain("Round 3."), LogLine.Plain("Your turn.") });
    }

    /// <summary>The boss of the fourth arc (task 5.4): the Moon Hamster in his wheel has turned two of the four wizards into his creatures (a Zappy Firefly and
    /// a Snowball Pup); with "costume" he wears an old boss's costume himself (Grimble Drudge's crown, one of his four for three rounds).</summary>
    public static Shot RunHamster(bool costume = false)
    {
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        WizardView As(WizardView wizard, string shape, int rounds)
        {
            var kind = pack.Shapes.First(s => s.Id == shape);
            return wizard with { SchoolId = kind.SchoolId, MaxHealth = kind.MaxHealth, Health = kind.MaxHealth * 4 / 5, Shape = new ShapeView(kind, rounds) };
        }
        var hamster = Wiz(1, 0, "The Moon Hamster", "moon", 41000, 52000, 3, 2, player: false, down: false)
            with { Level = 140, Boss = "rogue.the-moon-hamster", Mana = null, MaxMana = 0 };
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 4120, 4480, 0, 0, player: true, down: false) with { Level = 136 },
            As(Wiz(0, 1, "Dara Galecrest", "storm", 3950, 3950, 0, 0, player: false, down: false) with { Level = 136 }, "shape.zappy-firefly", 4),
            As(Wiz(0, 2, "Bram Frostvar", "ice", 4400, 4400, 0, 0, player: false, down: false) with { Level = 136 }, "shape.snowball-pup", 4),
            Wiz(0, 3, "Mabel Thicketby", "life", 4300, 4300, 0, 0, player: false, down: false) with { Level = 136 },
            costume ? As(hamster, "shape.hamster-in-a-crown", 3) : hamster,
            Wiz(1, 1, "King of Cold Soup", "ice", 6200, 6200, 1, 0, player: false, down: false) with { Level = 138, Boss = "rogue.king-of-cold-soup", Mana = null, MaxMana = 0 },
        };
        return new Shot(costume ? "run-hamster-costume" : "run-hamster", View(wiz, Spells.StarterHand(), side: 4, round: costume ? 5 : 2, mainCount: 9),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.",
            new[] { LogLine.Plain(costume ? "Round 5." : "Round 2."), LogLine.Plain("Your turn.") });
    }

    /// <summary>The boss of the second arc (task 5.4): Queen Spindle-Silk with one of her forms beside her (Icebound Spindle-Silk).</summary>
    public static Shot RunQueen()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 2720, 3480, 2, 1, player: true, down: false) with { Level = 60 },
            Wiz(0, 1, "Dara Galecrest", "storm", 2950, 2950, 1, 0, player: false, down: false) with { Level = 60 },
            Wiz(1, 0, "Queen Spindle-Silk", "death", 14800, 16000, 3, 1, player: false, down: false) with { Level = 64, Boss = "rogue.queen-spindle-silk", Mana = null, MaxMana = 0 },
            Wiz(1, 1, "Icebound Spindle-Silk", "ice", 5600, 5600, 1, 0, player: false, down: false) with { Level = 62, Boss = "rogue.icebound-spindle-silk", Mana = null, MaxMana = 0 },
        };
        return new Shot("run-queen", View(wiz, Spells.StarterHand(), side: 2, round: 3, mainCount: 9),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.",
            new[] { LogLine.Plain("Round 3."), LogLine.Plain("Your turn.") });
    }

    /// <summary>The pack of the gearset pages (task 6.3).</summary>
    public static ArcanaDuel.Content.ContentPack GearPack { get; } = GearSets.PackFor(ArcanaDuel.Content.SampleContent.StarterPack,
        RunPools.FromBytes(ArcanaDuel.Content.SampleContent.DefaultRoguePoolBytes)!.Value.RunPack);

    /// <summary>A player who has found 40 hats, the ones with the longest names among them, and a few pieces of every other slot, with a full fire set at level 50 and at level 180.</summary>
    public static Player GearSetPlayer(PlayerStore store)
    {
        var fire = GearPack.Gear.Where(g => RunGear.IsReal(g) && RunGear.FitsSchool(g, "fire") && g.ItemCards.All(c => GearPack.Spells.Any(s => s.Id == c.SpellId))).ToArray();
        Gear[] Best(int level) => RunGear.Slots.Select(slot => fire.Where(g => g.Slot == slot && g.Level <= level).OrderByDescending(g => g.Level).ThenByDescending(g => g.SchoolOnly)
            .ThenByDescending(g => GearText.Stats(g).Count).ThenBy(g => g.Id, StringComparer.Ordinal).First()).ToArray();
        var (fifty, top) = (Best(50), Best(180));
        var hats = fire.Where(g => g.Slot == "hat" && g.Level <= 50).OrderByDescending(g => g.Name.Length).ThenBy(g => g.Id, StringComparer.Ordinal).Take(40);
        var more = RunGear.Slots.Skip(1).SelectMany(slot => fire.Where(g => g.Slot == slot && g.Level is 30 or 40 or 100).Take(4));
        var player = store.Found(store.SignIn("RoosterCat", out _)!, fifty.Concat(top).Concat(hats).Concat(more).Select(g => g.Id), out _);
        foreach (var (level, pieces) in new[] { (50, fifty), (180, top) })
            player = store.SaveGearSet(player, new GearSet("fire", level, pieces.ToDictionary(g => g.Slot, g => g.Id)), out _);
        return player;
    }

    /// <summary>The same player with a set for every school at level 50 and a fire set of two pieces over it.</summary>
    public static Player GearSetPlayerEvery(PlayerStore store)
    {
        var player = GearSetPlayer(store);
        var any = GearPack.Gear.Where(g => RunGear.IsReal(g) && !g.SchoolOnly && g.Level is >= 30 and <= 50 && g.ItemCards.All(c => GearPack.Spells.Any(s => s.Id == c.SpellId)))
            .GroupBy(g => g.Slot).ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.Level).ThenBy(p => p.Id, StringComparer.Ordinal).First().Id);
        player = store.Found(player, any.Values, out _);
        player = store.SaveGearSet(player, new GearSet(GearSets.Every, 50, any), out _);
        var fire = GearSets.At(player.GearSets, "fire", 50);
        return store.SaveGearSet(player, fire with { BySlot = fire.BySlot.Where(p => p.Key is "hat" or "ring").ToDictionary(p => p.Key, p => p.Value) }, out _);
    }

    public static Shot Big3v3()
    {
        var mine = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1120, 1493, 2, 1, true, false,
                Fx(CombatantEffectKind.Blade, 0.35, schools: "fire"), Fx(CombatantEffectKind.Shield, -0.5, schools: "ice"),
                Fx(CombatantEffectKind.HealOverTime, amount: 70, remaining: 2)),
            Wiz(0, 1, "Dara Galecrest", "storm", 820, 1200, 1, 0, false, false,
                Fx(CombatantEffectKind.Blade, 0.35, schools: "storm"), Fx(CombatantEffectKind.Weakness, -0.25, schools: "storm")),
            Wiz(0, 2, "Ezren Thornbrook", "life", 1500, 1980, 0, 2, false, false,
                Fx(CombatantEffectKind.StunBlock), Fx(CombatantEffectKind.Trap, 0.40, schools: "life")),
        };
        var theirs = new[]
        {
            Wiz(1, 0, "Bryn Frostvar", "ice", 1600, 2019, 2, 0, false, false,
                Fx(CombatantEffectKind.Shield, -0.8, schools: "fire"), Fx(CombatantEffectKind.Trap, 0.40, schools: "fire")),
            Wiz(1, 1, "Fenn Grimmel", "death", 540, 1774, 1, 0, false, false,
                Fx(CombatantEffectKind.DamageOverTime, amount: 95, remaining: 2, schools: "death")),
            Wiz(1, 2, "Gale Sandoval", "balance", 1853, 1853, 0, 1, false, false,
                Fx(CombatantEffectKind.Aura, incoming: 0.15, remaining: 2), Fx(CombatantEffectKind.Blade, 0.35, schools: "balance")),
        };
        var wiz = mine.Concat(theirs).ToArray();
        return new Shot("three-v-three", View(wiz, Spells.StarterHand(), side: 3, round: 3, mainCount: 8),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.",
            new[] { LogLine.Plain("Round 3."), LogLine.Plain("Your turn.") });
    }

    public static Shot Fresh1v1()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1493, 1493, 1, 0, player: true, down: false),
            Wiz(1, 0, "Bryn Frostvar", "ice", 2019, 2019, 1, 0, player: false, down: false),
        };
        return new Shot("start-of-duel-1v1", View(wiz, Spells.StarterHand(), side: 1, round: 1, mainCount: 12),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass. (Right-click a card to discard it.)",
            new[] { LogLine.Plain("The duel begins. Your side goes first."), LogLine.Plain("Round 1.") });
    }

    public static Shot Big4v4()
    {
        var mine = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 980, 1493, 2, 1, true, false,
                Fx(CombatantEffectKind.Blade, 0.35, schools: "fire"), Fx(CombatantEffectKind.Blade, 0.30, schools: "fire"),
                Fx(CombatantEffectKind.Shield, -0.5, remaining: 1, schools: "ice"), Fx(CombatantEffectKind.Aura, 0.10, incoming: -0.10, remaining: 3),
                Fx(CombatantEffectKind.HealOverTime, amount: 70, remaining: 3)),
            Wiz(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 0, false, false,
                Fx(CombatantEffectKind.Weakness, -0.25, schools: "storm"), Fx(CombatantEffectKind.DamageOverTime, amount: 95, remaining: 2, schools: "fire"),
                Fx(CombatantEffectKind.Blade, 0.35, schools: "storm")),
            Wiz(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false,
                Fx(CombatantEffectKind.StunBlock), Fx(CombatantEffectKind.Trap, 0.40, schools: "myth"), Fx(CombatantEffectKind.Shield, -0.8, schools: "myth")),
            Wiz(0, 3, "Ezren Thornbrook", "life", 1200, 1980, 3, 0, false, false,
                Fx(CombatantEffectKind.HealOverTime, amount: 120, remaining: 2), Fx(CombatantEffectKind.Blade, 0.35, schools: "life")),
        };
        var theirs = new[]
        {
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false,
                Fx(CombatantEffectKind.Shield, -0.8, schools: "fire"), Fx(CombatantEffectKind.Shield, -0.5, schools: "storm"),
                Fx(CombatantEffectKind.Trap, 0.40, schools: "fire"), Fx(CombatantEffectKind.Weakness, -0.35, schools: "ice")),
            Wiz(1, 1, "Fenn Grimmel", "death", 300, 1774, 1, 0, false, false,
                Fx(CombatantEffectKind.DamageOverTime, amount: 110, remaining: 3, schools: "death"), Fx(CombatantEffectKind.Weakness, -0.25, schools: "death")),
            Wiz(1, 2, "Gale Sandoval", "balance", 1853, 1853, 0, 1, false, false,
                Fx(CombatantEffectKind.Aura, incoming: 0.15, remaining: 2), Fx(CombatantEffectKind.Blade, 0.35, schools: "balance"), Fx(CombatantEffectKind.Stun)),
            Wiz(1, 3, "Hale Emberkin", "fire", 760, 1493, 1, 0, false, false,
                Fx(CombatantEffectKind.Trap, 0.25, schools: "fire"), Fx(CombatantEffectKind.Trap, 0.40, schools: "life"), Fx(CombatantEffectKind.Blade, 0.35, schools: "fire")),
        };
        mine[0] = mine[0] with { PlainPips = 1, SchoolPips = new[] { "fire", "fire", "ice" }, PipSchool = "ice", StoredPower = 0.65 };
        mine[2] = mine[2] with { PowerPips = 0, SchoolPips = new[] { "myth", "myth", "myth", "myth", "storm", "storm", "life" } };
        theirs[0] = theirs[0] with { SchoolPips = new[] { "ice", "death", "balance" } };
        var wiz = mine.Concat(theirs).ToArray();
        var log = new[]
        {
            LogLine.Plain("Round 3."),
            LogLine.Plain("Aric Emberkin casts Cinder Strike."),
            LogLine.Plain("Bryn Frostvar takes 418 Fire damage."),
            LogLine.Plain("Fenn Grimmel takes 110 Death damage over time."),
        };
        return new Shot("four-v-four-many-effects", View(wiz, Spells.StarterHand(), side: 4, round: 3, mainCount: 6),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.", log);
    }

    /// <summary>8 against 8 (0.8.3): the four a side of <see cref="Big4v4"/> and four more on each side, one of them down.</summary>
    public static Shot Big8v8()
    {
        var four = Big4v4();
        string[] schools = { "ice", "death", "balance", "myth" }, names = { "Cornelius Puddingstone", "Philippa Quillfeather", "Bartholomew Gooseberry", "Winifred Candlewick" };
        string[] theirSchools = { "storm", "life", "fire", "ice" }, theirNames = { "Archibald Mossbottom", "Lavinia Pepperpot", "Ottoline Buttonhook", "Ambrose Wickerbasket" };
        var more = Enumerable.Range(0, 4).SelectMany(i => new[]
        {
            Wiz(0, 4 + i, names[i], schools[i], 900 + 150 * i, 1600, 1 + i % 2, i % 2, false, false,
                Fx(CombatantEffectKind.Blade, 0.25, schools: schools[i])),
            Wiz(1, 4 + i, theirNames[i], theirSchools[i], 700 + 200 * i, 1700, i % 3, 1, false, i == 2,
                Fx(CombatantEffectKind.Shield, -0.4, schools: "fire")),
        });
        var wiz = four.View.Wizards.Concat(more).OrderBy(w => w.Seat.Team).ThenBy(w => w.Seat.Position).Select(w => w.Seat == new Seat(0, 2) || w.Seat == new Seat(0, 6) ? Longest(w) : w).ToArray();
        return four with { Name = "eight-v-eight", View = View(wiz, Spells.StarterHand(), side: 8, round: 3, mainCount: 6) };
    }

    /// <summary>The signs of 0.7.4: prisms, absorbs, dispels, the cover against them, damage that comes all at once; X cards in the hand.</summary>
    public static Shot PrismsAndAbsorbs()
    {
        static CombatantEffect Prism(string from, string to, bool charm = false) => Fx(CombatantEffectKind.Prism, schools: from) with { To = to, IsCharm = charm };
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1120, 1493, 3, 2, true, false, Fx(CombatantEffectKind.Absorb, amount: 400), Fx(CombatantEffectKind.Blade, 0.35, schools: "fire")),
            Wiz(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 0, false, false, Fx(CombatantEffectKind.Counter, schools: "storm")),
            Wiz(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false, Fx(CombatantEffectKind.CounterCover), Fx(CombatantEffectKind.Absorb, amount: 125)),
            Wiz(0, 3, "Gale Sandoval", "balance", 1200, 1980, 3, 0, false, false, Prism("balance", "death", charm: true), Fx(CombatantEffectKind.Blade, 0.35, schools: "death")),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false, Prism("fire", "ice"), Fx(CombatantEffectKind.Trap, 0.40, schools: "ice")),
            Wiz(1, 1, "Fenn Grimmel", "death", 300, 1774, 1, 0, false, false, Fx(CombatantEffectKind.DamageOverTime, amount: 300, remaining: 5, schools: "fire") with { AtEnd = true }),
            Wiz(1, 2, "Mabel Thicketby", "life", 1853, 1853, 0, 1, false, false, Prism("life", "death"), Fx(CombatantEffectKind.Counter, schools: "life")),
            Wiz(1, 3, "Hale Emberkin", "fire", 760, 1493, 1, 0, false, false, Fx(CombatantEffectKind.Absorb, amount: 800)),
        };
        var view = View(wiz, Spells.Hand("fire.frosty-mirror", "fire.very-bad-dog", "fire.short-fuse", "fire.eyebrows-on-fire",
            "balance.three-sided-coin", "life.sunday-sunrise", "balance.dry-bones-edge"), side: 4, round: 5, mainCount: 6);
        return new Shot("prisms-and-absorbs", view, YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.",
            new[] { LogLine.Plain("Round 5."), LogLine.Plain("Aric Emberkin casts Frosty Mirror."), LogLine.Plain("Your turn.") });
    }

    /// <summary>A global in force, charms of every kind, an aura that changes several things, and the widest new cards in the hand.</summary>
    public static Shot GlobalAndCharms()
    {
        static CombatantEffect Charm(Stat stat, double pct, params string[] schools) =>
            Fx(CombatantEffectKind.Charm, pct, schools: schools) with { Stat = stat };
        static CombatantEffect Aura(string id, int rounds)
        {
            var a = Spells.Effect<AuraEffect>(id);
            return new(CombatantEffectKind.Aura, a.OutgoingPercent, [], 0, rounds) { SpellId = id, Modifiers = a.Modifiers };
        }
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1120, 1493, 3, 2, true, false, Aura("star.portable-oven", 3),
                Charm(Stat.Pierce, 0.30, "fire"), Charm(Stat.Accuracy, 0.25), Fx(CombatantEffectKind.Blade, 0.45, schools: "fire")),
            Wiz(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 0, false, false, Charm(Stat.Accuracy, -0.45), Aura("death.good-boys-leash", 2)),
            Wiz(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false, Fx(CombatantEffectKind.StunBlock), Fx(CombatantEffectKind.StunBlock)),
            Wiz(0, 3, "Ezren Thornbrook", "life", 1200, 1980, 3, 0, false, false, Charm(Stat.Healing, 0.35), Charm(Stat.Healing, -0.65)),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false,
                Fx(CombatantEffectKind.Trap, 0.30, schools: "fire") with { OverTimeOnly = true }, Fx(CombatantEffectKind.Trap, 0.40, schools: "fire")),
            Wiz(1, 1, "Fenn Grimmel", "death", 300, 1774, 1, 0, false, false, Fx(CombatantEffectKind.Stun, remaining: 2)),
            Wiz(1, 2, "Gale Sandoval", "balance", 1853, 1853, 0, 1, false, false, Aura("star.sterner-look", 4)),
            Wiz(1, 3, "Hale Emberkin", "fire", 760, 1493, 1, 0, false, false, Charm(Stat.Pierce, 0.10)),
        };
        var view = View(wiz, Spells.Hand("fire.runaway-go-kart", "fire.king-of-the-barbecue", "fire.stolen-blanket", "fire.kitchen-fire",
            "life.butterfly-effect", "moon.hedgehog-costume", "star.sterner-look"), side: 4, round: 5, mainCount: 6) with { Global = Spells.Spell("fire.heat-wave") };
        return new Shot("global-and-charms", view, YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.",
            new[] { LogLine.Plain("Round 5."), LogLine.Plain("Aric Emberkin casts Heat Wave."), LogLine.Plain("Your turn.") });
    }

    public static Shot Choosing()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1120, 1493, 3, 1, true, false, Fx(CombatantEffectKind.Blade, 0.35, schools: "fire")),
            Wiz(0, 1, "Dara Galecrest", "storm", 900, 1200, 1, 0, false, false),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1500, 2019, 1, 0, false, false, Fx(CombatantEffectKind.Trap, 0.40, schools: "fire")),
            Wiz(1, 1, "Fenn Grimmel", "death", 640, 1774, 0, 1, false, false),
        };
        var hand = Spells.StarterHand();
        var attack = hand.First(c => c.Spell.IsDamaging && c.Spell.Mode == TargetMode.SingleEnemy);
        var view = View(wiz, hand, side: 2, round: 4, mainCount: 7);
        // The attack preview now shows in the centre panel (base damage, blades, traps, shields); the info line stays short.
        string info = $"Choosing a target for {attack.Spell.Name}. Click a glowing wizard.";
        return new Shot("choosing-a-target", view, YourTurn: true, Selected: attack.Id,
            new[] { new Seat(1, 0), new Seat(1, 1) }, info,
            new[] { LogLine.Plain("Round 4."), LogLine.Plain("Your turn.") });
    }

    /// <summary>A card on one to four enemies with three of them clicked.</summary>
    public static Shot PickingSeveral()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Edgar Moldwyn", "death", 1320, 1774, 2, 3, true, false, Fx(CombatantEffectKind.Blade, 0.40, schools: "death")),
            Wiz(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 0, false, false),
            Wiz(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false),
            Wiz(0, 3, "Gale Sandoval", "balance", 1200, 1980, 3, 0, false, false),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false, Fx(CombatantEffectKind.Trap, 0.30, schools: "death"), Fx(CombatantEffectKind.Shield, -0.50)),
            Wiz(1, 1, "Aric Emberkin", "fire", 300, 1493, 1, 0, false, false),
            Wiz(1, 2, "Mabel Thicketby", "life", 1853, 1853, 0, 1, false, false, Fx(CombatantEffectKind.Shield, -0.80, schools: "death")),
            Wiz(1, 3, "Hale Sparkwell", "storm", 760, 1200, 1, 0, false, false),
        };
        var hand = Spells.Hand("death.genie-with-fine-print", "death.frog-in-your-throat", "storm.bats-in-the-greenhouse", "life.tortoise-eats-its-greens", "myth.same-joke-twice", "balance.worm-in-the-sandbox", "balance.line-cutter");
        Seat[] all = [new(1, 0), new(1, 1), new(1, 2), new(1, 3)];
        return new Shot("picking-several", View(wiz, hand, side: 4, round: 6, mainCount: 6), YourTurn: true, Selected: hand[0].Id, all,
            $"{hand[0].Spell.Name} on Bryn, Aric, Mabel. Click Cast, or add another one.",
            new[] { LogLine.Plain("Round 6."), LogLine.Plain("Your turn.") }) { Picked = all[..3] };
    }

    /// <summary>An enchant picked up and the cards it fits on, one card enchanted already, a spell that comes next turn and things the
    /// other side hid.</summary>
    public static Shot Enchanting()
    {
        static CombatantEffect Hidden() => Fx(CombatantEffectKind.Hidden) with { Cloaked = true };
        static Spell Later(string id, string enchant) => Spells.Effect<EnchantEffect>(enchant).On(Spells.Spell(id))!;
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1120, 1493, 3, 2, true, false, Fx(CombatantEffectKind.Blade, 0.35, schools: "fire"), Hidden())
                with { Waiting = new[] { Later("fire.spark", "sun.very-early-alarm") } },
            Wiz(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 0, false, false, Hidden(), Hidden()),
            Wiz(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false, Fx(CombatantEffectKind.StunBlock)),
            Wiz(0, 3, "Gale Sandoval", "balance", 1200, 1980, 3, 0, false, false),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false, Hidden(), Fx(CombatantEffectKind.Trap, 0.40, schools: "fire"))
                with { Waiting = new[] { Later("ice.whiteout-squall", "sun.five-more-minutes") } },
            Wiz(1, 1, "Fenn Grimmel", "death", 300, 1774, 1, 0, false, false),
            Wiz(1, 2, "Mabel Thicketby", "life", 1853, 1853, 0, 1, false, false, Hidden()),
            Wiz(1, 3, "Hale Emberkin", "fire", 760, 1493, 1, 0, false, false),
        };
        var hand = Spells.Hand("sun.bucket-of-hot-sauce", "fire.spark", "fire.very-bad-dog", "fire.frosty-mirror", "fire.cinder-strike", "sun.super-glue", "sun.five-more-minutes").ToArray();
        hand[1] = hand[1] with { CanPay = true };
        var chili = Spells.Spell("sun.bowl-of-chili");
        hand[4] = hand[4] with { Spell = ((EnchantEffect)chili.Effects[0]).On(hand[4].Spell)!, EnchantName = chili.Name };
        return new Shot("enchanting", View(wiz, hand, side: 4, round: 5, mainCount: 6), YourTurn: true, Selected: hand[0].Id, Array.Empty<Seat>(),
            $"Click the card that {hand[0].Spell.Name} goes on.",
            new[] { LogLine.Plain("Round 5."), LogLine.Plain($"You put {chili.Name} on {hand[4].Spell.Name}."), LogLine.Plain("Your turn.") });
    }

    /// <summary>A card picked that goes with another one of the hand, one whose partner is still in the deck, and a finished one.</summary>
    public static Shot Fusing()
    {
        var wiz = Enumerable.Range(0, 8).Select(i => Wiz(i / 4, i % 4, new[] { "Aric Emberkin", "Dara Galecrest", "Caol Stonewing", "Gale Sandoval", "Bryn Frostvar", "Fenn Grimmel", "Mabel Thicketby", "Hale Emberkin" }[i],
            new[] { "fire", "storm", "myth", "balance", "ice", "death", "life", "fire" }[i], 1500, 2000, i == 0 ? 3 : 1, i % 2, i == 0, false)).ToArray();
        var hand = Spells.Hand("fire.spark", "ice.glacier-ram", "fire.kilnback-rhino", "storm.heron-on-a-power-line", "fire.frosty-mirror", "ice.ram-with-a-lighter", "death.sunburned-ghost").ToArray();
        FusionView Pair(int card, int? partner, string into) => new(hand[card].Id, partner is { } p ? hand[p].Id : null, Spells.Spell(into));
        var view = View(wiz, hand, side: 4, round: 5, mainCount: 6) with
        {
            Fusions = new[] { Pair(0, 1, "ice.ram-with-a-lighter"), Pair(1, 0, "ice.ram-with-a-lighter"), Pair(2, null, "balance.rhino-on-a-seesaw") },
        };
        return new Shot("fusing", view, YourTurn: true, Selected: hand[0].Id, new[] { new Seat(1, 0), new Seat(1, 1), new Seat(1, 2), new Seat(1, 3) },
            "Choosing a target for Flint Flick. Click a glowing wizard, or Glacier Ram to make Ram with a Lighter.",
            new[] { LogLine.Plain("Round 5."), LogLine.Plain("Aric Emberkin fuses Scorch Lance and Volt Heron into Heron on a Power Line."), LogLine.Plain("Your turn.") });
    }

    /// <summary>Two wizards a side and their four minions: one that has just come, one that was hit, one that works for the other side.</summary>
    public static Shot Minions()
    {
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        WizardView Pet(int team, int pos, string id, Seat owner, double health, int casts, bool arriving = false, int borrowed = 0, int pips = 0, params CombatantEffect[] fx)
        {
            var kind = pack.Minions.First(m => m.Id == id);
            int full = kind.HealthAt(50);
            return Wiz(team, pos, kind.Name, kind.SchoolId, (int)(full * health), full, pips - pips / 3, pips / 3, false, false, fx)
                with { Mana = null, MaxMana = 0, Minion = new MinionView(kind, owner, kind.Rank, casts, full, arriving, borrowed) };
        }
        Seat me = new(0, 0), friend = new(0, 1), rival = new(1, 0), other = new(1, 1);
        var wiz = new[]
        {
            Wiz(0, 0, "Caol Stonewing", "myth", 1320, 1500, 2, 2, true, false, Fx(CombatantEffectKind.Blade, 0.35, schools: "myth")),
            Wiz(0, 1, "Aric Emberkin", "fire", 1120, 1493, 1, 1, false, false),
            Pet(0, 2, "minion.guard-4", me, 0.7, 4, pips: 7, fx: Fx(CombatantEffectKind.Blade, 0.40)),
            Pet(0, 3, "minion.sir-toast", friend, 1, 6, arriving: true),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false, Fx(CombatantEffectKind.Trap, 0.35, schools: "myth"), Fx(CombatantEffectKind.Spike, 0.3)),
            Wiz(1, 1, "Fenn Grimmel", "death", 900, 1774, 1, 0, false, false),
            Pet(1, 2, "minion.bouncer", rival, 0.45, 5, pips: 5, fx: Fx(CombatantEffectKind.Shield, -0.5)),
            Pet(1, 3, "minion.ghost-5", other, 0.9, 3, borrowed: 2, pips: 3),
        };
        var hand = Spells.Hand("myth.cardboard-robot", "myth.bicycle-helmet", "myth.sold-for-parts", "fire.better-job-offer", "myth.troll-temp-agency", "myth.librarian-with-a-grudge", "myth.unpaid-overtime");
        hand = hand.Select(c => c with { CanPay = c.Spell.PipCost <= 6 }).ToArray();
        return new Shot("minions", View(wiz, hand, side: 4, round: 5, mainCount: 6), YourTurn: true, Selected: hand[3].Id, new[] { rival with { Position = 2 } },
            $"Choosing a target for {hand[3].Spell.Name}. Click a glowing minion.",
            new[] { LogLine.Plain("Round 5."), LogLine.Plain("Aric Emberkin brings Sir Toasts-a-Lot into the duel."), LogLine.Plain("Your turn.") });
    }

    /// <summary>Signs of treasure cards (gold), ordinary ones and ones an enchant made stronger, each with its percent, item cards in the hand, and two minions with the spell they cast next (user, playtest of 2026-12-22).</summary>
    public static Shot TreasureAndItems()
    {
        static CombatantEffect Tc(CombatantEffect e) => e with { FromTreasure = true };
        static CombatantEffect Sun(CombatantEffect e) => e with { BoostedBy = "sun" };
        Seat me = new(0, 0), friend = new(0, 1), foe = new(1, 0);
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1120, 1493, 3, 2, true, false, Tc(Fx(CombatantEffectKind.Blade, 0.40, schools: "fire")), Fx(CombatantEffectKind.Blade, 0.35, schools: "fire"), Sun(Fx(CombatantEffectKind.Blade, 0.45, schools: "fire")),
                Tc(Fx(CombatantEffectKind.Shield, -0.75, schools: "ice")), Fx(CombatantEffectKind.Shield, -0.7, schools: "ice"), Sun(Fx(CombatantEffectKind.Shield, -0.8, schools: "ice")), Tc(Fx(CombatantEffectKind.Absorb, amount: 1250))),
            Wiz(0, 1, "Caol Stonewing", "myth", 1320, 1500, 2, 1, false, false, Tc(Fx(CombatantEffectKind.Weakness, -0.30)) with { Protected = true }, Fx(CombatantEffectKind.Weakness, -0.25)),
            MinionAt(new Seat(0, 2), "minion.sir-toast", me, 0.8, 4, pips: 3),
            MinionAt(new Seat(0, 3), "minion.guard-4", friend, 1, 5, pips: 5),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false, Tc(Fx(CombatantEffectKind.Trap, 0.35, schools: "fire")), Fx(CombatantEffectKind.Trap, 0.30, schools: "fire"), Sun(Fx(CombatantEffectKind.Trap, 0.40, schools: "fire")),
                Tc(Fx(CombatantEffectKind.Shield, -0.5)) with { Protected = true }),
            Wiz(1, 1, "Fenn Grimmel", "death", 900, 1774, 1, 0, false, false, Tc(Fx(CombatantEffectKind.Weakness, -0.125, schools: "death"))),
        };
        static Spell Next(WizardView w) => w.Minion!.Kind.Ways.SelectMany(x => x).SelectMany(x => x.Spells).First();
        var hand = Spells.Hand("fire.spark", "fire.spark", "star.too-much-coffee", "item.star.too-much-coffee", "life.evergreen-mantle", "sun.reading-glasses");
        hand = hand.Select((c, i) => c with { CanPay = i != 4, IsItem = i is 1 or 3 or 4 }).ToArray();
        return new Shot("treasure-signs-and-item-cards", View(wiz, hand, side: 4, round: 4) with { Plans = new[] { new PlanView(wiz[2].Seat, Next(wiz[2]), new[] { foe }), new PlanView(wiz[3].Seat, Next(wiz[3]), new[] { new Seat(1, 1) }) } },
            YourTurn: true, Selected: hand[2].Id, new[] { me }, $"Ready to cast {hand[2].Spell.Name} on yourself. You can also click your own wizard.", new[] { LogLine.Plain("Round 4."), LogLine.Plain("Your turn.") });
    }

    /// <summary>A duel with a friend of level 60 in full gear, and the numbers a click on their name shows.</summary>
    public static (DuelView View, WizardView Friend, Play.Roguelike.RunStats Stats) FriendStats()
    {
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        var worn = pack.Gear.Where(g => g.Level <= 60 && g.School is "" or "storm").GroupBy(g => g.Slot).Select(g => g.OrderByDescending(p => p.Level).ThenBy(p => p.Id, StringComparer.Ordinal).First().Id).ToArray();
        SeatPlan Foe(string school) => new(school, Difficulty: Difficulty.Easy);
        using var session = DuelSession.Start(pack, new Play.Roguelike.RunDuelPlan(new DuelPlan(DuelFormat.PvE, 3, new[] { new SeatPlan("fire", "Aric Emberkin"), new SeatPlan("storm", "Dara Galecrest", Difficulty: Difficulty.Easy) { Level = 60, GearIds = worn } },
            new[] { Foe("life"), Foe("ice") }) { Level = 60 }, new[] { false, false }));
        return (session.View, session.View.Wizards.First(w => w.Seat == new Seat(0, 1)), session.StatsOf(new Seat(0, 1))!);
    }

    private static WizardView MinionAt(Seat seat, string id, Seat owner, double health, int casts, int number = 0, bool arriving = false, int pips = 0)
    {
        var kind = ArcanaDuel.Content.SampleContent.StarterPack.Minions.First(m => m.Id == id);
        int full = kind.HealthAt(50);
        return Wiz(seat.Team, seat.Position, kind.Name, kind.SchoolId, (int)(full * health), full, pips - pips / 3, pips / 3, false, false)
            with { Mana = null, MaxMana = 0, Minion = new MinionView(kind, owner, kind.Rank, casts, full, arriving, 0, number) };
    }

    /// <summary>A Myth wizard with three minions on the three free places of its side (0.8.4.1 item 8).</summary>
    public static Shot MythMinions()
    {
        Seat me = new(0, 0);
        var wiz = new[]
        {
            Wiz(0, 0, "Caol Stonewing", "myth", 1320, 1500, 2, 2, true, false) with { HasMinionPlace = true, MinionWouldReplace = true },
            MinionAt(new Seat(0, 1), "minion.guard-4", me, 0.8, 4, number: 0, pips: 4),
            MinionAt(new Seat(0, 2), "minion.guard-2", me, 1, 5, number: 1, pips: 2),
            MinionAt(new Seat(0, 3), "minion.guard-3", me, 1, 6, number: 2, arriving: true),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false),
        };
        var hand = Spells.Hand("myth.cardboard-robot", "myth.bicycle-helmet", "myth.sold-for-parts", "fire.better-job-offer", "myth.troll-temp-agency");
        return new Shot("myth-three-minions", View(wiz, hand, side: 4, round: 6, mainCount: 6), YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. A Myth wizard may have three minions.",
            new[] { LogLine.Plain("Round 6."), LogLine.Plain("Caol Stonewing brings One-Eyed Guard into the duel."), LogLine.Plain("Your turn.") });
    }

    /// <summary>4 against 4 with pet places (0.8.4.1 item 8a): minions on the places just behind their wizards, on both sides.</summary>
    public static Shot Pets4v4()
    {
        var four = Big4v4();
        var pets = new[]
        {
            MinionAt(new Seat(0, -1), "minion.guard-4", new Seat(0, 0), 0.7, 4, pips: 4),
            MinionAt(new Seat(0, -3), "minion.sir-toast", new Seat(0, 2), 1, 6, arriving: true),
            MinionAt(new Seat(1, -1), "minion.bouncer", new Seat(1, 0), 0.5, 5, pips: 3),
            MinionAt(new Seat(1, -4), "minion.ghost-4", new Seat(1, 3), 0.9, 3, pips: 2),
        };
        var wiz = four.View.Wizards.Concat(pets).OrderBy(w => w.Seat.Team).ThenBy(w => CircleLayout.OrderOf(w.Seat)).ToArray();
        return four with { Name = "pet-places-4v4", View = View(wiz, Spells.StarterHand(), side: 4, round: 4, mainCount: 6) };
    }

    /// <summary>8 against 8 with pet places: a pet behind some wizards of each row.</summary>
    public static Shot Pets8v8()
    {
        var eight = Big8v8();
        var pets = new[]
        {
            MinionAt(new Seat(0, -1), "minion.guard-4", new Seat(0, 0), 0.7, 4, pips: 4),
            MinionAt(new Seat(0, -6), "minion.sir-toast", new Seat(0, 5), 1, 6),
            MinionAt(new Seat(1, -2), "minion.bouncer", new Seat(1, 1), 0.5, 5, pips: 3),
            MinionAt(new Seat(1, -8), "minion.ghost-4", new Seat(1, 7), 0.9, 3, pips: 2),
        };
        var wiz = eight.View.Wizards.Concat(pets).OrderBy(w => w.Seat.Team).ThenBy(w => CircleLayout.OrderOf(w.Seat)).ToArray();
        return eight with { Name = "pet-places-8v8", View = View(wiz, Spells.StarterHand(), side: 8, round: 4, mainCount: 6) };
    }

    /// <summary>Shadow pips, a shadow form, pacts on both sides, a wizard creatures go for, a guardian and two wizards that are something else.</summary>
    public static Shot Shadow()
    {
        var pack = ArcanaDuel.Content.SampleContent.StarterPack;
        WizardView As(WizardView wizard, string shape, int rounds, double health)
        {
            var kind = pack.Shapes.First(s => s.Id == shape);
            return wizard with { SchoolId = kind.SchoolId, MaxHealth = kind.MaxHealth, Health = (int)(kind.MaxHealth * health), Shape = new ShapeView(kind, rounds) };
        }
        var angry = Spells.Effect<AuraEffect>("shadow.woke-up-angry");
        var form = Fx(CombatantEffectKind.Form, remaining: angry.Rounds) with { Modifiers = angry.Modifiers };
        static CombatantEffect Pact(CombatantEffectKind kind, Thing what, int size, int turns) => Fx(kind, 0.05, size, turns) with { What = what };
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1120, 1493, 3, 2, true, false, form, Fx(CombatantEffectKind.Blade, 0.35, schools: "fire"),
                Pact(CombatantEffectKind.Contract, Thing.HelpfulCharm, 2, 2)) with { ShadowPips = 2 },
            As(Wiz(0, 1, "Dara Galecrest", "storm", 640, 1200, 1, 1, false, false), "shape.goose", 4, 0.8),
            Wiz(0, 2, "Caol Stonewing", "myth", 1500, 1500, 0, 2, false, false, Fx(CombatantEffectKind.Guardian, 0.15)) with { ShadowPips = 1 },
            Wiz(0, 3, "Bram Frostvar", "ice", 1400, 2019, 3, 0, false, false, Fx(CombatantEffectKind.Taunt, remaining: 3)),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1400, 2019, 2, 1, false, false, Pact(CombatantEffectKind.Contract, Thing.HelpfulWard, 3, 1), Fx(CombatantEffectKind.Trap, 0.40, schools: "fire")),
            Wiz(1, 1, "Fenn Grimmel", "death", 900, 1774, 1, 0, false, false, Pact(CombatantEffectKind.Pact, Thing.HelpfulWard, 3, 1)) with { ShadowPips = 2 },
            As(Wiz(1, 2, "Mabel Thicketby", "life", 1853, 1853, 0, 1, false, false), "shape.walking-freezer", 2, 0.45),
            Wiz(1, 3, "Hale Sparkwell", "storm", 760, 1200, 1, 0, false, false, Fx(CombatantEffectKind.Confused, 0.5), Fx(CombatantEffectKind.Beguiled)),
        };
        var hand = Spells.Hand("fire.kettle-bull-sees-black", "shadow.imp-in-the-oven", "shadow.woke-up-angry", "fire.burnt-marshmallow-cannon", "moon.suddenly-a-crocodile", "fire.glass-of-warm-milk", "shadow.raccoon-after-midnight");
        hand = hand.Select(c => c with { CanPay = c.Spell.PipCost <= 7 }).ToArray();
        return new Shot("shadow", View(wiz, hand, side: 4, round: 7, mainCount: 5), YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Pick a card, draw treasure, or pass.",
            new[] { LogLine.Plain("Round 7."), LogLine.Plain("Your turn.") });
    }

    public static Shot HandShowcase()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 1493, 1493, 1, 0, true, false),
            Wiz(1, 0, "Bryn Frostvar", "ice", 2019, 2019, 1, 0, false, false),
        };
        var hand = Spells.ShowcaseHand();   // five cards: a treasure, some unaffordable, leaving empty slots
        return new Shot("hand-treasure-empty-unaffordable", View(wiz, hand, side: 1, round: 2, mainCount: 10, sideCount: 3),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Treasure cards have a gold frame; dimmed cards cost more pips than you have. Right-click any card to discard it.",
            new[] { LogLine.Plain("Round 2."), LogLine.Plain("Your turn.") });
    }

    public static Shot Defeated()
    {
        var wiz = new[]
        {
            Wiz(0, 0, "Aric Emberkin", "fire", 410, 1493, 4, 0, true, false, Fx(CombatantEffectKind.Blade, 0.35, schools: "fire")),
            Wiz(0, 1, "Dara Galecrest", "storm", 0, 1200, 0, 0, false, down: true),
            Wiz(1, 0, "Bryn Frostvar", "ice", 1500, 2019, 1, 0, false, false),
            Wiz(1, 1, "Fenn Grimmel", "death", 0, 1774, 0, 0, false, down: true),
        };
        return new Shot("a-defeated-wizard", View(wiz, Spells.StarterHand(), side: 2, round: 6, mainCount: 4),
            YourTurn: true, Selected: null, Array.Empty<Seat>(),
            "Your turn. Defeated wizards stay in their place, clearly down.",
            new[] { LogLine.Plain("Dara Galecrest is defeated."), LogLine.Plain("Fenn Grimmel is defeated.") });
    }

    /// <summary>A run with a full deck that won a pack with all three rows of kinds: Universal, the schools and a surprise kind.</summary>
    internal static (Run Run, RewardOffer Offer) SurprisePack(ContentPack pack)
    {
        var run = Runs.New(7, "ice", 1, pack);
        var deck = run.Deck!;
        foreach (var spell in pack.Spells.Where(s => s is { GoesInDecks: true, ItemOnly: false, SchoolId: "ice" }))
            while (DeckRules.WhyNotAdd(deck, spell, false, RunGear.Limits(run, pack)) is null) deck = DeckRules.Add(deck, spell, false);
        run = run with { Level = 118, Health = 2224, Gold = 2452, Deck = deck };
        for (int node = 1; ; node++)
            if (RunRewards.BoughtPackOffer(run with { Seed = node }, pack) is { } offer && offer.PackChoices!.Any(o => !o.IsUniversal && !o.IsSchool)) return (run, offer);
    }

    /// <summary>A deck of creature cards: each of its lines has the "Spells" button, some with a long name before it.</summary>
    internal static Deck CreatureDeck(ContentPack pack) =>
        pack.Spells.Where(s => s is { GoesInDecks: true, ItemOnly: false } && s.Summons.Any()).Take(12).Aggregate(DeckRules.New("creatures", "Creatures", "myth"), (deck, spell) => DeckRules.Add(deck, spell, false));

    /// <summary>The same for the pack a story gives: five cards of each kind.</summary>
    internal static (Run Run, RewardOffer Offer) StoryPack(ContentPack pack)
    {
        var run = SurprisePack(pack).Run;
        for (int node = 1; ; node++)
            if (RunRewards.StoryPackChoices(run, new MapNode(node, 5, 2, EventKind.Mystery, run.Level, Array.Empty<int>()), pack) is var kinds && kinds.Any(o => !o.IsUniversal && !o.IsSchool))
                return (run, new RewardOffer(true, Array.Empty<Spell>(), null) { PackChoices = kinds });
    }

    /// <summary>Question marks that are a team fight of four against four, each with the wizard who stands before it.</summary>
    internal static IEnumerable<(Run Run, MapNode Node)> FourAgainstFour(ContentPack pack)
    {
        var run = Runs.New(3, "fire", 1, pack) with { Level = 12, Gold = 50 };
        return Enumerable.Range(41, 5000).Select(i => new MapNode(i, 5, 2, EventKind.Mystery, 12, Array.Empty<int>()))
            .Where(n => Mystery.Roll(run, n) is { Kind: MysteryKind.Team, TeamSize: 4 }).Select(n => (run, n));
    }

    /// <summary>The fight a player of a party fled and now watches: two wizards against the creatures of an ambush.</summary>
    internal static Replay FledFight(ContentPack pack)
    {
        var side = new[] { new CoopPlayer(Runs.New(7, "death", 2, pack) with { Level = 50 }, "RoosterCat"), new CoopPlayer(Runs.New(8, "storm", 2, pack) with { Level = 50 }, "Cleopatra") };
        var plan = RunCoop.CoopForMystery(side, new MapNode(40, 5, 2, EventKind.Mystery, 50, Array.Empty<int>()), pack, new MysteryOutcome(MysteryKind.Ambush) { Enemies = 4 }).Plan;
        return new Replay("", "", Replay.TitleOf(plan), default, plan, new Seat(0, 0), Array.Empty<ReplayMove>());
    }
}
