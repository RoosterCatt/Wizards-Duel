namespace ArcanaDuel.Play.Sound;

/// <summary>
/// Reads an Ogg Vorbis file, our songs (Sounds\*.ogg), after the public Vorbis I specification. Our own code, as the game takes no packages.
/// The number of frames is exact, so a song that loops without a seam still does.
/// </summary>
public static class Vorbis
{
    /// <summary>The whole file, left and right by turns, 44100 a second. Throws <see cref="InvalidDataException"/> when it is not a file it knows.</summary>
    public static short[] Decode(byte[] file)
    {
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            var (packets, frames) = Packets(file);
            if (packets.Count < 3) throw new InvalidDataException("Not a song: the file is too short.");
            var d = new Decoder(packets[0], packets[2]);
            return d.All(packets.Skip(3), frames);
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException or OverflowException or DivideByZeroException or InvalidOperationException or NullReferenceException)
        {
            throw new InvalidDataException("The song is damaged.", ex);
        }
    }

    /// <summary>Ogg: pages of pieces; a piece shorter than 255 ends a packet. The last page tells how many frames there are.</summary>
    private static (List<byte[]> Packets, long Frames) Packets(byte[] f)
    {
        var packets = new List<byte[]>();
        var open = new List<byte>();
        long frames = 0;
        for (int at = 0; at + 27 <= f.Length;)
        {
            if (f[at] != 'O' || f[at + 1] != 'g' || f[at + 2] != 'g' || f[at + 3] != 'S') throw new InvalidDataException("Not an Ogg file.");
            long granule = BitConverter.ToInt64(f, at + 6);
            if (granule > 0) frames = granule;
            int pieces = f[at + 26], data = at + 27 + pieces;
            for (int i = 0; i < pieces; i++)
            {
                int size = f[at + 27 + i];
                open.AddRange(new ArraySegment<byte>(f, data, size));
                data += size;
                if (size < 255) { packets.Add(open.ToArray()); open.Clear(); }
            }
            at = data;
        }
        return (packets, frames);
    }

    private static int Log(int x) { int n = 0; while (x > 0) { n++; x >>= 1; } return n; }

    private sealed class Bits(byte[] d)
    {
        private int _at;

        /// <summary>There was nothing left to read: the packet simply ends there.</summary>
        public bool Over => _at > d.Length * 8;

        public int Read(int n)
        {
            int x = 0;
            for (int got = 0; got < n;)
            {
                int i = _at >> 3, from = _at & 7, take = Math.Min(8 - from, n - got);
                if (i < d.Length) x |= ((d[i] >> from) & ((1 << take) - 1)) << got;
                got += take;
                _at += take;
            }
            return x;
        }

        public bool Flag() => Read(1) != 0;

        public float Number()       // the kind of number Vorbis has in its books
        {
            uint x = (uint)Read(32);
            double m = x & 0x1fffff;
            return (float)((x >> 31 != 0 ? -m : m) * Math.Pow(2, (int)((x >> 21) & 0x3ff) - 788));
        }

        public int Look(int n)      // the next bits, without taking them
        {
            int kept = _at, x = Read(n);
            _at = kept;
            return x;
        }

        public void Skip(int n) => _at += n;
    }

    private sealed class Book
    {
        private const int Quick = 10;
        public readonly int Dims;
        private readonly float[]? _values;                  // Dims for each entry
        private readonly List<int[]> _tree = new() { new[] { -1, -1 } };      // a step to another node, or -2 - entry
        private readonly int[] _quick = new int[1 << Quick];                    // entry << 6 | length, or -1

        public Book(Bits b)
        {
            if (b.Read(24) != 0x564342) throw new InvalidDataException("The song is damaged (book).");
            Dims = b.Read(16);
            int entries = b.Read(24);
            var lengths = new int[entries];
            if (b.Flag())
                for (int i = 0, length = b.Read(5) + 1; i < entries; length++)
                    for (int n = b.Read(Log(entries - i)); n > 0; n--) lengths[i++] = length;
            else
            {
                bool sparse = b.Flag();
                for (int i = 0; i < entries; i++) if (!sparse || b.Flag()) lengths[i] = b.Read(5) + 1;
            }
            PlantTree(lengths);

            int kind = b.Read(4);
            if (kind == 0) return;
            float low = b.Number(), step = b.Number();
            int bits = b.Read(4) + 1;
            bool adds = b.Flag();
            int count = entries * Dims;
            if (kind == 1) for (count = 1; Math.Pow(count + 1, Dims) <= entries + 0.5; count++) { }
            var found = new int[count];
            for (int i = 0; i < count; i++) found[i] = b.Read(bits);
            _values = new float[entries * Dims];
            for (int e = 0; e < entries; e++)
            {
                float last = 0;
                for (int j = 0, div = 1; j < Dims; j++)
                {
                    float x = found[kind == 1 ? e / div % count : e * Dims + j] * step + low + last;
                    _values[e * Dims + j] = x;
                    if (adds) last = x;
                    if (kind == 1 && j < Dims - 1) div *= count;
                }
            }
        }

        private void PlantTree(int[] lengths)
        {
            var free = new uint[33];
            bool first = true;
            for (int e = 0; e < lengths.Length; e++)
            {
                int length = lengths[e];
                if (length == 0) continue;
                uint code = 0;
                if (first) { for (int i = 1; i <= length; i++) free[i] = 1u << (32 - i); first = false; }
                else
                {
                    int z = length;
                    while (z > 0 && free[z] == 0) z--;
                    if (z == 0) throw new InvalidDataException("The song is damaged (codes).");
                    code = free[z];
                    free[z] = 0;
                    for (int y = length; y > z; y--) free[y] = code + (1u << (32 - y));
                }
                int node = 0;
                for (int i = 0; i < length; i++)
                {
                    int side = (int)(code >> (31 - i)) & 1;
                    if (i == length - 1) { _tree[node][side] = -2 - e; break; }
                    if (_tree[node][side] < 0) { _tree[node][side] = _tree.Count; _tree.Add(new[] { -1, -1 }); }
                    node = _tree[node][side];
                }
            }
            for (int x = 0; x < _quick.Length; x++)
            {
                _quick[x] = -1;
                for (int i = 0, node = 0; i < Quick; i++)
                {
                    node = _tree[node][(x >> i) & 1];
                    if (node <= -2) { _quick[x] = (-2 - node) << 6 | (i + 1); break; }
                    if (node < 0) break;
                }
            }
        }

        /// <summary>The next entry, -1 at the end of the packet.</summary>
        public int Next(Bits b)
        {
            int q = _quick[b.Look(Quick)];
            if (q >= 0) { b.Skip(q & 63); return b.Over ? -1 : q >> 6; }
            for (int node = 0; ;)
            {
                node = _tree[node][b.Read(1)];
                if (b.Over || node == -1) return -1;
                if (node <= -2) return -2 - node;
            }
        }

        public ReadOnlySpan<float> Values(int entry) => new(_values!, entry * Dims, Dims);
    }

    private sealed class Floor
    {
        private static readonly float[] Loud = Enumerable.Range(0, 256).Select(i => (float)Math.Pow(1.0649863e-07, (255 - i) / 255.0)).ToArray();
        private readonly int[] _classOf, _dims, _subs, _master;
        private readonly int[][] _books;
        private readonly int _times;
        private readonly int[] _x, _order, _below, _above;

        public Floor(Bits b)
        {
            if (b.Read(16) != 1) throw new InvalidDataException("A song of a kind that is not known (floor).");
            _classOf = new int[b.Read(5)];
            for (int i = 0; i < _classOf.Length; i++) _classOf[i] = b.Read(4);
            int classes = _classOf.Length == 0 ? 0 : _classOf.Max() + 1;
            (_dims, _subs, _master, _books) = (new int[classes], new int[classes], new int[classes], new int[classes][]);
            for (int c = 0; c < classes; c++)
            {
                _dims[c] = b.Read(3) + 1;
                _subs[c] = b.Read(2);
                if (_subs[c] > 0) _master[c] = b.Read(8);
                _books[c] = new int[1 << _subs[c]];
                for (int i = 0; i < _books[c].Length; i++) _books[c][i] = b.Read(8) - 1;
            }
            _times = b.Read(2) + 1;
            int bits = b.Read(4);
            var x = new List<int> { 0, 1 << bits };
            foreach (int c in _classOf) for (int i = 0; i < _dims[c]; i++) x.Add(b.Read(bits));
            _x = x.ToArray();
            _order = Enumerable.Range(0, _x.Length).OrderBy(i => _x[i]).ToArray();
            (_below, _above) = (new int[_x.Length], new int[_x.Length]);
            for (int i = 2; i < _x.Length; i++)
            {
                _below[i] = Enumerable.Range(0, i).Where(j => _x[j] < _x[i]).MaxBy(j => _x[j]);
                _above[i] = Enumerable.Range(0, i).Where(j => _x[j] > _x[i]).MinBy(j => _x[j]);
            }
        }

        /// <summary>The heights in this packet; null = this side is silent.</summary>
        public int[]? Read(Bits b, Book[] books)
        {
            if (!b.Flag()) return null;
            int range = new[] { 256, 128, 86, 64 }[_times - 1], bits = Log(range - 1), n = 2;
            var y = new int[_x.Length];
            y[0] = b.Read(bits);
            y[1] = b.Read(bits);
            foreach (int c in _classOf)
            {
                int sub = _subs[c], value = sub > 0 ? books[_master[c]].Next(b) : 0;
                if (value < 0) return null;
                for (int i = 0; i < _dims[c]; i++)
                {
                    int book = _books[c][value & ((1 << sub) - 1)];
                    value >>= sub;
                    if (book >= 0 && (y[n] = books[book].Next(b)) < 0) return null;
                    n++;
                }
            }
            return b.Over ? null : y;
        }

        /// <summary>Makes every part of the sound as loud as the line through the heights says.</summary>
        public void Shape(int[] y, float[] sound, int n)
        {
            int range = new[] { 256, 128, 86, 64 }[_times - 1];
            var used = new bool[y.Length];
            var at = new int[y.Length];
            (at[0], at[1], used[0], used[1]) = (y[0], y[1], true, true);
            for (int i = 2; i < y.Length; i++)
            {
                int l = _below[i], h = _above[i], said = Between(_x[l], at[l], _x[h], at[h], _x[i]), value = y[i];
                int up = range - said, down = said, room = Math.Min(up, down) * 2;
                at[i] = said;
                if (value == 0) continue;
                used[l] = used[h] = used[i] = true;
                at[i] = value >= room ? up > down ? value - down + said : said - value + up - 1
                    : (value & 1) != 0 ? said - (value + 1) / 2 : said + value / 2;
            }
            int x0 = 0, y0 = at[0] * _times;
            foreach (int i in _order.Skip(1))
            {
                if (!used[i]) continue;
                int x1 = _x[i], y1 = at[i] * _times;
                Line(x0, y0, x1, y1, sound, n);
                (x0, y0) = (x1, y1);
            }
            for (int x = x0; x < n; x++) sound[x] *= Loud[Math.Clamp(y0, 0, 255)];
        }

        private static int Between(int x0, int y0, int x1, int y1, int x)
        {
            int off = Math.Abs(y1 - y0) * (x - x0) / (x1 - x0);
            return y1 < y0 ? y0 - off : y0 + off;
        }

        private static void Line(int x0, int y0, int x1, int y1, float[] sound, int n)
        {
            int dx = x1 - x0, dy = y1 - y0, flat = dy / dx, step = dy < 0 ? flat - 1 : flat + 1, rest = Math.Abs(dy) - Math.Abs(flat * dx), err = 0, y = y0;
            for (int x = x0; x < Math.Min(x1, n); x++)
            {
                sound[x] *= Loud[Math.Clamp(y, 0, 255)];
                if ((err += rest) >= dx) { err -= dx; y += step; }
                else y += flat;
            }
        }
    }

    private sealed class Residue
    {
        private readonly int _kind, _begin, _end, _size, _classes, _classBook;
        private readonly int[][] _books;

        public Residue(Bits b)
        {
            _kind = b.Read(16);
            if (_kind > 2) throw new InvalidDataException("A song of a kind that is not known (residue).");
            (_begin, _end, _size, _classes, _classBook) = (b.Read(24), b.Read(24), b.Read(24) + 1, b.Read(6) + 1, b.Read(8));
            var passes = new int[_classes];
            for (int i = 0; i < _classes; i++) { passes[i] = b.Read(3); if (b.Flag()) passes[i] |= b.Read(5) << 3; }
            _books = passes.Select(p => Enumerable.Range(0, 8).Select(i => (p >> i & 1) != 0 ? b.Read(8) : -1).ToArray()).ToArray();
        }

        public void Read(Bits b, Book[] books, float[][] into, bool[] silent, int n)
        {
            if (_kind != 2) { Fill(b, books, into, silent, n); return; }
            if (silent.All(s => s)) return;
            var one = new float[n * into.Length];       // all sides by turns, as one
            Fill(b, books, new[] { one }, new bool[1], one.Length);
            for (int c = 0; c < into.Length; c++) for (int i = 0; i < n; i++) into[c][i] = one[i * into.Length + c];
        }

        private void Fill(Bits b, Book[] books, float[][] into, bool[] silent, int n)
        {
            int begin = Math.Min(_begin, n), parts = (Math.Min(_end, n) - begin) / _size, words = books[_classBook].Dims;
            var kinds = into.Select(_ => new int[parts + words]).ToArray();
            for (int pass = 0; pass < 8; pass++)
                for (int part = 0; part < parts;)
                {
                    if (pass == 0)
                        for (int c = 0; c < into.Length; c++)
                        {
                            if (silent[c]) continue;
                            int x = books[_classBook].Next(b);
                            if (x < 0) return;
                            for (int i = words - 1; i >= 0; i--) { kinds[c][part + i] = x % _classes; x /= _classes; }
                        }
                    for (int i = 0; i < words && part < parts; i++, part++)
                        for (int c = 0; c < into.Length; c++)
                        {
                            if (silent[c] || _books[kinds[c][part]][pass] is not (>= 0 and int which)) continue;
                            var book = books[which];
                            int from = begin + part * _size, steps = _size / book.Dims;
                            for (int s = 0; s < steps; s++)
                            {
                                int e = book.Next(b);
                                if (e < 0) return;
                                var v = book.Values(e);
                                for (int j = 0; j < v.Length; j++) into[c][_kind == 0 ? from + s + j * steps : from + s * book.Dims + j] += v[j];
                            }
                        }
                }
        }
    }

    private sealed record Mapping(int[] Magnitude, int[] Angle, int[] Mux, int[] Floors, int[] Residues);

    private sealed class Decoder
    {
        private readonly int _sides, _short, _long;
        private readonly Book[] _books;
        private readonly Floor[] _floors;
        private readonly Residue[] _residues;
        private readonly Mapping[] _mappings;
        private readonly (bool Long, int Mapping)[] _modes;
        private readonly Turner _turnShort, _turnLong;

        public Decoder(byte[] first, byte[] setup)
        {
            var b = new Bits(first);
            Head(b, 1);
            int version = b.Read(32);
            _sides = b.Read(8);
            int rate = b.Read(32);
            if (version != 0 || _sides is not (1 or 2) || rate != Clip.Rate) throw new InvalidDataException($"A song must have one or two sides and {Clip.Rate} samples a second.");
            b.Skip(96);
            (_short, _long) = (1 << b.Read(4), 1 << b.Read(4));
            (_turnShort, _turnLong) = (new Turner(_short), new Turner(_long));

            b = new Bits(setup);
            Head(b, 5);
            _books = Many(b.Read(8) + 1, () => new Book(b));
            for (int i = b.Read(6) + 1; i > 0; i--) b.Skip(16);
            _floors = Many(b.Read(6) + 1, () => new Floor(b));
            _residues = Many(b.Read(6) + 1, () => new Residue(b));
            _mappings = Many(b.Read(6) + 1, () =>
            {
                if (b.Read(16) != 0) throw new InvalidDataException("A song of a kind that is not known (mapping).");
                int maps = b.Flag() ? b.Read(4) + 1 : 1, pairs = b.Flag() ? b.Read(8) + 1 : 0;
                int[] m = new int[pairs], a = new int[pairs], mux = new int[_sides], f = new int[maps], r = new int[maps];
                for (int i = 0; i < pairs; i++) (m[i], a[i]) = (b.Read(Log(_sides - 1)), b.Read(Log(_sides - 1)));
                b.Skip(2);
                if (maps > 1) for (int i = 0; i < _sides; i++) mux[i] = b.Read(4);
                for (int i = 0; i < maps; i++) { b.Skip(8); (f[i], r[i]) = (b.Read(8), b.Read(8)); }
                return new Mapping(m, a, mux, f, r);
            });
            _modes = Many(b.Read(6) + 1, () => { bool big = b.Flag(); b.Skip(32); return (big, b.Read(8)); });
            if (!b.Flag() || b.Over) throw new InvalidDataException("The song is damaged (setup).");
        }

        private static T[] Many<T>(int n, Func<T> one)
        {
            var all = new T[n];
            for (int i = 0; i < n; i++) all[i] = one();
            return all;
        }

        private static void Head(Bits b, int kind)
        {
            if (b.Read(8) != kind || "vorbis".Any(c => b.Read(8) != c)) throw new InvalidDataException("Not a Vorbis song.");
        }

        public short[] All(IEnumerable<byte[]> packets, long frames)
        {
            var song = new short[frames * 2];
            float[][]? before = null;
            long at = 0;
            foreach (var p in packets)
            {
                if (Block(p) is not { } now) continue;
                if (before is not null)
                {
                    // the second half of the last one lies over the first half of this one, the shorter one in the middle of the longer
                    int a = before[0].Length, c = now[0].Length, count = a / 4 + c / 4;
                    int startA = a / 2, startC = c / 4 - a / 4;
                    for (int i = 0; i < count && at < frames; i++, at++)
                        for (int side = 0; side < 2; side++)
                        {
                            int s = side % _sides, j = startC + i;
                            float x = (startA + i < a ? before[s][startA + i] : 0) + (j >= 0 ? now[s][j] : 0);
                            song[at * 2 + side] = (short)Math.Clamp(MathF.Round(x * 32768), short.MinValue, short.MaxValue);
                        }
                }
                before = now;
            }
            return song;
        }

        private float[][]? Block(byte[] packet)
        {
            var b = new Bits(packet);
            if (packet.Length == 0 || b.Flag()) return null;
            var (big, mapping) = _modes[b.Read(Log(_modes.Length - 1))];
            bool bigBefore = big && b.Flag(), bigAfter = big && b.Flag();
            int size = big ? _long : _short, n = size / 2;
            var map = _mappings[mapping];

            var heights = new int[_sides][];
            var silent = new bool[_sides];
            for (int c = 0; c < _sides; c++) silent[c] = (heights[c] = _floors[map.Floors[map.Mux[c]]].Read(b, _books)!) is null;
            var sound = Many(_sides, () => new float[n]);
            var none = (bool[])silent.Clone();
            for (int i = 0; i < map.Magnitude.Length; i++)
                if (!none[map.Magnitude[i]] || !none[map.Angle[i]]) none[map.Magnitude[i]] = none[map.Angle[i]] = false;
            for (int m = 0; m < map.Residues.Length; m++)
            {
                var who = Enumerable.Range(0, _sides).Where(c => map.Mux[c] == m).ToArray();
                _residues[map.Residues[m]].Read(b, _books, who.Select(c => sound[c]).ToArray(), who.Select(c => none[c]).ToArray(), n);
            }
            for (int i = map.Magnitude.Length - 1; i >= 0; i--)
            {
                float[] mags = sound[map.Magnitude[i]], angs = sound[map.Angle[i]];
                for (int k = 0; k < n; k++)
                {
                    float m = mags[k], a = angs[k];
                    if (a > 0) (mags[k], angs[k]) = m > 0 ? (m, m - a) : (m, m + a);
                    else (mags[k], angs[k]) = m > 0 ? (m + a, m) : (m - a, m);
                }
            }
            var done = new float[_sides][];
            for (int c = 0; c < _sides; c++)
            {
                if (silent[c]) { done[c] = new float[size]; continue; }
                _floors[map.Floors[map.Mux[c]]].Shape(heights[c], sound[c], n);
                done[c] = (big ? _turnLong : _turnShort).Turn(sound[c]);
                Window(done[c], big && !bigBefore ? _short : size, big && !bigAfter ? _short : size);
            }
            return done;
        }

        private readonly Dictionary<int, float[]> _slopes = new();

        /// <summary>Lets a block come and go, over half the size of the smaller neighbour.</summary>
        private void Window(float[] x, int before, int after)
        {
            float[] Slope(int half)
            {
                if (_slopes.TryGetValue(half, out var known)) return known;
                return _slopes[half] = Enumerable.Range(0, half).Select(i => { double s = Math.Sin((i + 0.5) / half * Math.PI / 2); return (float)Math.Sin(Math.PI / 2 * s * s); }).ToArray();
            }
            int size = x.Length, up = before / 2, down = after / 2;
            var rise = Slope(up);
            int from = size / 4 - up / 2;
            Array.Clear(x, 0, from);
            for (int i = 0; i < up; i++) x[from + i] *= rise[i];
            var fall = Slope(down);
            from = size * 3 / 4 - down / 2;
            for (int i = 0; i < down; i++) x[from + i] *= fall[down - 1 - i];
            Array.Clear(x, from + down, size - from - down);
        }
    }

    /// <summary>Turns tones back into sound (the inverse MDCT), by way of a Fourier transform of a quarter of the size.</summary>
    private sealed class Turner
    {
        private readonly int _m, _h;
        private readonly double[] _cos, _sin, _wc, _ws;

        public Turner(int size)
        {
            (_m, _h) = (size / 2, size / 4);
            (_cos, _sin, _wc, _ws) = (new double[_h], new double[_h], new double[_h], new double[_h]);
            for (int i = 0; i < _h; i++)
            {
                (_sin[i], _cos[i]) = Math.SinCos(-Math.PI * (8 * i + 1) / (8 * _m));
                (_ws[i], _wc[i]) = Math.SinCos(-2 * Math.PI * i / _h);
            }
        }

        public float[] Turn(float[] x)
        {
            double[] re = new double[_h], im = new double[_h];
            for (int i = 0; i < _h; i++)
            {
                double a = x[2 * i], b = x[_m - 1 - 2 * i];
                (re[i], im[i]) = (a * _cos[i] - b * _sin[i], a * _sin[i] + b * _cos[i]);
            }
            Fourier(re, im);
            var u = new float[_m];
            for (int i = 0; i < _h; i++)
            {
                u[2 * i] = (float)(re[i] * _cos[i] - im[i] * _sin[i]);
                u[_m - 1 - 2 * i] = (float)-(re[i] * _sin[i] + im[i] * _cos[i]);
            }
            var y = new float[2 * _m];
            for (int i = 0; i < _m / 2; i++)
            {
                y[i] = u[i + _m / 2];
                y[_m * 3 / 2 + i] = -u[i];
            }
            for (int i = _m / 2; i < _m * 3 / 2; i++) y[i] = -u[_m * 3 / 2 - 1 - i];
            return y;
        }

        private void Fourier(double[] re, double[] im)
        {
            int n = _h;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
            }
            for (int size = 2; size <= n; size <<= 1)
                for (int from = 0, half = size / 2, step = n / size; from < n; from += size)
                    for (int k = 0; k < half; k++)
                    {
                        int a = from + k, b = a + half;
                        double wr = _wc[k * step], wi = _ws[k * step], r = re[b] * wr - im[b] * wi, i = re[b] * wi + im[b] * wr;
                        (re[b], im[b]) = (re[a] - r, im[a] - i);
                        (re[a], im[a]) = (re[a] + r, im[a] + i);
                    }
        }
    }
}
