using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Career mode: the window goes between the slots, the world, its fights, the bazaar and the deck editor. The rules and the saves are in Play (<see cref="SoloCareer"/>, <see cref="CareerRules"/>).</summary>
public sealed partial class AppRouter
{
    private CareerStore? careerStore;
    private SlotCareer? career;
    private CareerScreen? careerPage;
    private (Task<(GuestCareer? Game, string? WhyNot)> Task, CancellationTokenSource Cancel, OthersPage Page)? careerJoin;
    private Action? careerBet;              // set while a bet is fought: closing the window loses it

    internal CareerStore Careers => careerStore ??= new CareerStore(Path.Combine(folder, "players"));
    internal SlotCareer? Career => career;

    private void ShowCareers() => ShowCareers("");

    private void ShowCareers(string note)
    {
        CloseCareer();
        DisposeSession();
        player = CareerGear.RecordFound(players, player!, Careers);          // the gear found there is for duels too
        var home = new CareerHome(Careers, player!.Name, RunPack, lastChoices.PlayerSchool) { Note = note };
        home.Closed += ShowModes;
        home.Chosen += (slot, school) => OpenCareer(home, slot, school);
        home.InviteWanted += slot =>
        {
            var dress = home.Slots.First(s => s.Number == slot).Career is { } own ? CareerDress.Of(player, own.School) : null;
            var (game, why) = HostCareer.Open(Careers, player!.Name, slot, RunPack, RoguePoolBytes, HostPort, dress);
            if (game is null) { home.Note = why ?? ""; return; }
            PlayCareer(game);
            careerPage!.World.ShowFriends();
        };
        home.JoinWanted += slot => ShowCareerJoin(slot);
        Show(new CareerHomePage(home));
    }

    private void OpenCareer(CareerHome home, int slot, string? school)
    {
        int seed = NewRunSeed();
        var fresh = school is null ? null : Play.Careers.Career.New(Guid.NewGuid(), seed, school, RunPack);
        if (fresh is not null) fresh = fresh with { Wizard = fresh.Wizard with { ManaOff = !settings.Rules.RunMana, CheatsOff = !settings.Rules.BossCheats } };
        var (game, why) = SoloCareer.Open(Careers, player!.Name, slot, RunPack, fresh);
        if (game is null) { home.Note = why ?? ""; return; }
        PlayCareer(game);
    }

    /// <summary>A career begins to be played: alone, with friends in it, or as a guest at a friend's.</summary>
    private void PlayCareer(SlotCareer game)
    {
        career = game;
        game.Badge = player is null ? null : Badges.Worn(player)?.Name;
        game.FightWanted += PlayCareerFight;
        game.SpeedSaid += said => duel?.HearSpeed(said);
        if (game is GuestCareer guest)
        {
            guest.Left += ShowCareers;
            guest.FightBroken += () => ShowCareerWorld();
            guest.Settled += (result, fight) =>
            {
                run = null;
                ShowCareerWorld().World.Finished(result, fight);
            };
        }
        ShowCareerWorld();
    }

    /// <summary>What came from friends; also while a fight, the bazaar or the deck is shown.</summary>
    internal void PumpCareer()
    {
        career?.Pump();
        FinishCareerJoin();
    }

    private void ShowCareerJoin(int slot)
    {
        if (Careers.Load(player!.Name, slot).Career is not { } own) return;
        var page = new OthersPage(player.Name, settings.LastAddress, career: CareerWords.Goes(own));
        page.Closed += () => { careerJoin?.Cancel.Cancel(); ShowCareers(); };
        page.JoinWanted += address =>
        {
            if (careerJoin is not null) return;
            Remember(settings with { LastAddress = address });
            page.SetBusy(true);
            var cancel = new CancellationTokenSource();
            careerJoin = (GuestCareer.Join(Careers, player.Name, slot, RunPack, RoguePoolBytes, address, CareerDress.Of(player, own.School), cancel.Token), cancel, page);
        };
        Show(page);
    }

    /// <summary>The join runs on the network's thread; its answer is taken up here.</summary>
    private void FinishCareerJoin()
    {
        if (careerJoin is not { Task.IsCompleted: true } join) return;
        careerJoin = null;
        using var cancel = join.Cancel;
        var page = join.Page;
        try
        {
            var (game, why) = join.Task.GetAwaiter().GetResult();
            if (game is null) { page.ShowProblem(why); return; }
            if (cancel.IsCancellationRequested || !ReferenceEquals(current, page)) { game.Dispose(); return; }
            if (game.Further is not { } further) { PlayCareer(game); return; }
            Sketch.Ask(root, "Further than you", further, "Go in", "Stay home", answered: yes =>
            {
                if (yes) { PlayCareer(game); return; }
                game.Dispose();
                page.ShowProblem("You stayed home.");
            });
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            GlAppPaths.LogError(folder, "joining a career", ex);
            page.ShowProblem("Joining did not work. Try again.");
        }
    }

    /// <summary>Lets go of the career that is played; it is written down.</summary>
    private void CloseCareer()
    {
        (careerBet, careerPage) = (null, null);
        if (career is not null) run = null;       // the deck editor may have been open: a career wizard is no roguelike run
        career?.Dispose();
        career = null;
    }

    private CareerScreen ShowCareerWorld()
    {
        DisposeSession();
        var page = careerPage = new CareerScreen(career!, settings.Speed, settings.EquipNewGear);
        page.LeaveWanted += ShowCareers;
        page.MainMenuWanted += GoToMenu;
        page.QuitWanted += () => { QuitRequested = true; Quit?.Invoke(); };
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
        game.Busy = true;
        var book = new CareerDeck(game);
        book.Closed += () => ShowCareerWorld();
        book.PageWanted += door => ShowCareerWorld().Open(door);
        Show(new CareerDeckPage(book));
    }

    private void ShowCareerShop(BazaarPlace place)
    {
        var game = career!;
        game.Busy = true;
        var page = new RunEventPage(game.Mine, game.Pack, place) { EquipNewGear = settings.EquipNewGear, EscapeLeaves = true };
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
        try { started = game.Session ?? DuelSession.Start(game.Pack, RunDuels.Dressed(fight.Duel, player)); }
        catch (Exception ex) { Fail("Could not start the fight.", ex); return; }
        session = started;
        bool bet = fight.Kind == CareerFightKind.Bet, ended = false;
        var screen = duel = new DuelScreen { FleeWords = bet ? CareerWords.FleeBet : started.OthersHere ? CareerWords.FleeParty : CareerWords.FleeFight };
        DuelStep.DuelOver? seen = null;
        CareerResult Settle(DuelStep.DuelOver over)
        {
            (ended, runFlee, careerBet) = (true, null, null);
            return game.Ended(CareerDuels.IsWon(over), over.After.Player.HealthLeft, over.After.Player.ManaLeft, over is { Fled: false, Counts: true });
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
        screen.VoteWith(game);
    }
}
