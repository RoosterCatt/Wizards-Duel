using System;
using System.Linq;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The spell deck of a career as an open book (user, 2026-12-26): squares on the left, cards to choose from on the right, a dot for every copy.</summary>
public class CareerDeckTests
{
    private static CareerDeck Book(string name) => (CareerDeck)CareerShots.Decks().First(p => p.Name == name).Page;
    private static void Click(CareerDeck deck, string id) => CareerShots.After(deck, id);
    private static bool Has(CareerDeck deck, string id) { deck.Paint(NoBoard.Only, 1920, 1080); return deck.Kit.Hots.Any(h => h.Id == id); }

    [Fact]
    public void Only_cards_one_has_are_there_to_choose_from()
    {
        var deck = Book("deck-new");
        Assert.All(deck.Shown, s => Assert.True(deck.Dots(s).Most > 0, $"{s.Id} has no dots"));
        Assert.Contains(deck.Shown, s => s.Id == "storm.snare-gust");
        Assert.Contains(deck.Shown, s => s.Id == "storm.arc-edge");
    }

    [Fact]
    public void A_click_on_a_card_puts_it_in_and_a_click_on_its_square_takes_it_out()
    {
        var deck = Book("deck-new");
        Click(deck, "Tab_storm");
        int before = DeckRules.Count(deck.Deck, false);
        Assert.Equal((2, 4), deck.Dots(deck.Shown.First(s => s.Id == "storm.arc-edge")));
        Click(deck, "Card_storm.arc-edge");
        Click(deck, "Card_storm.arc-edge");
        Assert.Equal((4, 4), deck.Dots(deck.Shown.First(s => s.Id == "storm.arc-edge")));
        Assert.Equal(before + 2, DeckRules.Count(deck.Deck, false));
        deck.PutIn(deck.Shown.First(s => s.Id == "storm.arc-edge"));
        Assert.Contains("4", deck.Hint);
        int square = deck.Deck.Cards.SelectMany(c => Enumerable.Repeat(c.SpellId, c.Copies)).ToList().IndexOf("storm.arc-edge");
        Click(deck, $"Square_{square}");
        Assert.Equal((3, 4), deck.Dots(deck.Shown.First(s => s.Id == "storm.arc-edge")));
        Assert.Equal("", deck.Hint);
    }

    [Fact]
    public void The_gold_card_opens_the_treasure_cards_and_leads_back()
    {
        var deck = Book("deck-new");
        int main = DeckRules.Count(deck.Deck, false);
        int side = DeckRules.Count(deck.Deck, true);          // the first deck brings a few
        Click(deck, "Treasure");
        Assert.True(deck.Treasure);
        Click(deck, "Tab_storm");
        Click(deck, "Card_storm.arc-edge");
        Assert.Equal((main, side + 1), (DeckRules.Count(deck.Deck, false), DeckRules.Count(deck.Deck, true)));
        Click(deck, $"Square_{side}");
        Assert.Equal(side, DeckRules.Count(deck.Deck, true));
        Click(deck, "Treasure");
        Assert.False(deck.Treasure);
    }

    /// <summary>User, 2026-12-27: "if I put 4 of one type of card in my main deck, I should still be able to do the same with treasure cards. Treasure cards should not have a limit. Only the main deck".</summary>
    [Fact]
    public void Treasure_cards_of_a_learned_spell_have_no_limit_beside_a_full_main_deck()
    {
        var deck = Book("deck-new");
        Click(deck, "Tab_storm");
        var card = deck.Shown.First(s => s.Id == "storm.arc-edge");
        for (int i = 0; i < 6; i++) deck.PutIn(card);
        Assert.Equal(4, DeckRules.Copies(deck.Deck, card.Id, false));          // CONTROL: the main deck keeps its limit
        Click(deck, "Treasure");
        int room = deck.Dots(card).Most - DeckRules.Count(deck.Deck, true);
        Assert.True(room > 4);
        for (int i = 0; i < room + 3; i++) deck.PutIn(card);
        Assert.Equal(room, DeckRules.Copies(deck.Deck, card.Id, true));        // only the room of the pile ends it
        Assert.Equal(4, DeckRules.Copies(deck.Deck, card.Id, false));
        Assert.True(Has(deck, "Card_" + card.Id));
    }

    [Fact]
    public void The_book_has_the_boards_of_the_backpack()
    {
        foreach (var (id, key, to) in new[] { ("PageGear", CareerKey.Bag, CareerDoor.Backpack), ("PageStats", CareerKey.Stats, CareerDoor.Stats), ("PageMap", CareerKey.Map, CareerDoor.Map), ("PageSave", CareerKey.Bag, CareerDoor.Save) })
            foreach (bool click in id == "PageSave" ? new[] { true } : new[] { true, false })         // no key opens the save page
            {
                var deck = Book("deck-new");
                CareerDoor? wanted = null;
                deck.PageWanted += door => wanted = door;
                if (click) Click(deck, id); else deck.Key(key, true);
                Assert.Equal(to, wanted);
            }
    }

    [Fact]
    public void Tabs_and_pages_show_every_card_once()
    {
        var deck = Book("deck-34");
        var seen = Enumerable.Range(0, deck.Pages).SelectMany(p =>
        {
            deck.Paint(NoBoard.Only, 1920, 1080);
            var here = deck.Kit.Hots.Where(h => h.Id.StartsWith("Card_", StringComparison.Ordinal)).Select(h => h.Id[5..]).ToArray();
            Assert.InRange(here.Length, 1, CareerDeck.PerPage);
            deck.Turn(1);
            return here;
        }).ToArray();
        Assert.Equal(deck.Shown.Select(s => s.Id), seen);
        deck.OpenTab("ice");
        Assert.All(deck.Shown, s => Assert.Equal("ice", s.SchoolId));
        Assert.True(deck.Shown.Count > 6);
    }

    [Fact]
    public void An_item_card_is_left_out_and_comes_back()
    {
        var deck = Book("deck-34");
        int Out() => deck.Game.Mine.Wizard.ItemCardsOff.Count;
        Assert.True(Has(deck, "Item_0"));
        Click(deck, "Item_0");
        Assert.Equal(1, Out());
        Click(deck, "Item_0");
        Assert.Equal(0, Out());
    }

    [Fact]
    public void Clear_asks_first_and_the_cards_can_go_in_again()
    {
        var deck = Book("deck-new");
        var cards = deck.Shown.Select(s => s.Id).ToArray();
        Click(deck, "Clear");
        Assert.False(Has(deck, "Done"));                     // the question lies over the book
        Click(deck, "ClearNo");
        Assert.True(DeckRules.Count(deck.Deck, false) > 0);
        Click(deck, "Clear");
        Click(deck, "ClearYes");
        Assert.Equal(0, DeckRules.Count(deck.Deck, false));
        Assert.Empty(cards.Except(deck.Shown.Select(s => s.Id)));
        Click(deck, "Card_" + cards[0]);
        Assert.Equal(1, DeckRules.Count(deck.Deck, false));
    }

    [Fact]
    public void Esc_and_P_close_the_book()
    {
        foreach (var key in new[] { CareerKey.Back, CareerKey.Spells })
        {
            var deck = Book("deck-new");
            int closed = 0;
            deck.Closed += () => closed++;
            deck.Key(key, true);
            Assert.Equal(1, closed);
        }
    }
}
