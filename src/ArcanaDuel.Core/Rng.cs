namespace ArcanaDuel.Core;

/// <summary>
/// Deterministic, injectable randomness source. The engine never touches
/// <see cref="System.Random"/> directly so every duel is reproducible from a seed
/// and fully scriptable in tests (pillar: deterministic + seedable RNG).
/// </summary>
public interface IRandom
{
    /// <summary>A value in the half-open interval [0.0, 1.0).</summary>
    double NextDouble();
}

/// <summary>A seedable <see cref="IRandom"/> backed by <see cref="System.Random"/>.</summary>
public sealed class SeededRandom : IRandom
{
    private readonly Random _random;

    public SeededRandom(int seed) => _random = new Random(seed);

    public double NextDouble() => _random.NextDouble();
}
