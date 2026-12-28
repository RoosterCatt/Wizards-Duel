using ArcanaDuel.Art;
using Xunit;

namespace ArcanaDuel.Art.Tests;

/// <summary>The floor of a place of career mode is painted for every picture. With the processor busy it waited for helpers that did not get their turn, and walking fell from 60 to 19 pictures a second (2026-12-25).</summary>
public class WalkFloorTests
{
    private static uint Mix(uint a, uint b, uint t)
    {
        uint rb = ((a & 0xff00ff) * (256 - t) + (b & 0xff00ff) * t >> 8) & 0xff00ff, g = ((a & 0xff00) * (256 - t) + (b & 0xff00) * t >> 8) & 0xff00;
        return 0xff000000 | rb | g;
    }

    /// <summary>One point after the other, as it was painted before.</summary>
    private static uint[] Plain(uint[] colour, uint[] pencil, int wide, double at, double by, int fade, int end)
    {
        int length = colour.Length;
        var line = new uint[wide];
        at -= Math.Floor(at / length) * length;
        long u = (long)(at * 65536), d = (long)(by * 65536), all = (long)length << 16;
        for (int x = 0; x < wide; x++)
        {
            int i = (int)(u >> 16), j = i + 1 == length ? 0 : i + 1;
            uint t = (uint)(u >> 8) & 255;
            if (x < fade) line[x] = Mix(colour[i], colour[j], t);
            else if (x >= end) line[x] = Mix(pencil[i], pencil[j], t);
            else line[x] = Mix(Mix(colour[i], colour[j], t), Mix(pencil[i], pencil[j], t), (uint)((x - fade + 1) * 256L / (end - fade + 1)));
            if ((u += d) >= all) u -= all;
        }
        return line;
    }

    [Fact]
    public void ARowOfTheFloor_IsTheSamePointForPoint_AsPaintedOneByOne()
    {
        var dice = new Random(5);
        uint[] Row(int n) => Enumerable.Range(0, n).Select(_ => 0xff000000 | (uint)dice.Next(1 << 24)).ToArray();
        for (int n = 0; n < 1200; n++)
        {
            int length = WalkScene.FloorWide >> dice.Next(7), wide = n % 5 == 0 ? dice.Next(1, 40) : dice.Next(600, 2700);
            var (colour, pencil) = (Row(length), Row(length));
            double at = (dice.NextDouble() - .5) * 20000, by = n % 3 == 0 ? dice.NextDouble() * .3 + .01 : .5 + dice.NextDouble() * 1.5;
            int fade = dice.Next(4) switch { 0 => 0, 1 => wide, _ => dice.Next(wide + 1) }, end = Math.Min(wide, fade + dice.Next(3) * dice.Next(500));
            var line = new uint[wide];
            WalkScene.Row(line, colour, pencil, at, by, fade, end);
            Assert.Equal(Plain(colour, pencil, wide, at, by, fade, end), line);
        }
    }

    [Fact]
    public void TheFloor_WaitsForNoHelpers()
    {
        NewLook.Wait = true;
        WalkScene scene;
        try { scene = WalkScene.Of("fire")!; }
        finally { NewLook.Wait = false; }
        const int wide = 2562;
        var to = new byte[wide * WalkScene.FloorHigh * 4];
        var who = new System.Collections.Concurrent.ConcurrentDictionary<int, bool>();
        scene.Floor(to, wide, 1500, 1800, row => { who[Environment.CurrentManagedThreadId] = true; Thread.SpinWait(2000); return (row - 330) / 500; });
        Assert.Equal(new[] { Environment.CurrentManagedThreadId }, who.Keys);
        Assert.All(Enumerable.Range(0, wide * WalkScene.FloorHigh), i => { if (to[i * 4 + 3] != 255) Assert.Fail($"point {i} is not painted"); });
    }
}
