using ArcanaDuel.Core;
using static ArcanaDuel.Play.Tests.Kit;

namespace ArcanaDuel.Play.Tests;

public class EffectTextTests
{
    [Fact]
    public void Prisms_absorbs_dispels_and_bombs()
    {
        CombatantEffect E(CombatantEffectKind kind, int amount = 0, int remaining = 1, params string[] schools) => new(kind, 0, schools, amount, remaining);
        foreach (var (e, label) in new[]
                 {
                     (E(CombatantEffectKind.Prism, schools: "fire") with { To = "ice" }, "Fire to Ice taken"),
                     (E(CombatantEffectKind.Prism, schools: "fire") with { To = "ice", IsCharm = true }, "Fire to Ice dealt"),
                     (E(CombatantEffectKind.Absorb, 250), "Absorbs 250"),
                     (E(CombatantEffectKind.Counter, schools: "myth"), "No Myth spell"),
                     (E(CombatantEffectKind.CounterCover), "Dispel block"),
                     (E(CombatantEffectKind.DamageOverTime, 300, 3, "fire") with { AtEnd = true }, "Bomb 300, 3 rounds"),
                 })
            Assert.Equal(label, EffectText.Label(e));
        Assert.Equal("Takes 300 Fire damage all at once, 3 turns from now.",
            EffectText.For(E(CombatantEffectKind.DamageOverTime, 300, 3, "fire") with { AtEnd = true }).Sentence);
    }

    [Fact]
    public void Blade_and_weakness_labels_and_sentences()
    {
        var blade = EffectText.For(Blade(0.35, "fire.flare-edge", "fire"));
        Assert.Equal("+35% Fire dealt", blade.Label);
        Assert.Equal("Blade: the next Fire hit this wizard casts does 35% more damage, then it is used up.", blade.Sentence);
        Assert.Equal(IconKind.Blade, blade.Icon);
        Assert.Equal(new[] { "fire" }, blade.Schools);

        var weak = EffectText.For(Weakness(-0.35, "ice.sapping-mist", "ice"));
        Assert.Equal($"{Minus}35% Ice dealt", weak.Label);
        Assert.Equal("Weakness: the next Ice hit this wizard casts does 35% less damage, then it is used up.", weak.Sentence);
        Assert.Equal(IconKind.Weakness, weak.Icon);
    }

    [Fact]
    public void Shield_and_trap_say_in()
    {
        var shield = EffectText.For(Shield(-0.8, "fire.hearthguard", "fire"));
        Assert.Equal($"{Minus}80% Fire taken", shield.Label);
        Assert.Equal("Shield: the next Fire hit on this wizard does 80% less damage, then it is used up.", shield.Sentence);

        var trap = EffectText.For(Trap(0.4, "fire.kindled-snare", "fire"));
        Assert.Equal("+40% Fire taken", trap.Label);
        Assert.Equal("Trap: the next Fire hit on this wizard does 40% more damage, then it is used up.", trap.Sentence);

        // Control: a shield and a weakness with the same school and number must not read the same.
        Assert.NotEqual(EffectText.Label(Shield(-0.35, "a", "ice")), EffectText.Label(Weakness(-0.35, "b", "ice")));
    }

    [Fact]
    public void Universal_effects_have_no_school_word()
    {
        Assert.Equal("+25% dealt", EffectText.Label(Blade(0.25, "balance.even-edge")));
        Assert.Equal($"{Minus}50% taken", EffectText.Label(Shield(-0.5, "ice.tidewall")));
        Assert.Equal("Shield: the next hit on this wizard does 50% less damage, then it is used up.",
            EffectText.For(Shield(-0.5, "ice.tidewall")).Sentence);
    }

    [Fact]
    public void Several_schools_and_the_treasure_note()
    {
        var multi = EffectText.For(Blade(0.35, "x", "fire", "ice", "storm"));
        Assert.Equal("+35% Fire/Ice/Storm dealt", multi.Label);
        Assert.Contains("the next Fire, Ice, or Storm hit", multi.Sentence);

        var treasure = Blade(0.35, "fire.flare-edge", "fire") with { FromTreasure = true };
        Assert.EndsWith(" It came from a treasure card.", EffectText.For(treasure).Sentence);
        Assert.DoesNotContain("treasure", EffectText.For(Blade(0.35, "fire.flare-edge", "fire")).Sentence);
    }

    [Fact]
    public void Over_time_effects()
    {
        var dot = EffectText.For(Fx(CombatantEffectKind.DamageOverTime, amount: 35, remaining: 3, schools: new[] { "fire" }));
        Assert.Equal("Burn 35, 3 rounds", dot.Label);
        Assert.Equal("Takes 35 Fire damage at the start of its turn, 3 more times.", dot.Sentence);
        Assert.Equal(IconKind.DamageOverTime, dot.Icon);

        var last = EffectText.For(Fx(CombatantEffectKind.DamageOverTime, amount: 35, remaining: 1, schools: new[] { "fire" }));
        Assert.Equal("Takes 35 Fire damage at the start of its turn, 1 more time.", last.Sentence);

        var hot = EffectText.For(Fx(CombatantEffectKind.HealOverTime, amount: 175, remaining: 3));
        Assert.Equal("Heals 175, 3 rounds", hot.Label);
        Assert.Equal("Heals 175 at the start of its turn, 3 more times.", hot.Sentence);
        Assert.Equal(IconKind.HealOverTime, hot.Icon);
    }

    [Fact]
    public void Aura_labels()
    {
        var inOnly = EffectText.For(Fx(CombatantEffectKind.Aura, remaining: 4, incoming: -0.2));
        Assert.Equal($"{Minus}20% taken, 4 rounds", inOnly.Label);
        Assert.Equal("Aura for 4 more rounds: hits on it do 20% less damage.", inOnly.Sentence);

        var both = EffectText.For(Fx(CombatantEffectKind.Aura, percent: 0.1, remaining: 1, incoming: -0.2));
        Assert.Equal($"+10% dealt, {Minus}20% taken, 1 round", both.Label);
        Assert.Equal("Aura for 1 more round: its hits do 10% more damage, and hits on it do 20% less damage.", both.Sentence);
        Assert.Equal(IconKind.Aura, both.Icon);
    }

    [Fact]
    public void Stun_and_stun_block()
    {
        var stun = EffectText.For(Fx(CombatantEffectKind.Stun));
        Assert.Equal("Stun", stun.Label);
        Assert.Equal("Stunned: this wizard loses its next turn.", stun.Sentence);
        Assert.Equal(IconKind.Stun, stun.Icon);

        var block = EffectText.For(Fx(CombatantEffectKind.StunBlock));
        Assert.Equal("Stun block", block.Label);
        Assert.Equal("Stun block: the next stun on this wizard is stopped.", block.Sentence);
        Assert.Equal(IconKind.StunBlock, block.Icon);
    }

    [Fact]
    public void Every_kind_has_text_and_none_is_empty()
    {
        // Control: a new CombatantEffectKind with no arm would throw here instead of showing a blank.
        foreach (var kind in Enum.GetValues<CombatantEffectKind>())
        {
            var info = EffectText.For(Fx(kind, percent: 0.1, amount: 5, remaining: 2, incoming: 0.1));
            Assert.False(string.IsNullOrWhiteSpace(info.Label), kind.ToString());
            Assert.False(string.IsNullOrWhiteSpace(info.Sentence), kind.ToString());
        }
    }
}
