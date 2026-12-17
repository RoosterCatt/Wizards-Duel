using System.Text;

namespace ArcanaDuel.Play;

/// <summary>
/// [P4.1] The look of one gear piece, worked out from its id alone: which silhouette of its slot, which trim, which gem, which emblem variant of its school, and which
/// metal/cloth/wood tone and accent colours. Names point at entries of the doodle file (<c>gearpart.*</c>); a screen draws them. Pure and headless: no pictures here.
/// <para><b>Deterministic:</b> the id is hashed with FNV-1a over its UTF-8 bytes (<see cref="Fnv1a"/>), never <c>string.GetHashCode</c>, so a piece looks the same on every run and platform.
/// Each choice reads its own mixed slice of that one hash (<see cref="Slice"/>), so the choices vary independently of each other.</para>
/// <para><b>Legible school:</b> the school fixes the emblem SET; the hash picks the emblem VARIANT. The emblem is always present and is drawn in the school colour by the screen.</para>
/// </summary>
public readonly record struct GearLookParts(
    string Base,       // doodle name "gearpart.<slot>.<n>"
    string? Trim,      // "gearpart.trim.<n>" or null
    string Emblem,     // "gearpart.emblem.<school>.<n>" (drawn in the SCHOOL colour by the screen)
    string? Gem,       // "gearpart.gem.<n>" or null
    string School,     // school name so the screen resolves the school colour for Base/Emblem
    string BaseColour, // hex from GearLooks' own small palette (a metal/cloth/wood tone)
    string TrimColour, // hex
    string GemColour); // hex

/// <summary>[P4.1] See <see cref="GearLookParts"/>. <see cref="Parts"/> is the one entry point; the rest is the vocabulary (counts and names) a screen and a test can enumerate.</summary>
public static class GearLooks
{
    /// <summary>[ours] Silhouettes per slot, trims, gems and emblem variants per school: the doodle file holds exactly this many of each (<c>gearpart.*</c>).</summary>
    public const int BasesPerSlot = 5, Trims = 6, Gems = 6, EmblemVariants = 5;

    /// <summary>The slots a base silhouette exists for, in <see cref="Roguelike.RunGear.Slots"/> order (kept as its own list so this file stays free of the run code).</summary>
    public static readonly IReadOnlyList<string> Slots = new[] { "hat", "robe", "boots", "wand", "athame", "amulet", "ring", "deck" };

    /// <summary>The schools that have an emblem set; any other school name is treated as universal.</summary>
    public static readonly IReadOnlyList<string> Schools = new[] { "fire", "ice", "storm", "myth", "life", "death", "balance", "universal" };

    // [ours] A trim or gem is absent about one piece in seven (the slice has Trims + 1 / Gems + 1 outcomes, the last meaning none), so some pieces are plainer than others.
    private static readonly string[] BaseCloth = { "#5b4a8a", "#2f5d8a", "#8a2f3c", "#2f6b4a", "#7a5a3a", "#3a3a4a", "#a8884a", "#6a3a7a" };
    private static readonly string[] BaseMetal = { "#c9a227", "#b8bcc6", "#b87333", "#8c6a2f", "#8d99a6", "#d8d2c0", "#5a6270", "#a89ec0" };
    private static readonly string[] BaseWood = { "#8a5a2b", "#5e3b1e", "#b07a3a", "#c9a064", "#6f4a2a", "#3f2a1a", "#9a6a3a", "#7a6a52" };
    private static readonly string[] BaseLeather = { "#7a4a2a", "#5a3a22", "#8c6239", "#4a3426", "#a0703c", "#6b4a3a", "#3f2e22", "#7f5a3f" };
    private static readonly string[] TrimTones = { "#e0b84a", "#cfd3da", "#c27b4a", "#efe6cf", "#3a3340", "#d98aa0", "#7a8f5a", "#8fb3c9" };
    private static readonly string[] GemTones = { "#d03a4a", "#3a6fd0", "#2fae6a", "#e8a020", "#9a52d0", "#f2efe8", "#e87fb0", "#2ec4c4" };

    /// <summary>What <see cref="GearLookParts.TrimColour"/> and <see cref="GearLookParts.GemColour"/> read when the piece has no trim / no gem (fixed, so two plain pieces compare equal).</summary>
    public const string NoTrimColour = "#e0b84a", NoGemColour = "#f2efe8";

    /// <summary>How many different looks a slot can have: silhouette x base tone x (trim x tone, or none) x (gem x tone, or none) x emblem variant. The emblem SET is fixed by the school, so this is per school.</summary>
    public static long VariantCount =>
        (long)BasesPerSlot * BaseCloth.Length * (Trims * TrimTones.Length + 1) * (Gems * GemTones.Length + 1) * EmblemVariants;

    /// <summary>Every doodle name <see cref="Parts"/> can ever return, once each: the bases of every slot, the trims, the gems and the emblems of every school.</summary>
    public static IEnumerable<string> AllPartNames()
    {
        foreach (string slot in Slots)
            for (int n = 0; n < BasesPerSlot; n++) yield return BaseName(slot, n);
        for (int n = 0; n < Trims; n++) yield return TrimName(n);
        for (int n = 0; n < Gems; n++) yield return GemName(n);
        foreach (string school in Schools)
            for (int n = 0; n < EmblemVariants; n++) yield return EmblemName(school, n);
    }

    /// <summary>The FNV-1a (32 bit) hash of the text's UTF-8 bytes. Stable across runs and platforms (unlike <c>string.GetHashCode</c>).</summary>
    public static uint Fnv1a(string s)
    {
        ArgumentNullException.ThrowIfNull(s);
        uint hash = 2166136261;
        foreach (byte b in Encoding.UTF8.GetBytes(s))
        {
            hash ^= b;
            hash *= 16777619;
        }
        return hash;
    }

    /// <summary>The parts of the piece with this id, worn in this slot, of this school. An unknown or empty school reads as universal; an unknown slot reads as an amulet
    /// (a look is always made, never an error). Same arguments, same parts, always.</summary>
    public static GearLookParts Parts(string gearId, string slot, string school)
    {
        ArgumentNullException.ThrowIfNull(gearId);
        string s = NormSlot(slot);
        string sc = NormSchool(school);
        uint hash = Fnv1a(gearId);

        int bas = (int)(Slice(hash, 1) % BasesPerSlot);
        int trimRoll = (int)(Slice(hash, 2) % (Trims + 1));              // Trims = no trim
        int trimTone = (int)(Slice(hash, 3) % TrimTones.Length);
        int gemRoll = (int)(Slice(hash, 4) % (Gems + 1));                // Gems = no gem
        int gemTone = (int)(Slice(hash, 5) % GemTones.Length);
        int emblem = (int)(Slice(hash, 6) % EmblemVariants);
        int baseTone = (int)(Slice(hash, 7) % BaseCloth.Length);

        bool trim = trimRoll < Trims, gem = gemRoll < Gems;
        return new GearLookParts(
            BaseName(s, bas),
            trim ? TrimName(trimRoll) : null,
            EmblemName(sc, emblem),
            gem ? GemName(gemRoll) : null,
            sc,
            TonesOf(s)[baseTone],
            trim ? TrimTones[trimTone] : NoTrimColour,
            gem ? GemTones[gemTone] : NoGemColour);
    }

    private static string BaseName(string slot, int n) => $"gearpart.{slot}.{n}";
    private static string TrimName(int n) => $"gearpart.trim.{n}";
    private static string GemName(int n) => $"gearpart.gem.{n}";
    private static string EmblemName(string school, int n) => $"gearpart.emblem.{school}.{n}";

    private static string NormSlot(string? slot)
    {
        string s = (slot ?? "").Trim().ToLowerInvariant();
        return Slots.Contains(s) ? s : "amulet";
    }

    private static string NormSchool(string? school)
    {
        string s = (school ?? "").Trim().ToLowerInvariant();
        return Schools.Contains(s) ? s : "universal";
    }

    // The base tone family of a slot: cloth for what is sewn, wood for the wand, leather for the deck, metal for the rest.
    private static string[] TonesOf(string slot) => slot switch
    {
        "hat" or "robe" or "boots" => BaseCloth,
        "wand" => BaseWood,
        "deck" => BaseLeather,
        _ => BaseMetal,
    };

    /// <summary>One independent slice of the id's hash: the hash mixed with its own salt through the murmur3 finalizer, so each choice reads different bits (FNV-1a alone moves its low bits
    /// poorly between ids that differ only in a last digit, e.g. "...-l5" and "...-l10").</summary>
    private static uint Slice(uint hash, uint salt)
    {
        uint h = hash ^ (salt * 0x9E3779B1u);
        h ^= h >> 16;
        h *= 0x85EBCA6Bu;
        h ^= h >> 13;
        h *= 0xC2B2AE35u;
        h ^= h >> 16;
        return h;
    }
}
