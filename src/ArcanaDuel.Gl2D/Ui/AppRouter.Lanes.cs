using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Monster Lanes (user, 2026-12-29): the page to choose, the match, and back.</summary>
public sealed partial class AppRouter
{
    private ContentPack? lanePack;
    private ContentPack LanePackNow => lanePack ??= LanePack.Make(Pack);
    private string laneFile = "";
    private LaneNumbers? laneOwn;
    /// <summary>A test's own file in place of <see cref="LaneNumbers.DefaultPath"/>.</summary>
    internal string? LaneFileForTest { private get; set; }

    /// <summary>The player's own numbers from the website (<see cref="LaneNumbers"/>) for a match on this computer. In a lobby everybody has the game's own.</summary>
    private void TakeLaneNumbers()
    {
        string text = "";
        string? path = LaneFileForTest ?? (folder == GlAppPaths.Folder ? LaneNumbers.DefaultPath : null);        // tests with their own folder never read the player's file
        if (lobby is null && path is not null)
            try { if (File.Exists(path)) text = File.ReadAllText(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { GlAppPaths.LogError("monster-duels.json", ex); }
        if (text == laneFile) return;
        (laneFile, laneOwn, lanePack) = (text, text.Length > 0 ? LaneNumbers.Parse(text, Pack) : null, null);
        LaneNumbers.Use(laneOwn);
        if (text.Length > 0 && (laneOwn is null || laneOwn.Left.Count > 0))
            GlAppPaths.LogError("monster-duels.json", new InvalidDataException(laneOwn is null ? "It could not be read; the game's own numbers count." : string.Join(" ", laneOwn.Left)));
    }

    /// <summary>What the page says about them.</summary>
    private string LaneOwnWords => laneFile.Length == 0 ? "" : laneOwn is null ? "your file can not be read" : $"{laneOwn.Monsters.Count + laneOwn.Minions.Count} changed by you" + (laneOwn.Left.Count > 0 ? $", {laneOwn.Left.Count} left out" : "");

    internal void ShowLanes()
    {
        DisposeSession();
        TakeLaneNumbers();
        FindMonsters();
        var setup = new LaneSetup(LanePackNow, MyLaneDeck, settings.LaneDifficulty) { OwnNumbers = LaneOwnWords, Place = Art.Places.For(NewRunSeed()), Owns = OwnsMonster, Kept = MyLaneDecks, Teams = settings.LaneTeams, Saved = settings.LaneSaved };
        var page = new LaneSetupPage(setup);
        setup.Closed += ShowModes;
        setup.Changed += () => Remember(WithLaneDeck(setup.Deck) with { LaneDifficulty = setup.Difficulty, LaneTeams = setup.Teams, LaneSaved = setup.Saved });
        setup.SettingsWanted += () => OpenSettings(OptionPages.GameTab);
        setup.FightWanted += () => StartLanes(setup.Deck, setup.Difficulty, setup.Place, setup.Teams, setup.Saved);
        Show(page);
    }

    /// <summary>The monsters this player may play.</summary>
    internal bool OwnsMonster(string id)
    {
        if (player is { } who && Unlocks.IsAllOpen(who)) return true;
        if (monsters is null || !ReferenceEquals(monstersOf, player))
        {
            (monstersOf, monsters) = (player, new HashSet<string>(LaneDeck.Starter().Monsters));
            if (player is not null) monsters.UnionWith(Unlocks.Owned(player));
        }
        return monsters.Contains(id);
    }
    private Player? monstersOf;
    private HashSet<string>? monsters;

    private bool AllOpen => player is { } who && Unlocks.IsAllOpen(who);
    private LaneDeck? MyLaneDeck => (AllOpen ? settings.LaneDeckOpen ?? settings.LaneDeck : settings.LaneDeck)?.With(OwnsMonster);
    /// <summary>A deck made with everything unlocked is kept beside the player's own.</summary>
    private Settings WithLaneDeck(LaneDeck deck) => settings.WithLaneDeck(deck, AllOpen);
    /// <summary>The decks of all wizards. With everything unlocked, one that has none of that kind yet shows the player's own.</summary>
    private Dictionary<string, LaneDeck> MyLaneDecks
    {
        get
        {
            var all = settings.LaneDecksOf(false).ToDictionary(d => d.Key, d => d.Value.With(OwnsMonster));
            if (AllOpen) foreach (var (school, deck) in settings.LaneDecksOf(true)) all[school] = deck;
            return all;
        }
    }

    /// <summary>What was beaten in older careers counts too.</summary>
    private void FindMonsters()
    {
        if (player is null) return;
        player = players.Find(player.Name) ?? player;
        player = CareerGear.RecordFound(players, player, Careers);
    }

    private void StartLanes(LaneDeck mine, Difficulty difficulty, Place place, bool teams, bool saved)
    {
        int seed = NewRunSeed();
        var others = teams ? LaneDeck.RandomTeams(LanePackNow, seed) : [mine, LaneDeck.Random(LanePackNow, unchecked(seed * 31 + 5))];
        others[0] = teams ? mine.ForTeam() : mine;
        var match = new LanePage(LanePackNow, others, difficulty, seed, place, saved) { Speed = settings.LaneSpeed };
        match.SpeedPicked += speed => Remember(settings with { LaneSpeed = speed });
        match.AgainWanted += () => StartLanes(mine, difficulty, match.Next, teams, saved);
        match.DeckWanted += ShowLanes;
        match.Left += ShowModes;
        match.SettingsWanted += () => OpenSettings(OptionPages.GameTab);
        Show(new LaneMatchPage(match));
    }

    // ---- with friends (user, 2026-12-29) ----

    private LaneLobbyScreen MakeLaneLobbyPage(Lobby of)
    {
        FindMonsters();
        var page = new LaneLobbyScreen(of, MyLaneDeck);
        page.DeckWanted += () => ShowLaneDeck(of);
        page.StartWanted += () =>
        {
            if (of is not HostLobby host) return;
            if (host.StartLanes(Art.Places.For(NewRunSeed()).Id) is { } why) page.Refused(why);
            else TakeLobbyEvents();
        };
        return page;
    }

    /// <summary>My deck over the lobby. The lobby goes on meanwhile; a match that starts is shown at once.</summary>
    private void ShowLaneDeck(Lobby of)
    {
        if (!of.IsHost) of.SetReady(false);       // so nothing starts while they look at their deck
        var setup = new LaneSetup(LanePackNow, MyLaneDeck, settings.LaneDifficulty) { ForLobby = true, Place = Art.Places.For(NewRunSeed()), Owns = OwnsMonster, Kept = MyLaneDecks, Teams = of.State.LaneTeams, Saved = of.State.LaneSaved };
        void Back()
        {
            if (lobby != of) return;
            if (of.State.Step == LobbyStep.Lanes) MakeLobbyPage(of);        // with the deck as it is now
            ShowLobby();
        }
        setup.Closed += Back;
        setup.FightWanted += Back;
        setup.Changed += () => Remember(WithLaneDeck(setup.Deck));
        setup.SettingsWanted += () => OpenSettings(OptionPages.GameTab);
        Show(new LaneSetupPage(setup));
    }

    private void OnLanes(LobbyEvent e)
    {
        if (lobby is not { } of) return;
        var now = (current as LaneMatchPage)?.Lanes;
        switch (e)
        {
            case LobbyEvent.LanesBegan b:
                wasAway = null;
                var match = new LanePage(of.LaneCardsPack, b.Follow, b.Start, b.Side);
                match.PlayWanted += of.PlayLane;
                match.GiveUpWanted += of.GiveUpLanes;
                match.SpeedPicked += of.PickLaneSpeed;
                match.SettingsWanted += () => OpenSettings(OptionPages.GameTab);
                match.Left += () =>
                {
                    if (lobby != of) return;
                    of.LeaveLanes();
                    if (of.State.Step == LobbyStep.Lanes) MakeLobbyPage(of);        // the deck may have been changed when the match began
                    ShowLobby();
                };
                Show(new LaneMatchPage(match));
                break;
            case LobbyEvent.LanesWait w when now is { IsOnline: true }: now.Hear(w.Away); break;
            case LobbyEvent.LanesOver o when now is { IsOnline: true }: now.EndNow(o.Why); break;
        }
    }
}
