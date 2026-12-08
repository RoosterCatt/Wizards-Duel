using System.Buffers.Binary;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Tests.Sound;

/// <summary>
/// The part of the Linux speaker that needs no sound device: what the Mixer's pieces become (interleaved S16 little endian bytes, frame counts) and
/// how the loop treats the line (short writes, underruns, a lost line, no libasound), tried against a pretend line.
/// Not tried here, because there is no Linux: the real snd_pcm_* calls.
/// </summary>
public class AlsaSpeakerTests
{
    /// <summary>A pretend line that keeps everything it is given. Failures are played from <see cref="Script"/>, call by call.</summary>
    private sealed class FakePcm : IPcmOut
    {
        public readonly List<byte> Bytes = new();
        public readonly List<int> Calls = new();                 // frames asked at each Write
        public readonly Queue<int> Script = new();               // an error to return instead of writing, used up one per call
        public int MostPerCall = int.MaxValue;
        public int Recovered, Drained, Closed;
        public bool CanRecover = true;
        public readonly ManualResetEventSlim DrainedEvent = new();

        public int Frames => Bytes.Count / 4;

        public int Write(ReadOnlySpan<byte> interleaved, int frames)
        {
            Calls.Add(frames);
            if (Script.Count > 0) return Script.Dequeue();
            int take = Math.Min(frames, MostPerCall);
            for (int i = 0; i < take * 4; i++) Bytes.Add(interleaved[i]);
            return take;
        }

        public bool Recover(int error) { Recovered++; return CanRecover; }
        public void Drain() { Drained++; DrainedEvent.Set(); }
        public void Dispose() => Closed++;
    }

    private static Clip Ramp(int frames) => new(
        Enumerable.Range(0, frames).Select(i => (float)Math.Sin(i * 0.05) * 0.5f).ToArray(),
        Enumerable.Range(0, frames).Select(i => (float)Math.Cos(i * 0.03) * 0.25f).ToArray());

    /// <summary>What the line must receive: the same mixer fed the same clip, piece by piece, packed.</summary>
    private static byte[] Expected(Clip clip, double pan, int pieces)
    {
        var mixer = new Mixer();
        mixer.Play(clip, 1, pan);
        var piece = new short[AlsaSpeaker.Frames * 2];
        var bytes = new byte[AlsaSpeaker.Frames * 4];
        var all = new List<byte>();
        for (int i = 0; i < pieces; i++)
        {
            mixer.Next(piece);
            AlsaSpeaker.Pack(piece, bytes);
            all.AddRange(bytes);
        }
        return all.ToArray();
    }

    private static AlsaSpeaker Silent(out List<string> log, Func<PcmOpen>? open = null, bool thread = false)
    {
        var lines = new List<string>();
        log = lines;
        return new AlsaSpeaker(open ?? (() => new PcmOpen(null, "no device")), lines.Add, thread);
    }

    // ---------------------------------------------------------------- the bytes

    [Fact]
    public void Pack_writes_each_sample_as_two_bytes_little_endian_in_order()
    {
        short[] samples = { 0, 1, -1, 32767, -32768, 0x1234, -2 };
        var bytes = new byte[samples.Length * 2];
        AlsaSpeaker.Pack(samples, bytes);
        Assert.Equal(new byte[] { 0x00, 0x00, 0x01, 0x00, 0xFF, 0xFF, 0xFF, 0x7F, 0x00, 0x80, 0x34, 0x12, 0xFE, 0xFF }, bytes);
    }

    [Fact]
    public void Pack_refuses_a_buffer_too_small_instead_of_writing_past_it()
    {
        Assert.Throws<ArgumentException>(() => AlsaSpeaker.Pack(new short[4], new byte[7]));
    }

    [Fact]
    public void A_piece_is_441_frames_that_is_882_samples_and_1764_bytes()
    {
        Assert.Equal(441, AlsaSpeaker.Frames);
        var piece = new short[AlsaSpeaker.Frames * 2];
        Assert.Equal(882, piece.Length);
        Assert.Equal(1764, piece.Length * sizeof(short));
        Assert.Equal(AlsaSpeaker.Frames * AlsaPcm.BytesPerFrame, piece.Length * sizeof(short));
    }

    [Fact]
    public void What_the_mixer_makes_comes_out_as_the_same_numbers_left_before_right()
    {
        var mixer = new Mixer();
        mixer.Play(new Clip(Enumerable.Repeat(0.5f, 900).ToArray(), Enumerable.Repeat(0.5f, 900).ToArray()), 1, pan: -1);     // all to the left
        var piece = new short[AlsaSpeaker.Frames * 2];
        Assert.True(mixer.Next(piece));
        var bytes = new byte[piece.Length * 2];
        AlsaSpeaker.Pack(piece, bytes);

        for (int i = 0; i < piece.Length; i++)
            Assert.Equal(piece[i], BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(2 * i)));
        short left = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(0)), right = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(2));
        Assert.InRange(left, 10000, 32000);     // frame 0, first channel = left
        Assert.Equal(0, right);                 // frame 0, second channel = right: nothing there
    }

    // ---------------------------------------------------------------- the loop

    [Fact]
    public void A_sound_reaches_the_line_as_exactly_what_the_mixer_makes_then_half_a_second_of_silence_then_a_drain()
    {
        var clip = Ramp(1000);          // 3 pieces of sound (441 + 441 + 118 frames), then nothing
        var speaker = Silent(out _);
        speaker.Mixer.Play(clip, 1, 0);
        var line = new FakePcm();

        Assert.True(speaker.PlayUntilQuiet(line));

        int pieces = 3 + AlsaSpeaker.QuietPieces;
        Assert.Equal(53, pieces);
        Assert.Equal(53 * 441, line.Frames);                    // 23373 frames
        Assert.Equal(53 * 441 * 4, line.Bytes.Count);           // 93492 bytes
        Assert.All(line.Calls, c => Assert.Equal(441, c));      // one write per piece, whole pieces
        Assert.Equal(Expected(clip, 0, pieces), line.Bytes.ToArray());
        Assert.Equal(1, line.Drained);
        Assert.Equal(0, line.Recovered);
        Assert.Contains(line.Bytes.Take(1764), b => b != 0);         // the first piece is not silence
        Assert.All(line.Bytes.Skip(4 * 441 * 4), b => Assert.Equal(0, b)); // after the third piece it is
    }

    [Fact]
    public void A_line_that_takes_a_few_frames_at_a_time_gets_every_frame_once_and_in_order()
    {
        var clip = Ramp(1000);
        var speaker = Silent(out _);
        speaker.Mixer.Play(clip, 1, 0.5);
        var line = new FakePcm { MostPerCall = 100 };

        Assert.True(speaker.PlayUntilQuiet(line));

        Assert.Equal(53 * 441, line.Frames);
        Assert.Equal(Expected(clip, 0.5, 53), line.Bytes.ToArray());
        Assert.Contains(line.Calls, c => c < 441);              // the rest of a piece was offered again after a short write
    }

    [Fact]
    public void An_underrun_is_recovered_and_the_piece_is_written_again_without_losing_or_doubling_a_frame()
    {
        var clip = Ramp(1000);
        var speaker = Silent(out _);
        speaker.Mixer.Play(clip, 1, 0);
        var line = new FakePcm();
        line.Script.Enqueue(-AlsaNative.EPIPE);                 // the very first write hits an underrun and takes nothing
        line.Script.Enqueue(-AlsaNative.EPIPE);                 // and so does the retry

        Assert.True(speaker.PlayUntilQuiet(line));

        Assert.Equal(2, line.Recovered);
        Assert.Equal(53 * 441, line.Frames);
        Assert.Equal(Expected(clip, 0, 53), line.Bytes.ToArray());
    }

    [Fact]
    public void A_line_that_would_not_wait_gets_a_second_try_after_EAGAIN()
    {
        var clip = Ramp(500);
        var speaker = Silent(out _);
        speaker.Mixer.Play(clip, 1, 0);
        var line = new FakePcm();
        line.Script.Enqueue(-AlsaNative.EAGAIN);
        line.Script.Enqueue(-AlsaNative.EAGAIN);

        Assert.True(speaker.PlayUntilQuiet(line));

        Assert.Equal(0, line.Recovered);                        // EAGAIN is waited out, not "recovered"
        Assert.Equal(Expected(clip, 0, 2 + AlsaSpeaker.QuietPieces), line.Bytes.ToArray());
    }

    [Fact]
    public void A_lost_line_ends_the_loop_with_false_and_no_exception()
    {
        var speaker = Silent(out _);
        speaker.Mixer.Play(Ramp(1000), 1, 0);
        var line = new FakePcm { CanRecover = false };
        line.Script.Enqueue(-AlsaNative.ENODEV);

        Assert.False(speaker.PlayUntilQuiet(line));
        Assert.Equal(1, line.Recovered);
    }

    [Fact]
    public void An_underrun_that_never_clears_gives_up_instead_of_looping_for_ever()
    {
        var speaker = Silent(out _);
        speaker.Mixer.Play(Ramp(1000), 1, 0);
        var line = new FakePcm();
        for (int i = 0; i < 100; i++) line.Script.Enqueue(-AlsaNative.EPIPE);     // Recover says yes each time, but nothing is ever written

        Assert.False(speaker.PlayUntilQuiet(line));
        Assert.Equal(9, line.Calls.Count);                      // the first try and 8 more, then the line counts as lost
    }

    // ---------------------------------------------------------------- never a crash

    [Fact]
    public void Session_with_no_line_says_so_once_and_asks_again_the_next_time()
    {
        int asked = 0;
        var speaker = Silent(out var log, () => { asked++; return new PcmOpen(null, "no device"); });

        Assert.False(speaker.Session());
        Assert.False(speaker.Session());
        Assert.False(speaker.Session());

        Assert.Equal(3, asked);
        Assert.Equal(new[] { "Sound is off: no device." }, log);
    }

    [Fact]
    public void Session_survives_an_opener_that_throws()
    {
        var speaker = Silent(out var log, () => throw new DllNotFoundException("libasound.so.2"));
        Assert.False(speaker.Session());
        Assert.Single(log);
        Assert.Contains("libasound.so.2", log[0]);
    }

    [Fact]
    public void Session_survives_a_line_that_throws_in_the_middle_and_closes_it()
    {
        var line = new ThrowingPcm();
        var speaker = Silent(out var log, () => new PcmOpen(line));
        speaker.Mixer.Play(Ramp(1000), 1, 0);
        Assert.False(speaker.Session());
        Assert.Equal(1, line.Closed);
        Assert.Single(log);
    }

    private sealed class ThrowingPcm : IPcmOut
    {
        public int Closed;
        public int Write(ReadOnlySpan<byte> interleaved, int frames) => throw new InvalidOperationException("boom");
        public bool Recover(int error) => false;
        public void Drain() { }
        public void Dispose() => Closed++;
    }

    [Fact]
    public void Session_closes_the_line_it_opened_when_the_sound_is_over()
    {
        var line = new FakePcm();
        var speaker = Silent(out var log, () => new PcmOpen(line));
        speaker.Mixer.Play(Ramp(1000), 1, 0);
        Assert.True(speaker.Session());
        Assert.Equal(1, line.Closed);
        Assert.Empty(log);
    }

    [Fact]
    public void The_thread_plays_what_it_is_given_and_Dispose_ends_it()
    {
        var line = new FakePcm();
        var clip = Ramp(1000);
        var speaker = Silent(out var log, () => new PcmOpen(line), thread: true);
        speaker.Play(clip, 1, 0, 0, null);

        Assert.True(line.DrainedEvent.Wait(TimeSpan.FromSeconds(20)), "the thread never finished the sound");
        speaker.Dispose();

        Assert.Equal(Expected(clip, 0, 53), line.Bytes.ToArray());
        Assert.Empty(log);
    }

    [Fact]
    public void With_no_libasound_the_thread_silences_the_mixer_logs_once_and_stops_asking()
    {
        int asked = 0;
        var speaker = Silent(out var log, () => { asked++; return new PcmOpen(null, "libasound.so.2 can not be used", Permanent: true); }, thread: true);
        try
        {
            speaker.Play(Ramp(1000), 1, 0, 0, null);
            SpinWait.SpinUntil(() => speaker.Mixer.Playing == 0, TimeSpan.FromSeconds(20));
            Assert.Equal(0, speaker.Mixer.Playing);
            Assert.Equal(1, asked);

            speaker.Play(Ramp(1000), 1, 0, 0, null);
            SpinWait.SpinUntil(() => speaker.Mixer.Playing == 0, TimeSpan.FromSeconds(20));
            Assert.Equal(0, speaker.Mixer.Playing);
            Assert.Equal(1, asked);                                      // it did not ask again
            Assert.Single(log);
        }
        finally { speaker.Dispose(); }
    }
}
