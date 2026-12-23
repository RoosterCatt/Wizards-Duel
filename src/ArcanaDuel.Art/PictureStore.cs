namespace ArcanaDuel.Art;

/// <summary>Which picture: the drawing's name, its look, and everything that changes a pixel of it.</summary>
/// <param name="Colour">The school's colour.</param>
/// <param name="Scale">Pixels for one unit of the frame.</param>
/// <param name="Wear">What a wizard wears, <c>gear.hat.ice|gear.robe.fire</c>; empty for its own things.</param>
public readonly record struct PictureKey(string Name, bool Wild, string Colour, double Scale, bool Dim = false, string Wear = "");

/// <summary>
/// The painted pictures, kept until there are too many and then the one not used for longest goes. Painting happens beside the screen, two at a time at most.
/// <typeparamref name="T"/> is what the screen wants to keep (a bitmap of WPF, the plain picture for OpenGL).
/// </summary>
public sealed class PictureStore<T> where T : class
{
    private const int Painters = 2;

    private readonly ArtBook _book;
    private readonly Func<Picture, T> _make;
    private readonly long _room;
    private readonly object _gate = new();
    private readonly Dictionary<PictureKey, LinkedListNode<(PictureKey Key, T Value, long Bytes)>> _kept = new();
    private readonly LinkedList<(PictureKey Key, T Value, long Bytes)> _newest = new();     // the first was used last
    private readonly Dictionary<PictureKey, List<Action<T>>> _waiting = new();
    private readonly LinkedList<PictureKey> _asked = new();
    private int _busy;

    /// <param name="make">Turns a painted picture into what the screen keeps; called on the painting thread.</param>
    /// <param name="room">How many bytes of pictures are kept.</param>
    public PictureStore(ArtBook book, Func<Picture, T> make, long room) => (_book, _make, _room) = (book, make, room);

    /// <summary>The bytes of the pictures kept now.</summary>
    public long Bytes { get; private set; }

    /// <summary>The picture if it is there; with <see cref="NewLook.Wait"/> it is painted at once.</summary>
    /// <returns>Null while it is being painted; <paramref name="ready"/> is then called once, on the painting thread. A picture that cannot be painted never calls it.</returns>
    public T? Take(PictureKey key, Action<T>? ready = null)
    {
        lock (_gate)
        {
            if (_kept.TryGetValue(key, out var node))
            {
                _newest.Remove(node);
                _newest.AddFirst(node);
                return node.Value.Value;
            }
            if (!NewLook.Wait)
            {
                if (!_waiting.TryGetValue(key, out var calls))
                {
                    _waiting[key] = calls = new List<Action<T>>();
                    _asked.AddLast(key);
                    if (_busy < Painters) { _busy++; ThreadPool.UnsafeQueueUserWorkItem(_ => Work(), null); }
                }
                if (ready is not null) calls.Add(ready);
                return null;
            }
        }
        var (value, bytes) = Paint(key);
        lock (_gate) Keep(key, value, bytes);
        return value;
    }

    private (T Value, long Bytes) Paint(PictureKey key)
    {
        var pick = _book.Pick(key.Name, key.Wild) ?? throw new FormatException($"There is no drawing '{key.Name}'.");
        var picture = Painter.Paint(_book, pick, key.Colour, key.Scale, key.Dim ? NewLook.Faded : 0, key.Wear);
        return (_make(picture), picture.Pixels.LongLength);
    }

    private void Work()
    {
        while (true)
        {
            PictureKey key;
            lock (_gate)
            {
                if (_asked.First is null) { _busy--; return; }
                key = _asked.First.Value;
                _asked.RemoveFirst();
            }
            T? value = null;
            long bytes = 0;
            try { (value, bytes) = Paint(key); }
            catch (Exception) { /* the old picture stays; every drawing is painted once by the tests */ }
            List<Action<T>> calls;
            lock (_gate)
            {
                // A picture that failed stays in _waiting, so it is not tried again every frame.
                if (value is null) continue;
                Keep(key, value, bytes);
                _waiting.Remove(key, out var asked);
                calls = asked!;
            }
            foreach (var call in calls) call(value);
        }
    }

    private void Keep(PictureKey key, T value, long bytes)
    {
        if (_kept.ContainsKey(key)) return;
        _kept[key] = _newest.AddFirst((key, value, bytes));
        Bytes += bytes;
        while (Bytes > _room && _newest.Count > 1)
        {
            var last = _newest.Last!.Value;
            _newest.RemoveLast();
            _kept.Remove(last.Key);
            Bytes -= last.Bytes;
        }
    }
}
