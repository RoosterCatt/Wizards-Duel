using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests
{
    /// <summary>Task 7.1 on the solo bazaar page: the four tabs of the sell list. What stands in them is tested in Play (BazaarSellTabTests); here the clicks, the question and the place of the board.</summary>
    public sealed class BazaarSellTabScreenTests
    {
        private static ContentPack Pack => SampleContent.StarterPack;

        /// <summary>A fire wizard with one card in all three piles (two or more in the main deck, one treasure card, one free copy), the start set on and a ring in the bag.</summary>
        internal static (Run Run, Spell Spell) ThreePiles(ContentPack pack)
        {
            var run = Runs.New(7, "fire", 2, pack) with { Gold = 100, GearBag = new[] { pack.Gear.First(g => RunGear.IsReal(g) && g.Slot == "ring").Id } };
            var spell = pack.Spell(run.Deck!.Cards.First(c => c.Copies >= 2 && pack.Spell(c.SpellId).Level is not null).SpellId);
            run = run with { Deck = run.Deck with { SideCards = new[] { new DeckCard(spell.Id, 1) } } };
            return (run with { Collection = new Dictionary<string, int> { [spell.Id] = DeckRules.Copies(run.Deck, spell.Id, false) + 2 } }, spell);
        }

        private static (int Main, int Treasure, int Free) Piles(Run run, string id) => (DeckRules.Copies(run.Deck!, id, false), DeckRules.Copies(run.Deck!, id, true), Runs.FreeCopies(run, id));

        private static List<string> Answering(bool yes)
        {
            var asked = new List<string>();
            Sketch.Answer = text => { asked.Add(text); return yes; };
            return asked;
        }

        private static void Go(Action body) => Sta.Run(() => { try { body(); } finally { Sketch.Answer = null; } });

        private static ButtonBase Btn(FrameworkElement page, string id) => Sta.Descendants(page).OfType<ButtonBase>().Single(b => AutomationProperties.GetAutomationId(b) == id);
        private static bool Has(FrameworkElement page, string id) => Sta.Descendants(page).OfType<FrameworkElement>().Any(b => AutomationProperties.GetAutomationId(b) == id);
        private static string[] Words(FrameworkElement page) => Sta.Words(page).ToArray();
        private static void Click(FrameworkElement page, string id) { Btn(page, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Sta.Layout(page, 1280, 720); }

        [Fact]
        public void Each_tab_shows_its_own_pile_a_sale_takes_the_copy_of_the_open_tab_and_the_tab_stays_open() => Go(() =>
        {
            var (run, spell) = ThreePiles(Pack);
            var (main, _, _) = Piles(run, spell.Id);
            var page = new RunEventPage(run, BazaarTabsScreenTests.At(50), Pack);
            page.ChooseBazaarTab("Sell");
            Sta.Layout(page, 1280, 720);
            Assert.Equal(SellList.Tabs.Select(t => SellList.TabText(page.Run, Pack, t)), SellList.Tabs.Select(t => Sta.Said(Btn(page, $"BazaarSellTab_{t}"))));      // how many things are in each
            Assert.True(((ActionButton)Btn(page, "BazaarSellTab_Gear")).Picked);                 // it opens on Gear: what you wear and the bag, and no card
            Assert.Contains("You wear", Words(page));
            Assert.Contains("In your bag", Words(page));
            Assert.False(Has(page, $"BazaarSell_{spell.Id}"));

            int price = Bazaar.SpellSellPrice(run, Pack, spell);
            var asked = Answering(yes: false);
            Click(page, "BazaarSellTab_Collection");
            Assert.Equal(new[] { SellTab.Collection }, SellList.Tabs.Where(t => Sta.On(Btn(page, $"BazaarSellTab_{t}"))));
            Assert.False(Has(page, $"BazaarSellGear_{run.GearBag[0]}"));                         // CONTROL: one tab at a time
            Assert.Contains($"{spell.Name} x1", Words(page));
            Click(page, $"BazaarSell_{spell.Id}");
            Assert.Empty(asked);                                                                // a free copy goes without a question
            Assert.Equal((main, 1, 0), Piles(page.Run, spell.Id));
            Assert.Equal(100 + price, page.Run.Gold);
            Assert.Equal(SellTab.Collection, page.SellTabShown);                                 // still open, and empty now
            Assert.Contains("You have no cards outside your deck.", Words(page));
            Assert.Equal("Collection (0)", Sta.Said(Btn(page, "BazaarSellTab_Collection")));

            Click(page, "BazaarSellTab_Treasure");
            Click(page, $"BazaarSell_{spell.Id}");
            Assert.Equal(new[] { SellList.Question(run, Pack, spell) }, asked);                  // out of the deck: asked first, and "Keep it" changes nothing
            Assert.Equal((main, 1, 0), Piles(page.Run, spell.Id));
            asked = Answering(yes: true);
            Click(page, $"BazaarSell_{spell.Id}");
            Assert.Single(asked);
            Assert.Equal((main, 0, 0), Piles(page.Run, spell.Id));
            Assert.Contains("You have no treasure cards in your deck.", Words(page));

            Click(page, "BazaarSellTab_MainDeck");
            Assert.Contains($"{spell.Name} x{main}", Words(page));
            Click(page, $"BazaarSell_{spell.Id}");
            Assert.Equal((main - 1, 0, 0), Piles(page.Run, spell.Id));
            Assert.Equal(100 + 3 * price, page.Run.Gold);
            Assert.Equal(SellTab.MainDeck, page.SellTabShown);
        });

        [Fact]
        public void A_sale_keeps_the_place_in_a_long_list() => Go(() =>
        {
            if (ArcanaDuel.Art.NewLook.On) return;          // a page of the new look keeps its place by another way: NewLookListPlaceTests
            var (run, _) = ThreePiles(Pack);
            var more = Pack.Spells.Where(s => s.Level is not null && s.GoesInDecks && s.VersionOf is null && !s.HasVersions).Take(250).ToDictionary(s => s.Id, _ => 5);
            var page = new RunEventPage(run with { Collection = more }, BazaarTabsScreenTests.At(50), Pack);
            page.ChooseBazaarTab("Sell");
            Sta.Layout(page, 1280, 720);
            Click(page, "BazaarSellTab_Collection");
            ScrollViewer Board() => Sta.Descendants(page).OfType<ScrollViewer>().Single(v => Sta.Descendants((DependencyObject)v.Content).OfType<ButtonBase>().Any(b => AutomationProperties.GetAutomationId(b) == "BazaarSellTab_Gear"));
            Board().ScrollToVerticalOffset(700);
            Sta.Layout(page, 1280, 720);
            Assert.Equal(700, Board().VerticalOffset);
            var before = Board();
            page.Sell(more.Keys.Last());
            Sta.Layout(page, 1280, 720);
            Sta.Layout(page, 1280, 720);
            Assert.NotSame(before, Board());                                                     // the page was built again ...
            Assert.Equal(700, Board().VerticalOffset);                                           // ... and stands where it stood
        });
    }

    /// <summary>The same list in the bazaar of a run with others: the real windows over a real lobby.</summary>
    public sealed partial class CoopF2ScreenTests
    {
        [Fact]
        public void The_party_bazaar_sells_from_the_open_tab_on_both_computers_asks_before_a_deck_card_goes_and_keeps_its_tab_and_place() => Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                var (seed, path) = PathTo(host, EventKind.Bazaar);
                Started(seed, host, guest);
                Walk(host, guest, path);
                Assert.True(Sta.Pump(() => OnPage(host, "Bazaar") && OnPage(guest, "Bazaar"), Wait), "both windows are at the bazaar");
                Core.Spell spell = null!;
                Run Mine(MainWindow w) => w.Lobby!.RogueState!.RunOf(0);
                (int Main, int Free) Piles(MainWindow w) => (DeckRules.Copies(Mine(w).Deck!, spell.Id, false), Runs.FreeCopies(Mine(w), spell.Id));
                spell = host.MultiPack.Spell(Mine(host).Deck!.Cards.First(c => c.Copies >= 2 && host.MultiPack.Spell(c.SpellId).Level is not null).SpellId);
                host.Lobby!.EditDeck(Mine(host).Deck! with { SideCards = Array.Empty<DeckCard>() });
                Assert.True(Sta.Pump(() => Mine(guest).Deck!.SideCards.Count == 0 && host.MultiView!.Me.Deck!.SideCards.Count == 0, Wait), "a deck with no treasure cards");
                Press(host, "BazaarTab_Sell");
                var page = Page<RogueBoardPage>(host);
                Assert.True(Has(page, "BazaarSellTab_Gear"));
                Press(host, "BazaarSellTab_Treasure");
                page = Page<RogueBoardPage>(host);
                Assert.Contains("You have no treasure cards in your deck.", Words(page));        // an empty tab says so
                Press(host, "BazaarSellTab_MainDeck");
                page = Page<RogueBoardPage>(host);
                page.Scroll.ScrollToEnd();
                Sta.Layout(page, 1280, 720);
                double at = page.Scroll.VerticalOffset;
                if (!ArcanaDuel.Art.NewLook.On) Assert.True(at > 20, $"the board is long enough to scroll ({at})");

                var asked = new List<string>();
                bool yes = false;
                Sketch.Answer = text => { asked.Add(text); return yes; };
                var (main, free) = Piles(host);
                int gold = Mine(host).Gold, price = Bazaar.SpellSellPrice(Mine(host), host.MultiPack, spell);
                Press(host, $"BazaarSell_{spell.Id}");
                Assert.Equal(new[] { SellList.Question(Mine(host), host.MultiPack, spell) }, asked);
                Assert.Equal((main, free), Piles(host));                                         // "Keep it"
                yes = true;
                Press(host, $"BazaarSell_{spell.Id}");
                Assert.True(Sta.Pump(() => Piles(host) == (main - 1, free) && Piles(guest) == (main - 1, free) && !ReferenceEquals(host.Content, page), Wait), "sold on both computers, and the page is drawn again");
                Assert.Equal((gold + price, gold + price), (Mine(host).Gold, Mine(guest).Gold));
                page = Page<RogueBoardPage>(host);
                Sta.Layout(page, 1280, 720);
                Assert.True(Sta.On(Btn(page, "BazaarSellTab_MainDeck")));          // the same tab, in the same place, or at the end when the page is shorter now (three copies to combine are only two)
                Assert.Equal(Math.Min(at, page.Scroll.ScrollableHeight), page.Scroll.VerticalOffset, 1.0);
            }
            finally { Sketch.Answer = null; Finish(guest, host); }
        });
    }
}
