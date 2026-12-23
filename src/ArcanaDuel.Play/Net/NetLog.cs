using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ArcanaDuel.Play.Net;

/// <summary>[2026-12-22] What happened to the lines to other computers, for finding out why one was lost: how it ended, whether a game stood still, and whether this computer still reached its own router and
/// its internet provider while a line was quiet. Both sides write one. It has names of players and times, never an address. A game turns the file on (<see cref="WriteTo"/>); without it nothing is written and nobody is asked.</summary>
public sealed class NetLog
{
    /// <summary>The log of this game.</summary>
    public static NetLog Shared { get; } = new();

    /// <summary>What answered, in milliseconds; null = no answer.</summary>
    internal sealed record Health(int? Router, int? Provider);

    /// <summary>One line, as the log sees it. Its numbers are written by the threads of the line and read by the clock.</summary>
    internal sealed class Line
    {
        public string Name = "somebody";
        public string Way = "";
        public long Opened = Stopwatch.GetTimestamp(), Heard = Stopwatch.GetTimestamp();
        public long In, Out;
        public (string What, int Bytes) Biggest;
        public double LongestQuiet, Trip, WorstTrip;
        public bool IsQuiet;
        public double StoodToTell;                          // seconds this game stood still that the other side has not been told of
        public (double Seconds, long At) StoodThere;        // the other game, as it said
    }

    private readonly object _gate = new();                  // a leaf: nothing else is locked or called under it
    private readonly Queue<string> _last = new();
    private readonly List<Line> _lines = new();
    private string? _file;
    private int _maxBytes;
    private Thread? _clock;
    private (double Seconds, long At) _stoodHere;
    private Health? _before, _now;                          // when all was well, and the last look
    private long _lookedAt;
    private int _looking;

    internal TimeSpan QuietAfter { get; init; } = TimeSpan.FromSeconds(8);          // a side with nothing to say pings every 5 s
    internal TimeSpan SlowAfter { get; init; } = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StoodStill = TimeSpan.FromSeconds(3), Tick = TimeSpan.FromSeconds(1), Recent = TimeSpan.FromSeconds(40);
    /// <summary>Asks the router and the provider. Null = nobody is asked.</summary>
    internal Func<Health>? Probe { get; set; }

    /// <summary>The newest entries, oldest first.</summary>
    public IReadOnlyList<string> Last { get { lock (_gate) return _last.ToArray(); } }

    /// <summary>From now on it is also written to this file. A full file becomes <c>*.old.txt</c>, so there are never more than two.</summary>
    public void WriteTo(string file, string game, int maxBytes = 512 * 1024)
    {
        lock (_gate) (_file, _maxBytes) = (file, maxBytes);
        Write($"---- {game} started ----");
    }

    /// <summary>As <see cref="WriteTo"/>, and it also looks at the network of this computer while a line is open.</summary>
    public void TurnOn(string file, string game)
    {
        WriteTo(file, game);
        Probe = NetLook.Look;
        try { NetworkChange.NetworkAddressChanged += (_, _) => { lock (_gate) if (_lines.Count == 0) return; Write($"The network of this computer changed. {NetLook.Adapters()}"); }; }
        catch (Exception ex) when (ex is PlatformNotSupportedException or NetworkInformationException) { }
    }

    public void Write(string text)
    {
        string entry = $"{DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss.f", CultureInfo.InvariantCulture)} UTC  {text}";
        lock (_gate)
        {
            _last.Enqueue(entry);
            while (_last.Count > 300) _last.Dequeue();
            if (_file is null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                if (File.Exists(_file) && new FileInfo(_file).Length + entry.Length > _maxBytes) File.Move(_file, Path.ChangeExtension(_file, ".old.txt"), overwrite: true);
                File.AppendAllText(_file, entry + Environment.NewLine);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }       // a log never stops a game
        }
    }

    // ---- what a line tells ----

    internal void Opened(Line line)
    {
        bool first;
        lock (_gate)
        {
            _lines.Add(line);
            first = _lines.Count == 1;
            if (first) _before = _now = null;
            if (_clock is null)
            {
                _clock = new Thread(Clock) { IsBackground = true, Name = "WizardsDuel net log" };
                _clock.Start();
            }
        }
        Write($"A line was opened, over {line.Way}.");
        if (first) Look(whenWell: true);
    }

    internal void Heard(Line line)
    {
        double quiet;
        lock (_gate)
        {
            quiet = Stopwatch.GetElapsedTime(line.Heard).TotalSeconds;
            line.Heard = Stopwatch.GetTimestamp();
            line.LongestQuiet = Math.Max(line.LongestQuiet, quiet);
            if (!line.IsQuiet) return;
            line.IsQuiet = false;
        }
        Write($"{line.Name} is heard again after {S(quiet)} s.");
    }

    /// <summary>The other side measured a stand of its own game, or our ping came back.</summary>
    internal void Pinged(Line line, NetMessage.Ping ping)
    {
        if (ping.Echo != 0) lock (_gate) (line.Trip, line.WorstTrip) = (Stopwatch.GetElapsedTime(ping.Echo).TotalMilliseconds, Math.Max(line.WorstTrip, Stopwatch.GetElapsedTime(ping.Echo).TotalMilliseconds));
        if (ping.Stood <= 0) return;
        lock (_gate) line.StoodThere = (ping.Stood, Stopwatch.GetTimestamp());
        Write($"{line.Name}'s game stood still for {S(ping.Stood)} s.");
    }

    internal double StoodToTell(Line line)
    {
        lock (_gate)
        {
            double told = line.StoodToTell;
            line.StoodToTell = 0;
            return told;
        }
    }

    internal void Took(Line line, NetMessage message, TimeSpan time)
    {
        if (time >= SlowAfter) Write($"This game took {S(time.TotalSeconds)} s for a message of {line.Name} ({message.GetType().Name}).");
    }

    internal void Sent(Line line, NetMessage message, int bytes)
    {
        lock (_gate)
        {
            line.Out++;
            if (bytes > line.Biggest.Bytes) line.Biggest = (message.GetType().Name, bytes);
        }
    }

    /// <param name="wasLost">Nobody meant to end it.</param>
    internal void Closed(Line line, string why, bool wasLost)
    {
        string facts, likely = "";
        lock (_gate)
        {
            _lines.Remove(line);
            double quiet = Stopwatch.GetElapsedTime(line.Heard).TotalSeconds;
            facts = $"{line.Name}'s line ended{why} It was open {S(Stopwatch.GetElapsedTime(line.Opened).TotalSeconds)} s, last heard {S(quiet)} s ago, longest quiet {S(Math.Max(quiet, line.LongestQuiet))} s, "
                + $"there and back {S(line.Trip)} ms (worst {S(line.WorstTrip)} ms), {line.In} messages in, {line.Out} out. The biggest: {line.Biggest.What}, {Math.Round(line.Biggest.Bytes / 1024.0)} KB.";
            if (wasLost)
                likely = " Most likely: " + Likely(Lately(_stoodHere), Lately(line.StoodThere), _lookedAt != 0 && Stopwatch.GetElapsedTime(_lookedAt) < Recent && quiet > QuietAfter.TotalSeconds ? _now : null, _before)
                    + $". Other lines: {(_lines.Count == 0 ? "none" : string.Join(", ", _lines.Select(l => $"{l.Name} heard {S(Stopwatch.GetElapsedTime(l.Heard).TotalSeconds)} s ago")))}.";
        }
        Write(facts + likely);
    }

    private static double Lately((double Seconds, long At) stood) => stood.At != 0 && Stopwatch.GetElapsedTime(stood.At) < Recent ? stood.Seconds : 0;

    /// <summary>The most likely reason of a lost line, from what both games and the network of this computer said. <paramref name="before"/>: what answered when all was well; who never answers says nothing by it.</summary>
    internal static string Likely(double stoodHere, double stoodThere, Health? now, Health? before) =>
        stoodHere >= 5 ? $"This game stood still for {S(stoodHere)} s"
        : stoodThere >= 5 ? $"The game at the other end stood still for {S(stoodThere)} s"
        : now is null ? "Not known"
        : now.Provider is not null ? "Hamachi, or the internet at the other end: the internet here was fine"
        : now.Router is null && before?.Router is not null ? "The network at this computer (its router does not answer)"
        : before?.Provider is not null ? "The internet at this computer (the provider does not answer)"
        : "Not known (the internet provider never answers, so its silence says nothing)";

    // ---- the clock ----

    private void Clock()
    {
        while (true)
        {
            long at = Stopwatch.GetTimestamp();
            Thread.Sleep(Tick);
            lock (_gate)
                if (_lines.Count == 0) { _clock = null; return; }
            Beat(Stopwatch.GetElapsedTime(at));
        }
    }

    /// <summary>Once a second; <paramref name="since"/> is the time that really went by. Much more than a second: the whole game (or the computer) stood still.</summary>
    internal void Beat(TimeSpan since)
    {
        var said = new List<string>();
        bool look = false;
        lock (_gate)
        {
            if (since >= StoodStill)
            {
                _stoodHere = (since.TotalSeconds, Stopwatch.GetTimestamp());
                foreach (var l in _lines) l.StoodToTell = Math.Max(l.StoodToTell, since.TotalSeconds);
                said.Add($"This game stood still for {S(since.TotalSeconds)} s.");
            }
            foreach (var l in _lines)
            {
                var quiet = Stopwatch.GetElapsedTime(l.Heard);
                if (quiet < QuietAfter) continue;
                look = true;
                if (l.IsQuiet) continue;
                l.IsQuiet = true;
                var others = _lines.Where(o => o != l && Stopwatch.GetElapsedTime(o.Heard) < QuietAfter).Select(o => o.Name).ToArray();
                said.Add($"Nothing from {l.Name} for {S(quiet.TotalSeconds)} s. {(others.Length > 0 ? $"Still heard: {string.Join(", ", others)}." : _lines.Count > 1 ? "The other lines are quiet too." : "There is no other line.")}");
            }
        }
        foreach (string s in said) Write(s);
        if (look) Look(whenWell: false);
    }

    /// <summary>Asks the router and the provider on another thread, one look at a time and not more often than every 5 s.</summary>
    private void Look(bool whenWell)
    {
        if (Probe is not { } probe || Interlocked.Exchange(ref _looking, 1) == 1) return;
        lock (_gate)
            if (!whenWell && _lookedAt != 0 && _now is not null && Stopwatch.GetElapsedTime(_lookedAt) < TimeSpan.FromSeconds(5)) { _looking = 0; return; }
        new Thread(() =>
        {
            try
            {
                var found = probe();
                lock (_gate)
                {
                    if (whenWell) _before = found; else _now = found;
                    _lookedAt = Stopwatch.GetTimestamp();
                }
                static string Says(int? ms) => ms is { } t ? $"answers in {t} ms" : "no answer";
                Write($"{(whenWell ? "When all is well: own" : "Own")} router: {Says(found.Router)}. Internet provider: {Says(found.Provider)}.");
            }
            finally { Interlocked.Exchange(ref _looking, 0); }
        }) { IsBackground = true, Name = "WizardsDuel net look" }.Start();
    }

    private static string S(double number) => number.ToString(number < 10 ? "0.#" : "0", CultureInfo.InvariantCulture);

    /// <summary>Over what a line goes, without its address. Hamachi gives its computers addresses that begin with 25.</summary>
    internal static string WayOf(IPAddress? address)
    {
        if (address is null) return "an unknown way";
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return "this computer";
        if (address.AddressFamily != AddressFamily.InterNetwork) return "the internet";
        byte[] b = address.GetAddressBytes();
        return b[0] == 25 ? "Hamachi" : b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] is >= 16 and < 32 ? "the home network" : "the internet";
    }
}

/// <summary>Looks at the network of this computer. It asks its own router and the first computers of the internet provider, and nobody else.</summary>
internal static class NetLook
{
    /// <summary>An address that is kept free for examples (RFC 5737): nobody has it. A question to it that may only go a few steps ends at the provider, who says so.</summary>
    private static readonly IPAddress Nobody = IPAddress.Parse("192.0.2.1");
    private const int Patience = 1500;

    public static NetLog.Health Look()
    {
        int? router = Router() is { } own ? Ask(own, 64) : null;
        int?[] steps = { null, null, null };
        Parallel.For(0, steps.Length, i => steps[i] = Ask(Nobody, i + 2));
        return new(router, steps.Min());
    }

    private static int? Ask(IPAddress address, int steps)
    {
        try
        {
            using var ping = new Ping();
            var time = Stopwatch.StartNew();
            var answer = ping.Send(address, Patience, new byte[8], new PingOptions(steps, dontFragment: false));
            return answer.Status is IPStatus.Success or IPStatus.TtlExpired or IPStatus.TimeExceeded ? (int)time.ElapsedMilliseconds : null;
        }
        catch (Exception ex) when (ex is PingException or PlatformNotSupportedException or InvalidOperationException or SocketException) { return null; }
    }

    private static bool IsHamachi(NetworkInterface n) => (n.Name + n.Description).Contains("Hamachi", StringComparison.OrdinalIgnoreCase);

    private static IPAddress? Router()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback && !IsHamachi(n))
                .SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => g.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !a.Equals(IPAddress.Any));
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException) { return null; }
    }

    /// <summary>Which ways out are up, by kind.</summary>
    public static string Adapters()
    {
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(n => IsHamachi(n) ? "Hamachi" : n.NetworkInterfaceType.ToString()).Distinct().Order(StringComparer.Ordinal).ToArray();
            return $"Up now: {(up.Length == 0 ? "nothing" : string.Join(", ", up))}.";
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException) { return ""; }
    }
}
