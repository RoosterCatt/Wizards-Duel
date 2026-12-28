using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A tournament, alone or with others. Before it starts: the rules (the host's to set), the wizards you enter with, and who is in it. Then: how everybody stands and the duels of
/// every round. The host starts each round. It only shows the <see cref="Lobby"/> and passes clicks on. The Gl2D twin of the WPF <c>TournamentScreen</c>, with the same surface
/// (<see cref="DraftWanted"/>, <see cref="DraftDeck"/>, <see cref="DraftOpened"/>, <see cref="DraftPicks"/>, <see cref="Schools"/>).
/// <para>Where the toolkit has no twin of what WPF uses: the packs of a draft are drawn by the private <see cref="PackTile"/> (the pack art of the draft page is another
/// file's; the router may swap it in) and the pack counter is the private <see cref="CountPick"/>; names are cut with dots by <see cref="LobbyPage.Trimmed"/>; the right-hand
/// names of a match sit at the right of their cell instead of being right-aligned text; the page grows on a wide window through a <see cref="ScaleBox"/> round what scrolls;
/// Enter is the default board; the automation ids are gone.</para>
/// </summary>
public sealed class TournamentScreen : LobbyPage
{
    private readonly Lobby _lobby;
    private readonly HostLobby? _host;
    private readonly DeckBook? _decks;
    private readonly string?[] _schools = new string?[TournamentRules.ManyLives];

    private readonly Grid _body = new();
    // One ScrollViewer kept across refreshes, so the host's scroll position survives a lobby change (user, 0.8.4.1, item 5); only its content is swapped. A fresh
    // ScrollViewer for each refresh snapped back to the top. (The WPF twin keeps one ScrollViewer the same way.)
    private readonly ScrollViewer _scroll = new();
    private readonly TextBlock _hint = PageParts.Text("", 16);
    private readonly ActionButton _go;
    private readonly ActionButton _end;

    /// <param name="schools">The schools of the wizards the player entered with last time; null = random.</param>
    public TournamentScreen(Lobby lobby, IReadOnlyList<string?> schools, Func<IReadOnlyList<LocalAddress>>? findAddresses = null, DeckBook? decks = null)
    {
        Background = LookPage.Of(PageGrounds.Tournament);
        _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
        _host = lobby as HostLobby;
        _decks = decks;
        for (int i = 0; i < _schools.Length && i < schools.Count; i++) _schools[i] = Palette.IsMainSchool(schools[i]) ? schools[i] : null;

        if (NewLook.On)
        {
            (_go, _end) = (new ActionButton(""), new ActionButton(""));
            Layers(lobby, findAddresses);
            Refresh();
            return;
        }
        _go = PageParts.Button("", Go, primary: true);
        _go.FontSize = 18;
        _go.Padding = new Thickness(26, 9, 26, 10);
        _end = PageParts.Button("End the tournament", () => _host?.EndTournament());
        _end.Margin = new Thickness(0, 0, 14, 0);
        _end.VerticalAlignment = VerticalAlignment.Center;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.Margin = new Thickness(16, 0, 0, 0);
        _hint.MaxWidth = 460;

        foreach (var height in new[] { GridLength.Auto, GridLength.Star(), GridLength.Auto })
            Body.RowDefinitions.Add(new RowDefinition(height));
        string title = _host is { IsAlone: true } ? "Tournament" : _host is not null ? "Your tournament" : $"{_lobby.State.People.First(p => p.IsHost).Name}'s tournament";
        Body.Children.Add(Head(title, lobby, findAddresses));
        Grid.SetRow(_body, 1);
        Body.Children.Add(_body);
        _body.Children.Add(_scroll);        // added once; Show swaps what it holds
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { _end, _go, _hint } };
        var bar = BarOf(row, new Thickness(16, 10, 16, 12));
        Grid.SetRow(bar, 2);
        Body.Children.Add(bar);
        Refresh();
    }

    /// <summary>Enter is the default board of the page.</summary>
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _go.IsEnabled && _go.Visibility == Visibility.Visible) { Go(); e.Handled = true; }
        else base.OnKeyDown(e);
    }

    /// <summary>The schools of the player's wizards as they are picked now.</summary>
    internal IReadOnlyList<string?> Schools => _schools.ToArray();

    internal string HintText => _hint.Text;

    /// <summary>How far the page is scrolled down now (for tests: the host's scroll must survive a lobby change, 0.8.4.1 item 5).</summary>
    internal double ScrollOffset => _scroll.VerticalOffset;

    /// <summary>The Start / Ready / Next round board, and the End board.</summary>
    internal ActionButton GoButton => Boards.GetValueOrDefault("TournamentGo") ?? _go;
    internal ActionButton EndButton => Boards.GetValueOrDefault("EndTournament") ?? _end;

    /// <summary>Everything the page shows now, as words (for tests).</summary>
    internal IReadOnlyList<string> PageWords => NewLook.On ? SaidNow : Words(_body).ToArray();

    private static IEnumerable<string> Words(Element e)
    {
        if (e is TextBlock t) yield return t.Text;
        if (e is Trimmed tr) yield return tr.Shown;
        if (e is PickButton p) yield return p.Text;
        if (e is ActionButton a) yield return a.Text;
        foreach (var c in e.VisualChildren)
            foreach (var w in Words(c)) yield return w;
    }

    /// <summary>Every element the page shows now (for tests).</summary>
    internal IEnumerable<Element> Shown => Walk(NewLook.On ? LaidNow : _body);

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    /// <summary>The player wants their packs of a draft.</summary>
    public event Action? DraftWanted;

    /// <summary>The deck the player built in the draft, given by the window.</summary>
    internal Deck? DraftDeck { get; set; }
    /// <summary>The packs the player picked, when everybody picks (user, 2026-12-05). Kept by the window.</summary>
    internal List<PackKind> DraftPicks { get; set; } = new();
    /// <summary>The player has opened their packs: the picks can not change any more.</summary>
    internal bool DraftOpened { get; set; }

    /// <summary>The player's packs as pictures; while they pick, the empty places and the kinds to pick from.</summary>
    private Element PacksRow(DraftRules draft, bool picking, int level)
    {
        var all = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        const double scale = 0.62;
        var mine = new WrapPanel();
        var kinds = picking ? (IReadOnlyList<PackKind>)DraftPicks : draft.KindsFor(DraftPicks.Count == draft.Packs ? DraftPicks : null);
        for (int i = 0; i < draft.Packs; i++)
        {
            if (i < kinds.Count)
            {
                var art = new PackTile(kinds[i], scale, _lobby.Cards, level) { Margin = new Thickness(0, 0, 6, 6) };
                if (picking)
                {
                    int at = i;
                    art.Clicked += () => Unpick(at);
                }
                mine.Children.Add(art);
            }
            else
            {
                var number = PageParts.Text($"{i + 1}", 18, "#8fb3a8", bold: true);
                number.HorizontalAlignment = HorizontalAlignment.Center;
                number.VerticalAlignment = VerticalAlignment.Center;
                mine.Children.Add(new Border
                {
                    Width = PackTile.PackWidth * scale, Height = PackTile.PackHeight * scale, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(5),
                    BorderBrush = GlTheme.Brush("#8fb3a8"), BorderThickness = new Thickness(1.6), Background = GlTheme.Brush("#1d3a3a"), Child = number,
                });
            }
        }
        all.Children.Add(PageParts.Text(picking ? $"Your packs: {DraftPicks.Count} of {draft.Packs} picked. Click one to put it back." : "Your packs", 15, Palette.Paper, 3, bold: true));
        all.Children.Add(mine);
        if (!picking) return all;

        all.Children.Add(PageParts.Text($"Click a pack of {Draft.CardsInPack} cards to take it:", 15, Palette.Paper, 3, bold: true));
        var choices = new WrapPanel();
        foreach (var kind in draft.Kinds)
        {
            var art = new PackTile(kind, scale, _lobby.Cards, level) { Margin = new Thickness(0, 0, 6, 6) };
            var taken = kind;
            art.Clicked += () => Take(taken);
            choices.Children.Add(art);
        }
        all.Children.Add(choices);
        return all;

        void Take(PackKind kind)
        {
            if (DraftPicks.Count >= draft.Packs) return;
            DraftPicks.Add(kind);
            TakeDecks();
            Refresh();
        }
        void Unpick(int at)
        {
            if (at >= DraftPicks.Count) return;
            DraftPicks.RemoveAt(at);
            TakeDecks();
            Refresh();
        }
    }

    public override void TakeDecks() =>
        _lobby.PickWizards(_lobby.State.Tournament?.Draft is not null
            ? new[] { new WizardChoice(DraftDeck?.School, DraftDeck) { Packs = _lobby.State.Tournament?.Draft is { PlayersPick: true } ? DraftPicks.ToArray() : null } }
            : _schools.Select(s => new WizardChoice(s, s is null ? null : _decks?.Chosen(s))).ToArray());

    private void Go()
    {
        var state = _lobby.State;
        string? why = null;
        if (_host is null) _lobby.SetReady(!_lobby.Me.Ready);
        else if (state.Standing is null) why = _host.StartTournament();
        else if (state.Standing.IsOver) _host.EndTournament();
        else why = _host.NextRound();
        if (why is not null) PageParts.Say(_hint, why);
        if (NewLook.On && why is not null && _shown is { Tournament: { } rules }) LayTournament(_shown, rules, why);
    }

    private void SetRules(DuelFormat? format = null, int? size = null, Difficulty? difficulty = null, int? level = null)
    {
        var s = _lobby.State;
        _host?.SetRules(format ?? s.Format, size is { } n ? n / 2 : s.SideSize, difficulty ?? s.Difficulty, level);
    }

    // ---- what changes ----

    public override void Refresh() => Show(_lobby.State);

    /// <summary>Shows a tournament that was never fought.</summary>
    internal void ShowForPicture(TournamentState standing) => Show(_lobby.State with { Standing = standing });

    /// <summary>The same, with the duels that can be watched (item 10: a finished one shows "finished" and no Watch board).</summary>
    internal void ShowForPicture(TournamentState standing, IReadOnlyList<LiveDuel> live) => Show(_lobby.State with { Standing = standing, Live = live });

    private static ScaleBox Grown(Element content) => new((_, room) => Math.Clamp((room.Width + 12) / 1280.0, 1.0, 1.3)) { Child = content };

    /// <summary>[new look] The page as it was drawn: laid out in <see cref="TournamentPages"/>, for both versions.</summary>
    /// <param name="said">What the last click came to, instead of the hint.</param>
    private void LayTournament(LobbyState state, TournamentRules rules, string? said = null)
    {
        _shown = state;
        string hostName = state.People.FirstOrDefault(p => p.IsHost)?.Name ?? "the host";
        string? why = null, go;
        if (_host is null)
        {
            bool ready = _lobby.Me.Ready;
            go = state.Standing is { IsOver: false } ? null : ready ? "I am not ready" : "I am ready";
            _hint.Text = state.IsTournamentOn ? $"{Mine(state)}Waiting for {(state.WhyNotNextRound() is null ? $"{hostName} to start the next round" : "the round to end")}."
                : ready ? $"Waiting for {hostName} to start." : "Say when you are ready.";
        }
        else if (state.Standing is null)
        {
            why = state.WhyNotStart();
            go = "Start the tournament";
            _hint.Text = why ?? (_host.IsAlone ? "" : "Everybody is ready.");
        }
        else if (state.Standing.IsOver) (go, _hint.Text) = ("New tournament", "");
        else
        {
            why = state.WhyNotNextRound();
            go = $"Start round {state.Standing.Round + 1}";
            _hint.Text = why ?? Mine(state);
        }
        if (said is not null) _hint.Text = said;
        if (state.Standing is null && rules.Draft is { } draft)
        {
            if (draft.PlayersPick && state.DraftStartUtc is null) DraftPicks.RemoveAll(k => !draft.Kinds.Contains(k));
            if (DraftPicks.Count > draft.Packs) DraftPicks.RemoveRange(draft.Packs, DraftPicks.Count - draft.Packs);
        }
        _go.Text = go ?? "";
        _go.Visibility = go is null ? Visibility.Collapsed : Visibility.Visible;
        _go.SetReason(why);
        void Picked() { TakeDecks(); Refresh(); }
        string title = _host is { IsAlone: true } ? "Tournament" : _host is not null ? "Your tournament" : $"{hostName}'s tournament";
        TournamentPages.View View() => new(_lobby, state, TopOf(title, _lobby), state.Standing is { } t ? MyTeam(t) : null, go, Go, why, _hint.Text,
            _host is not null && state.IsTournamentOn ? () => _host.EndTournament() : null, state.People.Any(p => p.InDuel) ? "Somebody is in a duel now." : null)
        {
            Pack = PackOf, Schools = _schools, School = (i, school) => { _schools[i] = school; TakeDecks(); Refresh(); },
            Deck = i => _decks is null ? null : DeckFace.Of(_schools[i] is { } s ? _decks.Chosen(s) : null, "A random one", _decks.Problem(_schools[i], state.Format, state.Level), DeckPage.Size, () => WantDecks(_schools[i] ?? Palette.SchoolOrder[0])),
            Duel = (format, size, difficulty, level) => SetRules(format, size, difficulty, level), NewDraft = () => DefaultDraft(state.Level),
            Players = SoloCount(state), Teams = rules.TeamSize > 1 ? TeamCount(state, rules.TeamSize) : 0, Picks = DraftPicks, DraftDeck = DraftDeck, OpenPacks = () => DraftWanted?.Invoke(), Scrolled = _scrolled,
            TakePack = kind => { if (DraftPicks.Count >= rules.Draft!.Packs) return; DraftPicks.Add(kind); Picked(); },
            PutBack = at => { if (at >= DraftPicks.Count) return; DraftPicks.RemoveAt(at); Picked(); },
        };
        Lay(p => { if (state.Standing is { } standing) TournamentPages.Standings(p, View(), standing); else TournamentPages.Before(p, View(), rules); });
        (ShuffleBoard, OpenPacks, DraftReadyBoard) = (Boards.GetValueOrDefault("ShuffleTeams"), Boards.GetValueOrDefault("OpenPacks"), Boards.GetValueOrDefault("DraftReady"));
        TeamBoards.Clear();
        for (int i = 0; Boards.TryGetValue($"Team{i + 1}Pick", out var board); i++) TeamBoards.Add((i, board));
    }

    private readonly Dictionary<string, double> _scrolled = new();
    private LobbyState? _shown;

    private object PackOf(PackKind kind, string id, double scale, Action? click)
    {
        var art = new PackTile(kind, scale, _lobby.Cards, _lobby.State.Level);
        if (click is not null) art.Clicked += click;
        return art;
    }

    private void Show(LobbyState state)
    {
        if (state.Tournament is not { } rules) return;      // the window shows the other page next
        if (NewLook.On) { LayTournament(state, rules); return; }
        ShuffleBoard = null;                                 // set again by the team page, if this is one
        TeamBoards.Clear();
        // Keep the one ScrollViewer and swap only its content: its offset stays where the host left it (item 5), and is held inside the new content's height when it is laid out.
        var content = Grown(state.Standing is { } standing ? Standings(standing, state) : Before(state, rules));
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.VerticalAlignment = state.Standing is null ? VerticalAlignment.Center : VerticalAlignment.Top;
        _scroll.Content = content;

        _end.Visibility = _host is not null && state.IsTournamentOn ? Visibility.Visible : Visibility.Collapsed;
        _end.SetReason(state.People.Any(p => p.InDuel) ? "Somebody is in a duel now." : null);
        _go.Visibility = _host is not null || state.Standing is not { IsOver: false } ? Visibility.Visible : Visibility.Collapsed;
        string hostName = state.People.FirstOrDefault(p => p.IsHost)?.Name ?? "the host";
        string? why = null;
        string hint, go;
        if (_host is null)
        {
            bool ready = _lobby.Me.Ready;
            go = ready ? "I am not ready" : "I am ready";
            hint = state.IsTournamentOn ? $"{Mine(state)}Waiting for {(state.WhyNotNextRound() is null ? $"{hostName} to start the next round" : "the round to end")}."
                : ready ? $"Waiting for {hostName} to start." : "Say when you are ready.";
        }
        else if (state.Standing is null)
        {
            why = state.WhyNotStart();
            go = "Start the tournament";
            hint = why ?? (_host.IsAlone ? "" : "Everybody is ready.");
        }
        else if (state.Standing.IsOver)
        {
            go = "New tournament";
            hint = "";
        }
        else
        {
            why = state.WhyNotNextRound();
            go = $"Start round {state.Standing.Round + 1}";
            hint = why ?? Mine(state);
        }
        _go.Text = go;
        PageParts.Say(_hint, hint);
        _go.SetReason(why);
        OwnerHost?.InvalidateLayout();
    }

    /// <summary>How the person at this computer stands, in a few words, with a space after them. In a team tournament it is their team.</summary>
    private string Mine(LobbyState state)
    {
        if (state.Standing is not { } t || t.Find(MyTeam(t)) is not { } me) return "";
        bool team = me.Members is not null;
        string lives = me.LivesLeft == 1 ? "1 life" : $"{me.LivesLeft} lives";
        return me.Place is { } place ? $"{(team ? "Your team is" : "You are")} out, in place {place}. " : $"{(team ? "Your team has" : "You have")} {lives} left. ";
    }

    /// <summary>The entrant id this computer's person fights as: their team in a team tournament (an <see cref="Entrant"/> is a team there, and its id is the
    /// team's, never the person's lobby id), themselves in a solo one. Only reads what the standing says (the Play <c>Tournament.TeamOf</c> lives on the
    /// tournament object, which only the host keeps).</summary>
    private int? MyTeam(TournamentState t) =>
        t.Entrants.FirstOrDefault(e => e.Members is { } members ? members.Any(m => m.Id == _lobby.MyId) : e.Id == _lobby.MyId)?.Id;

    /// <summary>How many teams a team tournament of this lobby shows: the host-set number, 2 by default, as many as 32 people allow. The same clamp as
    /// Play's internal <c>LobbyState.TeamCountFor</c>, which the screens cannot call.</summary>
    private static int TeamCount(LobbyState state, int teamSize) =>
        Math.Clamp(state.TournamentSize ?? 2, 2, Tournament.MaxEntrants / Math.Clamp(teamSize, 2, 4));

    /// <summary>How many entrants a solo tournament shows: the host-set number or, before one is set, two for each wizard a side; never fewer than the people here.</summary>
    private static int SoloCount(LobbyState state) => Math.Max(state.TournamentSize ?? 2 * state.SideSize, state.People.Count);

    // ---- before it starts ----

    private Element Before(LobbyState state, TournamentRules rules)
    {
        var (left, rulesBody) = PageParts.Panel("Rules", 372);
        left.VerticalAlignment = VerticalAlignment.Top;
        // The host edits the rules, but not once the draft opens or the tournament is on (user, 0.8.4.1, item 14): then the read-only list. (The guard itself is in HostLobby.)
        if (_host is not null && !state.RulesLocked) AddRules(rulesBody, state, rules);
        else
        {
            foreach (string line in new[]
                     {
                         rules.TeamSize > 1 ? $"{TeamCount(state, rules.TeamSize)} teams of {rules.TeamSize}, {rules.TeamSize} against {rules.TeamSize}" : $"{SoloCount(state)} players, one against one",
                         rules.Lives == 1 ? "1 life: one loss and you are out" : "3 lives: three wizards each",
                         rules.Draft is { } d ? $"A draft: {d.Packs} packs, {d.Minutes} minutes to build"
                             : rules.RandomWizards ? "A random wizard for every duel" : "Everybody picks their wizards",
                         $"{(state.Format == DuelFormat.PvE ? "PvE" : "PvP")}, level {state.Level}",
                         $"{state.Difficulty} computer wizards",
                     })
                rulesBody.Children.Add(PageParts.Text(line, 17, Palette.Paper, 5));
            rulesBody.Children.Add(PageParts.Text(_host is not null ? "The rules are locked until the tournament is over." : "The host chooses the rules.", 14));
        }

        if (_lobby.GearWords is { } gear) rulesBody.Children.Add(PageParts.Text(gear, 15, Palette.Paper, 5));       // task 6.4

        var (mine, body) = PageParts.Panel(rules.Draft is not null ? "Your draft" : rules.RandomWizards ? "Random wizards" : rules.Lives == 1 ? "Your wizard" : "Your three wizards", 792);
        if (rules.Draft is { } draft)
        {
            body.Children.Add(PageParts.Text($"Everybody opens {draft.Packs} packs of {Draft.CardsInPack} cards and keeps them all"
                + (draft.PlayersPick ? ", and picks which ones. " : ". ") + $"You have {draft.Minutes} minutes from opening them to build one deck, "
                + "the deck of all your duels here. Without one, a deck is built for you out of your packs. Rest the mouse on a pack to see cards it can hold.",
                15, bottom: 8));
            // The packs open for everybody at once once every player is draft-ready (user, 0.8.4.1, item 7): until then you pick and ready up.
            bool opened = state.DraftStartUtc is not null;
            bool picking = draft.PlayersPick && !opened;
            if (picking) DraftPicks.RemoveAll(k => !draft.Kinds.Contains(k));
            if (DraftPicks.Count > draft.Packs) DraftPicks.RemoveRange(draft.Packs, DraftPicks.Count - draft.Packs);
            body.Children.Add(PacksRow(draft, picking, state.Level));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            OpenPacks = null;
            DraftReadyBoard = null;
            if (opened)
            {
                var open = PageParts.Button(DraftDeck is null ? "Open your packs" : "Look at your packs and deck", () => DraftWanted?.Invoke(), primary: DraftDeck is null);
                OpenPacks = open;
                row.Children.Add(open);
                if (DraftDeck is { } deck)
                {
                    var yours = PageParts.Text($"Your deck: {Palette.SchoolName(deck.School)}, {DeckRules.Count(deck, false)} cards.", 16, Palette.Paper);
                    yours.Margin = new Thickness(14, 0, 0, 0);
                    yours.VerticalAlignment = VerticalAlignment.Center;
                    row.Children.Add(yours);
                }
            }
            else
            {
                bool allPicked = !draft.PlayersPick || DraftPicks.Count == draft.Packs;
                var ready = PageParts.Button(_lobby.Me.DraftReady ? "I am not ready" : "Ready to open the packs", () => _lobby.SetDraftReady(!_lobby.Me.DraftReady), primary: !_lobby.Me.DraftReady);
                if (!allPicked) ready.SetReason($"Pick {PageParts.Count(draft.Packs - DraftPicks.Count, "more pack")} first.");
                DraftReadyBoard = ready;
                row.Children.Add(ready);
                int readyNow = state.People.Count(p => p.DraftReady);
                var status = PageParts.Text(_lobby.Me.DraftReady
                    ? $"Waiting for everybody: {readyNow} of {state.People.Count} ready. The packs open for all of you together."
                    : "When everybody is ready, all your packs open at once and the timer starts.", 15, Palette.Paper);
                status.Margin = new Thickness(14, 0, 0, 0);
                status.VerticalAlignment = VerticalAlignment.Center;
                status.MaxWidth = 360;
                row.Children.Add(status);
            }
            body.Children.Add(row);
        }
        else if (rules.RandomWizards)
            body.Children.Add(PageParts.Text("Nobody picks. Everybody gets a new random school with a random deck for every duel, so you have to be able to play anything.", 17, Palette.Paper));
        else
        {
            body.Children.Add(PageParts.Text(rules.Lives == 1
                ? "You play this one in every duel. One loss and you are out."
                : "They fight in this order. One that loses a duel is out, and the next one takes over. You are out when all three are.", 15, bottom: 6));
            for (int i = 0; i < rules.Lives; i++) body.Children.Add(WizardRow(i, rules.Lives, state));
        }

        var who = rules.TeamSize > 1 ? TeamsPanel(state, rules) : PlayersPanel(state);

        // In teams the teams are what the page is for: they come first, the player's own wizards under them.
        var right = new StackPanel();
        foreach (var part in rules.TeamSize > 1 ? new[] { who, mine } : new[] { mine, who }) right.Children.Add(part);
        var page = new StackPanel { Orientation = Orientation.Horizontal };
        page.Children.Add(left);
        page.Children.Add(right);
        return page;
    }

    /// <summary>The "Open your packs" board of a draft, when the page shows one: only once the packs are open for everybody (for tests).</summary>
    internal ActionButton? OpenPacks { get; private set; }

    /// <summary>The "Ready to open the packs" board of a draft whose packs are not open yet (item 7); null once they are, and outside a draft (for tests).</summary>
    internal ActionButton? DraftReadyBoard { get; private set; }

    /// <summary>The wizard rows' school tiles, by row: one list for each wizard (for tests).</summary>
    internal List<List<(string? School, SchoolTile Tile)>> WizardTiles { get; } = new();

    /// <summary>The people of a solo tournament, and computers for the entrants nobody takes. Up to 32 names: past 16 the chips shrink to a name and a dot.</summary>
    private Element PlayersPanel(LobbyState state)
    {
        var (who, people) = PageParts.Panel("Players", 792);
        var chips = new WrapPanel();
        int count = SoloCount(state);
        for (int i = 0; i < count; i++) chips.Children.Add(Chip(i < state.People.Count ? state.People[i] : null, state, compact: count > 16));
        people.Children.Add(chips);
        return who;
    }

    /// <summary>A person, or a computer when there is nobody: their name and whether they are ready. A person without a duel seat (E6a: past the seats of the
    /// lobby) is not asked to be ready and shows no mark. <paramref name="compact"/> is the 32-name lobby's: a fixed width, the name cut with dots, the mark a dot.</summary>
    private Element Chip(LobbyPerson? person, LobbyState state, bool compact, double width = 176)
    {
        string colour = person is null ? PageParts.Quiet : person.Id == _lobby.MyId ? Sketch.Letters : Palette.Paper;
        bool asked = person is { IsHost: false } && state.IsPlace(person.Place);
        string shown = person?.Name ?? "Computer";
        var name = PageParts.Text(shown, compact ? 15 : 16, colour, bold: person is not null);
        if (!compact)
        {
            var chip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 22, 2), MinWidth = 160 };
            chip.Children.Add(name);
            if (asked)
            {
                var r = PageParts.Text(person!.Ready ? "ready" : "not ready yet", 14, person.Ready ? "#a6e3a0" : PageParts.Quiet);
                r.Margin = new Thickness(8, 2, 0, 0);
                chip.Children.Add(r);
            }
            return chip;
        }
        var line = new DockPanel { Margin = new Thickness(0, 2, 8, 2), Width = width };
        if (asked)
        {
            var dot = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), Margin = new Thickness(6, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
                Background = GlTheme.Brush(person!.Ready ? "#a6e3a0" : "#4d6b6b"), ToolTip = person.Ready ? "ready" : "not ready yet" };
            DockPanel.SetDock(dot, Dock.Right);
            line.Children.Add(dot);
        }
        line.Children.Add(new Trimmed(name, shown, 15 * PageParts.TextScale, person is not null) { ToolTip = shown });
        return line;
    }

    /// <summary>The teams of a team tournament (GI-GL): who is on each, a board to join one or leave it, and for the host the board that draws everybody's team again.
    /// The empty places of a team are the computers that fill them when it starts; people with no team yet are put on one with room then.</summary>
    private Element TeamsPanel(LobbyState state, TournamentRules rules)
    {
        int size = rules.TeamSize, count = TeamCount(state, size);
        var (who, body) = PageParts.Panel("Teams", 792);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        if (_host is not null)
        {
            var shuffle = PageParts.Button("Shuffle teams", () => _host.ShuffleTeams());
            shuffle.FontSize = 14;
            shuffle.Padding = new Thickness(12, 4, 12, 5);
            shuffle.VerticalAlignment = VerticalAlignment.Center;
            shuffle.SetReason(state.RulesLocked ? "The teams are fixed once the draft opens." : null);
            DockPanel.SetDock(shuffle, Dock.Right);
            head.Children.Add(shuffle);
            ShuffleBoard = shuffle;
        }
        var intro = PageParts.Text($"{count} teams of {size}. Pick a team to join. Computers take the places nobody has.", 15, Palette.Paper);
        intro.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(intro);
        body.Children.Add(head);

        var teams = new WrapPanel();
        for (int i = 0; i < count; i++) teams.Children.Add(TeamCard(i, state, size));
        body.Children.Add(teams);

        var loose = state.People.Where(p => p.Team is not { } t || t < 0 || t >= count).ToArray();
        if (loose.Length > 0)
        {
            var note = PageParts.Text("No team yet: put on a team with room when it starts", 14, bottom: 3);
            note.Margin = new Thickness(0, 8, 0, 3);
            body.Children.Add(note);
            var chips = new WrapPanel();
            foreach (var person in loose) chips.Children.Add(Chip(person, state, compact: true));
            body.Children.Add(chips);
        }
        return who;
    }

    /// <summary>The host's "Shuffle teams" board while the page shows teams; null otherwise and for a guest (for tests).</summary>
    internal ActionButton? ShuffleBoard { get; private set; }

    /// <summary>The Join / Leave board of each team shown now, by team index (for tests).</summary>
    internal List<(int Team, ActionButton Board)> TeamBoards { get; } = new();

    /// <summary>One team: its name, who is on it, a computer for each empty place, and a board to join it (or leave it, when it is yours).</summary>
    private Element TeamCard(int index, LobbyState state, int size)
    {
        var members = state.People.Where(p => p.Team == index).ToArray();
        bool mine = _lobby.Me.Team == index;
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
        var pick = PageParts.Button(mine ? "Leave" : "Join", () => _lobby.PickTeam(mine ? null : index));
        pick.FontSize = 13;
        pick.Padding = new Thickness(9, 2, 9, 3);
        pick.VerticalAlignment = VerticalAlignment.Center;
        pick.SetReason(!mine && members.Length >= size ? "This team is full." : null);
        DockPanel.SetDock(pick, Dock.Right);
        head.Children.Add(pick);
        TeamBoards.Add((index, pick));
        var title = PageParts.Text($"Team {index + 1}", 16, mine ? Sketch.Letters : Palette.Paper, bold: true);
        title.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(title);
        var inside = new StackPanel();
        inside.Children.Add(head);
        for (int i = 0; i < size; i++) inside.Children.Add(Chip(i < members.Length ? members[i] : null, state, compact: true, width: 148));
        return new Border
        {
            Child = inside, Width = 178, Margin = new Thickness(0, 2, 6, 6), Padding = new Thickness(8, 5, 4, 4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.4),
            BorderBrush = GlTheme.Brush(mine ? Sketch.Rim : "#3a6e6f"), Background = GlTheme.Brush("#2f6162"),
        };
    }

    private Element WizardRow(int index, int of, LobbyState state)
    {
        while (WizardTiles.Count <= index) WizardTiles.Add(new());
        WizardTiles[index].Clear();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
        if (of > 1)
        {
            var n = PageParts.Text($"{index + 1}", 24, Sketch.Letters, bold: true);
            n.Width = 26;
            n.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(n);
        }
        foreach (string? school in new string?[] { null }.Concat(Palette.SchoolOrder))
        {
            var tile = new SchoolTile(school)
            {
                Width = 66, Padding = new Thickness(1, 5, 1, 5), Margin = new Thickness(2),
                On = string.Equals(school, _schools[index], StringComparison.OrdinalIgnoreCase),
            };
            tile.Tapped += () =>
            {
                _schools[index] = school;
                TakeDecks();
            };
            WizardTiles[index].Add((school, tile));
            row.Children.Add(tile);
        }
        if (_decks is not null)
        {
            var deck = new DeckButton { Width = 150, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            string? school = _schools[index];
            deck.Show(school is null ? null : _decks.Chosen(school), "A random one", _decks.Problem(school, state.Format, state.Level));
            deck.Click += () => WantDecks(school ?? Palette.SchoolOrder[0]);
            row.Children.Add(deck);
        }
        return row;
    }

    private void AddRules(StackPanel body, LobbyState state, TournamentRules rules)
    {
        void Group<T>(string caption, T now, Action<T> set, params (T Value, string Text, string? Tip)[] items)
        {
            body.Children.Add(PageParts.Text(caption, 14, bottom: 3));
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };      // a row that is too long for the panel goes on below (the team counts)
            foreach (var (value, text, tip) in items)
            {
                var pick = new PickButton(text, 46, tip) { Padding = new Thickness(13, 5, 13, 6), On = EqualityComparer<T>.Default.Equals(value, now) };
                pick.Tapped += () => set(value);
                row.Children.Add(pick);
            }
            body.Children.Add(row);
        }
        // Alone, or in teams of 2, 3 or 4 (GI-GL): the same for the whole tournament.
        Group("People in a team", rules.TeamSize, n => _host!.SetTournament(rules with { TeamSize = n }),
            (1, "Alone", "Everybody fights on their own."), (2, "2", "Teams of two: two against two."),
            (3, "3", "Teams of three: three against three."), (4, "4", "Teams of four: four against four."));
        if (rules.TeamSize > 1)
            Group("Teams", TeamCount(state, rules.TeamSize), n => _host!.SetTournamentSize(n),
                TeamCounts(rules.TeamSize).Where(n => n * rules.TeamSize >= state.People.Count).Select(n => (n, $"{n}", (string?)"Computers take the places nobody has.")).ToArray());
        else
            Group("Players", SoloCount(state), n =>
                {
                    if (n <= 2 * DuelChoices.MaxSide) SetRules(size: n);       // up to 16 the duel's side size follows, as it always did
                    _host!.SetTournamentSize(n);                                // the size itself is the tournament's own, up to 32
                },
                new[] { 2, 4, 6, 8, 2 * DuelChoices.MaxSide, Tournament.MaxEntrants }.Where(n => n >= state.People.Count).Select(n => (n, $"{n}", (string?)"Computers take the places nobody has.")).ToArray());
        Group("Lives", rules.Lives, n => _host!.SetTournament(rules with { Lives = n }),
            (1, "1 life", "One loss and you are out."), (3, "3 lives", "Everybody brings three wizards. One that loses is out."));
        // Picked, random or a draft (user, 2026-12-05, item 1).
        int how = rules.Draft is not null ? 2 : rules.RandomWizards ? 1 : 0;
        Group("Wizards", how, n => _host!.SetTournament(n switch
            {
                1 => rules with { RandomWizards = true, Draft = null },
                2 => rules with { RandomWizards = false, Draft = rules.Draft ?? DefaultDraft(state.Level) },
                _ => rules with { RandomWizards = false, Draft = null },
            }),
            (0, "You pick", "Everybody picks their schools and decks."),
            (1, "Random", "A new random wizard with a random deck for every duel."),
            (2, "Draft", "Everybody opens packs of cards and builds one deck out of them."));
        if (rules.Draft is { } draft)
        {
            // Any number of packs (user, 2026-12-05).
            body.Children.Add(PageParts.Text("Packs each", 14, bottom: 3));
            var packs = new CountPick(draft.Packs, Draft.MinPacks, Draft.MaxPacks, $"How many packs of {Draft.CardsInPack} cards everybody gets.") { Margin = new Thickness(0, 0, 0, 8) };
            packs.Changed += n => _host!.SetTournament(rules with { Draft = draft with { Packs = n } });
            PackCount = packs;
            body.Children.Add(packs);
            Group("Who picks the packs", draft.PlayersPick, p => _host!.SetTournament(rules with { Draft = draft with { PlayersPick = p } }),
                (false, "Given in turn", "Everybody gets the kinds below in turn."),
                (true, "Each player", "Everybody picks their own packs out of the kinds below. Computers get them in turn."));
            Group("Minutes to build", draft.Minutes, n => _host!.SetTournament(rules with { Draft = draft with { Minutes = n } }),
                Draft.MinuteChoices.Select(n => (n, $"{n}", (string?)null)).ToArray());
            body.Children.Add(PageParts.Text(draft.PlayersPick ? "Kinds of packs to pick from" : "Kinds of packs, given in turn", 14, bottom: 3));
            var kinds = new WrapPanel { MaxWidth = 340, Margin = new Thickness(0, 0, 0, 4) };
            int schoolLevel = draft.Kinds.FirstOrDefault(k => k.Theme == PackTheme.School)?.Level ?? state.Level;
            foreach (var kind in Enum.GetValues<PackTheme>().Where(t => t != PackTheme.School).Select(t => new PackKind(t))
                         .Concat(Palette.SchoolOrder.Select(s => new PackKind(PackTheme.School, s, schoolLevel))))
            {
                bool on = draft.Kinds.Contains(kind);
                string text = kind.Theme == PackTheme.School ? Palette.SchoolName(kind.School) : kind.Name.Replace(" pack", "", StringComparison.Ordinal);
                string tip = kind.Theme switch
                {
                    PackTheme.Shadow => "Shadow pack. Shadow cards are level 100 and up: below that it holds other cards.",
                    PackTheme.AllCards => "All cards pack. Any card of the game, up to the level of the duels.",
                    PackTheme.Basic => $"Basic pack. Plain cards of level 1 to {Draft.BasicLevel}: no versions, fusions, minions, shadow or school pips.",
                    PackTheme.Support => "Support pack. Mostly blades, traps, weaknesses and shields, some enchants, a few other cards.",
                    PackTheme.Universal => "Universal pack. Every universal card (astral, shadow and the schoolless charms), up to the level of the duels.",
                    PackTheme.School => $"{Palette.SchoolName(kind.School)} pack. Mostly {Palette.SchoolName(kind.School)} cards, some of the other six schools, now and then another card.",
                    _ => kind.Name,
                };
                var pick = new PickButton(text, 40, tip) { On = on, Padding = new Thickness(9, 4, 9, 5), Margin = new Thickness(0, 0, 5, 5) };
                pick.Tapped += () =>
                {
                    var next = on ? draft.Kinds.Where(k => k != kind).ToArray() : draft.Kinds.Append(kind).ToArray();
                    if (next.Length > 0) _host!.SetTournament(rules with { Draft = draft with { Kinds = next } });
                };
                kinds.Children.Add(pick);
            }
            body.Children.Add(kinds);
            body.Children.Add(PageParts.Text("Level of the school packs", 14, bottom: 3));
            var packLevel = new LevelPick { Level = schoolLevel, Margin = new Thickness(0, 0, 0, 8) };
            packLevel.Changed += n => _host!.SetTournament(rules with
            {
                Draft = draft with { Kinds = draft.Kinds.Select(k => k.Theme == PackTheme.School ? k with { Level = WizardLevels.Fit(n) } : k).ToArray() },
            });
            body.Children.Add(packLevel);
        }
        Group("Match", state.Format, f => SetRules(format: f),
            (DuelFormat.PvE, "PvE", "Each side takes its turns together."),
            (DuelFormat.PvPAlternating, "PvP", "Turns alternate between the sides."));
        body.Children.Add(PageParts.Text("Level", 14, bottom: 3));
        var level = new LevelPick { Level = state.Level, Margin = new Thickness(0, 0, 0, 8) };
        level.Changed += n => SetRules(level: n);
        body.Children.Add(level);
        Group("Computer wizards", state.Difficulty, d => SetRules(difficulty: d),
            (Difficulty.Easy, "Easy", "They play simply."), (Difficulty.Medium, "Medium", "They think ahead."),
            (Difficulty.Hard, "Hard", "They think ahead and read how you play."));
    }

    /// <summary>The counter of packs, when the host's rules show one (for tests).</summary>
    internal CountPick? PackCount { get; private set; }

    /// <summary>The numbers of teams the host can pick for a team size: a few sensible ones and the most there is room for (32 people at most).</summary>
    private static IEnumerable<int> TeamCounts(int teamSize)
    {
        int most = Tournament.MaxEntrants / teamSize;
        return new[] { 2, 3, 4, 6, 8, 12, 16 }.Where(n => n < most).Append(most);
    }

    /// <summary>The draft a host gets first: six packs, twenty minutes, one of each kind that is not a school.</summary>
    internal static DraftRules DefaultDraft(int level) =>
        new(6, 20, new[] { new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Minion), new PackKind(PackTheme.Enchant), new PackKind(PackTheme.Shadow) }, Random.Shared.Next());

    // ---- while it goes on ----

    private Element Standings(TournamentState t, LobbyState state)
    {
        var page = new StackPanel();
        int? my = MyTeam(t);
        bool team = t.Rules.TeamSize > 1;
        if (t.Champion is { } champion)
        {
            var banner = PageParts.Heading(champion.Id == my ? (team ? "Your team wins the tournament!" : "You win the tournament!") : $"{champion.Name} wins the tournament!", 32);
            page.Children.Add(new Border
            {
                Background = GlTheme.Brush(champion.Id == my ? "#2f7a39" : Palette.Felt2), BorderBrush = GlTheme.Brush(Sketch.Rim), BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(36, 5, 36, 9), Margin = new Thickness(0, 4, 0, 6),
                HorizontalAlignment = HorizontalAlignment.Center, Child = banner,
            });
        }

        var (left, list) = PageParts.Panel(team ? (t.Round == 0 ? "The teams" : "How the teams stand") : t.Round == 0 ? "The players" : "How they stand", 396);
        left.VerticalAlignment = VerticalAlignment.Top;
        if (team) list.Children.Add(PageParts.Text("The last team standing wins.", 14, bottom: 4));
        foreach (var e in t.Entrants.OrderBy(e => e.Place ?? 0).ThenByDescending(e => e.LivesLeft).ThenByDescending(e => e.Won).ThenByDescending(e => e.Id))
            list.Children.Add(EntrantRow(e, state, my));

        var rounds = new WrapPanel { Width = 784 };
        if (t.Round == 0)
        {
            var (first, body) = PageParts.Panel("Ready for round 1", 760);
            body.Children.Add(PageParts.Text(t.Rules.RandomWizards
                ? "Who fights whom, and with which wizard, is drawn when a round starts." : "Who fights whom is drawn when a round starts.", 17, Palette.Paper));
            rounds.Children.Add(first);
        }
        for (int round = t.Round; round >= 1; round--)
        {
            var (panel, body) = PageParts.Panel($"Round {round}", 372);
            foreach (var m in t.Matches.Where(m => m.Round == round)) body.Children.Add(MatchRow(m, t, my));
            rounds.Children.Add(panel);
        }
        var both = new StackPanel { Orientation = Orientation.Horizontal };
        both.Children.Add(left);
        both.Children.Add(rounds);
        page.Children.Add(both);
        if (Watchable(_lobby, state) is { } watch)
        {
            watch.HorizontalAlignment = HorizontalAlignment.Center;
            page.Children.Add(watch);
        }
        return page;
    }

    private Element EntrantRow(Entrant e, LobbyState state, int? my)
    {
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3), Opacity = e.Place is > 1 ? 0.6 : 1 };
        // One mark for each life: a wizard that is out is dim, the one that fights now has a gold ring.
        var lives = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        for (int i = 0; i < e.Lives; i++)
        {
            string? school = i < e.Schools.Count ? e.Schools[i] : null;
            var medal = SceneBackdrop.Medallion(school, 30);
            medal.Margin = new Thickness(2, 0, 2, 0);
            if (i < e.Lost) medal.Opacity = 0.25;
            else if (i == e.Lost && e.Place is null) medal.BorderBrush = GlTheme.Brush(Sketch.Rim);
            medal.ToolTip = $"{(school is null ? "A life" : Palette.SchoolName(school))}{(i < e.Lost ? ", out" : i == e.Lost ? ", fights now" : ", waits")}";
            lives.Children.Add(medal);
        }
        DockPanel.SetDock(lives, Dock.Right);
        row.Children.Add(lives);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = PageParts.Text(e.Name, 16, e.Id == my ? Sketch.Letters : Palette.Paper, bold: true);
        words.Children.Add(new Trimmed(name, e.Name, 16 * PageParts.TextScale, true));
        // A team (GI-GL): who is on it, and how many of its lives are left. Its id is the team's, so "in a duel now" asks about its members.
        if (e.Members is { } members)
        {
            var who = PageParts.Text(string.Join(", ", members.Select(m => m.Name)), 13, Palette.Paper);
            who.MaxWidth = 250;
            who.ToolTip = who.Text;
            words.Children.Add(who);
        }
        string how = e.Place is { } place ? place == 1 ? "winner" : $"out, place {place}"
            : e.Members is { } on ? on.Any(m => m.IsPerson && state.People.Any(p => p.Id == m.Id && p.InDuel)) ? "in a duel now" : ""
            : e.IsPerson ? state.People.Any(p => p.Id == e.Id && p.InDuel) ? "in a duel now" : "" : "computer";
        string left = e.Members is not null && e.Place is null ? $", {(e.LivesLeft == 1 ? "1 life" : $"{e.LivesLeft} lives")} left" : "";
        words.Children.Add(PageParts.Text($"{e.Won} won, {e.Lost} lost{left}{(how.Length > 0 ? $", {how}" : "")}", 13));
        row.Children.Add(words);
        return row;
    }

    private Element MatchRow(TournamentMatch m, TournamentState t, int? my)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));      // an implicit row is a star row: no height asked
        foreach (var width in new[] { GridLength.Star(), GridLength.Auto, GridLength.Star() })
            grid.ColumnDefinitions.Add(new ColumnDefinition(width));

        Element Side(int id, string? school, bool right)
        {
            var e = t.Find(id)!;
            bool lost = m.Winner is { } w && w != id;
            string shown = e.IsPerson ? e.Name : e.Name.Split(' ')[0];
            var text = PageParts.Text(shown, 15, id == my ? Sketch.Letters : Palette.Paper, bold: !lost);
            var name = new Trimmed(text, shown, 15 * PageParts.TextScale, !lost) { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            var side = new DockPanel { Opacity = lost ? 0.6 : 1 };
            if (school is not null)
            {
                var medal = SceneBackdrop.Medallion(school, 26);
                medal.VerticalAlignment = VerticalAlignment.Center;
                medal.Margin = new Thickness(right ? 6 : 0, 0, right ? 0 : 6, 0);
                DockPanel.SetDock(medal, right ? Dock.Right : Dock.Left);
                side.Children.Add(medal);
            }
            side.Children.Add(name);
            return side;
        }

        grid.Children.Add(Side(m.A, m.SchoolA, right: false));
        if (m.B is not { } b)
        {
            var free = PageParts.Text("has no duel this round", 14);
            free.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(free, 1);
            Grid.SetColumnSpan(free, 2);
            grid.Children.Add(free);
            return grid;
        }
        var middle = PageParts.Text(m.Winner is null ? "fights" : m.Winner == m.A ? "beat" : "lost to", 14, m.Winner is null ? Sketch.Letters : PageParts.Quiet);
        middle.Margin = new Thickness(8, 0, 8, 0);
        middle.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(middle, 1);
        grid.Children.Add(middle);
        var other = Side(b, m.SchoolB, right: true);
        Grid.SetColumn(other, 2);
        grid.Children.Add(other);
        return grid;
    }

    // ---- the pieces the draft needs, that are not in the toolkit ----

    /// <summary>A number with a round minus and plus, as the level of the duels (WPF <c>NumberPick</c>, which lives in the pack art file).</summary>
    internal sealed class CountPick : Border
    {
        private readonly TextBlock _number = PageParts.Label("", 18, Sketch.Letters, bold: true);
        private readonly int _min, _max;
        private int _value;

        public event Action<int>? Changed;

        public CountPick(int value, int min, int max, string tip)
        {
            (_min, _max, _value) = (min, max, Math.Clamp(value, min, max));
            Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));        // so the wheel is heard over the gaps too
            ToolTip = tip;
            Lower = new PickButton("−", 38, "Fewer");
            Higher = new PickButton("+", 38, "More");
            foreach (var round in new[] { Lower, Higher }) { round.CornerRadius = new CornerRadius(19); round.Height = 38; round.Padding = new Thickness(0, 4, 0, 5); }
            Lower.Tapped += () => Pick(_value - 1);
            Higher.Tapped += () => Pick(_value + 1);
            _number.HorizontalAlignment = HorizontalAlignment.Center;
            var middle = new Border { Width = 40, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Child = _number };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(Lower);
            row.Children.Add(middle);
            row.Children.Add(Higher);
            Child = row;
            _number.Text = $"{_value}";
        }

        public PickButton Lower { get; }
        public PickButton Higher { get; }
        public int Value => _value;

        // No OnMouseWheel: the wheel only scrolls the page, it never changes a count (user, 0.8.4.1, item 13).

        private void Pick(int value)
        {
            value = Math.Clamp(value, _min, _max);
            if (value == _value) return;
            _value = value;
            PageParts.Say(_number, $"{value}");
            Changed?.Invoke(value);
        }
    }

    /// <summary>A tooltip whose words are made when it is first shown (a pack asks the card list for a few cards).</summary>
    private sealed class LazyTip
    {
        private readonly Func<string> _make;
        private string? _text;
        public LazyTip(Func<string> make) => _make = make;
        public override string ToString() => _text ??= _make();
    }

    /// <summary>A pack of cards of a draft, drawn as a foil pack with crimped ends: the colour and emblem of its kind, its name across the bottom. The mouse on it names a few cards
    /// it can hold. (The pack art of the draft page is another file's; this keeps the look of the WPF one for the page of the tournament.)</summary>
    internal sealed class PackTile : Element
    {
        public const double PackWidth = 92, PackHeight = 132;
        private readonly double _scale;
        private readonly SchoolMarkGlyph? _mark;
        private readonly Geometry _topBand, _bottomBand, _shine;
        private static readonly Pen Ink = new(GlTheme.Brush("#2a1b10"), 1.6);

        public PackTile(PackKind kind, double scale, ContentPack pack, int level)
        {
            Kind = kind;
            _scale = scale;
            Width = PackWidth * scale;
            Height = PackHeight * scale;
            double w = Width, h = Height, crimp = h * 0.1;
            _topBand = Band(w, 1, crimp, top: true);
            _bottomBand = Band(w, h - crimp - 1, crimp, top: false);
            _shine = Geometry.Parse($"M {F(w * 0.15)} {F(crimp)} L {F(w * 0.42)} {F(crimp)} L {F(w * 0.05)} {F(h * 0.62)} L 1 {F(h * 0.62)} L 1 {F(h * 0.36)} Z");
            if (kind.Theme == PackTheme.School)
            {
                string id = kind.School!;
                _mark = new SchoolMarkGlyph(id, GlTheme.Blend(Palette.SchoolColour(id), Palette.Paper, 0.38).Color);
                AddChild(_mark);
            }
            ToolTip = new LazyTip(() => Tip(pack, kind, level));
            Name = kind.Name;
        }

        public PackKind Kind { get; }
        public string Name { get; }

        /// <summary>The pack is clicked.</summary>
        public event Action? Clicked;

        /// <summary>The words on the pack: the school, or the kind without "pack".</summary>
        internal static string Short(PackKind kind) => kind.Theme switch
        {
            PackTheme.School => $"{Palette.SchoolName(kind.School)} {kind.Level}",
            _ => kind.Name.Replace(" pack", "", StringComparison.Ordinal),
        };

        private static string Tip(ContentPack pack, PackKind kind, int level) =>
            $"{kind.Name}\nIt can hold cards like these: {string.Join(", ", Draft.Preview(pack, kind, level).Select(s => s.Name))}";

        internal static string Colour(PackKind kind) => kind.Theme switch
        {
            PackTheme.School => Palette.SchoolColour(kind.School!),
            PackTheme.Shadow => "#4a3a78",
            PackTheme.Fusion => "#c4672b",
            PackTheme.Minion => "#4f8f3c",
            PackTheme.Enchant => "#2e7fae",
            PackTheme.AllCards => "#b98a22",
            PackTheme.Support => "#8a3b52",
            _ => "#6f8483",
        };

        private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        private static Geometry Band(double w, double y0, double crimp, bool top)
        {
            const int teeth = 9;
            double step = (w - 2) / teeth, edge = top ? y0 : y0 + crimp, inner = top ? y0 + crimp : y0;
            var path = new System.Text.StringBuilder($"M 1 {F(inner)}");
            for (int i = 0; i < teeth; i++)
                path.Append($" L {F(1 + step * (i + 0.5))} {F(edge)} L {F(1 + step * (i + 1))} {F(edge + (top ? 3 : -3))}");
            path.Append($" L {F(w - 1)} {F(inner)} Z");
            return Geometry.Parse(path.ToString());
        }

        protected override Size MeasureOverride(Size available)
        {
            _mark?.Measure(new Size(40 * _scale, 40 * _scale));
            return new Size(Width, Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            if (_mark is not null)
            {
                double s = 40 * _scale;
                _mark.Arrange(new Rect(RenderBounds.X + (finalSize.Width - s) / 2, RenderBounds.Y + 34 * _scale, s, s));
            }
            return finalSize;
        }

        public override void OnRender(DrawingContext dc)
        {
            double w = RenderBounds.Width, h = RenderBounds.Height;
            if (w <= 0 || h <= 0) return;
            if (NewLook.On)
            {
                PackLook.Draw(new LookBoard(dc, RenderBounds), w / PackLook.W, PackArt.Colour(Kind), PackArt.Emblem(Kind), Short(Kind));
                return;
            }
            var colour = Color.Parse(Colour(Kind));
            Color Shade(double f) => Color.FromRgb((byte)Math.Clamp(colour.R * f, 0, 255), (byte)Math.Clamp(colour.G * f, 0, 255), (byte)Math.Clamp(colour.B * f, 0, 255));
            double crimp = h * 0.1;
            dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));

            // The body.
            var body = new LinearGradientBrush(new Point(0, 0), new Point(1, 1));
            body.GradientStops.Add(new GradientStop(Shade(1.25), 0));
            body.GradientStops.Add(new GradientStop(Shade(0.7), 1));
            dc.DrawRoundedRectangle(body, Ink, new Rect(1, crimp - 2, w - 2, h - 2 * crimp + 4), 4, 4);

            // Crimped ends: a band with teeth.
            var bandBrush = new SolidColorBrush(Shade(0.85));
            var rib = new Pen(new SolidColorBrush(Shade(0.6)), 1);
            foreach (bool top in new[] { true, false })
            {
                double y0 = top ? 1 : h - crimp - 1;
                dc.DrawGeometry(bandBrush, Ink, top ? _topBand : _bottomBand);
                for (double x = 6; x < w - 4; x += 5)
                    dc.DrawLine(rib, new Point(x, y0 + crimp * 0.3), new Point(x, y0 + crimp * 0.8));
            }

            // A shine across the foil.
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)), null, _shine);

            // The emblem of a theme, in a pale disc; a school pack shows its school mark over this instead.
            var centre = new Point(w / 2, crimp + 20 + h * 0.13);
            double r = Math.Min(w, h) * 0.22;
            bool school = Kind.Theme == PackTheme.School;
            if (!school) dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(210, 0xf4, 0xe8, 0xc8)), Ink, centre, r, r);
            var mark = new SolidColorBrush(Shade(0.75));
            var line = new Pen(mark, 2.2, LineCap.Round);
            switch (Kind.Theme)
            {
                case PackTheme.Shadow:          // a crescent: a disc with a paler one laid over it
                    dc.DrawEllipse(mark, null, centre, r * 0.65, r * 0.65);
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(255, 0xf4, 0xe8, 0xc8)), null, new Point(centre.X + r * 0.35, centre.Y - r * 0.2), r * 0.55, r * 0.55);
                    break;
                case PackTheme.Fusion:          // two rings that meet
                    dc.DrawEllipse(null, line, new Point(centre.X - r * 0.25, centre.Y), r * 0.42, r * 0.42);
                    dc.DrawEllipse(null, line, new Point(centre.X + r * 0.25, centre.Y), r * 0.42, r * 0.42);
                    break;
                case PackTheme.Minion:          // a little helper: a head with two eyes
                    dc.DrawEllipse(mark, null, new Point(centre.X, centre.Y + r * 0.1), r * 0.5, r * 0.45);
                    dc.DrawEllipse(GlTheme.Brush("#ffffff"), null, new Point(centre.X - r * 0.18, centre.Y), r * 0.12, r * 0.12);
                    dc.DrawEllipse(GlTheme.Brush("#ffffff"), null, new Point(centre.X + r * 0.18, centre.Y), r * 0.12, r * 0.12);
                    dc.DrawLine(line, new Point(centre.X - r * 0.3, centre.Y - r * 0.3), new Point(centre.X - r * 0.45, centre.Y - r * 0.65));
                    dc.DrawLine(line, new Point(centre.X + r * 0.3, centre.Y - r * 0.3), new Point(centre.X + r * 0.45, centre.Y - r * 0.65));
                    break;
                case PackTheme.Enchant:         // a sparkle
                    for (int i = 0; i < 4; i++)
                    {
                        double a = i * Math.PI / 4;
                        double len = i % 2 == 0 ? r * 0.7 : r * 0.4;
                        dc.DrawLine(line, new Point(centre.X - Math.Cos(a) * len, centre.Y - Math.Sin(a) * len), new Point(centre.X + Math.Cos(a) * len, centre.Y + Math.Sin(a) * len));
                    }
                    break;
                case PackTheme.Support:         // a shield with a sword up the middle
                    dc.DrawGeometry(null, line, Geometry.Parse(
                        $"M {F(centre.X - r * 0.48)} {F(centre.Y - r * 0.5)} L {F(centre.X + r * 0.48)} {F(centre.Y - r * 0.5)} L {F(centre.X + r * 0.44)} {F(centre.Y + r * 0.05)} "
                        + $"Q {F(centre.X + r * 0.3)} {F(centre.Y + r * 0.45)} {F(centre.X)} {F(centre.Y + r * 0.66)} "
                        + $"Q {F(centre.X - r * 0.3)} {F(centre.Y + r * 0.45)} {F(centre.X - r * 0.44)} {F(centre.Y + r * 0.05)} Z"));
                    dc.DrawLine(line, new Point(centre.X, centre.Y - r * 0.78), new Point(centre.X, centre.Y + r * 0.42));
                    dc.DrawLine(line, new Point(centre.X - r * 0.2, centre.Y - r * 0.3), new Point(centre.X + r * 0.2, centre.Y - r * 0.3));
                    break;
                case PackTheme.AllCards:        // three cards in a fan
                case PackTheme.Basic:           // one plain card
                    int cards = Kind.Theme == PackTheme.Basic ? 1 : 3;
                    for (int i = 0; i < cards; i++)
                    {
                        double angle = cards == 1 ? 0 : (i - 1) * 18;
                        var about = Matrix2D.Multiply(Matrix2D.Multiply(Matrix2D.Translate((float)-centre.X, (float)-(centre.Y + r * 0.5)), Matrix2D.RotateDegrees((float)angle)),
                            Matrix2D.Translate((float)centre.X, (float)(centre.Y + r * 0.5)));
                        dc.PushTransform(about);
                        dc.DrawRoundedRectangle(GlTheme.Brush("#ffffff"), new Pen(mark, 1.6), new Rect(centre.X - r * 0.32, centre.Y - r * 0.5, r * 0.64, r * 0.95), 2, 2);
                        dc.Pop();
                    }
                    break;
            }
            dc.Pop();

            // The name across the bottom, on a hard shadow.
            string text = Short(Kind);
            double size = 13 * _scale;
            double tw = dc.Fonts.Atlas(true, size).Measure(text, kern: true).Width;
            double lh = dc.Fonts.Atlas(true, size).LineHeight;
            var at = new Point(RenderBounds.X + (w - tw) / 2, RenderBounds.Y + h - 22 * _scale - lh);
            dc.DrawText(text, true, size, GlTheme.Brush("#000000"), new Point(at.X + 1, at.Y + 1.2));
            dc.DrawText(text, true, size, GlTheme.Brush("#ffffff"), at);
        }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            Clicked?.Invoke();
            e.Handled = true;
        }
    }
}
