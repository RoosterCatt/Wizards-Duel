namespace ArcanaDuel.Core;

/// <summary>
/// A controller that also watches the duel go by: it is told every <see cref="DuelEvent"/> in the order it
/// happens, so it can build a picture of its foes from what a player could see (casts, pips). A watcher reads
/// only; it changes nothing and rolls nothing, so a duel runs byte-identically whether or not anyone watches.
///
/// <para>The engine (<see cref="DuelEngine.Run"/>) wraps the caller's <c>onEvent</c> so that every DISTINCT
/// controller implementing this interface sees each event first, in a DETERMINISTIC order — the combatants'
/// turn order, never a dictionary's hash order — and then the caller's own listener runs.</para>
/// </summary>
public interface IDuelWatcher
{
    /// <summary>Told of one thing that happened, after its change was made (the duel can be read while handling it).</summary>
    void Saw(DuelEvent e);
}
