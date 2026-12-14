using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// U38 (user 2026-12-11: "gear should auto equip as well"): the setting "Equip new gear" (ON by default, saved with the other settings; an old file with no value reads ON) and the rule a gained gear
/// piece follows (<see cref="RunGear.Gain"/>, used by the chest, the dungeon prize and the bazaar buy). With Equip on, a piece the wizard may wear (<see cref="RunGear.CanWear"/>: level and school) is put on
/// at once, through the ONE wearing path (<see cref="RunGear.Equip"/>: gear health moves, the piece worn in that slot goes to the bag), when its slot is empty or it is the same level or higher than the
/// worn piece; a lower-level piece, or one that cannot be worn, goes to the bag. Equip off = today's bag. Every expected value is worked out from the gear data (the pieces' levels and health) and
/// from <see cref="RunGear.Equip"/> itself, not from the rule under test; each case has its control (flip the switch or the level and the piece lands somewhere else).
/// </summary>
public class EquipNewGearTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "equipgear-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_folder, true); } catch (IOException) { } }

    // ice hats: the level 5 cap (maxHealth 38), the level 50 universal plain helm and the level 50 ice helm; a fire hat for the wrong school.
    private const string Cap5 = "gear.scuffed-frost-cap", Plain50 = "gear.grand-plain-helm", IceHelm50 = "gear.grand-frost-helm", FireCap5 = "gear.scuffed-cinder-cap";

    private static Run Ice(int level, params string[] worn)
    {
        var run = Fx.RunOf("ice", level, health: 400) with { GearWorn = worn };
        return run with { GearHealth = Pack.Gear.Where(g => worn.Contains(g.Id)).Sum(g => g.MaxHealth) };
    }

    // ---------------------------------------------------------------- the setting ----------------------------------------------------------------

    [Fact]
    public void TheSetting_IsOnByDefault_IsSavedAndReadBack_AndAnOldFileWithoutItReadsAsOn()
    {
        Assert.True(new Settings().EquipNewGear);                                              // ON by default
        Assert.True(Settings.Load(_folder).EquipNewGear);                                      // no file: defaults

        Assert.True((new Settings { EquipNewGear = false }).Save(_folder));
        Assert.False(Settings.Load(_folder).EquipNewGear);                                     // read back as written
        Assert.True((Settings.Load(_folder) with { EquipNewGear = true }).Save(_folder));
        Assert.True(Settings.Load(_folder).EquipNewGear);                                      // CONTROL: the value is read back, not always false

        // Written with its own key beside the others, and nothing else moves.
        var all = new Settings { Speed = PlaySpeed.Fast, Volume = 0.3, AddWonCardsToDeck = false, EquipNewGear = false };
        Assert.Contains("\"equipNewGear\": false", all.ToJson());
        Assert.True(all.Save(_folder));
        var back = Settings.Load(_folder);
        Assert.Equal((PlaySpeed.Fast, 0.3, false, false), (back.Speed, back.Volume, back.AddWonCardsToDeck, back.EquipNewGear));

        // A settings file written before the setting existed reads as ON and keeps the other values.
        File.WriteAllText(Path.Combine(_folder, Settings.FileName), "{ \"speed\": \"Fast\", \"addWonCardsToDeck\": false }");
        var old = Settings.Load(_folder);
        Assert.True(old.EquipNewGear);
        Assert.Equal((PlaySpeed.Fast, false), (old.Speed, old.AddWonCardsToDeck));
    }

    // ---------------------------------------------------------------- the rule ----------------------------------------------------------------

    [Fact]
    public void AnEmptySlot_EquipOn_WearsThePiece_ThroughTheEquipPath_AndTheGearHealthMoves()
    {
        var run = Ice(50);
        int hp = Pack.GearById(Cap5).MaxHealth;
        Assert.True(hp > 0);                                                                   // the cap carries health: the move is visible

        var gained = RunGear.Gain(run, Pack, Cap5, equip: true);
        Assert.Equal(new[] { Cap5 }, gained.GearWorn);
        Assert.Empty(gained.GearBag);
        Assert.Equal(hp, gained.GearHealth);
        Assert.Equal(400 + hp, gained.Health);                                                 // a wounded wizard stays as wounded: current health moved with the gear
        Assert.Equal(RunGear.MaxHealth(run) + hp, RunGear.MaxHealth(gained));

        // The same as taking it and then wearing it by hand: one wearing path, no reimplementation.
        var byHand = RunGear.Equip(RunGear.Take(run, Cap5), Pack, Cap5).Run;
        Assert.Equal(byHand.GearWorn, gained.GearWorn);
        Assert.Equal(byHand.GearBag, gained.GearBag);
        Assert.Equal((byHand.GearHealth, byHand.Health), (gained.GearHealth, gained.Health));

        // CONTROL: equip off, the same piece into the same empty slot, is the bag.
        var bagged = RunGear.Gain(run, Pack, Cap5, equip: false);
        Assert.Empty(bagged.GearWorn);
        Assert.Equal(new[] { Cap5 }, bagged.GearBag);
        Assert.Equal((0, 400), (bagged.GearHealth, bagged.Health));
    }

    [Fact]
    public void ANotLowerLevelPiece_EquipOn_ReplacesTheWornOne_AndTheOldOneGoesToTheBag()
    {
        // Higher level: the level 5 cap is worn, a level 50 helm is gained.
        var higher = RunGear.Gain(Ice(50, Cap5), Pack, Plain50, equip: true);
        Assert.Equal(new[] { Plain50 }, higher.GearWorn);
        Assert.Equal(new[] { Cap5 }, higher.GearBag);
        Assert.Equal(0, higher.GearHealth);                                                    // the cap's health left with the cap (the plain helm carries none)
        Assert.Equal(400 - Pack.GearById(Cap5).MaxHealth, higher.Health);

        // Equal level: the level 50 plain helm is worn, the level 50 ice helm is gained: it is NOT lower, so it is put on.
        var equal = RunGear.Gain(Ice(50, Plain50), Pack, IceHelm50, equip: true);
        Assert.Equal(new[] { IceHelm50 }, equal.GearWorn);
        Assert.Equal(new[] { Plain50 }, equal.GearBag);

        // CONTROL: the same two gains with equip off change nothing worn.
        Assert.Equal(new[] { Cap5 }, RunGear.Gain(Ice(50, Cap5), Pack, Plain50, equip: false).GearWorn);
        Assert.Equal(new[] { Plain50 }, RunGear.Gain(Ice(50, Plain50), Pack, IceHelm50, equip: false).GearWorn);
    }

    [Fact]
    public void ALowerLevelPiece_EquipOn_GoesToTheBag_AndNothingWornMoves()
    {
        var worn = Ice(50, Plain50);
        var gained = RunGear.Gain(worn, Pack, Cap5, equip: true);                              // level 5 against a worn level 50 in the same slot
        Assert.Equal(new[] { Plain50 }, gained.GearWorn);
        Assert.Equal(new[] { Cap5 }, gained.GearBag);
        Assert.Equal((worn.GearHealth, worn.Health), (gained.GearHealth, gained.Health));      // no health moved: the cap was never put on
        Assert.False(RunGear.WearsOnGain(worn, Pack, Cap5));

        // CONTROL: with the level 5 cap worn instead, the same cap is not lower than itself (equal level): it WOULD be worn (the rule is the level compare, not "never").
        Assert.True(RunGear.WearsOnGain(Ice(50, Cap5), Pack, Cap5));
        // CONTROL: a level 5 piece into an EMPTY slot is worn.
        Assert.True(RunGear.WearsOnGain(Ice(50), Pack, Cap5));
    }

    [Fact]
    public void APieceTheWearableCheckRefuses_GoesToTheBag_EvenWithEquipOnAndAnEmptySlot()
    {
        // Wrong school: an ice wizard gets a fire school hat. Same slot (hat), empty, high enough level: only the school stops it.
        var wrongSchool = RunGear.Gain(Ice(50), Pack, FireCap5, equip: true);
        Assert.False(RunGear.CanWear(Ice(50), Pack.GearById(FireCap5)));
        Assert.Empty(wrongSchool.GearWorn);
        Assert.Equal(new[] { FireCap5 }, wrongSchool.GearBag);

        // Level too high: a level 20 wizard gets the level 50 plain helm. Universal, empty slot: only the level stops it.
        var tooHigh = RunGear.Gain(Ice(20), Pack, Plain50, equip: true);
        Assert.False(RunGear.CanWear(Ice(20), Pack.GearById(Plain50)));
        Assert.Empty(tooHigh.GearWorn);
        Assert.Equal(new[] { Plain50 }, tooHigh.GearBag);

        // CONTROL: the same universal helm for a level 50 wizard IS worn.
        Assert.Equal(new[] { Plain50 }, RunGear.Gain(Ice(50), Pack, Plain50, equip: true).GearWorn);
    }

    [Fact]
    public void ItemCardsOfAWornPiece_FollowTheEquip_AndAPieceInTheBagBringsNone()
    {
        var withCards = Pack.Gear.First(g => RunGear.IsReal(g) && !g.SchoolOnly && g.Level <= 50 && g.ItemCards.Count > 0);
        var run = Ice(50);
        var worn = RunGear.Gain(run, Pack, withCards.Id, equip: true);
        Assert.Contains(withCards.Id, worn.GearWorn);
        Assert.Equal(withCards.ItemCards.Select(c => c.SpellId).Order(), RunGear.ItemCards(worn, Pack).Select(c => c.Spell.Id).Order());
        Assert.Equal(withCards.ItemCards.Sum(c => c.Copies), RunGear.ItemCards(worn, Pack).Sum(c => c.Copies));

        var bagged = RunGear.Gain(run, Pack, withCards.Id, equip: false);                     // CONTROL: in the bag it brings no item card
        Assert.Empty(RunGear.ItemCards(bagged, Pack));
    }

    // ---------------------------------------------------------------- the bazaar ----------------------------------------------------------------

    [Fact]
    public void ABazaarBuy_EquipOn_WearsTheBoughtPiece_AndTheDefaultIsTheBagAsBefore()
    {
        var run = Fx.RunOf("ice", 50, seed: 3, gold: 5000);
        var stock = Bazaar.Stock(run, Fx.Node(50, EventKind.Bazaar, 12), Pack);
        string id = stock.Gear.Where(g => RunGear.CanWear(run, Pack.GearById(g))).GroupBy(x => x).First(g => g.Count() == 1).Key;
        int price = RunGear.Price(Pack.GearById(id));

        var on = Bazaar.BuyGear(run, stock, Pack, id, equip: true);
        Assert.True(on.Ok);
        Assert.Equal(5000 - price, on.Run.Gold);                                               // the price is charged exactly as before
        Assert.Equal(new[] { id }, on.Run.GearWorn);
        Assert.Empty(on.Run.GearBag);
        Assert.DoesNotContain(id, on.Stock!.Gear);                                             // and the shelf lost it

        var off = Bazaar.BuyGear(run, stock, Pack, id, equip: false);                          // CONTROL: equip off
        Assert.Equal(new[] { id }, off.Run.GearBag);
        Assert.Empty(off.Run.GearWorn);
        var dflt = Bazaar.BuyGear(run, stock, Pack, id);                                       // CONTROL: the old call (no argument) is still the bag
        Assert.Equal(new[] { id }, dflt.Run.GearBag);
        Assert.Empty(dflt.Run.GearWorn);

        // A buy that is refused (not enough gold) changes nothing, equip on or not.
        var poor = Bazaar.BuyGear(run with { Gold = price - 1 }, stock, Pack, id, equip: true);
        Assert.False(poor.Ok);
        Assert.Empty(poor.Run.GearWorn);
        Assert.Empty(poor.Run.GearBag);
    }
}
