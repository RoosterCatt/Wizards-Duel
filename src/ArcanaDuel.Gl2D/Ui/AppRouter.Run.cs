using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The roguelike run (0.8.4.2, C5): the router carries the run from page to page, plays its fights and saves it after a step is finished. Every change to the run is made by Play
/// (<see cref="Runs"/>, <see cref="RunEvents"/>, <see cref="Bazaar"/>, <see cref="RunRewards"/>, <see cref="RunStore"/>). The Gl2D twin of the WPF <c>MainWindow.Run.cs</c>; the one
/// difference is that <see cref="Sketch.Ask"/> answers later here, so a question is asked with a callback.
/// </summary>
public sealed partial class AppRouter
{
    private RunStore? rogue;
    private RogueRun? run;                          // the run as it stands between steps (what the save holds, plus a finished step's rewards on their way)
    private Action? runFlee;                        // set while a fight of a run is on the screen: leaving it by the menu flees it

    private RunStore RogueStore => rogue ??= new RunStore(Path.Combine(folder, "players"));

    private RunStore? onlineRuns;

    /// <summary>[F3/G20] Where a run played with others is saved and resumed from: a folder of its own beside the player files, never the solo store, so a party's run can not overwrite the player's own solo
    /// save and a solo save is never read back as a party's run (both are keyed by the player's name).</summary>
    internal RunStore OnlineRuns => onlineRuns ??= new RunStore(Path.Combine(folder, "online-runs"));

    /// <summary>The roguelike page of a lobby: the host's lobby gets the online store, so every step of a run it starts is saved and a saved run can be resumed from this page ([F3/G20]).</summary>
    private RogueLobbyScreen MakeRogueLobbyPage(Lobby of)
    {
        if (of is HostLobby host) host.RunSaves = OnlineRuns;
        return new RogueLobbyScreen(of, poolBytes: () => RoguePoolBytes, saves: OnlineRuns);
    }

    /// <summary>The run being played, or null (tests).</summary>
    internal RogueRun? CurrentRun => run;
    internal RunStore Rogue => RogueStore;

    /// <summary>Where a new run's seed comes from: any number, so every run has a map of its own. Tests set it.</summary>
    internal Func<int> NewRunSeed { get; set; } = () => Random.Shared.Next();

    private ContentPack? soloPack;          // [E7c] the built-in pack re-leveled from the live pool file's lanes (last good read), or null when there is no file
    private ContentPack? runPack;           // soloPack with the pool file's gear and pools applied (last good read), or null when there is no file
    private long runPackStamp;              // the write time (ticks) of the file the last read was made from
    private bool packsFromDefault;          // [F1a] soloPack/runPack were built from the embedded default pool (no Documents file), not from a file

    /// <summary>
    /// [E7c/U43] The pack SOLO screens use (the duel setup, decks, boss fights, offline tournaments, the roguelike): the built-in pack with every pooled card's level box and PvP level
    /// re-read LIVE from the roguelike pool file's lanes (<see cref="SampleContent.PackWithLanes"/>), re-read only when the file's write time changes. ONLINE screens keep <see cref="Pack"/>
    /// (the embedded levels) so every computer agrees and the GameStamp does not move. A broken or absent file keeps the last good read (or the plain pack). Only the real game reads the
    /// global file; a test's own folder means no file, so SoloPack is the plain pack and the developer's Documents is never touched. The Gl2D twin of the WPF <c>SoloPack</c>.
    /// </summary>
    internal ContentPack SoloPack { get { EnsureRunPacks(); return soloPack ?? Pack; } }

    /// <summary>A pool file a TEST points the solo and run packs at, in place of the global <see cref="RunPools.DefaultPath"/>. When set, the real-folder gate is bypassed and this path
    /// is read instead, so a test exercises the live-read/stamp machinery against its OWN temp file and never touches the developer's Documents. Null in the real game. The Gl2D twin of
    /// the WPF <c>PoolFileForTest</c>.</summary>
    internal string? PoolFileForTest { private get; set; }

    /// <summary>
    /// The content pack the run's pages use: <see cref="SoloPack"/> (the live solo levels) with the roguelike pool file's edited/custom gear and pools applied on top
    /// (<see cref="RunPools.Apply"/>), re-read only when the file's write time changes. A broken or absent file keeps the last good read (or the plain pack) and logs one line. Only the
    /// real game reads the global file; a test's own folder means no file.
    /// </summary>
    internal ContentPack RunPack { get { EnsureRunPacks(); return runPack ?? Pack; } }

    /// <summary>Reads the roguelike pool file at most once per write-time change and rebuilds both <see cref="SoloPack"/> (live card levels) and <see cref="RunPack"/> (those levels plus the
    /// file's gear and pools). No file clears both to null (the getters then return <see cref="Pack"/>); a broken file keeps the last good read and logs one line; a test's own folder reads
    /// nothing. The Gl2D twin of the WPF <c>EnsureRunPacks</c>.</summary>
    private void EnsureRunPacks()
    {
        string? path = PoolFileForTest;
        if (path is null)
        {
            if (folder != GlAppPaths.Folder) return;    // tests with their own folder: never read the global pools file; soloPack/runPack stay null, so the getters return Pack
            path = RunPools.DefaultPath;
        }
        try
        {
            if (!File.Exists(path)) { runPackStamp = 0; UseDefaultPool(); return; }
            long stamp = File.GetLastWriteTimeUtc(path).Ticks;
            if (soloPack is null || stamp != runPackStamp)
            {
                runPackStamp = stamp;
                if (RunPools.Load(path) is { } pools)
                {
                    soloPack = SampleContent.PackWithLanes(pools.CardLanes());
                    runPack = RunPools.Apply(soloPack, pools);
                    packsFromDefault = false;
                }
                else
                {
                    GlAppPaths.LogError("roguelike-pools.json could not be read; keeping the last pools.", new InvalidOperationException(path));
                    if (soloPack is null) UseDefaultPool();     // [F1a] a broken file with no last good read falls to the default, not the plain pack
                }
            }
        }
        catch (Exception ex) { GlAppPaths.LogError("roguelike-pools.json", ex); }
    }

    /// <summary>[F1a] Builds <see cref="SoloPack"/> and <see cref="RunPack"/> from the embedded website pool (<see cref="SampleContent.DefaultRoguePoolBytes"/>), exactly as a file's pools would be, once
    /// (the flag stops a rebuild on every read). If the default itself can not be parsed the packs stay null, so the getters return the plain <see cref="Pack"/>. The Gl2D twin of the WPF <c>UseDefaultPool</c>.</summary>
    private void UseDefaultPool()
    {
        if (packsFromDefault) return;
        if (RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes)) is { } pools)
        {
            soloPack = SampleContent.PackWithLanes(pools.CardLanes());
            runPack = RunPools.Apply(soloPack, pools);
            packsFromDefault = true;
        }
        else { soloPack = null; runPack = null; }
    }

    /// <summary>[F1/W2] The host's pool file as raw bytes, for <see cref="HostLobby.StartRoguelike"/> to pass on to every computer: the same file EnsureRunPacks would read (the test seam, else the real folder's <see cref="RunPools.DefaultPath"/>),
    /// else the embedded default (<see cref="SampleContent.DefaultRoguePoolBytes"/>), exactly as solo. A file that is missing, unreadable or not a pool file falls to the default, so an online run
    /// always has a pool. A test's own folder reads nothing but the default; the developer's Documents is never touched. Null only if even the default fails.</summary>
    internal byte[]? RoguePoolBytes
    {
        get
        {
            string? path = PoolFileForTest;
            if (path is null && folder == GlAppPaths.Folder) path = RunPools.DefaultPath;
            try
            {
                if (path is not null && File.Exists(path) && File.ReadAllBytes(path) is { } bytes && RunPools.FromBytes(bytes) is not null) return bytes;
            }
            catch (Exception) { }
            try { return SampleContent.DefaultRoguePoolBytes; } catch (Exception) { return null; }
        }
    }

    /// <summary>"Go" of the Roguelike on the modes page: continue the saved run, or start a new one.</summary>
    private void ShowRogue()
    {
        string name = player!.Name;
        if (!RogueStore.Exists(name)) { ShowRunStart(); return; }
        if (RogueStore.TryLoad(name, out var loaded, out string? problem))
        {
            run = loaded;
            ShowRunMap();
            return;
        }
        Sketch.Ask(root, "Saved run", $"{problem}\n\nDelete it and start a new run?", "Delete it", "Keep it", answered: yes =>
        {
            if (yes && RogueStore.Delete(name)) ShowRunStart();
            else ShowModes();
        });
    }

    private void ShowRunStart()
    {
        player = players.Find(player!.Name) ?? player;
        var page = new RunStartPage(Unlocks.FloorsOpened(player), lastChoices.PlayerSchool, player.RunPoints, player.StashGold);
        page.Closed += ShowModes;
        page.Started += (school, floor) =>
        {
            if (!Unlocks.Floors(player!).Contains(floor)) { ShowRunStart(); return; }       // "Unlock everything" went off over this page
            int seed = NewRunSeed();            // [V11] taken once: the same seed makes the map and, for Random, the school (never the clock)
            string actualSchool = school == RunStartPage.RandomChoice ? Runs.RandomSchool(seed) : school;
            upgrades = page.Upgrades;
            var fresh = Runs.New(seed, actualSchool, floor, RunPack);
            run = fresh with { Gold = fresh.Gold + upgrades.Gold, CheatsOff = !settings.Rules.BossCheats, ManaOff = !settings.Rules.RunMana };     // [task 5.5] the run keeps what it starts with
            ShowStartGear();
        };
        Show(page);
    }

    /// <summary>[items 10 and 11] What the new run was asked to start with; paid when the run is saved for the first time (<see cref="StartRun"/>), so leaving before that costs nothing.</summary>
    private RunUpgrades upgrades = new();

    /// <summary>The starting gear, when it was bought: a pick of one, worn at once. Then the extra pack. The twin of the WPF <c>ShowStartGear</c>.</summary>
    private void ShowStartGear()
    {
        var pieces = upgrades.Gear ? RunBank.GearPieces(run!, RunPack) : Array.Empty<string>();
        if (pieces.Count == 0) { upgrades = upgrades with { Gear = false }; ShowBoughtPack(); return; }       // a pack with no gear: nothing to give, nothing to pay
        var page = new StartGearPage(run!, pieces, RunPack);
        page.Taken += id => { run = RunBank.WearStartGear(run!, RunPack, id); ShowBoughtPack(); };
        page.Closed += ShowModes;
        Show(page);
    }

    /// <summary>The extra card pack, when it was bought. Then the start pack every run has.</summary>
    private void ShowBoughtPack()
    {
        if (!upgrades.Cards || RunRewards.BoughtPackOffer(run!, RunPack) is not { } offer) { upgrades = upgrades with { Cards = false }; ShowStartPack(); return; }
        var page = new RewardPickPage(offer, run!.Level, run, RunPack, settings.CardPlace);
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards => { run = Runs.GainCards(run!, cards, RunPack, page.Destination); ShowStartPack(); };
        page.Closed += ShowModes;
        Show(page);
    }

    /// <summary>U21 (0.8.4.3): a new run opens with its start pack (<see cref="RunRewards.StartPackOffer"/>: 5 cards, one of them Kind Word), shown like a reward pack with the 3-way destination choice and
    /// no kind choice. The run is saved only once the pack is taken (as a step is saved after its rewards), then the map is shown. The twin of the WPF <c>ShowStartPack</c>.</summary>
    private void ShowStartPack()
    {
        if (RunRewards.StartPackOffer(run!, RunPack) is not { } offer) { StartRun(); return; }
        var page = new RewardPickPage(offer, run!.Level, run, RunPack, settings.CardPlace);
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards =>
        {
            run = Runs.GainCards(run!, cards, RunPack, page.Destination);
            KeepCopyOfPick();
            StartRun();
        };
        page.Closed += ShowModes;
        Show(page);
    }

    private void StartRun()
    {
        bool saved = SaveRun();
        if (!upgrades.IsNothing)
        {
            player = players.Spend(player!, upgrades, run!.Arc, out bool paid);
            upgrades = new();
            if (!paid)
            {
                RogueStore.Delete(player.Name);
                run = null;
                Sketch.Ask(root, "Roguelike", RunBankText.NotPaid, answered: _ => ShowRunStart());
                return;
            }
        }
        if (saved) ShowRunMap();
        else Sketch.Ask(root, "Roguelike", "The new run could not be saved, so it will not be there to continue.", answered: _ => ShowRunMap());
    }

    private bool SaveRun()
    {
        if (run is null || player is null) return false;
        bool saved = RogueStore.Save(player.Name, run);
        player = players.Find(player.Name) ?? player;          // the save may have put gear the run found, or a set it wears, in the player's file
        return saved;
    }

    /// <summary>U40: with the setting "Keep a copy of the run save at every reward pick" on, writes a timestamped COPY of the run as it is after the pick (beside the live save, never over it; the newest
    /// <see cref="RunStore.MaxCopies"/> are kept). Off (the default): does nothing. A copy that cannot be written never stops the run. The twin of the WPF <c>KeepCopyOfPick</c>.</summary>
    private void KeepCopyOfPick()
    {
        if (settings.KeepRunSaveCopyAtEveryRewardPick && run is not null && player is not null) RogueStore.SaveCopy(player.Name, run);
    }

    private void ShowRunMap(BackpackPopup.Tab? backpack = null)
    {
        DisposeSession();
        var page = new RunMapPage(run!, settings.Speed, RunPack, settings.AddWonCardsToDeck, settings.KeepRunSaveCopyAtEveryRewardPick, settings.EquipNewGear) { Save = SaveRun };
        page.NodeChosen += EnterNode;
        page.RunChanged += changed => { run = changed; if (player is not null) player = RunGear.RecordSetWorn(players, player, changed, RunPack, out _); };   // a full school set worn counts the moment it is put on (RunStore.Save records it too). Gear put on, taken off or sold in the backpack: the run keeps it, as it keeps the deck (saved with the next step or the Save tab)
        page.Closed += ShowModes;
        page.DeckEditWanted += ShowRunDeck;
        page.SaveQuitWanted += ShowModes;
        page.EndRunWanted += AbandonRun;
        page.SpeedChosen += speed => Remember(settings with { Speed = speed });
        page.AddWonChosen += on => Remember(settings with { AddWonCardsToDeck = on, LastCardPlace = null });      // P1 note 7: saved with the settings
        page.KeepCopyChosen += on => Remember(settings with { KeepRunSaveCopyAtEveryRewardPick = on });      // U40: saved with the settings
        page.EquipGearChosen += on => Remember(settings with { EquipNewGear = on });      // U38: saved with the settings
        Show(page);
        if (backpack is { } tab) page.OpenBackpack(tab);
    }

    /// <summary>The Deck tab's Edit: the editor over the run's collection, at the run's level. A run with no deck yet starts from a ready-made one.</summary>
    private void ShowRunDeck() => ShowRunDeckFrom(() => ShowRunMap(BackpackPopup.Tab.Deck));

    /// <summary>The deck editor over the run's collection (on <paramref name="over"/> when a run with others asks for its own pack); <paramref name="back"/> shows the page it was opened from (the map's backpack, or the bazaar, U31) once it is closed.</summary>
    private void ShowRunDeckFrom(Action back, ContentPack? over = null, Func<Deck, IReadOnlyDictionary<string, int>>? pool = null)
    {
        var RunPack = over ?? this.RunPack;          // [F3/G7] a run with others plays on the lobby's pack (the host's pools), not the solo one
        var r = run!;
        if (decks is null) OpenDecks();
        // [E7b/U41] Drop any card the merged RunPack no longer knows (a custom spell the pool file removed or re-Pushed without) before the editor resolves cards with the loud pack.Spell
        // (DeckEditor._spells[id]); the vanished card is simply gone, as in a duel. DeckForPack returns null only when the run has no deck yet, so the ready-made fallback still fires then.
        var deck = Runs.DeckForPack(r, RunPack) ?? DeckRules.Ready(RunPack, r.School, DuelFormat.PvE, r.Level).FirstOrDefault() ?? decks!.Chosen(r.School);
        // The worn gear: the deck piece sets the limits, the item cards of the pieces fill the bottom row, and a click on one switches that card out of the deck (or back in): the piece stays on (U11).
        var gear = new DeckGear(() => RunGear.Limits(run!, RunPack), () => RunGear.ItemCardSources(run!, RunPack), (piece, card) => run = RunGear.SwitchItemCard(run!, RunPack, piece, card),
            Clear: () => run = Runs.ClearDeck(run!, RunPack), IsOff: (piece, card) => RunGear.IsItemCardOff(run!, piece, card));
        var editor = new DeckEditor(RunPack, deck, r.Level, pool?.Invoke(deck) ?? Runs.DeckPool(r, deck), made => run = Runs.WithDeck(run!, made), schoolLocked: true, gear: gear, newCards: r.NewCardIds);
        editor.Closed += () => { run = Runs.ClearNewCards(run!); back(); };      // U37: the stars are for what was gained since the editor was last left, so leaving it clears them (saved with the run like every deck change)
        Show(editor);
    }

    private void EnterNode(MapNode node)
    {
        // A fight never starts with an empty deck (P1 note 5): it would be lost on the first turn (out of cards). The map stays and says why.
        if (Runs.WhyNoFight(run!, node, RunPack) is { } why) { Sketch.Ask(root, "Empty deck", why); return; }
        // [N-duel item 1] A fight starts: count this try of the node and save it NOW (before the plan is built, which reads it), so a quit mid-fight leaves the node a new try, with fresh in-duel dice, not the same fight again.
        if (Runs.LeadsToFight(run!, node)) { run = Runs.CountFightTry(run!, node); SaveRun(); }
        if (node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss)
        {
            PlayRunFight(RunDuels.Duel(run!, node, RunPack), node, () => run!, step => AfterStep(node, step));
            return;
        }
        var page = new RunEventPage(run!, node, RunPack, stash: true) { CardPlace = settings.CardPlace, AddWonCardsToDeck = settings.AddWonCardsToDeck, EquipNewGear = settings.EquipNewGear };
        page.PlaceChosen += KeepCardPlace;
        page.FightWanted += (plan, as_) => PlayRunFight(plan, as_, () => page.Run, step => { Show(page); page.FightEnded(step); });
        page.DeckEditWanted += () =>                // U31: the bazaar's Edit deck: the editor works on the page's own run (run is the one before the node) and the bazaar gets the edited run back
        {
            run = page.Run;
            ShowRunDeckFrom(() => { Show(page); page.DeckEdited(run!); });
        };
        page.Finished += step => AfterStep(node, step);
        page.Closed += ShowModes;
        Show(page);
    }

    /// <summary>Plays a fight of a run on the duel screen. When it is over (won, lost, fled or left by the menu) <paramref name="done"/> gets
    /// <see cref="RunEvents.AfterDuel"/>'s step, made from the run <paramref name="current"/> gives and the health the wizard ended with. No backpack in here.</summary>
    private void PlayRunFight(RunDuelPlan plan, MapNode node, Func<RogueRun> current, Action<StepResult> done, Boon? boon = null, ContentPack? pack = null)
    {
        pack ??= RunPack;       // [E9] a run with others plays on the lobby's cards (the same on every computer); a solo run on RunPack. boon: the competitive run's active boon (null = solo, unchanged).
        DisposeSession();
        DuelSession started;
        try { started = DuelSession.Start(pack, RunDuels.Dressed(plan, player)); }
        catch (Exception ex)
        {
            Fail("Could not start the fight.", ex);
            return;
        }
        session = started;
        var screen = duel = new DuelScreen { FleeWords = RunEvents.FleeWords(node) };
        if (DuelClock is { } clock) screen.Clock = clock;
        DuelStep.DuelOver? seen = null;
        bool ended = false;
        void End(DuelStep.DuelOver over)
        {
            if (ended) return;
            ended = true;
            runFlee = null;
            done(RunEvents.AfterDuel(current(), node, over, Runs.EventXp(node), Runs.EnemyXp(pack, plan), over.After.Player.HealthLeft, boon, RunPools.Of(pack)?.LevelUps ?? LevelUps.BuiltIn, over.After.Player.ManaLeft, pack));
        }
        screen.StepBegun += step => { if (step is DuelStep.DuelOver over) seen = over; };
        screen.Ended += End;
        screen.Failed += ex => Fail("The fight hit an unexpected error.", ex);
        screen.SpeedChanged += speed => Remember(settings with { Speed = speed });
        Show(screen);
        runFlee = () =>
        {
            screen.FleeNow();
            if (seen is { } over) End(over);
        };
        screen.Begin(started, settings.Speed);
    }

    /// <summary>A finished step: a lost fight ends the run; else the rewards (a card pick or pack, a pick for each level) are shown one after the other, and only
    /// then is the run saved, so a quit before that loses the step.</summary>
    private void AfterStep(MapNode node, StepResult step)
    {
        if (step.RunOver) { EndRun(cleared: false); return; }
        run = RunBank.Scored(step, node);          // a won fight adds to the run's score (items 10 and 11)
        ShowRewards(RunRewards.For(node, step, RunPack, RunPools.Of(RunPack)?.LevelUps ?? LevelUps.BuiltIn), 0);
    }

    /// <summary>[user 2026-12-22] The place picked for won cards stays for the next page, in every run (<see cref="Settings.LastCardPlace"/>).</summary>
    private void KeepCardPlace(CardDestination place) => Remember(settings with { LastCardPlace = place });

    private void ShowRewards(IReadOnlyList<RewardOffer> offers, int at)
    {
        if (at >= offers.Count) { FinishStep(); return; }
        RewardPickPage? page = null;
        page = new RewardPickPage(offers[at], run!.Level, run, RunPack, settings.CardPlace, () => { run = RunPotion.Drink(run!, RunPack); page!.ShowRun(run); });
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards =>
        {
            run = Runs.GainCards(run!, cards, RunPack, page.Destination);      // U36: the 3-way destination chosen on the page (starts as the "Add won cards to my deck" setting says)
            KeepCopyOfPick();
            ShowRewards(offers, at + 1);
        };
        page.Closed += ShowModes;
        Show(page);
    }

    private void FinishStep()
    {
        if (Runs.IsFloorCleared(run!)) { EndRun(cleared: true); return; }
        if (SaveRun()) ShowRunMap();
        else Sketch.Ask(root, "Roguelike", "The run could not be saved. You can go on, but a quit now will lose the last step.", answered: _ => ShowRunMap());
    }

    /// <summary>The backpack's End Run, already confirmed (U17): the save is deleted and the player goes to the run-start page for a NEW run. An abandon, not a win: no floor is credited
    /// (<see cref="EndRun"/> with <c>cleared: true</c> is the only place that does). A save that cannot be deleted keeps the run open and says so.</summary>
    private void AbandonRun()
    {
        if (player is null) return;
        if (!RogueStore.Delete(player.Name)) { Sketch.Ask(root, "End the run", "The saved run could not be deleted, so the run was not ended."); return; }
        if (run is not null && !Runs.IsBetweenFloors(run)) player = players.Add(player, RunRecord.Of(run, cleared: false, DateTime.UtcNow), out _);      // item 14: an ended run is in the Roguelike stats
        run = null;
        ShowRunStart();
    }

    /// <summary>"Restart run" of the modes page (user 2026-12-18): after one question the saved run is given up as by End Run, and the run-start page opens for a new one.</summary>
    private void RestartRun()
    {
        if (player is null) return;
        RogueStore.TryLoad(player.Name, out var saved, out _);          // one that cannot be read can still be deleted
        Sketch.Ask(root, RunBankText.Restart, RunBankText.RestartQuestion(saved), RunBankText.Restart, "Keep it", answered: yes =>
        {
            if (!yes) return;
            run = saved;
            AbandonRun();
        });
    }

    /// <summary>The run is lost, or its floor cleared; the floors cleared are kept with the player. A lost run's save is deleted. A cleared floor's run is saved at the start of the next floor at once, so
    /// going on and stopping are the same save (user 2026-12-18); after the last floor the run is over.</summary>
    private void EndRun(bool cleared)
    {
        var finished = run!;
        string name = player!.Name;
        if (cleared) player = Unlocks.Cleared(players, player, finished, finished.Arc);
        player = players.Add(player, RunRecord.Of(finished, cleared, DateTime.UtcNow), out _);      // item 14: one record for the Roguelike stats, won or lost
        run = cleared ? Runs.NextFloor(finished) : null;
        bool saved = run is null || SaveRun();
        if (run is null) RogueStore.Delete(name);
        var page = new RunOverPage(finished, cleared, players.Find(name)?.RogueFloorsCleared ?? player.RogueFloorsCleared, player, run, RunPack);
        page.Continued += () => ShowRunMap();
        page.Closed += ShowModes;
        Show(page);
        if (!saved) Sketch.Ask(root, "Roguelike", RunBankText.NextNotSaved);
    }
}
