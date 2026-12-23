using System.Text;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>[user 2026-12-22, plan "Decks"] A run starts with room for 30 cards and 10 treasure cards, and a deck piece gives more with its level: 32/11 at 5, 36/13 at 15, 42/16 at 25, 50/20 at 35, 60/25 from 45 on;
/// the levels between lie half way (OURS). A run saved before that keeps 60 and 25.</summary>
public sealed class DeckRoomTests : IDisposable
{
    private static readonly ContentPack Pack = SampleContent.StarterPack;
    private static readonly ContentPack Real = Pools();
    private static ContentPack Pools()
    {
        var pools = RunPools.Parse(Encoding.UTF8.GetString(SampleContent.DefaultRoguePoolBytes))!;
        return RunPools.Apply(SampleContent.PackWithLanes(pools.CardLanes()), pools);
    }

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "run-deck-room-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true); }

    private static Gear Plain(int level) => new("t.deck", "t") { Slot = "deck", Level = level };

    [Theory]
    [InlineData(5, 32, 11)]
    [InlineData(10, 34, 12)]
    [InlineData(15, 36, 13)]
    [InlineData(20, 39, 15)]            // 14.5, half up
    [InlineData(25, 42, 16)]
    [InlineData(30, 46, 18)]
    [InlineData(35, 50, 20)]
    [InlineData(40, 55, 23)]            // 22.5, half up
    [InlineData(45, 60, 25)]
    [InlineData(50, 60, 25)]
    [InlineData(55, 62, 26)]            // 61.5 and 25.96: user 2026-12-22, evenly on to 100 and 50 at level 180
    [InlineData(80, 69, 31)]            // 69.2 and 30.8
    [InlineData(115, 80, 38)]           // 37.5, half up
    [InlineData(150, 91, 44)]           // 90.8 and 44.2
    [InlineData(180, 100, 50)]
    public void A_deck_piece_gives_the_room_of_its_level(int level, int cards, int treasure)
    {
        // A piece without numbers of its own, as most pieces of the website are ...
        var limits = RunGear.DeckLimitsOf(new[] { Plain(level) });
        Assert.Equal((cards, treasure), (limits.Cards, limits.Treasure));
        // ... and every piece of the card file and of the game's own pool file of that level.
        var pieces = Real.Gear.Where(g => g.Slot == "deck" && g.Level == level).ToArray();
        Assert.NotEmpty(pieces);
        Assert.All(pieces, g => Assert.Equal((g.Id, cards, treasure), (g.Id, RunGear.DeckLimitsOf(new[] { g }).Cards, RunGear.DeckLimitsOf(new[] { g }).Treasure)));
    }

    [Fact]
    public void A_new_run_starts_with_room_for_30_and_10()
    {
        foreach (string school in DuelSetup.Schools)
        {
            var run = Runs.New(5, school, 1, Real);
            Assert.Empty(run.GearWorn);
            Assert.Equal(new DeckLimits(30, 4, 6, 10), RunGear.Limits(run, Real));
            Assert.True(DeckRules.IsFine(Real, run.Deck, RunGear.Limits(run, Real)), school);          // the start deck fits in it
        }
        var worn = Runs.New(5, "fire", 1, Real) with { GearWorn = new[] { "gear.scuffed-plain-deck" } };
        Assert.Equal(new DeckLimits(32, 3, 6, 11), RunGear.Limits(worn, Real));
    }

    [Theory]
    [InlineData(2, 50, 60, 25)]
    [InlineData(3, 95, 74, 34)]
    [InlineData(4, 130, 85, 40)]
    [InlineData(5, 165, 95, 47)]
    public void A_start_on_a_later_floor_wears_a_deck_of_its_level(int floor, int level, int cards, int treasure)
    {
        var run = Runs.New(5, "ice", floor, Real);
        Assert.Equal(level, run.GearWorn.Select(Real.GearById).Single(g => g!.Slot == "deck")!.Level);
        Assert.Equal((cards, treasure), (RunGear.Limits(run, Real).Cards, RunGear.Limits(run, Real).Treasure));
        Assert.True(DeckRules.IsFine(Real, run.Deck, RunGear.Limits(run, Real)));                      // the start deck, 64 cards from floor 3 on, fits in it
    }

    [Fact]
    public void A_number_set_on_the_website_counts_before_the_level()
    {
        var limits = RunGear.DeckLimitsOf(new[] { Plain(5) with { DeckSize = 44, Sideboard = 3 } });
        Assert.Equal((44, 3), (limits.Cards, limits.Treasure));
    }

    [Fact]
    public void A_run_saved_before_the_update_keeps_60_and_25()
    {
        var store = new RunStore(_dir);
        var fresh = Runs.New(5, "fire", 1, Real);
        Assert.True(store.Save("New", fresh));
        Assert.True(store.TryLoad("New", out var back, out _));
        Assert.Equal(30, RunGear.Limits(back!, Real).Cards);                    // CONTROL: a new one keeps its own rule in the save
        // The same save as an older version of the game wrote it: it knows nothing of the rule.
        string file = Directory.GetFiles(_dir, "*", SearchOption.AllDirectories).Single();
        string text = File.ReadAllText(file);
        var old = System.Text.Json.Nodes.JsonNode.Parse(text)!;
        Assert.True(Strip(old));
        File.WriteAllText(file, old.ToJsonString());
        Assert.True(store.TryLoad("New", out var before, out string? why), why);
        Assert.Equal(new DeckLimits(60, 4, 6, 25), RunGear.Limits(before!, Real));
        Assert.Equal(new DeckLimits(60, 3, 6, 25), RunGear.Limits(before! with { GearWorn = new[] { "gear.scuffed-plain-deck" } }, Real));

        static bool Strip(System.Text.Json.Nodes.JsonNode node) => node is System.Text.Json.Nodes.JsonObject o
            && (o.Select(p => p.Key).FirstOrDefault(k => k.Equals("GrowingDeck", StringComparison.OrdinalIgnoreCase)) is { } key ? o.Remove(key) : o.Select(p => p.Value).ToArray().Any(v => v is not null && Strip(v)));
    }

    [Fact]
    public void The_piece_says_what_it_holds()
    {
        Assert.Equal("Deck holds 36 cards, 13 treasure cards", GearText.DeckLine(Plain(15)));
        Assert.Equal("Deck holds 32 cards, 3 of one card, 11 treasure cards", GearText.DeckLine(Pack.GearById("gear.scuffed-plain-deck")));
        Assert.Null(GearText.DeckLine(Plain(15) with { Slot = "hat" }));
    }

    /// <summary>A deck can be over its room: a piece that is taken off leaves its cards. Online such a deck can be made smaller, as in a solo run.</summary>
    [Fact]
    public void Online_a_deck_over_its_room_can_be_made_smaller()
    {
        var session = RogueSession.StartCoop(7, 1234, Real, new (int, string, string?)[] { (0, "A", "fire"), (1, "B", "ice") }, floor: 3);
        var held = session.RunOf(0).Deck!;
        foreach (string piece in session.RunOf(0).GearWorn.Where(id => Real.GearById(id) is { Slot: "deck" }).ToArray()) session.PickReward(0, RogueChoiceKind.Gear, RogueSession.GearUnequip + piece);
        Assert.Equal((64, 30), (DeckRules.Count(held, false), RunGear.Limits(session.RunOf(0), Real).Cards));
        // CONTROL: one card out and another in is still 64, more than the room: refused.
        var other = Real.Spells.First(s => s is { GoesInDecks: true, ItemOnly: false, MaxCopies: null, SchoolId: "fire" } && DeckRules.Copies(held, s.Id, false) == 0 && DeckRules.FamilyCopies(held, s.Family, false) == 0);
        var less = DeckRules.Remove(held, held.Cards[0].SpellId, false);
        Send(less with { Cards = less.Cards.Append(new DeckCard(other.Id, 1)).ToArray() });
        Assert.Equal(64, DeckRules.Count(session.RunOf(0).Deck!, false));
        Assert.Equal(0, DeckRules.Copies(session.RunOf(0).Deck!, other.Id, false));
        Send(less);
        Assert.Equal(63, DeckRules.Count(session.RunOf(0).Deck!, false));

        void Send(Deck deck) => session.PickReward(0, RogueChoiceKind.Deck, RogueSession.EncodeDeck(deck));
    }
}
