using System.IO;
using System.Windows;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>The roguelike run (0.8.4.2, C5): the window routes between the run's pages and plays its fights. Every change to the run is made by Play
/// (<see cref="Runs"/>, <see cref="RunEvents"/>, <see cref="Bazaar"/>, <see cref="RunRewards"/>, <see cref="RunStore"/>); the window only carries the run from page to page
/// and saves it after a step is finished.</summary>
internal sealed partial class MainWindow
{
    private RunStore? _rogue;
    private Run? _run;                              // the run as it stands between steps (what the save holds, plus a finished step's rewards on their way)
    private Action? _runFlee;                       // set while a fight of a run is on the screen: leaving it by the menu flees it

    private RunStore RogueStore => _rogue ??= new RunStore(Path.Combine(_folder, "players"));

    /// <summary>The run being played, or null (tests).</summary>
    internal Run? CurrentRun => _run;
    internal RunStore Rogue => RogueStore;

    /// <summary>Where a new run's seed comes from: any number, so every run has a map of its own. Tests set it.</summary>
    internal Func<int> NewRunSeed { get; set; } = () => Random.Shared.Next();

    private ContentPack? _soloPack;         // [E7c] the built-in pack re-leveled from the live pool file's lanes (last good read), or null when there is no file
    private ContentPack? _runPack;          // _soloPack with the pool file's gear and pools applied (last good read), or null when there is no file
    private long _runPackStamp;             // the write time (ticks) of the file the last read was made from
    private bool _packsFromDefault;         // [F1a] _soloPack/_runPack were built from the embedded default pool (no Documents file), not from a file

    /// <summary>
    /// [E7c/U43] The pack SOLO screens use (the duel setup, decks, boss fights, offline tournaments, the roguelike): the built-in pack with every pooled card's level box and PvP level
    /// re-read LIVE from the roguelike pool file's lanes (<see cref="SampleContent.PackWithLanes"/>), re-read only when the file's write time changes. ONLINE screens keep <see cref="Pack"/>
    /// (the embedded levels) so every computer agrees and the GameStamp does not move. A broken or absent file keeps the last good read (or the plain pack). Only the real game reads the
    /// global file; a test's own folder means no file, so SoloPack is the plain pack and the developer's Documents is never touched.
    /// </summary>
    internal ContentPack SoloPack { get { EnsureRunPacks(); return _soloPack ?? Pack; } }

    /// <summary>A pool file a TEST points the solo and run packs at, in place of the global <see cref="RunPools.DefaultPath"/>. When set, the real-folder gate is bypassed and this path
    /// is read instead, so a test exercises the live-read/stamp machinery against its OWN temp file and never touches the developer's Documents. Null in the real game (the only reader
    /// then is the real folder).</summary>
    internal string? PoolFileForTest { private get; set; }

    /// <summary>
    /// The content pack the run's pages use: <see cref="SoloPack"/> (the live solo levels) with the roguelike pool file's edited/custom gear and pools applied on top
    /// (<see cref="RunPools.Apply"/>), re-read only when the file's write time changes. A broken or absent file keeps the last good read (or the plain pack) and logs one line. Only the
    /// real game reads the global file; a test's own folder means no file, so the run plays on the plain pack and never touches the developer's Documents.
    /// </summary>
    internal ContentPack RunPack { get { EnsureRunPacks(); return _runPack ?? Pack; } }

    /// <summary>Reads the roguelike pool file at most once per write-time change and rebuilds both <see cref="SoloPack"/> (live card levels) and <see cref="RunPack"/> (those levels plus the
    /// file's gear and pools). No file clears both to null (the getters then return <see cref="Pack"/>); a broken file keeps the last good read and logs one line; a test's own folder reads
    /// nothing. Cheap when nothing changed: a stamp compare.</summary>
    private void EnsureRunPacks()
    {
        string? path = PoolFileForTest;
        if (path is null)
        {
            if (_folder != AppPaths.Folder) return;     // tests with their own folder: never read the global pools file; _soloPack/_runPack stay null, so the getters return Pack
            path = RunPools.DefaultPath;
        }
        try
        {
            if (!File.Exists(path)) { _runPackStamp = 0; UseDefaultPool(); return; }
            long stamp = File.GetLastWriteTimeUtc(path).Ticks;
            if (_soloPack is null || stamp != _runPackStamp)
            {
                _runPackStamp = stamp;
                if (RunPools.Load(path) is { } pools)
                {
                    _soloPack = SampleContent.PackWithLanes(pools.CardLanes());
                    _runPack = RunPools.Apply(_soloPack, pools);
                    _packsFromDefault = false;
                }
                else
                {
                    AppPaths.LogError("roguelike-pools.json could not be read; keeping the last pools.", new InvalidOperationException(path));
                    if (_soloPack is null) UseDefaultPool();    // [F1a] a broken file with no last good read falls to the default, not the plain pack
                }
            }
        }
        catch (Exception ex) { AppPaths.LogError("roguelike-pools.json", ex); }
    }

    /// <summary>[F1a] Builds <see cref="SoloPack"/> and <see cref="RunPack"/> from the embedded website pool (<see cref="SampleContent.DefaultRoguePoolBytes"/>), exactly as a file's pools would be, once
    /// (the flag stops a rebuild on every read). If the default itself can not be parsed the packs stay null, so the getters return the plain <see cref="Pack"/>.</summary>
    private void UseDefaultPool()
    {
        if (_packsFromDefault) return;
        if (RunPools.Parse(System.Text.Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes)) is { } pools)
        {
            _soloPack = SampleContent.PackWithLanes(pools.CardLanes());
            _runPack = RunPools.Apply(_soloPack, pools);
            _packsFromDefault = true;
        }
        else { _soloPack = null; _runPack = null; }
    }

    /// <summary>[F1/W2] The host's pool file as raw bytes, for <see cref="HostLobby.StartRoguelike"/> to pass on to every computer: the same file EnsureRunPacks would read (the test seam, else the real folder's <see cref="RunPools.DefaultPath"/>),
    /// else the embedded default (<see cref="SampleContent.DefaultRoguePoolBytes"/>), exactly as solo. A file that is missing, unreadable or not a pool file falls to the default, so an online run
    /// always has a pool. A test's own folder reads nothing but the default; the developer's Documents is never touched. Null only if even the default fails.</summary>
    internal byte[]? RoguePoolBytes
    {
        get
        {
            string? path = PoolFileForTest;
            if (path is null && _folder == AppPaths.Folder) path = RunPools.DefaultPath;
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
        string name = _player!.Name;
        if (!RogueStore.Exists(name)) { ShowRunStart(); return; }
        if (RogueStore.TryLoad(name, out var run, out string? problem))
        {
            _run = run;
            ShowRunMap();
            return;
        }
        if (Sketch.Ask(this, "Saved run", $"{problem}\n\nDelete it and start a new run?", "Delete it", "Keep it") && RogueStore.Delete(name)) ShowRunStart();
        else ShowModes();
    }

    private void ShowRunStart()
    {
        _player = _players.Find(_player!.Name) ?? _player;
        var page = new RunStartPage(Unlocks.FloorsOpened(_player), _lastChoices.PlayerSchool, _player.RunPoints, _player.StashGold);
        page.Closed += ShowModes;
        page.Started += (school, floor) =>
        {
            if (!Unlocks.Floors(_player!).Contains(floor)) { ShowRunStart(); return; }       // "Unlock everything" went off over this page
            int seed = NewRunSeed();            // [V11] taken once: the same seed makes the map and, for Random, the school (never the clock)
            string actualSchool = school == RunStartPage.RandomChoice ? Runs.RandomSchool(seed) : school;
            _upgrades = page.Upgrades;
            var fresh = Runs.New(seed, actualSchool, floor, RunPack);
            _run = fresh with { Gold = fresh.Gold + _upgrades.Gold, CheatsOff = !_settings.Rules.BossCheats, ManaOff = !_settings.Rules.RunMana };     // [task 5.5] the run keeps what it starts with
            ShowStartGear();
        };
        Content = page;
    }

    /// <summary>[items 10 and 11] What the new run was asked to start with; paid when the run is saved for the first time (<see cref="StartRun"/>), so leaving before that costs nothing.</summary>
    private RunUpgrades _upgrades = new();

    /// <summary>The starting gear, when it was bought: a pick of one, worn at once. Then the extra pack.</summary>
    private void ShowStartGear()
    {
        var pieces = _upgrades.Gear ? RunBank.GearPieces(_run!, RunPack) : Array.Empty<string>();
        if (pieces.Count == 0) { _upgrades = _upgrades with { Gear = false }; ShowBoughtPack(); return; }       // a pack with no gear: nothing to give, nothing to pay
        var page = new StartGearPage(_run!, pieces, RunPack);
        page.Taken += id => { _run = RunBank.WearStartGear(_run!, RunPack, id); ShowBoughtPack(); };
        page.Closed += ShowModes;
        Content = page;
    }

    /// <summary>The extra card pack, when it was bought. Then the start pack every run has.</summary>
    private void ShowBoughtPack()
    {
        if (!_upgrades.Cards || RunRewards.BoughtPackOffer(_run!, RunPack) is not { } offer) { _upgrades = _upgrades with { Cards = false }; ShowStartPack(); return; }
        var page = new RewardPickPage(offer, _run!.Level, _run, RunPack, _settings.CardPlace);
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards => { _run = Runs.GainCards(_run!, cards, RunPack, page.Destination); ShowStartPack(); };
        page.Closed += ShowModes;
        Content = page;
    }

    /// <summary>U21 (0.8.4.3): a new run opens with its start pack (<see cref="RunRewards.StartPackOffer"/>: 5 cards, one of them Kind Word), shown like a reward pack with the 3-way destination choice and
    /// no kind choice. The run is saved only once the pack is taken (as a step is saved after its rewards), then the map is shown.</summary>
    private void ShowStartPack()
    {
        if (RunRewards.StartPackOffer(_run!, RunPack) is not { } offer) { StartRun(); return; }
        var page = new RewardPickPage(offer, _run!.Level, _run, RunPack, _settings.CardPlace);
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards =>
        {
            _run = Runs.GainCards(_run!, cards, RunPack, page.Destination);
            KeepCopyOfPick();
            StartRun();
        };
        page.Closed += ShowModes;
        Content = page;
    }

    private void StartRun()
    {
        bool saved = SaveRun();
        if (!_upgrades.IsNothing)
        {
            _player = _players.Spend(_player!, _upgrades, _run!.Arc, out bool paid);
            _upgrades = new();
            if (!paid)
            {
                RogueStore.Delete(_player.Name);
                _run = null;
                Sketch.Ask(this, "Roguelike", RunBankText.NotPaid);
                ShowRunStart();
                return;
            }
        }
        if (!saved) Sketch.Ask(this, "Roguelike", "The new run could not be saved, so it will not be there to continue.");
        ShowRunMap();
    }

    private bool SaveRun()
    {
        if (_run is null || _player is null) return false;
        bool saved = RogueStore.Save(_player.Name, _run);
        _player = _players.Find(_player.Name) ?? _player;          // the save may have put gear the run found, or a set it wears, in the player's file
        return saved;
    }

    /// <summary>U40: with the setting "Keep a copy of the run save at every reward pick" on, writes a timestamped COPY of the run as it is after the pick (beside the live save, never over it; the newest
    /// <see cref="RunStore.MaxCopies"/> are kept). Off (the default): does nothing. A copy that cannot be written never stops the run: it is only for looking at a lost pick afterwards.</summary>
    private void KeepCopyOfPick()
    {
        if (_settings.KeepRunSaveCopyAtEveryRewardPick && _run is not null && _player is not null) RogueStore.SaveCopy(_player.Name, _run);
    }

    private void ShowRunMap(BackpackPopup.Tab? backpack = null)
    {
        DisposeSession();
        var page = new RunMapPage(_run!, _settings.Speed, RunPack, _settings.AddWonCardsToDeck, _settings.KeepRunSaveCopyAtEveryRewardPick, _settings.EquipNewGear) { Save = SaveRun };
        page.NodeChosen += EnterNode;
        page.RunChanged += run => { _run = run; if (_player is not null) _player = RunGear.RecordSetWorn(_players, _player, run, RunPack, out _); };   // a full school set worn counts the moment it is put on (RunStore.Save records it too). Gear put on, taken off or sold in the backpack: the run keeps it, as it keeps the deck (saved with the next step or the Save tab)
        page.Closed += ShowModes;
        page.DeckEditWanted += ShowRunDeck;
        page.SaveQuitWanted += ShowModes;
        page.EndRunWanted += AbandonRun;
        page.SpeedChosen += speed => Remember(_settings with { Speed = speed });
        page.AddWonChosen += on => Remember(_settings with { AddWonCardsToDeck = on, LastCardPlace = null });      // P1 note 7: saved with the settings
        page.KeepCopyChosen += on => Remember(_settings with { KeepRunSaveCopyAtEveryRewardPick = on });      // U40: saved with the settings
        page.EquipGearChosen += on => Remember(_settings with { EquipNewGear = on });      // U38: saved with the settings
        Content = page;
        if (backpack is { } tab) page.OpenBackpack(tab);
    }

    /// <summary>The Deck tab's Edit: the editor over the run's collection, at the run's level. A run with no deck yet starts from a ready-made one.</summary>
    private void ShowRunDeck() => ShowRunDeckFrom(() => ShowRunMap(BackpackPopup.Tab.Deck));

    /// <summary>The deck editor over the run's collection; <paramref name="back"/> shows the page it was opened from (the map's backpack, or the bazaar, U31) once it is closed.</summary>
    private void ShowRunDeckFrom(Action back, ContentPack? deckPack = null, Func<Deck, IReadOnlyDictionary<string, int>>? pool = null)
    {
        var run = _run!;
        var rp = deckPack ?? RunPack;          // [F3/G7] a party run edits on the run's own pack (the host's pools), a solo run on RunPack
        // [E7b/U41] Drop any card the merged RunPack no longer knows (a custom spell the pool file removed or re-Pushed without) before the editor resolves cards with the loud pack.Spell
        // (DeckEditor._spells[id]); the vanished card is simply gone, as in a duel. DeckForPack returns null only when the run has no deck yet, so the ready-made fallback still fires then.
        var deck = Runs.DeckForPack(run, rp) ?? DeckRules.Ready(rp, run.School, DuelFormat.PvE, run.Level).FirstOrDefault() ?? _decks!.Chosen(run.School);
        // The worn gear: the deck piece sets the limits, the item cards of the pieces fill the bottom row, and a click on one switches that card out of the deck (or back in): the piece stays on (U11).
        var gear = new DeckGear(() => RunGear.Limits(_run!, rp), () => RunGear.ItemCardSources(_run!, rp), (piece, card) => _run = RunGear.SwitchItemCard(_run!, rp, piece, card),
            Clear: () => _run = Runs.ClearDeck(_run!, rp), IsOff: (piece, card) => RunGear.IsItemCardOff(_run!, piece, card));
        var editor = new DeckEditor(rp, deck, run.Level, pool?.Invoke(deck) ?? Runs.DeckPool(run, deck), made => _run = Runs.WithDeck(_run!, made), schoolLocked: true, gear: gear, newCards: run.NewCardIds);
        editor.Closed += () => { _run = Runs.ClearNewCards(_run!); back(); };      // U37: the stars are for what was gained since the editor was last left, so leaving it clears them (saved with the run like every deck change)
        Content = editor;
    }

    private void EnterNode(MapNode node)
    {
        // A fight never starts with an empty deck (P1 note 5): it would be lost on the first turn (out of cards). The map stays and says why.
        if (Runs.WhyNoFight(_run!, node, RunPack) is { } why) { Sketch.Ask(this, "Empty deck", why); return; }
        // [N-duel item 1] A fight starts: count this try of the node and save it NOW (before the plan is built, which reads it), so a quit mid-fight leaves the node a new try, with fresh in-duel dice, not the same fight again.
        if (Runs.LeadsToFight(_run!, node)) { _run = Runs.CountFightTry(_run!, node); SaveRun(); }
        if (node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss)
        {
            PlayRunFight(RunDuels.Duel(_run!, node, RunPack), node, () => _run!, step => AfterStep(node, step));
            return;
        }
        var page = new RunEventPage(_run!, node, RunPack, stash: true) { CardPlace = _settings.CardPlace, AddWonCardsToDeck = _settings.AddWonCardsToDeck, EquipNewGear = _settings.EquipNewGear };
        page.PlaceChosen += KeepCardPlace;
        page.FightWanted += (plan, as_) => PlayRunFight(plan, as_, () => page.Run, step => { Content = page; page.FightEnded(step); });
        page.DeckEditWanted += () =>                // U31: the bazaar's Edit deck: the editor works on the page's own run (_run is the one before the node) and the bazaar gets the edited run back
        {
            _run = page.Run;
            ShowRunDeckFrom(() => { Content = page; page.DeckEdited(_run!); });
        };
        page.Finished += step => AfterStep(node, step);
        page.Closed += ShowModes;
        Content = page;
    }

    /// <summary>Plays a fight of a run on the duel screen. When it is over (won, lost, fled or left by the menu) <paramref name="done"/> gets
    /// <see cref="RunEvents.AfterDuel"/>'s step, made from the run <paramref name="run"/> gives and the health the wizard ended with. No backpack in here.</summary>
    private void PlayRunFight(RunDuelPlan plan, MapNode node, Func<Run> run, Action<StepResult> done, Boon? boon = null, ContentPack? pack = null)
    {
        pack ??= RunPack;       // [E9] a run with others plays on the lobby's cards (the same on every computer); a solo run on RunPack. boon: the competitive run's active boon (null = solo, unchanged).
        DisposeSession();
        DuelSession session;
        try { session = DuelSession.Start(pack, RunDuels.Dressed(plan, _player)); }
        catch (Exception ex)
        {
            Fail("Could not start the fight.", ex);
            return;
        }
        _session = session;
        var duel = _duel = new DuelScreen { FleeWords = RunEvents.FleeWords(node) };
        DuelStep.DuelOver? seen = null;
        bool ended = false;
        void End(DuelStep.DuelOver over)
        {
            if (ended) return;
            ended = true;
            _runFlee = null;
            var step = RunEvents.AfterDuel(run(), node, over, Runs.EventXp(node), Runs.EnemyXp(pack, plan), over.After.Player.HealthLeft, boon, RunPools.Of(pack)?.LevelUps ?? LevelUps.BuiltIn, over.After.Player.ManaLeft, pack);
            done(step);
        }
        duel.StepBegun += step => { if (step is DuelStep.DuelOver over) seen = over; };
        duel.Ended += End;
        duel.Failed += ex => Fail("The fight hit an unexpected error.", ex);
        duel.SpeedChanged += speed => Remember(_settings with { Speed = speed });
        _runFlee = () =>
        {
            duel.FleeNow();
            if (seen is { } over) End(over);
        };
        Content = duel;
        duel.Begin(session, _settings.Speed);
    }

    /// <summary>A finished step: a lost fight ends the run; else the rewards (a card pick or pack, a pick for each level) are shown one after the other, and only
    /// then is the run saved, so a quit before that loses the step.</summary>
    private void AfterStep(MapNode node, StepResult step)
    {
        if (step.RunOver) { EndRun(cleared: false); return; }
        _run = RunBank.Scored(step, node);          // a won fight adds to the run's score (items 10 and 11)
        ShowRewards(RunRewards.For(node, step, RunPack, RunPools.Of(RunPack)?.LevelUps ?? LevelUps.BuiltIn), 0);
    }

    /// <summary>[user 2026-12-22] The place picked for won cards stays for the next page, in every run (<see cref="Settings.LastCardPlace"/>).</summary>
    private void KeepCardPlace(CardDestination place) => Remember(_settings with { LastCardPlace = place });

    private void ShowRewards(IReadOnlyList<RewardOffer> offers, int at)
    {
        if (at >= offers.Count) { FinishStep(); return; }
        RewardPickPage? page = null;
        page = new RewardPickPage(offers[at], _run!.Level, _run, RunPack, _settings.CardPlace, () => { _run = RunPotion.Drink(_run!, RunPack); page!.ShowRun(_run); });
        page.PlaceChosen += KeepCardPlace;
        page.Taken += cards =>
        {
            _run = Runs.GainCards(_run!, cards, RunPack, page.Destination);      // U36: the 3-way destination chosen on the page (starts as the "Add won cards to my deck" setting says)
            KeepCopyOfPick();
            ShowRewards(offers, at + 1);
        };
        page.Closed += ShowModes;
        Content = page;
    }

    private void FinishStep()
    {
        if (Runs.IsFloorCleared(_run!)) { EndRun(cleared: true); return; }
        if (!SaveRun()) Sketch.Ask(this, "Roguelike", "The run could not be saved. You can go on, but a quit now will lose the last step.");
        ShowRunMap();
    }

    /// <summary>The backpack's End Run, already confirmed (U17): the save is deleted and the player goes to the run-start page for a NEW run. An abandon, not a win: no floor is credited
    /// (<see cref="EndRun"/> with <c>cleared: true</c> is the only place that does). A save that cannot be deleted keeps the run open and says so.</summary>
    private void AbandonRun()
    {
        if (_player is null) return;
        if (!RogueStore.Delete(_player.Name)) { Sketch.Ask(this, "End the run", "The saved run could not be deleted, so the run was not ended."); return; }
        if (_run is not null && !Runs.IsBetweenFloors(_run)) _player = _players.Add(_player, RunRecord.Of(_run, cleared: false, DateTime.UtcNow), out _);      // item 14: an ended run is in the Roguelike stats
        _run = null;
        ShowRunStart();
    }

    /// <summary>"Restart run" of the modes page (user 2026-12-18): after one question the saved run is given up as by End Run, and the run-start page opens for a new one.</summary>
    private void RestartRun()
    {
        if (_player is null) return;
        RogueStore.TryLoad(_player.Name, out var saved, out _);         // one that cannot be read can still be deleted
        if (!Sketch.Ask(this, RunBankText.Restart, RunBankText.RestartQuestion(saved), RunBankText.Restart, "Keep it")) return;
        _run = saved;
        AbandonRun();
    }

    /// <summary>The run is lost, or its floor cleared; the floors cleared are kept with the player. A lost run's save is deleted. A cleared floor's run is saved at the start of the next floor at once, so
    /// going on and stopping are the same save (user 2026-12-18); after the last floor the run is over.</summary>
    private void EndRun(bool cleared)
    {
        var run = _run!;
        string name = _player!.Name;
        if (cleared) _player = Unlocks.Cleared(_players, _player, run, run.Arc);
        _player = _players.Add(_player, RunRecord.Of(run, cleared, DateTime.UtcNow), out _);      // item 14: one record for the Roguelike stats, won or lost
        _run = cleared ? Runs.NextFloor(run) : null;
        bool saved = _run is null || SaveRun();
        if (_run is null) RogueStore.Delete(name);
        var page = new RunOverPage(run, cleared, _players.Find(name)?.RogueFloorsCleared ?? _player.RogueFloorsCleared, _player, _run, RunPack);
        page.Continued += () => ShowRunMap();
        page.Closed += ShowModes;
        Content = page;
        if (!saved) Sketch.Ask(this, "Roguelike", RunBankText.NextNotSaved);
    }
}
