namespace ArcanaDuel.Render.Draw2D;

/// <summary>
/// A map that keeps only what was used lately: at most <see cref="MaxEntries"/> entries and, when each entry has a weight (bytes), at most
/// <see cref="MaxWeight"/> in all. Adding past either bound drops the least recently used entries (never the one just added) and tells
/// <see cref="Evicted"/>. Not thread safe: the owner locks.
/// </summary>
public sealed class LruMap<TKey, TValue> where TKey : notnull
{
    private readonly record struct Item(TKey Key, TValue Value, long Weight);

    private readonly Dictionary<TKey, LinkedListNode<Item>> map = new();
    private readonly LinkedList<Item> order = new();     // first = used most recently
    private readonly Func<TValue, long> weigh;
    private long weight;

    public LruMap(int maxEntries, long maxWeight = long.MaxValue, Func<TValue, long>? weigh = null)
    {
        if (maxEntries < 1) throw new ArgumentOutOfRangeException(nameof(maxEntries), "A cache holds at least one entry.");
        MaxEntries = maxEntries;
        MaxWeight = maxWeight;
        this.weigh = weigh ?? (_ => 0);
    }

    public int MaxEntries { get; }
    public long MaxWeight { get; }

    /// <summary>How many entries are held now.</summary>
    public int Count => map.Count;

    /// <summary>The total weight held now.</summary>
    public long Weight => weight;

    /// <summary>Raised for every entry that is dropped to make room, and for each one a <see cref="Clear"/> drops.</summary>
    public event Action<TKey, TValue>? Evicted;

    /// <summary>The value for the key (and it becomes the most recently used), or false.</summary>
    public bool TryGet(TKey key, out TValue value)
    {
        if (map.TryGetValue(key, out var node))
        {
            order.Remove(node);
            order.AddFirst(node);
            value = node.Value.Value;
            return true;
        }
        value = default!;
        return false;
    }

    /// <summary>Add (or replace) an entry as the most recently used one, then drop the oldest while a bound is passed.</summary>
    public void Set(TKey key, TValue value)
    {
        if (map.TryGetValue(key, out var old))
        {
            order.Remove(old);
            weight -= old.Value.Weight;
        }
        var node = new LinkedListNode<Item>(new Item(key, value, weigh(value)));
        order.AddFirst(node);
        map[key] = node;
        weight += node.Value.Weight;
        while ((map.Count > MaxEntries || weight > MaxWeight) && map.Count > 1)
        {
            var last = order.Last!;
            order.RemoveLast();
            map.Remove(last.Value.Key);
            weight -= last.Value.Weight;
            Evicted?.Invoke(last.Value.Key, last.Value.Value);
        }
    }

    public void Clear()
    {
        var all = new List<Item>(order);
        map.Clear();
        order.Clear();
        weight = 0;
        foreach (var item in all) Evicted?.Invoke(item.Key, item.Value);
    }
}

/// <summary>
/// Remembers rasterized masks so a shape that is drawn every frame (a letter, a card frame) is cut out only once per size.
/// The key is the path's identity (any object with value or reference equality: a string id, the PathGeometry itself), the scale it was cut at,
/// and the pen when it is a stroke (null for a fill). Safe to use from more than one thread.
/// <para>The cache is bounded (least recently used goes first): <see cref="DefaultMaxEntries"/> masks and <see cref="DefaultMaxBytes"/> bytes of
/// coverage unless the constructor says otherwise, so a long-running game that keeps drawing new shapes does not grow without end.
/// <see cref="Evicted"/> names each mask that went, for whoever holds a GPU copy of it.</para>
/// </summary>
public sealed class MaskCache
{
    public const int DefaultMaxEntries = 4096;
    public const long DefaultMaxBytes = 192L * 1024 * 1024;

    private readonly LruMap<(object PathId, double Scale, StrokePen? Pen), CoverageMask> map;
    private readonly object gate = new();

    public MaskCache() : this(DefaultMaxEntries, DefaultMaxBytes) { }

    public MaskCache(int maxEntries, long maxBytes = DefaultMaxBytes)
    {
        map = new LruMap<(object, double, StrokePen?), CoverageMask>(maxEntries, maxBytes, m => m.Alpha.LongLength);
        map.Evicted += (_, mask) => Evicted?.Invoke(mask);
    }

    public int Count
    {
        get { lock (gate) return map.Count; }
    }

    /// <summary>The coverage bytes held now.</summary>
    public long Bytes
    {
        get { lock (gate) return map.Weight; }
    }

    public int MaxEntries => map.MaxEntries;

    /// <summary>Raised (under the cache's lock: keep it short) for each mask dropped to make room or by <see cref="Clear"/>.</summary>
    public event Action<CoverageMask>? Evicted;

    /// <summary>The mask for the key; <paramref name="make"/> builds it (once) when it is not there yet.</summary>
    public CoverageMask GetOrAdd(object pathId, double scale, StrokePen? pen, Func<CoverageMask> make)
    {
        ArgumentNullException.ThrowIfNull(pathId);
        ArgumentNullException.ThrowIfNull(make);
        var key = (pathId, scale, pen);
        lock (gate)
        {
            if (map.TryGet(key, out var hit)) return hit;
            var made = make();
            map.Set(key, made);
            return made;
        }
    }

    public bool TryGet(object pathId, double scale, StrokePen? pen, out CoverageMask? mask)
    {
        lock (gate)
        {
            bool found = map.TryGet((pathId, scale, pen), out var m);
            mask = found ? m : null;
            return found;
        }
    }

    public void Clear()
    {
        lock (gate) map.Clear();
    }
}
