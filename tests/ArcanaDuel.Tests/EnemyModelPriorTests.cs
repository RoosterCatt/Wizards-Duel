using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// Experiment (d), 2026-12-17: a saved <see cref="HabitPrior"/> now carries hit SIZE (<see cref="HabitPrior.AvgDamagePerPip"/>),
/// so a freshly seeded <see cref="EnemyModel"/> expects a real hit from turn one — before the fight has shown a single cast.
/// Without the remembered per-pip, the model's predicted damage is zero and Hard's reply check ignores the prior (the memory
/// was inert). These are the "test per kept change" and its control.
/// </summary>
public class EnemyModelPriorTests
{
    private static Combatant Enemy() => new("Rival", "fire", 100, startingPips: 7);

    [Fact]
    public void Prior_with_hit_size_makes_the_model_predict_a_hit_with_no_casts_seen()
    {
        var prior = new HabitPrior(new[] { "fire" }, AvgPipsBeforeBigHit: 4.0, AvgDamagePerPip: 70.0);
        var model = new EnemyModel("ice", prior);

        var hit = model.Predict(Enemy());

        Assert.Equal(0, model.CastsSeen);            // nothing seen in-fight: the prior alone is speaking
        Assert.True(hit.Damage > 0, $"seeded prior should predict a hit, got {hit.Damage}");
        Assert.Equal("fire", hit.School);
    }

    [Fact]
    public void Control_blank_prior_predicts_no_hit()
    {
        var blank = new HabitPrior(Array.Empty<string>());   // AvgDamagePerPip defaults to 0
        var model = new EnemyModel("ice", blank);

        var hit = model.Predict(Enemy());

        Assert.Equal(0, model.CastsSeen);
        Assert.Equal(0.0, hit.Damage);
    }
}
