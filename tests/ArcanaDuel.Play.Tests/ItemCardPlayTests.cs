using System.Diagnostics;
using System.Reflection;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

/// <summary>0.8.4.4, task 3.1: what the screens and the online check know of the new effects. The rules themselves: ItemCardEffectTests (Core), the words: CardTextTests.</summary>
public sealed class ItemCardPlayTests
{
    private static readonly CombatantEffect Critical = new(CombatantEffectKind.Charm, 0.28, new[] { "fire" }, 0, 0) { Stat = Stat.Critical, SpellId = "wind" };

    [Fact]
    public void A_critical_charm_has_its_own_sign_in_the_ring()
    {
        Assert.Equal("critical", ArenaSigns.Of(Critical)!.Sign);
        Assert.Equal("pierce", ArenaSigns.Of(Critical with { Stat = Stat.Pierce })!.Sign);
    }

    [Fact]
    public void The_preview_of_an_attack_names_the_critical_charm_it_uses_up()
    {
        var view = OneVsOne(mine: new[] { Critical });
        var hit = AttackPreview.For(view, Attack("h", "H", "fire", 0, 100, 100), new Seat(1, 0))!;
        Assert.Equal(new[] { "Base damage 100", "Your critical: +28% Fire critical" }, hit.Lines);
        Assert.Empty(hit.PierceCharms);
        // Control: a spell of another school and one without a direct hit leave it.
        Assert.Empty(AttackPreview.For(view, Attack("h", "H", "ice", 0, 100, 100), new Seat(1, 0))!.CriticalCharms);
        Assert.Empty(AttackPreview.For(view, Make("d", "D", "fire", 0, 1.0, TargetMode.SingleEnemy, new DotEffect(10, 3)), new Seat(1, 0))!.CriticalCharms);
    }

    [Fact]
    public void Two_computers_that_differ_in_the_step_or_the_pips_of_an_aura_are_out_of_step()
    {
        ulong Print(int step, int pips)
        {
            using var s = DuelSession.Start(ArcanaDuel.Content.SampleContent.StarterPack,
                new DuelPlan(DuelFormat.PvE, 3, new[] { new SeatPlan("fire", "You") }, new[] { new SeatPlan("life", Difficulty: Difficulty.Easy) }) { Level = 50 }, new Seat(0, 0), null);
            var clock = Stopwatch.StartNew();
            while (!s.IsChoosing)
            {
                Assert.Null(s.Error);
                Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), "no turn");
                if (s.TryTake() is { } next) s.Finished(next); else s.WaitForWork(25);
            }
            const BindingFlags inside = BindingFlags.Instance | BindingFlags.NonPublic;
            var me = ((DuelState)typeof(DuelSession).GetField("_state", inside)!.GetValue(s)!).TeamA[0];
            typeof(Combatant).GetMethod("AddAura", inside)!.Invoke(me, new object[] { new AuraEffect(0.4, 0.0, 4) { Step = step, DoublePipEvery = 2 }, 0 });      // 0: no pip of the round counted yet (N-q48 added the argument)
            for (int i = 0; i < pips; i++) typeof(Combatant).GetMethod("MorePipsNow", inside)!.Invoke(me, null);
            var print = (ulong)typeof(DuelSession).GetMethod("Fingerprint", inside)!.Invoke(s, null)!;
            s.Flee();
            return print;
        }
        ulong one = Print(step: 3, pips: 1);
        Assert.Equal(one, Print(step: 3, pips: 1));
        Assert.NotEqual(one, Print(step: 2, pips: 1));
        Assert.NotEqual(one, Print(step: 3, pips: 2));
    }
}
