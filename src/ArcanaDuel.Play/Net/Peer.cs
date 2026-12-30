using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;

namespace ArcanaDuel.Play.Net;

/// <summary>
/// One line to another computer. A reader thread hands over each message in order; a writer thread sends what is queued, so
/// <see cref="Send"/> never waits. The line is dead when nothing came for <see cref="SilenceLimit"/>; a side with nothing to say sends a
/// <see cref="NetMessage.Ping"/> every <see cref="PingEvery"/>.
/// </summary>
internal sealed class Peer : IDisposable
{
    public const int MaxLine = 512 * 1024;          // the start of a duel of eight with the largest decks is about 40 KB, a saved run about 11 KB for each player (measured); a longer line cuts the connection
    private const int MaxQueued = 4096;
    internal static TimeSpan SilenceLimit { get; set; } = TimeSpan.FromSeconds(20);
    internal static TimeSpan PingEvery { get; set; } = TimeSpan.FromSeconds(5);

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly Action<Peer, NetMessage> _onMessage;
    private readonly Action<Peer> _onClosed;
    private readonly BlockingCollection<NetMessage> _out = new(MaxQueued);
    private readonly Thread _reader, _writer;
    private readonly NetLog _log;
    private readonly NetLog.Line _line = new();
    private string? _why;                           // how it ended, for the log: the first reason is the reason
    private bool _wasLost;
    private long _heard = Stopwatch.GetTimestamp();

    /// <param name="client">A connected one. The line owns it from now on.</param>
    /// <param name="onMessage">On the reader thread, one at a time, in order. Never called for a ping.</param>
    /// <param name="onClosed">On the reader thread, once, after the last message.</param>
    /// <param name="log">Hears what happens to the line; the log of this game when there is none.</param>
    public Peer(TcpClient client, Action<Peer, NetMessage> onMessage, Action<Peer> onClosed, NetLog? log = null)
    {
        _log = log ?? NetLog.Shared;
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        _stream.ReadTimeout = (int)SilenceLimit.TotalMilliseconds;
        _stream.WriteTimeout = (int)SilenceLimit.TotalMilliseconds;
        _onMessage = onMessage;
        _onClosed = onClosed;
        _reader = new Thread(Read) { IsBackground = true, Name = "WizardsDuel net in" };
        _writer = new Thread(Write) { IsBackground = true, Name = "WizardsDuel net out" };
    }

    /// <summary>Who is at the other end, for the log.</summary>
    public string Name { set => _line.Name = value; }

    /// <summary>How long nothing came.</summary>
    public TimeSpan Quiet => Stopwatch.GetElapsedTime(Volatile.Read(ref _heard));

    public void Open()
    {
        try { _line.Way = NetLog.WayOf((_client.Client.RemoteEndPoint as System.Net.IPEndPoint)?.Address); }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException or NullReferenceException) { }
        _log.Opened(_line);
        _writer.Start();
        _reader.Start();
    }

    private void Ends(string why, bool wasLost)
    {
        if (Interlocked.CompareExchange(ref _why, why, null) is null) _wasLost = wasLost;
    }

    /// <summary>Queues a message. Does nothing on a closed line; a line that takes nothing any more is cut.</summary>
    public void Send(NetMessage message)
    {
        try
        {
            if (_out.TryAdd(message)) return;
            Ends($" here: {MaxQueued} messages waited to be sent.", wasLost: true);
            Cut();
        }
        catch (InvalidOperationException) { /* closed */ }
    }

    internal void CutForTest() => Cut();

    /// <summary>Sends what is queued, then closes the line.</summary>
    public void Dispose()
    {
        Ends(": closed here.", wasLost: false);
        _out.CompleteAdding();
        if (_writer.IsAlive && Thread.CurrentThread != _writer) _writer.Join(TimeSpan.FromSeconds(1));
        // Wait a moment for the other side to read the end and hang up; cutting at once can throw away what it has not read yet.
        if (_reader.IsAlive && Thread.CurrentThread != _reader) _reader.Join(TimeSpan.FromMilliseconds(300));
        Cut();
    }

    private void Cut()
    {
        try { _client.Close(); } catch (SocketException) { }
    }

    private void Write()
    {
        try
        {
            long pinged = Stopwatch.GetTimestamp();
            while (!_out.IsCompleted)
            {
                // A ping goes out every so often, also between other messages: it measures the way there and back, and tells the other side when this game stood still.
                var left = PingEvery - Stopwatch.GetElapsedTime(pinged);
                if (!_out.TryTake(out var message, left > TimeSpan.Zero ? left : TimeSpan.Zero))
                {
                    if (_out.IsCompleted) break;
                    pinged = Stopwatch.GetTimestamp();
                    message = new NetMessage.Ping { At = pinged, Stood = _log.StoodToTell(_line) };
                }
                byte[] line = message.ToLine();
                _stream.Write(line);
                _log.Sent(_line, message, line.Length);
            }
            // A finished queue closes the sending half: the other side reads everything and then sees the end.
            _client.Client.Shutdown(SocketShutdown.Send);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException or NullReferenceException)
        {
            Ends($": it could not be sent to any more ({Code(ex)}).", wasLost: true);
            Cut();      // the reader ends too, and reports it. (A closed TcpClient has no Client any more.)
        }
    }

    private static string Code(Exception ex) => ex is SocketException s ? s.SocketErrorCode.ToString() : ex.InnerException is { } inner ? Code(inner) : ex.GetType().Name;

    private void Read()
    {
        try
        {
            var buffer = new byte[MaxLine];
            int filled = 0;
            while (true)
            {
                int got = _stream.Read(buffer, filled, buffer.Length - filled);
                if (got == 0)
                {
                    Ends(": the other side closed it.", wasLost: true);
                    break;
                }
                _log.Heard(_line);
                Volatile.Write(ref _heard, Stopwatch.GetTimestamp());
                int scan = filled, start = 0;
                filled += got;
                for (int i = scan; i < filled; i++)
                {
                    if (buffer[i] != (byte)'\n') continue;
                    if (NetMessage.Parse(buffer.AsSpan(start, i - start)) is not { } message)
                    {
                        Ends($" here: a message of {i - start} bytes could not be read.", wasLost: true);
                        return;         // not our language: hang up
                    }
                    if (message is NetMessage.Ping ping)
                    {
                        _log.Pinged(_line, ping);
                        if (ping.At != 0) Send(new NetMessage.Ping { Echo = ping.At });
                    }
                    else
                    {
                        _line.In++;
                        if (message is NetMessage.Bye) Ends(": they left.", wasLost: false);
                        long began = Stopwatch.GetTimestamp();
                        _onMessage(this, message);
                        _log.Took(_line, message, Stopwatch.GetElapsedTime(began));
                    }
                    start = i + 1;
                }
                if (start > 0)
                {
                    Buffer.BlockCopy(buffer, start, buffer, 0, filled - start);
                    filled -= start;
                }
                if (filled == buffer.Length)            // a line longer than any of ours
                {
                    Ends($" here: a message was longer than {MaxLine / 1024} KB.", wasLost: true);
                    return;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            string code = Code(ex);
            Ends(code == nameof(SocketError.TimedOut) ? $": nothing came for {SilenceLimit.TotalSeconds:0} s." : $": it was cut on the way or at the other side ({code}).", wasLost: true);
        }
        finally
        {
            _log.Closed(_line, _why ?? ": no reason is known.", _wasLost);
            _out.CompleteAdding();
            _onClosed(this);
            if (_writer.IsAlive) _writer.Join(TimeSpan.FromSeconds(1));   // an answer that is still queued (a refusal) goes out
            Cut();
        }
    }
}
