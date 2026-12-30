using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>Renders the fixed <c>--shot</c> set to PNG off-screen (no visible window) at 1280x720 and 1920x1080, from the
/// same controls the player sees (app2d-spec §6).</summary>
internal static class Shots
{
    private static readonly (int W, int H)[] Sizes = { (1280, 720), (1920, 1080), (2560, 1040) };

    public static int Run(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            _ = Application.Current ?? new Application();
            CardBrowser.BarsForAll();
            if (ShotStates.OnlyCareer) { Career(folder); return 0; }

            foreach (var shot in ShotStates.All())
            {
                foreach (var (w, h) in Sizes)
                {
                    var screen = new DuelScreen();
                    screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected,
                        shot.Targetable, shot.Info, shot.Log, shot.Picked);
                    Save(screen, w, h, Path.Combine(folder, $"{shot.Name}_{w}x{h}.png"));
                }
            }


            var endView = ShotStates.Fresh1v1().View;
            var over = new DuelStep.DuelOver(Winner: 0, Rounds: 7, Fled: false) { Before = endView, After = endView };
            foreach (var (w, h) in Sizes)
                Save(new EndScreen(over), w, h, Path.Combine(folder, $"end-screen_{w}x{h}.png"));

            // Item 10a: the end screen with the post-duel report, from a real seeded PvE duel.
            var (reportOver, report) = PlayForReport();
            foreach (var (w, h) in Sizes)
                Save(new EndScreen(reportOver, report: report, pack: SampleContent.StarterPack), w, h, Path.Combine(folder, $"end-screen-report_{w}x{h}.png"));

            // Items 12a + 12 / U32: a team PvE turn with a teammate's pick already shown on its plate (12a) and the person's own pick held —
            // Take back only, NO Confirm (U32: a team battle has no Confirm step). Held applies to multiplayer PvE (host-judge); single-player
            // commits at once and never holds.
            var heldView = PlayToHeld();
            foreach (var (w, h) in Sizes)
            {
                var duel = new DuelScreen();
                duel.ShowSnapshot(heldView, PlaySpeed.Normal, yourTurn: true, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null, held: true);
                Save(duel, w, h, Path.Combine(folder, $"duel-take-back_{w}x{h}.png"));
            }

            // Item 9a: the speed-vote prompt another person's proposal shows, over a running duel (it does not pause or cover the duel).
            foreach (var (w, h) in Sizes)
            {
                var duel = new DuelScreen();
                duel.ShowSnapshot(heldView, PlaySpeed.Normal, yourTurn: false, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null);
                duel.AskSpeed("Mira Stormscale", PlaySpeed.Fast);
                Save(duel, w, h, Path.Combine(folder, $"duel-speed-vote_{w}x{h}.png"));
                var pick = new DuelScreen();        // the vote at the start: the duel waits under it
                pick.ShowSnapshot(heldView, PlaySpeed.Normal, yourTurn: false, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null);
                pick.AskSpeeds(ShotStates.Speeds, 14);
                pick.SpeedChoice.Pick(PlaySpeed.Fast);
                Save(pick, w, h, Path.Combine(folder, $"duel-speed-pick_{w}x{h}.png"));
            }

            // The numbers of a friend, as a click on their name shows them (user, playtest of 2026-12-22).
            var (friendView, friend, friendStats) = ShotStates.FriendStats();
            foreach (var (w, h) in Sizes)
            {
                var duel = new DuelScreen();
                duel.ShowSnapshot(friendView, PlaySpeed.Normal, yourTurn: true, selected: null, Array.Empty<Seat>(), info: null, log: null, picked: null);
                duel.Measure(new Size(w, h));            // it makes the page as high as the screen allows, so the screen needs its size first
                duel.Arrange(new Rect(0, 0, w, h));
                duel.ShowStats(friend, friendStats);
                Save(duel, w, h, Path.Combine(folder, $"duel-friend-stats_{w}x{h}.png"));
            }

            Pages(folder);
            Career(folder);

            Console.WriteLine($"Wrote shots to {folder}");
            return 0;
        }
        catch (Exception ex)
        {
            AppPaths.LogError("--shot", ex);
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    /// <summary>The pages around the duel, with a made-up player and a real lobby on this computer.</summary>
    /// <summary>Career mode, at each size a page of its own.</summary>
    private static void Career(string folder)
    {
        string saves = Directory.CreateTempSubdirectory("career-shots").FullName;
        foreach (var (w, h) in Sizes)
            foreach (var (name, page) in Logic.Career.CareerShots.Pages(saves))
                Save(new CareerView(page), w, h, Path.Combine(folder, $"{name}_{w}x{h}.png"));
        Directory.Delete(saves, true);
    }

    private static void Pages(string folder)
    {
        string temp = Path.Combine(Path.GetTempPath(), $"wizardsduel-shot-{Environment.ProcessId}");
        try
        {
            var store = new PlayerStore(temp);
            var player = store.SignIn("RoosterCat", out _)!;
            foreach (var duel in SamplePlayer().Duels) player = store.Add(player, duel, out _);
            store.SignIn("Ben", out _);

            var decks = new DeckBook(SampleContent.StarterPack, temp, player.Name);
            SampleDeck(decks);

            var rules = new DuelChoices { PlayerSchool = "fire", Format = DuelFormat.PvPAlternating, SideSize = 3 };
            using var host = HostLobby.Open(SampleContent.StarterPack, "RoosterCat", rules, out string? why, port: 0)
                ?? throw new InvalidOperationException(why);
            GuestLobby Guest(string name, string? school) =>
                Task.Run(() => GuestLobby.Join(SampleContent.StarterPack, $"127.0.0.1:{host.Port}", name, school)).Result.Lobby!;
            using var ben = Guest("Ben", "storm");
            using var cleo = Guest("Cleopatra_the_1st"[..16], "life");
            ben.SetReady(true);
            for (int i = 0; i < 200 && !cleo.State.People.Any(p => p is { Name: "Ben", Ready: true }); i++) Thread.Sleep(10);
            var addresses = new[] { new LocalAddress("25.12.34.56", true, "Hamachi"), new LocalAddress("192.168.1.20", false, "Ethernet") };

            LobbyScreen Screen(Lobby lobby, params LocalAddress[] found)
            {
                var screen = new LobbyScreen(lobby, () => found, decks);
                if (lobby == host) screen.PickSchool("fire");
                screen.Refresh();
                screen.AddNews("Ben joined.");
                screen.AddNews($"{cleo.Me.Name} joined.");
                return screen;
            }

            // Lobbies of their own for the four states of the 0.8.3.2 fixes, so the shared host above stays an ordinary lobby for every size.
            using var bossHost = HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", rules, out _)!;
            bossHost.SetBoss(BossMode.Challenge);
            using var cardsHost = HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", rules, out _)!;
            // 0.8.4.1: a lobby with computer wizards the host set (item 11), and the one the host edits one of.
            using var computersHost = HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", rules, out _)!;
            computersHost.SetComputer(new Seat(0, 1), new ComputerPick(new Seat(0, 1), "storm"));
            computersHost.SetComputer(new Seat(1, 0), new ComputerPick(new Seat(1, 0), "ice", Difficulty: Difficulty.Easy));
            var sandbox = new GameRules { PvPSeconds = 45, PvESeconds = 0, FastPvP = true, Stats = new WizardStats { Health = 120, PowerPips = 5 }, BossCheats = false };     // task 5.5: the switch shown off
            var draft = new DraftRules(6, 20, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion), new PackKind(PackTheme.School, "ice", 50) }, 7);

            // 0.8.4.2: the Bosses page of a lobby before a fight is chosen (the list opens by itself), and the modes page alone and with 16 people.
            using var bossStepHost = HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", rules, out _)!;
            bossStepHost.GoTo(LobbyStep.Bosses);
            var soloPerson = new ModesPerson(player.Name, "fire", Badges.Worn(player)?.Name ?? "Bruised Battler", IsHost: false, IsMe: true);
            using var crowd = Crowd(out var crowdGuests);

            var view = ShotStates.Fresh1v1().View;
            var broken = new DuelStep.DuelOver(null, 4, false) { Ending = DuelEnding.ConnectionLost, Before = view, After = view };
            foreach (var (w, h) in Sizes)
            {
                void Page(string name, FrameworkElement page) => Save(page, w, h, Path.Combine(folder, $"{name}_{w}x{h}.png"));
                Page("title", new TitleScreen("0.8.2"));
                Page("schools", new SchoolsPage(WizardLevels.Default));
                Page("rules", new RulesPage(new GameRules()));
                Page("rules-read-only", new RulesPage(sandbox, readOnly: true));
                Page("settings", new RulesPage(new GameRules(), all: new Settings(), tab: ArcanaDuel.App.Logic.Pages.OptionPages.GameTab, allOpen: false));
                Page("settings-sandbox", new RulesPage(new GameRules(), all: new Settings()));
                Page("rules-stats-read-only", new RulesPage(sandbox, readOnly: true).With(r => r.ShowTab(stats: true)));
                // Update 0.8.4.1, items 4 and 4a: 30 Hard wins with 120,000 damage and healing, and one Gentle win that does not count.
                var badgeDuels = Enumerable.Range(0, 30).Select(_ => new DuelRecord
                {
                    School = "storm", Result = DuelResult.Won, SideSize = 1, Opponent = OpponentKind.Hard, BadgeRules = 1, DamageDealt = 4_000, BiggestHit = 4_000, Healing = 4_000, BiggestHeal = 4_000, ZeroHits = 1,
                }).Append(new DuelRecord { School = "storm", Result = DuelResult.Won, SideSize = 1, Opponent = OpponentKind.Gentle, BadgeRules = 1, DamageDealt = 900_000 });
                Page("badges", new BadgesPage(new Player("RoosterCat", DateTime.UtcNow, badgeDuels.ToArray())
                    { Badge = "damage.100000", Looks = new Dictionary<string, string> { ["storm"] = "look.heal.uncommon" },
                        RogueFloorsCleared = 2, GearSetsWorn = new[] { "storm.50" } }, (p, b, l) => p));       // 0.8.4.2: two arcs of the Roguelike and the storm set at level 50 earned, the rest locked
                Page("boss-page", new BossPage(SampleContent.StarterPack, new BossChoices { School = "fire", Helpers = new[] { new ComputerPick(new Seat(0, 2), "storm") } }, decks)
                    .With(b => b.Choose(new Seat(0, 2))));
                Page("boss-list-modes", new ModesPage(null, soloPerson, SampleContent.StarterPack).With(m => { m.Select(GameModes.Bosses); m.ShowBossList(); }));
                Page("modes-solo", new ModesPage(null, soloPerson, SampleContent.StarterPack));
                Page("modes-lobby16", new ModesPage(crowd, null, SampleContent.StarterPack, findAddresses: () => addresses).With(m => m.SyncChat()));
                Page("modes-roguelike-solo", new ModesPage(null, soloPerson, SampleContent.StarterPack, GameModes.Roguelike));
                Page("modes-roguelike-saved", new ModesPage(null, soloPerson, SampleContent.StarterPack, GameModes.Roguelike, runSaved: true));
                Page("computers", new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 4, Computers = new[] { new ComputerPick(new Seat(1, 1), "storm", Difficulty: Difficulty.Easy) } }, player, decks, SampleContent.StarterPack).With(s => s.Choose(new Seat(1, 1))));
                Page("start-screen", new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 2 }, player, decks));
                Page("sign-in", new SignInPage(store, player));
                Page("stats", new StatsPage(player, SampleContent.StarterPack.Spells));
                Page("replays", new ReplaysPage(SampleContent.StarterPack, SampleReplays(Path.Combine(temp, "replays"))));
                Page("stats-empty", new StatsPage(store.Find("ben")!, SampleContent.StarterPack.Spells));
                Page("decks", new DeckPage(decks, SampleContent.StarterPack, "fire", WizardLevels.Default));
                Page("decks-ready-made", new DeckPage(decks, SampleContent.StarterPack, "storm", 20));
                Page("deck-editor", new DeckEditor(decks, SampleContent.StarterPack, decks.Own("fire")[0], WizardLevels.Default));
                var choosing = new DeckEditor(decks, SampleContent.StarterPack, decks.Own("fire")[0], WizardLevels.Default);
                choosing.Click(SampleContent.StarterPack.Spell("fire.ember-plume"));
                Page("deck-editor-versions", choosing);
                var fusing = new DuelScreen();
                var shot = ShotStates.Fusing();
                fusing.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log, shot.Picked);
                fusing.ShowVersions(SampleContent.StarterPack.Spells.Where(s => s.Family == "fire.meteor-at-midnight").ToArray(), WizardLevels.Default);
                Page("fusing-versions", fusing);
                Page("cards", new CardPage(SampleContent.StarterPack.Spells, WizardLevels.Default, SampleContent.StarterPack));
                var signs = new CardPage(SampleContent.StarterPack.Spells, WizardLevels.Default);
                signs.ShowSigns();
                Page("cards-signs", signs);
                Page("others", new OthersPage("RoosterCat", "25.12.34.56"));
                Page("others-career", new OthersPage("RoosterCat", "25.12.34.56", career: "Your level 34 fire wizard goes to a friend's world."));
                Page("others-problem", new OthersPage("RoosterCat", null,
                    "Nobody answers at 25.12.34.56. Is the host's lobby open, are you both in the same Hamachi network, and did the host let WizardsDuel through the Windows firewall?"));
                Page("lobby-host", Screen(host, addresses));
                Page("lobby-host-no-hamachi", Screen(host, addresses[1]));
                Page("lobby-guest", Screen(ben));
                Page("draft-create-deck", FreshDraft(draft));
                Page("draft-done-are-you-sure", DraftDonePopup());
                Page("lobby-boss-chosen", AloneScreen(bossHost, decks));
                Page("lobby-boss-list", AloneScreen(bossStepHost, decks));
                Page("lobby-boss-computer-editor", AloneScreen(bossHost, decks).With(l => l.EditComputer(new Seat(0, 1))));
                Page("lobby-computers", AloneScreen(computersHost, decks));
                Page("lobby-computer-editor", AloneScreen(computersHost, decks).With(l => l.EditComputer(new Seat(0, 1))));
                Page("lobby-all-cards", AloneScreen(cardsHost, decks));
                Page("deck-editor-minion-spells", MinionSpells(w, h));
                TournamentPages(Page, addresses, decks);
                TeamPages(Page, addresses, decks);
                RunShots.GearSetPages(Page, temp);
                RunShots.Pages(Page);
                RogueShots.Pages(Page);
                Page("end-lobby", new EndScreen(broken, fromLobby: true));
            }
            foreach (var guest in crowdGuests) guest.Dispose();
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, recursive: true);
        }
    }

    /// <summary>A lobby of 16 on this computer (the host and 15 guests who joined one after the other, so the order is fixed), with badges and some chat
    /// (0.8.4.2): what the modes page shows in the corner of a full room. Everything waits for the host to have heard it, so the picture is the same
    /// every run. The guests go out in <paramref name="guests"/>; they are closed with the host when the shots are done.</summary>
    private static HostLobby Crowd(out List<GuestLobby> guests)
    {
        var pack = SampleContent.StarterPack;
        var host = HostLobby.Open(pack, "RoosterCat", new DuelChoices { PlayerSchool = "fire", PlayerBadge = "Notorious Noisemaker" }, out string? why, port: 0)
            ?? throw new InvalidOperationException(why);
        string[] names = { "Ben", "Mira_Stormscale", "Cleopatra", "Odo", "Pip", "Zanzibar", "Wren", "Tobias", "Ludo", "Ingrid", "Hex", "Marguerite", "Finn", "Sol", "Bramble" };
        string?[] badges = { "Bruised Battler", null, "Notorious Noisemaker", null, null, "Bruised Battler", null, null, "Notorious Noisemaker", null, null, "Bruised Battler", null, null, null };
        string?[] schools = { "storm", "life", "ice", "death", "balance", "myth", "fire", "ice", "storm", "life", "death", "myth", "balance", "fire", "ice" };
        guests = new List<GuestLobby>();
        for (int i = 0; i < names.Length; i++)
        {
            int at = i;
            string address = $"127.0.0.1:{host.Port}";
            guests.Add(Task.Run(() => GuestLobby.Join(pack, address, names[at], schools[at], badge: badges[at])).Result.Lobby!);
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
        return host;
    }

    /// <summary>Plays a short seeded PvE duel to produce a real <see cref="BattleReport"/> and its final step, for the end-screen report shot.</summary>
    /// <summary>Drives a single-player PvE 2-against-2 to the person's first turn, holds a pick (item 12), and returns the view then: the
    /// computer ally's plan is already on its plate (item 12a) and the person's own pick is held with a plan to preview.</summary>
    private static DuelView PlayToHeld()
    {
        using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = 3, Difficulty = Difficulty.Easy });
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!session.IsChoosing && sw.Elapsed < TimeSpan.FromSeconds(10))
        {
            var s = session.TryTake();
            if (s is not null) session.Finished(s); else Thread.Sleep(5);
        }
        var view = session.View;
        var card = view.Hand.FirstOrDefault(c => c.CanPay && c.Spell.Mode == TargetMode.SingleEnemy && Targeting.For(view, c).Choices.Count > 0);
        if (card is not null) session.Cast(card.Id, Targeting.For(view, card).Choices[0]); else session.Pass();
        sw.Restart();
        while (sw.Elapsed < TimeSpan.FromSeconds(5))
        {
            var s = session.TryTake();
            if (s is not null) session.Finished(s);
            else { if (card is null || session.View.Plans.Any(p => p.Seat == session.View.Player.Seat)) break; Thread.Sleep(5); }
        }
        return session.View;
    }

    private static (DuelStep.DuelOver Over, BattleReport Report) PlayForReport()
    {
        using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 2, Seed = 3, Difficulty = Difficulty.Easy });
        var report = new BattleReport();
        DuelStep.DuelOver? over = null;
        new AutoPlayer(session, AutoPlayer.Policy.Sensible, 3).Run(TimeSpan.FromSeconds(25), step =>
        {
            report.Add(step);
            if (step is DuelStep.DuelOver o) over = o;
        });
        return (over!, report);
    }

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

    /// <summary>The item-7a "Are you sure?" popup content (the parchment scroll, without its modal window), with the "do not show again" box.</summary>
    private static FrameworkElement DraftDonePopup()
    {
        var box = new System.Windows.Controls.CheckBox
        {
            Content = new System.Windows.Controls.TextBlock { Text = "Do not show this again", FontFamily = Theme.Body, FontSize = 15, Foreground = Theme.Brush(Sketch.ParchmentInk), TextWrapping = TextWrapping.Wrap },
            Foreground = Theme.Brush(Sketch.ParchmentInk), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
        };
        return Sketch.Scroll("Are you sure?", "You won't be able to edit your deck again in this draft.", "Yes, I am done", "Keep building", () => { }, () => { }, box);
    }

    /// <summary>A draft page with nothing built yet (a fixed start, the packs already open), so its main button reads "Create deck".</summary>
    private static DraftPage FreshDraft(DraftRules rules) =>
        new(SampleContent.StarterPack, new DraftWork(SampleContent.StarterPack, rules, "RoosterCat", 50, new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc)) { Ripped = true },
            50, DuelFormat.PvE);

    /// <summary>The lobby page of a host alone on this computer, school picked.</summary>
    private static LobbyScreen AloneScreen(HostLobby lobby, DeckBook decks)
    {
        var screen = new LobbyScreen(lobby, null, decks);
        screen.PickSchool("fire");
        screen.Refresh();
        return screen;
    }

    /// <summary>The deck editor over a fire deck that holds a card with minions, with the sheet of what they cast over it.</summary>
    private static DeckEditor MinionSpells(int width, int height)
    {
        var pack = SampleContent.StarterPack;
        var minion = pack.Spell("fire.sir-toasts-a-lot");
        var others = pack.Spells.Where(s => s.SchoolId == "fire" && s.GoesInDecks && s.Id != minion.Id).Take(7).ToArray();
        var deck = DeckRules.New("draft.fire", "Toast", "fire");
        var pool = new Dictionary<string, int> { [minion.Id] = 1 };
        deck = DeckRules.Add(deck, minion, false);
        foreach (var spell in others) { pool[spell.Id] = 2; deck = DeckRules.Add(deck, spell, false); }
        var editor = new DeckEditor(pack, deck, 80, pool, _ => { });
        Layout(editor, width, height);          // the sheet fits itself to the height the page has
        editor.ShowMinions(minion);
        return editor;
    }

    /// <summary>The tournament page before, during and after one, alone and as a guest.</summary>
    private static void TournamentPages(Action<string, FrameworkElement> page, IReadOnlyList<LocalAddress> addresses, DeckBook decks)
    {
        var pack = SampleContent.StarterPack;
        var choices = new DuelChoices { SideSize = 4, Format = DuelFormat.PvPAlternating, Level = 60 };
        string?[] mine = { "fire", "storm", null };
        using var alone = HostLobby.Alone(pack, "RoosterCat", choices, out _)!;
        TournamentScreen Screen(Lobby lobby) => new(lobby, mine, () => addresses, decks);
        alone.SetTournament(new TournamentRules(1));
        page("tournament-one-life", Screen(alone));
        alone.SetTournament(new TournamentRules(3));
        page("tournament-three-lives", Screen(alone));
        page("tournament-all-cards", Screen(alone));
        alone.SetTournament(new TournamentRules(3, true));
        page("tournament-random", Screen(alone));
        // The draft "ready" step (item 7): packs picked (or given), waiting to ready up; the packs are not open yet (no DraftStartUtc).
        var draftRules = new DraftRules(6, 20, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion), new PackKind(PackTheme.School, "ice", 50) }, 7);
        alone.SetTournament(new TournamentRules(3) { Draft = draftRules });
        page("tournament-draft-ready", Screen(alone));

        using var host = HostLobby.Open(pack, "RoosterCat", choices with { SideSize = 4 }, out string? why, port: 0) ?? throw new InvalidOperationException(why);
        host.SetTournament(new TournamentRules(3));
        using var ben = Task.Run(() => GuestLobby.Join(pack, $"127.0.0.1:{host.Port}", "Ben", "storm")).Result.Lobby!;
        page("tournament-host", Screen(host));
        page("tournament-guest", Screen(ben));

        // Made-up results, so that nobody has to fight for the picture.
        var t = new Tournament(pack, new TournamentRules(3), DuelFormat.PvPAlternating, 60, Difficulty.Medium,
            new[] { (0, "RoosterCat", (IReadOnlyList<WizardChoice>)mine.Select(s => new WizardChoice(s)).ToArray()), (ben.MyId, "Ben", Array.Empty<WizardChoice>()) }, 8, 12);
        void Show(string name)
        {
            var screen = Screen(host);
            screen.ShowForPicture(t.State);
            page(name, screen);
        }
        Show("tournament-drawn");
        var dice = new Random(3);
        while (!t.State.IsOver)
        {
            var duels = t.NextRound();
            foreach (var d in duels.Skip(t.State.Round == 4 ? 2 : 0)) t.Report(d.Match, t.State.Matches.First(m => m.Id == d.Match) is var m && m.A == 0 ? 0 : m.B == 0 ? 1 : dice.Next(2));
            if (t.State.Round != 4) continue;
            Show("tournament-round");
            foreach (var d in duels.Take(2)) t.Report(d.Match, dice.Next(2));
        }
        Show("tournament-over");
    }

    /// <summary>The 31 guests of a room of 32 (and the host RoosterCat), in the order they join: schools go round the seven, so the medals differ.</summary>
    private static readonly string[] RoomNames =
    {
        "Ben", "Mira_Stormscale", "Cleopatra", "Odo", "Pip", "Zanzibar", "Wren", "Tobias", "Ludo", "Ingrid", "Hex", "Marguerite", "Finn", "Sol", "Bramble", "Aric",
        "Juniper", "Corvin", "Dahlia", "Emeric", "Fenwick", "Gwendolyn", "Hollis", "Isolde", "Jasper", "Kestrel", "Lorcan", "Maelis", "Nimue", "Orrin", "Perrin",
    };

    /// <summary>A room on this computer: the host RoosterCat and <paramref name="guests"/> more, who join one after the other, so the order is fixed.</summary>
    internal static HostLobby Room(int guests, int sideSize, out List<GuestLobby> joined)
    {
        var pack = SampleContent.StarterPack;
        var host = HostLobby.Open(pack, "RoosterCat", new DuelChoices { PlayerSchool = "fire", SideSize = sideSize, Format = DuelFormat.PvPAlternating }, out string? why, port: 0)
            ?? throw new InvalidOperationException(why);
        string[] schools = { "storm", "life", "ice", "death", "balance", "myth", "fire" };
        joined = new List<GuestLobby>();
        for (int i = 0; i < guests; i++)
        {
            int at = i;
            string address = $"127.0.0.1:{host.Port}";
            joined.Add(Task.Run(() => GuestLobby.Join(pack, address, RoomNames[at], schools[at % 7])).Result.Lobby!);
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

    /// <summary>Team tournaments and the room of 32 (0.8.4.3, U14, GI-GL): the teams before it starts, how the teams stand, and 32 names on the pages of a room.</summary>
    internal static void TeamPages(Action<string, FrameworkElement> page, IReadOnlyList<LocalAddress> addresses, DeckBook decks)
    {
        var pack = SampleContent.StarterPack;
        string?[] mine = { "fire", "storm", null };
        TournamentScreen Screen(Lobby lobby) => new(lobby, mine, () => addresses, decks);

        // Teams of two before it starts: who joined which team, a computer for each empty place, the host's Shuffle board.
        using (var host = Room(5, 4, out var guests))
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
            page("tournament-team-lobby", Screen(host));
            foreach (var g in guests) g.Dispose();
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
            void Show(string name)
            {
                var screen = Screen(alone);
                screen.ShowForPicture(t.State);
                page(name, screen);
            }
            var dice = new Random(5);
            bool shown = false;
            while (!t.State.IsOver)
            {
                foreach (var d in t.NextRound()) t.Report(d.Match, dice.Next(2));
                if (!shown && t.State.Round == 2) { Show("tournament-team-standings"); shown = true; }
            }
            Show("tournament-team-over");
        }

        // A room of 32 on four pages: the modes page, the duel lobby (16 in the circle, 16 sitting out), a solo tournament and a team tournament.
        using (var room = Room(31, 8, out var guests))
        {
            Heard(room, st => st.People.Count == 32);
            page("modes-lobby32", new ModesPage(room, null, pack, findAddresses: () => addresses).With(m => m.SyncChat()));
            var seats = new LobbyScreen(room, () => addresses, decks);
            seats.PickSchool("fire");
            seats.Refresh();
            page("lobby-sitout32", seats);
            room.SetTournament(new TournamentRules(1));
            room.SetTournamentSize(32);
            page("tournament-lobby32", Screen(room));
            room.SetTournament(new TournamentRules(1) { TeamSize = 4 });
            room.SetTournamentSize(8);
            Told(guests, st => st.Tournament is { TeamSize: 4 } && st.TournamentSize == 8);
            room.PickTeam(0);
            for (int i = 0; i < guests.Count; i++) if (i % 4 != 3 && i != 24) guests[i].PickTeam(i % 8);        // 24 on a team (team 1 is the host and three guests: a fifth would be turned away in an order nobody can pin), the rest have none yet
            Heard(room, st => st.People.Count(p => p.Team is not null) == 24);
            page("tournament-team-lobby32", Screen(room));
            foreach (var g in guests) g.Dispose();
        }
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

    internal static void Save(FrameworkElement element, int width, int height, string path)
    {
        if (!ShotStates.Wanted(Path.GetFileNameWithoutExtension(path))) return;
        Layout(element, width, height);

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    /// <summary>Two layout passes so size-driven bits (health bars, seat positions) settle before we capture.</summary>
    private static void Layout(FrameworkElement element, int width, int height)
    {
        var size = new Size(width, height);
        for (int i = 0; i < 2; i++)
        {
            element.Measure(size);
            element.Arrange(new Rect(size));
            element.UpdateLayout();
        }
    }
}
