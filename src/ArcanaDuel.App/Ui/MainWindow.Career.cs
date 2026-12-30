using System.IO;
using System.Threading;
using System.Windows.Threading;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>Career mode: the window goes between the slots, the world, its fights, the bazaar and the deck editor. The rules and the saves are in Play (<see cref="SoloCareer"/>, <see cref="CareerRules"/>).</summary>
internal sealed partial class MainWindow
{
    private CareerStore? _careers;
    private SlotCareer? _career;
    private CareerScreen? _careerPage;
    private DispatcherTimer? _careerClock;  // takes what comes from friends
    private Action? _careerBet;              // set while a bet is fought: closing the window loses it

    internal CareerStore Careers => _careers ??= new CareerStore(Path.Combine(_folder, "players"));
    internal SlotCareer? Career => _career;

    private void ShowCareers() => ShowCareers("");

    private void ShowCareers(string note)
    {
        CloseCareer();
        DisposeSession();
        _player = CareerGear.RecordFound(_players, _player!, Careers);          // the gear found there is for duels too
        var home = new CareerHome(Careers, _player!.Name, RunPack, _lastChoices.PlayerSchool) { Note = note };
        home.Closed += ShowModes;
        home.Chosen += (slot, school) => OpenCareer(home, slot, school);
        home.InviteWanted += slot =>
        {
            var dress = home.Slots.First(s => s.Number == slot).Career is { } own ? CareerDress.Of(_player, own.School) : null;
            var (game, why) = HostCareer.Open(Careers, _player!.Name, slot, RunPack, RoguePoolBytes, HostPort, dress);
            if (game is null) { home.Note = why ?? ""; return; }
            PlayCareer(game);
            _careerPage!.World.ShowFriends();
        };
        home.JoinWanted += slot => ShowCareerJoin(slot);
        Content = new CareerView(home);
    }

    private void OpenCareer(CareerHome home, int slot, string? school)
    {
        int seed = NewRunSeed();
        var fresh = school is null ? null : Play.Careers.Career.New(Guid.NewGuid(), seed, school, RunPack);
        if (fresh is not null) fresh = fresh with { Wizard = fresh.Wizard with { ManaOff = !_settings.Rules.RunMana, CheatsOff = !_settings.Rules.BossCheats } };
        var (game, why) = SoloCareer.Open(Careers, _player!.Name, slot, RunPack, fresh);
        if (game is null) { home.Note = why ?? ""; return; }
        PlayCareer(game);
    }

    /// <summary>A career begins to be played: alone, with friends in it, or as a guest at a friend's.</summary>
    private void PlayCareer(SlotCareer game)
    {
        _career = game;
        game.Badge = _player is null ? null : Badges.Worn(_player)?.Name;
        game.FightWanted += PlayCareerFight;
        game.SpeedSaid += said => _duel?.HearSpeed(said);
        if (game is GuestCareer guest)
        {
            guest.Left += ShowCareers;
            guest.FightBroken += () => ShowCareerWorld();
            guest.Settled += (result, fight) =>
            {
                _run = null;
                ShowCareerWorld().World.Finished(result, fight);
            };
        }
        ShowCareerWorld();
        if (game is SoloCareer and not HostCareer) return;
        _careerClock ??= new DispatcherTimer(TimeSpan.FromMilliseconds(30), DispatcherPriority.Normal, (_, _) => PumpCareer(), Dispatcher);
        _careerClock.Start();
    }

    /// <summary>What came from friends; also while a fight, the bazaar or the deck is shown.</summary>
    internal void PumpCareer() => _career?.Pump();

    private void ShowCareerJoin(int slot)
    {
        if (Careers.Load(_player!.Name, slot).Career is not { } own) return;
        var page = new OthersPage(_player.Name, _settings.LastAddress, career: CareerWords.Goes(own));
        CancellationTokenSource? joining = null;
        page.Closed += () => { joining?.Cancel(); ShowCareers(); };
        page.JoinWanted += async address =>
        {
            Remember(_settings with { LastAddress = address });
            page.SetBusy(true);
            using var cancel = joining = new CancellationTokenSource();
            try
            {
                var (game, why) = await GuestCareer.Join(Careers, _player.Name, slot, RunPack, RoguePoolBytes, address, CareerDress.Of(_player, own.School), cancel.Token);
                if (game is null) { page.ShowProblem(why); return; }
                if (cancel.IsCancellationRequested || !ReferenceEquals(Content, page)) { game.Dispose(); return; }
                if (game.Further is { } further && !Sketch.Ask(this, "Further than you", further, "Go in", "Stay home")) { game.Dispose(); page.ShowProblem("You stayed home."); return; }
                PlayCareer(game);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                AppPaths.LogError("joining a career", ex);
                page.ShowProblem("Joining did not work. Try again.");
            }
            finally { joining = null; }
        };
        Content = page;
    }

    /// <summary>Lets go of the career that is played; it is written down.</summary>
    private void CloseCareer()
    {
        (_careerBet, _careerPage) = (null, null);
        _careerClock?.Stop();
        if (_career is not null) _run = null;       // the deck editor may have been open: a career wizard is no roguelike run
        _career?.Dispose();
        _career = null;
    }

    private CareerScreen ShowCareerWorld()
    {
        DisposeSession();
        var page = _careerPage = new CareerScreen(_career!, _settings.Speed, _settings.EquipNewGear);
        page.LeaveWanted += ShowCareers;
        page.MainMenuWanted += GoToMenu;
        page.QuitWanted += Close;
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
        game.Busy = true;
        var book = new CareerDeck(game);
        book.Closed += () => ShowCareerWorld();
        book.PageWanted += door => ShowCareerWorld().Open(door);
        Content = new CareerDeckPage(book);
    }

    private void ShowCareerShop(BazaarPlace place)
    {
        var game = _career!;
        game.Busy = true;
        var page = new RunEventPage(game.Mine, game.Pack, place) { EquipNewGear = _settings.EquipNewGear };
        void Back()
        {
            game.Change(game.Mine with { Wizard = page.Run, Rerolls = page.Rerolls });
            ShowCareerWorld();
        }
        page.Finished += _ => Back();
        page.Closed += Back;
        PageParts.EscapeLeaves(page);
        Content = page;
    }

    /// <summary>A fight on the duel screen; when it is over the world shows what it gave.</summary>
    private void PlayCareerFight(CareerFight fight)
    {
        var game = _career!;
        DisposeSession();
        DuelSession session;
        try { session = game.Session ?? DuelSession.Start(game.Pack, RunDuels.Dressed(fight.Duel, _player)); }
        catch (Exception ex) { Fail("Could not start the fight.", ex); return; }
        _session = session;
        bool bet = fight.Kind == CareerFightKind.Bet, ended = false;
        var duel = _duel = new DuelScreen { FleeWords = bet ? CareerWords.FleeBet : session.OthersHere ? CareerWords.FleeParty : CareerWords.FleeFight };
        DuelStep.DuelOver? seen = null;
        CareerResult Settle(DuelStep.DuelOver over)
        {
            (ended, _runFlee, _careerBet) = (true, null, null);
            return game.Ended(CareerDuels.IsWon(over), over.After.Player.HealthLeft, over.After.Player.ManaLeft, over is { Fled: false, Counts: true });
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
        duel.VoteWith(game);
    }
}
