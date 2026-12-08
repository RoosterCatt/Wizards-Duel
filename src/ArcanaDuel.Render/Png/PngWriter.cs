using System;
using System.IO;
using System.IO.Compression;

namespace ArcanaDuel.Render.Png;

/// <summary>
/// Our own PNG encoder for RGBA8 images (8-bit, color type 6). The IDAT payload is a
/// zlib stream: a 2-byte zlib header, raw DEFLATE from <see cref="DeflateStream"/>, and an
/// Adler-32 trailer over the uncompressed (filtered) scanlines. No timestamp chunks, so
/// identical pixels produce byte-identical files.
/// </summary>
public static class PngWriter
{
    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    /// <summary>Encode top-down RGBA8 pixels (row 0 = top, 4 bytes/pixel) to PNG bytes.</summary>
    public static byte[] Encode(byte[] topDownRgba, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(topDownRgba);
        if (width <= 0 || height <= 0)
            throw new ArgumentException("Image size must be positive.");
        int needed = width * height * 4;
        if (topDownRgba.Length < needed)
            throw new ArgumentException($"Pixel buffer needs {needed} bytes, got {topDownRgba.Length}.");

        using var ms = new MemoryStream();
        ms.Write(Signature, 0, Signature.Length);

        // IHDR
        byte[] ihdr = new byte[13];
        WriteBE(ihdr, 0, (uint)width);
        WriteBE(ihdr, 4, (uint)height);
        ihdr[8] = 8;   // bit depth
        ihdr[9] = 6;   // color type RGBA
        ihdr[10] = 0;  // compression
        ihdr[11] = 0;  // filter
        ihdr[12] = 0;  // interlace
        WriteChunk(ms, "IHDR", ihdr);

        // IDAT
        byte[] idat = BuildIdat(topDownRgba, width, height);
        WriteChunk(ms, "IDAT", idat);

        // IEND
        WriteChunk(ms, "IEND", Array.Empty<byte>());

        return ms.ToArray();
    }

    /// <summary>Encode and write to a file.</summary>
    public static void WriteFile(string path, byte[] topDownRgba, int width, int height)
        => File.WriteAllBytes(path, Encode(topDownRgba, width, height));

    private static byte[] BuildIdat(byte[] rgba, int width, int height)
    {
        int rowBytes = width * 4;

        // Filtered scanlines: filter-type byte 0 (none) + the row.
        byte[] raw = new byte[height * (rowBytes + 1)];
        for (int y = 0; y < height; y++)
        {
            int dst = y * (rowBytes + 1);
            raw[dst] = 0;
            Array.Copy(rgba, y * rowBytes, raw, dst + 1, rowBytes);
        }

        using var compressed = new MemoryStream();
        // zlib header: CMF=0x78 (deflate, 32K window), FLG=0x01 (no dict, FLEVEL 0); 0x7801 % 31 == 0.
        compressed.WriteByte(0x78);
        compressed.WriteByte(0x01);
        using (var deflate = new DeflateStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            deflate.Write(raw, 0, raw.Length);

        uint adler = Adler32(raw);
        compressed.WriteByte((byte)(adler >> 24));
        compressed.WriteByte((byte)(adler >> 16));
        compressed.WriteByte((byte)(adler >> 8));
        compressed.WriteByte((byte)adler);

        return compressed.ToArray();
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        Span<byte> len = stackalloc byte[4];
        WriteBE(len, 0, (uint)data.Length);
        s.Write(len);

        byte[] typeBytes = { (byte)type[0], (byte)type[1], (byte)type[2], (byte)type[3] };
        s.Write(typeBytes, 0, 4);
        s.Write(data, 0, data.Length);

        uint crc = Crc32(typeBytes, data);
        Span<byte> crcb = stackalloc byte[4];
        WriteBE(crcb, 0, crc);
        s.Write(crcb);
    }

    private static void WriteBE(Span<byte> dst, int offset, uint value)
    {
        dst[offset] = (byte)(value >> 24);
        dst[offset + 1] = (byte)(value >> 16);
        dst[offset + 2] = (byte)(value >> 8);
        dst[offset + 3] = (byte)value;
    }

    private static uint Adler32(byte[] data)
    {
        const uint mod = 65521;
        uint a = 1, b = 0;
        foreach (byte d in data)
        {
            a = (a + d) % mod;
            b = (b + a) % mod;
        }
        return (b << 16) | a;
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (byte b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFF;
    }
}
