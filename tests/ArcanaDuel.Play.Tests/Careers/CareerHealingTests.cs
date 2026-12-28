using System.Text;
using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>Totems, wisps, the numbers of the website, found cards and the card market (user 2026-12-23).</summary>
public sealed class CareerHealingTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private readonly string _folder = Directory.CreateTempSubdirectory("career-healing").FullName;
    public void Dispose() => Directory.Delete(_folder, true);

    private static Career New(int level = 1, int seed = 7)
    {
        var c = Career.New(new Guid(1, 2, 3, new byte[8]), seed, "fire", Pack);
        return c with { Wizard = c.Wizard with { Level = level, Health = WizardLevels.Exact("fire", level).Health } };
    }

    /// <summary>The game's own pool file with this as its <c>career</c>.</summary>
    private static ContentPack With(string career)
    {
        var root = JsonNode.Parse(SampleContent.DefaultRoguePoolBytes)!.AsObject();
        root["career"] = JsonNode.Parse(career);
        return RunPools.FromBytes(Encoding.UTF8.GetBytes(root.ToJsonString()))!.Value.RunPack;
    }

    [Fact]
    public void The_numbers_come_from_the_website_and_a_bad_one_is_the_built_in_one()
    {
        Assert.Equal(new CareerNumbers(25, 3, 20, 2, CareerHealing.Both, 1, 3, 6, 20), CareerNumbers.Of(Pack));
        Assert.Equal(new CareerNumbers(40, 10, 50, 5, CareerHealing.Wisps, 2, 5, 12, 35),
            CareerNumbers.Of(With("""{"otherSchoolShare":40,"eliteShare":10,"gearDrop":50,"cardDrop":5,"healing":"wisps","totemsPerIsland":2,"totemUses":5,"wispsPerIsland":12,"wispPercent":35}""")));
        Assert.Equal(CareerNumbers.BuiltIn with { GearDrop = 0 },
            CareerNumbers.Of(With("""{"otherSchoolShare":101,"eliteShare":-1,"gearDrop":0,"cardDrop":"many","healing":"beer","totemsPerIsland":3,"totemUses":0,"wispsPerIsland":13,"wispPercent":0}""")));
        Assert.Equal(CareerNumbers.BuiltIn, CareerNumbers.Of(With("7")));
    }

    [Theory]
    [InlineData(CareerHealing.Both, 1, 6), InlineData(CareerHealing.Totems, 1, 0), InlineData(CareerHealing.Wisps, 0, 6), InlineData(CareerHealing.None, 0, 0)]
    public void The_healing_choice_says_what_stands_there(CareerHealing healing, int totems, int wisps)
    {
        var n = CareerNumbers.BuiltIn with { Healing = healing };
        Assert.Equal((totems, wisps), (n.Totems, n.Wisps));
        foreach (string place in new[] { "toaster-peak", "arc-1" })
            foreach (int many in new[] { 0, 1, 2 }) Assert.Equal(many, CareerWalk.Spots(place, many).Count(s => s.Kind == SpotKind.Totem));
    }

    [Fact]
    public void A_totem_fills_health_and_mana_three_times_and_again_after_the_square()
    {
        var n = CareerNumbers.BuiltIn;
        var c = CareerRules.Enter(New(), "toaster-peak");
        Assert.Equal("You are full already.", CareerRules.WhyNotTotem(c, c.At, 0, n));
        Assert.Same(c, CareerRules.UseTotem(c, c.At, 0, n));             // no use is spent
        for (int left = 3; left > 0; left--)
        {
            Assert.Equal(left, CareerRules.TotemLeft(c, c.At, 0, n));
            c = c with { Wizard = c.Wizard with { Health = 3, Mana = 1 } };
            c = CareerRules.UseTotem(c, c.At, 0, n);
            Assert.Equal((RunGear.MaxHealth(c.Wizard), (int?)null), (c.Wizard.Health, c.Wizard.Mana));
        }
        c = c with { Wizard = c.Wizard with { Health = 3 } };
        Assert.StartsWith("This totem is empty for you.", CareerRules.WhyNotTotem(c, c.At, 0, n));
        Assert.Equal(3, CareerRules.UseTotem(c, c.At, 0, n).Wizard.Health);
        Assert.Equal(3, CareerRules.TotemLeft(c, c.At, 1, n));             // another totem, another island
        Assert.Equal(3, CareerRules.TotemLeft(c, "freezer-fjord", 0, n));
        Assert.Equal(3, CareerRules.TotemLeft(CareerRules.ToSquare(c), "toaster-peak", 0, n));
    }

    [Fact]
    public void A_wisp_gives_a_fifth_and_five_fill_a_wizard_up()
    {
        var n = CareerNumbers.BuiltIn;
        var c = New();
        int most = RunGear.MaxHealth(c.Wizard), mana = RunGear.MaxMana(c.Wizard, Pack);
        c = c with { Wizard = c.Wizard with { Health = 0, Mana = 0 } };
        c = CareerRules.Catch(c, false, n, Pack);
        Assert.Equal((most * 20 + 50) / 100, c.Wizard.Health);
        for (int i = 0; i < 4; i++) c = CareerRules.Catch(c, false, n, Pack);
        Assert.InRange(c.Wizard.Health, most - 3, most);
        for (int i = 0; i < 5; i++) c = CareerRules.Catch(c, true, n, Pack);
        Assert.InRange(RunGear.ManaOf(c.Wizard, Pack), mana - 3, mana);
        var off = c with { Wizard = c.Wizard with { ManaOff = true, Mana = 1 } };
        Assert.Same(off, CareerRules.Catch(off, true, n, Pack));
    }

    [Fact]
    public void Wisps_come_to_who_needs_them_keep_away_from_who_is_full_and_come_back_later()
    {
        var wisps = new CareerWisps();
        wisps.In("a", 6, 11, mana: true);
        Assert.Equal((6, 3), (wisps.All.Count, wisps.All.Count(w => w.IsMana)));
        Assert.All(wisps.All, w => Assert.InRange(w.Z, CareerWalk.Near, CareerWalk.Far));
        var red = wisps.All.First(w => !w.IsMana);
        double x = red.X, z = red.Z;
        for (int i = 0; i < 120; i++) Assert.Empty(wisps.Step(1 / 60.0, x, z, false, false));      // full: nothing is caught
        Assert.True(Math.Sqrt(Math.Pow(red.X - x, 2) + Math.Pow(red.Z - z, 2)) > CareerWisps.Caught);
        int caught = 0;
        for (int i = 0; i < 120 && caught == 0; i++) caught += wisps.Step(1 / 60.0, red.X - 60, red.Z, true, false).Count(w => ReferenceEquals(w, red));
        Assert.Equal((1, 0.0), (caught, red.Shown));
        for (double t = 0; t < CareerWisps.GoneSeconds - .5; t += .05) wisps.Step(.05, -9000, 0, false, false);
        Assert.Equal(0, red.Shown);
        for (int i = 0; i < 30; i++) wisps.Step(.05, -9000, 0, false, false);
        Assert.True(red.Shown > .5);
        wisps.In("b", 4, 11, mana: false);
        Assert.All(wisps.All, w => Assert.False(w.IsMana));
    }

    [Fact]
    public void Walking_in_a_real_world_catches_wisps_and_none_float_in_the_square()
    {
        var (game, _) = SoloCareer.Open(new CareerStore(_folder), "Sam", 1, Pack, New());
        game!.Step(.016, 0, 0);
        Assert.Empty(game.Wisps.All);
        game.Travel("toaster-peak");
        game.Step(.016, 0, 0);
        Assert.Equal(6, game.Wisps.All.Count);
        game.Change(game.Mine with { Wizard = game.Mine.Wizard with { Health = 1 } });
        var heard = new List<bool>();
        game.Caught += heard.Add;
        var red = game.Wisps.All.First(w => !w.IsMana);
        game.Walker.Put(red.X, red.Z);
        for (int i = 0; i < 60 && heard.Count == 0; i++) game.Step(.016, 0, 0);
        Assert.Equal(new[] { false }, heard);
        Assert.True(game.Mine.Wizard.Health > 1);
        game.Dispose();
    }

    [Fact]
    public void Shares_and_drops_go_by_their_numbers()
    {
        static CareerFight Path(Career c, ContentPack pack, int spot) => CareerDuels.Fight(c, new[] { new CoopPlayer(c.Wizard, "") }, "toaster-peak", CareerFightKind.Path, spot, pack);
        var none = With("""{"otherSchoolShare":0,"eliteShare":0,"gearDrop":0,"cardDrop":0}""");
        var all = With("""{"otherSchoolShare":100,"eliteShare":100,"gearDrop":100,"cardDrop":100}""");
        for (int seed = 1; seed <= 12; seed++)
            for (int spot = 0; spot < 3; spot++)
            {
                var c = CareerRules.Enter(New(12, seed), "toaster-peak");
                c = c.With("toaster-peak", c.StateOf("toaster-peak") with { Level = 12 });        // there is no gear for level 1
                var (plain, wild) = (Path(c, none, spot), Path(c, all, spot));
                Assert.Equal("fire", plain.Duel.Plan.SideB[0].School);
                    Assert.True(wild.Duel.Plan.SideB[0].School != "fire" || wild.Elite);
                var (dry, wet) = (CareerRules.After(c, plain, true, 50, null, none), CareerRules.After(c, wild, true, 50, null, all));
                Assert.Empty(dry.GearPicks);
                Assert.Null(dry.Card);
                Assert.Single(wet.GearPicks);
                Assert.Equal(1, wet.Career.Cards[wet.Card!]);
                Assert.True(all.AnySpell(wet.Card!)!.Level <= wet.Career.Level);
                Assert.Null(CareerRules.After(c, wild, false, 0, null, all).Card);
                Assert.Contains(CareerWords.Result(wet, wild, all), l => l.StartsWith("You found a spell card"));
            }
    }

    // ---- cards

    [Fact]
    public void A_bought_card_goes_into_the_deck_without_being_learned_and_can_be_sold_once()
    {
        var c = New(30) with { };
        c = c with { Wizard = c.Wizard with { Gold = 5000 } };
        var offers = CareerMarket.Offers(c, Pack);
        Assert.Equal(CareerMarket.Shelf, offers.Count);
        Assert.Equal(offers.Select(o => o.Spell.Id), CareerMarket.Offers(c, Pack).Select(o => o.Spell.Id));       // the same until the next trip
        Assert.All(offers, o => Assert.True(o.Spell.Level <= 30));
        var offer = offers.First(o => !CareerSpells.IsTrained(c, o.Spell.Id));
        var bought = CareerMarket.Buy(c, offer);
        Assert.Equal((5000 - offer.Price, 1), (bought.Wizard.Gold, bought.Cards[offer.Spell.Id]));
        Assert.DoesNotContain(CareerMarket.Offers(bought, Pack), o => o.Slot == offer.Slot);
        Assert.Equal(CareerMarket.Shelf, CareerMarket.Offers(CareerRules.Enter(bought, "toaster-peak"), Pack).Count);
        Assert.Equal(1, CareerSpells.Pool(bought, Pack, bought.Wizard.Deck!)[offer.Spell.Id]);
        Assert.False(CareerSpells.IsTrained(bought, offer.Spell.Id));

        // It lies in the deck: sold, it leaves it.
        var inDeck = bought with { Wizard = bought.Wizard with { Deck = DeckRules.Add(bought.Wizard.Deck!, offer.Spell, false) } };
        var sold = CareerMarket.Sell(inDeck, offer.Spell.Id, Pack);
        Assert.Equal(inDeck.Wizard.Gold + CareerMarket.SellPrice(inDeck, Pack, offer.Spell), sold.Wizard.Gold);
        Assert.Equal(0, DeckRules.Copies(sold.Wizard.Deck!, offer.Spell.Id, false));
        Assert.Empty(sold.Cards);
        Assert.Same(sold, CareerMarket.Sell(sold, offer.Spell.Id, Pack));
        Assert.True(CareerMarket.SellPrice(c, Pack, offer.Spell) < offer.Price, "buying and selling never brings gold");
        // A trained spell can not be sold.
        Assert.Equal("You have no such card to sell.", CareerMarket.WhyNotSell(c, c.Trained[0], Pack));
        var poor = c with { Wizard = c.Wizard with { Gold = 0 } };
        Assert.Same(poor, CareerMarket.Buy(poor, offer));
    }

    [Fact]
    public void Old_careers_without_the_new_fields_still_load()
    {
        var store = new CareerStore(_folder);
        store.Save("Sam", 1, New());
        string file = Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories).First(f => File.ReadAllText(f).Contains("\"totems\""));
        var root = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
        void Strip(JsonObject o)
        {
            foreach (string name in new[] { "totems", "cards", "bought", "market", "z" }) o.Remove(name);
            
        }
        Strip(root);
        File.WriteAllText(file, root.ToJsonString());
        var c = store.Load("Sam", 1).Career;
        Assert.NotNull(c);
        Assert.Empty(c!.Totems);
        Assert.Empty(c.Market);
        Assert.Equal(CareerWalk.Road, new Walker(c.X, c.Z).Z);
    }

    [Fact]
    public void How_much_health_enemies_keep_goes_by_arc_kind_and_party()
    {
        var h = CareerHealth.BuiltIn;
        Assert.Equal(new[] { 20, 60, 87, 100 }, Enumerable.Range(1, 4).Select(n => h.Share(2, false, CareerFightKind.Boss, n)));     // 80 off, 40, 13, nothing
        Assert.Equal((25, 25, 40), (h.Share(2, false, CareerFightKind.Room, 1), h.Share(2, true, CareerFightKind.Room, 1), h.Share(2, true, CareerFightKind.Boss, 1)));
        Assert.Equal(100, h.Share(5, false, CareerFightKind.Path, 1));
        var own = CareerNumbers.Of(With("""{"healthPath2":33,"healthBoss5":0,"healthArcBoss1":101,"healthRoom3":"all","healthTwo":0,"healthThree":100,"healthFullUpTo":900}""")).Health;
        Assert.Equal(h with { Arc2 = h.Arc2 with { Path = 33 }, Two = 0, Three = 100, FullUpTo = 900 }, own);
        Assert.Equal((100, 33), (own.Share(2, false, CareerFightKind.Path, 2), own.Share(2, false, CareerFightKind.Path, 3)));
    }

    [Fact]
    public void Every_fight_of_a_career_has_thirty_seconds_to_choose_also_alone()
    {
        var c = New(20);
        var place = CareerMap.All.First(p => p.Kind != PlaceKind.Arc && p.Kind != PlaceKind.Square).Id;
        foreach (int wizards in new[] { 1, 3 })
            Assert.Equal(30, CareerDuels.Fight(c, Enumerable.Range(0, wizards).Select(i => new CoopPlayer(c.Wizard, $"W{i}")).ToArray(), place, CareerFightKind.Path, 0, Pack).Duel.Plan.TurnSeconds);
        Assert.Equal(30, CareerDuels.BetFight(c with { Wizard = c.Wizard with { Gold = 50 } }, 10, false, Pack).Duel.Plan.TurnSeconds);
    }

    [Fact]
    public void The_enemies_of_a_real_fight_have_that_health()
    {
        var pack = With("""{"healthPath3":37}""");
        var place = CareerMap.All.First(p => p.Stretch == 3 && p.Kind != PlaceKind.Arc && p.Kind != PlaceKind.Square);
        var c = New(100);
        c = c.With(place.Id, c.StateOf(place.Id) with { Level = 100 });
        IEnumerable<int> Health(ContentPack p, int wizards) =>
            CareerDuels.Fight(c, Enumerable.Range(0, wizards).Select(i => new CoopPlayer(c.Wizard, $"W{i}")).ToArray(), place.Id, CareerFightKind.Path, 0, p).Duel.Plan.SideB.Select(s => s.HealthPercent).Distinct();
        Assert.Equal(new[] { 37 }, Health(pack, 1));
        Assert.Equal(new[] { 69 }, Health(pack, 2));            // 63 off, half of it
        Assert.Equal(new[] { 100 }, Health(pack, 4));
        Assert.Equal(new[] { 100 }, Health(With("""{"healthPath3":37,"healthFullUpTo":100000}"""), 1));
    }

    [Fact]
    public void The_small_party_help_of_the_roguelike_changes_nothing_in_a_career()
    {
        var root = JsonNode.Parse(SampleContent.DefaultRoguePoolBytes)!.AsObject();
        root["smallParty"] = JsonNode.Parse("""{"one":1,"two":2,"three":3,"goneAtLevel":9,"laterOne":5,"laterTwo":6,"laterThree":7,"fullHealthUpTo":100000}""");
        var other = RunPools.FromBytes(Encoding.UTF8.GetBytes(root.ToJsonString()))!.Value.RunPack;
        Assert.Equal(5, RunPools.Of(other)!.SmallParty.LaterOne);
        foreach (var place in CareerMap.All.Where(p => p.Kind != PlaceKind.Square))
            foreach (var kind in new[] { CareerFightKind.Path, CareerFightKind.Room, CareerFightKind.Boss })
                foreach (int wizards in new[] { 1, 2, 4 })
                {
                    if (place.Kind == PlaceKind.Arc && kind == CareerFightKind.Path) continue;
                    var c = New(60);
                    c = c.With(place.Id, c.StateOf(place.Id) with { Level = 60 });
                    int[] Health(ContentPack p) => CareerDuels.Fight(c, Enumerable.Range(0, wizards).Select(i => new CoopPlayer(c.Wizard, $"W{i}")).ToArray(), place.Id, kind, 0, p).Duel.Plan.SideB.Select(s => s.HealthPercent).ToArray();
                    Assert.Equal(Health(Pack), Health(other));
                }
    }
}
