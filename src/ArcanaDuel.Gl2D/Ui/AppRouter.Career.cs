using System;
using System.IO;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Career mode: the window goes between the slots, the world, its fights, the bazaar and the deck editor. The rules and the saves are in Play (<see cref="SoloCareer"/>, <see cref="CareerRules"/>).</summary>
public sealed partial class AppRouter
{
    private CareerStore? careerStore;
    private SoloCareer? career;
    private Action? careerBet;              // set while a bet is fought: closing the window loses it

    internal CareerStore Careers => careerStore ??= new CareerStore(Path.Combine(folder, "players"));
    internal SoloCareer? Career => career;

    private void ShowCareers()
    {
        CloseCareer();
        DisposeSession();
        var home = new CareerHome(Careers, player!.Name, RunPack, lastChoices.PlayerSchool);
        home.Closed += ShowModes;
        home.Chosen += (slot, school) => OpenCareer(home, slot, school);
        Show(new CareerHomePage(home));
    }

    private void OpenCareer(CareerHome home, int slot, string? school)
    {
        int seed = NewRunSeed();
        var fresh = school is null ? null : Play.Careers.Career.New(Guid.NewGuid(), seed, school, RunPack);
        if (fresh is not null) fresh = fresh with { Wizard = fresh.Wizard with { ManaOff = !settings.Rules.RunMana, CheatsOff = !settings.Rules.BossCheats } };
        var (game, why) = SoloCareer.Open(Careers, player!.Name, slot, RunPack, fresh);
        if (game is null) { home.Note = why ?? ""; return; }
        career = game;
        game.FightWanted += PlayCareerFight;
        ShowCareerWorld();
    }

    /// <summary>Lets go of the career that is played; it is written down.</summary>
    private void CloseCareer()
    {
        careerBet = null;
        career?.Dispose();
        career = null;
    }

    private CareerScreen ShowCareerWorld()
    {
        DisposeSession();
        var page = new CareerScreen(career!, settings.Speed, settings.EquipNewGear);
        page.LeaveWanted += ShowCareers;
        page.DeckWanted += ShowCareerDeck;
        page.ShopWanted += ShowCareerShop;
        page.SpeedChosen += speed => Remember(settings with { Speed = speed });
        page.EquipGearChosen += on => Remember(settings with { EquipNewGear = on });
        Show(page);
        return page;
    }

    private void ShowCareerDeck()
    {
        var game = career!;
        run = game.Mine.Wizard;
        ShowRunDeckFrom(() =>
        {
            game.Change(game.Mine with { Wizard = run! });
            run = null;
            ShowCareerWorld();
        }, game.Pack, deck => CareerSpells.Pool(game.Mine, game.Pack, deck));
    }

    private void ShowCareerShop(BazaarPlace place)
    {
        var game = career!;
        var page = new RunEventPage(game.Mine, game.Pack, place) { EquipNewGear = settings.EquipNewGear };
        void Back()
        {
            game.Change(game.Mine with { Wizard = page.Run, Rerolls = page.Rerolls });
            ShowCareerWorld();
        }
        page.Finished += _ => Back();
        page.Closed += Back;
        Show(page);
    }

    /// <summary>A fight on the duel screen; when it is over the world shows what it gave.</summary>
    private void PlayCareerFight(CareerFight fight)
    {
        var game = career!;
        DisposeSession();
        DuelSession started;
        try { started = DuelSession.Start(game.Pack, RunDuels.Dressed(fight.Duel, player)); }
        catch (Exception ex) { Fail("Could not start the fight.", ex); return; }
        session = started;
        bool bet = fight.Kind == CareerFightKind.Bet, ended = false;
        var screen = duel = new DuelScreen { FleeWords = bet ? CareerWords.FleeBet : CareerWords.FleeFight };
        DuelStep.DuelOver? seen = null;
        CareerResult Settle(DuelStep.DuelOver over)
        {
            (ended, runFlee, careerBet) = (true, null, null);
            return game.Ended(CareerDuels.IsWon(over), over.After.Player.HealthLeft, over.After.Player.ManaLeft);
        }
        void End(DuelStep.DuelOver over)
        {
            if (ended || !ReferenceEquals(career, game)) return;
            var result = Settle(over);
            ShowCareerWorld().World.Finished(result, fight);
        }
        screen.StepBegun += step => { if (step is DuelStep.DuelOver over) seen = over; };
        screen.Ended += End;
        screen.Failed += ex => Fail("The fight hit an unexpected error.", ex);
        screen.SpeedChanged += speed => Remember(settings with { Speed = speed });
        runFlee = () =>
        {
            screen.FleeNow();
            if (seen is { } over) End(over);
        };
        if (bet) careerBet = () => { if (!ended) { ended = true; game.Ended(false, null, null); } };
        if (DuelClock is { } clock) screen.Clock = clock;
        Show(screen);
        screen.Begin(started, settings.Speed);
    }
}
