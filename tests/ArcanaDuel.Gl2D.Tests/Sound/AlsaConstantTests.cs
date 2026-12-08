using System.Reflection;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Tests.Sound;

/// <summary>
/// The Linux speaker can not be run here (no Linux, no libasound), so every number it hands to ALSA is pinned to its place in alsa/pcm.h and
/// Linux's errno (x86-64 and ARM numbering), as <c>X11LayoutTests</c> pins Xlib. A wrong number would open the wrong stream or format, or take
/// an underrun for some other error. These tests pin what the code SAYS; that the header says the same is the part only a Linux box can show.
/// </summary>
public class AlsaConstantTests
{
    [Fact]
    public void The_library_is_libasound_so_2()
    {
        Assert.Equal("libasound.so.2", AlsaNative.Lib);
    }

    [Fact]
    public void Playback_is_stream_0_S16_LE_is_format_2_and_interleaved_read_write_is_access_3()
    {
        Assert.Equal(0, AlsaNative.SND_PCM_STREAM_PLAYBACK);          // snd_pcm_stream_t: PLAYBACK = 0, CAPTURE = 1
        Assert.Equal(2, AlsaNative.SND_PCM_FORMAT_S16_LE);            // snd_pcm_format_t: S8 0, U8 1, S16_LE 2, S16_BE 3
        Assert.Equal(3, AlsaNative.SND_PCM_ACCESS_RW_INTERLEAVED);    // snd_pcm_access_t: MMAP_INTERLEAVED 0 .. MMAP_COMPLEX 2, RW_INTERLEAVED 3
        Assert.Equal(0, AlsaNative.OpenBlocking);                     // snd_pcm_open mode 0 = blocking (SND_PCM_NONBLOCK is 1)
    }

    [Fact]
    public void The_errors_branched_on_are_the_Linux_errno_values()
    {
        Assert.Equal(4, AlsaNative.EINTR);
        Assert.Equal(11, AlsaNative.EAGAIN);
        Assert.Equal(19, AlsaNative.ENODEV);
        Assert.Equal(32, AlsaNative.EPIPE);        // an underrun: snd_pcm_writei returns -EPIPE
        Assert.Equal(86, AlsaNative.ESTRPIPE);     // a suspended line: -ESTRPIPE
    }

    [Fact]
    public void The_line_is_the_default_device_with_two_channels_of_16_bit_at_the_mixers_rate()
    {
        Assert.Equal("default", AlsaPcm.Device);
        Assert.Equal(2, AlsaPcm.Channels);
        Assert.Equal(4, AlsaPcm.BytesPerFrame);                        // two channels x sizeof(short)
        Assert.Equal(AlsaPcm.Channels * sizeof(short), AlsaPcm.BytesPerFrame);
        Assert.Equal(44100, Clip.Rate);
        Assert.Equal(60_000u, AlsaPcm.LatencyMicroseconds);
        Assert.Equal(441, AlsaSpeaker.Frames);                         // 10 ms at 44100 Hz
        Assert.Equal(Clip.Rate / 100, AlsaSpeaker.Frames);
    }

    /// <summary>name -> (return type, parameter types) as the C prototypes in alsa/pcm.h say, with C's long / unsigned long as nint / nuint.</summary>
    public static TheoryData<string, Type, Type[]> Prototypes => new()
    {
        { "snd_pcm_open", typeof(int), new[] { typeof(nint).MakeByRefType(), typeof(string), typeof(int), typeof(int) } },
        { "snd_pcm_set_params", typeof(int), new[] { typeof(nint), typeof(int), typeof(int), typeof(uint), typeof(uint), typeof(int), typeof(uint) } },
        { "snd_pcm_writei", typeof(nint), new[] { typeof(nint), typeof(byte).MakeByRefType(), typeof(nuint) } },
        { "snd_pcm_recover", typeof(int), new[] { typeof(nint), typeof(int), typeof(int) } },
        { "snd_pcm_drain", typeof(int), new[] { typeof(nint) } },
        { "snd_pcm_drop", typeof(int), new[] { typeof(nint) } },
        { "snd_pcm_close", typeof(int), new[] { typeof(nint) } },
    };

    [Theory]
    [MemberData(nameof(Prototypes))]
    public void Each_ALSA_call_has_the_prototype_of_alsa_pcm_h(string name, Type returns, Type[] parameters)
    {
        var method = typeof(AlsaNative).GetMethod(name, BindingFlags.Public | BindingFlags.Static);
        Assert.NotNull(method);
        Assert.Equal(returns, method!.ReturnType);
        Assert.Equal(parameters, method.GetParameters().Select(p => p.ParameterType).ToArray());
    }

    [Fact]
    public void No_ALSA_call_is_declared_that_the_prototype_list_above_does_not_pin()
    {
        var declared = typeof(AlsaNative).GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => m.Name.StartsWith("snd_", StringComparison.Ordinal)).Select(m => m.Name).Order().ToArray();
        Assert.Equal(Prototypes.Select(p => (string)p[0]).Order().ToArray(), declared);
    }

    [Fact]
    public void Without_libasound_opening_gives_no_line_and_no_exception_and_says_not_to_ask_again()
    {
        if (OperatingSystem.IsLinux()) return;      // on a Linux box this would open the real sound card: not for a unit test
        var opened = AlsaPcm.TryOpen();             // here (no libasound.so.2) the DllNotFoundException must be caught inside
        Assert.Null(opened.Pcm);
        Assert.True(opened.Permanent);
        Assert.Contains("libasound.so.2", opened.Problem);
    }
}
