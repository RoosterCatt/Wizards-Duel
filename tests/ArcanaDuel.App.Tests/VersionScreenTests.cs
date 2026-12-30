using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Other versions of a card on the screen: the letter, the choice in the deck editor and while fusing, friends that are picked.</summary>
public sealed class VersionScreenTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-versions-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly Seat Me = new(0, 0);
    private const string Wurm = "balance.dune-skipper", Hug = "life.buffet-for-everyone.b", Night = "fire.meteor-at-midnight";

    private static void Click(UIElement element, MouseButton button = MouseButton.Left) =>
        Sta.Tap(element, button);

    private static string[] Texts(DependencyObject root) => Sta.Words(root).ToArray();

    private static FrameworkElement Version(DependencyObject root, string letter) =>
        Sta.Descendants(root).OfType<FrameworkElement>().Single(e => AutomationProperties.GetAutomationId(e) == $"Version{letter}");

    private static CardControl Card(Spell spell, bool treasure = false)
    {
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(1, spell, treasure, true), 50), false);
        Sta.Layout(card, CardControl.CardWidth, CardControl.CardHeight);
        return card;
    }

    [Fact]
    public void Every_card_with_versions_has_its_letter_and_they_share_one_picture() => Sta.Run(() =>
    {
        Assert.Equal(["A", "B", "C"], new[] { Wurm, Wurm + ".b", Wurm + ".c" }.Select(id => Card(Pack.Spell(id)).Letter!));
        Assert.Equal("B", Card(Pack.Spell(Wurm + ".b"), treasure: true).Letter);
        Assert.Null(Card(Pack.Spell("fire.hot-wire-edge")).Letter);
        foreach (var v in Pack.Spells.Where(s => s.Version is not null))
            Assert.Equal(v.VersionOf, DisplayModels.Face(new CardView(1, v, false, true), 50).SpellId);
    });

    // ---- the deck editor ----

    private void Edit(string school, Action<DeckEditor, Func<string, CardBrowserPlace>> then) => Sta.Run(() =>
    {
        foreach (var (w, h) in new[] { (1280, 720), (2560, 1040) })
        {
            if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
            var book = new DeckBook(Pack, _folder, "RoosterCat");
            var editor = new DeckEditor(book, Pack, book.Create(school, "New one"), 50);
            Sta.Layout(editor, w, h);
            then(editor, name =>
            {
                editor.Browser.SearchField.Text = name;
                Sta.Layout(editor, w, h);
                var live = editor.Browser.Live.Single(l => l.Spell.Name == name);
                return new CardBrowserPlace(live.Spell, live.Control);
            });
        }
    });

    private sealed record CardBrowserPlace(Spell Spell, FrameworkElement Control);

    [Fact]
    public void One_click_shows_the_versions_and_the_next_puts_one_in() => Edit("balance", (editor, find) =>
    {
        string[] Rows() => editor.Deck.Cards.Select(c => $"{c.Copies} {c.SpellId}").ToArray();
        var place = find("Dune Skipper");
        Assert.Equal("3 versions", Sta.Descendants(place.Control).OfType<CardControl>().Single().Banner);
        Click(place.Control);
        Assert.Empty(editor.Deck.Cards);                                        // nothing is in yet
        Assert.True(editor.Versions.IsOpen);
        Assert.Equal([Wurm, Wurm + ".b", Wurm + ".c"], editor.Versions.Shown.Select(s => s.Id));
        Assert.Equal("Click one to put it in, right click to take it out. 0 of 6, all versions together.", editor.Versions.Words);

        // All three are inside the window, beside each other.
        Sta.Layout(editor, editor.ActualWidth, editor.ActualHeight);
        double before = -1;
        foreach (string letter in new[] { "A", "B", "C" })
        {
            var card = Version(editor, letter);
            var box = card.TransformToAncestor(editor).TransformBounds(new Rect(0, 0, card.ActualWidth, card.ActualHeight));
            Assert.True(box.Left > before && box.Right <= editor.ActualWidth && box.Top >= 0 && box.Bottom <= editor.ActualHeight, $"{letter}: {box}");
            before = box.Right;
        }

        foreach (string letter in new[] { "B", "B", "C", "A", "A", "B" }) Click(Version(editor, letter));
        Assert.Equal(["3 balance.dune-skipper.b", "1 balance.dune-skipper.c", "2 balance.dune-skipper"], Rows());
        Assert.Equal(("2", "3", "1"), (editor.Versions.BadgeOn(Pack.Spell(Wurm)), editor.Versions.BadgeOn(Pack.Spell(Wurm + ".b")), editor.Versions.BadgeOn(Pack.Spell(Wurm + ".c"))));
        Click(Version(editor, "C"));
        Assert.Equal("A deck holds 6 of one card of its own school, all versions together.", editor.Versions.Words);
        Click(Version(editor, "B"), MouseButton.Right);
        Assert.Equal("2 balance.dune-skipper.b", Rows()[0]);
        Assert.Contains("5 of 6, all versions together.", editor.Versions.Words);

        Click(editor.Versions);                                                 // beside the cards
        Assert.False(editor.Versions.IsOpen);
        place = find("Dune Skipper");
        Assert.Contains("5 of 6", Texts(place.Control));
        var names = Texts(editor);
        if (ArcanaDuel.Art.NewLook.On)                                          // the book: a square for each version, with its letter
            foreach (string id in new[] { Wurm, Wurm + ".b", Wurm + ".c" }) Assert.NotNull(Sta.Part(editor, "Less" + id));
        else foreach (string name in new[] { "Dune Skipper A", "Dune Skipper B", "Dune Skipper C" }) Assert.Contains(name, names);
        Click(place.Control, MouseButton.Right);                                // three versions are in: which one goes has to be said
        Assert.True(editor.Versions.IsOpen);
        Assert.Equal(5, DeckRules.Count(editor.Deck, false));
    });

    [Fact]
    public void A_right_click_takes_the_only_version_out_and_a_card_without_versions_goes_in_at_once() => Edit("fire", (editor, find) =>
    {
        Click(find("Hot Wire Edge").Control);
        Assert.False(editor.Versions.IsOpen);
        Assert.Equal(1, DeckRules.Count(editor.Deck, false));

        Click(find("Ember Plume").Control);
        Click(Version(editor, "B"));
        editor.Versions.Close();
        Click(find("Ember Plume").Control, MouseButton.Right);
        Assert.False(editor.Versions.IsOpen);
        Assert.Equal(0, DeckRules.FamilyCopies(editor.Deck, "fire.ember-plume", false));
    });

    [Fact]
    public void Versions_go_into_the_treasure_too() => Edit("fire", (editor, find) =>
    {
        editor.ShowPile(true);
        Click(find("Ember Plume").Control);
        Click(Version(editor, "B"));
        Click(Version(editor, "B"));
        Assert.Equal((0, 2), (DeckRules.Count(editor.Deck, false), DeckRules.Copies(editor.Deck, "fire.ember-plume.b", true)));
    });

    // ---- all cards ----

    [Fact]
    public void The_large_card_goes_from_version_to_version() => Sta.Run(() =>
    {
        var page = new CardPage(Pack.Spells, 50, Pack);
        Sta.Layout(page, 1280, 720);
        page.ShowLarge(Pack.Spell(Wurm));
        foreach (string letter in new[] { "B", "C", "A" })
        {
            Sta.Layout(page, 1280, 720);
            Click(Sta.Descendants(page).OfType<StartScreen.PickButton>().Single(b => b.Text.Contains($"Version {letter}")));
            Sta.Layout(page, 1280, 720);
            var spell = Pack.Spells.Single(s => s.Family == Wurm && s.Letter == letter);
            foreach (string line in CardText.LineTexts(spell)) Assert.Contains(line, Texts(page));
            Assert.Contains("All its versions share their copies in a deck", Texts(page));
        }
    });

    // ---- fusing ----

    private static void Duel(string school, Deck deck, int size, Action<DuelSession, DuelScreen> then) => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, new DuelChoices
        {
            PlayerSchool = school, OpponentSchool = "ice", Format = DuelFormat.PvPAlternating, Seed = 3, Difficulty = Difficulty.Easy, Level = 130, SideSize = size,
            Decks = new Dictionary<string, Deck> { [school] = deck },
        });
        var screen = new DuelScreen();
        screen.Begin(session, PlaySpeed.Instant);
        ToTurn(session, screen);
        then(session, screen);
        screen.Stop();
    });

    private static void ToTurn(DuelSession session, DuelScreen screen)
    {
        Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal), TimeSpan.FromSeconds(30)), screen.InfoText);
        Sta.Layout(screen, 1280, 720);
    }

    private static CardControl InHand(DuelScreen screen, int id) => Sta.Descendants(screen).OfType<CardControl>().First(c => c.CardId == id);

    [Fact]
    public void Whoever_fuses_clicks_the_version()
    {
        var f = Pack.Spell(Night).Fusion!;
        Duel(f.School, DeckRules.New("mine", "Mine", f.School) with { Cards = [new DeckCard(f.A, 4), new DeckCard(f.B, 4)] }, 1, (session, screen) =>
        {
            void Two()
            {
                var hand = session.View.Hand;
                Click(InHand(screen, hand.First(c => c.Spell.Id == f.A).Id));
                Click(InHand(screen, hand.First(c => c.Spell.Id == f.B).Id));
                Sta.Layout(screen, 1280, 720);
            }
            Two();
            Assert.Equal(["A", "B"], Sta.Descendants(screen).OfType<VersionChoice>().Single().Shown.Select(s => s.Letter!));
            Assert.Equal(7, session.View.Hand.Count);                           // nothing is made yet
            Click(Version(screen, "B"));
            Assert.True(Sta.Pump(() => session.View.Hand.Any(c => c.Spell.Id == Night + ".b"), TimeSpan.FromSeconds(10)), screen.InfoText);
            ToTurn(session, screen);
            Assert.False(Sta.Descendants(screen).OfType<VersionChoice>().Single().IsOpen);
            Assert.Equal("B", InHand(screen, session.View.Hand.First(c => c.Spell.Id == Night + ".b").Id).Letter);

            Two();                                                              // and once more, but not after all
            Click(Sta.Descendants(screen).OfType<VersionChoice>().Single());
            Assert.False(Sta.Descendants(screen).OfType<VersionChoice>().Single().IsOpen);
            Assert.Equal(6, session.View.Hand.Count);
        });
    }

    // ---- friends that are picked ----

    [Fact]
    public void Friends_are_picked_like_enemies() => Duel("life", DeckRules.New("mine", "Mine", "life") with { Cards = [new DeckCard(Hug, 4), new DeckCard("life.friendship-bracelet", 4)] }, 3, (session, screen) =>
    {
        WizardBadge Plate(Seat seat) => Sta.Descendants(screen).OfType<WizardBadge>().Single(b => b.Seat == seat);
        CombatButton Cast() => Sta.Descendants(screen).OfType<CombatButton>().Single(b => b.Text.StartsWith("Cast", StringComparison.Ordinal));
        while (session.View.Hand.All(c => c.Spell.Id != Hug || !c.CanPay))
        {
            Assert.True(session.Pass().Accepted);
            Sta.Pump(() => !session.IsChoosing, TimeSpan.FromSeconds(5));
            ToTurn(session, screen);
        }
        var cast = new List<DuelStep.Cast>();
        screen.StepBegun += s => { if (s is DuelStep.Cast c && c.Caster == Me) cast.Add(c); };
        Click(InHand(screen, session.View.Hand.First(c => c.Spell.Id == Hug && c.CanPay).Id));
        Sta.Layout(screen, 1280, 720);
        Assert.False(Cast().IsEnabled);
        Click(Plate(new Seat(1, 0)));                                           // not a friend
        Assert.False(Cast().IsEnabled);
        Click(Plate(new Seat(0, 1)));
        Click(Plate(Me));
        Assert.True(Plate(Me).IsPicked);
        Assert.Equal("Cast on 2", Cast().Text);
        Cast().RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(Sta.Pump(() => cast.Count > 0, TimeSpan.FromSeconds(20)), screen.InfoText);
        if (cast[0].Outcome == CastOutcome.Resolved) Assert.Equal(new[] { Me, new Seat(0, 1) }, cast[0].Hits.Select(h => h.Target).OrderBy(x => x.Position));
    });
}
