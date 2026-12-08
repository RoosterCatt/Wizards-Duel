using ArcanaDuel.Content;
using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>Proves the Content layer and the Core engine wire together on a real exchange.</summary>
public class SampleContentTests
{
    [Fact]
    public void Starter_pack_is_original_authored()
    {
        Assert.Equal(ContentPack.OriginalAuthored, SampleContent.StarterPack.Provenance);
        Assert.NotEmpty(SampleContent.StarterPack.Schools);
        Assert.NotEmpty(SampleContent.StarterPack.Spells);
    }

    [Fact]
    public void Sample_duel_resolves_a_blade_then_strike_exchange()
    {
        var duel = SampleContent.NewSampleDuel();
        var fire = duel.TeamA[0];
        var ice = duel.TeamB[0];
        var resolver = new TurnResolver(ScriptedRandom.AlwaysHit);

        var flareEdge = SampleContent.StarterPack.Spell("fire.flare-edge"); // +35% fire blade, 0 pips
        var cinderStrike = SampleContent.StarterPack.Spell("fire.cinder-strike"); // 295-355 dmg, 3 pips, 75%

        resolver.Cast(duel, fire, flareEdge, fire);
        var hit = resolver.Cast(duel, fire, cinderStrike, ice);

        Assert.Equal(CastOutcome.Resolved, hit.Outcome);
        Assert.Equal(398, hit.DamageDealt);                 // range roll t=0 -> 295; 295 * 1.35 = 398.25 -> 398
        Assert.Equal(602, ice.Health);                      // 1000 - 398
        Assert.False(duel.IsOver);
    }

    [Fact]
    public void Content_lookups_fail_loudly_for_unknown_ids()
    {
        Assert.Throws<KeyNotFoundException>(() => SampleContent.StarterPack.Spell("nope"));
        Assert.Throws<KeyNotFoundException>(() => SampleContent.StarterPack.School("nope"));
    }
}
