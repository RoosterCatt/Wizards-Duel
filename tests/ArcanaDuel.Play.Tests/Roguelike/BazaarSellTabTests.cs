using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike
{
    /// <summary>
    /// Task 7.1 (user 2026-12-18): the four tabs of the bazaar's sell list, Gear, Collection, TCs and Main deck (<see cref="SellTab"/>, <see cref="SellList"/>). Each tab holds the copies of its own pile and a
    /// sale takes the copy from the pile of the open tab. Prices by hand, as in <see cref="BazaarSellDeckAndWornTests"/>: a level 3 card sells for 2, a level 25 card for 10, a level 10 universal piece for 14.
    /// </summary>
    public class BazaarSellTabTests
    {
        private const string C = "storm.c", Z = "storm.z", Plain = "storm.nolevel", Item = "storm.item";

        private static readonly Spell CardC = Fx.S(C, "storm", 3);          // sells for 2
        private static readonly Spell CardZ = Fx.S(Z, "storm", 25);         // sells for 10
        private static readonly Gear Hat = new("hat.a", "Plain Hat") { Slot = "hat", Level = 10, MaxHealth = 30, ItemCards = new[] { (Item, 2) } };      // 46, sells 14
        private static readonly Gear Boots = new("boots.a", "Plain Boots") { Slot = "boots", Level = 10, MaxHealth = 20 };                                          // 46, sells 14

        private static readonly ContentPack Pack = new("t", "t", ContentPack.OriginalAuthored, Array.Empty<School>(), new[] { CardC, CardZ, Fx.S(Plain, "storm", null), Fx.S(Item, "storm", 3) }) { Gear = new[] { Hat, Boots } };

        private static DeckCard Cards(string id, int copies) => new(id, copies);

        private static Run RunWith(DeckCard[] main, DeckCard[] treasure, params (string Id, int Copies)[] owned) => Fx.RunOf("storm", 50, gold: 10) with
        {
            Collection = owned.ToDictionary(o => o.Id, o => o.Copies), Deck = new Deck("d", "d", "storm", main) { SideCards = treasure },
        };

        /// <summary>storm.c in all three piles: 3 in the main deck, 2 treasure cards, 1 free copy (6 owned). storm.z: one in the main deck.</summary>
        private static Run ThreePiles() => RunWith(new[] { Cards(C, 3), Cards(Z, 1) }, new[] { Cards(C, 2) }, (C, 6), (Z, 1)) with { GearWorn = new[] { "hat.a" }, GearBag = new[] { "boots.a" } };

        private static (int Main, int Treasure, int Free, int Owned) Piles(Run r, string id) =>
            (DeckRules.Copies(r.Deck!, id, false), DeckRules.Copies(r.Deck!, id, true), Runs.FreeCopies(r, id), Runs.DeckPool(r, r.Deck!).GetValueOrDefault(id));

        private static string[] Labels(Run run, SellTab tab) => Bazaar.SellRows(run, Pack, tab).Select(r => r.Label).ToArray();

        [Fact]
        public void The_four_tabs_stand_in_the_users_order_and_each_says_how_many_things_are_in_it()
        {
            var run = ThreePiles();
            Assert.Equal(new[] { SellTab.Gear, SellTab.Collection, SellTab.Treasure, SellTab.MainDeck }, SellList.Tabs);
            Assert.Equal(new[] { "Gear (2)", "Collection (1)", "Treasure cards (2)", "Main deck (4)" }, SellList.Tabs.Select(t => SellList.TabText(run, Pack, t)));
        }

        [Fact]
        public void A_card_in_three_piles_shows_in_each_tab_the_copies_of_that_pile()
        {
            var run = ThreePiles();
            Assert.Equal(new[] { "storm.c x1" }, Labels(run, SellTab.Collection));
            Assert.Equal(new[] { "storm.c x2" }, Labels(run, SellTab.Treasure));
            Assert.Equal(new[] { "storm.c x3", "storm.z x1" }, Labels(run, SellTab.MainDeck));
            Assert.Empty(Labels(run, SellTab.Gear));                                             // no card stands among the gear
        }

        [Theory]
        [InlineData(SellTab.Collection, 3, 2, 0)]
        [InlineData(SellTab.Treasure, 3, 1, 1)]
        [InlineData(SellTab.MainDeck, 2, 2, 1)]
        public void A_sale_takes_one_copy_from_the_pile_of_the_open_tab_at_the_price_as_before(SellTab tab, int main, int treasure, int free)
        {
            var run = ThreePiles();
            var sold = SellList.Sell(run, Pack, CardC, tab);
            Assert.True(sold.Ok, sold.Why);
            Assert.Equal((main, treasure, free, 5), Piles(sold.Run, C));                         // one copy of that pile is gone, and one is owned less
            Assert.Equal(12, sold.Run.Gold);                                                     // 10 + 2, whichever pile it came from
            Assert.Equal((1, 0, 0, 1), Piles(sold.Run, Z));
            Assert.Equal((3, 2, 1, 6), Piles(run, C));                                           // the run that went in is not touched
            Assert.Equal(20, SellList.Sell(run, Pack, CardZ, SellTab.MainDeck).Run.Gold);        // the level 25 card: 10 + 10
        }

        [Fact]
        public void A_start_card_that_is_only_in_the_deck_is_sold_out_of_the_pile_of_the_tab_and_the_collection_stays_as_it_is()
        {
            var run = RunWith(new[] { Cards(C, 2) }, new[] { Cards(C, 1) });
            var sold = Bazaar.SellFromDeck(run, Pack, CardC, treasure: false);
            Assert.True(sold.Ok);
            Assert.Equal((1, 1, 0, 2), Piles(sold.Run, C));
            Assert.Empty(sold.Run.Collection);
            Assert.Equal((2, 0, 0, 2), Piles(Bazaar.SellFromDeck(run, Pack, CardC, treasure: true).Run, C));
        }

        [Fact]
        public void A_sale_that_does_not_fit_the_tab_is_refused_and_changes_nothing()
        {
            var run = RunWith(new[] { Cards(C, 1), Cards(Plain, 1) }, new[] { Cards(Z, 1) }, (C, 1), (Z, 1), (Plain, 1));
            foreach (var (spell, tab) in new[] { (CardC, SellTab.Collection), (CardC, SellTab.Treasure), (CardZ, SellTab.MainDeck), (CardC, SellTab.Gear), (Pack.Spell(Plain), SellTab.MainDeck), (CardC, (SellTab)9) })
            {
                var no = SellList.Sell(run, Pack, spell, tab);
                Assert.False(no.Ok, $"{spell.Id} from {tab}");
                Assert.Same(run, no.Run);
                Assert.False(string.IsNullOrWhiteSpace(no.Why));
            }
            Assert.True(SellList.Sell(run, Pack, CardC, SellTab.MainDeck).Ok);                   // CONTROL: the pile it does lie in
        }

        [Theory]
        [InlineData(SellTab.MainDeck)]
        [InlineData(SellTab.Treasure)]
        public void The_last_card_of_the_deck_is_not_offered_and_not_sold(SellTab tab)
        {
            Run Deck(int copies) => tab == SellTab.Treasure ? RunWith(Array.Empty<DeckCard>(), new[] { Cards(C, copies) }, (C, 5)) : RunWith(new[] { Cards(C, copies) }, Array.Empty<DeckCard>(), (C, 5));
            var last = Deck(1);
            Assert.Empty(Labels(last, tab));
            Assert.Equal(0, SellList.Count(last, Pack, tab));
            Assert.Equal("The last card of your deck is not for sale.", SellList.Empty(last, tab));
            Assert.False(SellList.Sell(last, Pack, CardC, tab).Ok);
            Assert.Equal(new[] { "storm.c x4" }, Labels(last, SellTab.Collection));              // the free copies of the same card can go
            // CONTROL: with two cards in the deck one may go, the next may not.
            var one = SellList.Sell(Deck(2), Pack, CardC, tab);
            Assert.True(one.Ok);
            Assert.False(SellList.Sell(one.Run, Pack, CardC, tab).Ok);
        }

        [Fact]
        public void Only_a_sale_out_of_the_deck_asks_first_and_the_question_names_the_card_and_the_price()
        {
            Assert.Equal(new[] { false, false, true, true }, SellList.Tabs.Select(SellList.AsksFirst));
            Assert.Equal("Sell storm.c for 2 gold? This takes it out of your deck.", SellList.Question(ThreePiles(), Pack, CardC));
            Assert.Equal("Take off Plain Hat and sell it for 14 gold?", SellList.WornQuestion(Hat));
        }

        [Fact]
        public void The_gear_tab_holds_the_worn_pieces_then_the_bag_and_the_cards_of_a_piece_are_in_no_tab()
        {
            var run = ThreePiles();
            Assert.NotEmpty(RunGear.ItemCards(run, Pack));                                       // the worn hat does bring its card
            Assert.Equal(new[] { (Hat, true, 14), (Boots, false, 14) }, SellList.Gear(run, Pack).Select(g => (g.Piece, g.Worn, g.Price)));
            foreach (var tab in SellList.Tabs) Assert.DoesNotContain(Bazaar.SellRows(run, Pack, tab), r => r.Spell.Id == Item);
        }

        /// <summary>One of the player's own pieces that they took off the website is still in the bag of a saved run: it is left out, and nothing breaks.</summary>
        [Fact]
        public void A_bag_piece_the_pack_no_longer_has_is_left_out_of_the_tab()
        {
            var run = ThreePiles();
            var after = run with { GearBag = run.GearBag.Append("custom.gear.gone").ToArray() };
            Assert.Equal(SellList.Gear(run, Pack), SellList.Gear(after, Pack));
            Assert.Equal(new[] { Boots }, RunGear.Bag(after, Pack));
        }

        [Fact]
        public void An_empty_tab_says_so_in_plain_words()
        {
            var bare = Fx.RunOf("storm", 50) with { Collection = new Dictionary<string, int>(), Deck = null, GearWorn = Array.Empty<string>(), GearBag = Array.Empty<string>() };
            Assert.Equal(new[] { "You have no gear to sell.", "You have no cards outside your deck.", "You have no treasure cards in your deck.", "You have no cards in your main deck." },
                SellList.Tabs.Select(t => SellList.Empty(bare, t)));
            Assert.All(SellList.Tabs, t => Assert.Equal(0, SellList.Count(bare, Pack, t)));
            Assert.Equal("No card here has a price.", SellList.Empty(RunWith(new[] { Cards(Plain, 2) }, Array.Empty<DeckCard>()), SellTab.MainDeck));
        }
    }
}

namespace ArcanaDuel.Play.Tests
{
    /// <summary>The same sales in runs with others, over real sockets (task 7.1).</summary>
    public sealed partial class RogueF3LoopbackTests
    {
        private static (int Gold, int Main, int Treasure, int Free) Money(Lobby l, int player, string id)
        {
            var run = l.RogueState!.RunOf(player);
            return (run.Gold, DeckRules.Copies(run.Deck!, id, false), DeckRules.Copies(run.Deck!, id, true), Runs.FreeCopies(run, id));
        }

        [Fact]
        public async Task A_party_sells_from_the_pile_of_the_open_tab_and_every_computer_comes_to_the_same_run()
        {
            var (host, ben) = await StartRun(8);
            await WalkTo(host, ben, r => r.ViewFor(0).NodeKind == EventKind.Bazaar, "a bazaar");
            var both = new Lobby[] { host, ben };
            var deck = host.RogueState!.RunOf(0).Deck!;
            var spell = Pack.Spell(deck.Cards.First(c => Pack.Spell(c.SpellId).Level is not null && c.Copies >= 2 && DeckRules.Copies(deck, c.SpellId, true) == 0).SpellId);
            // One main copy becomes a treasure card (an edit that travels), and one copy more is free: the card lies in all three piles.
            var moved = DeckRules.Remove(deck, spell.Id, false);
            moved = moved with { SideCards = moved.SideCards.Append(new DeckCard(spell.Id, 1)).ToArray() };
            host.EditDeck(moved);
            await Until(() => both.All(l => DeckRules.Copies(l.RogueState!.RunOf(0).Deck!, spell.Id, true) == 1), "the edited deck is on both computers");
            int lift = 1 - Runs.FreeCopies(host.RogueState.RunOf(0), spell.Id) + DeckRules.Copies(moved, spell.Id, false) + 1 - Coll(host, 0, spell.Id);
            foreach (var l in both) l.RogueState!.GiveCardsForTest(0, spell.Id, lift);
            var (gold, main, treasure, free) = Money(host, 0, spell.Id);
            Assert.Equal((1, 1), (treasure, free));
            int price = Bazaar.SpellSellPrice(host.RogueState.RunOf(0), host.RunCards, spell);
            var other = ben.RogueState!.RunOf(ben.MyId);

            host.SellSpell(spell.Id, SellTab.MainDeck);
            await Until(() => both.All(l => Money(l, 0, spell.Id) == (gold + price, main - 1, 1, 1)), "the main copy is sold on both");
            host.SellSpell(spell.Id, SellTab.Treasure);
            await Until(() => both.All(l => Money(l, 0, spell.Id) == (gold + 2 * price, main - 1, 0, 1)), "the treasure copy is sold on both");
            host.SellSpell(spell.Id, SellTab.Treasure);                                          // there is none left: refused on both
            host.SellSpell(spell.Id, SellTab.Collection);
            await Until(() => both.All(l => Money(l, 0, spell.Id) == (gold + 3 * price, main - 1, 0, 0)), "the free copy is sold on both, and the refused sale paid nothing");

            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(host.RogueState.RunOf(0)), System.Text.Json.JsonSerializer.Serialize(ben.RogueState.RunOf(0)));      // the whole run, not only these numbers
            Assert.Same(other, ben.RogueState.RunOf(ben.MyId));                                  // CONTROL: the other wizard sold nothing
        }

        [Fact]
        public async Task What_a_party_member_wears_is_sold_from_the_same_gear_tab_and_is_not_left_in_the_bag()
        {
            var (host, ben) = await StartRun(7);
            string? Fitting(RogueSession r) => r.ViewFor(0).Shop?.Gear.FirstOrDefault(g => host.RunCards.GearById(g).Level <= r.RunOf(0).Level);
            await WalkTo(host, ben, r => Fitting(r) is not null, "a bazaar with a piece the wizard can wear");
            var both = new Lobby[] { host, ben };
            foreach (var l in both) l.RogueState!.GiveGoldForTest(0, 1000);
            string worn = Fitting(host.RogueState!)!;
            host.BuyGear(worn);
            host.EquipGear(worn);
            await Until(() => both.All(l => l.RogueState!.RunOf(0).GearWorn.Contains(worn)), "the piece is worn on both");
            int gold = host.RogueState!.RunOf(0).Gold, bag = host.RogueState.RunOf(0).GearBag.Count;
            host.SellGear(worn);                                                                 // it is not in the bag: refused
            host.SellWorn(worn);
            await Until(() => both.All(l => !l.RogueState!.RunOf(0).GearWorn.Contains(worn)), "the worn piece is off on both");
            Assert.All(both, l => Assert.Equal((gold + Bazaar.GearSellPrice(RunGear.Price(host.RunCards.GearById(worn))), bag), (l.RogueState!.RunOf(0).Gold, l.RogueState.RunOf(0).GearBag.Count)));
        }

        [Fact]
        public async Task The_last_card_of_the_deck_and_a_pile_nobody_knows_are_refused_on_every_computer()
        {
            var (host, ben) = await StartRun(8);
            await WalkTo(host, ben, r => r.ViewFor(0).NodeKind == EventKind.Bazaar, "a bazaar");
            var both = new Lobby[] { host, ben };
            var deck = host.RogueState!.RunOf(0).Deck!;
            string id = deck.Cards.First(c => Pack.Spell(c.SpellId).Level is not null).SpellId;
            host.EditDeck(deck with { Cards = new[] { new DeckCard(id, 2) }, SideCards = Array.Empty<DeckCard>() });
            await Until(() => both.All(l => l.RogueState!.RunOf(0).Deck!.Cards.Sum(c => c.Copies) == 2), "a deck of two cards on both");
            int gold = host.RogueState.RunOf(0).Gold, price = Bazaar.SpellSellPrice(host.RogueState.RunOf(0), host.RunCards, Pack.Spell(id));
            foreach (string pick in new[] { id, "Gear:" + id, "Nowhere:" + id, "9:" + id, "MainDeck:no.such.card", "MainDeck", "" })
                host.PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarSellSpell + pick);
            host.SellSpell(id, SellTab.MainDeck);
            host.SellSpell(id, SellTab.MainDeck);                                                // the last card: refused
            host.EditDeck(host.RogueState.RunOf(0).Deck! with { Name = "after" });               // sent after them, so once it is there the others were answered
            await Until(() => both.All(l => l.RogueState!.RunOf(0).Deck!.Name == "after"), "everything sent has arrived");
            Assert.All(both, l => Assert.Equal((gold + price, 1), (l.RogueState!.RunOf(0).Gold, DeckRules.Copies(l.RogueState.RunOf(0).Deck!, id, false))));
        }

        [Fact]
        public async Task In_a_competitive_run_a_sale_from_the_deck_reaches_the_others_with_the_players_run()
        {
            var host = Host();
            var ben = await Guest(host, "Ben", "ice");
            host.GoTo(LobbyStep.Roguelike);
            host.SetRoguelike(RoguelikeMode.Competitive);
            await Until(() => ben.State.Roguelike == RoguelikeMode.Competitive, "Ben sees competitive");
            Assert.Null(host.StartRoguelike(null, seed: 7));
            await Until(() => host.ContestState is not null && ben.ContestState is not null, "both build the contest");
            var run = host.ContestState!.RunOf(0);
            var spell = Pack.Spell(run.Deck!.Cards.First(c => Pack.Spell(c.SpellId).Level is not null).SpellId);
            var sold = SellList.Sell(run, host.RunCards, spell, SellTab.MainDeck);               // what the solo page does with the player's own run
            Assert.True(sold.Ok);
            host.ReportProgress(-1, new PlayerScore(), sold.Run);
            await Until(() => ben.ContestState!.RunOf(0).Gold == sold.Run.Gold, "the report reached Ben");
            Assert.Equal(DeckRules.Copies(run.Deck, spell.Id, false) - 1, DeckRules.Copies(ben.ContestState!.RunOf(0).Deck!, spell.Id, false));
        }
    }
}
