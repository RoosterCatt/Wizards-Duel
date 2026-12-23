namespace ArcanaDuel.Art;

/// <summary>
/// Reads the JPEG files of our own places (<see cref="Place"/>): the ordinary kind (baseline, 8 bit, three colours, whole or halved colour). Nothing else is ever given to it. The Linux version has no
/// reader of pictures, the Windows version uses its own.
/// </summary>
public static class Jpeg
{
    private static readonly int[] Zigzag =
    {
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    };

    private static readonly float[] Cosines = MakeCosines();

    private static float[] MakeCosines()
    {
        var c = new float[64];
        for (int x = 0; x < 8; x++)
            for (int u = 0; u < 8; u++) c[x * 8 + u] = (float)((u == 0 ? Math.Sqrt(.125) : .5) * Math.Cos((2 * x + 1) * u * Math.PI / 16));
        return c;
    }

    private sealed class Codes
    {
        /// <summary>For the next 16 bits: length &lt;&lt; 8 | value.</summary>
        public readonly ushort[] Table = new ushort[65536];

        public Codes(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> values)
        {
            int code = 0, n = 0;
            for (int length = 1; length <= 16; length++, code <<= 1)
                for (int i = 0; i < counts[length - 1]; i++, code++)
                    Array.Fill(Table, (ushort)(length << 8 | values[n++]), code << 16 - length, 1 << 16 - length);
        }
    }

    private sealed class Part
    {
        public int Id, H, V, Quant, Dc, Ac, Last, Stride;
        public byte[] Samples = [];
    }

    /// <summary>The picture as blue, green, red, alpha for every point.</summary>
    public static (int Width, int Height, byte[] Pixels) Read(Stream from)
    {
        using var all = new MemoryStream();
        from.CopyTo(all);
        byte[] d = all.ToArray();
        var quants = new float[4][];
        var codes = new Codes[2, 4];
        Part[] parts = [];
        int width = 0, height = 0, restart = 0, at = 2;
        if (d.Length < 4 || d[0] != 0xff || d[1] != 0xd8) throw new InvalidDataException("This is no JPEG file.");
        while (true)
        {
            while (d[at] == 0xff && d[at + 1] == 0xff) at++;
            int mark = d[at + 1], length = d[at + 2] << 8 | d[at + 3], p = at + 4, end = at + 2 + length;
            switch (mark)
            {
                case 0xdb:
                    while (p < end)
                    {
                        int which = d[p++];
                        if (which > 3) throw new InvalidDataException("Only 8 bit tables are read.");
                        var q = quants[which] = new float[64];
                        for (int i = 0; i < 64; i++) q[Zigzag[i]] = d[p++];
                    }
                    break;
                case 0xc4:
                    while (p < end)
                    {
                        int which = d[p++], n = 0;
                        for (int i = 0; i < 16; i++) n += d[p + i];
                        codes[which >> 4, which & 3] = new Codes(d.AsSpan(p, 16), d.AsSpan(p + 16, n));
                        p += 16 + n;
                    }
                    break;
                case 0xc0 or 0xc1:
                    (height, width) = (d[p + 1] << 8 | d[p + 2], d[p + 3] << 8 | d[p + 4]);
                    if (d[p + 5] != 3) throw new InvalidDataException("Only pictures with three colours are read.");
                    parts = new Part[3];
                    for (int i = 0; i < 3; i++) parts[i] = new Part { Id = d[p + 6 + i * 3], H = d[p + 7 + i * 3] >> 4, V = d[p + 7 + i * 3] & 15, Quant = d[p + 8 + i * 3] };
                    break;
                case 0xc2: throw new InvalidDataException("Progressive pictures are not read.");
                case 0xdd: restart = d[p] << 8 | d[p + 1]; break;
                case 0xda:
                    for (int i = 0; i < d[p]; i++)
                    {
                        var part = parts.First(q => q.Id == d[p + 1 + i * 2]);
                        (part.Dc, part.Ac) = (d[p + 2 + i * 2] >> 4, d[p + 2 + i * 2] & 15);
                    }
                    Scan(d, end, parts, width, height, restart, quants, codes);
                    return (width, height, Colours(parts, width, height));
            }
            at = end;
        }
    }

    private static void Scan(byte[] d, int at, Part[] parts, int width, int height, int restart, float[][] quants, Codes[,] codes)
    {
        int hi = parts.Max(p => p.H), vi = parts.Max(p => p.V), across = (width + 8 * hi - 1) / (8 * hi), down = (height + 8 * vi - 1) / (8 * vi);
        foreach (var p in parts) (p.Stride, p.Samples) = (across * p.H * 8, new byte[across * p.H * 8 * down * p.V * 8]);
        ulong bits = 0;
        int have = 0;
        var block = new float[64];
        var half = new float[64];

        void Fill()
        {
            while (have <= 48)
            {
                int b = at < d.Length ? d[at] : 0;
                if (b == 0xff)
                {
                    if (at + 1 < d.Length && d[at + 1] == 0) at += 2;
                    else b = 0;             // a mark: nothing more comes before it
                }
                else at++;
                bits = bits << 8 | (uint)b;
                have += 8;
            }
        }

        int Next(int n)
        {
            if (have < n) Fill();
            have -= n;
            return (int)(bits >> have) & (1 << n) - 1;
        }

        int Code(Codes c)
        {
            if (have < 16) Fill();
            int e = c.Table[(int)(bits >> have - 16) & 0xffff];
            have -= e >> 8;
            return e & 255;
        }

        int Number(int n)
        {
            if (n == 0) return 0;
            int v = Next(n);
            return v < 1 << n - 1 ? v - (1 << n) + 1 : v;
        }

        for (int m = 0; m < across * down; m++)
        {
            if (restart > 0 && m > 0 && m % restart == 0)
            {
                have = 0;
                bits = 0;
                while (!(d[at] == 0xff && d[at + 1] is >= 0xd0 and <= 0xd7)) at++;
                at += 2;
                foreach (var p in parts) p.Last = 0;
            }
            foreach (var p in parts)
                for (int by = 0; by < p.V; by++)
                    for (int bx = 0; bx < p.H; bx++)
                    {
                        Array.Clear(block);
                        var q = quants[p.Quant];
                        p.Last += Number(Code(codes[0, p.Dc]));
                        block[0] = p.Last * q[0];
                        bool flat = true;
                        for (int k = 1; k < 64; k++)
                        {
                            int rs = Code(codes[1, p.Ac]), size = rs & 15;
                            if (size == 0)
                            {
                                if (rs != 0xf0) break;
                                k += 15;
                                continue;
                            }
                            k += rs >> 4;
                            int to = Zigzag[k];
                            block[to] = Number(size) * q[to];
                            flat = false;
                        }
                        Put(block, half, flat, p.Samples, (m / across * p.V + by) * 8 * p.Stride + (m % across * p.H + bx) * 8, p.Stride);
                    }
        }
    }

    private static void Put(float[] block, float[] half, bool flat, byte[] to, int at, int stride)
    {
        static byte Byte(float v) => (byte)Math.Clamp((int)MathF.Round(v + 128), 0, 255);
        if (flat)
        {
            byte v = Byte(block[0] / 8);
            for (int y = 0; y < 8; y++) to.AsSpan(at + y * stride, 8).Fill(v);
            return;
        }
        var c = Cosines;
        for (int v = 0; v < 8; v++)
            for (int x = 0; x < 8; x++)
            {
                float s = 0;
                for (int u = 0; u < 8; u++) s += c[x * 8 + u] * block[v * 8 + u];
                half[v * 8 + x] = s;
            }
        for (int y = 0; y < 8; y++)
            for (int x = 0; x < 8; x++)
            {
                float s = 0;
                for (int v = 0; v < 8; v++) s += c[y * 8 + v] * half[v * 8 + x];
                to[at + y * stride + x] = Byte(s);
            }
    }

    private static byte[] Colours(Part[] parts, int width, int height)
    {
        int hi = parts.Max(p => p.H), vi = parts.Max(p => p.V);
        var to = new byte[width * height * 4];
        Parallel.For(0, height, y =>
        {
            float At(Part p, int x)
            {
                if (p.H == hi && p.V == vi) return p.Samples[y * p.Stride + x];
                // The colour has half the points: between them it runs evenly.
                float fx = (x + .5f) * p.H / hi - .5f, fy = (y + .5f) * p.V / vi - .5f;
                int w = (width * p.H + hi - 1) / hi, h = (height * p.V + vi - 1) / vi, x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
                float dx = fx - x0, dy = fy - y0;
                float S(int X, int Y) => p.Samples[Math.Clamp(Y, 0, h - 1) * p.Stride + Math.Clamp(X, 0, w - 1)];
                return (S(x0, y0) * (1 - dx) + S(x0 + 1, y0) * dx) * (1 - dy) + (S(x0, y0 + 1) * (1 - dx) + S(x0 + 1, y0 + 1) * dx) * dy;
            }
            static byte Byte(float v) => (byte)Math.Clamp((int)MathF.Round(v), 0, 255);
            for (int x = 0, o = y * width * 4; x < width; x++, o += 4)
            {
                float l = At(parts[0], x), b = At(parts[1], x) - 128, r = At(parts[2], x) - 128;
                (to[o], to[o + 1], to[o + 2], to[o + 3]) = (Byte(l + 1.772f * b), Byte(l - .344136f * b - .714136f * r), Byte(l + 1.402f * r), 255);
            }
        });
        return to;
    }
}
