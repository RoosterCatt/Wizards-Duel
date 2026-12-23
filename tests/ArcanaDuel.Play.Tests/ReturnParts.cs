using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.7] What the tests of a return share: a line that is really cut, a line that goes silent, and the whole state of a session as text.</summary>
internal static class ReturnParts
{
    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    /// <summary>Cuts the line as a pulled plug does: no goodbye.</summary>
    public static void Cut(Lobby guest)
    {
        var line = typeof(GuestLobby).GetField("_line", Inside)!.GetValue(guest)!;
        line.GetType().GetMethod("Cut", Inside)!.Invoke(line, null);
    }

    /// <summary>Everything the session of the run holds, every private field, whatever it is called: a field that a return forgets shows as a difference. The card pack is the same for all and left out; spells go by their id.</summary>
    public static string All(Lobby l)
    {
        var sb = new StringBuilder();
        lock (typeof(Lobby).GetField("Gate", Inside)!.GetValue(l)!) Write(sb, (object?)l.RogueState ?? l.ContestState, 0);
        return sb.ToString();
    }

    private static void Write(StringBuilder sb, object? o, int depth)
    {
        if (depth > 12) throw new InvalidOperationException("Too deep.");
        switch (o)
        {
            case null: sb.Append('-'); return;
            case string or Enum or bool or DateTime: sb.Append(o); return;
            case IFormattable f when o.GetType().IsPrimitive || o is decimal: sb.Append(f.ToString(null, System.Globalization.CultureInfo.InvariantCulture)); return;
            case Spell s: sb.Append(s.Id); return;
            case ArcanaDuel.Content.ContentPack: return;
        }
        if (o is IEnumerable many)
        {
            var parts = new List<string>();
            foreach (var x in many) { var one = new StringBuilder(); Write(one, x, depth + 1); parts.Add(one.ToString()); }
            bool noOrder = o is IDictionary || o.GetType().GetInterfaces().Any(i => i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(ISet<>) || i.GetGenericTypeDefinition() == typeof(IDictionary<,>)));
            if (noOrder) parts.Sort(StringComparer.Ordinal);
            sb.Append('[').AppendJoin(' ', parts).Append(']');
            return;
        }
        sb.Append('{');
        foreach (var f in o!.GetType().GetFields(Inside).OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            sb.Append('\n').Append(' ', depth).Append(f.Name.Replace("k__BackingField", "")).Append('=');
            Write(sb, f.GetValue(o), depth + 1);
        }
        sb.Append('}');
    }

    /// <summary>The first line in which two states differ, for a message that helps.</summary>
    public static string Differs(IReadOnlyList<string> all)
    {
        var first = all[0].Split('\n');
        foreach (var (other, i) in all.Select((a, i) => (a.Split('\n'), i)))
            for (int n = 0; n < Math.Max(first.Length, other.Length); n++)
            {
                string a = n < first.Length ? first[n] : "", b = n < other.Length ? other[n] : "";
                if (a != b) return $"computer {i}: {string.Concat(a.Take(300))} <> {string.Concat(b.Take(300))}";
            }
        return "nothing differs";
    }
}

/// <summary>A line through this computer that can go silent without anybody hanging up, and that keeps what the host said.</summary>
internal sealed class SilentLine : IDisposable
{
    private readonly TcpListener _door = new(IPAddress.Loopback, 0);
    private readonly List<TcpClient> _ends = new();
    private readonly MemoryStream _fromHost = new();
    private volatile bool _silent, _deaf;
    public int Port { get; }

    public SilentLine(int hostPort)
    {
        _door.Start();
        Port = ((IPEndPoint)_door.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            var guest = await _door.AcceptTcpClientAsync();
            var host = new TcpClient();
            await host.ConnectAsync(IPAddress.Loopback, hostPort);
            lock (_ends) { _ends.Add(guest); _ends.Add(host); }
            _ = Pass(guest, host, keep: false);
            _ = Pass(host, guest, keep: true);
        });
    }

    public void GoSilent() => _silent = true;

    /// <summary>What the guest says still comes to the host, and nothing comes back.</summary>
    public void HostGoesSilent() => _deaf = true;

    public string FromHost { get { lock (_fromHost) return Encoding.UTF8.GetString(_fromHost.ToArray()); } }

    private async Task Pass(TcpClient from, TcpClient to, bool keep)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (true)
            {
                int got = await from.GetStream().ReadAsync(buffer);
                if (got == 0) break;
                if (_silent || _deaf && keep) continue;
                if (keep) lock (_fromHost) _fromHost.Write(buffer, 0, got);
                await to.GetStream().WriteAsync(buffer.AsMemory(0, got));
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or SocketException) { }
        if (!_silent) to.Close();
    }

    public void Dispose()
    {
        _door.Stop();
        lock (_ends) foreach (var e in _ends) e.Close();
    }
}
