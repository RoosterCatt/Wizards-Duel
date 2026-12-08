using ArcanaDuel.Core;

namespace ArcanaDuel.Tests;

/// <summary>
/// A test <see cref="IRandom"/> that returns a fixed script of values, so accuracy
/// checks are exact (hit vs fizzle) rather than merely seeded. Runs out -> throws,
/// which keeps a test honest about how many rolls it expects.
/// </summary>
internal sealed class ScriptedRandom : IRandom
{
    private readonly Queue<double> _values;

    public ScriptedRandom(params double[] values) => _values = new Queue<double>(values);

    /// <summary>Scripted values not yet consumed. 0 after a run proves the engine consumed exactly the scripted count.</summary>
    public int Remaining => _values.Count;

    public double NextDouble()
    {
        if (_values.Count == 0)
            throw new InvalidOperationException("ScriptedRandom ran out of scripted values.");
        return _values.Dequeue();
    }

    /// <summary>Always-hit source: every accuracy check (roll 0.0) lands.</summary>
    public static IRandom AlwaysHit { get; } = new AlwaysValue(0.0);

    private sealed class AlwaysValue(double value) : IRandom
    {
        public double NextDouble() => value;
    }
}
