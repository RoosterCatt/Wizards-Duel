using System.Diagnostics;
using ArcanaDuel.Play;
using Xunit;

namespace ArcanaDuel.Play.Tests;

/// <summary>Next to other busy programs one picture of career mode took 11 ms, one step ahead of them 5 (2026-12-25).</summary>
public class AheadTests
{
    [Fact]
    public void TheGame_GoesOneStepAheadOfOtherPrograms_NeverMore()
    {
        if (!OperatingSystem.IsWindows()) return;   // Linux gives that right to nobody
        using var me = Process.GetCurrentProcess();
        var before = me.PriorityClass;
        try
        {
            Ahead.OfOtherPrograms();
            me.Refresh();
            Assert.Equal(ProcessPriorityClass.AboveNormal, me.PriorityClass);
        }
        finally { me.PriorityClass = before; }
    }
}
