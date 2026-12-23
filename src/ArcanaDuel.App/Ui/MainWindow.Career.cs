using System.IO;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>Career mode: the window goes between the slots, the world, its fights, the bazaar and the deck editor. The rules and the saves are in Play (<see cref="SoloCareer"/>, <see cref="CareerRules"/>).</summary>
internal sealed partial class MainWindow
{
    private CareerStore? _careers;
    private SoloCareer? _career;
    private Action? _careerBet;              // set while a bet is fought: closing the window loses it

    internal CareerStore Careers => _careers ??= new CareerStore(Path.Combine(_folder, "players"));
    internal SoloCareer? Career => _career;

    private void ShowCareers()
    {
        CloseCareer();
        DisposeSession();
        var home = new CareerHome(Careers, _player!.Name, RunPack, _lastChoices.PlayerSchool);
        home.Closed += ShowModes;
        home.Chosen += (slot, school) => OpenCareer(home, slot, school);
        Content = new CareerView(home);
    }

    private void OpenCareer(CareerHome home, int slot, string? school)
    {
        int seed = NewRunSeed();
        var fresh = school is null ? null : Play.Careers.Career.New(Guid.NewGuid(), seed, school, RunPack);
        if (fresh is not null) fresh = fresh with { Wizard = fresh.Wizard with { ManaOff = !_settings.Rules.RunMana, CheatsOff = !_settings.Rules.BossCheats } };
        var (game, why) = SoloCareer.Open(Careers, _player!.Name, slot, RunPack, fresh);
        if (game is null) { home.Note = why ?? ""; return; }
        _career = game;
        game.FightWanted += PlayCareerFight;
        ShowCareerWorld();
    }

    /// <summary>Lets go of the career that is played; it is written down.</summary>
    private void CloseCareer()
    {
        _careerBet = null;
        _career?.Dispose();
        _career = null;
    }

    private CareerScreen ShowCareerWorld()
    {
        DisposeSession();
        var page = new CareerScreen(_career!, _settings.Speed, _settings.EquipNewGear);
        page.LeaveWanted += ShowCareers;
        page.DeckWanted += ShowCareerDeck;
        page.ShopWanted += ShowCareerShop;
        page.SpeedChosen += speed => Remember(_settings with { Speed = speed });
        page.EquipGearChosen += on => Remember(_settings with { EquipNewGear = on });
        Content = page;
        return page;
    }

    private void ShowCareerDeck()
    {
        var game = _career!;
        _run = game.Mine.Wizard;
        ShowRunDeckFrom(() =>
        {
            game.Change(game.Mine with { Wizard = _run! });
            _run = null;
            ShowCareerWorld();
        }, game.Pack, deck => CareerSpells.Pool(game.Mine, game.Pack, deck));
    }

    private void ShowCareerShop(BazaarPlace place)
    {
        var game = _career!;
        var page = new RunEventPage(game.Mine, game.Pack, place) { EquipNewGear = _settings.EquipNewGear };
        void Back()
        {
            game.Change(game.Mine with { Wizard = page.Run, Rerolls = page.Rerolls });
            ShowCareerWorld();
        }
        page.Finished += _ => Back();
        page.Closed += Back;
        Content = page;
    }

    /// <summary>A fight on the duel screen; when it is over the world shows what it gave.</summary>
    private void PlayCareerFight(CareerFight fight)
    {
        var game = _career!;
        DisposeSession();
        DuelSession session;
        try { session = DuelSession.Start(game.Pack, RunDuels.Dressed(fight.Duel, _player)); }
        catch (Exception ex) { Fail("Could not start the fight.", ex); return; }
        _session = session;
        bool bet = fight.Kind == CareerFightKind.Bet, ended = false;
        var duel = _duel = new DuelScreen { FleeWords = bet ? CareerWords.FleeBet : CareerWords.FleeFight };
        DuelStep.DuelOver? seen = null;
        CareerResult Settle(DuelStep.DuelOver over)
        {
            (ended, _runFlee, _careerBet) = (true, null, null);
            return game.Ended(CareerDuels.IsWon(over), over.After.Player.HealthLeft, over.After.Player.ManaLeft);
        }
        void End(DuelStep.DuelOver over)
        {
            if (ended || !ReferenceEquals(_career, game)) return;
            var result = Settle(over);
            ShowCareerWorld().World.Finished(result, fight);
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
        if (bet) _careerBet = () => { if (!ended) { ended = true; game.Ended(false, null, null); } };
        Content = duel;
        duel.Begin(session, _settings.Speed);
    }
}
