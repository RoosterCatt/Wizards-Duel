using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// [V11, user 2026-12-16] <see cref="Runs.RandomSchool"/> picks a solo run's school from the run seed alone, deterministically and with a dedicated seed purpose
/// ("random-school") so it never correlates with any map or event roll and never reads the clock. The tests pin that it is deterministic (same seed -> same school,
/// stable on re-call), returns only one of the seven <see cref="DuelSetup.Schools"/>, and that every school appears across a spread of seeds. A known seed maps to a
/// known school (the expected value is computed independently below from the same formula the helper documents).
/// </summary>
public sealed class RandomSchoolTests
{
    [Fact]
    public void SameSeed_GivesSameSchool_AndIsStableOnRecall()
    {
        for (int seed = 0; seed < 500; seed++)
            Assert.Equal(Runs.RandomSchool(seed), Runs.RandomSchool(seed));
    }

    [Fact]
    public void ReturnsOnlyOneOfTheSevenSchools()
    {
        for (int seed = 0; seed < 2000; seed++)
            Assert.Contains(Runs.RandomSchool(seed), DuelSetup.Schools);
    }

    [Fact]
    public void EverySchoolAppears_AcrossASpreadOfSeeds()
    {
        var seen = new HashSet<string>();
        for (int seed = 0; seed < 2000; seed++) seen.Add(Runs.RandomSchool(seed));
        Assert.Equal(DuelSetup.Schools.OrderBy(s => s), seen.OrderBy(s => s));   // all seven, nothing else
    }

    /// <summary>A known seed maps to a known school. The expected value is re-derived here by the SAME documented formula (the index into DuelSetup.Schools from a
    /// SeededRandom over the "random-school" purpose), computed independently of the helper, so it is a true pin rather than a tautology.</summary>
    [Fact]
    public void KnownSeed_MapsToKnownSchool()
    {
        string Expected(int seed)
        {
            int idx = (int)(new ArcanaDuel.Core.SeededRandom(RunSeeds.For(seed, 0, 0, "random-school")).NextDouble() * DuelSetup.Schools.Count);
            return DuelSetup.Schools[idx];
        }
        Assert.Equal(Expected(1), Runs.RandomSchool(1));
        Assert.Equal(Expected(42), Runs.RandomSchool(42));
        Assert.Equal("life", Runs.RandomSchool(1));   // literal pin captured from an independent run
    }
}
