using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Where a player of a draft tournament opens their packs, keeps all of them, and builds their deck before the time runs out (user, 2026-12-05, items 1, 1a, 1b). When the
/// time is up the deck is what it is then; with too few cards one is built for them. The Gl2D twin of the WPF <c>DraftPage</c>, with the same events.
/// <para>Where the toolkit has no twin of what WPF uses: the page is a <see cref="ScreenPage"/> whose body holds the page that is shown (the packs or the <see cref="DeckEditor"/>) and,
/// over it, the <see cref="PackRip"/>; the clock is a toolkit <see cref="DispatcherTimer"/> that the host ticks once the page is first drawn (WPF's <c>Loaded</c>), and it stops by itself
/// when the page is no longer the one on the screen (WPF's <c>Unloaded</c>), so a page that was left cannot finish a draft later; the small cards of the packs are
/// <see cref="ScaledCard"/>s (the WPF <c>LayoutTransform</c>); the Menu button of the editor in the page asks the page's own <see cref="ScreenPage.MenuWanted"/> to take it.
/// What the player's packs hold comes from <see cref="DraftWork"/>, made from the draft's seed and the player's name: nothing here draws a card by chance.</para>
/// </summary>
public sealed class DraftPage : ScreenPage
{
    private readonly ContentPack _pack;
    private readonly DraftWork _work;
    private readonly int _level;
    private readonly DuelFormat _format;
    private readonly TextBlock _clock = PageParts.Text("", 22, Sketch.Letters, bold: true);
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly bool _warnOnDone;
    private readonly Action _dontWarnAgain;
    private DeckEditor? _editor;
    private bool _attached;

    /// <summary>The player is done, or the time ran out: the deck they enter with.</summary>
    public event Action<Deck>? Finished;
    /// <summary>Back to the tournament without finishing.</summary>
    public event Action? Closed;

    /// <param name="warnOnDone">Show the "Are you sure?" popup before finishing (user, 0.8.4.1, item 7a); false once the player ticked the box.</param>
    /// <param name="dontWarnAgain">Called when the player ticks "Do not show this again": the router saves it in the settings.</param>
    public DraftPage(ContentPack pack, DraftWork work, int level, DuelFormat format, bool warnOnDone = false, Action? dontWarnAgain = null)
    {
        Background = LookPage.Of(PageGrounds.Tournament);
        (_pack, _work, _level, _format) = (pack, work, level, format);
        _warnOnDone = warnOnDone;
        _dontWarnAgain = dontWarnAgain ?? (() => { });
        ShowPage(Packs());
        if (!_work.Ripped)
        {
            // The packs are torn open all at once, over the page that already holds their cards (user, 2026-12-05).
            _work.Ripped = true;
            Rip = new PackRip(_work.Kinds);
            Rip.Done += () => Rip = null;
            Body.Children.Add(Rip);
        }
        _tick.Tick += Tick;
    }

    internal DraftWork Work => _work;
    /// <summary>The packs being torn open; null once that is over.</summary>
    internal PackRip? Rip { get; private set; }
    internal DeckEditor? Editor => _editor;

    /// <summary>The time now. The tests set their own.</summary>
    internal Func<DateTime> Now { get; set; } = () => DateTime.UtcNow;

    /// <summary>The clock's words ("9:58 left").</summary>
    internal string ClockWords => _clock.Text;

    /// <summary>The boards of the schools on the packs page (a pick builds a deck of that school), in the order of the schools.</summary>
    internal IReadOnlyList<(string School, Element Pick)> SchoolPicks => _schoolPicks;
    private readonly List<(string School, Element Pick)> _schoolPicks = new();

    /// <summary>The "Done" or "Create deck" board; null once the deck is locked (item 7a).</summary>
    internal ActionButton DoneButton { get; private set; } = null!;

    /// <summary>The "Change your deck" board; null while there is no deck yet.</summary>
    internal ActionButton? EditButton { get; private set; }

    /// <summary>The Back board of the packs page.</summary>
    internal ActionButton BackButton { get; private set; } = null!;

    /// <summary>[old look] The cards of the packs on the page, in order.</summary>
    internal IReadOnlyList<ScaledCard> Cards => _cards;
    private readonly List<ScaledCard> _cards = new();

    /// <summary>The packs on the page, in order.</summary>
    internal IReadOnlyList<PackArt> PackArts => _packArts;
    private readonly List<PackArt> _packArts = new();

    protected override void Leave() => Closed?.Invoke();

    private void ShowPage(Element page)
    {
        Rip?.End();
        Body.Children.Clear();
        Body.Children.Add(page);
        OwnerHost?.InvalidateLayout();
        if (page is not DeckEditor) OwnerHost?.SetFocus(this);
    }

    public override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        Attach();
    }

    /// <summary>The clock starts running once the page is on a screen (WPF <c>Loaded</c>).</summary>
    private void Attach()
    {
        if (_attached || OwnerHost is not { } host) return;
        _attached = true;
        ShowClock();
        host.Run(_tick);
    }

    /// <summary>Whether this page is the one on the screen (the root of the host's tree is this page's root).</summary>
    private bool IsShown()
    {
        if (OwnerHost?.Root is not { } root) return false;
        Element top = this;
        while (top.Parent is { } up) top = up;
        return ReferenceEquals(top, root);
    }

    /// <summary>Writes the time that is left; gives it.</summary>
    private TimeSpan ShowClock()
    {
        var left = _work.Left(Now());
        string text = $"{(int)left.TotalMinutes}:{left.Seconds:00} left";
        PageParts.Say(_clock, text);
        if (_editor is not null) _editor.Clock = text;
        return left;
    }

    internal void Tick()
    {
        if (!IsShown()) { _tick.Stop(); return; }       // the page was left: nothing is finished for it
        if (ShowClock() > TimeSpan.Zero) return;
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
        _tick.Stop();
        Finished?.Invoke(deck);
    }

    // ---- the packs ----

    private readonly ListPlaces _lists = new();

    private PackArt PutArt(PackArt art)
    {
        _packArts.Add(art);
        return art;
    }

    private Element Packs()
    {
        _schoolPicks.Clear();
        _cards.Clear();
        _packArts.Clear();
        var page = new Grid();
        if (NewLook.On)
        {
            LobbyPage.Loose(_clock);
            ShowClock();
            page.Children.Add(PaperView.Of(p => TournamentPages.Packs(p, new TournamentPages.PacksView(_pack, _level, _work.Kinds, _work.Packs, s => _work.Pool.Where(c => _pack.Spell(c.Key).SchoolId == s).Sum(c => c.Value), _work.Deck, _work.Done, _clock,
                (kind, _, scale, _) => PutArt(new PackArt(kind, scale)), () => Closed?.Invoke(), Build, CreateDeck, OnDone)), out var made, _lists));
            BackButton = made.Buttons["Back"];
            if (made.Buttons.TryGetValue("DraftDone", out var done)) DoneButton = done;
            EditButton = made.Buttons.GetValueOrDefault("DraftEdit");
            foreach (string s in Palette.SchoolOrder) if (made.Spots.TryGetValue($"DraftSchool{s}", out var tile)) _schoolPicks.Add((s, tile));
            return page;
        }
        page.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        page.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        BackButton = PageParts.Button("Back", () => Closed?.Invoke());
        BackButton.Margin = new Thickness(0, 0, 18, 0);
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(BackButton);
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(menu);
        head.Children.Add(PageParts.Heading("Your packs", 28));
        _clock.Margin = new Thickness(24, 8, 0, 0);
        (_clock.Parent as Panel)?.Children.Remove(_clock);      // from the page shown before
        head.Children.Add(_clock);
        Grid.SetRow(head, 0);
        page.Children.Add(head);

        var about = PageParts.Text($"{_work.Packs.Count} packs of {Draft.CardsInPack} cards, all yours. Pick the school of your wizard, then build one deck out of these cards. "
            + "It is the deck of all your duels in this tournament. Cards of every school may go in; your wizard is the school you pick, and you can change it while you build.", 16, bottom: 8);
        var body = new StackPanel { Margin = new Thickness(20, 0, 20, 10) };
        body.Children.Add(about);

        var schools = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
        var yours = PageParts.Text("Your school:", 17, Palette.Paper, bold: true);
        yours.VerticalAlignment = VerticalAlignment.Center;
        yours.Margin = new Thickness(0, 0, 10, 0);
        schools.Children.Add(yours);
        foreach (var school in Palette.SchoolOrder)
        {
            int cards = _work.Pool.Where(p => _pack.Spell(p.Key).SchoolId == school).Sum(p => p.Value);
            var pick = new PickButton($"{Palette.SchoolName(school)} ({cards})", 60, $"{cards} of your cards are {Palette.SchoolName(school)}.")
            {
                On = _work.Deck?.School == school, Padding = new Thickness(10, 5, 10, 6),
            };
            string chosen = school;
            pick.Tapped += () => Build(chosen);
            _schoolPicks.Add((school, pick));
            schools.Children.Add(pick);
        }
        body.Children.Add(schools);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        EditButton = null;
        if (_work.Done)
        {
            // Locked once the player is done (user, 0.8.4.1, item 7a): the draft deck can not be edited again in this draft.
            var locked = PageParts.Text(_work.Deck is { } kept
                ? $"Your deck is locked: {Palette.SchoolName(kept.School)} wizard, {DeckRules.Count(kept, false)} cards."
                : "Your deck is locked for this draft.", 16, Palette.Paper, bold: true);
            locked.VerticalAlignment = VerticalAlignment.Center;
            buttons.Children.Add(locked);
            DoneButton = null!;
        }
        else
        {
            if (_work.Deck is { } deck)
            {
                EditButton = PageParts.Button($"Change your deck ({Palette.SchoolName(deck.School)} wizard, {DeckRules.Count(deck, false)} cards)", () => Build(deck.School));
                EditButton.Margin = new Thickness(0, 0, 10, 0);
                buttons.Children.Add(EditButton);
            }
            // No deck yet: the board opens the editor over the player's own cards (user, 2026-12-06); the deck built for them is only for when the time runs out.
            DoneButton = _work.Deck is null ? PageParts.Button("Create deck", CreateDeck, primary: true)
                : PageParts.Button("Done, enter with this deck", OnDone, primary: true);
            buttons.Children.Add(DoneButton);
        }
        body.Children.Add(buttons);

        for (int i = 0; i < _work.Packs.Count; i++)
        {
            var title = PageParts.Text($"Pack {i + 1}: {_work.Kinds[i].Name}", 17, Palette.Paper, bold: true);
            title.Margin = new Thickness(0, 6, 0, 3);
            body.Children.Add(title);
            var row = new WrapPanel();
            var art = new PackArt(_work.Kinds[i], 1.2) { Margin = new Thickness(3, 3, 10, 3), VerticalAlignment = VerticalAlignment.Center };
            _packArts.Add(art);
            row.Children.Add(art);
            foreach (var spell in _work.Packs[i])
            {
                var card = new ScaledCard(spell, _level, 0.62) { Margin = new Thickness(3) };
                CardBrowser.ShowCardOnHover(card, spell, _level);
                _cards.Add(card);
                row.Children.Add(card);
            }
            body.Children.Add(row);
        }
        var scroll = PageParts.Scroll(body, VerticalAlignment.Top);
        Grid.SetRow(scroll, 1);
        page.Children.Add(scroll);
        return page;
    }

    /// <summary>"Done": the "Are you sure?" popup (user, 0.8.4.1, item 7a) unless the player turned it off; then finish and lock the deck. The popup answers through a callback (a toolkit has no blocking box).</summary>
    private void OnDone()
    {
        if (!_warnOnDone) { Finish(); return; }
        Sketch.AskOption(Over, "Are you sure?", "You won't be able to edit your deck again in this draft.", "Do not show this again", "Yes, I am done", "Keep building",
            answered: (yes, dontShow) =>
            {
                if (dontShow) _dontWarnAgain();
                if (yes) Finish();
            });
    }

    /// <summary>The "Done" board was pressed (for the shots and the tests).</summary>
    internal void AskDone() => OnDone();

    /// <summary>"Create deck": the editor over this player's own packs, as a school pick opens it, for the school of the cards they have most of.</summary>
    private void CreateDeck() { if (!_work.Done) Build(_work.Deck?.School ?? Draft.BestSchool(_pack, _work.Pool)); }

    private void Build(string school)
    {
        if (_work.Done) return;         // the deck is locked once the player finishes the draft (item 7a)
        // Another school keeps the cards in: the school is only who the wizard is (user, 2026-12-05). It can be changed in the editor too.
        _work.Deck = _work.Deck is null ? DeckRules.New($"draft.{school}", "My draft", school) : DeckRules.ChangeSchool(_pack, _work.Deck, school);
        var editor = new DeckEditor(_pack, _work.Deck!, _level, _work.Pool, deck => _work.Deck = deck);
        _editor = editor;
        editor.Closed += () => { _editor = null; ShowPage(Packs()); ShowClock(); };
        editor.MenuWanted += () => GoToMenu();      // the Menu button of the editor goes to the main screen as this page's own does
        ShowPage(editor);
        ShowClock();
    }
}

/// <summary>A player's draft while it goes on: their packs, the deck so far and the time. Kept by the router, so leaving the page loses nothing. What is in the packs comes
/// from <see cref="Draft.Open"/> (the draft's seed and the player's name), so the same player of the same draft has the same cards on every computer.</summary>
public sealed class DraftWork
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
