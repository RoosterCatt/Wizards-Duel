using System.Text.Json.Nodes;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// U11 (user): taking an item card out of the deck must NOT take the gear piece off. A run keeps a set of SWITCHED-OFF item cards (<see cref="Run.ItemCardsOff"/>, one key per piece and
/// card, <see cref="RunGear.ItemKey"/>): the piece stays worn and its stats stay, only that card is left out of the deck dealt into the duel. Worked by hand from the card file's floor-2
/// start set (the plain universal level 50 set): the hat Grand Plain Helm (resist death 24%), the wand Grand Plain Stick (1 starting power pip, item card Moral Thump x5) and the amulet
/// Grand Plain Token (item cards Story Time x1 and Epic Stampede x1) - so the deck's item cards are 5 + 1 + 1 = 7 copies. Each rule has a control that fails when the rule breaks.
/// </summary>
public class ItemCardSwitchTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private const string Helm = "gear.grand-plain-helm";
    private const string Stick = "gear.grand-plain-stick";
    private const string Token = "gear.grand-plain-token";
    private const string Thump = "item.myth.moral-thump";
    private const string StoryTime = "item.myth.story-time";
    private const string Stampede = "item.myth.epic-stampede";

    private static Run Plain() => Runs.New(5, "fire", 2, Pack);

    private static string[] Ids(Run run) => RunGear.ItemCards(run, Pack).Select(c => c.Spell.Id).ToArray();

    [Fact]
    public void Switching_an_item_card_off_drops_that_card_only_and_the_piece_stays_worn_with_its_stats()
    {
        var run = Plain();
        Assert.Equal(new[] { (Thump, 5), (StoryTime, 1), (Stampede, 1) }, RunGear.ItemCards(run, Pack).Select(c => (c.Spell.Id, c.Copies)));      // CONTROL: 7 cards before
        Assert.Empty(run.ItemCardsOff);

        var off = RunGear.SwitchItemCard(run, Pack, Stick, Thump);
        Assert.Equal(new[] { (StoryTime, 1), (Stampede, 1) }, RunGear.ItemCards(off, Pack).Select(c => (c.Spell.Id, c.Copies)));                 // the 5 Moral Thumps are out, the token's two stay
        Assert.Equal(new[] { RunGear.ItemKey(Stick, Thump) }, off.ItemCardsOff);
        Assert.True(RunGear.IsItemCardOff(off, Stick, Thump));
        Assert.False(RunGear.IsItemCardOff(off, Token, StoryTime));
        // The stick is STILL WORN: same worn list, nothing in the bag, the health the gear gives unchanged.
        Assert.Equal(run.GearWorn, off.GearWorn);
        Assert.Contains(Stick, off.GearWorn);
        Assert.Equal(run.GearBag, off.GearBag);
        Assert.Equal((run.GearHealth, run.Health, RunGear.MaxHealth(run)), (off.GearHealth, off.Health, RunGear.MaxHealth(off)));
        // The editor still lists the card (so it can be put back): the sources are every card of the worn gear.
        Assert.Equal(7, RunGear.ItemCardSources(off, Pack).Sum(s => s.Copies));

        // Switched again, it is back, and the run is as it was.
        var on = RunGear.SwitchItemCard(off, Pack, Stick, Thump);
        Assert.Empty(on.ItemCardsOff);
        Assert.Equal(new[] { (Thump, 5), (StoryTime, 1), (Stampede, 1) }, RunGear.ItemCards(on, Pack).Select(c => (c.Spell.Id, c.Copies)));

        // CONTROL: a piece that is not worn, or a card the piece does not bring, switches nothing (the very same run comes back).
        Assert.Same(run, RunGear.SwitchItemCard(run, Pack, "gear.prized-plain-spoon", "item.fire.hearth-prod"));
        Assert.Same(run, RunGear.SwitchItemCard(run, Pack, Stick, StoryTime));
        Assert.Same(run, RunGear.SwitchItemCard(run, Pack, Helm, Thump));
    }

    [Fact]
    public void A_piece_that_comes_off_takes_its_switches_with_it_and_put_on_again_it_brings_all_its_cards()
    {
        var both = RunGear.SwitchItemCard(RunGear.SwitchItemCard(Plain(), Pack, Stick, Thump), Pack, Token, StoryTime);
        Assert.Equal(new[] { RunGear.ItemKey(Stick, Thump), RunGear.ItemKey(Token, StoryTime) }, both.ItemCardsOff);
        Assert.Equal(new[] { Stampede }, Ids(both));

        var deal = RunGear.Unequip(both, Pack, Stick);
        Assert.True(deal.Ok);
        Assert.Equal(new[] { RunGear.ItemKey(Token, StoryTime) }, deal.Run.ItemCardsOff);              // the stick's switch went with it, the token's stays
        Assert.Equal(new[] { Stampede }, Ids(deal.Run));
        var back = RunGear.Equip(deal.Run, Pack, Stick);
        Assert.True(back.Ok);
        Assert.Equal(new[] { Stampede, Thump }, Ids(back.Run));                                       // all 5 Moral Thumps are back (the stick is worn last now); the token's Story Time is still off
        Assert.Equal(5, RunGear.ItemCards(back.Run, Pack).Single(c => c.Spell.Id == Thump).Copies);
        // CONTROL: a run with no switch is not touched by wearing and taking off (the same empty set, no new list).
        Assert.Empty(RunGear.Unequip(Plain(), Pack, Stick).Run.ItemCardsOff);
    }

    [Fact]
    public void Clear_turns_every_item_card_off_and_keeps_the_gear_worn_with_its_stats()
    {
        var run = RunGear.SwitchItemCard(Plain(), Pack, Stick, Thump);                                // the stick's 5 Moral Thumps are already off, the token's two are on
        Assert.Equal(new[] { Stampede, StoryTime }, Ids(run).OrderBy(i => i).ToArray());               // CONTROL: item cards are dealt before Clear (so the empty deck below is Clear's doing)
        var cleared = Runs.ClearDeck(run, Pack);
        Assert.Equal(run.GearWorn, cleared.GearWorn);                                                 // user 2026-12-18: Clear keeps the gear on: every piece, item-card ones too
        Assert.Contains(Stick, cleared.GearWorn);
        Assert.Contains(Token, cleared.GearWorn);
        Assert.Contains(Helm, cleared.GearWorn);
        Assert.Equal(run.GearBag, cleared.GearBag);                                                   // nothing went to the bag
        Assert.Equal((run.GearHealth, run.Health, RunGear.MaxHealth(run)), (cleared.GearHealth, cleared.Health, RunGear.MaxHealth(cleared)));
        Assert.Equal(2, RunGear.ItemCardSources(cleared, Pack).Select(s => s.Piece.Id).Distinct().Count());   // the editor still lists both pieces' cards (to switch back on)
        Assert.All(RunGear.ItemCardSources(cleared, Pack), s => Assert.True(RunGear.IsItemCardOff(cleared, s.Piece.Id, s.Spell.Id), $"{s.Piece.Id}|{s.Spell.Id} should be off"));
        Assert.Equal(new[] { RunGear.ItemKey(Stick, Thump), RunGear.ItemKey(Token, StoryTime), RunGear.ItemKey(Token, Stampede) }.OrderBy(k => k), cleared.ItemCardsOff.OrderBy(k => k));   // no duplicate of the key that was already off
        Assert.Empty(RunGear.ItemCards(cleared, Pack));                                               // so none is dealt
        Assert.Equal(cleared.ItemCardsOff, Runs.ClearDeck(cleared, Pack).ItemCardsOff);               // clearing twice adds nothing
        // CONTROL: one switch brings a card back, so "off" is the switch and not a lost card.
        Assert.Equal(new[] { Thump }, Ids(RunGear.SwitchItemCard(cleared, Pack, Stick, Thump)));
    }

    [Fact]
    public void A_deck_with_only_switched_off_item_cards_is_empty_for_the_fight_guard()
    {
        var run = Runs.ClearDeck(Plain(), Pack);                                                      // deck cleared: no main, no treasure, every item card off (the gear still worn)
        Assert.True(Runs.DeckIsEmpty(run, Pack));
        run = RunGear.SwitchItemCard(run, Pack, Stick, Thump);                                        // the stick's 5 Moral Thumps back on: they are the only cards
        Assert.False(Runs.DeckIsEmpty(run, Pack));                                                    // CONTROL: 5 item cards are a deck
        Assert.True(Runs.DeckIsEmpty(RunGear.SwitchItemCard(run, Pack, Stick, Thump), Pack));         // switched off: nothing would be dealt, the fight is not started
    }

    // ---- the duel ----

    /// <summary>A controller that never plays a card: it looks at the first hand and passes.</summary>
    private sealed class Peek : IDuelController
    {
        public IReadOnlyList<Card>? Hand;
        public DuelAction SelectAction(DuelState duel, Combatant actor)
        {
            Hand ??= actor.Cards!.Hand.ToArray();
            return DuelAction.Pass;
        }
    }

    /// <summary>The run's first duel node as the run builds it (the plan comes from <see cref="RunDuels"/>, so the run's own switches reach it); the player's wizard before and after one round.</summary>
    private static (Combatant Player, Peek Peek, int Cards) Fight(Run run)
    {
        var node = Runs.NextNodes(run).First(n => n.Kind == EventKind.Duel);
        var plan = RunDuels.Duel(run, node, Pack).Plan;
        var peek = new Peek();
        var built = DuelSetup.Build(Pack, plan, new Seat(0, 0), _ => peek);
        var player = built.State.TeamA[0];
        // Read the stats the worn gear gives BEFORE the engine moves anything.
        Assert.Equal(0.24, player.ResistFor("death"));                                                // the helm: resist death 24%
        Assert.Equal(1, player.Pips.PowerPips);                                                       // the stick: 1 starting power pip
        new DuelEngine(new SeededRandom(plan.Seed)).Run(built.State, built.Controllers, maxRounds: 1, format: plan.Format, startingTeam: built.StartingTeam);
        return (player, peek, player.Cards!.MainCount + player.Cards.Hand.Count);
    }

    [Fact]
    public void The_next_duel_is_dealt_without_a_switched_off_card_yet_the_piece_is_worn_and_its_stats_apply()
    {
        var on = Fight(Plain());
        var off = Fight(RunGear.SwitchItemCard(Plain(), Pack, Stick, Thump));

        // The 5 Moral Thumps are not dealt: the duel's main deck is exactly 5 cards smaller than the same plan with the switch on (CONTROL: that one is 5 bigger), and no hand holds one.
        Assert.Equal(on.Cards - 5, off.Cards);
        Assert.DoesNotContain(off.Peek.Hand!, c => c.IsItem && c.Spell.Id == Thump);
        // ...and the piece IS worn in that duel: the stats read off the built wizard (asserted inside Fight, before the first round) are the helm's and the stick's, off or on.
        Assert.True(RunGear.IsItemCardOff(RunGear.SwitchItemCard(Plain(), Pack, Stick, Thump), Stick, Thump));
    }

    [Fact]
    public void ItemCardsOf_leaves_out_exactly_the_switched_off_keys_and_nothing_else()
    {
        var gear = new[] { Pack.GearById(Helm), Pack.GearById(Stick), Pack.GearById(Token) };
        Assert.Equal(7, DuelSetup.ItemCardsOf(Pack, gear).Count);                                                           // as before: no list given
        Assert.Equal(7, DuelSetup.ItemCardsOf(Pack, gear, Array.Empty<string>()).Count);
        var spells = DuelSetup.ItemCardsOf(Pack, gear, new[] { RunGear.ItemKey(Stick, Thump) });
        Assert.Equal(new[] { StoryTime, Stampede }, spells.Select(s => s.Id));
        // CONTROL: a key of a card the piece does not bring leaves everything in.
        Assert.Equal(7, DuelSetup.ItemCardsOf(Pack, gear, new[] { RunGear.ItemKey(Token, Thump) }).Count);
    }

    // ---- the save ----

    [Fact]
    public void The_switched_off_set_round_trips_through_the_run_save_and_an_old_save_loads_with_none()
    {
        string dir = Path.Combine(Path.GetTempPath(), "wd-itemoff-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new RunStore(dir);
            var run = RunGear.SwitchItemCard(Plain(), Pack, Stick, Thump);
            Assert.True(store.Save("Tester", run));
            Assert.True(store.TryLoad("Tester", out var back, out string? problem), problem);
            Assert.Equal(new[] { RunGear.ItemKey(Stick, Thump) }, back!.ItemCardsOff);
            Assert.Equal(new[] { (StoryTime, 1), (Stampede, 1) }, RunGear.ItemCards(back, Pack).Select(c => (c.Spell.Id, c.Copies)));      // the loaded run still deals no Moral Thump
            Assert.Equal(run.GearWorn, back.GearWorn);

            // An old save: written before the field existed, so its file has no "itemCardsOff". It loads (the save version did not change) with every card on.
            string file = Directory.GetFiles(dir, "rogue-*.json").Single();
            var json = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            Assert.True(json.Remove("itemCardsOff"));                                                  // CONTROL: the field was in the file
            File.WriteAllText(file, json.ToJsonString());
            Assert.True(store.TryLoad("Tester", out var old, out problem), problem);
            Assert.Empty(old!.ItemCardsOff);
            Assert.Equal(7, RunGear.ItemCards(old, Pack).Sum(c => c.Copies));
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
    }
}
