using System.Text;

namespace ArcanaDuel.Play.Roguelike;

/// <summary>
/// The seed of one roll of an event. Every roll of a run's event comes from here, so loading a save and
/// re-entering the event rolls exactly the same. Never <c>string.GetHashCode()</c> (randomised per process in .NET):
/// this is FNV-1a over the four bytes of each number (little-endian: run seed, arc, node id) and then the UTF-8 bytes of the purpose.
/// </summary>
public static class RunSeeds
{
    private const uint Offset = 2166136261;
    private const uint Prime = 16777619;

    public static int For(int runSeed, int arc, int nodeId, string purpose)
    {
        unchecked
        {
            uint h = Offset;
            h = Add(h, runSeed);
            h = Add(h, arc);
            h = Add(h, nodeId);
            foreach (byte b in Encoding.UTF8.GetBytes(purpose))
                h = (h ^ b) * Prime;
            return (int)h;
        }
    }

    private static uint Add(uint h, int value)
    {
        unchecked
        {
            uint v = (uint)value;
            for (int i = 0; i < 4; i++)
            {
                h = (h ^ (v & 0xFF)) * Prime;
                v >>= 8;
            }
            return h;
        }
    }
}
