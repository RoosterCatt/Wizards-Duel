using System.IO;
using System.Windows;
using ArcanaDuel.App.Ui;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Pictures of single pages, written only when WIZARDSDUEL_LOOK names a folder (for a person to look at, not checked).</summary>
public sealed class LookTests
{
    /// <summary>The boss fight (0.8.3): its page and the duel of four against eight bosses, in both sizes.</summary>
    [Fact]
    public void Boss_fight_for_a_look()
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 } folder) return;
        Sta.Run(() =>
        {
            Directory.CreateDirectory(folder);
            foreach (var (w, h) in new[] { (1280, 720), (2560, 1080) })
            {
                void Page(string name, FrameworkElement page) => Shots.Save(page, w, h, Path.Combine(folder, $"{name}_{w}x{h}.png"));
                Page("boss-page", new BossPage(SampleContent.StarterPack, new BossChoices { School = "storm", Mode = BossMode.Challenge }));
                using var session = DuelSession.Start(SampleContent.StarterPack, new BossChoices { School = "storm", Seed = 5 });
                var duel = new DuelScreen();
                duel.Begin(session, PlaySpeed.Instant);
                Sta.Layout(duel, w, h);
                Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(30));
                Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
                Page("boss-duel", duel);
                duel.Stop();
            }
        });
    }

    /// <summary>A challenge fight at the start of round 3: the bosses have cheated twice by then (the player passes).</summary>
    [Fact]
    public void Challenge_boss_fight_for_a_look()
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 } folder) return;
        Sta.Run(() =>
        {
            Directory.CreateDirectory(folder);
            foreach (var (w, h) in new[] { (1280, 720), (2560, 1080) })
            {
                using var session = DuelSession.Start(SampleContent.StarterPack, new BossChoices { School = "storm", Mode = BossMode.Challenge, Seed = 5 });
                var duel = new DuelScreen();
                duel.Begin(session, PlaySpeed.Instant);
                Sta.Layout(duel, w, h);
                while (Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(30)) && session.View.Round < 3)
                {
                    session.Pass();
                    Sta.Pump(() => !session.IsChoosing, TimeSpan.FromSeconds(30));
                }
                Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
                Shots.Save(duel, w, h, Path.Combine(folder, $"boss-challenge_{w}x{h}.png"));
                duel.Stop();
            }
        });
    }

    [Fact]
    public void Pages_for_a_look()
    {
        if (Environment.GetEnvironmentVariable("WIZARDSDUEL_LOOK") is not { Length: > 0 } folder) return;
        Sta.Run(() =>
        {
            Directory.CreateDirectory(folder);
            foreach (var (w, h) in new[] { (1280, 720), (2560, 1080) })
            {
                void Page(string name, FrameworkElement page) => Shots.Save(page, w, h, Path.Combine(folder, $"{name}_{w}x{h}.png"));
                Page("title", new TitleScreen("0.8.2"));
                Page("schools", new SchoolsPage(WizardLevels.Default));
                Page("rules", new RulesPage(new GameRules()));
                Page("rules-stats", new RulesPage(new GameRules { Stats = new WizardStats { Health = 150, StartingPips = 2, PowerPips = -20, Damage = 35 } })
                    .With(r => r.ShowTab(stats: true)));
                Page("computers", new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 4, Computers = new[] { new ComputerPick(new Seat(1, 1), "storm", Difficulty: Difficulty.Easy) } }, pack: SampleContent.StarterPack).With(s => s.Choose(new Seat(1, 1))));
                var badges = new Player("RoosterCat", DateTime.UtcNow, Enumerable.Repeat(new DuelRecord { School = "storm", Result = DuelResult.Won, SideSize = 1 }, 30).ToArray())
                    { Badge = "streak.storm.25", Looks = new Dictionary<string, string> { ["storm"] = "look.silver" } };
                Page("badges", new BadgesPage(badges, (p, b, l) => p));
                var shot = ShotStates.Big4v4();
                var dressed = shot.View with
                {
                    Wizards = shot.View.Wizards.Select((w, i) => i switch
                    {
                        0 => w with { Badge = "Thunderhead", Look = "look.gold" },
                        1 => w with { Badge = "Ring Rookie" },
                        5 => w with { Badge = "Lord of the Long Night", Look = "look.champion" },
                        _ => w,
                    }).ToArray(),
                };
                var duel = new DuelScreen();
                duel.ShowSnapshot(dressed, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log, shot.Picked);
                Page("duel-badges", duel);
                var wide = ShotStates.Big8v8();
                var wideDuel = new DuelScreen();
                wideDuel.ShowSnapshot(wide.View, PlaySpeed.Normal, wide.YourTurn, wide.Selected, wide.Targetable, wide.Info, wide.Log, wide.Picked);
                Page("duel-8v8", wideDuel);
                var fastView = shot.View with
                {
                    FastPvP = true, FastBoost = 0.3, Round = 3,
                    Hand = shot.View.Hand.Select(c => c with { Spell = c.Spell.Boosted(0.3), FastPierce = c.Spell.HurtsAnybody ? 0.2 : 0 }).ToArray(),
                };
                var fastDuel = new DuelScreen();
                fastDuel.ShowSnapshot(fastView, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log, shot.Picked);
                fastDuel.HoldSurge(30);
                Page("duel-fastpvp", fastDuel);
                Page("end-8v8", new EndScreen(new DuelStep.DuelOver(0, 7, false) { Before = wide.View, After = wide.View }, note: "RoosterCat: 12 won, 3 lost."));
                Page("start-8v8", new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 8 }, pack: SampleContent.StarterPack));
                using (var big = ArcanaDuel.Play.Net.HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", new DuelChoices { SideSize = 8 }, out _)!)
                    Page("lobby-8v8", new LobbyScreen(big));
                using (var cup = ArcanaDuel.Play.Net.HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", new DuelChoices { SideSize = 8 }, out _)!)
                {
                    cup.SetTournament(new TournamentRules());
                    Page("tournament-16", new TournamentScreen(cup, new string?[3]));
                }
                var draft = new DraftRules(6, 20, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion), new PackKind(PackTheme.School, "ice", 50) }, 7);
                Page("draft", new DraftPage(SampleContent.StarterPack, new DraftWork(SampleContent.StarterPack, draft, "RoosterCat", 50, DateTime.UtcNow), 50, DuelFormat.PvE));
                using (var alone = ArcanaDuel.Play.Net.HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", new DuelChoices { SideSize = 2 }, out _)!)
                {
                    alone.SetTournament(new TournamentRules { Draft = draft });
                    Page("tournament-draft", new TournamentScreen(alone, new string?[3]));
                }
                var work = new DraftWork(SampleContent.StarterPack, draft, "RoosterCat", 50, DateTime.UtcNow);
                var started = DeckRules.New("draft.fire", "My draft", "fire");
                foreach (var id in work.Pool.Keys.Take(8)) started = DeckRules.Add(started, SampleContent.StarterPack.Spell(id), false);
                Page("draft-editor", new DeckEditor(SampleContent.StarterPack, started, 50, work.Pool, _ => { }));
                using (var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 3, SideSize = 2 }))
                {
                    var paused = new DuelScreen();
                    paused.Begin(session, PlaySpeed.Instant);
                    Sta.Layout(paused, w, h);
                    Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(30));
                    Sta.Pump(() => false, TimeSpan.FromMilliseconds(300));
                    paused.TogglePause();
                    Page("duel-paused", paused);
                    paused.Stop();
                }
                using (var picking = ArcanaDuel.Play.Net.HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", new DuelChoices { SideSize = 2 }, out _)!)
                {
                    var kinds = Enum.GetValues<PackTheme>().Where(t => t != PackTheme.School).Select(t => new PackKind(t))
                        .Concat(Palette.SchoolOrder.Select(x => new PackKind(PackTheme.School, x, 50))).ToArray();
                    picking.SetTournament(new TournamentRules { Draft = new DraftRules(8, 20, kinds, 7) { PlayersPick = true } });
                    var pickPage = new TournamentScreen(picking, new string?[3]) { DraftPicks = { kinds[0], kinds[6], kinds[6] } };
                    pickPage.Refresh();
                    Page("tournament-draft-pick", pickPage);
                    var previews = new System.Windows.Controls.Grid { Background = Sketch.Felt };
                    var column = new System.Windows.Controls.StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                    column.Children.Add(PackArt.Preview(SampleContent.StarterPack, kinds[2], 50));
                    var row = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 16, 0, 0) };
                    foreach (var k in kinds) row.Children.Add(new PackArt(k, 0.9) { Margin = new Thickness(3) });
                    column.Children.Add(row);
                    previews.Children.Add(column);
                    Page("packs", previews);
                    var ripPage = new System.Windows.Controls.Grid { Background = Sketch.Felt };
                    ripPage.Children.Add(new PackRip(kinds.Take(6).ToArray()));
                    Page("rip-start", ripPage);
                }
                Page("start", new StartScreen(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", SideSize = 2 }));
                Page("others", new OthersPage("RoosterCat", "192.168.1.20:47101", "Nobody answered at that address."));
                Page("end", new EndScreen(new DuelStep.DuelOver(0, 7, false) { Before = shot.View, After = shot.View }, note: "RoosterCat: 12 won, 3 lost."));
                Page("end-save", new EndScreen(new DuelStep.DuelOver(0, 7, false) { Before = shot.View, After = shot.View }, note: "RoosterCat: 12 won, 3 lost.")
                    .With(e => e.SaveReplay += () => "Saved"));
                string replays = Path.Combine(Path.GetTempPath(), "wd-look-replays-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var book = new ReplayBook(replays);
                    using (var one = DuelSession.Start(SampleContent.StarterPack, new DuelChoices { Seed = 3, SideSize = 2, PlayerSchool = "fire" }))
                    {
                        book.Save(one.Record("RoosterCat and a computer wizard against two computer wizards", "0.8.3"));
                        book.Save(one.Record("Ben against Aric", "0.8.2") with { Stamp = "old" });
                    }
                    File.WriteAllText(Path.Combine(replays, "broken" + Replay.Extension), "{");
                    Page("replays", new ReplaysPage(SampleContent.StarterPack, book));
                }
                finally { Directory.Delete(replays, recursive: true); }
                Page("stats", new StatsPage(badges, SampleContent.StarterPack.Spells));
                Page("cards", new CardPage(SampleContent.StarterPack.Spells.Where(s => s.GoesInDecks).Take(40).ToArray(), 50));
                using (var alone = ArcanaDuel.Play.Net.HostLobby.Alone(SampleContent.StarterPack, "RoosterCat", new DuelChoices { SideSize = 2 }, out _)!)
                    Page("lobby", new LobbyScreen(alone));
                using (var open = ArcanaDuel.Play.Net.HostLobby.Open(SampleContent.StarterPack, "RoosterCat", new DuelChoices { SideSize = 2 }, out _, port: 0)!)
                {
                    foreach (var line in new[] { "Hello all, one more duel?", "Ready when you are.", "Bring your best deck, I have a new storm one with lots of blades." })
                        open.Say(ArcanaDuel.Play.Net.ChatChannel.Lobby, line);
                    var chatPage = new LobbyScreen(open, findAddresses: () => Array.Empty<ArcanaDuel.Play.Net.LocalAddress>());
                    chatPage.SyncChat();
                    chatPage.ShowChat(true);
                    Page("lobby-chat", chatPage);
                    var chatDuel = new DuelScreen();
                    chatDuel.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log, shot.Picked);
                    chatDuel.ShowChat(open);
                    chatDuel.Log.ShowPage("Lobby");
                    Page("duel-chat", chatDuel);
                }
                var popups = new System.Windows.Controls.Grid { Background = Sketch.Felt };
                var stack = new System.Windows.Controls.StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                stack.Children.Add(Sketch.Scroll("Flee", "Flee the duel? This counts as a loss.", "Flee", "Stay", () => { }, () => { }));
                stack.Children.Add(Sketch.TipLook("You cannot pass now: pick a target first.").With(t => t.Margin = new Thickness(0, 20, 0, 0)));
                popups.Children.Add(stack);
                Page("popups", popups);
            }
        });
    }
}
