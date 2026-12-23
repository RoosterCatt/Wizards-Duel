namespace ArcanaDuel.Play.Net;

/// <summary>[F1] Splits the host's roguelike pool bytes into <see cref="NetMessage.RoguePool"/> chunks and reassembles them, so a pool file of some MB crosses the wire under the
/// 512 KB line cap (<see cref="Peer.MaxLine"/>). The WHOLE byte array is base64-encoded ONCE and that base64 STRING is split into fixed-size substrings; reassembly concatenates
/// the substrings in order and does ONE <c>Convert.FromBase64String</c> — so there is no per-chunk base64 padding bug, and a missing or corrupt chunk fails the single decode.</summary>
internal static class RoguePoolChunks
{
    /// <summary>Base64 chars per chunk. 48 KB of base64 (+ the small JSON wrapper) is well under <see cref="Peer.MaxLine"/> (512 KB), even after JSON escaping — base64 uses
    /// only A–Z a–z 0–9 + / =, none of which the serializer escapes.</summary>
    public const int ChunkChars = 48 * 1024;

    /// <summary>The chunks that carry <paramref name="bytes"/> for run <paramref name="run"/>, in <see cref="NetMessage.RoguePool.Chunk"/> order (always at least one chunk).</summary>
    public static IReadOnlyList<NetMessage.RoguePool> Make(int run, byte[] bytes)
    {
        string b64 = Convert.ToBase64String(bytes);
        int total = Math.Max(1, (b64.Length + ChunkChars - 1) / ChunkChars);
        var list = new List<NetMessage.RoguePool>(total);
        for (int i = 0; i < total; i++)
        {
            int start = i * ChunkChars;
            string part = start < b64.Length ? b64.Substring(start, Math.Min(ChunkChars, b64.Length - start)) : "";
            list.Add(new NetMessage.RoguePool(run, i, total, part));
        }
        return list;
    }

    /// <summary>How many chunks <see cref="Make"/> would produce for <paramref name="bytes"/>.</summary>
    public static int Count(byte[] bytes) => Math.Max(1, (((Convert.ToBase64String(bytes).Length) + ChunkChars - 1) / ChunkChars));

    /// <summary>The bytes reassembled from the collected chunks, or null when a chunk is missing or the concatenation is not valid base64. <paramref name="parts"/> maps a
    /// chunk index to its <see cref="NetMessage.RoguePool.Data"/>; <paramref name="chunks"/> is the expected total.</summary>
    public static byte[]? Reassemble(IReadOnlyDictionary<int, string> parts, int chunks)
    {
        if (chunks <= 0 || parts.Count < chunks) return null;
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < chunks; i++)
        {
            if (!parts.TryGetValue(i, out var part) || part is null) return null;
            sb.Append(part);
        }
        try { return Convert.FromBase64String(sb.ToString()); }
        catch (FormatException) { return null; }
    }
}
