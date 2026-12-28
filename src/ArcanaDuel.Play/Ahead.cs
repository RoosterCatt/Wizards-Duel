using System.Diagnostics;

namespace ArcanaDuel.Play;

/// <summary>The open game before other programs, when the processor is busy.</summary>
public static class Ahead
{
    /// <summary>One step ahead, no more: the computer itself has to stay ahead of the game. Where it is not allowed (Linux) nothing changes.</summary>
    public static void OfOtherPrograms()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            me.PriorityClass = ProcessPriorityClass.AboveNormal;
        }
        catch (Exception) { }
    }
}
