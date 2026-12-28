namespace ArcanaDuel.Art;

/// <summary>Which picture: the drawing's name, its look, and everything that changes a pixel of it.</summary>
/// <param name="Colour">The school's colour.</param>
/// <param name="Scale">Pixels for one unit of the frame.</param>
/// <param name="Wear">What a wizard wears, <c>gear.hat.ice|gear.robe.fire</c>; empty for its own things.</param>
public readonly record struct PictureKey(string Name, bool Wild, string Colour, double Scale, bool Dim = false, string Wear = "");

/// <summary>
/// The painted pictures, kept until there are too many and then the one not used for longest goes. Painting happens beside the screen, several at a time.
/// What the screen shows now (<see cref="Take"/>) comes before what it may show soon (<see cref="Ask"/>), and the screen waits for it before it shows a frame (<see cref="WaitForWanted"/>), so nobody sees
/// a page with holes in it.
/// <typeparamref name="T"/> is what the screen wants to keep (a bitmap of WPF, the plain picture for OpenGL).
/// </summary>
public sealed class PictureStore<T> where T : class
{
    /// <summary>How many are painted at once: for the screen, which waits, and for later, beside a game that goes on.</summary>
    private static readonly int Painters = Math.Clamp(Environment.ProcessorCount - 2, 2, 8);
    private const int Quiet = 2;

    private sealed class Job(PictureKey key)
    {
        public readonly PictureKey Key = key;
        public readonly List<Action<T>> Calls = new();
        public bool Wanted, Started;
        public LinkedListNode<Job>? Queued;
    }

    private readonly ArtBook _book;
    private readonly Func<Picture, T> _make;
    private readonly long _room;
    private readonly object _gate = new();
    private readonly Dictionary<PictureKey, LinkedListNode<(PictureKey Key, T Value, long Bytes)>> _kept = new();
    private readonly LinkedList<(PictureKey Key, T Value, long Bytes)> _newest = new();     // the first was used last
    private readonly Dictionary<PictureKey, Job> _waiting = new();
    private readonly LinkedList<Job> _now = new(), _soon = new();
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    private int _busy, _wanted;

    /// <param name="make">Turns a painted picture into what the screen keeps; called on the painting thread.</param>
    /// <param name="room">How many bytes of pictures are kept.</param>
    public PictureStore(ArtBook book, Func<Picture, T> make, long room) => (_book, _make, _room) = (book, make, room);

    /// <summary>The bytes of the pictures kept now.</summary>
    public long Bytes { get; private set; }

    /// <summary>Told once for each drawing that can not be painted, on the painting thread.</summary>
    public Action<string, Exception>? Failed { get; init; }

    /// <summary>That drawing was tried and could not be painted: it never comes.</summary>
    public bool CannotPaint(string name) { lock (_gate) return _failed.Contains(name); }

    /// <summary>The screen has taken pictures that are not painted yet.</summary>
    public bool IsWanted { get { lock (_gate) return _wanted > 0; } }

    /// <summary>It is painted and kept.</summary>
    public bool Has(PictureKey key) { lock (_gate) return _kept.ContainsKey(key); }

    /// <summary>Waits until everything the screen has taken is painted and its <c>ready</c> was called.</summary>
    /// <returns>False when the time was up first.</returns>
    public bool WaitForWanted(TimeSpan limit)
    {
        long end = Environment.TickCount64 + (long)limit.TotalMilliseconds;
        lock (_gate)
            while (_wanted > 0)
            {
                long left = end - Environment.TickCount64;
                if (left <= 0) return false;
                Monitor.Wait(_gate, (int)left);
            }
        return true;
    }

    /// <summary>Has a picture painted that is needed soon, when nothing on the screen waits. One that is there already counts as used now, so it does not go for the others that are asked for with it.</summary>
    public void Ask(PictureKey key)
    {
        if (NewLook.Wait) return;       // it is painted when it is taken
        lock (_gate)
        {
            if (_kept.TryGetValue(key, out var node)) { Used(node); return; }
            if (_waiting.ContainsKey(key) || _failed.Contains(key.Name)) return;
            var job = _waiting[key] = new Job(key);
            job.Queued = _soon.AddLast(job);
            if (_busy < Quiet) Start();
        }
    }

    private void Start()
    {
        _busy++;
        ThreadPool.UnsafeQueueUserWorkItem(_ => Work(), null);
    }

    /// <summary>The picture if it is there; with <see cref="NewLook.Wait"/> it is painted at once.</summary>
    /// <returns>Null while it is being painted; <paramref name="ready"/> is then called once, on the painting thread. A picture that cannot be painted never calls it.</returns>
    public T? Take(PictureKey key, Action<T>? ready = null)
    {
        lock (_gate)
        {
            if (_kept.TryGetValue(key, out var node))
            {
                Used(node);
                return node.Value.Value;
            }
            if (!NewLook.Wait)
            {
                if (_failed.Contains(key.Name)) return null;
                if (!_waiting.TryGetValue(key, out var job)) _waiting[key] = job = new Job(key);
                if (!job.Wanted)
                {
                    job.Wanted = true;
                    _wanted++;
                    if (!job.Started)
                    {
                        if (job.Queued is { } later) _soon.Remove(later);
                        job.Queued = _now.AddLast(job);
                        if (_busy < Painters) Start();
                    }
                }
                if (ready is not null) job.Calls.Add(ready);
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
            Job job;
            lock (_gate)
            {
                var next = _now.First ?? (_busy <= Quiet ? _soon.First : null);
                if (next is null) { _busy--; return; }
                next.List!.Remove(next);
                job = next.Value;
                job.Queued = null;
                job.Started = true;
            }
            var key = job.Key;
            T? value = null;
            long bytes = 0;
            try { (value, bytes) = Paint(key); }
            catch (Exception ex)
            {
                bool first;
                lock (_gate) first = _failed.Add(key.Name);       // it is not tried again every frame
                if (first) Failed?.Invoke(key.Name, ex);
            }
            lock (_gate)
            {
                if (value is not null) Keep(key, value, bytes);
                _waiting.Remove(key);
            }
            if (value is not null) foreach (var call in job.Calls) call(value);
            if (!job.Wanted) continue;
            lock (_gate)
            {
                _wanted--;
                Monitor.PulseAll(_gate);
            }
        }
    }

    private void Used(LinkedListNode<(PictureKey Key, T Value, long Bytes)> node)
    {
        _newest.Remove(node);
        _newest.AddFirst(node);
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
