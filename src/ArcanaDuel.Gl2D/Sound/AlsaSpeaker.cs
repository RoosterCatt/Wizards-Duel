using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Sound;

/// <summary>
/// Our own binding to the few ALSA calls that play sound on Linux (libasound.so.2, no package). The numbers are the ones of
/// alsa/pcm.h and of Linux's errno, pinned in <c>AlsaConstantTests</c> because there is no Linux here to try them on.
/// </summary>
internal static partial class AlsaNative
{
    public const string Lib = "libasound.so.2";

    /// <summary>snd_pcm_stream_t: SND_PCM_STREAM_PLAYBACK. (CAPTURE is 1.)</summary>
    public const int SND_PCM_STREAM_PLAYBACK = 0;

    /// <summary>snd_pcm_format_t: SND_PCM_FORMAT_S16_LE, signed 16 bit, little endian whatever the machine.</summary>
    public const int SND_PCM_FORMAT_S16_LE = 2;

    /// <summary>snd_pcm_access_t: SND_PCM_ACCESS_RW_INTERLEAVED, left and right by turns, written with snd_pcm_writei.</summary>
    public const int SND_PCM_ACCESS_RW_INTERLEAVED = 3;

    /// <summary>The mode of snd_pcm_open: 0 = blocking (the write waits for room, which is what paces the thread).</summary>
    public const int OpenBlocking = 0;

    // Linux errno (x86 and ARM; snd_pcm_writei and snd_pcm_recover return them negated).
    public const int EINTR = 4, EAGAIN = 11, ENODEV = 19, EPIPE = 32, ESTRPIPE = 86;

    // snd_pcm_t* is a pointer (nint). snd_pcm_sframes_t is a C long and snd_pcm_uframes_t an unsigned long: nint / nuint have their size.
    [LibraryImport(Lib, StringMarshalling = StringMarshalling.Utf8)]
    public static partial int snd_pcm_open(out nint pcm, string name, int stream, int mode);

    [LibraryImport(Lib)]
    public static partial int snd_pcm_set_params(nint pcm, int format, int access, uint channels, uint rate, int softResample, uint latencyMicroseconds);

    [LibraryImport(Lib)]
    public static partial nint snd_pcm_writei(nint pcm, in byte buffer, nuint frames);

    [LibraryImport(Lib)]
    public static partial int snd_pcm_recover(nint pcm, int err, int silent);

    [LibraryImport(Lib)]
    public static partial int snd_pcm_drain(nint pcm);

    [LibraryImport(Lib)]
    public static partial int snd_pcm_drop(nint pcm);

    [LibraryImport(Lib)]
    public static partial int snd_pcm_close(nint pcm);
}

/// <summary>A line to play on. The speaker's loop talks to this, so the loop can be tried here with a pretend one (no device needed).</summary>
internal interface IPcmOut : IDisposable
{
    /// <summary>Writes up to <paramref name="frames"/> frames (4 bytes each: left, right, S16 little endian). Returns the frames taken (maybe fewer), or a negative errno.</summary>
    int Write(ReadOnlySpan<byte> interleaved, int frames);

    /// <summary>Tries to get the line going again after the error <see cref="Write"/> gave (an underrun, a suspend). False = it is lost.</summary>
    bool Recover(int error);

    /// <summary>Waits until what was written has been heard.</summary>
    void Drain();
}

/// <summary>The outcome of opening a line: the line, or why not. <c>Permanent</c> = there is no point in asking again (no libasound).</summary>
internal readonly record struct PcmOpen(IPcmOut? Pcm, string? Problem = null, bool Permanent = false);

/// <summary>The real line: ALSA's "default" device, S16_LE, 44100 Hz, 2 channels, interleaved.</summary>
internal sealed class AlsaPcm : IPcmOut
{
    public const string Device = "default";
    public const int Channels = 2, BytesPerFrame = 4;

    /// <summary>What ALSA is asked to hold ahead (the same 60 ms the waveOut speaker keeps).</summary>
    public const uint LatencyMicroseconds = 60_000;

    private nint _pcm;

    private AlsaPcm(nint pcm) => _pcm = pcm;

    /// <summary>Never throws: no libasound, no device or a refusal come back as a <see cref="PcmOpen"/> without a line.</summary>
    public static PcmOpen TryOpen()
    {
        try
        {
            int err = AlsaNative.snd_pcm_open(out nint pcm, Device, AlsaNative.SND_PCM_STREAM_PLAYBACK, AlsaNative.OpenBlocking);
            if (err < 0) return new PcmOpen(null, $"snd_pcm_open(\"{Device}\") failed with {err}");
            err = AlsaNative.snd_pcm_set_params(pcm, AlsaNative.SND_PCM_FORMAT_S16_LE, AlsaNative.SND_PCM_ACCESS_RW_INTERLEAVED,
                Channels, Clip.Rate, 1 /* let ALSA resample if the card wants another rate */, LatencyMicroseconds);
            if (err < 0)
            {
                AlsaNative.snd_pcm_close(pcm);
                return new PcmOpen(null, $"snd_pcm_set_params failed with {err}");
            }
            return new PcmOpen(new AlsaPcm(pcm));
        }
        catch (Exception e)     // DllNotFoundException when libasound.so.2 is not there (and any other surprise): never ask again
        {
            return new PcmOpen(null, $"{AlsaNative.Lib} can not be used ({e.GetType().Name}: {e.Message})", Permanent: true);
        }
    }

    public int Write(ReadOnlySpan<byte> interleaved, int frames)
    {
        if (_pcm == 0) return -AlsaNative.ENODEV;
        if (frames < 0 || interleaved.Length < frames * BytesPerFrame) throw new ArgumentException("fewer bytes than frames", nameof(interleaved));
        if (frames == 0) return 0;
        return (int)AlsaNative.snd_pcm_writei(_pcm, in MemoryMarshal.GetReference(interleaved), (nuint)frames);
    }

    public bool Recover(int error) => _pcm != 0 && AlsaNative.snd_pcm_recover(_pcm, error, 1 /* quiet */) == 0;

    public void Drain()
    {
        if (_pcm != 0) AlsaNative.snd_pcm_drain(_pcm);
    }

    public void Dispose()
    {
        if (_pcm == 0) return;
        nint pcm = _pcm;
        _pcm = 0;
        AlsaNative.snd_pcm_drop(pcm);
        AlsaNative.snd_pcm_close(pcm);
    }
}

/// <summary>
/// Plays what a <see cref="Mixer"/> mixes through ALSA: the sibling of the waveOut <c>Speaker</c> (same members, same loop). A thread of its own writes
/// pieces of 10 ms (441 frames, S16 little endian, left and right by turns); the line is closed while nothing plays and opened again when it breaks.
/// Without libasound or a sound card there is silence and one line in the log, never an error.
/// </summary>
internal sealed class AlsaSpeaker : IDisposable
{
    public const int Frames = 441;              // 10 ms each
    public const int QuietPieces = 50;          // half a second of nothing, then the line is closed

    /// <summary>How many tries in a row without a frame going through before the line counts as lost.</summary>
    private const int MostStuck = 8;

    public Mixer Mixer { get; } = new();

    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread? _thread;
    private readonly Func<PcmOpen> _open;
    private readonly Action<string> _log;
    private volatile bool _stop, _dead;
    private int _logged;

    public AlsaSpeaker(Action<string>? log = null) : this(AlsaPcm.TryOpen, log, startThread: true) { }

    /// <summary>For tests: a pretend line, and a thread only when asked.</summary>
    internal AlsaSpeaker(Func<PcmOpen> open, Action<string>? log, bool startThread)
    {
        _open = open;
        _log = log ?? Console.Error.WriteLine;
        if (!startThread) return;
        _thread = new Thread(Run) { IsBackground = true, Name = "Speaker", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    public void Play(Clip clip, double gain, double pan, double after, object? tag)
    {
        Mixer.Play(clip, gain, pan, after, tag);
        _wake.Set();
    }

    public void StartMusic(short[] loop, double volume)
    {
        Mixer.SetMusic(loop);
        SetMusicVolume(volume);
    }

    public void SetMusicVolume(double volume)
    {
        Mixer.MusicVolume = volume;
        _wake.Set();
    }

    private void Run()
    {
        while (!_stop)
        {
            _wake.WaitOne();
            while (!_stop && !_dead && !Mixer.Quiet)
                if (!Session())
                {
                    Mixer.Silence();        // nothing there to play it on
                    if (!_dead) Thread.Sleep(500);
                }
            if (_dead) Mixer.Silence();
        }
    }

    /// <summary>Opens the line and plays for as long as there is something and half a second more. False when there is no line or it broke. Never throws.</summary>
    internal bool Session()
    {
        PcmOpen opened;
        try { opened = _open(); }
        catch (Exception e) { opened = new PcmOpen(null, e.Message, Permanent: true); }

        if (opened.Pcm is not { } pcm)
        {
            if (opened.Permanent) _dead = true;
            Fail(opened.Problem ?? "no sound line");
            return false;
        }
        try
        {
            using (pcm)
            {
                if (PlayUntilQuiet(pcm)) return true;
            }
            Fail("the sound line broke");
        }
        catch (Exception e)
        {
            Fail($"{e.GetType().Name}: {e.Message}");
        }
        return false;
    }

    /// <summary>Plays on an open line. False = the line is lost.</summary>
    internal bool PlayUntilQuiet(IPcmOut pcm)
    {
        var piece = new short[Frames * 2];
        var bytes = new byte[Frames * AlsaPcm.BytesPerFrame];
        int quiet = 0;
        while (!_stop && quiet < QuietPieces)
        {
            bool any = Mixer.Next(piece);
            Pack(piece, bytes);
            if (!WriteAll(pcm, bytes, Frames)) return false;
            quiet = any ? 0 : quiet + 1;
        }
        if (!_stop) pcm.Drain();
        return true;
    }

    /// <summary>Left and right by turns, each sample two bytes little endian (S16_LE), whatever the machine's own order.</summary>
    internal static void Pack(ReadOnlySpan<short> samples, Span<byte> bytes)
    {
        if (bytes.Length < samples.Length * 2) throw new ArgumentException("too few bytes", nameof(bytes));
        for (int i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes[(2 * i)..], samples[i]);
    }

    /// <summary>Gives all the frames to the line: takes a short write on, tries again after an underrun, gives up when nothing goes through.</summary>
    private static bool WriteAll(IPcmOut pcm, byte[] bytes, int frames)
    {
        int done = 0, stuck = 0;
        while (done < frames)
        {
            int n = pcm.Write(bytes.AsSpan(done * AlsaPcm.BytesPerFrame), frames - done);
            if (n > 0) { done += n; stuck = 0; continue; }
            if (++stuck > MostStuck) return false;
            if (n == 0 || n == -AlsaNative.EAGAIN) { Thread.Sleep(2); continue; }
            if (!pcm.Recover(n)) return false;      // an underrun (-EPIPE) or a suspend: the line is going again, write the rest
        }
        return true;
    }

    private void Fail(string why)
    {
        if (Interlocked.Exchange(ref _logged, 1) == 0) _log($"Sound is off: {why}.");
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        _thread?.Join(500);
    }
}
