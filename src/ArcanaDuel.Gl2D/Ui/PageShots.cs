using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Png;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// <c>--shot &lt;folder&gt;</c>, the pages around the duel: the Gl2D twin of the WPF <c>Shots.Pages</c> and <c>TournamentPages</c>, so a GL picture and a WPF picture of the same page can be put side by side.
/// Every page is built over a made-up player (seeded, a fixed day), their decks, and REAL lobbies on this computer (a host and two guests on localhost, port 0), and drawn off screen through
/// <see cref="ChromeSheet.Render"/> into <c>&lt;name&gt;_&lt;w&gt;x&lt;h&gt;.png</c>, with the same names as the WPF ones (plus the badges and the replays, which the WPF set does not have).
/// The lobby pages are given a fixed list of addresses instead of the ones of this computer, so the pictures do not depend on where they were taken.
/// Silent, and nothing outside a temporary folder is written. Own hidden GL context (<see cref="ArcanaDuel.Render.Draw2D.Draw2DSurface"/>): do not call while a window's context is current.
/// </summary>
public static class PageShots
{
    /// <summary>The sizes of the WPF <c>--shot</c>.</summary>
    public static readonly (int W, int H)[] Sizes = DuelShots.Sizes;

    /// <summary>The names of the pictures (without size and extension), in the order they are made.</summary>
    public static readonly IReadOnlyList<string> Names = new[]
    {
        "career-slots", "career-new", "career-square", "career-square-trainers", "career-join", "career-island", "career-friends", "career-island-end", "career-arc-1", "career-arc-2", "career-arc-3", "career-arc-4", "career-arc-5", "career-hidden-far", "career-map", "career-map-late", "career-trainer", "career-trainer-other", "career-market", "career-market-sell", "career-library", "career-bet", "career-hidden", "career-warning", "career-world-host", "career-world-guest", "career-won", "career-pick", "career-lost",
        "title", "schools", "settings", "settings-sandbox", "rules", "rules-read-only", "rules-stats-read-only", "boss-page", "boss-list-modes", "modes-solo", "modes-lobby16", "modes-roguelike-solo", "modes-roguelike-saved", "computers", "start-screen", "sign-in", "stats", "stats-empty", "badges", "badges-tournaments", "badges-bosses", "badges-roguelike", "badges-career", "badges-edges", "decks", "decks-ready-made",
        "deck-editor", "deck-editor-versions", "deck-editor-minion-spells", "draft-create-deck", "draft-done-are-you-sure", "draft-deck-locked", "fusing-versions", "cards", "cards-signs", "replays", "others", "others-career", "others-problem",
        "lobby-host", "lobby-host-no-hamachi", "lobby-guest", "lobby-boss-list", "lobby-boss", "lobby-boss-computer-editor", "lobby-computers", "lobby-computer-editor", "lobby-all-cards",
        "tournament-one-life", "tournament-three-lives", "tournament-random", "tournament-draft-ready", "tournament-draft-opened", "tournament-host", "tournament-guest",
        "tournament-drawn", "tournament-round", "tournament-finished-duel", "tournament-over",
        "tournament-team-lobby", "tournament-team-standings", "tournament-team-over", "modes-lobby32", "lobby-sitout32", "tournament-lobby32", "tournament-team-lobby32",
        "gearsets", "gearsets-high", "gearsets-lower", "gearsets-no-set", "gearsets-nothing-found", "gearsets-every", "gearsets-every-filled",
        "run-start", "run-start-new-player", "run-start-upgrades", "run-start-gear", "run-map-start", "run-map", "run-map-mid", "run-map-boss",
        "run-map-backpack-gear-empty", "run-map-backpack-gear", "run-map-backpack-gear-hat", "run-gear-figures", "run-gear-kinds", "run-gear-compare", "run-deck-editor-gear", "run-map-backpack-stats", "run-map-backpack-deck", "run-map-backpack-deck-empty", "run-map-backpack-settings", "run-map-backpack-save",
        "run-event-bazaar", "run-event-campfire", "run-event-chest", "run-event-bazaar-gear", "run-event-bazaar-cards", "run-event-bazaar-potions", "run-event-bazaar-stash", "run-event-bazaar-sell-gear", "run-event-bazaar-sell-collection", "run-event-bazaar-sell-treasure", "run-event-bazaar-sell-maindeck", "run-event-bazaar-sell-empty", "run-event-chest-open", "run-event-dungeon-prize", "run-event-dungeon-prize-picked", "run-event-mystery", "run-event-story", "run-event-story-told", "run-event-dungeon", "run-event-mystery-ambush", "run-event-mystery-team", "run-event-mystery-team4", "run-event-mystery-pvp", "run-event-mystery-miniboss", "run-event-dungeon-elite",
        "run-reward-pick", "run-reward-level", "run-reward-pack", "run-reward-pack-kind", "run-reward-pack-story", "run-deck-editor-new", "run-reward-none", "run-over", "run-over-paid", "run-floor-cleared",
        "rogue-lobby-alone-competitive", "rogue-lobby-alone-coop", "rogue-lobby-host-competitive", "rogue-lobby-guest-competitive", "rogue-lobby-host-coop", "rogue-lobby-floor-coop-host-all-bought", "rogue-lobby-floor-coop-guest", "rogue-lobby-floor-no-points", "rogue-lobby-floor-sits-out", "rogue-lobby-floor-competitive-host-all-bought", "rogue-lobby-floor-competitive-guest",
        "rogue-comp-map", "rogue-comp-wait-gate", "rogue-comp-wait-gate-late", "rogue-comp-boons", "rogue-comp-boons-nothing", "rogue-comp-standings", "rogue-comp-spectator-none", "rogue-comp-spectator-two", "rogue-comp-spectator-eight",
        "rogue-coop-map", "rogue-coop-wait-vote", "rogue-coop-back-in-fight", "rogue-line-lost", "rogue-line-lost-again", "rogue-line-lost-over", "rogue-others-place", "rogue-coop-map-votes", "rogue-coop-map-votes-stacked", "rogue-coop-wait-vote-votes", "rogue-coop-reward", "rogue-coop-node-bazaar", "rogue-coop-node-bazaar-cards", "rogue-coop-node-bazaar-potions", "rogue-coop-node-bazaar-stash", "rogue-coop-node-bazaar-sell-gear", "rogue-coop-node-bazaar-sell-collection", "rogue-coop-node-bazaar-sell-treasure", "rogue-coop-node-bazaar-sell-maindeck", "rogue-coop-node-bazaar-gear", "rogue-coop-node-dungeon-prize", "rogue-coop-node-dungeon-prize-taken", "rogue-coop-node-dungeon-fled", "rogue-coop-node-chest", "rogue-coop-node-story", "rogue-coop-node-story-chosen", "rogue-coop-node-campfire", "rogue-coop-before-ambush", "rogue-coop-before-team", "rogue-coop-before-miniboss", "rogue-coop-before-dungeon-1", "rogue-coop-before-dungeon-3", "rogue-coop-map-pictures", "rogue-coop-backpack-gear", "rogue-coop-backpack-settings", "rogue-coop-backpack-save", "rogue-comp-map-pictures", "rogue-comp-backpack-gear", "rogue-comp-backpack-settings", "rogue-comp-backpack-save", "rogue-coop-fled", "rogue-coop-watching", "rogue-coop-floor-cleared", "rogue-coop-floor-wait", "rogue-comp-floor-cleared", "rogue-coop-over-fell", "rogue-coop-over-cleared",
        "end-lobby",
    };

    /// <summary>The addresses of the lobby pages: a Hamachi one and an Ethernet one, the same everywhere.</summary>
    public static readonly IReadOnlyList<LocalAddress> Addresses = new[]
    {
        new LocalAddress("25.12.34.56", true, "Hamachi"), new LocalAddress("192.168.1.20", false, "Ethernet"),
    };

    /// <summary>Draws every page at every size into <paramref name="folder"/> (made if it is missing); returns the files written. A test may pass fewer sizes.</summary>
    public static IReadOnlyList<string> Write(string folder, IReadOnlyList<(int W, int H)>? sizes = null)
    {
        Directory.CreateDirectory(folder);
        var files = new List<string>();
        foreach (var (w, h) in sizes ?? Sizes)
        {
            foreach (var (name, rgba) in Render(w, h))
            {
                string path = Path.Combine(folder, $"{name}_{w}x{h}.png");
                PngWriter.WriteFile(path, rgba, w, h);
                files.Add(path);
            }
        }
        return files;
    }

    /// <summary>Every page drawn at one size, one after the other (a lobby changes between two of them, so each is drawn the moment it is built): top-down straight-alpha RGBA.</summary>
    public static IEnumerable<(string Name, byte[] Rgba)> Render(int width, int height)
    {
        string temp = Path.Combine(Path.GetTempPath(), $"wizardsduel-glshot-{Environment.ProcessId}");
        bool waited = Art.NewLook.Wait;
        if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        try
        {
            Art.NewLook.Wait = true;            // the pages of career mode are always painted: no picture may be missing
            foreach (var (name, page) in Pages(temp, width, height).Where(p => ShotStates.Wanted($"{p.Name}_{width}x{height}")))
                yield return (name, ChromeSheet.Render(page, width, height));
        }
        finally
        {
            Art.NewLook.Wait = waited;
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>The pages, built lazily: each is drawn by the caller before the next is built.</summary>
    private static IEnumerable<(string Name, Element Page)> Pages(string temp, int width, int height)
    {
        var pack = SampleContent.StarterPack;
        var store = new PlayerStore(temp);
        var player = store.SignIn("RoosterCat", out _)!;
        foreach (var duel in SamplePlayer().Duels) player = store.Add(player, duel, out _);
        foreach (var (name, page) in ArcanaDuel.App.Logic.Career.CareerShots.Pages(System.IO.Path.Combine(temp, "career"))) yield return (name, new CareerView(page));
        if (ShotStates.OnlyCareer) yield break;
        store.SignIn("Ben", out _);

        var decks = new DeckBook(pack, temp, player.Name);
        SampleDeck(decks);

        var view = ShotStates.Fresh1v1().View;
        var broken = new DuelStep.DuelOver(null, 4, false) { Ending = DuelEnding.ConnectionLost, Before = view, After = view };
        var fire = decks.Own("fire")[0];

        yield return ("title", new TitleScreen("0.8.2"));
        yield return ("schools", new SchoolsPage(WizardLevels.Default));
        yield return ("settings", new RulesPage(new GameRules(), all: new Settings(), tab: ArcanaDuel.App.Logic.Pages.OptionPages.GameTab, allOpen: false));
        yield return ("settings-sandbox", new RulesPage(new GameRules(), all: new Settings()));
        yield return ("rules", new RulesPage(new GameRules()));
        // 0.8.4.1: the host's rules as a guest sees them in the lobby (read only), the boss page with a helper set, and the list of boss fights over the duel screen.
        var sandbox = new GameRules { PvPSeconds = 45, PvESeconds = 0, FastPvP = true, Stats = new WizardStats { Health = 120, PowerPips = 5 }, BossCheats = false };     // task 5.5: the switch shown off
        yield return ("rules-read-only", new RulesPage(sandbox, readOnly: true));
        var statsReadOnly = new RulesPage(sandbox, readOnly: true);
        statsReadOnly.ShowTab(stats: true);
        yield return ("rules-stats-read-only", statsReadOnly);
        var bossPage = new BossPage(pack, new BossChoices { School = "fire", Helpers = new[] { new ComputerPick(new Seat(0, 2), "storm") } }, decks);
        bossPage.Choose(new Seat(0, 2));
        yield return ("boss-page", bossPage);
        // 0.8.4.2: the modes page alone (the list of boss fights opens over it), alone with the greyed Roguelike, and in a full lobby of 16.
        var soloPerson = new ModesPerson(player.Name, "fire", Badges.Worn(player)?.Name ?? "Bruised Battler", IsHost: false, IsMe: true);
        var bossList = new ModesPage(null, soloPerson, pack);
        bossList.Select(GameModes.Bosses);
        bossList.ShowBossList();
        yield return ("boss-list-modes", bossList);
        yield return ("modes-solo", new ModesPage(null, soloPerson, pack));
        foreach (var page in CrowdPages(pack)) yield return page;
        yield return ("modes-roguelike-solo", new ModesPage(null, soloPerson, pack, GameModes.Roguelike));
        yield return ("modes-roguelike-saved", new ModesPage(null, soloPerson, pack, GameModes.Roguelike, runSaved: true));
        var computers = new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 4, Computers = new[] { new ComputerPick(new Seat(1, 1), "storm", Difficulty: Difficulty.Easy) } }, player, decks, pack);
        computers.Choose(new Seat(1, 1));
        yield return ("computers", computers);
        yield return ("start-screen", new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 2 }, player, decks));
        yield return ("sign-in", new SignInPage(store, player));
        yield return ("stats", new StatsPage(player, pack.Spells));
        yield return ("stats-empty", new StatsPage(store.Find("ben")!, pack.Spells));
        // 0.8.4.2: two arcs of the Roguelike and the fire set at level 50 earned, the rest locked. A tab for each game mode (user, 2026-12-29).
        for (int tab = 0; tab < App.Logic.Pages.BookPages.BadgeTabs.Count; tab++)
        {
            var badges = new BadgesPage(player with { RogueFloorsCleared = 2, GearSetsWorn = new[] { "fire.50" }, CareerDeeds = new[] { "cleared.arc-1", "cleared.toaster-peak", "late" },
                Duels = player.Duels.Append(new DuelRecord { School = "fire", Result = DuelResult.Won, SideSize = 4, Level = 150, Opponent = OpponentKind.Hard, BadgeRules = 1, Against = BossFights.Schools, BossChallenge = true, TimesDown = 1, DamageTaken = 900 }).ToArray() }, (who, badge, looks) => who);
            if (Art.NewLook.On) badges.Open(tab);
            yield return (new[] { "badges", "badges-tournaments", "badges-bosses", "badges-roguelike", "badges-career", "badges-edges" }[tab], badges);
        }
        yield return ("decks", new DeckPage(decks, pack, "fire", WizardLevels.Default));
        yield return ("decks-ready-made", new DeckPage(decks, pack, "storm", 20));
        yield return ("deck-editor", new DeckEditor(decks, pack, fire, WizardLevels.Default));
        var choosing = new DeckEditor(decks, pack, fire, WizardLevels.Default);
        choosing.Click(pack.Spell("fire.ember-plume"));
        yield return ("deck-editor-versions", choosing);
        yield return ("deck-editor-minion-spells", MinionSpellsEditor(decks, pack, fire, width, height));
        yield return ("draft-create-deck", FreshDraft(pack));
        yield return ("draft-done-are-you-sure", DraftDonePopup(pack));
        yield return ("draft-deck-locked", DraftLocked(pack));
        var fusing = new DuelScreen();
        var shot = ShotStates.Fusing();
        fusing.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log, shot.Picked);
        fusing.ShowVersions(pack.Spells.Where(s => s.Family == "fire.meteor-at-midnight").ToArray(), WizardLevels.Default);
        yield return ("fusing-versions", fusing);
        yield return ("cards", new CardPage(pack.Spells, WizardLevels.Default, pack));
        var signs = new CardPage(pack.Spells, WizardLevels.Default);
        signs.ShowSigns();
        yield return ("cards-signs", signs);
        yield return ("replays", new ReplaysPage(pack, SampleReplays(Path.Combine(temp, "replays"))));
        yield return ("others", new OthersPage("RoosterCat", "25.12.34.56"));
        yield return ("others-career", new OthersPage("RoosterCat", "25.12.34.56", career: "Your level 34 fire wizard goes to a friend's world."));
        yield return ("others-problem", new OthersPage("RoosterCat", null,
            "Nobody answers at 25.12.34.56. Is the host's lobby open, are you both in the same Hamachi network, and did the host let WizardsDuel through the Windows firewall?"));
        foreach (var page in LobbyPages(pack, decks)) yield return page;
        foreach (var page in TournamentPages(pack, decks)) yield return page;
        foreach (var page in TeamPages(pack, decks)) yield return page;
        foreach (var page in RunShots.GearSetPages(temp)) yield return page;
        foreach (var page in RunShots.Pages()) yield return page;
        foreach (var page in RogueShots.Pages(Addresses, OpenHost)) yield return page;      // 0.8.4.3 E9 (P5c): the roguelike run with others
        yield return ("end-lobby", EndScene.WithCircle(new EndScreen(broken, fromLobby: true)));
    }

    /// <summary>The deck editor with the "Spells" cover up over a card that brings minions (what they cast, as cards). The page is drawn once first: the cover is sized from the room the page has.</summary>
    private static DeckEditor MinionSpellsEditor(DeckBook decks, ContentPack pack, Deck deck, int width, int height)
    {
        var editor = new DeckEditor(decks, pack, deck, WizardLevels.Default);
        ChromeSheet.Render(editor, width, height);
        editor.ShowMinions(pack.Spell("fire.sir-toasts-a-lot"));
        return editor;
    }

    /// <summary>The draft page of a player who built a deck, with the "Are you sure?" popup of Done up over it (item 7a), its "Do not show this again" box in the same popup.</summary>
    private static DraftPage DraftDonePopup(ContentPack pack)
    {
        var start = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var rules = new DraftRules(3, 10, new[] { new PackKind(PackTheme.School, "fire", 50), new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Basic) }, 4242);
        var work = new DraftWork(pack, rules, "RoosterCat", 50, start) { Ripped = true };
        work.Deck = Draft.Build(pack, work.Pool, Draft.BestSchool(pack, work.Pool), DuelFormat.PvPAlternating, 50, "My draft");
        var page = new DraftPage(pack, work, 50, DuelFormat.PvPAlternating, warnOnDone: true) { Now = () => start.AddMinutes(1) };
        page.AskDone();
        return page;
    }

    /// <summary>The packs page of a draft after Done: the deck is locked, no Done and no Change boards (item 7a).</summary>
    private static DraftPage DraftLocked(ContentPack pack)
    {
        var start = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var rules = new DraftRules(3, 10, new[] { new PackKind(PackTheme.School, "fire", 50), new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Basic) }, 4242);
        var work = new DraftWork(pack, rules, "RoosterCat", 50, start) { Ripped = true, Done = true };
        work.Deck = Draft.Build(pack, work.Pool, Draft.BestSchool(pack, work.Pool), DuelFormat.PvPAlternating, 50, "My draft");
        return new DraftPage(pack, work, 50, DuelFormat.PvPAlternating, warnOnDone: true) { Now = () => start.AddMinutes(1) };
    }

    /// <summary>The page of a draft that has just begun: packs on the page (not being torn open), no deck yet, so the main board says "Create deck". A fixed start and a fixed "now", so the clock reads the same everywhere.</summary>
    private static DraftPage FreshDraft(ContentPack pack)
    {
        var start = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var rules = new DraftRules(3, 10, new[] { new PackKind(PackTheme.School, "fire", 50), new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Basic) }, 4242);
        var work = new DraftWork(pack, rules, "RoosterCat", 50, start) { Ripped = true };
        return new DraftPage(pack, work, 50, DuelFormat.PvPAlternating) { Now = () => start.AddMinutes(1) };
    }

    /// <summary>Opens a lobby on the port of the game (<see cref="Lobby.DefaultPort"/>, which its pages do not show), so the pictures say the same everywhere. Another program that takes these pictures at the same time holds it for a
    /// moment: wait for it, and take another port only when it stays taken (the game itself is hosting). Only for this computer, or Windows asks about the firewall.</summary>
    internal static HostLobby OpenHost(ContentPack pack, DuelChoices choices)
    {
        for (int wait = 0; wait < 100; wait++)
        {
            if (HostLobby.Open(pack, "RoosterCat", choices, out _, Lobby.DefaultPort, onlyHere: true) is { } host) return host;
            Thread.Sleep(200);
        }
        return HostLobby.Open(pack, "RoosterCat", choices, out string? why, port: 0) ?? throw new InvalidOperationException(why);
    }

    /// <summary>The pages of the lobby of one duel: as the host (with Hamachi and without), and as a guest. A host and two guests on this computer.</summary>
    private static IEnumerable<(string Name, Element Page)> LobbyPages(ContentPack pack, DeckBook decks)
    {
        using var host = OpenHost(pack, new DuelChoices { PlayerSchool = "fire", Format = DuelFormat.PvPAlternating, SideSize = 3 });
        GuestLobby Guest(string name, string? school) =>
            Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", name, school)).Result.Lobby!;
        using var ben = Guest("Ben", "storm");
        using var cleo = Guest("Cleopatra_the_1st"[..16], "life");
        ben.SetReady(true);
        for (int i = 0; i < 200 && !cleo.State.People.Any(p => p is { Name: "Ben", Ready: true }); i++) Thread.Sleep(10);

        LobbyScreen Shot(Lobby lobby, params LocalAddress[] found)
        {
            var screen = new LobbyScreen(lobby, () => found, decks);
            if (lobby == host) screen.PickSchool("fire");
            screen.Refresh();
            screen.AddNews("Ben joined.");
            screen.AddNews($"{cleo.Me.Name} joined.");
            return screen;
        }

        yield return ("lobby-host", Shot(host, Addresses[0], Addresses[1]));
        yield return ("lobby-host-no-hamachi", Shot(host, Addresses[1]));
        yield return ("lobby-guest", Shot(ben));

        // 0.8.4.2: the Bosses page of a lobby before a fight is chosen: the list of boss fights opens over it by itself (Standard or Challenge inside).
        using var bossStep = HostLobby.Alone(pack, "RoosterCat", new DuelChoices { PlayerSchool = "fire", Format = DuelFormat.PvPAlternating, SideSize = 3 }, out _)!;
        bossStep.GoTo(LobbyStep.Bosses);
        yield return ("lobby-boss-list", AloneScreen(bossStep, decks));

        // The host chooses a boss fight: the people side becomes the "Boss fight" group and the other side the eight bosses. Everybody is seated on team 0 and has to say ready again.
        host.SetBoss(BossMode.Challenge);
        yield return ("lobby-boss", Shot(host, Addresses[0], Addresses[1]));

        // 0.8.4.1, item 11: a boss lobby of one with the editor of a helper open (school and deck only: the helpers of a boss fight always play well),
        // then a duel lobby with computer wizards the host set, and the one the host edits one of (Gentle and Hard are there).
        var lobbyRules = new DuelChoices { PlayerSchool = "fire", Format = DuelFormat.PvPAlternating, SideSize = 3 };
        using var bossAlone = HostLobby.Alone(pack, "RoosterCat", lobbyRules, out _)!;
        bossAlone.SetBoss(BossMode.Challenge);
        yield return ("lobby-boss-computer-editor", AloneScreen(bossAlone, decks, new Seat(0, 1)));
        using var computersHost = HostLobby.Alone(pack, "RoosterCat", lobbyRules, out _)!;
        computersHost.SetComputer(new Seat(0, 1), new ComputerPick(new Seat(0, 1), "storm"));
        computersHost.SetComputer(new Seat(1, 0), new ComputerPick(new Seat(1, 0), "ice", Difficulty: Difficulty.Easy));
        yield return ("lobby-computers", AloneScreen(computersHost, decks));
        yield return ("lobby-computer-editor", AloneScreen(computersHost, decks, new Seat(0, 1)));

        // The duel lobby head with the "All cards" board, on a lobby of one (no addresses, no chat: the board is the only thing in the corner).
        using var alone = HostLobby.Alone(pack, "RoosterCat", new DuelChoices { PlayerSchool = "fire", Format = DuelFormat.PvPAlternating, SideSize = 3 }, out _)!;
        var all = new LobbyScreen(alone, () => Addresses, decks);
        all.PickSchool("fire");
        all.Refresh();
        yield return ("lobby-all-cards", all);
    }

    /// <summary>The modes page of a lobby of 16 on this computer (the host and 15 guests who joined one after the other, so the order is fixed), with badges and some chat (0.8.4.2): what the
    /// page shows in the corner of a full room. Everything waits for the host to have heard it, so the picture is the same every run. The guests close with the host when the picture is drawn.</summary>
    private static IEnumerable<(string Name, Element Page)> CrowdPages(ContentPack pack)
    {
        using var host = OpenHost(pack, new DuelChoices { PlayerSchool = "fire", PlayerBadge = "Notorious Noisemaker" });
        string[] names = { "Ben", "Mira_Stormscale", "Cleopatra", "Odo", "Pip", "Zanzibar", "Wren", "Tobias", "Ludo", "Ingrid", "Hex", "Marguerite", "Finn", "Sol", "Bramble" };
        string?[] badges = { "Bruised Battler", null, "Notorious Noisemaker", null, null, "Bruised Battler", null, null, "Notorious Noisemaker", null, null, "Bruised Battler", null, null, null };
        string?[] schools = { "storm", "life", "ice", "death", "balance", "myth", "fire", "ice", "storm", "life", "death", "myth", "balance", "fire", "ice" };
        var guests = new List<GuestLobby>();
        try
        {
            for (int i = 0; i < names.Length; i++)
            {
                int at = i;
                guests.Add(Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", names[at], schools[at], badge: badges[at])).Result.Lobby!);
                for (int wait = 0; wait < 500 && host.State.People.Count < i + 2; wait++) Thread.Sleep(10);
            }
            void Say(Lobby who, string text)
            {
                int before = host.ChatHeard;
                who.Say(ChatChannel.Lobby, text);
                for (int wait = 0; wait < 500 && host.ChatHeard == before; wait++) Thread.Sleep(10);
            }
            Say(guests[0], "Hello, everybody!");
            Say(guests[1], "Is the whole room here?");
            Say(host, "Sixteen of us. Pick a mode and I will press Go.");
            Say(guests[2], "Tournament, please.");
            var page = new ModesPage(host, null, pack, findAddresses: () => Addresses);
            page.SyncChat();
            yield return ("modes-lobby16", page);
        }
        finally
        {
            foreach (var guest in guests) guest.Dispose();
        }
    }

    /// <summary>The lobby page of a host alone on this computer, school picked; with the editor of this computer wizard open when a place is given.</summary>
    private static LobbyScreen AloneScreen(HostLobby lobby, DeckBook decks, Seat? editing = null)
    {
        var screen = new LobbyScreen(lobby, null, decks);
        screen.PickSchool("fire");
        screen.Refresh();
        if (editing is { } place) screen.EditComputer(place);
        return screen;
    }

    /// <summary>The tournament page before, during and after one, alone and as a guest.</summary>
    private static IEnumerable<(string Name, Element Page)> TournamentPages(ContentPack pack, DeckBook decks)
    {
        var choices = new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 };
        string?[] mine = { "fire", "storm", null };
        using var alone = HostLobby.Alone(pack, "RoosterCat", choices, out _)!;
        TournamentScreen Screen(Lobby lobby) => new(lobby, mine, () => Addresses, decks);
        alone.SetTournament(new TournamentRules(1));
        yield return ("tournament-one-life", Screen(alone));
        alone.SetTournament(new TournamentRules(3));
        yield return ("tournament-three-lives", Screen(alone));
        alone.SetTournament(new TournamentRules(3, true));
        yield return ("tournament-random", Screen(alone));
        // The draft "ready" step (item 7): packs given, waiting to ready up; the packs are not open yet (no DraftStartUtc).
        alone.SetTournament(new TournamentRules(3) { Draft = new DraftRules(6, 20, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion), new PackKind(PackTheme.School, "ice", 50) }, 7) });
        yield return ("tournament-draft-ready", Screen(alone));
        // Everybody ready, the packs open: the rules are the read-only list (item 14) and the board to open the packs shows.
        alone.SetDraftReady(true);
        yield return ("tournament-draft-opened", Screen(alone));

        using var host = OpenHost(pack, choices with { SideSize = 4 });
        host.SetTournament(new TournamentRules(3));
        using var ben = Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", "Ben", "storm")).Result.Lobby!;
        yield return ("tournament-host", Screen(host));
        yield return ("tournament-guest", Screen(ben));

        // Made-up results, so that nobody has to fight for the picture.
        var t = new Tournament(pack, new TournamentRules(3), DuelFormat.PvPAlternating, 60, Difficulty.Medium,
            new[] { (0, "RoosterCat", (IReadOnlyList<WizardChoice>)mine.Select(s => new WizardChoice(s)).ToArray()), (ben.MyId, "Ben", Array.Empty<WizardChoice>()) }, 8, 12);
        TournamentScreen Show()
        {
            var screen = Screen(host);
            screen.ShowForPicture(t.State);
            return screen;
        }
        yield return ("tournament-drawn", Show());
        var dice = new Random(3);
        while (!t.State.IsOver)
        {
            var duels = t.NextRound();
            foreach (var d in duels.Skip(t.State.Round == 4 ? 2 : 0)) t.Report(d.Match, t.State.Matches.First(m => m.Id == d.Match) is var m && m.A == 0 ? 0 : m.B == 0 ? 1 : dice.Next(2));
            if (t.State.Round != 4) continue;
            yield return ("tournament-round", Show());
            // Item 10: the duels to watch, one still running (a Watch board) and one finished (the word "finished", no board).
            var screenLive = Screen(host);
            screenLive.ShowForPicture(t.State, new[] { new LiveDuel(1, "RoosterCat and Aric against Ben and Mira"), new LiveDuel(2, "Dara and Ezren against Bryn and Tobias", Over: true) });
            yield return ("tournament-finished-duel", screenLive);
            foreach (var d in duels.Take(2)) t.Report(d.Match, dice.Next(2));
        }
        yield return ("tournament-over", Show());
    }

    /// <summary>The 31 guests of a room of 32 (and the host RoosterCat), in the order they join: schools go round the seven, so the medals differ.</summary>
    private static readonly string[] RoomNames =
    {
        "Ben", "Mira_Stormscale", "Cleopatra", "Odo", "Pip", "Zanzibar", "Wren", "Tobias", "Ludo", "Ingrid", "Hex", "Marguerite", "Finn", "Sol", "Bramble", "Aric",
        "Juniper", "Corvin", "Dahlia", "Emeric", "Fenwick", "Gwendolyn", "Hollis", "Isolde", "Jasper", "Kestrel", "Lorcan", "Maelis", "Nimue", "Orrin", "Perrin",
    };

    /// <summary>A room on this computer: the host RoosterCat and <paramref name="guests"/> more, who join one after the other, so the order is fixed. The caller closes the guests.</summary>
    internal static HostLobby Room(ContentPack pack, int guests, int sideSize, out List<GuestLobby> joined)
    {
        var host = OpenHost(pack, new DuelChoices { PlayerSchool = "fire", SideSize = sideSize, Format = DuelFormat.PvPAlternating });
        string[] schools = { "storm", "life", "ice", "death", "balance", "myth", "fire" };
        joined = new List<GuestLobby>();
        for (int i = 0; i < guests; i++)
        {
            int at = i;
            joined.Add(Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", RoomNames[at], schools[at % 7])).Result.Lobby!);
            for (int wait = 0; wait < 500 && host.State.People.Count < i + 2; wait++) Thread.Sleep(10);
        }
        return host;
    }

    /// <summary>Waits until the host's lobby shows <paramref name="done"/> (a pick of a guest has to travel there first).</summary>
    internal static void Heard(HostLobby host, Func<LobbyState, bool> done)
    {
        for (int wait = 0; wait < 500 && !done(host.State); wait++) Thread.Sleep(10);
    }

    /// <summary>Waits until every guest has been told what the host set (a guest checks its own pick against its own copy of the lobby, so it must have the rules first).</summary>
    internal static void Told(IEnumerable<GuestLobby> guests, Func<LobbyState, bool> done)
    {
        foreach (var guest in guests)
            for (int wait = 0; wait < 500 && !done(guest.State); wait++) Thread.Sleep(10);
    }

    /// <summary>Team tournaments and the room of 32 (0.8.4.3, U14, GI-GL): the teams before it starts, how the teams stand, and 32 names on the pages of a room. The Gl2D twin of the WPF <c>Shots.TeamPages</c>.</summary>
    internal static IEnumerable<(string Name, Element Page)> TeamPages(ContentPack pack, DeckBook decks)
    {
        string?[] mine = { "fire", "storm", null };
        TournamentScreen Screen(Lobby lobby) => new(lobby, mine, () => Addresses, decks);

        // Teams of two before it starts: who joined which team, a computer for each empty place, the host's Shuffle board.
        using (var host = Room(pack, 5, 4, out var guests))
        {
            try
            {
                host.SetTournament(new TournamentRules(3) { TeamSize = 2 });
                host.SetTournamentSize(4);
                Told(guests, st => st.Tournament is { TeamSize: 2 } && st.TournamentSize == 4);
                host.PickTeam(0);
                guests[0].PickTeam(0);
                guests[1].PickTeam(1);
                guests[2].PickTeam(1);
                guests[3].PickTeam(2);
                Heard(host, st => st.People.Count(p => p.Team is not null) == 5);
                yield return ("tournament-team-lobby", Screen(host));
            }
            finally { foreach (var g in guests) g.Dispose(); }
        }

        // Teams of two while it goes on, and when it is over: a made-up tournament, so nobody has to fight for the picture.
        using (var alone = HostLobby.Alone(pack, "RoosterCat", new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 }, out _)!)
        {
            var rules = new TournamentRules(3) { TeamSize = 2 };
            alone.SetTournament(rules);
            IReadOnlyList<WizardChoice> Wizards() => new[] { new WizardChoice(null), new WizardChoice(null), new WizardChoice(null) };
            var t = new Tournament(pack, rules, DuelFormat.PvPAlternating, 60, Difficulty.Medium, new[]
                {
                    new Tournament.Team(null, new[] { (0, "RoosterCat", Wizards()), (1, "Ben", Wizards()) }),
                    new Tournament.Team(null, new[] { (2, "Cleopatra", Wizards()), (3, "Odo", Wizards()) }),
                    new Tournament.Team(null, new[] { (4, "Pip", Wizards()), (5, "Wren", Wizards()) }),
                }, 4, 12);
            TournamentScreen Show()
            {
                var screen = Screen(alone);
                screen.ShowForPicture(t.State);
                return screen;
            }
            var dice = new Random(5);
            bool shown = false;
            while (!t.State.IsOver)
            {
                foreach (var d in t.NextRound()) t.Report(d.Match, dice.Next(2));
                if (!shown && t.State.Round == 2) { shown = true; yield return ("tournament-team-standings", Show()); }
            }
            yield return ("tournament-team-over", Show());
        }

        // A room of 32 on four pages: the modes page, the duel lobby (16 in the circle, 16 sitting out), a solo tournament and a team tournament.
        using (var room = Room(pack, 31, 8, out var guests))
        {
            try
            {
                Heard(room, st => st.People.Count == 32);
                var modes = new ModesPage(room, null, pack, findAddresses: () => Addresses);
                modes.SyncChat();
                yield return ("modes-lobby32", modes);
                var seats = new LobbyScreen(room, () => Addresses, decks);
                seats.PickSchool("fire");
                seats.Refresh();
                yield return ("lobby-sitout32", seats);
                room.SetTournament(new TournamentRules(1));
                room.SetTournamentSize(32);
                yield return ("tournament-lobby32", Screen(room));
                room.SetTournament(new TournamentRules(1) { TeamSize = 4 });
                room.SetTournamentSize(8);
                Told(guests, st => st.Tournament is { TeamSize: 4 } && st.TournamentSize == 8);
                room.PickTeam(0);
                for (int i = 0; i < guests.Count; i++) if (i % 4 != 3 && i != 24) guests[i].PickTeam(i % 8);        // 24 on a team (team 1 is the host and three guests: a fifth would be turned away in an order nobody can pin), the rest have none yet
                Heard(room, st => st.People.Count(p => p.Team is not null) == 24);
                yield return ("tournament-team-lobby32", Screen(room));
            }
            finally { foreach (var g in guests) g.Dispose(); }
        }
    }

    /// <summary>Two saved duels and one that can not be read, at fixed times (the order of the page is the time of the file, the words are the day saved).</summary>
    private static ReplayBook SampleReplays(string folder)
    {
        var book = new ReplayBook(folder);
        var day = new DateTime(2026, 12, 3, 18, 30, 0, DateTimeKind.Utc);
        for (int i = 0; i < 2; i++)
        {
            using var one = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 3 + i, SideSize = 2, PlayerSchool = "fire" });
            var replay = one.Record(i == 0 ? "RoosterCat and a computer wizard against two computer wizards" : "Ben against Aric", "0.8.3") with { Saved = day.AddHours(-i) };
            if (i == 1) replay = replay with { Stamp = "old" };
            File.SetLastWriteTimeUtc(book.Save(replay), day.AddHours(-i));
        }
        string broken = Path.Combine(folder, "broken" + Replay.Extension);
        File.WriteAllText(broken, "{");
        File.SetLastWriteTimeUtc(broken, day.AddHours(-10));
        return book;
    }

    private static void SampleDeck(DeckBook book)
    {
        var deck = book.Create("fire", "Rooster's Roast");
        foreach (var (spell, i) in SampleContent.StarterPack.Spells.Where(s => s.SchoolId is "fire" or "balance").Where((_, i) => i % 5 == 0).Select((s, i) => (s, i)))
            for (int n = 0; n <= i % 4; n++) deck = DeckRules.Add(deck, spell, treasure: i % 7 == 3);
        book.Update(deck);
        book.Choose(deck);
        book.Create("fire", "Not finished yet");
    }

    private static Player SamplePlayer()
    {
        var rng = new Random(5);
        string[] schools = { "fire", "ice", "storm", "myth", "life", "death", "balance" };
        var spells = SampleContent.StarterPack.Spells;
        var duels = Enumerable.Range(0, 34).Select(i =>
        {
            int size = rng.Next(1, 5);
            bool people = i % 5 == 4;
            string school = schools[rng.Next(3)];
            var own = spells.Where(s => s.SchoolId == school).ToArray();
            return new DuelRecord
            {
                WhenUtc = new DateTime(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc).AddHours(i - 34),
                Result = (DuelResult)new[] { 0, 0, 0, 1, 1, 2, 3 }[rng.Next(7)], Format = (DuelFormat)rng.Next(2), SideSize = size,
                Opponent = people ? OpponentKind.People : (OpponentKind)rng.Next(2), School = school,
                Against = Enumerable.Range(0, size).Select(_ => schools[rng.Next(7)]).ToArray(),
                PeopleAgainst = people ? new[] { "Ben" } : Array.Empty<string>(), Rounds = rng.Next(3, 20),
                DamageDealt = rng.Next(900, 6000), DamageTaken = rng.Next(900, 5000), Healing = rng.Next(900), BiggestHit = rng.Next(300, 2100),
                BiggestHitSpell = own[rng.Next(own.Length)].Id, Knockouts = rng.Next(size + 1), Casts = rng.Next(3, 14), Fizzles = rng.Next(4),
                Spells = own.OrderBy(_ => rng.Next()).Take(4).ToDictionary(s => s.Id, _ => rng.Next(1, 5)),
            };
        }).ToArray();
        return new Player("RoosterCat", duels[0].WhenUtc, duels);
    }
}
