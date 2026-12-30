using System.Reflection;

namespace ArcanaDuel.Play.Sound;

/// <summary>
/// The recordings for walking (the folder SoundsWalk; where they come from: its SOURCES.md): <c>step grass</c>, <c>loop fountain</c>, <c>now page</c>, <c>air sea</c>.
/// They are read beside the game the first time somebody asks. What was not needed for a while is let go, as a long one takes some megabytes.
/// </summary>
public sealed class WalkBook
{
    private const string Prefix = "walk-sound/";
    /// <summary>The takes of a step lie one after the other in one file, this far apart.</summary>
    public const int StepSlot = Clip.Rate / 2;
    private const long MostSamples = 14_000_000;        // four bytes each

    private readonly Func<string, byte[]?> _file;
    private readonly string[] _names;
    private readonly bool _wait;
    private readonly object _lock = new();
    private readonly LinkedList<(string Name, Task<IReadOnlyList<Clip>> Clips)> _kept = new();

    /// <param name="names">All files, without .ogg.</param>
    /// <param name="file">What is in one of them.</param>
    /// <param name="wait">For tests: reads at once instead of beside the game.</param>
    public WalkBook(IEnumerable<string> names, Func<string, byte[]?> file, bool wait = false)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(file);
        (_names, _file, _wait) = (names.Order(StringComparer.Ordinal).ToArray(), file, wait);
    }

    /// <summary>The ones that are built into a program. A build without them is silent here.</summary>
    public static WalkBook In(Assembly program)
    {
        ArgumentNullException.ThrowIfNull(program);
        const string end = ".ogg";
        var names = program.GetManifestResourceNames().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(end, StringComparison.Ordinal)).Select(n => n[Prefix.Length..^end.Length]);
        return new WalkBook(names, name =>
        {
            using var stream = program.GetManifestResourceStream(Prefix + name + end);
            if (stream is null) return null;
            var all = new byte[stream.Length];
            stream.ReadExactly(all);
            return all;
        });
    }

    /// <summary>All takes of a sound; none while it is read, and none when there is no such sound.</summary>
    public IReadOnlyList<Clip> Get(string name)
    {
        Task<IReadOnlyList<Clip>> read;
        lock (_lock)
        {
            var n = _kept.First;
            while (n is not null && n.Value.Name != name) n = n.Next;
            if (n is null)
            {
                n = new((name, Task.Run(() => Read(name))));
                LetGo();
            }
            else _kept.Remove(n);
            _kept.AddFirst(n);
            read = n.Value.Clips;
        }
        if (_wait) read.Wait();
        return read.IsCompletedSuccessfully ? read.Result : Array.Empty<Clip>();
    }

    private void LetGo()
    {
        long all = 0;
        for (var n = _kept.First; n is not null;)
        {
            var next = n.Next;
            if (n.Value.Clips.IsCompletedSuccessfully)
            {
                all += n.Value.Clips.Result.Sum(c => (long)c.Left.Length * (ReferenceEquals(c.Left, c.Right) ? 1 : 2));
                if (all > MostSamples) _kept.Remove(n);
            }
            n = next;
        }
    }

    private IReadOnlyList<Clip> Read(string name)
    {
        var clips = new List<Clip>();
        foreach (string file in _names.Where(n => n == name || (n.StartsWith(name + " ", StringComparison.Ordinal) && int.TryParse(n.AsSpan(name.Length + 1), out _))))
        {
            Clip clip;
            try { if (_file(file) is not { } bytes) continue; clip = From(Vorbis.Decode(bytes)); }
            catch (Exception ex) when (ex is InvalidDataException or IOException) { continue; }      // one that can not be read is left out
            if (!name.StartsWith("step ", StringComparison.Ordinal)) { clips.Add(clip); continue; }
            for (int at = 0; at + StepSlot <= clip.Left.Length; at += StepSlot)
            {
                var one = clip.Left[at..(at + StepSlot)];
                if (one.Any(v => Math.Abs(v) > 0.02f)) clips.Add(new Clip(one, one));
            }
        }
        return clips;
    }

    /// <summary>Left and right by turns, made into a clip. When both are the same they are kept once.</summary>
    internal static Clip From(short[] both)
    {
        var left = new float[both.Length / 2];
        var right = new float[left.Length];
        bool same = true;
        for (int i = 0; i < left.Length; i++)
        {
            (left[i], right[i]) = (both[2 * i] / 32768f, both[2 * i + 1] / 32768f);
            same &= both[2 * i] == both[2 * i + 1];
        }
        return new Clip(left, same ? left : right);
    }
}
