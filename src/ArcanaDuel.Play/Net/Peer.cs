using System.Collections.Concurrent;
using System.Net.Sockets;

namespace ArcanaDuel.Play.Net;

/// <summary>
/// One line to another computer. A reader thread hands over each message in order; a writer thread sends what is queued, so
/// <see cref="Send"/> never waits. The line is dead when nothing came for <see cref="SilenceLimit"/>; a side with nothing to say sends a
/// <see cref="NetMessage.Ping"/> every <see cref="PingEvery"/>.
/// </summary>
internal sealed class Peer : IDisposable
{
    public const int MaxLine = 128 * 1024;          // the start of a duel of eight with the largest decks is about 40 KB
    private const int MaxQueued = 4096;
    internal static TimeSpan SilenceLimit { get; set; } = TimeSpan.FromSeconds(20);
    internal static TimeSpan PingEvery { get; set; } = TimeSpan.FromSeconds(5);

    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly Action<Peer, NetMessage> _onMessage;
    private readonly Action<Peer> _onClosed;
    private readonly BlockingCollection<NetMessage> _out = new(MaxQueued);
    private readonly Thread _reader, _writer;

    /// <param name="client">A connected one. The line owns it from now on.</param>
    /// <param name="onMessage">On the reader thread, one at a time, in order. Never called for a ping.</param>
    /// <param name="onClosed">On the reader thread, once, after the last message.</param>
    public Peer(TcpClient client, Action<Peer, NetMessage> onMessage, Action<Peer> onClosed)
    {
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

    public void Open() { _writer.Start(); _reader.Start(); }

    /// <summary>Queues a message. Does nothing on a closed line; a line that takes nothing any more is cut.</summary>
    public void Send(NetMessage message)
    {
        try { if (!_out.TryAdd(message)) Cut(); }
        catch (InvalidOperationException) { /* closed */ }
    }

    /// <summary>Sends what is queued, then closes the line.</summary>
    public void Dispose()
    {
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
            while (!_out.IsCompleted)
            {
                if (!_out.TryTake(out var message, PingEvery))
                {
                    if (_out.IsCompleted) break;
                    message = new NetMessage.Ping();
                }
                _stream.Write(message.ToLine());
            }
            // A finished queue closes the sending half: the other side reads everything and then sees the end.
            _client.Client.Shutdown(SocketShutdown.Send);
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException or NullReferenceException)
        {
            Cut();      // the reader ends too, and reports it. (A closed TcpClient has no Client any more.)
        }
    }

    private void Read()
    {
        try
        {
            var buffer = new byte[MaxLine];
            int filled = 0;
            while (true)
            {
                int got = _stream.Read(buffer, filled, buffer.Length - filled);
                if (got == 0) break;
                int scan = filled, start = 0;
                filled += got;
                for (int i = scan; i < filled; i++)
                {
                    if (buffer[i] != (byte)'\n') continue;
                    if (NetMessage.Parse(buffer.AsSpan(start, i - start)) is not { } message) return;   // not our language: hang up
                    if (message is not NetMessage.Ping) _onMessage(this, message);
                    start = i + 1;
                }
                if (start > 0)
                {
                    Buffer.BlockCopy(buffer, start, buffer, 0, filled - start);
                    filled -= start;
                }
                if (filled == buffer.Length) return;   // a line longer than any of ours
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException) { }
        finally
        {
            _out.CompleteAdding();
            _onClosed(this);
            if (_writer.IsAlive) _writer.Join(TimeSpan.FromSeconds(1));   // an answer that is still queued (a refusal) goes out
            Cut();
        }
    }
}
