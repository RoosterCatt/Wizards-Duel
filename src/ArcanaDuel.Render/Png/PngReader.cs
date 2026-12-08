using System;
using System.IO;
using System.IO.Compression;

namespace ArcanaDuel.Render.Png;

/// <summary>A decoded RGBA8 image: top-down pixels, 4 bytes each.</summary>
public sealed class PngImage
{
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required byte[] Pixels { get; init; } // top-down RGBA8

    /// <summary>Get the RGBA of a pixel (x from left, y from top).</summary>
    public (byte R, byte G, byte B, byte A) At(int x, int y)
    {
        int i = (y * Width + x) * 4;
        return (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
    }
}

/// <summary>
/// A minimal PNG decoder for the 8-bit RGBA (color type 6) files <see cref="PngWriter"/> writes,
/// used to verify round-trips. Supports all five PNG filter types on the uncompressed data.
/// Inflate and un-filter are a separate code path from the writer's deflate and filter-0.
/// </summary>
public static class PngReader
{
    public static PngImage Decode(byte[] png)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (png.Length < 8 || png[0] != 137 || png[1] != 80 || png[2] != 78 || png[3] != 71)
            throw new InvalidDataException("Not a PNG (bad signature).");

        int pos = 8;
        int width = 0, height = 0;
        byte bitDepth = 0, colorType = 0;
        using var idat = new MemoryStream();

        while (pos + 8 <= png.Length)
        {
            uint len = ReadBE(png, pos); pos += 4;
            string type = new string(new[] { (char)png[pos], (char)png[pos + 1], (char)png[pos + 2], (char)png[pos + 3] });
            pos += 4;
            int dataStart = pos;
            pos += (int)len;
            pos += 4; // skip CRC

            if (type == "IHDR")
            {
                width = (int)ReadBE(png, dataStart);
                height = (int)ReadBE(png, dataStart + 4);
                bitDepth = png[dataStart + 8];
                colorType = png[dataStart + 9];
            }
            else if (type == "IDAT")
            {
                idat.Write(png, dataStart, (int)len);
            }
            else if (type == "IEND")
            {
                break;
            }
        }

        if (bitDepth != 8 || colorType != 6)
            throw new NotSupportedException($"Only 8-bit RGBA supported (got bitDepth={bitDepth}, colorType={colorType}).");

        byte[] zlib = idat.ToArray();
        if (zlib.Length < 6)
            throw new InvalidDataException("IDAT too short.");

        // Skip 2-byte zlib header and the 4-byte Adler trailer; inflate the raw deflate body.
        byte[] raw;
        using (var src = new MemoryStream(zlib, 2, zlib.Length - 2 - 4))
        using (var inflate = new DeflateStream(src, CompressionMode.Decompress))
        using (var outMs = new MemoryStream())
        {
            inflate.CopyTo(outMs);
            raw = outMs.ToArray();
        }

        int rowBytes = width * 4;
        if (raw.Length < height * (rowBytes + 1))
            throw new InvalidDataException("Inflated data smaller than expected.");

        byte[] pixels = new byte[height * rowBytes];
        Unfilter(raw, pixels, width, height, rowBytes, bpp: 4);

        return new PngImage { Width = width, Height = height, Pixels = pixels };
    }

    private static void Unfilter(byte[] raw, byte[] pixels, int width, int height, int rowBytes, int bpp)
    {
        for (int y = 0; y < height; y++)
        {
            int filter = raw[y * (rowBytes + 1)];
            int rawRow = y * (rowBytes + 1) + 1;
            int outRow = y * rowBytes;
            int prevRow = outRow - rowBytes;

            for (int x = 0; x < rowBytes; x++)
            {
                int a = x >= bpp ? pixels[outRow + x - bpp] : 0;         // left
                int b = y > 0 ? pixels[prevRow + x] : 0;                 // up
                int c = (y > 0 && x >= bpp) ? pixels[prevRow + x - bpp] : 0; // up-left
                int val = raw[rawRow + x];
                int recon = filter switch
                {
                    0 => val,
                    1 => val + a,
                    2 => val + b,
                    3 => val + (a + b) / 2,
                    4 => val + Paeth(a, b, c),
                    _ => throw new InvalidDataException($"Bad PNG filter {filter}.")
                };
                pixels[outRow + x] = (byte)(recon & 0xFF);
            }
        }
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    private static uint ReadBE(byte[] b, int o)
        => ((uint)b[o] << 24) | ((uint)b[o + 1] << 16) | ((uint)b[o + 2] << 8) | b[o + 3];
}
