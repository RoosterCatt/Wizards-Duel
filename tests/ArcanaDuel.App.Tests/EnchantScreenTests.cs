using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Putting one card of the hand on another one, with the clicks a player makes.</summary>
public class EnchantScreenTests
{
    private const string Sauce = "sun.bowl-of-chili", Hit = "fire.spark";

    /// <summary>A duel in which every hand holds attacks and enchants for them.</summary>
    private static DuelSession Duel()
    {
        var pack = SampleContent.StarterPack;
        string blade = pack.Spells.First(s => s.SchoolId == "fire" && s.Effects.Count == 1 && s.Effects[0] is BladeEffect).Id;
        var deck = DeckRules.New("mine", "Mine", "fire") with { Cards = new[] { new DeckCard(Sauce, 4), new DeckCard(Hit, 4), new DeckCard(blade, 3) } };
        return DuelSession.Start(pack, new DuelChoices
        {
            PlayerSchool = "fire", OpponentSchool = "ice", Format = DuelFormat.PvPAlternating, Seed = 5, Difficulty = Difficulty.Easy, Level = 100,
            Decks = new Dictionary<string, Deck> { ["fire"] = deck },
        });
    }

    private static CardControl Card(DuelScreen screen, int id) => Sta.Descendants(screen).OfType<CardControl>().First(c => c.CardId == id);

    private static void Click(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    [Fact]
    public void An_enchant_is_picked_up_and_put_on_a_card_that_lights_up()
    {
        Sta.Run(() =>
        {
            using var session = Duel();
            var screen = new DuelScreen();
            screen.Begin(session, PlaySpeed.Instant);
            Sta.Layout(screen, 1280, 720);
            Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn"), TimeSpan.FromSeconds(30)));

            var hand = session.View.Hand;
            var sauce = hand.First(c => c.Spell.Id == Sauce);
            var hit = hand.First(c => c.Spell.Id == Hit);
            var other = hand.First(c => c.Spell.Effects[0] is BladeEffect);

            Click(Card(screen, sauce.Id));
            Assert.Equal($"Click the card that {sauce.Spell.Name} goes on.", screen.InfoText);
            Assert.True(screen.CancelShown);
            Assert.False(screen.CastShown);                                                         // it is never cast
            Assert.True(Card(screen, sauce.Id).Selected);
            Assert.True(Card(screen, hit.Id).Fits);
            Assert.False(Card(screen, other.Id).Fits);

            Click(Card(screen, hit.Id));
            Assert.True(Sta.Pump(() => session.View.Hand.Any(c => c.Id == hit.Id && c.EnchantName is not null) && screen.InfoText.StartsWith("Your turn"), TimeSpan.FromSeconds(10)), screen.InfoText);
            Sta.Layout(screen, 1280, 720);
            Assert.DoesNotContain(session.View.Hand, c => c.Id == sauce.Id);
            Assert.True(session.IsChoosing);                                                        // the turn goes on
            Assert.DoesNotContain(Sta.Descendants(screen).OfType<CardControl>(), c => c.Fits || c.Selected);
            Assert.Equal("Enchanted", Card(screen, hit.Id).Banner);
            Assert.Contains($"With {sauce.Spell.Name} on it.", (string)Card(screen, hit.Id).ToolTip);
            Assert.Null(Card(screen, other.Id).Banner);
            screen.Stop();
        });
    }

    [Fact]
    public void A_card_it_does_not_fit_on_is_simply_picked_instead()
    {
        Sta.Run(() =>
        {
            using var session = Duel();
            var screen = new DuelScreen();
            screen.Begin(session, PlaySpeed.Instant);
            Sta.Layout(screen, 1280, 720);
            Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn"), TimeSpan.FromSeconds(30)));
            var sauce = session.View.Hand.First(c => c.Spell.Id == Sauce);
            var other = session.View.Hand.First(c => c.Spell.Effects[0] is BladeEffect);
            Click(Card(screen, sauce.Id));
            Click(Card(screen, other.Id));
            Assert.True(Card(screen, other.Id).Selected);
            Assert.False(Card(screen, sauce.Id).Selected);
            Assert.DoesNotContain(Sta.Descendants(screen).OfType<CardControl>(), c => c.Fits);
            Assert.All(session.View.Hand, c => Assert.Null(c.EnchantName));
            screen.Stop();
        });
    }

    [Fact]
    public void The_snapshot_with_enchants_shows_the_cards_that_fit_and_no_cast_button()
    {
        Sta.Run(() =>
        {
            var shot = ShotStates.Enchanting();
            var screen = new DuelScreen();
            screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
            Sta.Layout(screen, 2560, 1040);
            Assert.False(screen.CastShown);
            var cards = Sta.Descendants(screen).OfType<CardControl>().ToArray();
            Assert.Contains(cards, c => c.Fits);
            Assert.Contains(cards, c => c.Banner == "Enchanted");
        });
    }
}
