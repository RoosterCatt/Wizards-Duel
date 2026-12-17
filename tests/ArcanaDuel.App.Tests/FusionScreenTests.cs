using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Making one card out of two, with the clicks a player makes, in a duel and in a deck.</summary>
public sealed class FusionScreenTests : IDisposable
{
    private const string Flint = "fire.spark", Ram = "ice.glacier-ram", Made = "ice.ram-with-a-lighter";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-fusion-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    private static ContentPack Pack => SampleContent.StarterPack;

    private static CardControl Card(DuelScreen screen, int id) => Sta.Descendants(screen).OfType<CardControl>().First(c => c.CardId == id);

    private static void Click(UIElement element, MouseButton button = MouseButton.Left) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, button) { RoutedEvent = Mouse.MouseDownEvent });

    /// <summary>A duel whose hand holds at least one of each, with the rest of them still in the deck.</summary>
    private static void Play(Action<DuelSession, DuelScreen> then) => Sta.Run(() =>
    {
        string blade = Pack.Spells.First(s => s.SchoolId == "fire" && s.Effects.Count == 1 && s.Effects[0] is BladeEffect).Id;
        var deck = DeckRules.New("mine", "Mine", "fire") with { Cards = new[] { new DeckCard(Flint, 4), new DeckCard(Ram, 4), new DeckCard(blade, 3) } };
        using var session = DuelSession.Start(Pack, new DuelChoices
        {
            PlayerSchool = "fire", OpponentSchool = "ice", Format = DuelFormat.PvPAlternating, Seed = 5, Difficulty = Difficulty.Easy, Level = 100,
            Decks = new Dictionary<string, Deck> { ["fire"] = deck },
        });
        var screen = new DuelScreen();
        screen.Begin(session, PlaySpeed.Instant);
        Sta.Layout(screen, 1280, 720);
        Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn"), TimeSpan.FromSeconds(30)));
        then(session, screen);
        screen.Stop();
    });

    [Fact]
    public void Two_clicks_make_one_card_out_of_two_and_the_turn_goes_on() => Play((session, screen) =>
    {
        var hand = session.View.Hand;
        var flint = hand.First(c => c.Spell.Id == Flint);
        var ram = hand.First(c => c.Spell.Id == Ram);
        var other = hand.First(c => c.Spell.Effects[0] is BladeEffect);
        Assert.Equal("Can fuse", Card(screen, flint.Id).Banner);
        Assert.Contains("Fuses with Glacier Ram in your hand into Ram with a Lighter.", (string)Card(screen, flint.Id).ToolTip);
        Assert.Null(Card(screen, other.Id).Banner);

        Click(Card(screen, flint.Id));
        Assert.True(Card(screen, ram.Id).Fits);
        Assert.False(Card(screen, other.Id).Fits);
        Assert.Equal("Choosing a target for Flint Flick. Click a glowing wizard, or Glacier Ram to make Ram with a Lighter.", screen.InfoText);

        Click(Card(screen, ram.Id));
        Assert.True(Sta.Pump(() => session.View.Hand.Any(c => c.Spell.Id == Made) && screen.InfoText.StartsWith("Your turn"), TimeSpan.FromSeconds(10)), screen.InfoText);
        Sta.Layout(screen, 1280, 720);
        Assert.True(session.IsChoosing);
        Assert.Equal(hand.Count - 1, session.View.Hand.Count);
        Assert.DoesNotContain(session.View.Hand, c => c.Id == flint.Id || c.Id == ram.Id);
        var made = session.View.Hand.First(c => c.Spell.Id == Made);
        Assert.Equal("Fusion", Card(screen, made.Id).Banner);
        Assert.DoesNotContain(Sta.Descendants(screen).OfType<CardControl>(), c => c.Fits || c.Selected);
    });

    [Fact]
    public void The_first_card_can_still_be_cast_after_the_others_lit_up() => Play((session, screen) =>
    {
        var flint = session.View.Hand.First(c => c.Spell.Id == Flint);
        Click(Card(screen, flint.Id));
        Assert.True(screen.CancelShown);
        Click(Card(screen, flint.Id));                                                             // a second click on it puts it down
        Assert.DoesNotContain(Sta.Descendants(screen).OfType<CardControl>(), c => c.Fits || c.Selected);
        var other = session.View.Hand.First(c => c.Spell.Effects[0] is BladeEffect);
        Click(Card(screen, flint.Id));
        Click(Card(screen, other.Id));                                                             // one that does not go with it is picked instead
        Assert.True(Card(screen, other.Id).Selected);
        Assert.Equal(7, session.View.Hand.Count);
    });

    [Fact]
    public void The_snapshot_with_fusions_shows_every_mark()
    {
        Sta.Run(() =>
        {
            var shot = ShotStates.Fusing();
            var screen = new DuelScreen();
            screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
            Sta.Layout(screen, 2560, 1040);
            var cards = Sta.Descendants(screen).OfType<CardControl>().ToArray();
            Assert.Contains(cards, c => c.Fits);
            foreach (string mark in new[] { "Can fuse", "Fuses later", "Fusion" }) Assert.Contains(cards, c => c.Banner == mark);
        });
    }

    [Fact]
    public void A_card_kept_only_for_fusing_says_so_until_its_partner_is_there() => Sta.Run(() =>
    {
        var view = ShotStates.Fusing().View;
        var kept = view.Hand[2] with { OnlyForFusing = true };
        CardControl Show(IReadOnlyList<FusionView> fusions)
        {
            var screen = new DuelScreen();
            screen.ShowSnapshot(view with { Hand = view.Hand.Select(c => c.Id == kept.Id ? kept : c).ToArray(), Fusions = fusions }, PlaySpeed.Normal, true, null, Array.Empty<Seat>(), "", Array.Empty<LogLine>());
            Sta.Layout(screen, 1280, 720);
            return Card(screen, kept.Id);
        }
        var alone = Show(Array.Empty<FusionView>());
        Assert.Equal("Only to fuse", alone.Banner);
        Assert.Contains("PvP does not allow it. It is here only to be fused and cannot be cast.", (string)alone.ToolTip);
        Assert.Equal("Can fuse", Show(new[] { new FusionView(kept.Id, view.Hand[3].Id, Pack.Spell("balance.rhino-on-a-seesaw")) }).Banner);
    });

    [Fact]
    public void A_deck_shows_only_the_fusions_its_wizard_can_make_and_a_click_puts_both_cards_in()
    {
        Sta.Run(() =>
        {
            var book = new DeckBook(Pack, _folder, "RoosterCat");
            var editor = new DeckEditor(book, Pack, book.Create("fire", "New one"), 50);
            Sta.Layout(editor, 1280, 720);
            var fusions = editor.Browser.Shown.Where(s => !s.GoesInDecks).ToArray();
            Assert.Equal(Pack.Spells.Count(s => s.Version is null && !s.GoesInDecks && s.Fusion!.School == "fire"), fusions.Length);
            Assert.All(fusions, s => Assert.Equal("fire", s.Fusion!.School));

            FrameworkElement Find()
            {
                Sta.Descendants(editor).OfType<TextBox>().Last().Text = "Ram with a Lighter";
                Sta.Layout(editor, 1280, 720);
                return editor.Browser.Live.Single(l => l.Spell.Id == Made).Control;
            }
            string[] Texts() => Sta.Descendants(editor).OfType<TextBlock>().Select(t => t.Text).ToArray();

            Click(Find());
            Click(Find());
            Assert.Equal((2, 2), (DeckRules.Copies(editor.Deck, Flint, false), DeckRules.Copies(editor.Deck, Ram, false)));
            Assert.Equal("", editor.Hint);
            Sta.Layout(editor, 1280, 720);
            Assert.Contains("makes 2", Texts());
            Click(Find(), MouseButton.Right);
            Assert.Equal((1, 1), (DeckRules.Copies(editor.Deck, Flint, false), DeckRules.Copies(editor.Deck, Ram, false)));

            editor.ShowPile(true);
            Click(Find());
            Assert.Equal("It is made in a duel, out of Flint Flick and Glacier Ram.", editor.Hint);
            Assert.Equal(0, DeckRules.Count(editor.Deck, true));
        });
    }

    [Fact]
    public void The_large_card_says_what_it_is_made_of()
    {
        Sta.Run(() =>
        {
            var page = new CardPage(Pack.Spells, 50);
            Sta.Layout(page, 1280, 720);
            page.ShowLarge(Pack.Spell(Made));
            Sta.Layout(page, 1280, 720);
            Assert.Contains("Fire wizards make it out of Flint Flick and Glacier Ram", Sta.Descendants(page).OfType<TextBlock>().Select(t => t.Text));
        });
    }
}
