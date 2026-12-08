using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The deck editor of the Linux version shows what the minions of a card cast (a "Spells" board on the card in the list, user fix 4): the same panel as All cards
/// and the duel, and the deck is not touched by it. Both ways to make the editor (the player's deck book and a draft pool) get it. The twin of the WPF
/// <c>MinionDeckEditorTests</c>.</summary>
public sealed class MinionDeckEditorTests : IDisposable
{
    private const string Minion = "fire.sir-toasts-a-lot", Plain = "fire.spark", Other = "fire.greasy-beetle";
    private const string CloseWords = "Click anywhere or press Esc to close.";

    private readonly string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-gl-minioneditor-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private static Deck WithBoth(Deck deck) => deck with { Cards = [new DeckCard(Minion, 1), new DeckCard(Plain, 2)] };

    private (DeckEditor Editor, UiHost Host) FromBook()
    {
        var book = new DeckBook(Pack, folder, "RoosterCat");
        var deck = WithBoth(book.Create("fire", "Minions"));
        book.Update(deck);
        return Open(new DeckEditor(book, Pack, deck, 50));
    }

    private static (DeckEditor Editor, UiHost Host) Draft(List<Deck> saved)
    {
        var pool = new Dictionary<string, int> { [Minion] = 1, [Plain] = 2 };
        return Open(new DeckEditor(Pack, WithBoth(DeckRules.New("draft.fire", "Draft", "fire")), 50, pool, saved.Add));
    }

    /// <summary>A host with the page laid out and drawn once (a board takes the mouse only once it has been drawn).</summary>
    private static (DeckEditor, UiHost) Open(DeckEditor editor)
    {
        var host = new UiHost(Fonts) { Root = editor };
        Draw(host);
        return (editor, host);
    }

    private static void Draw(UiHost host, int w = 1280, int h = 720) => Draw2DSurface.RenderRgba(w, h, c => { host.Layout(w, h); host.Render(c); });

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static List<string> Texts(Element page) => Walk(page).OfType<TextBlock>().Select(t => t.Text).ToList();

    private static void Click(UiHost host, Element e, MouseButton button = MouseButton.Left)
    {
        Draw(host);
        var p = new Point(e.RenderBounds.X + e.RenderBounds.Width / 2, e.RenderBounds.Y + e.RenderBounds.Height / 2);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: button));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: button));
    }

    private static void Press(UiHost host, Key key)
    {
        host.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: key));
        Draw(host);
    }

    /// <summary>The sheet over the page that holds the cards of the minions (found from its closing words), or null when it is not up.</summary>
    private static Element? Sheet(DeckEditor editor)
    {
        if (Walk(editor).OfType<TextBlock>().FirstOrDefault(t => t.Text == CloseWords) is not { } words) return null;
        Element sheet = words;
        while (sheet.GetType().Name != "Cover") sheet = sheet.Parent ?? throw new InvalidOperationException("The closing words are not on a sheet.");
        return sheet;
    }

    /// <summary>The titles of the cards on the sheet: what the minions cast. None while the sheet is not up.</summary>
    private static string[] ShownCards(DeckEditor editor) =>
        Sheet(editor) is { } sheet ? Walk(sheet).OfType<CardControl>().Select(c => c.Title).ToArray() : [];

    private static string[] MinionCards() =>
        Pack.Spell(Minion).Summons.SelectMany(k => k.Ways.SelectMany(w => w).SelectMany(s => s.Spells)).Select(s => s.Name).Distinct().ToArray();

    private static int Count(Deck deck) => DeckRules.Count(deck, false) + DeckRules.Count(deck, true);

    private static void CheckShowAndLeaveDeckAlone(DeckEditor editor, UiHost host, Func<Deck> kept)
    {
        var before = editor.Deck;
        Assert.NotEmpty(MinionCards());
        Assert.False(editor.MinionsShown);
        Assert.Empty(ShownCards(editor));                                    // control: before the click the cards are not there

        Click(host, editor.SpellsButtonOf(Minion)!);

        Assert.True(editor.MinionsShown);
        Assert.Subset(ShownCards(editor).ToHashSet(), MinionCards().ToHashSet());
        Assert.Contains(CloseWords, Texts(editor));
        Assert.Contains(Texts(editor), t => t == MinionText.Who(Pack.Spell(Minion).Summons.First()));
        Assert.Same(before, editor.Deck);                                    // the deck is the very one it was: nothing put in, nothing taken out
        Assert.Equal((1, 2, 3), (DeckRules.Copies(kept(), Minion, false), DeckRules.Copies(kept(), Plain, false), Count(kept())));
        Assert.Equal("", editor.Hint);
    }

    [Fact]
    public void A_card_with_minions_has_a_Spells_board_that_shows_their_cards_and_leaves_the_deck_alone()
    {
        var (editor, host) = FromBook();
        CheckShowAndLeaveDeckAlone(editor, host, () => new DeckBook(Pack, folder, "RoosterCat").Own("fire").Single());
    }

    [Fact]
    public void A_card_without_minions_has_no_Spells_board_and_asking_for_one_shows_nothing()
    {
        var (editor, _) = FromBook();
        Assert.NotNull(editor.SpellsButtonOf(Minion));                       // control: the card with minions has one
        Assert.Null(editor.SpellsButtonOf(Plain));
        Assert.Single(Walk(editor).OfType<ActionButton>(), b => b.Text == "Spells");

        editor.ShowMinions(Pack.Spell(Plain));
        Assert.False(editor.MinionsShown);
    }

    [Fact]
    public void A_click_or_Esc_closes_the_cards_and_the_clicks_on_the_cards_still_change_the_deck()
    {
        var (editor, host) = FromBook();
        int closed = 0;
        editor.Closed += () => closed++;
        Click(host, editor.SpellsButtonOf(Minion)!);
        Assert.True(editor.MinionsShown);
        Press(host, Key.Escape);
        Assert.False(editor.MinionsShown);
        Assert.DoesNotContain(CloseWords, Texts(editor));
        Assert.Equal((3, 0), (Count(editor.Deck), closed));                  // Esc closed only the cards: it did not leave the page or change the deck

        Click(host, editor.SpellsButtonOf(Minion)!);
        Assert.True(editor.MinionsShown);
        Click(host, Sheet(editor)!);
        Assert.False(editor.MinionsShown);
        Assert.Equal((3, 0), (Count(editor.Deck), closed));

        // The click and the right click on a card of the browser do what they did: put one in, take one out.
        editor.Click(Pack.Spell(Other));
        Assert.Equal(4, Count(editor.Deck));
        editor.RightClick(Pack.Spell(Other));
        Assert.Equal(3, Count(editor.Deck));
        Assert.False(editor.MinionsShown);

        // With the cards up the Esc is theirs, and a second Esc is the page's own.
        Click(host, editor.SpellsButtonOf(Minion)!);
        Press(host, Key.Escape);
        Press(host, Key.Escape);
        Assert.Equal(1, closed);
    }

    [Fact]
    public void The_draft_editor_has_the_same_Spells_view()
    {
        var saved = new List<Deck>();
        var (editor, host) = Draft(saved);
        CheckShowAndLeaveDeckAlone(editor, host, () => saved.Count == 0 ? editor.Deck : saved[^1]);
        Assert.Empty(saved);                                                 // the view saved nothing
        Assert.Null(editor.SpellsButtonOf(Plain));

        Press(host, Key.Escape);
        Assert.False(editor.MinionsShown);
        editor.ChangeSchool("ice");                                          // the draft page still works behind it
        Assert.Equal("ice", saved[^1].School);
    }
}
