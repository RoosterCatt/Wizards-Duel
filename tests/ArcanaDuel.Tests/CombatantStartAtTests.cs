using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>The start-wounded affordance: a wizard can begin a duel at a given current health (a wound carried in from before).</summary>
public class CombatantStartAtTests
{
    private static Combatant Wizard() => new("Test", "fire", 400);

    [Fact]
    public void StartAt_SetsCurrentHealth_MaxStays()
    {
        var c = Wizard();
        c.StartAt(100);
        Assert.Equal((100, 400), (c.Health, c.MaxHealth));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(-50, 1)]
    [InlineData(1, 1)]
    [InlineData(400, 400)]
    [InlineData(401, 400)]
    [InlineData(99999, 400)]
    public void StartAt_ClampsToOneAndMax(int asked, int expected)
    {
        var c = Wizard();
        c.StartAt(asked);
        Assert.Equal(expected, c.Health);
        Assert.Equal(400, c.MaxHealth);
    }

    [Fact]
    public void Control_NobodyCallsIt_StartsFull()
    {
        var c = Wizard();
        Assert.Equal((400, 400), (c.Health, c.MaxHealth));
        Assert.False(c.IsDefeated);
    }
}
