using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>A tournament, alone or with others. Before it starts: the rules (the host's to set), the wizards you enter with, and who is in it.
/// Then: how everybody stands and the duels of every round. The host starts each round. It only shows the <see cref="Lobby"/> and passes
/// clicks on.</summary>
internal sealed class TournamentScreen : LobbyPage
{
    private readonly Lobby _lobby;
    private readonly HostLobby? _host;
    private readonly DeckBook? _decks;
    private readonly string?[] _schools = new string?[TournamentRules.ManyLives];

    private readonly Grid _body = new();
    // One ScrollViewer kept across refreshes so the host's scroll position survives a lobby change (user, 0.8.4.1, item 5); only its
    // content is swapped. A fresh ScrollViewer each refresh would snap back to the top.
    private readonly ScrollViewer _scroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false,
        Resources = { [typeof(System.Windows.Controls.Primitives.ScrollBar)] = CardBrowser.BarStyle() },
    };
    private readonly Grid _scrollInner = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _hint = PageParts.Text("", 16);
    private readonly ActionButton _go;
    private readonly ActionButton _end;

    /// <param name="schools">The schools of the wizards the player entered with last time; null = random.</param>
    public TournamentScreen(Lobby lobby, IReadOnlyList<string?> schools, Func<IReadOnlyList<LocalAddress>>? findAddresses = null, DeckBook? decks = null)
    {
        _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
        _host = lobby as HostLobby;
        _decks = decks;
        for (int i = 0; i < _schools.Length && i < schools.Count; i++) _schools[i] = Palette.IsMainSchool(schools[i]) ? schools[i] : null;
        Background = Sketch.Felt;
        LookPage.Lay(this, PageGrounds.Tournament);

        if (NewLook.On)
        {
            (_go, _end) = (new ActionButton(""), new ActionButton(""));
            Layers(lobby, findAddresses);
            PageParts.LeaveOnEscape(this, Leave);
            Refresh();
            return;
        }
        _go = PageParts.Button("", "TournamentGo", Go, primary: true);
        _go.FontSize = 18;
        _go.Padding = new Thickness(26, 9, 26, 10);
        _go.IsDefault = true;
        _end = PageParts.Button("End the tournament", "EndTournament", () => _host?.EndTournament());
        _end.Margin = new Thickness(0, 0, 14, 0);
        _end.VerticalAlignment = VerticalAlignment.Center;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.Margin = new Thickness(16, 0, 0, 0);
        _hint.MaxWidth = 460;

        foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
            RowDefinitions.Add(new RowDefinition { Height = height });
        string title = _host is { IsAlone: true } ? "Tournament" : _host is not null ? "Your tournament" : $"{_lobby.State.People.First(p => p.IsHost).Name}'s tournament";
        Children.Add(Head(title, lobby, findAddresses));
        SceneBackdrop.ScaleWithWindow(this, _body);
        SetRow(_body, 1);
        Children.Add(_body);
        _scroll.Content = _scrollInner;     // added to the body once; Show swaps the inner content so the scroll offset survives a refresh (item 5)
        _body.Children.Add(_scroll);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Children = { _end, _go, _hint } };
        var bar = new Border
        {
            Background = Theme.FeltDeep, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(0, 1.5, 0, 0),
            Padding = new Thickness(16, 10, 16, 12), Child = row,
        };
        SceneBackdrop.ScaleWithWindow(bar, row);
        SetRow(bar, 2);
        Children.Add(bar);
        PageParts.LeaveOnEscape(this, Leave);
        Refresh();
    }

    /// <summary>The schools of the player's wizards as they are picked now.</summary>
    internal IReadOnlyList<string?> Schools => _schools.ToArray();

    internal string HintText => _hint.Text;

    /// <summary>Where the page is scrolled, and a way to scroll it: the item-5 test checks the offset survives a refresh.</summary>
    internal double ScrollOffset => _scroll.VerticalOffset;
    internal void ScrollTo(double offset) => _scroll.ScrollToVerticalOffset(offset);

    /// <summary>The player wants their packs of a draft.</summary>
    public event Action? DraftWanted;

    /// <summary>The deck the player built in the draft, given by the window.</summary>
    internal Deck? DraftDeck { get; set; }
    /// <summary>The packs the player picked, when everybody picks (user, 2026-12-05). Kept by the window.</summary>
    internal List<PackKind> DraftPicks { get; set; } = new();
    /// <summary>The player has opened their packs: the picks can not change any more.</summary>
    internal bool DraftOpened { get; set; }

    /// <summary>The player's packs as pictures; while they pick, the empty places and the kinds to pick from.</summary>
    private FrameworkElement PacksRow(DraftRules draft, bool picking, int level)
    {
        var all = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        const double scale = 0.62;
        var mine = new WrapPanel();
        var kinds = picking ? (IReadOnlyList<PackKind>)DraftPicks : draft.KindsFor(DraftPicks.Count == draft.Packs ? DraftPicks : null);
        for (int i = 0; i < draft.Packs; i++)
        {
            if (i < kinds.Count)
            {
                var art = new PackArt(kinds[i], scale).WithPreview(_lobby.Cards, level);
                art.Margin = new Thickness(0, 0, 6, 6);
                AutomationProperties.SetAutomationId(art, $"MyPack{i}");
                if (picking)
                {
                    int at = i;
                    art.MouseRightButtonDown += (_, e) => { Unpick(at); e.Handled = true; };
                    art.MouseLeftButtonDown += (_, e) => { Unpick(at); e.Handled = true; };
                }
                mine.Children.Add(art);
            }
            else
                mine.Children.Add(new Border
                {
                    Width = PackArt.PackWidth * scale, Height = PackArt.PackHeight * scale, Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(5),
                    BorderBrush = Theme.Brush("#8fb3a8"), BorderThickness = new Thickness(1.6), Background = Theme.Brush("#1d3a3a"),
                    Child = PageParts.Text($"{i + 1}", 18, "#8fb3a8", bold: true).With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; }),
                });
        }
        all.Children.Add(PageParts.Text(picking ? $"Your packs: {DraftPicks.Count} of {draft.Packs} picked. Click one to put it back." : "Your packs", 15, Palette.Paper, 3, bold: true));
        all.Children.Add(mine);
        if (!picking) return all;

        all.Children.Add(PageParts.Text($"Click a pack of {Draft.CardsInPack} cards to take it:", 15, Palette.Paper, 3, bold: true));
        var choices = new WrapPanel();
        foreach (var kind in draft.Kinds)
        {
            var art = new PackArt(kind, scale).WithPreview(_lobby.Cards, level);
            art.Margin = new Thickness(0, 0, 6, 6);
            art.Cursor = System.Windows.Input.Cursors.Hand;
            AutomationProperties.SetAutomationId(art, $"TakePack{kind.Theme}{kind.School}");
            art.MouseLeftButtonDown += (_, e) => { Take(kind); e.Handled = true; };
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
        if (why is not null) _hint.Text = why;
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

    private void Show(LobbyState state)
    {
        if (state.Tournament is not { } rules) return;      // the window shows the other page next
        if (NewLook.On) { LayTournament(state, rules); return; }
        // Keep the one ScrollViewer and only swap its content, so a lobby change (which calls Refresh) leaves the host's scroll where it was
        // (user, 0.8.4.1, item 5). Restoring the saved offset covers the moment before the new content is measured.
        double offset = _scroll.VerticalOffset;
        _scrollInner.VerticalAlignment = state.Standing is null ? VerticalAlignment.Center : VerticalAlignment.Top;
        _scrollInner.Children.Clear();
        _scrollInner.Children.Add(state.Standing is { } standing ? Standings(standing, state) : Before(state, rules));
        if (offset > 0) _scroll.ScrollToVerticalOffset(offset);

        _end.Visibility = _host is not null && state.IsTournamentOn ? Visibility.Visible : Visibility.Collapsed;
        _end.SetReason(state.People.Any(p => p.InDuel) ? "Somebody is in a duel now." : null);
        _go.Visibility = _host is not null || state.Standing is not { IsOver: false } ? Visibility.Visible : Visibility.Collapsed;
        string hostName = state.People.FirstOrDefault(p => p.IsHost)?.Name ?? "the host";
        string? why = null;
        if (_host is null)
        {
            bool ready = _lobby.Me.Ready;
            _go.Content = ready ? "I am not ready" : "I am ready";
            _hint.Text = state.IsTournamentOn ? $"{Mine(state)}Waiting for {(state.WhyNotNextRound() is null ? $"{hostName} to start the next round" : "the round to end")}."
                : ready ? $"Waiting for {hostName} to start." : "Say when you are ready.";
        }
        else if (state.Standing is null)
        {
            why = state.WhyNotStart();
            _go.Content = "Start the tournament";
            _hint.Text = why ?? (_host.IsAlone ? "" : "Everybody is ready.");
        }
        else if (state.Standing.IsOver)
        {
            _go.Content = "New tournament";
            _hint.Text = "";
        }
        else
        {
            why = state.WhyNotNextRound();
            _go.Content = $"Start round {state.Standing.Round + 1}";
            _hint.Text = why ?? Mine(state);
        }
        _go.SetReason(why);
    }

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
        Lay(p => { if (state.Standing is { } standing) TournamentPages.Standings(p, View(), standing); else TournamentPages.Before(p, View(), rules); }, enter: "TournamentGo");
    }

    private readonly Dictionary<string, double> _scrolled = new();
    private LobbyState? _shown;

    private object PackOf(PackKind kind, string id, double scale, Action? click)
    {
        var art = new PackArt(kind, scale).WithPreview(_lobby.Cards, _lobby.State.Level);
        AutomationProperties.SetAutomationId(art, id);
        if (click is null) return art;
        art.Cursor = System.Windows.Input.Cursors.Hand;
        art.MouseLeftButtonDown += (_, e) => { e.Handled = true; click(); };
        art.MouseRightButtonDown += (_, e) => { if (id.StartsWith("MyPack", StringComparison.Ordinal)) { e.Handled = true; click(); } };
        return art;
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

    private UIElement Before(LobbyState state, TournamentRules rules)
    {
        var (left, rulesBody) = PageParts.Panel("Rules", 372);
        left.VerticalAlignment = VerticalAlignment.Top;
        // The host edits the rules, but not once the draft opens or the tournament is on (user, 0.8.4.1, item 14/BG): then the read-only list.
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

        if (_lobby.GearWords is { } gear) rulesBody.Children.Add(PageParts.Text(gear, 15, Palette.Paper, 5).With(t => t.TextWrapping = TextWrapping.Wrap));       // task 6.4

        var (mine, body) = PageParts.Panel(rules.Draft is not null ? "Your draft" : rules.RandomWizards ? "Random wizards" : rules.Lives == 1 ? "Your wizard" : "Your three wizards", 792);
        if (rules.Draft is { } draft)
        {
            body.Children.Add(PageParts.Text($"Everybody opens {draft.Packs} packs of {Draft.CardsInPack} cards and keeps them all"
                + (draft.PlayersPick ? ", and picks which ones. " : ". ") + $"You have {draft.Minutes} minutes from opening them to build one deck, "
                + "the deck of all your duels here. Without one, a deck is built for you out of your packs. Rest the mouse on a pack to see cards it can hold.",
                15, bottom: 8).With(t => t.TextWrapping = TextWrapping.Wrap));
            // The packs open for everybody at once once every player is draft-ready (user, 0.8.4.1, item 7): until then you pick and ready up.
            bool opened = state.DraftStartUtc is not null;
            bool picking = draft.PlayersPick && !opened;
            if (picking) DraftPicks.RemoveAll(k => !draft.Kinds.Contains(k));
            if (DraftPicks.Count > draft.Packs) DraftPicks.RemoveRange(draft.Packs, DraftPicks.Count - draft.Packs);
            body.Children.Add(PacksRow(draft, picking, state.Level));
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            if (opened)
            {
                var open = PageParts.Button(DraftDeck is null ? "Open your packs" : "Look at your packs and deck", "OpenPacks", () => DraftWanted?.Invoke(), primary: DraftDeck is null);
                row.Children.Add(open);
                if (DraftDeck is { } deck)
                    row.Children.Add(PageParts.Text($"Your deck: {Palette.SchoolName(deck.School)}, {DeckRules.Count(deck, false)} cards.", 16, Palette.Paper)
                        .With(t => { t.Margin = new Thickness(14, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; }));
            }
            else
            {
                bool allPicked = !draft.PlayersPick || DraftPicks.Count == draft.Packs;
                var ready = PageParts.Button(_lobby.Me.DraftReady ? "I am not ready" : "Ready to open the packs", "DraftReady",
                    () => _lobby.SetDraftReady(!_lobby.Me.DraftReady), primary: !_lobby.Me.DraftReady);
                if (!allPicked) ready.SetReason($"Pick {PageParts.Count(draft.Packs - DraftPicks.Count, "more pack")} first.");
                row.Children.Add(ready);
                int readyNow = state.People.Count(p => p.DraftReady);
                row.Children.Add(PageParts.Text(_lobby.Me.DraftReady
                        ? $"Waiting for everybody: {readyNow} of {state.People.Count} ready. The packs open for all of you together."
                        : "When everybody is ready, all your packs open at once and the timer starts.", 15, Palette.Paper)
                    .With(t => { t.Margin = new Thickness(14, 0, 0, 0); t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 360; }));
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
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { left, right } };
    }

    /// <summary>The people of a solo tournament, and computers for the entrants nobody takes. Up to 32 names: past 16 the chips shrink to a name and a dot.</summary>
    private UIElement PlayersPanel(LobbyState state)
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
    private UIElement Chip(LobbyPerson? person, LobbyState state, bool compact, double width = 176)
    {
        string colour = person is null ? PageParts.Quiet : person.Id == _lobby.MyId ? Sketch.Letters : Palette.Paper;
        bool asked = person is { IsHost: false } && state.IsPlace(person.Place);
        var name = PageParts.Text(person?.Name ?? "Computer", compact ? 15 : 16, colour, bold: person is not null);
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
            var dot = new System.Windows.Shapes.Ellipse { Width = 9, Height = 9, Margin = new Thickness(6, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, Fill = Theme.Brush(person!.Ready ? "#a6e3a0" : "#4d6b6b"), ToolTip = person.Ready ? "ready" : "not ready yet" };
            DockPanel.SetDock(dot, Dock.Right);
            line.Children.Add(dot);
        }
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.ToolTip = name.Text;
        line.Children.Add(name);
        return line;
    }

    /// <summary>The teams of a team tournament (GI-GL): who is on each, a board to join one or leave it, and for the host the board that draws everybody's team again.
    /// The empty places of a team are the computers that fill them when it starts; people with no team yet are put on one with room then.</summary>
    private UIElement TeamsPanel(LobbyState state, TournamentRules rules)
    {
        int size = rules.TeamSize, count = TeamCount(state, size);
        var (who, body) = PageParts.Panel("Teams", 792);
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        if (_host is not null)
        {
            var shuffle = PageParts.Button("Shuffle teams", "ShuffleTeams", () => _host.ShuffleTeams());
            shuffle.FontSize = 14;
            shuffle.Padding = new Thickness(12, 4, 12, 5);
            shuffle.VerticalAlignment = VerticalAlignment.Center;
            shuffle.SetReason(state.RulesLocked ? "The teams are fixed once the draft opens." : null);
            DockPanel.SetDock(shuffle, Dock.Right);
            head.Children.Add(shuffle);
        }
        head.Children.Add(PageParts.Text($"{count} teams of {size}. Pick a team to join. Computers take the places nobody has.", 15, Palette.Paper)
            .With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.TextWrapping = TextWrapping.Wrap; }));
        body.Children.Add(head);

        var teams = new WrapPanel();
        for (int i = 0; i < count; i++) teams.Children.Add(TeamCard(i, state, size));
        body.Children.Add(teams);

        var loose = state.People.Where(p => p.Team is not { } t || t < 0 || t >= count).ToArray();
        if (loose.Length > 0)
        {
            body.Children.Add(PageParts.Text("No team yet: put on a team with room when it starts", 14, bottom: 3).With(t => t.Margin = new Thickness(0, 8, 0, 3)));
            var chips = new WrapPanel();
            foreach (var person in loose) chips.Children.Add(Chip(person, state, compact: true));
            body.Children.Add(chips);
        }
        return who;
    }

    /// <summary>One team: its name, who is on it, a computer for each empty place, and a board to join it (or leave it, when it is yours).</summary>
    private UIElement TeamCard(int index, LobbyState state, int size)
    {
        var members = state.People.Where(p => p.Team == index).ToArray();
        bool mine = _lobby.Me.Team == index;
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 3) };
        var pick = PageParts.Button(mine ? "Leave" : "Join", $"Team{index + 1}Pick", () => _lobby.PickTeam(mine ? null : index));
        pick.FontSize = 13;
        pick.Padding = new Thickness(9, 2, 9, 3);
        pick.VerticalAlignment = VerticalAlignment.Center;
        pick.SetReason(!mine && members.Length >= size ? "This team is full." : null);
        DockPanel.SetDock(pick, Dock.Right);
        head.Children.Add(pick);
        head.Children.Add(PageParts.Text($"Team {index + 1}", 16, mine ? Sketch.Letters : Palette.Paper, bold: true).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        var inside = new StackPanel();
        inside.Children.Add(head);
        for (int i = 0; i < size; i++) inside.Children.Add(Chip(i < members.Length ? members[i] : null, state, compact: true, width: 148));
        var card = new Border
        {
            Child = inside, Width = 178, Margin = new Thickness(0, 2, 6, 6), Padding = new Thickness(8, 5, 4, 4), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.4),
            BorderBrush = mine ? Theme.Brush(Sketch.Rim) : Theme.Brush("#3a6e6f"), Background = Theme.Brush("#2f6162"),
        };
        AutomationProperties.SetAutomationId(card, $"Team{index + 1}");
        AutomationProperties.SetName(card, $"Team {index + 1}: {string.Join(", ", members.Select(m => m.Name))}");
        return card;
    }

    private UIElement WizardRow(int index, int of, LobbyState state)
    {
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
            var tile = new StartScreen.SchoolTile(school)
            {
                Width = 66, Padding = new Thickness(1, 5, 1, 5), Margin = new Thickness(2),
                On = string.Equals(school, _schools[index], StringComparison.OrdinalIgnoreCase),
            };
            tile.Tapped += () =>
            {
                _schools[index] = school;
                TakeDecks();
            };
            AutomationProperties.SetAutomationId(tile, $"Wizard{index + 1}{Palette.SchoolName(school ?? "random")}");
            row.Children.Add(tile);
        }
        if (_decks is not null)
        {
            var deck = new StartScreen.DeckButton { Width = 150, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            string? school = _schools[index];
            deck.Show(school is null ? null : _decks.Chosen(school), "A random one", _decks.Problem(school, state.Format, state.Level));
            deck.Click += (_, _) => WantDecks(school ?? Palette.SchoolOrder[0]);
            AutomationProperties.SetAutomationId(deck, $"Wizard{index + 1}Deck");
            row.Children.Add(deck);
        }
        return row;
    }

    private void AddRules(Panel body, LobbyState state, TournamentRules rules)
    {
        void Group<T>(string caption, T now, Action<T> set, params (T Value, string Text, string Id, string? Tip)[] items)
        {
            body.Children.Add(PageParts.Text(caption, 14, bottom: 3));
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };      // a row that is too long for the panel goes on below (the team counts)
            foreach (var (value, text, id, tip) in items)
            {
                var pick = new StartScreen.PickButton(text, 46, tip) { Padding = new Thickness(13, 5, 13, 6), On = EqualityComparer<T>.Default.Equals(value, now) };
                pick.Tapped += () => set(value);
                AutomationProperties.SetAutomationId(pick, id);
                row.Children.Add(pick);
            }
            body.Children.Add(row);
        }
        // Alone, or in teams of 2, 3 or 4 (GI-GL): the same for the whole tournament.
        Group("People in a team", rules.TeamSize, n => _host!.SetTournament(rules with { TeamSize = n }),
            (1, "Alone", "TeamSize1", "Everybody fights on their own."), (2, "2", "TeamSize2", "Teams of two: two against two."),
            (3, "3", "TeamSize3", "Teams of three: three against three."), (4, "4", "TeamSize4", "Teams of four: four against four."));
        if (rules.TeamSize > 1)
            Group("Teams", TeamCount(state, rules.TeamSize), n => _host!.SetTournamentSize(n),
                TeamCounts(rules.TeamSize).Where(n => n * rules.TeamSize >= state.People.Count).Select(n => (n, $"{n}", $"Teams{n}", (string?)"Computers take the places nobody has.")).ToArray());
        else
            Group("Players", SoloCount(state), n =>
                {
                    if (n <= 2 * DuelChoices.MaxSide) SetRules(size: n);       // up to 16 the duel's side size follows, as it always did
                    _host!.SetTournamentSize(n);                                // the size itself is the tournament's own, up to 32
                },
                new[] { 2, 4, 6, 8, 2 * DuelChoices.MaxSide, Tournament.MaxEntrants }.Where(n => n >= state.People.Count).Select(n => (n, $"{n}", $"Players{n}", (string?)"Computers take the places nobody has.")).ToArray());
        Group("Lives", rules.Lives, n => _host!.SetTournament(rules with { Lives = n }),
            (1, "1 life", "Lives1", "One loss and you are out."), (3, "3 lives", "Lives3", "Everybody brings three wizards. One that loses is out."));
        // Picked, random or a draft (user, 2026-12-05, item 1).
        int how = rules.Draft is not null ? 2 : rules.RandomWizards ? 1 : 0;
        Group("Wizards", how, n => _host!.SetTournament(n switch
            {
                1 => rules with { RandomWizards = true, Draft = null },
                2 => rules with { RandomWizards = false, Draft = rules.Draft ?? DefaultDraft(state.Level) },
                _ => rules with { RandomWizards = false, Draft = null },
            }),
            (0, "You pick", "WizardsPicked", "Everybody picks their schools and decks."),
            (1, "Random", "WizardsRandom", "A new random wizard with a random deck for every duel."),
            (2, "Draft", "WizardsDraft", "Everybody opens packs of cards and builds one deck out of them."));
        if (rules.Draft is { } draft)
        {
            // Any number of packs (user, 2026-12-05).
            body.Children.Add(PageParts.Text("Packs each", 14, bottom: 3));
            var packs = new NumberPick(draft.Packs, Draft.MinPacks, Draft.MaxPacks, "Packs", $"How many packs of {Draft.CardsInPack} cards everybody gets.")
                { Margin = new Thickness(0, 0, 0, 8) };
            packs.Changed += n => _host!.SetTournament(rules with { Draft = draft with { Packs = n } });
            body.Children.Add(packs);
            Group("Who picks the packs", draft.PlayersPick, p => _host!.SetTournament(rules with { Draft = draft with { PlayersPick = p } }),
                (false, "Given in turn", "PacksInTurn", "Everybody gets the kinds below in turn."),
                (true, "Each player", "PacksPicked", "Everybody picks their own packs out of the kinds below. Computers get them in turn."));
            Group("Minutes to build", draft.Minutes, n => _host!.SetTournament(rules with { Draft = draft with { Minutes = n } }),
                Draft.MinuteChoices.Select(n => (n, $"{n}", $"Minutes{n}", (string?)null)).ToArray());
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
                var pick = new StartScreen.PickButton(text, 40, tip) { On = on, Padding = new Thickness(9, 4, 9, 5), Margin = new Thickness(0, 0, 5, 5) };
                pick.Tapped += () =>
                {
                    var next = on ? draft.Kinds.Where(k => k != kind).ToArray() : draft.Kinds.Append(kind).ToArray();
                    if (next.Length > 0) _host!.SetTournament(rules with { Draft = draft with { Kinds = next } });
                };
                AutomationProperties.SetAutomationId(pick, $"Pack{kind.Theme}{kind.School}");
                kinds.Children.Add(pick);
            }
            body.Children.Add(kinds);
            body.Children.Add(PageParts.Text("Level of the school packs", 14, bottom: 3));
            var packLevel = new StartScreen.LevelPick { Level = schoolLevel, Margin = new Thickness(0, 0, 0, 8) };
            packLevel.Changed += n => _host!.SetTournament(rules with
            {
                Draft = draft with { Kinds = draft.Kinds.Select(k => k.Theme == PackTheme.School ? k with { Level = WizardLevels.Fit(n) } : k).ToArray() },
            });
            body.Children.Add(packLevel);
        }
        Group("Match", state.Format, f => SetRules(format: f),
            (DuelFormat.PvE, "PvE", "TournamentPvE", "Each side takes its turns together."),
            (DuelFormat.PvPAlternating, "PvP", "TournamentPvP", "Turns alternate between the sides."));
        body.Children.Add(PageParts.Text("Level", 14, bottom: 3));
        var level = new StartScreen.LevelPick { Level = state.Level, Margin = new Thickness(0, 0, 0, 8) };
        level.Changed += n => SetRules(level: n);
        body.Children.Add(level);
        Group("Computer wizards", state.Difficulty, d => SetRules(difficulty: d),
            (Difficulty.Easy, "Easy", "TournamentEasy", "They play simply."), (Difficulty.Medium, "Medium", "TournamentMedium", "They think ahead."),
            (Difficulty.Hard, "Hard", "TournamentHard", "They think ahead and read how you play."));
    }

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

    private UIElement Standings(TournamentState t, LobbyState state)
    {
        var page = new StackPanel();
        int? my = MyTeam(t);
        bool team = t.Rules.TeamSize > 1;
        if (t.Champion is { } champion)
            page.Children.Add(new Border
            {
                Background = Theme.Brush(champion.Id == my ? "#2f7a39" : Palette.Felt2), BorderBrush = Theme.Brush(Sketch.Rim), BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(12), Padding = new Thickness(36, 5, 36, 9), Margin = new Thickness(0, 4, 0, 6),
                HorizontalAlignment = HorizontalAlignment.Center,
                Child = PageParts.Text(champion.Id == my ? (team ? "Your team wins the tournament!" : "You win the tournament!") : $"{champion.Name} wins the tournament!", 32, Palette.Paper, bold: true),
            });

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
        page.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { left, rounds } });
        if (Watchable(_lobby, state) is { } watch)
        {
            watch.HorizontalAlignment = HorizontalAlignment.Center;
            page.Children.Add(watch);
        }
        return page;
    }

    private UIElement EntrantRow(Entrant e, LobbyState state, int? my)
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
            else if (i == e.Lost && e.Place is null) medal.BorderBrush = Theme.Brush(Sketch.Rim);
            medal.ToolTip = $"{(school is null ? "A life" : Palette.SchoolName(school))}{(i < e.Lost ? ", out" : i == e.Lost ? ", fights now" : ", waits")}";
            lives.Children.Add(medal);
        }
        DockPanel.SetDock(lives, Dock.Right);
        row.Children.Add(lives);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = PageParts.Text(e.Name, 16, e.Id == my ? Sketch.Letters : Palette.Paper, bold: true);
        name.TextWrapping = TextWrapping.NoWrap;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        words.Children.Add(name);
        // A team (GI-GL): who is on it, and how many of its lives are left. Its id is the team's, so "in a duel now" asks about its members.
        if (e.Members is { } members)
            words.Children.Add(PageParts.Text(string.Join(", ", members.Select(m => m.Name)), 13, Palette.Paper).With(t => { t.TextWrapping = TextWrapping.Wrap; t.MaxWidth = 250; t.ToolTip = t.Text; }));
        string how = e.Place is { } place ? place == 1 ? "winner" : $"out, place {place}"
            : e.Members is { } on ? on.Any(m => m.IsPerson && state.People.Any(p => p.Id == m.Id && p.InDuel)) ? "in a duel now" : ""
            : e.IsPerson ? state.People.Any(p => p.Id == e.Id && p.InDuel) ? "in a duel now" : "" : "computer";
        string left = e.Members is not null && e.Place is null ? $", {(e.LivesLeft == 1 ? "1 life" : $"{e.LivesLeft} lives")} left" : "";
        words.Children.Add(PageParts.Text($"{e.Won} won, {e.Lost} lost{left}{(how.Length > 0 ? $", {how}" : "")}", 13));
        row.Children.Add(words);
        return row;
    }

    private UIElement MatchRow(TournamentMatch m, TournamentState t, int? my)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

        UIElement Side(int id, string? school, bool right)
        {
            var e = t.Find(id)!;
            bool lost = m.Winner is { } w && w != id;
            var name = PageParts.Text(e.IsPerson ? e.Name : e.Name.Split(' ')[0], 15, id == my ? Sketch.Letters : Palette.Paper, bold: !lost);
            name.VerticalAlignment = VerticalAlignment.Center;
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.TextAlignment = right ? TextAlignment.Right : TextAlignment.Left;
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
            SetColumn(free, 1);
            SetColumnSpan(free, 2);
            grid.Children.Add(free);
            return grid;
        }
        var middle = PageParts.Text(m.Winner is null ? "fights" : m.Winner == m.A ? "beat" : "lost to", 14, m.Winner is null ? Sketch.Letters : PageParts.Quiet);
        middle.Margin = new Thickness(8, 0, 8, 0);
        middle.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(middle, 1);
        grid.Children.Add(middle);
        var other = Side(b, m.SchoolB, right: true);
        SetColumn(other, 2);
        grid.Children.Add(other);
        return grid;
    }
}
