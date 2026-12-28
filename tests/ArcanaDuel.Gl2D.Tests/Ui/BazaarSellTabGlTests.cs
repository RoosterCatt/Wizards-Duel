using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui
{
    /// <summary>Task 7.1 on the solo bazaar page, the Gl2D twin of the WPF BazaarSellTabScreenTests: the clicks on the four tabs, the question and the place of the board.</summary>
    [Collection("GlSounds")]
    public sealed class BazaarSellTabGlTests
    {
        private static readonly UiFonts Fonts = UiFonts.Lato();
        private static ContentPack Pack => SampleContent.StarterPack;

        /// <summary>A fire wizard with one card in all three piles (two or more in the main deck, one treasure card, one free copy), the start set on and a ring in the bag.</summary>
        internal static (RogueRun Run, Spell Spell) ThreePiles(ContentPack pack)
        {
            var run = Runs.New(7, "fire", 2, pack) with { Gold = 100, GearBag = new[] { pack.Gear.First(g => RunGear.IsReal(g) && g.Slot == "ring").Id } };
            var spell = pack.Spell(run.Deck!.Cards.First(c => c.Copies >= 2 && pack.Spell(c.SpellId).Level is not null).SpellId);
            run = run with { Deck = run.Deck with { SideCards = new[] { new DeckCard(spell.Id, 1) } } };
            return (run with { Collection = new Dictionary<string, int> { [spell.Id] = DeckRules.Copies(run.Deck, spell.Id, false) + 2 } }, spell);
        }

        private static (int Main, int Treasure, int Free) Piles(RogueRun run, string id) => (DeckRules.Copies(run.Deck!, id, false), DeckRules.Copies(run.Deck!, id, true), Runs.FreeCopies(run, id));

        private static List<string> Answering(bool yes)
        {
            var asked = new List<string>();
            Sketch.Answer = text => { asked.Add(text); return yes; };
            return asked;
        }

        private static void Go(Action body) { try { body(); } finally { Sketch.Answer = null; } }

        private static void Frame(UiHost host) => Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });

        private static List<string> Words(Element e)
        {
            var found = new List<string>();
            void Walk(Element x)
            {
                if (x is TextBlock t) found.Add(t.Text);
                if (x is PaperView.Back paper) found.AddRange(paper.Words);
                foreach (var c in x.VisualChildren) Walk(c);
            }
            Walk(e);
            return found;
        }

        /// <summary>A real click in the middle of a board that is in sight, else its key (a line scrolled out of sight).</summary>
        private static void Click(UiHost host, RunEventPage page, string id, bool mouse = true)
        {
            var board = page.Button(id)!;
            if (mouse)
            {
                var r = HoverTip.OnScreen(board);
                var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
                host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
                host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
                host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
            }
            else board.OnKeyDown(new KeyEventArgs(Key.Enter));
            Frame(host);
        }

        [Fact]
        public void Each_tab_shows_its_own_pile_a_sale_takes_the_copy_of_the_open_tab_and_the_tab_stays_open() => Go(() =>
        {
            var (run, spell) = ThreePiles(Pack);
            var (main, _, _) = Piles(run, spell.Id);
            var page = new RunEventPage(run, BazaarTabsGlTests.At(50), Pack);
            page.ChooseBazaarTab("Sell");
            var host = new UiHost(Fonts) { Root = page };
            Frame(host);
            Assert.Equal(SellList.Tabs.Select(t => SellList.TabText(page.Run, Pack, t)), SellList.Tabs.Select(t => page.Button($"BazaarSellTab_{t}")!.Text));
            Assert.True(page.Button("BazaarSellTab_Gear")!.On());
            Assert.Contains("You wear", Words(page));
            Assert.Contains("In your bag", Words(page));
            Assert.Null(page.Button($"BazaarSell_{spell.Id}"));

            int price = Bazaar.SpellSellPrice(run, Pack, spell);
            var asked = Answering(yes: false);
            Click(host, page, "BazaarSellTab_Collection");
            Assert.Equal(new[] { SellTab.Collection }, SellList.Tabs.Where(t => page.Button($"BazaarSellTab_{t}")!.On()));
            Assert.Null(page.Button($"BazaarSellGear_{run.GearBag[0]}"));                        // CONTROL: one tab at a time
            Click(host, page, $"BazaarSell_{spell.Id}");
            Assert.Empty(asked);
            Assert.Equal((main, 1, 0), Piles(page.Run, spell.Id));
            Assert.Equal(100 + price, page.Run.Gold);
            Assert.Equal(SellTab.Collection, page.SellTabShown);
            Assert.Contains("You have no cards outside your deck.", string.Join(" ", Words(page)));
            Assert.Equal("Collection (0)", page.Button("BazaarSellTab_Collection")!.Text);

            Click(host, page, "BazaarSellTab_Treasure");
            Click(host, page, $"BazaarSell_{spell.Id}");
            Assert.Equal(new[] { SellList.Question(run, Pack, spell) }, asked);
            Assert.Equal((main, 1, 0), Piles(page.Run, spell.Id));                               // "Keep it"
            asked = Answering(yes: true);
            Click(host, page, $"BazaarSell_{spell.Id}");
            Assert.Single(asked);
            Assert.Equal((main, 0, 0), Piles(page.Run, spell.Id));

            Click(host, page, "BazaarSellTab_MainDeck");
            Click(host, page, $"BazaarSell_{spell.Id}", mouse: false);
            Assert.Equal((main - 1, 0, 0), Piles(page.Run, spell.Id));
            Assert.Equal(100 + 3 * price, page.Run.Gold);
            Assert.Equal(SellTab.MainDeck, page.SellTabShown);
        });

        [Fact]
        public void A_sale_keeps_the_place_in_a_long_list() => Go(() =>
        {
            var (run, _) = ThreePiles(Pack);
            var more = Pack.Spells.Where(s => s.Level is not null && s.GoesInDecks && s.VersionOf is null && !s.HasVersions).Take(250).ToDictionary(s => s.Id, _ => 5);
            var page = new RunEventPage(run with { Collection = more }, BazaarTabsGlTests.At(50), Pack);
            var host = new UiHost(Fonts) { Root = page };
            page.ChooseSellTab(SellTab.Collection);
            Frame(host);
            if (Seen.New) return;          // a page of the new look keeps its place by another way: NewLookListPlaceGlTests
            var before = page.PlaceScroll!;
            before.ScrollToVerticalOffset(700);
            Frame(host);
            Assert.Equal(700, before.VerticalOffset);
            page.Sell(more.Keys.Last());
            Frame(host);
            Assert.NotSame(before, page.PlaceScroll);
            Assert.Equal(700, page.PlaceScroll!.VerticalOffset);
            page.ChooseSellTab(SellTab.Treasure);                                                // a short tab: the place becomes its end, never past it
            Frame(host);
            Assert.InRange(page.PlaceScroll!.VerticalOffset, 0, 400);
        });
    }

    /// <summary>The same list in the bazaar of a run with others, over a real lobby.</summary>
    public sealed partial class RogueMultiplayerGlTests
    {
        /// <summary>The page's own memory at this bazaar with a place open.</summary>
        private static CoopNodeState AtPlace(RogueSession s, string place, SellTab sell = SellTab.Gear)
        {
            var state = new CoopNodeState();
            state.Observe(s.ViewFor(0));
            state.Tab.Choose(place);
            state.SellTab = sell;
            return state;
        }

        /// <summary>A collection long enough to scroll.</summary>
        private static RogueRun ManyCards(RogueRun run) => run with { Collection = Pack.Spells.Where(s => s.Level is not null && s.GoesInDecks && s.VersionOf is null && !s.HasVersions).Take(120).ToDictionary(s => s.Id, _ => 5) };

        [Fact]
        public void The_party_bazaar_sells_from_the_open_tab_and_a_question_stays_when_the_page_is_drawn_again()
        {
            var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: r => r with { Gold = 100, Deck = r.Deck! with { SideCards = Array.Empty<DeckCard>() } });
            var pack = lobby.RunCards;
            var deck = s.RunOf(0).Deck!;
            var spell = pack.Spell(deck.Cards.First(c => c.Copies >= 2 && pack.Spell(c.SpellId).Level is not null).SpellId);
            int Main() => DeckRules.Copies(s.RunOf(0).Deck!, spell.Id, false);
            var state = AtPlace(s, "Sell");
            RogueBoardPage page = null!;
            UiHost ui = null!;
            void Draw() => page = Shown(out ui, lobby, s, state, redraw: Draw);
            Draw();
            Assert.Equal(SellList.Tabs.Select(t => SellList.TabText(s.RunOf(0), pack, t)), SellList.Tabs.Select(t => page.Buttons[$"BazaarSellTab_{t}"].Text));
            Press(ui, page, "BazaarSellTab_Treasure");
            Assert.Contains("You have no treasure cards in your deck.", string.Join(" ", Words(page)));
            Press(ui, page, "BazaarSellTab_MainDeck");
            Assert.True(page.Buttons["BazaarSellTab_MainDeck"].On());

            int main = Main(), gold = s.RunOf(0).Gold, price = Bazaar.SpellSellPrice(s.RunOf(0), pack, spell);
            string question = SellList.Question(s.RunOf(0), pack, spell);
            bool Asked() => string.Join(" ", Words(page)).Contains("This takes it out of your deck.", StringComparison.Ordinal);
            Press(ui, page, $"BazaarSell_{spell.Id}");
            Assert.True(Asked(), "the question is on the page");
            Assert.Equal(main, Main());
            Draw();                                                                             // a friend bought something: the page is drawn again
            Assert.True(Asked(), "and it is still there");
            Click(ui, All<ActionButton>(page).Single(b => b.Text == "Keep it"));
            Assert.False(Asked());
            Assert.Equal(main, Main());
            Draw();
            Assert.False(Asked(), "answered: it does not come back");

            Press(ui, page, $"BazaarSell_{spell.Id}");
            Frame(ui, TallW, TallH);
            Click(ui, All<ActionButton>(page).Single(b => b.Text == "Sell" && b != page.Buttons["BazaarTab_Sell"]));
            Assert.Equal((main - 1, gold + price), (Main(), s.RunOf(0).Gold));
            Draw();
            Assert.Equal(SellTab.MainDeck, state.SellTab);                                       // the tab stays open
            Assert.Equal(main - 1 > 0, page.Buttons.ContainsKey($"BazaarSell_{spell.Id}"));
        }

        [Fact]
        public void The_party_bazaar_keeps_its_place_when_it_is_drawn_again()
        {
            var (lobby, s, _) = CoopAt(EventKind.Bazaar, before: ManyCards);
            var state = AtPlace(s, "Sell", SellTab.Collection);
            var page = PageOf(lobby, s, state);
            var ui = Mount(page);
            double down = Wheel(page, () => Frame(ui));
            var next = PageOf(lobby, s, state);
            Mount(next);
            Assert.NotSame(page, next);
            Assert.Equal(down, next.Scroll.VerticalOffset);
            var fresh = PageOf(lobby, s, AtPlace(s, "Sell", SellTab.Collection));                                    // CONTROL: another stop on the road starts at the top
            Mount(fresh);
            Assert.Equal(0, fresh.Scroll.VerticalOffset);
        }
    }
}
