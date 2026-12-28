namespace ArcanaDuel.Play.Sound;

/// <summary>Puts the sounds that are playing on top of each other. Knows no sound card: whoever has one asks for the next piece.</summary>
public sealed class Mixer
{
    /// <summary>More than this at once is only noise: the oldest one goes.</summary>
    public const int MostAtOnce = 24;

    /// <summary>With more than this at once all of them get quieter, as together they would be bent (<see cref="Soft"/>).</summary>
    private const int AsLoudAsEver = 8;

    private sealed class Voice
    {
        public required Clip Clip;
        public required float Left, Right;
        public required int Wait;
        public int At;
        public object? Tag;
        public float Fade = 1, FadeBy;      // for each frame
        public bool Pushed;                 // there were too many: it is on its way out
    }

    /// <summary>A sound that goes round and round (or once) at a place in the world (<see cref="Keep"/>). It never jumps: it slides to where <see cref="To"/> wants it.</summary>
    public sealed class Stay
    {
        private readonly object _lock;
        private readonly Clip _clip;
        private int _at;
        private float _left, _right, _open = 1, _wantLeft, _wantRight, _wantOpen = 1, _softLeft, _softRight;
        private readonly bool _once;
        private bool _ends, _placed;

        internal Stay(object gate, Clip clip, double from, bool once) => (_lock, _clip, _at, _once) = (gate, clip, (int)(Math.Clamp(from, 0, 0.999) * clip.Left.Length), once);

        /// <summary>It has been heard to its end, or it was told to go.</summary>
        public bool Done { get { lock (_lock) return _ends; } }

        /// <param name="pan">-1 = left, 1 = right.</param>
        /// <param name="open">1 = as it is, near 0 = dull, as from far away or from behind.</param>
        public void To(double gain, double pan = 0, double open = 1)
        {
            double side = (Math.Clamp(pan, -1, 1) + 1) * Math.PI / 4;
            lock (_lock)
            {
                if (_ends) return;
                (_wantLeft, _wantRight, _wantOpen) = ((float)(gain * Math.Cos(side) * Math.Sqrt(2)), (float)(gain * Math.Sin(side) * Math.Sqrt(2)), (float)Math.Clamp(open, 0.02, 1));
                if (_once && !_placed) (_left, _right, _open) = (_wantLeft, _wantRight, _wantOpen);      // what comes once begins with nothing of its own: it must not lose its beginning
                _placed = true;
            }
        }

        /// <summary>It fades out and is gone.</summary>
        public void End() { lock (_lock) (_wantLeft, _wantRight, _ends) = (0, 0, true); }

        internal bool Silent => _wantLeft + _wantRight <= 0 && _left + _right < 0.0005f;
        internal bool Over => _ends && Silent;

        internal void Add(float[] mix)
        {
            const float slide = 1f / (0.12f * Clip.Rate);
            for (int i = 0; i < mix.Length; i += 2)
            {
                _left += (_wantLeft - _left) * slide;
                _right += (_wantRight - _right) * slide;
                _open += (_wantOpen - _open) * slide;
                _softLeft += (_clip.Left[_at] - _softLeft) * _open;
                _softRight += (_clip.Right[_at] - _softRight) * _open;
                mix[i] += _softLeft * _left;
                mix[i + 1] += _softRight * _right;
                if (++_at < _clip.Left.Length) continue;
                _at = 0;
                if (!_once) continue;
                (_ends, _left, _right, _wantLeft, _wantRight) = (true, 0, 0, 0, 0);
                return;
            }
        }
    }

    private readonly List<Stay> _stays = new();

    /// <summary>Begins a sound that goes round until <see cref="Stay.End"/>. It is silent until <see cref="Stay.To"/> is called.</summary>
    /// <param name="from">Where in the clip it begins, 0 to 1: two of the same clip must not run side by side.</param>
    /// <param name="once">It is heard once and then over, but moves like the others until then.</param>
    public Stay Keep(Clip clip, double from = 0, bool once = false)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (clip.Left.Length == 0) throw new ArgumentException("There is nothing on it.", nameof(clip));
        var stay = new Stay(_lock, clip, from, once);
        lock (_lock) _stays.Add(stay);
        return stay;
    }

    private bool StaysAreHeard => _volume > 0 && _stays.Any(s => !s.Silent);

    private readonly object _lock = new();
    private readonly List<Voice> _voices = new();
    private double _volume = 0.8;
    private float _gain;                    // how loud the last piece ended

    /// <summary>0 (off) to 1 (full), for everything.</summary>
    public double Volume { get { lock (_lock) return _volume; } set { lock (_lock) _volume = Math.Clamp(value, 0, 1); } }

    public int Playing { get { lock (_lock) return _voices.Count(v => !v.Pushed); } }

    // ---- the music: one piece that goes round and round under everything else, with a volume of its own ----

    /// <summary>Something that goes round and round. It comes and goes slowly, so nothing begins or ends with a jump.</summary>
    private sealed class Round
    {
        public short[]? Now, Next;
        public bool Changing;               // on its way out, Next comes after it
        public double Loud;

        public short[]? After;              // comes when Now has gone round once, without a gap
        public Action? Turned;              // After has begun

        private int _at;
        private short[]? _old;              // the one before, for a moment more: its first notes lie under those of the new one, so nothing clicks
        private int _oldAt;

        public bool IsOn(double volume) => Now is not null && (volume > 0 || Loud > 0);

        public void Set(short[]? loop) => (Now, Next, After, _old, Changing, _at, Loud) = (loop is { Length: > 1 } ? loop : null, null, null, null, false, 0, 0);

        public void Change(short[]? loop)
        {
            if (Now is null || Loud <= 0) Set(loop);
            else (Next, After, Changing) = (loop, null, true);
        }

        /// <summary>One more frame of it.</summary>
        public void Add(float[] mix, int i, double goal)
        {
            if (Changing && Loud <= 0) Set(Next);
            if (Now is null) return;
            const double step = 1.0 / (1.2 * Clip.Rate);        // from nothing to full in this time
            if (Changing) goal = 0;
            Loud = Loud < goal ? Math.Min(goal, Loud + step) : Math.Max(goal, Loud - step);
            double left = Now[_at], right = Now[_at + 1];
            if (_old is not null)
            {
                const int join = Clip.Rate / 25;        // 40 ms
                double part = _oldAt / 2 / (double)join;
                (left, right) = (left * part + _old[_oldAt] * (1 - part), right * part + _old[_oldAt + 1] * (1 - part));
                if ((_oldAt += 2) >= Math.Min(_old.Length, join * 2)) _old = null;
            }
            mix[i] += (float)(left / 32768.0 * Loud);
            mix[i + 1] += (float)(right / 32768.0 * Loud);
            if ((_at += 2) < Now.Length) return;
            _at = 0;
            if (After is null) return;
            (_old, _oldAt, Now, After) = (Now, 0, After, null);
            Turned?.Invoke();
        }
    }

    private readonly Round _music = new(), _air = new();
    private double _share = 1;
    private int _hush;
    private double _musicVolume;

    /// <summary>0 (off) to 1 (full). It goes there slowly, so the music never begins or ends with a jump.</summary>
    public double MusicVolume { get { lock (_lock) return _musicVolume; } set { lock (_lock) _musicVolume = Math.Clamp(value, 0, 1); } }

    /// <summary>How much of its volume the music has now, 0 to 1: a little less leaves room for a world with sounds of its own. It goes there slowly.</summary>
    public double MusicShare { get { lock (_lock) return _share; } set { lock (_lock) _share = Math.Clamp(value, 0, 1); } }

    /// <param name="loop">Left and right by turns. It starts with nothing and gets louder.</param>
    public void SetMusic(short[]? loop) { lock (_lock) _music.Set(loop); }

    /// <summary>The music that plays fades out, then this one comes. null = no music.</summary>
    public void ChangeMusic(short[]? loop) { lock (_lock) _music.Change(loop); }

    /// <summary>When the music that plays has gone round once, this one follows without a gap. Nothing happens when no music is on or it is being changed.</summary>
    /// <param name="turned">Called when it begins, from the thread that asks for the pieces: it must be quick.</param>
    public void FollowMusic(short[] loop, Action turned)
    {
        ArgumentNullException.ThrowIfNull(loop);
        lock (_lock)
        {
            var on = _music.Changing ? null : _music;
            if (on?.Now is not null && loop.Length > 1) (on.After, on.Turned) = (loop, turned);
        }
    }

    /// <summary>A faint noise of the place (wind, a fire) under the music, as loud as the music is set. null = none.</summary>
    public void ChangeAir(short[]? loop) { lock (_lock) _air.Change(loop); }

    /// <summary>The music steps back for something that has its own tune.</summary>
    public void Hush(double seconds) { lock (_lock) _hush = Math.Max(_hush, (int)(seconds * Clip.Rate)); }

    private bool MusicIsOn => _music.IsOn(_musicVolume) || _air.IsOn(_musicVolume);

    /// <summary>True when the next piece is silence.</summary>
    public bool Quiet { get { lock (_lock) return _voices.Count == 0 && !StaysAreHeard && !MusicIsOn; } }

    /// <param name="pan">-1 = left, 1 = right.</param>
    /// <param name="after">Seconds to wait first.</param>
    /// <param name="tag">What <see cref="FadeOut"/> finds it by.</param>
    public void Play(Clip clip, double gain = 1, double pan = 0, double after = 0, object? tag = null)
    {
        ArgumentNullException.ThrowIfNull(clip);
        double side = (Math.Clamp(pan, -1, 1) + 1) * Math.PI / 4;       // as loud on the side as in the middle
        lock (_lock)
        {
            if (_voices.Count(v => !v.Pushed) >= MostAtOnce) PushOut(_voices.First(v => !v.Pushed));
            _voices.Add(new Voice
            {
                Clip = clip, Tag = tag, Wait = (int)(Math.Max(0, after) * Clip.Rate),
                Left = (float)(gain * Math.Cos(side) * Math.Sqrt(2)), Right = (float)(gain * Math.Sin(side) * Math.Sqrt(2)),
            });
        }
    }

    /// <summary>Lets the sounds with this tag go, without a click.</summary>
    public void FadeOut(object tag, double seconds = 0.08)
    {
        lock (_lock)
            foreach (var v in _voices.Where(v => Equals(v.Tag, tag)).ToArray())
                if (v.Wait > 0) _voices.Remove(v);      // not begun yet: it never does
                else if (!v.Pushed) v.FadeBy = (float)(1 / (seconds * Clip.Rate));
    }

    /// <summary>There are too many: this one is gone in 10 ms, or at once when nothing of it has been heard.</summary>
    private void PushOut(Voice v)
    {
        if (v.At == 0) _voices.Remove(v);
        else (v.Pushed, v.FadeBy) = (true, Math.Max(v.FadeBy, 1f / (Clip.Rate / 100)));
    }

    /// <summary>Ends every sound that is not going round. The music stays.</summary>
    public void Silence() { lock (_lock) _voices.Clear(); }

    /// <summary>The next piece, left and right by turns. False = nothing is playing, so it is silence.</summary>
    public bool Next(short[] into)
    {
        ArgumentNullException.ThrowIfNull(into);
        int frames = into.Length / 2;
        var mix = new float[frames * 2];
        lock (_lock)
        {
            _stays.RemoveAll(s => s.Over);
            if (_voices.Count == 0 && !StaysAreHeard && !MusicIsOn) { Array.Clear(into); return false; }
            int heard = _voices.Count(v => !v.Pushed && v.Wait < frames);
            float goal = (float)(_volume * Math.Sqrt(Math.Min(1, AsLoudAsEver / (double)Math.Max(1, heard))));
            float gain = _voices.Any(v => v.At > 0) || _stays.Count > 0 ? _gain : goal;      // over one piece, or it clicks
            _gain = goal;
            foreach (var v in _voices)
            {
                int i = Math.Min(v.Wait, frames);
                v.Wait -= i;
                for (; i < frames && v.At < v.Clip.Left.Length && v.Fade > 0; i++, v.At++)
                {
                    mix[2 * i] += v.Clip.Left[v.At] * v.Left * v.Fade;
                    mix[2 * i + 1] += v.Clip.Right[v.At] * v.Right * v.Fade;
                    v.Fade -= v.FadeBy;
                }
            }
            _voices.RemoveAll(v => v.At >= v.Clip.Left.Length || v.Fade <= 0);
            foreach (var s in _stays) s.Add(mix);
            for (int i = 0; i < mix.Length; i++) mix[i] *= gain == goal ? goal : gain + (goal - gain) * (i / 2 + 1) / frames;
            AddMusic(mix);
        }
        for (int i = 0; i < mix.Length; i++) into[i] = (short)(Soft(mix[i]) * 32000);
        return true;
    }

    private void AddMusic(float[] mix)
    {
        if (!MusicIsOn) return;
        for (int i = 0; i < mix.Length; i += 2)
        {
            double goal = _musicVolume * (_hush > 0 ? 0.15 : _share);
            if (_hush > 0) _hush--;
            _music.Add(mix, i, goal);
            _air.Add(mix, i, _musicVolume);
        }
    }

    /// <summary>What is too loud is bent, not cut off.</summary>
    private static double Soft(double x) => Math.Abs(x) < 0.6 ? x : Math.Sign(x) * (0.6 + 0.4 * Math.Tanh((Math.Abs(x) - 0.6) / 0.4));
}
