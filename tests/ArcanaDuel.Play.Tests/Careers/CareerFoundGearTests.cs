using ArcanaDuel.Content;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using Xunit;

namespace ArcanaDuel.Play.Tests.Careers;

/// <summary>Gear found in career mode is the player's for good, for gearsets in duels, like the gear of a roguelike run (user, 2026-12-29).</summary>
public sealed class CareerFoundGearTests : IDisposable
{
    private static readonly ContentPack Pack = RunPools.FromBytes(SampleContent.DefaultRoguePoolBytes)!.Value.RunPack;
    private static readonly string[] Hats = Pack.Gear.Where(g => RunGear.IsReal(g) && !g.SchoolOnly && g.Slot == "hat" && g.Level <= 50).Select(g => g.Id).Take(3).ToArray();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "wizardsduel-careergear-" + Guid.NewGuid().ToString("N"));
    private readonly PlayerStore _players;
    private readonly CareerStore _careers;

    public CareerFoundGearTests() => (_players, _careers) = (new PlayerStore(_folder), new CareerStore(_folder));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private void Play(int slot, Func<Run, Run> found)
    {
        using var game = SoloCareer.Open(_careers, "Sam", slot, Pack, Career.New(new Guid(1, 2, 3, new byte[8]), 7, "fire", Pack)).Game!;
        game.Change(game.Mine with { Wizard = found(game.Mine.Wizard) });
    }

    [Fact]
    public void Every_piece_of_every_career_goes_on_the_players_list_and_stays_when_it_is_sold()
    {
        var me = _players.SignIn("Sam", out _)!;
        Play(1, run => Bazaar.SellGear(RunGear.Take(RunGear.Take(run, Hats[0]), Hats[1]), Pack, Hats[1]).Run);
        Play(4, run => RunGear.Take(run, Hats[2]));
        Assert.Empty(_players.Find("Sam")!.GearFound);                          // CONTROL: playing alone writes nothing on the list
        me = CareerGear.RecordFound(_players, me, _careers);
        Assert.Superset(Hats.ToHashSet(), me.GearFound.ToHashSet());
        Assert.Equal(me.GearFound, _players.Find("Sam")!.GearFound);
        Assert.Null(GearSets.WhyNot(me, Pack, new GearSet("fire", 50, new Dictionary<string, string>()), Hats[1]));
    }

    [Fact]
    public void A_broken_slot_or_no_career_at_all_does_no_harm()
    {
        var me = _players.SignIn("Sam", out _)!;
        Assert.Empty(CareerGear.RecordFound(_players, me, _careers).GearFound);
        Play(2, run => RunGear.Take(run, Hats[0]));
        File.WriteAllText(Path.Combine(_folder, "career-sam-1.json"), "{ broken");
        Assert.Contains(Hats[0], CareerGear.RecordFound(_players, me, _careers).GearFound);
    }
}
