using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Png;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Phase D, lane D: the deck list and the deck editor of the Linux version, used through their own boards and cards. They keep the decks in the same
/// <see cref="DeckBook"/> file as the WPF pages, so every change is read back through a book of its own, from the disk.
/// <c>WD_LANED_DIR</c> names a folder to write a picture of each page into.</summary>
public sealed class DeckPagesTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-gl-deckpages-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private DeckBook Book() => new(Pack, folder, "RoosterCat");

    // ---------------------------------------------------------------- helpers

    private sealed record Shown(UiHost Host, int W, int H);

    /// <summary>A host with the page laid out and drawn once (a board takes the mouse only once it has been drawn: it sets its look as it is drawn).</summary>
    private static UiHost Open(Element page, int w = 1280, int h = 720)
    {
        var host = new UiHost(Fonts) { Root = page };
        Draw(host, w, h);
        return host;
    }

    private static void Draw(UiHost host, int w = 1280, int h = 720) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static List<string> Texts(Element page) => Seen.Words(page).ToList();

    private static void Click(UiHost host, Element e, MouseButton button = MouseButton.Left, int w = 1280, int h = 720)
    {
        if (Seen.New) Draw(host, w, h);            // a page that has just changed is drawn before anybody can click on it
        else host.Layout(w, h);
        var p = Seen.Middle(e);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: button));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: button));
    }

    private static void Press(UiHost host, Key key) => host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));

    private static ActionButton Board(Element page, string words) => Walk(page).OfType<ActionButton>().Single(b => b.Text == words);

    /// <summary>Puts a card in view (the search box finds it) and clicks it.</summary>
    private static void TapCard(UiHost host, DeckEditor editor, string spell, MouseButton button = MouseButton.Left)
    {
        editor.Browser.SearchBox.Text = Pack.Spell(spell).Name;
        host.Layout(1280, 720);
        Click(host, editor.Browser.Live.First(l => l.Spell.Id == spell).Control, button);
    }

    private static string? Picture(string name)
    {
        string? dir = Environment.GetEnvironmentVariable("WD_LANED_DIR");
        if (string.IsNullOrEmpty(dir)) return null;
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    // ================================================================ the deck list

    [Fact]
    public void The_list_shows_the_ready_made_decks_and_a_click_picks_one()
    {
        var book = Book();
        var page = new DeckPage(book, Pack, "ice", 50);
        var host = Open(page);
        Assert.Equal(book.Ready("ice").Select(d => d.Id), page.Rows.Select(r => r.Deck.Id));

        Click(host, page.Rows.Single(r => r.Deck.Name == "Big Cold Cat").Row);
        Assert.Equal("Big Cold Cat", page.Picked.Name);
        Assert.Equal("Big Cold Cat", Book().Chosen("ice").Name);            // it was saved: another book of the same player says so
        Assert.Contains("Patient and well padded, with a lion at the end.", Texts(page));
        Assert.Contains(Texts(page), t => t.EndsWith("A PvP duel leaves them out."));
        Assert.Null(page.DeleteButton);                                      // nobody can delete a ready-made one
        Assert.Equal("Copy and change", (Seen.New ? page.CopyButton : page.ChangeButton)!.Text);
        Assert.Null(Seen.New ? page.ChangeButton : page.CopyButton);        // one board does both

        // The view changed with the pick: the gold row is the picked one, and the cards beside it are its cards.
        var deck = page.Picked;
        Assert.Equal("Big Cold Cat", Assert.Single(page.Rows, r => r.On).Deck.Name);
        if (Seen.New) Assert.Single(page.Rows, r => Seen.Fill(page, "Deck_" + r.Deck.Id) == Seen.Fill(page, "Deck_" + deck.Id));       // and it is painted in its own colour
        Assert.Equal(deck.Cards.Concat(deck.SideCards).Select(c => c.SpellId).Distinct().Count(), page.Cards!.Shown.Count);
        Assert.Contains(deck.Name, Texts(page));

        // Another school: its first ready-made deck is the one that is picked, and the list is its own.
        Click(host, page.SchoolPicks.Single(p => p.School == "storm").Pick);
        Assert.Equal(book.Ready("storm")[0].Id, page.Picked.Id);
        Assert.Equal("storm", page.School);
        Assert.Equal(book.Ready("storm").Select(d => d.Id), page.Rows.Select(r => r.Deck.Id));
        Assert.Single(page.SchoolPicks, p => p.Pick.On());
    }

    [Fact]
    public void A_copy_of_a_ready_made_deck_can_be_changed_and_deleted()
    {
        var book = Book();
        var page = new DeckPage(book, Pack, "fire", 50);
        var host = Open(page);
        Deck? wanted = null;
        page.ChangeWanted += d => wanted = d;

        Click(host, (Seen.New ? page.CopyButton : page.ChangeButton)!);       // "Copy and change"
        Assert.Equal("Hearth and Havoc 2", wanted!.Name);
        Assert.Equal(wanted.Id, book.Chosen("fire").Id);
        Assert.True(book.IsOwn(wanted));

        page = new DeckPage(book, Pack, "fire", 50);
        page.ChangeWanted += d => wanted = d;
        host = Open(page);
        Assert.Equal(11, page.Rows.Count());
        Assert.Equal("Hearth and Havoc 2", page.Rows.First().Deck.Name);     // the player's own come first
        Assert.Equal("Change this deck", Seen.New ? page.ChangeButton!.ToolTip : page.ChangeButton!.Text);
        wanted = null;
        Click(host, page.ChangeButton!);
        Assert.Equal("Hearth and Havoc 2", wanted!.Name);                    // ChangeWanted fires for an own deck

        Click(host, page.DeleteButton!);
        Assert.Single(book.Own("fire"));                                     // the first click only asks
        Assert.Equal(Seen.New ? "Really?" : "Really delete it?", page.DeleteButton!.Text);
        Click(host, page.DeleteButton!);
        Assert.Empty(Book().Own("fire"));
        Assert.Equal("Hearth and Havoc", page.Picked.Name);
        Assert.Equal(10, page.Rows.Count());
    }

    [Fact]
    public void A_new_deck_is_made_and_wanted_changed_and_a_copy_is_one_more_deck()
    {
        var book = Book();
        var page = new DeckPage(book, Pack, "death", 50);
        var host = Open(page);
        var wanted = new List<Deck>();
        page.ChangeWanted += wanted.Add;
        Assert.Contains(Texts(page), t => t.StartsWith("None for Death yet."));

        Click(host, page.NewDeckButton!);
        Assert.Equal("My Death deck", wanted.Single().Name);
        Assert.Empty(wanted.Single().Cards);
        Assert.Equal(wanted.Single().Id, Book().Own("death").Single().Id);   // on the disk at once

        // Its page: an empty deck has no cards to show, and says so.
        page = new DeckPage(book, Pack, "death", 50);
        page.ChangeWanted += wanted.Add;
        host = Open(page);
        Assert.Equal("My Death deck", page.Picked.Name);
        Assert.Null(page.Cards);
        Assert.Contains("There are no cards in this deck yet.", Texts(page));
        Click(host, page.CopyButton!);
        Assert.Equal("My Death deck 2", wanted.Last().Name);
        Assert.Equal(2, Book().Own("death").Count);
    }

    [Fact]
    public void Esc_goes_to_the_menu_or_closes_and_Back_closes()
    {
        var book = Book();
        var page = new DeckPage(book, Pack, "fire", 50);
        var host = Open(page);
        int closed = 0, menu = 0;
        page.Closed += () => closed++;
        Press(host, Key.Escape);
        Assert.Equal((1, 0), (closed, menu));                                // shown alone: Esc closes
        page.MenuWanted += () => menu++;
        Press(host, Key.Escape);
        Assert.Equal((1, 1), (closed, menu));                                // with the router listening: Esc goes to the menu
        Click(host, page.BackButton);
        Assert.Equal((2, 1), (closed, menu));
        Click(host, Board(page, "Menu"));
        Assert.Equal((2, 2), (closed, menu));
    }

    [Fact]
    public void A_long_name_is_cut_with_dots_and_the_words_say_what_the_deck_is_made_of()
    {
        var book = Book();
        var deck = book.Create("fire", "WWWWWWWWWWWWWWWWWWWWWWWW");           // the longest name there is (24 wide letters)
        var page = new DeckPage(book, Pack, "fire", 50);
        Open(page);
        var row = page.Rows.Single(r => r.Deck.Id == deck.Id);
        if (Seen.New) Assert.Contains(deck.Name, row.Words);                     // there it is written smaller until it fits
        else Assert.Contains(row.Words, w => w.EndsWith('…') && w.Length < deck.Name.Length);
        Assert.Contains("0 cards", row.Words);

        // A deck of cards: the sizes in the list and the group words under the name agree with the deck.
        var ready = book.Ready("fire")[0];
        book.Choose(ready);
        page = new DeckPage(book, Pack, "fire", 50);
        Open(page);
        Assert.Contains(DeckPage.Size(ready), page.Rows.Single(r => r.Deck.Id == ready.Id).Words);
        Assert.Contains(page.Groups(ready), page.DeckWords);
        Assert.Equal(DeckRules.Count(ready, false), ready.Cards.Sum(c => c.Copies));
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1040)]
    public void Every_ready_made_deck_can_be_looked_at_and_edited_without_the_head_outside_the_window(int w, int h)
    {
        var book = Book();
        foreach (string school in Palette.SchoolOrder)
            foreach (var deck in book.Ready(school))
            {
                book.Choose(deck);
                var page = new DeckPage(book, Pack, school, 50);
                var host = new UiHost(Fonts) { Root = page };
                host.Layout(w, h);
                var editor = new DeckEditor(book, Pack, book.Copy(deck), 50);
                var editorHost = new UiHost(Fonts) { Root = editor };
                editorHost.Layout(w, h);
                foreach (var (root, label) in new (Element, string)[] { (page, "page"), (editor, "editor") })
                    foreach (var button in Walk(root).OfType<ActionButton>().Where(b => !InScroll(b) && !InBrowser(b)))
                    {
                        var at = HoverTip.OnScreen(button);
                        Assert.True(at.Left >= 0 && at.Top >= 0 && at.Right <= w + 1e-3 && at.Bottom <= h + 1e-3, $"{label} of {deck.Name}: {button.Text} at {at}");
                    }
            }
    }

    private static bool InScroll(Element e)
    {
        for (var p = e.Parent; p is not null; p = p.Parent) if (p is ScrollViewer) return true;
        return false;
    }

    private static bool InBrowser(Element e)
    {
        for (var p = e.Parent; p is not null; p = p.Parent) if (p is CardBrowser or VersionChoice) return true;
        return false;
    }

    // ================================================================ the deck editor

    [Fact]
    public void A_new_deck_is_filled_by_clicks_and_saved_at_once()
    {
        var book = Book();
        var editor = new DeckEditor(book, Pack, book.Create("fire", "New one"), 50);
        var host = Open(editor);
        Assert.All(editor.Browser.Shown, s => Assert.Equal("fire", s.GoesInDecks ? s.SchoolId : s.Fusion!.School));
        Deck Kept() => Book().Own("fire").Single();                          // read back from the disk by another book

        // Control: the read-back sees nothing before the first click, so what it sees later is what the clicks did.
        Assert.Equal(0, DeckRules.Copies(Kept(), "fire.greasy-beetle", false));
        Assert.Contains("0 of 60 cards", Texts(editor));

        for (int i = 1; i <= 6; i++) TapCard(host, editor, "fire.greasy-beetle");
        Assert.Equal((6, ""), (DeckRules.Copies(Kept(), "fire.greasy-beetle", false), editor.Hint));
        Assert.Contains("6 of 6", Texts(editor));
        Assert.Equal("6 of 60 cards", editor.CountText);
        Assert.Equal(("fire.greasy-beetle", 6), (editor.Listed.Single().Spell.Id, editor.Listed.Single().Copies));
        TapCard(host, editor, "fire.greasy-beetle");
        Assert.Equal((6, "A deck holds 6 of one card of its own school."), (DeckRules.Copies(Kept(), "fire.greasy-beetle", false), editor.Hint));
        TapCard(host, editor, "fire.greasy-beetle", MouseButton.Right);
        Assert.Equal((5, ""), (DeckRules.Copies(Kept(), "fire.greasy-beetle", false), editor.Hint));
        Assert.Contains("5 of 60 cards", Texts(editor));

        // The boards beside the list do the same.
        var (less, more) = editor.ButtonsOf("fire.greasy-beetle")!.Value;
        if (Seen.New) TapCard(host, editor, "fire.greasy-beetle");           // no board there: a click on the card puts one in
        else Click(host, more!);
        Click(host, editor.ButtonsOf("fire.greasy-beetle")!.Value.Less);
        Click(host, editor.ButtonsOf("fire.greasy-beetle")!.Value.Less);
        Assert.Equal(4, DeckRules.Copies(Kept(), "fire.greasy-beetle", false));
        Assert.Equal("4 of 60 cards", editor.CountText);
        Assert.NotNull(less);

        // Clicks now go to the treasure cards.
        Click(host, Seen.Or(editor, "TreasureCards", () => editor.TreasurePick));
        Assert.True(editor.TreasureShown);
        Assert.Equal("0 of 25 treasure cards", editor.CountText);
        TapCard(host, editor, "fire.hot-wire-edge");
        Assert.Equal((4, 1), (DeckRules.Count(Kept(), false), DeckRules.Count(Kept(), true)));
        Assert.Equal("1 of 25 treasure cards", editor.CountText);
        Click(host, Seen.Or(editor, "MainDeck", () => editor.MainPick));
        Assert.Equal("4 of 60 cards", editor.CountText);

        // The name: tidied, and a deck always has one.
        editor.NameBox.Text = "  Hot   feet ";
        Assert.Equal("Hot feet", Kept().Name);
        editor.NameBox.Text = "";
        Assert.Equal("Hot feet", Kept().Name);

        // Taking out the last copies empties the pile again, on the disk too.
        for (int i = 0; i < 4; i++) Click(host, editor.ButtonsOf("fire.greasy-beetle")!.Value.Less);
        Assert.Equal(0, DeckRules.Count(Kept(), false));
        Assert.Contains(Texts(editor), t => t.StartsWith("No cards yet.", StringComparison.Ordinal));
        Assert.Equal(1, DeckRules.Count(Kept(), true));
    }

    [Fact]
    public void A_deck_saved_by_the_editor_is_shown_by_the_list_and_read_back_by_a_new_book_with_the_same_cards()
    {
        var book = Book();
        var made = book.Create("fire", "Round trip");
        var editor = new DeckEditor(book, Pack, made, 50);
        var host = Open(editor);
        TapCard(host, editor, "fire.greasy-beetle");
        TapCard(host, editor, "fire.greasy-beetle");
        TapCard(host, editor, "fire.hot-wire-edge");

        var disk = Book().Own("fire").Single();
        Assert.Equal((editor.Deck.Id, editor.Deck.Name, editor.Deck.School), (disk.Id, disk.Name, disk.School));      // the very deck the editor holds is what the file holds
        Assert.Equal(editor.Deck.Cards.Select(c => (c.SpellId, c.Copies)), disk.Cards.Select(c => (c.SpellId, c.Copies)));
        Assert.Equal(editor.Deck.SideCards.Select(c => (c.SpellId, c.Copies)), disk.SideCards.Select(c => (c.SpellId, c.Copies)));
        Assert.Equal(3, DeckRules.Count(disk, false));
        Assert.True(File.Exists(Directory.GetFiles(folder, "decks-*.json").Single()));

        var page = new DeckPage(Book(), Pack, "fire", 50);
        var pageHost = Open(page);
        Assert.Equal("Round trip", page.Rows.First().Deck.Name);
        Click(pageHost, page.Rows.First().Row);                                  // a click on its row picks it, and its cards are the ones beside the list
        Assert.Equal("Round trip", page.Picked.Name);
        Assert.Contains("3 cards", page.Rows.First().Words);
        Assert.Equal(2, page.Cards!.Shown.Count);                            // two different cards
        Assert.Contains("2 attacks, 1 blade or trap", page.DeckWords);      // two beetles and the blade
    }

    [Fact]
    public void Done_and_Esc_close_the_editor_and_Esc_closes_the_versions_first()
    {
        var book = Book();
        var editor = new DeckEditor(book, Pack, book.Create("fire", "Closing"), 50);
        var host = Open(editor);
        int closed = 0, menu = 0;
        editor.Closed += () => closed++;

        Click(host, editor.DoneButton);
        Assert.Equal(1, closed);
        Press(host, Key.Escape);
        Assert.Equal(2, closed);                                             // shown alone: Esc closes

        // A card with versions opens them; Esc closes only them.
        var withVersions = editor.Browser.Shown.First(s => editor.Browser.VersionsOf(s).Count > 1);
        editor.Click(withVersions);
        host.Layout(1280, 720);
        Assert.True(editor.Versions.IsOpen);
        Press(host, Key.Escape);
        Assert.False(editor.Versions.IsOpen);
        Assert.Equal(2, closed);

        editor.MenuWanted += () => menu++;
        Press(host, Key.Escape);
        Assert.Equal((2, 1), (closed, menu));                                // with the router listening: the menu
    }

    [Fact]
    public void The_versions_of_a_card_are_chosen_one_by_one_and_share_the_copy_limit()
    {
        var book = Book();
        var editor = new DeckEditor(book, Pack, book.Create("fire", "Versions"), 50);
        var host = Open(editor);
        var card = editor.Browser.Shown.First(s => s.GoesInDecks && editor.Browser.VersionsOf(s).Count > 1);
        var versions = editor.Browser.VersionsOf(card);

        editor.Click(card);
        host.Layout(1280, 720);
        Assert.True(editor.Versions.IsOpen);
        Assert.Equal(versions.Select(v => v.Id), editor.Versions.Shown.Select(v => v.Id));
        editor.Versions.Pick(versions[1]);                                   // what a click on the second card does
        Assert.Equal((0, 1), (DeckRules.Copies(editor.Deck, versions[0].Id, false), DeckRules.Copies(editor.Deck, versions[1].Id, false)));
        Assert.Equal("1", editor.Versions.BadgeOn(versions[1]));
        Assert.True(editor.Versions.IsOpen);                                 // it stays up for the next click
        Assert.Contains("1 of", editor.Versions.Words);
        Assert.Equal(1, DeckRules.Count(Book().Own("fire").Single(), false));

        // The right click on the card of the list takes the one version out that is in the deck.
        editor.RightClick(card);
        Assert.Equal(0, DeckRules.Count(editor.Deck, false));
    }

    [Fact]
    public void A_draft_deck_takes_only_the_cards_of_its_pool_and_can_change_the_school_of_the_wizard()
    {
        var pool = new Dictionary<string, int> { ["fire.greasy-beetle"] = 2, ["ice.sleet-mite"] = 1 };
        Deck? saved = null;
        var deck = DeckRules.New("draft.fire", "Draft", "fire");
        var editor = new DeckEditor(Pack, deck, 50, pool, d => saved = d);
        var host = Open(editor);
        Assert.Equal(pool.Keys.OrderBy(k => k), editor.Browser.Shown.Select(s => s.Id).OrderBy(k => k));

        TapCard(host, editor, "fire.greasy-beetle");
        TapCard(host, editor, "fire.greasy-beetle");
        Assert.Equal(2, DeckRules.Copies(saved!, "fire.greasy-beetle", false));
        TapCard(host, editor, "fire.greasy-beetle");
        Assert.Equal("You got only 2 of this card out of your packs.", editor.Hint);
        Assert.Equal(2, DeckRules.Copies(saved!, "fire.greasy-beetle", false));
        Assert.Single(editor.Browser.VersionsOf(Pack.Spell("ice.sleet-mite")));
        TapCard(host, editor, "ice.sleet-mite");
        Assert.Equal("", editor.Hint);
        TapCard(host, editor, "ice.sleet-mite");
        Assert.Equal("You got only one of this card out of your packs.", editor.Hint);

        Assert.Equal("Your wizard: Fire. 2 of 3 cards are Fire.", editor.SchoolWords);
        editor.ChangeSchool("ice");
        Assert.Equal("ice", editor.Deck.School);
        Assert.Equal("ice", saved!.School);
        Assert.Contains("Your wizard: Ice.", editor.SchoolWords);
        Assert.Single(editor.SchoolBoards, b => b.Pick.On());
        Assert.Equal("ice", editor.SchoolBoards.Single(b => b.Pick.On()).School);

        editor.Clock = "1:23";
        Assert.Contains("1:23", Texts(editor));
    }

    [Fact]
    public void An_own_deck_changes_its_school_with_the_school_boards()
    {
        // The user, 2026-12-06: the school buttons of the draft editor in the editor of an ordinary deck too.
        var book = Book();
        var deck = book.Create("fire", "Hot one");
        book.Choose(deck);
        var editor = new DeckEditor(book, Pack, deck, 50);
        var host = Open(editor);
        for (int i = 0; i < 6; i++) TapCard(host, editor, "fire.greasy-beetle");
        var ice = Pack.Spells.First(s => s.SchoolId == "ice" && s.GoesInDecks && editor.Browser.VersionsOf(s).Count == 1);
        editor.Click(ice);                                                   // not in view: the filter shows fire
        Assert.Equal("Your wizard: Fire. 6 of 7 cards are Fire.", editor.SchoolWords);
        Assert.Equal(Palette.SchoolOrder, editor.SchoolBoards.Select(b => b.School));
        Assert.Equal("fire", editor.SchoolBoards.Single(b => b.Pick.On()).School);

        Click(host, editor.SchoolBoards.Single(b => b.School == "ice").Pick);
        Draw(host);

        // The same deck, now ice, saved at once; six of a fire card are too many for an ice wizard.
        Assert.Equal((deck.Id, "ice"), (editor.Deck.Id, editor.Deck.School));
        var kept = Book().Own("ice").Single();
        Assert.Equal((deck.Id, "Hot one"), (kept.Id, kept.Name));
        Assert.Empty(Book().Own("fire"));
        Assert.Equal((DeckRules.MaxCopies, 1), (DeckRules.Copies(kept, "fire.greasy-beetle", false), DeckRules.Copies(kept, ice.Id, false)));
        Assert.Equal("2 copies taken out: a card of another school goes in 4 times at most.", editor.Hint);
        Assert.Equal("Your wizard: Ice. 1 of 5 cards are Ice.", editor.SchoolWords);
        Assert.Equal("ice", editor.SchoolBoards.Single(b => b.Pick.On()).School);
        Assert.Equal(deck.Id, Book().Chosen("ice").Id);                      // the deck in use went along

        // The cards on the left: the fusions of ice now, and ice picked in the filter.
        Assert.Equal(new[] { "ice" }, editor.Browser.PickedSchools);
        Assert.All(editor.Browser.Shown, s => Assert.Equal("ice", s.GoesInDecks ? s.SchoolId : s.Fusion!.School));
        Assert.Contains(editor.Browser.Shown, s => !s.GoesInDecks);

        // Clicks after the change go to the deck of its new school.
        TapCard(host, editor, ice.Id);
        Assert.Equal(2, DeckRules.Copies(Book().Own("ice").Single(), ice.Id, false));
    }

    [Fact]
    public void A_ready_made_deck_has_no_school_boards()
    {
        var book = Book();
        var editor = new DeckEditor(book, Pack, book.Ready("fire")[0], 50);
        Open(editor);
        Assert.Empty(editor.SchoolBoards);
        Assert.Equal("", editor.SchoolWords);
        editor.ChangeSchool("ice");                                          // nothing: it is nobody's to change
        Assert.Equal("fire", editor.Deck.School);
        Assert.Empty(Book().HomeMade);
    }

    // ================================================================ the pictures

    [Fact]
    public void The_pages_are_drawn_at_every_size_and_pictures_are_written_when_asked_for()
    {
        var book = Book();
        var deck = book.Copy(book.Ready("ice")[0]);                          // an own deck with real cards in it
        book.Choose(deck);
        foreach (var (w, h) in new[] { (1280, 720), (1920, 1080), (2560, 1040) })
        {
            var page = new DeckPage(book, Pack, "ice", 50);
            var shot = ChromeSheet.Render(page, w, h);
            Assert.Equal(w * h * 4, shot.Length);
            Assert.True(Marks(shot) > w * h / 40, $"page {w}x{h} drew too little");
            if (Picture($"deckpage-{w}x{h}.png") is { } file) PngWriter.WriteFile(file, shot, w, h);

            var editor = new DeckEditor(book, Pack, deck, 50);
            var shot2 = ChromeSheet.Render(editor, w, h);
            Assert.True(Marks(shot2) > w * h / 40, $"editor {w}x{h} drew too little");
            if (Picture($"deckeditor-{w}x{h}.png") is { } file2) PngWriter.WriteFile(file2, shot2, w, h);
        }
    }

    private static int Marks(byte[] img)
    {
        int marks = 0;
        for (int i = 0; i < img.Length; i += 4)
            if (Math.Abs(img[i] - 0x1f) + Math.Abs(img[i + 1] - 0x4a) + Math.Abs(img[i + 2] - 0x4c) > 60) marks++;
        return marks;
    }
}
