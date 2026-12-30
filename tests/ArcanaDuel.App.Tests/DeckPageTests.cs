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

/// <summary>The deck list and the deck editor, used through their own buttons and cards.</summary>
public sealed class DeckPageTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-deckpage-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static ContentPack Pack => SampleContent.StarterPack;
    private DeckBook Book() => new(Pack, _folder, "RoosterCat");

    private static T Open<T>(T page, double w = 1280, double h = 720) where T : FrameworkElement
    {
        Sta.Layout(page, w, h);
        return page;
    }

    private static IEnumerable<T> All<T>(FrameworkElement page) where T : DependencyObject
    {
        page.UpdateLayout();
        return Sta.Descendants(page).OfType<T>();
    }

    private static void Press(FrameworkElement page, string id) =>
        All<FrameworkElement>(page).Single(b => AutomationProperties.GetAutomationId(b) == id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static bool Has(FrameworkElement page, string id) => All<FrameworkElement>(page).Any(b => AutomationProperties.GetAutomationId(b) == id);

    private static void Tap(UIElement element, MouseButton button = MouseButton.Left) =>
        Sta.Tap(element, button);

    private static void TapCard(DeckEditor editor, string spell, MouseButton button = MouseButton.Left)
    {
        editor.Browser.SearchField.Text = Pack.Spell(spell).Name;       // the search box: so that the card is in view
        Sta.Layout(editor, 1280, 720);
        Tap(editor.Browser.Live.Single(l => l.Spell.Id == spell).Control, button);
    }

    private static string[] Texts(FrameworkElement page) => Sta.Words(page).ToArray();

    /// <summary>The decks of the list, in either look.</summary>
    private static (string Id, FrameworkElement Row)[] Rows(DeckPage page) => ArcanaDuel.Art.NewLook.On
        ? Sta.Ids(Open(page), "Deck_").Select(i => (i["Deck_".Length..], Sta.Part(page, i)!)).ToArray() : All<DeckPage.DeckRow>(page).Select(r => (r.Deck.Id, (FrameworkElement)r)).ToArray();

    [Fact]
    public void The_list_shows_the_ready_made_decks_and_a_click_picks_one()
    {
        Sta.Run(() =>
        {
            var book = Book();
            var page = Open(new DeckPage(book, Pack, "ice", 50));
            Assert.Equal(book.Ready("ice").Select(d => d.Id), Rows(page).Select(r => r.Id));
            Tap(Rows(page).Single(r => r.Id == book.Ready("ice").Single(d => d.Name == "Big Cold Cat").Id).Row);
            Assert.Equal("Big Cold Cat", page.Picked.Name);
            Assert.Equal("Big Cold Cat", Book().Chosen("ice").Name);
            Assert.Contains("Patient and well padded, with a lion at the end.", Texts(page));
            Assert.Contains(Texts(page), t => t.EndsWith("A PvP duel leaves them out."));
            Assert.False(Has(page, "DeleteDeck"));                      // nobody can delete a ready-made one

            Tap(All<FrameworkElement>(page).Single(p => AutomationProperties.GetAutomationId(p) == "DecksStorm"));
            Assert.Equal(book.Ready("storm")[0].Id, page.Picked.Id);
        });
    }

    [Fact]
    public void A_copy_of_a_ready_made_deck_can_be_changed_and_deleted()
    {
        Sta.Run(() =>
        {
            var book = Book();
            var page = Open(new DeckPage(book, Pack, "fire", 50));
            Deck? wanted = null;
            page.ChangeWanted += d => wanted = d;
            Press(page, "CopyDeck");
            Assert.Equal("Hearth and Havoc 2", wanted!.Name);
            Assert.Equal(wanted.Id, book.Chosen("fire").Id);

            page = Open(new DeckPage(book, Pack, "fire", 50));
            Assert.Equal(11, Rows(page).Length);
            Press(page, "DeleteDeck");
            Assert.Single(book.Own("fire"));                            // the first click only asks
            Press(page, "DeleteDeck");
            Assert.Empty(Book().Own("fire"));
            Assert.Equal("Hearth and Havoc", page.Picked.Name);
            Assert.Equal(10, Rows(page).Length);
        });
    }

    /// <summary>What the page says of the school of the wizard; in the new look under the mouse.</summary>
    internal static string SchoolWords(DeckEditor editor) => ArcanaDuel.Art.NewLook.On ? (string)Sta.Part(editor, "WizardSchoolWords")!.ToolTip : Texts(editor).First(t => t.StartsWith("Your wizard", StringComparison.Ordinal));

    private static FrameworkElement SchoolPick(DeckEditor editor, string school) =>
        All<FrameworkElement>(editor).Single(p => AutomationProperties.GetAutomationId(p) == $"WizardSchool{school}");

    [Fact]
    public void An_own_deck_changes_its_school_with_the_school_buttons()
    {
        // The user, 2026-12-06: the school buttons of the draft editor in the editor of an ordinary deck too.
        Sta.Run(() =>
        {
            var book = Book();
            var deck = book.Create("fire", "Hot one");
            book.Choose(deck);
            var editor = Open(new DeckEditor(book, Pack, deck, 50));
            for (int i = 0; i < 6; i++) TapCard(editor, "fire.greasy-beetle");
            var ice = Pack.Spells.First(s => s.SchoolId == "ice" && s.GoesInDecks && editor.Browser.VersionsOf(s).Count == 1);
            editor.Click(ice);                                             // not in view: the filter shows fire
            Assert.Equal("Your wizard: Fire. 6 of 7 cards are Fire.", SchoolWords(editor));
            Assert.True(Sta.On(SchoolPick(editor, "fire")));
            Assert.Equal(7, All<FrameworkElement>(editor).Count(p => AutomationProperties.GetAutomationId(p).StartsWith("WizardSchool", StringComparison.Ordinal) && !AutomationProperties.GetAutomationId(p).EndsWith("Words", StringComparison.Ordinal)));

            Tap(SchoolPick(editor, "ice"));
            Sta.Layout(editor, 1280, 720);

            // The same deck, now ice, saved at once; six of a fire card are too many for an ice wizard.
            Assert.Equal((deck.Id, "ice"), (editor.Deck.Id, editor.Deck.School));
            var kept = Book().Own("ice").Single();
            Assert.Equal((deck.Id, "Hot one"), (kept.Id, kept.Name));
            Assert.Empty(Book().Own("fire"));
            Assert.Equal((DeckRules.MaxCopies, 1), (DeckRules.Copies(kept, "fire.greasy-beetle", false), DeckRules.Copies(kept, ice.Id, false)));
            Assert.Equal("2 copies taken out: a card of another school goes in 4 times at most.", editor.Hint);
            Assert.Equal("Your wizard: Ice. 1 of 5 cards are Ice.", SchoolWords(editor));
            Assert.True(Sta.On(SchoolPick(editor, "ice")));
            Assert.False(Sta.On(SchoolPick(editor, "fire")));
            Assert.Equal(deck.Id, Book().Chosen("ice").Id);              // the deck in use went along

            // The cards on the left: the fusions of ice now, and ice picked in the filter.
            Assert.Equal(new[] { "ice" }, editor.Browser.PickedSchools);
            Assert.All(editor.Browser.Shown, s => Assert.Equal("ice", s.GoesInDecks ? s.SchoolId : s.Fusion!.School));
            Assert.Contains(editor.Browser.Shown, s => !s.GoesInDecks);

            // Clicks after the change go to the deck of its new school.
            TapCard(editor, ice.Id);
            Assert.Equal(2, DeckRules.Copies(Book().Own("ice").Single(), ice.Id, false));
        });
    }

    [Fact]
    public void A_click_of_the_mouse_reaches_both_pages_of_the_book()
    {
        // The two pages lie over each other, each as large as the window: what is under the mouse has to be the place that is seen there, not the empty page over it. The other tests raise the click on the place itself.
        // CONTROL: a background on the grid of the right page, and every place of the left one fails.
        using var look = Sta.NewOne();
        Sta.Run(() =>
        {
            var book = Book();
            var editor = Open(new DeckEditor(book, Pack, book.Create("fire", "New one"), 50));
            TapCard(editor, "fire.greasy-beetle");
            Sta.Layout(editor, 1280, 720);
            foreach (string id in new[] { "TreasureCards", "WizardSchoolice", "PipSchoolstorm", "Lessfire.greasy-beetle", "ClearDeck", "Tab_ice", "KindAttack", "Pips1", "Done" })
            {
                var part = Sta.Part(editor, id)!;
                var box = Sta.Box(editor, part);
                var hit = System.Windows.Media.VisualTreeHelper.HitTest(editor, new Point(box.X + box.Width / 2, box.Y + box.Height / 2))?.VisualHit;
                Assert.True(hit is not null && (hit == part || part.IsAncestorOf(hit)), $"{id}: the mouse is over {hit}");
            }
        });
    }

    [Fact]
    public void A_ready_made_deck_has_no_school_buttons()
    {
        Sta.Run(() =>
        {
            var book = Book();
            var editor = Open(new DeckEditor(book, Pack, book.Ready("fire")[0], 50));
            Assert.DoesNotContain(All<FrameworkElement>(editor), p => AutomationProperties.GetAutomationId(p).StartsWith("WizardSchool", StringComparison.Ordinal));
            Assert.DoesNotContain(Texts(editor), t => t.StartsWith("Your wizard", StringComparison.Ordinal));
            editor.ChangeSchool("ice");                                    // nothing: it is nobody's to change
            Assert.Equal("fire", editor.Deck.School);
            Assert.Empty(Book().HomeMade);
        });
    }

    [Fact]
    public void A_new_deck_is_filled_by_clicks_and_saved_at_once()
    {
        Sta.Run(() =>
        {
            var book = Book();
            var editor = Open(new DeckEditor(book, Pack, book.Create("fire", "New one"), 50));
            Assert.All(editor.Browser.Shown, s => Assert.Equal("fire", s.GoesInDecks ? s.SchoolId : s.Fusion!.School));
            Deck Kept() => Book().Own("fire").Single();

            for (int i = 1; i <= 6; i++) TapCard(editor, "fire.greasy-beetle");
            Assert.Equal((6, ""), (DeckRules.Copies(Kept(), "fire.greasy-beetle", false), editor.Hint));
            Assert.Contains("6 of 6", Texts(editor));
            TapCard(editor, "fire.greasy-beetle");
            Assert.Equal((6, "A deck holds 6 of one card of its own school."), (DeckRules.Copies(Kept(), "fire.greasy-beetle", false), editor.Hint));
            TapCard(editor, "fire.greasy-beetle", MouseButton.Right);
            Assert.Equal((5, ""), (DeckRules.Copies(Kept(), "fire.greasy-beetle", false), editor.Hint));
            Assert.Contains("5 of 60 cards", Texts(editor));

            // The buttons beside the list do the same.
            if (ArcanaDuel.Art.NewLook.On)                                 // [new look] a square for every copy, a click on any of them takes one out
            {
                Assert.True(Has(editor, "Lessfire.greasy-beetle.5"));
                Tap(Sta.Part(editor, "Lessfire.greasy-beetle.3")!);
                Assert.False(Has(editor, "Lessfire.greasy-beetle.5"));
            }
            else
            {
                Press(editor, "Morefire.greasy-beetle");
                Press(editor, "Lessfire.greasy-beetle");
                Press(editor, "Lessfire.greasy-beetle");
            }
            Assert.Equal(4, DeckRules.Copies(Kept(), "fire.greasy-beetle", false));

            // Clicks now go to the treasure cards.
            Tap(All<FrameworkElement>(editor).Single(p => AutomationProperties.GetAutomationId(p) == "TreasureCards"));
            TapCard(editor, "fire.hot-wire-edge");
            Assert.Equal((4, 1), (DeckRules.Count(Kept(), false), DeckRules.Count(Kept(), true)));
            Assert.Contains("1 of 25 treasure cards", Texts(editor));

            var name = All<TextBox>(editor).Single(t => AutomationProperties.GetAutomationId(t) == "DeckName");
            name.Text = "  Hot   feet ";
            Assert.Equal("Hot feet", Kept().Name);
            name.Text = "";
            Assert.Equal("Hot feet", Kept().Name);                      // a deck always has a name
        });
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(2560, 1040)]
    public void Every_ready_made_deck_can_be_looked_at_and_edited_without_anything_outside_the_window(int w, int h)
    {
        Sta.Run(() =>
        {
            var book = Book();
            foreach (string school in Palette.SchoolOrder)
            {
                foreach (var deck in book.Ready(school))
                {
                    book.Choose(deck);
                    var page = Open(new DeckPage(book, Pack, school, 50), w, h);
                    var editor = Open(new DeckEditor(book, Pack, book.Copy(deck), 50), w, h);
                    var listed = new[] { (FrameworkElement)page, editor }.SelectMany(All<ScrollViewer>).SelectMany(Sta.Descendants).ToHashSet();       // what a list does not show yet can be scrolled to
                    foreach (var button in All<ButtonBase>(page).Concat(All<ButtonBase>(editor).Where(b => !AutomationProperties.GetAutomationId(b).Contains('.'))).Where(b => !listed.Contains(b)))
                    {
                        var root = Sta.Descendants(page).Contains(button) ? (FrameworkElement)page : editor;
                        var at = button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize));
                        Assert.True(at.Left >= 0 && at.Top >= 0 && at.Right <= w && at.Bottom <= h, $"{deck.Name}: {AutomationProperties.GetAutomationId(button)} at {at}");
                    }
                }
            }
        });
    }

    private static MouseWheelEventArgs Wheel(int delta) => new(Mouse.PrimaryDevice, 0, delta) { RoutedEvent = Mouse.MouseWheelEvent };

    [Fact]
    public void The_mouse_wheel_scrolls_a_number_or_level_pick_but_never_changes_its_value()
    {
        // User, 0.8.4.1, item 13: the wheel over a pack-count or level picker used to step the value. It must only scroll the page now.
        Sta.Run(() =>
        {
            var packs = Open(new NumberPick(4, 1, 8, "Packs", "how many packs"));
            int changes = 0;
            packs.Changed += _ => changes++;
            packs.RaiseEvent(Wheel(120));
            packs.RaiseEvent(Wheel(-120));
            Assert.Equal(4, packs.Value);
            Assert.Equal(0, changes);                        // the wheel did nothing
            Tap(All<FrameworkElement>(packs).Single(b => AutomationProperties.GetAutomationId(b) == "PacksHigher"));
            Assert.Equal(5, packs.Value);                    // the control: the + button still steps it, so a wheel step would have shown

            var level = Open(new StartScreen.LevelPick { Level = 50 });
            int levelChanges = 0;
            level.Changed += _ => levelChanges++;
            level.RaiseEvent(Wheel(120));
            level.RaiseEvent(Wheel(-120));
            Assert.Equal(50, level.Level);
            Assert.Equal(0, levelChanges);
            Tap(All<FrameworkElement>(level).Single(b => AutomationProperties.GetAutomationId(b) == "LevelHigher"));
            Assert.NotEqual(50, level.Level);                // the control
        });
    }

    [Fact]
    public void The_deck_editor_chooses_the_starting_pip_school_and_keeps_it_on_the_deck()
    {
        // User, 0.8.4.1, item 15/BH: when the level grants school pips, the editor lets you pick the school the wizard starts collecting pips for.
        Sta.Run(() =>
        {
            var book = Book();
            var editor = Open(new DeckEditor(book, Pack, book.Create("fire", "Pips"), 50));
            Assert.True(editor.GrantsSchoolPips);            // level 50 grants school pips
            Assert.Null(editor.Deck.FirstPipSchool);

            Tap(All<FrameworkElement>(editor).Single(p => AutomationProperties.GetAutomationId(p) == "PipSchoolice"));
            Assert.Equal("ice", editor.Deck.FirstPipSchool);
            // Clicking the chosen one again clears it (the control: the toggle is live, so the set above was real).
            Tap(All<FrameworkElement>(editor).Single(p => AutomationProperties.GetAutomationId(p) == "PipSchoolice"));
            Assert.Null(editor.Deck.FirstPipSchool);
        });
    }
}
