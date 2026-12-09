using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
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

    /// <summary>The run being played, or null (tests).</summary>
    internal RogueRun? CurrentRun => run;
    internal RunStore Rogue => RogueStore;

    /// <summary>Where a new run's seed comes from: any number, so every run has a map of its own. Tests set it.</summary>
    internal Func<int> NewRunSeed { get; set; } = () => Random.Shared.Next();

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
        var page = new RunStartPage(player.RogueFloorsCleared, lastChoices.PlayerSchool);
        page.Closed += ShowModes;
        page.Started += (school, floor) =>
        {
            run = Runs.New(NewRunSeed(), school, floor, Pack);
            if (SaveRun()) ShowRunMap();
            else Sketch.Ask(root, "Roguelike", "The new run could not be saved, so it will not be there to continue.", answered: _ => ShowRunMap());
        };
        Show(page);
    }

    private bool SaveRun() => run is not null && player is not null && RogueStore.Save(player.Name, run);

    private void ShowRunMap(BackpackPopup.Tab? backpack = null)
    {
        DisposeSession();
        var page = new RunMapPage(run!, settings.Speed, Pack, settings.AddWonCardsToDeck) { Save = SaveRun };
        page.NodeChosen += EnterNode;
        page.RunChanged += changed => { run = changed; if (player is not null) player = RunGear.RecordSetWorn(players, player, changed, Pack, out _); };   // a full school set worn counts the moment it is put on (RunStore.Save records it too). Gear put on, taken off or sold in the backpack: the run keeps it, as it keeps the deck (saved with the next step or the Save tab)
        page.Closed += ShowModes;
        page.DeckEditWanted += ShowRunDeck;
        page.SaveQuitWanted += ShowModes;
        page.SpeedChosen += speed => Remember(settings with { Speed = speed });
        page.AddWonChosen += on => Remember(settings with { AddWonCardsToDeck = on });      // P1 note 7: saved with the settings
        Show(page);
        if (backpack is { } tab) page.OpenBackpack(tab);
    }

    /// <summary>The Deck tab's Edit: the editor over the run's collection, at the run's level. A run with no deck yet starts from a ready-made one.</summary>
    private void ShowRunDeck()
    {
        var r = run!;
        if (decks is null) OpenDecks();
        var deck = r.Deck ?? DeckRules.Ready(Pack, r.School, DuelFormat.PvE, r.Level).FirstOrDefault() ?? decks!.Chosen(r.School);
        // The worn gear: the deck piece sets the limits, the item cards of the pieces fill the bottom row, and a click on one takes its piece off.
        var gear = new DeckGear(() => RunGear.Limits(run!, Pack), () => RunGear.ItemCardSources(run!, Pack), id =>
        {
            var deal = RunGear.Unequip(run!, Pack, id);
            if (deal.Ok) run = deal.Run;
        }, Clear: () => run = Runs.ClearDeck(run!, Pack));
        var editor = new DeckEditor(Pack, deck, r.Level, Runs.DeckPool(r, deck), made => run = Runs.WithDeck(run!, made), schoolLocked: true, gear: gear);
        editor.Closed += () => ShowRunMap(BackpackPopup.Tab.Deck);
        Show(editor);
    }

    private void EnterNode(MapNode node)
    {
        // A fight never starts with an empty deck (P1 note 5): it would be lost on the first turn (out of cards). The map stays and says why.
        if (Runs.WhyNoFight(run!, node, Pack) is { } why) { Sketch.Ask(root, "Empty deck", why); return; }
        if (node.Kind is EventKind.Duel or EventKind.PvPDuel or EventKind.Boss)
        {
            PlayRunFight(RunDuels.Duel(run!, node, Pack), node, () => run!, step => AfterStep(node, step));
            return;
        }
        var page = new RunEventPage(run!, node, Pack) { AddWonCardsToDeck = settings.AddWonCardsToDeck };
        page.FightWanted += (plan, as_) => PlayRunFight(plan, as_, () => page.Run, step => { Show(page); page.FightEnded(step); });
        page.Finished += step => AfterStep(node, step);
        page.Closed += ShowModes;
        Show(page);
    }

    /// <summary>Plays a fight of a run on the duel screen. When it is over (won, lost, fled or left by the menu) <paramref name="done"/> gets
    /// <see cref="RunEvents.AfterDuel"/>'s step, made from the run <paramref name="current"/> gives and the health the wizard ended with. No backpack in here.</summary>
    private void PlayRunFight(RunDuelPlan plan, MapNode node, Func<RogueRun> current, Action<StepResult> done)
    {
        DisposeSession();
        DuelSession started;
        try { started = DuelSession.Start(Pack, plan); }
        catch (Exception ex)
        {
            Fail("Could not start the fight.", ex);
            return;
        }
        session = started;
        started.HoldPicks = started.CanPause;
        var screen = duel = new DuelScreen { FleeWords = "Flee this fight? You keep your wounds, and gain no XP, gold or card.", PlayerGear = RunGear.Worn(current(), Pack).Select(g => g.Look).ToArray() };
        if (DuelClock is { } clock) screen.Clock = clock;
        DuelStep.DuelOver? seen = null;
        bool ended = false;
        void End(DuelStep.DuelOver over)
        {
            if (ended) return;
            ended = true;
            runFlee = null;
            done(RunEvents.AfterDuel(current(), node, over, Runs.EventXp(node), Runs.EnemyXp(Pack, plan), over.After.Player.Health));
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
        run = step.Run;
        ShowRewards(RunRewards.For(node, step, Pack), 0);
    }

    private void ShowRewards(IReadOnlyList<RewardOffer> offers, int at)
    {
        if (at >= offers.Count) { FinishStep(); return; }
        var page = new RewardPickPage(offers[at], run!.Level, run);
        page.Taken += cards =>
        {
            run = Runs.GainCards(run!, cards, Pack, settings.AddWonCardsToDeck);      // the setting "Add won cards to my deck" (P1 note 7)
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

    /// <summary>The run is over: lost, or its floor cleared. Its save is deleted; the floors cleared are kept with the player.</summary>
    private void EndRun(bool cleared)
    {
        var finished = run!;
        string name = player!.Name;
        if (cleared) player = players.SetRogueFloors(player, finished.Arc, out _);
        RogueStore.Delete(name);
        run = null;
        var page = new RunOverPage(finished, cleared, players.Find(name)?.RogueFloorsCleared ?? player.RogueFloorsCleared);
        page.Closed += ShowModes;
        Show(page);
    }
}
