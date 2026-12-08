using System.Runtime.InteropServices;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Sound;

/// <summary>
/// Plays what a <see cref="Mixer"/> mixes, through the oldest way Windows has (waveOut, part of Windows since ever, so there is no package to take).
/// Runs on a thread of its own with about 60 ms of sound ahead. The line is closed while nothing plays, and opened again when it breaks.
/// Without a sound card there is silence, never an error.
/// </summary>
internal sealed class Speaker : IDisposable
{
    private const int Buffers = 6, Frames = 441;        // 10 ms each

    public Mixer Mixer { get; } = new();

    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile bool _stop;

    public Speaker()
    {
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
            while (!_stop && !Mixer.Quiet)
                if (!PlayUntilQuiet())
                {
                    Mixer.Silence();        // nothing there to play it on
                    Thread.Sleep(500);
                }
        }
    }

    /// <summary>Opens the line, plays for as long as there is something and half a second more. False when there is no line.</summary>
    private bool PlayUntilQuiet()
    {
        var format = new WaveFormat { Tag = 1, Channels = 2, Rate = Clip.Rate, BytesPerSecond = Clip.Rate * 4, Align = 4, Bits = 16 };
        using var done = new AutoResetEvent(false);
        if (waveOutOpen(out IntPtr line, uint.MaxValue, ref format, done.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x00050000 /* tell by event */) != 0) return false;

        int size = Marshal.SizeOf<Header>(), bytes = Frames * 4;
        IntPtr memory = Marshal.AllocHGlobal((size + bytes) * Buffers);
        IntPtr HeaderAt(int i) => memory + i * size;
        IntPtr SoundAt(int i) => memory + Buffers * size + i * bytes;
        var piece = new short[Frames * 2];
        bool good = true;
        try
        {
            for (int i = 0; i < Buffers; i++)
            {
                Marshal.StructureToPtr(new Header { Data = SoundAt(i), Length = (uint)bytes }, HeaderAt(i), false);
                waveOutPrepareHeader(line, HeaderAt(i), (uint)size);
                good &= Send(i);
            }
            int quiet = 0;
            while (good && !_stop && quiet < 50)
            {
                if (!done.WaitOne(1000)) { good = false; break; }       // the headset was pulled out
                for (int i = 0; i < Buffers && good; i++)
                    if ((Flags(i) & 1) != 0) { good = Send(i); quiet = _any ? 0 : quiet + 1; }
            }
        }
        finally
        {
            waveOutReset(line);
            for (int i = 0; i < Buffers; i++) waveOutUnprepareHeader(line, HeaderAt(i), (uint)size);
            waveOutClose(line);
            Marshal.FreeHGlobal(memory);
        }
        return true;

        uint Flags(int i) => (uint)Marshal.ReadInt32(HeaderAt(i), (int)Marshal.OffsetOf<Header>(nameof(Header.Flags)));

        bool Send(int i)
        {
            _any = Mixer.Next(piece);
            Marshal.Copy(piece, 0, SoundAt(i), piece.Length);
            return waveOutWrite(line, HeaderAt(i), (uint)size) == 0;
        }
    }

    private bool _any;

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        _thread.Join(500);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    private struct WaveFormat { public ushort Tag, Channels; public int Rate, BytesPerSecond; public ushort Align, Bits, Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Header { public IntPtr Data; public uint Length, Recorded; public IntPtr User; public uint Flags, Loops; public IntPtr Next, Reserved; }

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr line, uint device, ref WaveFormat format, IntPtr callback, IntPtr instance, uint flags);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr line, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr line, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr line, IntPtr header, uint size);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr line);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr line);
}
