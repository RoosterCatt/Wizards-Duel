using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The deck editor shows what the minions of a card cast (a "Spells" button on the card in the list, user fix 4): the same panel as All cards and the duel,
/// and the deck is not touched by it. Both ways to make the editor (the player's deck book and a draft pool) get it.</summary>
public sealed class MinionDeckEditorTests : IDisposable
{
    private const string Minion = "fire.sir-toasts-a-lot", Plain = "fire.spark", Other = "fire.greasy-beetle";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-minioneditor-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static ContentPack Pack => SampleContent.StarterPack;

    private static Deck WithBoth(Deck deck) => deck with { Cards = [new DeckCard(Minion, 1), new DeckCard(Plain, 2)] };

    private DeckEditor FromBook()
    {
        var book = new DeckBook(Pack, _folder, "RoosterCat");
        var deck = WithBoth(book.Create("fire", "Minions"));
        book.Update(deck);
        return Open(new DeckEditor(book, Pack, deck, 50));
    }

    private static DeckEditor Draft(out List<Deck> saved)
    {
        var kept = saved = new List<Deck>();
        var pool = new Dictionary<string, int> { [Minion] = 1, [Plain] = 2 };
        return Open(new DeckEditor(Pack, WithBoth(DeckRules.New("draft.fire", "Draft", "fire")), 50, pool, kept.Add));
    }

    private static DeckEditor Open(DeckEditor editor)
    {
        Sta.Layout(editor, 1280, 720);
        return editor;
    }

    private static ActionButton? SpellsButton(DeckEditor editor, string spell) =>
        Sta.Descendants(editor).OfType<ActionButton>().SingleOrDefault(b => AutomationProperties.GetAutomationId(b) == $"Spells{spell}");

    private static void Press(ActionButton button, DeckEditor editor)
    {
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Sta.Layout(editor, 1280, 720);
    }

    private static void PressKey(DeckEditor editor, Key key)
    {
        using var source = new HwndSource(new HwndSourceParameters("keys") { WindowStyle = 0, Width = 10, Height = 10 });
        editor.Browser.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Sta.Layout(editor, 1280, 720);
    }

    private static string[] Texts(DeckEditor editor) => Sta.Descendants(editor).OfType<TextBlock>().Select(t => t.Text).ToArray();

    /// <summary>The sheet over the page that holds the cards of the minions (found from its closing words), or null when it is not up.</summary>
    private static UIElement? Sheet(DeckEditor editor)
    {
        if (Sta.Descendants(editor).OfType<TextBlock>().FirstOrDefault(t => t.Text == "Click anywhere or press Esc to close.") is not { } words) return null;
        DependencyObject top = words;
        while (VisualTreeHelper.GetParent(top) is { } up && up != editor) top = up;
        return (UIElement)top;
    }

    /// <summary>The titles of the cards on the sheet: what the minions cast. None while the sheet is not up.</summary>
    private static string[] ShownCards(DeckEditor editor) =>
        Sheet(editor) is { } sheet ? Sta.Descendants(sheet).OfType<CardControl>().Select(c => c.Title).ToArray() : [];

    private static string[] MinionCards() =>
        Pack.Spell(Minion).Summons.SelectMany(k => k.Ways.SelectMany(w => w).SelectMany(s => s.Spells)).Select(s => s.Name).Distinct().ToArray();

    private static int Count(Deck deck) => DeckRules.Count(deck, false) + DeckRules.Count(deck, true);

    private static void CheckShowAndLeaveDeckAlone(DeckEditor editor, Func<Deck> kept)
    {
        var before = editor.Deck;
        Assert.NotEmpty(MinionCards());
        Assert.False(editor.MinionsShown);
        Assert.Empty(ShownCards(editor).Intersect(MinionCards()));          // control: before the click the cards are not there

        Press(SpellsButton(editor, Minion)!, editor);

        Assert.True(editor.MinionsShown);
        Assert.Subset(ShownCards(editor).ToHashSet(), MinionCards().ToHashSet());
        Assert.Contains("Click anywhere or press Esc to close.", Texts(editor));
        Assert.Contains(Texts(editor), t => t == MinionText.Who(Pack.Spell(Minion).Summons.First()));
        Assert.Same(before, editor.Deck);                                    // the deck is the very one it was: nothing put in, nothing taken out
        Assert.Equal((1, 2, 3), (DeckRules.Copies(kept(), Minion, false), DeckRules.Copies(kept(), Plain, false), Count(kept())));
        Assert.Equal("", editor.Hint);
    }

    [Fact]
    public void A_card_with_minions_has_a_Spells_button_that_shows_their_cards_and_leaves_the_deck_alone() => Sta.Run(() =>
    {
        var editor = FromBook();
        CheckShowAndLeaveDeckAlone(editor, () => new DeckBook(Pack, _folder, "RoosterCat").Own("fire").Single());
    });

    [Fact]
    public void A_card_without_minions_has_no_Spells_button_and_asking_for_one_shows_nothing() => Sta.Run(() =>
    {
        var editor = FromBook();
        Assert.NotNull(SpellsButton(editor, Minion));                       // control: the card with minions has one
        Assert.Null(SpellsButton(editor, Plain));
        Assert.Single(Sta.Descendants(editor).OfType<ActionButton>(), b => AutomationProperties.GetAutomationId(b) is { } id && id.StartsWith("Spells", StringComparison.Ordinal));

        editor.ShowMinions(Pack.Spell(Plain));
        Assert.False(editor.MinionsShown);
    });

    [Fact]
    public void A_click_or_Esc_closes_the_cards_and_the_clicks_on_the_cards_still_change_the_deck() => Sta.Run(() =>
    {
        var editor = FromBook();
        Press(SpellsButton(editor, Minion)!, editor);
        Assert.True(editor.MinionsShown);
        PressKey(editor, System.Windows.Input.Key.Escape);
        Assert.False(editor.MinionsShown);
        Assert.DoesNotContain("Click anywhere or press Esc to close.", Texts(editor));
        Assert.Equal(3, Count(editor.Deck));                                // Esc closed only the cards: it did not leave the page or change the deck

        Press(SpellsButton(editor, Minion)!, editor);
        Sheet(editor)!.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        Assert.False(editor.MinionsShown);
        Assert.Equal(3, Count(editor.Deck));

        // The click and the right click on a card of the browser do what they did: put one in, take one out.
        editor.Click(Pack.Spell(Other));
        Assert.Equal(4, Count(editor.Deck));
        editor.RightClick(Pack.Spell(Other));
        Assert.Equal(3, Count(editor.Deck));
        Assert.False(editor.MinionsShown);
    });

    [Fact]
    public void The_draft_editor_has_the_same_Spells_view() => Sta.Run(() =>
    {
        var editor = Draft(out var saved);
        CheckShowAndLeaveDeckAlone(editor, () => saved.Count == 0 ? editor.Deck : saved[^1]);
        Assert.Empty(saved);                                                // the view saved nothing
        Assert.Null(SpellsButton(editor, Plain));

        PressKey(editor, System.Windows.Input.Key.Escape);
        Assert.False(editor.MinionsShown);
        editor.ChangeSchool("ice");                                         // the draft page still works behind it
        Assert.Equal("ice", saved[^1].School);
    });
}
