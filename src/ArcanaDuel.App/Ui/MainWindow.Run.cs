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
        var page = new RunStartPage(_player.RogueFloorsCleared, _lastChoices.PlayerSchool);
        page.Closed += ShowModes;
        page.Started += (school, floor) =>
        {
            _run = Runs.New(NewRunSeed(), school, floor, Pack);
            if (!SaveRun()) Sketch.Ask(this, "Roguelike", "The new run could not be saved, so it will not be there to continue.");
            ShowRunMap();
        };
        Content = page;
    }

    private bool SaveRun() => _run is not null && _player is not null && RogueStore.Save(_player.Name, _run);

    private void ShowRunMap(BackpackPopup.Tab? backpack = null)
    {
        DisposeSession();
        var page = new RunMapPage(_run!, _settings.Speed, Pack, _settings.AddWonCardsToDeck) { Save = SaveRun };
        page.NodeChosen += EnterNode;
        page.RunChanged += run => { _run = run; if (_player is not null) _player = RunGear.RecordSetWorn(_players, _player, run, Pack, out _); };   // a full school set worn counts the moment it is put on (RunStore.Save records it too). Gear put on, taken off or sold in the backpack: the run keeps it, as it keeps the deck (saved with the next step or the Save tab)
        page.Closed += ShowModes;
        page.DeckEditWanted += ShowRunDeck;
        page.SaveQuitWanted += ShowModes;
        page.SpeedChosen += speed => Remember(_settings with { Speed = speed });
        page.AddWonChosen += on => Remember(_settings with { AddWonCardsToDeck = on });      // P1 note 7: saved with the settings
        Content = page;
        if (backpack is { } tab) page.OpenBackpack(tab);
    }

    /// <summary>The Deck tab's Edit: the editor over the run's collection, at the run's level. A run with no deck yet starts from a ready-made one.</summary>
    private void ShowRunDeck()
    {
        var run = _run!;
        var deck = run.Deck ?? DeckRules.Ready(Pack, run.School, DuelFormat.PvE, run.Level).FirstOrDefault() ?? _decks!.Chosen(run.School);
        // The worn gear: the deck piece sets the limits, the item cards of the pieces fill the bottom row, and a click on one takes its piece off.
        var gear = new DeckGear(() => RunGear.Limits(_run!, Pack), () => RunGear.ItemCardSources(_run!, Pack), id =>
        {
            var deal = RunGear.Unequip(_run!, Pack, id);
            if (deal.Ok) _run = deal.Run;
        }, Clear: () => _run = Runs.ClearDeck(_run!, Pack));
        var editor = new DeckEditor(Pack, deck, run.Level, Runs.DeckPool(run, deck), made => _run = Runs.WithDeck(_run!, made), schoolLocked: true, gear: gear);
        editor.Closed += () => ShowRunMap(BackpackPopup.Tab.Deck);
        Content = editor;
    }

    private void EnterNode(MapNode node)
    {
        // A fight never starts with an empty deck (P1 note 5): it would be lost on the first turn (out of cards). The map stays and says why.
        if (Runs.WhyNoFight(_run!, node, Pack) is { } why) { Sketch.Ask(this, "Empty deck", why); return; }
        if (node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss)
        {
            PlayRunFight(RunDuels.Duel(_run!, node, Pack), node, () => _run!, step => AfterStep(node, step));
            return;
        }
        var page = new RunEventPage(_run!, node, Pack) { AddWonCardsToDeck = _settings.AddWonCardsToDeck };
        page.FightWanted += (plan, as_) => PlayRunFight(plan, as_, () => page.Run, step => { Content = page; page.FightEnded(step); });
        page.Finished += step => AfterStep(node, step);
        page.Closed += ShowModes;
        Content = page;
    }

    /// <summary>Plays a fight of a run on the duel screen. When it is over (won, lost, fled or left by the menu) <paramref name="done"/> gets
    /// <see cref="RunEvents.AfterDuel"/>'s step, made from the run <paramref name="run"/> gives and the health the wizard ended with. No backpack in here.</summary>
    private void PlayRunFight(RunDuelPlan plan, MapNode node, Func<Run> run, Action<StepResult> done)
    {
        DisposeSession();
        DuelSession session;
        try { session = DuelSession.Start(Pack, plan); }
        catch (Exception ex)
        {
            Fail("Could not start the fight.", ex);
            return;
        }
        _session = session;
        session.HoldPicks = session.CanPause;
        var duel = _duel = new DuelScreen { FleeWords = "Flee this fight? You keep your wounds, and gain no XP, gold or card.", PlayerGear = RunGear.Worn(run(), Pack).Select(g => g.Look).ToArray() };
        DuelStep.DuelOver? seen = null;
        bool ended = false;
        void End(DuelStep.DuelOver over)
        {
            if (ended) return;
            ended = true;
            _runFlee = null;
            var step = RunEvents.AfterDuel(run(), node, over, Runs.EventXp(node), Runs.EnemyXp(Pack, plan), over.After.Player.Health);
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
        _run = step.Run;
        ShowRewards(RunRewards.For(node, step, Pack), 0);
    }

    private void ShowRewards(IReadOnlyList<RewardOffer> offers, int at)
    {
        if (at >= offers.Count) { FinishStep(); return; }
        var page = new RewardPickPage(offers[at], _run!.Level, _run);
        page.Taken += cards =>
        {
            _run = Runs.GainCards(_run!, cards, Pack, _settings.AddWonCardsToDeck);      // the setting "Add won cards to my deck" (P1 note 7)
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

    /// <summary>The run is over: lost, or its floor cleared. Its save is deleted; the floors cleared are kept with the player.</summary>
    private void EndRun(bool cleared)
    {
        var run = _run!;
        string name = _player!.Name;
        if (cleared) _player = _players.SetRogueFloors(_player, run.Arc, out _);
        RogueStore.Delete(name);
        _run = null;
        var page = new RunOverPage(run, cleared, _players.Find(name)?.RogueFloorsCleared ?? _player.RogueFloorsCleared);
        page.Closed += ShowModes;
        Content = page;
    }
}
