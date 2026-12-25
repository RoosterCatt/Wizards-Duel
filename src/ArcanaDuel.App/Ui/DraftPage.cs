using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>Where a player of a draft tournament opens their packs, keeps all of them, and builds their deck before the time runs out (user,
/// 2026-12-05, items 1, 1a, 1b). When the time is up the deck is what it is then; with too few cards one is built for them.</summary>
internal sealed class DraftPage : Grid
{
    private readonly ContentPack _pack;
    private readonly DraftWork _work;
    private readonly int _level;
    private readonly DuelFormat _format;
    private readonly bool _warnOnDone;
    private readonly Action _dontWarnAgain;
    private readonly ContentControl _main = new();
    private readonly TextBlock _clock = PageParts.Text("", 22, Sketch.Letters, bold: true);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private DeckEditor? _editor;

    /// <summary>The player is done, or the time ran out: the deck they enter with.</summary>
    public event Action<Deck>? Finished;
    /// <summary>Back to the tournament without finishing.</summary>
    public event Action? Closed;

    /// <param name="warnOnDone">Show the "Are you sure?" popup before finishing (user, 0.8.4.1, item 7a); false once the player ticked the box.</param>
    /// <param name="dontWarnAgain">Called when the player ticks "Do not show again": the window saves it in the settings.</param>
    public DraftPage(ContentPack pack, DraftWork work, int level, DuelFormat format, bool warnOnDone = false, Action? dontWarnAgain = null)
    {
        (_pack, _work, _level, _format) = (pack, work, level, format);
        _warnOnDone = warnOnDone;
        _dontWarnAgain = dontWarnAgain ?? (() => { });
        Background = Sketch.Felt;
        LookPage.Lay(this, PageGrounds.Tournament);
        ShowPage(Packs());
        if (!_work.Ripped)
        {
            // The packs are torn open all at once, over the page that already holds their cards (user, 2026-12-05).
            _work.Ripped = true;
            Rip = new PackRip(_work.Kinds);
            Rip.Done += () => Rip = null;
            Children.Add(Rip);
        }
        _tick.Tick += (_, _) => Tick();
        Loaded += (_, _) => { Tick(); _tick.Start(); };
        Unloaded += (_, _) => _tick.Stop();
    }

    internal DraftWork Work => _work;
    /// <summary>The packs being torn open; null once that is over.</summary>
    internal PackRip? Rip { get; private set; }
    internal DeckEditor? Editor => _editor;

    private void ShowPage(UIElement page)
    {
        Rip?.End();
        Children.Clear();
        Children.Add(page);
    }

    private void Tick()
    {
        var left = _work.Left(DateTime.UtcNow);
        string text = $"{(int)left.TotalMinutes}:{left.Seconds:00} left";
        _clock.Text = text;
        if (_editor is not null) _editor.Clock = text;
        if (left > TimeSpan.Zero) return;
        _tick.Stop();
        Finish();
    }

    /// <summary>The deck as it is, or one built out of the packs when it is not enough to play.</summary>
    internal void Finish()
    {
        var deck = _work.Deck is { } d && DeckRules.CanBePlayed(_pack, d, _format, _level) && Draft.Fits(d, _work.Pool) ? d
            : Draft.Build(_pack, _work.Pool, _work.Deck?.School ?? Draft.BestSchool(_pack, _work.Pool), _format, _level, "My draft");
        _work.Deck = deck;
        _work.Done = true;
        Finished?.Invoke(deck);
    }

    // ---- the packs ----

    private readonly ListPlaces _lists = new();

    private UIElement Packs()
    {
        var page = new Grid();
        if (NewLook.On)
        {
            LobbyPage.Loose(_clock);
            var left = _work.Left(DateTime.UtcNow);
            _clock.Text = $"{(int)left.TotalMinutes}:{left.Seconds:00} left";
            page.Children.Add(PaperView.Of(p => TournamentPages.Packs(p, new TournamentPages.PacksView(_pack, _level, _work.Kinds, _work.Packs, s => _work.Pool.Where(c => _pack.Spell(c.Key).SchoolId == s).Sum(c => c.Value), _work.Deck, _work.Done, _clock,
                (kind, _, scale, _) => new PackArt(kind, scale), () => Closed?.Invoke(), Build, CreateDeck, OnDone)), _lists));
            PageParts.LeaveOnEscape(page, () => Closed?.Invoke());
            return page;
        }
        page.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        var back = PageParts.Button("Back", "Back", () => Closed?.Invoke());
        back.Margin = new Thickness(0, 0, 18, 0);
        back.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(back);
        head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(PageParts.Text("Your packs", 28, Palette.Paper, bold: true));
        _clock.Margin = new Thickness(24, 8, 0, 0);
        (_clock.Parent as Panel)?.Children.Remove(_clock);      // from the page shown before
        head.Children.Add(_clock);
        page.Children.Add(head);

        var body = new StackPanel { Margin = new Thickness(20, 0, 20, 10) };
        body.Children.Add(PageParts.Text($"{_work.Packs.Count} packs of {Draft.CardsInPack} cards, all yours. Pick the school of your wizard, then build one deck out of these cards. "
            + "It is the deck of all your duels in this tournament. Cards of every school may go in; your wizard is the school you pick, and you can change it while you build.", 16, bottom: 8).With(t => t.TextWrapping = TextWrapping.Wrap));

        var schools = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        schools.Children.Add(PageParts.Text("Your school:", 17, Palette.Paper, bold: true).With(t => { t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 10, 0); }));
        foreach (var school in Palette.SchoolOrder)
        {
            int cards = _work.Pool.Where(p => _pack.Spell(p.Key).SchoolId == school).Sum(p => p.Value);
            var pick = new StartScreen.PickButton($"{Palette.SchoolName(school)} ({cards})", 60, $"{cards} of your cards are {Palette.SchoolName(school)}.")
            {
                On = _work.Deck?.School == school, Padding = new Thickness(10, 5, 10, 6),
            };
            pick.Tapped += () => Build(school);
            AutomationProperties.SetAutomationId(pick, $"DraftSchool{school}");
            schools.Children.Add(pick);
        }
        body.Children.Add(schools);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        if (_work.Done)
        {
            // Locked once the player is done (user, 0.8.4.1, item 7a): the draft deck can not be edited again in this draft.
            buttons.Children.Add(PageParts.Text(_work.Deck is { } locked
                ? $"Your deck is locked: {Palette.SchoolName(locked.School)} wizard, {DeckRules.Count(locked, false)} cards."
                : "Your deck is locked for this draft.", 16, Palette.Paper, bold: true).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        }
        else
        {
            if (_work.Deck is { } deck)
            {
                var edit = PageParts.Button($"Change your deck ({Palette.SchoolName(deck.School)} wizard, {DeckRules.Count(deck, false)} cards)", "DraftEdit", () => Build(deck.School));
                edit.Margin = new Thickness(0, 0, 10, 0);
                buttons.Children.Add(edit);
            }
            // No deck yet: the button opens the editor over the player's own cards (user, 2026-12-06); the deck built for them is only for when the time runs out.
            var done = _work.Deck is null ? PageParts.Button("Create deck", "DraftDone", CreateDeck, primary: true)
                : PageParts.Button("Done, enter with this deck", "DraftDone", OnDone, primary: true);
            buttons.Children.Add(done);
        }
        body.Children.Add(buttons);

        for (int i = 0; i < _work.Packs.Count; i++)
        {
            body.Children.Add(PageParts.Text($"Pack {i + 1}: {_work.Kinds[i].Name}", 17, Palette.Paper, bold: true).With(t => t.Margin = new Thickness(0, 6, 0, 3)));
            var row = new WrapPanel();
            var art = new PackArt(_work.Kinds[i], 1.2) { Margin = new Thickness(3, 3, 10, 3), VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(art);
            foreach (var spell in _work.Packs[i])
            {
                var card = new CardControl { Margin = new Thickness(3), LayoutTransform = new ScaleTransform(0.62, 0.62), Cursor = System.Windows.Input.Cursors.Help };
                card.Update(DisplayModels.Face(new CardView(0, spell, false, true), _level), selected: false);
                CardBrowser.ShowCardOnHover(card, spell, _level);
                row.Children.Add(card);
            }
            body.Children.Add(row);
        }
        var scroll = PageParts.Scroll(body, VerticalAlignment.Top);
        SetRow(scroll, 1);
        page.Children.Add(scroll);
        PageParts.LeaveOnEscape(page, () => Closed?.Invoke());
        return page;
    }

    /// <summary>"Done": the "Are you sure?" popup (user, 0.8.4.1, item 7a) unless the player turned it off; then finish and lock the deck.</summary>
    private void OnDone()
    {
        if (_warnOnDone)
        {
            var (yes, dontShow) = Sketch.AskOption(Window.GetWindow(this), "Are you sure?",
                "You won't be able to edit your deck again in this draft.", "Do not show this again", "Yes, I am done", "Keep building");
            if (dontShow) _dontWarnAgain();
            if (!yes) return;
        }
        Finish();
    }

    /// <summary>"Create deck": the editor over this player's own packs, as a school pick opens it, for the school of the cards they have most of.</summary>
    private void CreateDeck() { if (!_work.Done) Build(_work.Deck?.School ?? Draft.BestSchool(_pack, _work.Pool)); }

    private void Build(string school)
    {
        if (_work.Done) return;         // the deck is locked once the player finishes the draft (item 7a)
        // Another school keeps the cards in: the school is only who the wizard is (user, 2026-12-05). It can be changed in the editor too.
        _work.Deck = _work.Deck is null ? DeckRules.New($"draft.{school}", "My draft", school) : DeckRules.ChangeSchool(_pack, _work.Deck, school);
        _editor = new DeckEditor(_pack, _work.Deck!, _level, _work.Pool, deck => _work.Deck = deck);
        _editor.Closed += () => { _editor = null; ShowPage(Packs()); Tick(); };
        ShowPage(_editor);
        Tick();
    }
}

/// <summary>A player's draft while it goes on: their packs, the deck so far and the time. Kept by the window, so leaving the page loses nothing.</summary>
internal sealed class DraftWork
{
    /// <param name="picked">The packs the person picked, when everybody picks.</param>
    public DraftWork(ContentPack pack, DraftRules rules, string who, int level, DateTime startUtc, IReadOnlyList<PackKind>? picked = null)
    {
        Rules = rules;
        Packs = Draft.Open(pack, rules, who, level, picked);
        Kinds = rules.KindsFor(picked);
        Pool = Draft.Pool(Packs);
        EndsUtc = startUtc.AddMinutes(rules.Minutes);
    }

    public DraftRules Rules { get; }
    public IReadOnlyList<IReadOnlyList<Spell>> Packs { get; }
    public IReadOnlyList<PackKind> Kinds { get; }
    public IReadOnlyDictionary<string, int> Pool { get; }
    public DateTime EndsUtc { get; }
    public Deck? Deck { get; set; }
    public bool Done { get; set; }
    /// <summary>The packs have been torn open on the screen: that is shown once.</summary>
    public bool Ripped { get; set; }

    public TimeSpan Left(DateTime nowUtc) => EndsUtc - nowUtc is var left && left > TimeSpan.Zero ? left : TimeSpan.Zero;
}
