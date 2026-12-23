using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>[2026-12-22] The log of the lines between the computers: when one is lost it says how, and whether the internet here, Hamachi or a game that stood still was the reason.</summary>
[Collection(Alone.Name)]
public sealed class NetLogTests : IDisposable
{
    private readonly List<IDisposable> _open = new();
    private readonly TimeSpan _silence = Peer.SilenceLimit, _ping = Peer.PingEvery;

    public void Dispose()
    {
        (Peer.SilenceLimit, Peer.PingEvery) = (_silence, _ping);
        foreach (var o in Enumerable.Reverse(_open)) o.Dispose();
    }

    private static void Until(Func<bool> done, NetLog log, double seconds = 10)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, "The log: " + string.Join("\n", log.Last)); Thread.Sleep(5); }
    }

    private static void Says(NetLog log, string words) => Until(() => log.Last.Any(l => l.Contains(words)), log);

    private (TcpClient Here, TcpClient There) Pair()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var there = new TcpClient();
        there.Connect((IPEndPoint)listener.LocalEndpoint);
        var here = listener.AcceptTcpClient();
        listener.Stop();
        _open.Add(there);
        _open.Add(here);
        return (here, there);
    }

    private Peer Line(TcpClient client, NetLog log, string name = "Ben", Action<NetMessage>? on = null)
    {
        var peer = new Peer(client, (_, m) => on?.Invoke(m), _ => { }, log) { Name = name };
        _open.Add(peer);
        peer.Open();
        return peer;
    }

    [Fact]
    public void It_says_that_the_other_side_closed_the_line()
    {
        var log = new NetLog();
        var (here, there) = Pair();
        Line(here, log);
        Says(log, "opened");
        there.Close();
        Says(log, "Ben's line ended: the other side closed it.");
        Assert.DoesNotContain(log.Last, l => l.Contains("127.0.0.1"));           // it is sent to others to read: no addresses
    }

    [Fact]
    public void It_says_that_the_line_was_cut()
    {
        var log = new NetLog();
        var (here, there) = Pair();
        Line(here, log);
        there.Client.Close(0);          // no goodbye
        Says(log, "Ben's line ended: it was cut on the way or at the other side");
    }

    [Fact]
    public void It_says_that_nothing_came_any_more()
    {
        Peer.SilenceLimit = TimeSpan.FromSeconds(1);
        var log = new NetLog();
        Line(Pair().Here, log);
        Says(log, "Ben's line ended: nothing came for 1 s.");
    }

    [Fact]
    public void It_says_that_a_message_could_not_be_read_or_was_too_long()
    {
        var log = new NetLog();
        var (here, there) = Pair();
        Line(here, log);
        there.GetStream().Write(Encoding.UTF8.GetBytes("hello\n"));
        Says(log, "Ben's line ended here: a message of 5 bytes could not be read.");

        (here, there) = Pair();
        Line(here, log, "Cy");
        try { there.GetStream().Write(new byte[Peer.MaxLine + 1]); } catch (IOException) { }
        Says(log, $"Cy's line ended here: a message was longer than {Peer.MaxLine / 1024} KB.");
    }

    [Fact]
    public void It_says_that_the_line_was_closed_here_and_what_went_over_it()
    {
        var log = new NetLog();
        var (here, there) = Pair();
        var got = new List<NetMessage>();
        var a = Line(here, log);
        Line(there, new NetLog(), on: m => { lock (got) got.Add(m); });
        a.Send(new NetMessage.Refused(new string('x', 5000)));
        Until(() => { lock (got) return got.Count == 1; }, log);
        a.Dispose();
        Says(log, "Ben's line ended: closed here.");
        Says(log, "The biggest: Refused, 5 KB");
    }

    /// <summary>A game that stood still says so itself, and tells the other side, so that one of the two logs is enough.</summary>
    [Fact]
    public void Both_logs_know_that_a_game_stood_still()
    {
        Peer.PingEvery = TimeSpan.FromMilliseconds(50);
        NetLog here = new(), there = new();
        var (a, b) = Pair();
        Line(a, here, "Ben");
        Line(b, there, "Hosty");
        here.Beat(TimeSpan.FromSeconds(1));
        here.Beat(TimeSpan.FromSeconds(8));
        Says(here, "This game stood still for 8 s.");
        Says(there, "Hosty's game stood still for 8 s.");
        Assert.DoesNotContain(here.Last, l => l.Contains("for 1 s"));            // CONTROL: a short wait is none
        Assert.DoesNotContain(here.Last, l => l.Contains("Ben's game"));
    }

    [Fact]
    public void It_says_that_a_message_kept_the_line_waiting()
    {
        var log = new NetLog { SlowAfter = TimeSpan.FromMilliseconds(100) };
        var (here, there) = Pair();
        Line(here, log, on: _ => Thread.Sleep(300));
        Line(there, new NetLog()).Send(new NetMessage.Bye());
        Says(log, "This game took 0.3 s for a message of Ben (Bye).");
    }

    /// <summary>A line goes quiet: the log says who else is heard, and whether this computer still reaches its own router and its internet provider.</summary>
    [Fact]
    public void It_looks_around_while_a_line_is_quiet()
    {
        Peer.PingEvery = TimeSpan.FromMilliseconds(50);
        var log = new NetLog { QuietAfter = TimeSpan.FromMilliseconds(400), Probe = () => new NetLog.Health(2, null) };
        var (here, there) = Pair();
        Line(here, log);
        var (cys, cy) = Pair();
        Line(cys, log, "Cy");
        Line(cy, new NetLog());
        Until(() => { log.Beat(TimeSpan.FromMilliseconds(50)); return log.Last.Any(l => l.Contains("Nothing from Ben for")); }, log);
        Assert.Contains(log.Last, l => l.Contains("Nothing from Ben for") && l.Contains("Still heard: Cy."));
        Says(log, "Own router: answers in 2 ms. Internet provider: no answer.");
        there.GetStream().Write(new NetMessage.Ping().ToLine());
        Says(log, "Ben is heard again after");
        Assert.DoesNotContain(log.Last, l => l.Contains("Nothing from Cy"));
    }

    [Theory]
    [InlineData(9.0, 0.0, 2, 9, "This game stood still")]
    [InlineData(0.0, 9.0, 2, 9, "The game at the other end stood still")]
    [InlineData(0.0, 0.0, null, null, "The network at this computer (its router does not answer)")]
    [InlineData(0.0, 0.0, 2, null, "The internet at this computer (the provider does not answer)")]
    [InlineData(0.0, 0.0, 2, 9, "Hamachi, or the internet at the other end: the internet here was fine")]
    public void What_it_was_most_likely(double stoodHere, double stoodThere, int? router, int? provider, string words) =>
        Assert.StartsWith(words, NetLog.Likely(stoodHere, stoodThere, new NetLog.Health(router, provider), before: new NetLog.Health(1, 8)));

    /// <summary>Some routers and providers never answer: then their silence says nothing.</summary>
    [Fact]
    public void Who_never_answered_is_not_blamed()
    {
        Assert.StartsWith("Not known", NetLog.Likely(0, 0, new(null, null), before: new(null, null)));
        Assert.StartsWith("Not known", NetLog.Likely(0, 0, new(2, null), before: new(1, null)));
        Assert.StartsWith("Not known", NetLog.Likely(0, 0, null, before: new(1, 8)));
    }

    [Theory]
    [InlineData("25.1.2.3", "Hamachi")]
    [InlineData("192.168.1.7", "the home network")]
    [InlineData("10.0.0.2", "the home network")]
    [InlineData("172.20.0.2", "the home network")]
    [InlineData("127.0.0.1", "this computer")]
    [InlineData("::ffff:25.1.2.3", "Hamachi")]
    [InlineData("88.1.2.3", "the internet")]
    public void Over_what_a_line_goes(string address, string way) => Assert.Equal(way, NetLog.WayOf(IPAddress.Parse(address)));

    [Fact]
    public void The_file_does_not_grow_for_ever()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wd-netlog-" + Guid.NewGuid().ToString("N")), file = Path.Combine(folder, "connection-log.txt");
        try
        {
            var log = new NetLog();
            log.WriteTo(file, "Test 1", maxBytes: 2000);
            for (int i = 0; i < 100; i++) log.Write($"line {i} " + new string('x', 50));
            Assert.True(new FileInfo(file).Length <= 2100);
            Assert.EndsWith("line 99 " + new string('x', 50), File.ReadAllLines(file)[^1]);
            Assert.Equal(new[] { "connection-log.old.txt", "connection-log.txt" }, Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }
}
