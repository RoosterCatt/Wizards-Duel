using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.CompilerServices;
using ArcanaDuel.Art;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Gl;
using ArcanaDuel.Render.Scene;
using GL = ArcanaDuel.Render.Gl.Gl;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A flat figure or a light in the world: a picture with its feet at <see cref="Foot"/>. <see cref="Left"/> to <see cref="Bottom"/>: its box from the feet, in units, up is positive.</summary>
/// <param name="Lean">Degrees it is turned on the screen, for a hop.</param>
internal readonly record struct PaperFigure(Picture? Picture, Vector3 Foot, float Left, float Top, float Right, float Bottom, float Strength = 1, float Lighter = 0, float Lean = 0, Vector3 Glow = default)
{
    public bool Flip { get; init; }
    /// <summary>A picture made by <see cref="PaperWorld.Stamp"/>, instead of <see cref="Picture"/>.</summary>
    public uint Stamp { get; init; }
    /// <summary>It counts as this much farther away, so a light is behind the one who shines.</summary>
    public float Behind { get; init; }
    public bool IsPaper => Picture is not null || Stamp != 0;
}

/// <summary>A ring on the ground: a fight one can walk into, or the wizard's own.</summary>
internal readonly record struct GroundRing(float X, float Z, float R, Vector3 Colour, bool Turns);

/// <summary>
/// Draws a place of career mode in three dimensions: the ground with its roads, the sky all round, and everything that stands in it as cut paper. One for each canvas; it draws under the board, over all of the target.
/// </summary>
internal sealed unsafe class PaperWorld : IDisposable
{
    private const int Samples = 4;
    private static readonly ConditionalWeakTable<Canvas2D, PaperWorld> All = new();
    public static PaperWorld On(Canvas2D canvas) => All.GetValue(canvas, of =>
    {
        var world = new PaperWorld();
        of.Ended += world.Dispose;
        Living++;
        return world;
    });
    /// <summary>How many are on the graphics card now: a whole place is hundreds of MB, so none may stay behind its canvas.</summary>
    internal static int Living;

    // ---- what is sent to the graphics card once
    private readonly GlProgram _sheet = new(SheetVertex, SheetFragment), _ground = new(GroundVertex, GroundFragment), _sky = new(FullVertex, SkyFragment), _copy = new(FullVertex, CopyFragment);
    private readonly Dictionary<(GlProgram, string), int> _places = new();
    private readonly uint _quad, _quadBuffer, _empty;
    private uint _many, _manyColour, _manyDepth, _one, _oneColour;
    private int _wide, _high;

    // ---- pictures, the ones used last are kept
    private const long Room = 420L << 20;
    private readonly Dictionary<Picture, LinkedListNode<(Picture Picture, uint Texture, long Bytes)>> _sent = new(ReferenceEqualityComparer.Instance);
    private readonly LinkedList<(Picture Picture, uint Texture, long Bytes)> _newest = new();
    private long _bytes;

    /// <summary>The shapes of a place at the graphics card, and how far its sending is.</summary>
    private sealed class Shapes(PaperPlace of)
    {
        public PaperPlace Of { get; } = of;
        public Dictionary<WalkThing, (uint Array, uint Buffer, int Count)> Sides { get; } = new(ReferenceEqualityComparer.Instance as IEqualityComparer<WalkThing>);
        public Dictionary<PaperBody, (uint Array, uint Buffer, int Count)> Bodies { get; } = new(ReferenceEqualityComparer.Instance as IEqualityComparer<PaperBody>);
        public uint Edges;
        /// <summary>What is still to be sent, one small piece after the other: how many bytes each was.</summary>
        public IEnumerator<long>? Rest;
        /// <summary>All shapes are there, maybe not yet the pictures.</summary>
        public bool IsShaped;
        /// <summary>Everything is there.</summary>
        public bool IsDone;
    }
    /// <summary>The place one is in, the one behind the next door, and the square, the one used last first.</summary>
    private readonly List<Shapes> _shapes = new();
    private Shapes? _set;

    private PaperWorld()
    {
        float[] quad = { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 1, 1, 0, 0, 0, 0, 1, 0, 0, 0 };
        (_quad, _quadBuffer) = Mesh(quad, 5);
        uint empty;
        GL.glGenVertexArrays(1, &empty);
        _empty = empty;
    }

    private static (uint Array, uint Buffer) Mesh(float[] points, int each)
    {
        uint array, buffer;
        GL.glGenVertexArrays(1, &array);
        GL.glGenBuffers(1, &buffer);
        GL.glBindVertexArray(array);
        GL.glBindBuffer(GL.ARRAY_BUFFER, buffer);
        fixed (float* p = points) GL.glBufferData(GL.ARRAY_BUFFER, points.Length * sizeof(float), p, GL.STATIC_DRAW);
        GL.glEnableVertexAttribArray(0);
        GL.glVertexAttribPointer(0, 3, GL.FLOAT, 0, each * sizeof(float), null);
        GL.glEnableVertexAttribArray(1);
        GL.glVertexAttribPointer(1, 2, GL.FLOAT, 0, each * sizeof(float), (void*)(3 * sizeof(float)));
        if (each > 5)
        {
            GL.glEnableVertexAttribArray(2);
            GL.glVertexAttribPointer(2, 3, GL.FLOAT, 0, each * sizeof(float), (void*)(5 * sizeof(float)));
        }
        GL.glBindVertexArray(0);
        return (array, buffer);
    }

    private int At(GlProgram program, string name)
    {
        if (!_places.TryGetValue((program, name), out int at)) _places[(program, name)] = at = program.UniformLocation(name);
        return at;
    }
    private void Set(GlProgram p, string name, float v) => GL.glUniform1f(At(p, name), v);
    private void Set(GlProgram p, string name, int v) => GL.glUniform1i(At(p, name), v);
    private void Set(GlProgram p, string name, Vector3 v) => GL.glUniform3f(At(p, name), v.X, v.Y, v.Z);
    private void Set(GlProgram p, string name, float x, float y) => GL.glUniform2f(At(p, name), x, y);
    private void Set(GlProgram p, string name, float x, float y, float z, float w) => GL.glUniform4f(At(p, name), x, y, z, w);
    private void Set(GlProgram p, string name, Matrix4x4 m) => GL.glUniformMatrix4fv(At(p, name), 1, 0, (float*)&m);

    // ---- pictures

    private uint Texture(Picture p, uint wrapAcross = GL.CLAMP_TO_EDGE, uint wrapUp = GL.CLAMP_TO_EDGE)
    {
        if (!_sent.ContainsKey(p)) SendRows(p, wrapAcross, wrapUp, p.Height);
        var node = _sent[p];
        _newest.Remove(node);
        _newest.AddFirst(node);
        return node.Value.Texture;
    }

    /// <summary>Pictures of which only the upper rows are at the graphics card yet.</summary>
    private readonly Dictionary<Picture, (uint Texture, int Rows)> _partly = new(ReferenceEqualityComparer.Instance as IEqualityComparer<Picture>);

    /// <summary>Sends the next rows of a picture; with the last ones it can be drawn. Returns how many bytes went.</summary>
    private long SendRows(Picture p, uint wrapAcross, uint wrapUp, int most)
    {
        GL.glPixelStorei(GL.UNPACK_ALIGNMENT, 1);
        if (!_partly.TryGetValue(p, out var part))
        {
            uint made;
            Sent++;
            GL.glGenTextures(1, &made);
            GL.glBindTexture(GL.TEXTURE_2D, made);
            GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, p.Width, p.Height, 0, GL.BGRA, GL.UNSIGNED_BYTE, null);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, (int)GL.LINEAR_MIPMAP_LINEAR);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, (int)GL.LINEAR);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, (int)wrapAcross);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, (int)wrapUp);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAX_ANISOTROPY, 8);
            while (GL.glGetError() != GL.NO_ERROR) { }          // a card without the sharper far ground says so here
            part = (made, 0);
        }
        uint t = part.Texture;
        int rows = Math.Min(most, p.Height - part.Rows);
        GL.glBindTexture(GL.TEXTURE_2D, t);
        fixed (byte* at = p.Pixels) GL.glTexSubImage2D(GL.TEXTURE_2D, 0, 0, part.Rows, p.Width, rows, GL.BGRA, GL.UNSIGNED_BYTE, at + (long)part.Rows * p.Width * 4);
        long went = (long)rows * p.Width * 4;
        SentBytes += went;
        if (part.Rows + rows < p.Height)
        {
            _partly[p] = (t, part.Rows + rows);
            return went;
        }
        _partly.Remove(p);
        GL.glGenerateMipmap(GL.TEXTURE_2D);
        long bytes = p.Pixels.LongLength * 4 / 3;
        _sent[p] = _newest.AddFirst((p, t, bytes));
        _bytes += bytes;
        while (_bytes > Room && _newest.Count > 40)
        {
            var last = _newest.Last!.Value;
            _newest.RemoveLast();
            _sent.Remove(last.Picture);
            _bytes -= last.Bytes;
            uint gone = last.Texture;
            GL.glDeleteTextures(1, &gone);
        }
        return went;
    }

    /// <summary>So much of a new place goes to the graphics card for one picture of the screen, in bytes, and no more once it took <see cref="LongestMs"/>.</summary>
    internal const long AtOnce = 4L << 20;
    private const double LongestMs = 7;
    /// <summary>The same for the place behind the next door, while one still walks on this side.</summary>
    private const long AheadAtOnce = 2L << 20;
    private const double AheadMs = 3;
    /// <summary>One piece of a large picture.</summary>
    private const long Piece = 1L << 20;

    /// <summary>Whether everything of a place is at the graphics card. Sends the next pieces when not: all at once would stop the screen for a tenth of a second.</summary>
    public bool IsReady(PaperPlace place) => NewLook.Wait || Send(place, AtOnce, LongestMs);

    /// <summary>Sends a few pieces of the place behind the next door, so that it is there when one goes through.</summary>
    public void Ahead(PaperPlace place) => Send(place, AheadAtOnce, AheadMs);

    /// <summary>Whether everything of a place is there.</summary>
    internal bool Has(string place) => _shapes.Any(s => s.IsDone && s.Of.Laid.Place == place);

    private bool Send(PaperPlace place, long most, double ms)
    {
        var s = ShapesOf(place);
        if (s.IsDone) return true;
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        var rest = s.Rest ??= Sending(s).GetEnumerator();
        for (long sent = 0; sent < most && System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds < ms; sent += rest.Current)
            if (!rest.MoveNext()) { (s.IsDone, s.Rest) = (true, null); break; }
        return false;
    }

    private Shapes ShapesOf(PaperPlace place)
    {
        int at = _shapes.FindIndex(s => ReferenceEquals(s.Of, place));
        if (at == 0) return _shapes[0];
        var found = at > 0 ? _shapes[at] : new Shapes(place);
        if (at > 0) _shapes.RemoveAt(at);
        _shapes.Insert(0, found);
        while (_shapes.Count(s => s.Of.Laid.Place != CareerMap.Square) > 2)
        {
            var gone = _shapes.Last(s => s.Of.Laid.Place != CareerMap.Square);
            Forget(gone);
            _shapes.Remove(gone);
            // Its pictures are made anew when one comes back, so nobody can use these again; kept, they hold their points in the working memory as well.
            foreach (var p in gone.Of.Pictures.Where(p => !_shapes.Any(s => s.Of.Pictures.Contains(p)))) Drop(p);
            foreach (var (p, part) in _partly.Where(p => !_shapes.Any(s => s.Of.Pictures.Contains(p.Key))).ToArray())
            {
                uint t = part.Texture;
                GL.glDeleteTextures(1, &t);
                _partly.Remove(p);
            }
        }
        return found;
    }

    /// <summary>Takes a picture off the graphics card.</summary>
    private void Drop(Picture p)
    {
        if (!_sent.Remove(p, out var node)) return;
        _newest.Remove(node);
        _bytes -= node.Value.Bytes;
        uint t = node.Value.Texture;
        GL.glDeleteTextures(1, &t);
    }

    /// <summary>The bytes of the pictures at the graphics card.</summary>
    internal long HeldBytes => _bytes;

    private static void Forget(Shapes s)
    {
        foreach (var (array, buffer, _) in s.Sides.Values.Concat(s.Bodies.Values)) { uint a = array, b = buffer; GL.glDeleteVertexArrays(1, &a); GL.glDeleteBuffers(1, &b); }
        s.Sides.Clear();
        s.Bodies.Clear();
        uint edges = s.Edges;
        if (edges != 0) GL.glDeleteTextures(1, &edges);
        s.Edges = 0;
    }

    /// <summary>Everything of a place, piece by piece: its shapes, then its pictures.</summary>
    private IEnumerable<long> Sending(Shapes s)
    {
        var place = s.Of;
        s.Edges = EdgesOf(place);
        yield return place.Edges.LongLength * sizeof(float);
        foreach (var body in place.Bodies.Values.Concat(place.PaintedSides.Values))
        {
            if (s.Bodies.ContainsKey(body)) continue;
            var (array, buffer) = Mesh(body.Points, PaperBody.Each);
            s.Bodies[body] = (array, buffer, body.Points.Length / PaperBody.Each);
            yield return body.Points.LongLength * sizeof(float);
        }
        foreach (var (of, points) in place.Sides)
        {
            var (array, buffer) = Mesh(points, 8);
            s.Sides[of] = (array, buffer, points.Length / 8);
            yield return points.LongLength * sizeof(float);
        }
        s.IsShaped = true;
        foreach (var p in place.Pictures)
        {
            uint across = GL.CLAMP_TO_EDGE, up = GL.CLAMP_TO_EDGE;
            if (ReferenceEquals(p, place.Sky)) across = place.IsRound ? GL.REPEAT : GL.MIRRORED_REPEAT;
            else if (ReferenceEquals(p, place.Ground) || ReferenceEquals(p, place.Road)) across = up = GL.REPEAT;
            while (!_sent.ContainsKey(p)) yield return SendRows(p, across, up, (int)Math.Max(1, Piece / (p.Width * 4)));
        }
    }

    private uint SkyTexture(PaperPlace place) => Texture(place.Sky, place.IsRound ? GL.REPEAT : GL.MIRRORED_REPEAT);

    private void Enter(PaperPlace place)
    {
        var s = ShapesOf(place);
        if (!s.IsShaped)
        {
            var rest = s.Rest ??= Sending(s).GetEnumerator();
            while (!s.IsShaped && rest.MoveNext()) { }
        }
        if (ReferenceEquals(_set, s)) return;
        _set = s;
        _away.Clear();
        _fades.Clear();
    }

    private static uint EdgesOf(PaperPlace place)
    {
        uint t;
        GL.glGenTextures(1, &t);
        GL.glBindTexture(GL.TEXTURE_2D, t);
        GL.glPixelStorei(GL.UNPACK_ALIGNMENT, 4);
        fixed (float* p = place.Edges) GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.R32F, place.EdgesWide, place.EdgesHigh, 0, GL.RED, GL.FLOAT, p);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, (int)GL.LINEAR);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, (int)GL.LINEAR);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, (int)GL.CLAMP_TO_EDGE);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, (int)GL.CLAMP_TO_EDGE);
        return t;
    }

    private void Size(int wide, int high)
    {
        if (_wide == wide && _high == high) return;
        (_wide, _high) = (wide, high);
        Gone();
        uint many, colour, depth, one, tex;
        GL.glGenFramebuffers(1, &many);
        GL.glGenRenderbuffers(1, &colour);
        GL.glGenRenderbuffers(1, &depth);
        GL.glBindFramebuffer(GL.FRAMEBUFFER, many);
        GL.glBindRenderbuffer(GL.RENDERBUFFER, colour);
        GL.glRenderbufferStorageMultisample(GL.RENDERBUFFER, Samples, GL.RGBA8, wide, high);
        GL.glFramebufferRenderbuffer(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.RENDERBUFFER, colour);
        GL.glBindRenderbuffer(GL.RENDERBUFFER, depth);
        GL.glRenderbufferStorageMultisample(GL.RENDERBUFFER, Samples, GL.DEPTH_COMPONENT24, wide, high);
        GL.glFramebufferRenderbuffer(GL.FRAMEBUFFER, GL.DEPTH_ATTACHMENT, GL.RENDERBUFFER, depth);
        GL.glGenFramebuffers(1, &one);
        GL.glGenTextures(1, &tex);
        GL.glBindTexture(GL.TEXTURE_2D, tex);
        GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, wide, high, 0, GL.RGBA, GL.UNSIGNED_BYTE, null);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, (int)GL.LINEAR);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, (int)GL.LINEAR);
        GL.glBindFramebuffer(GL.FRAMEBUFFER, one);
        GL.glFramebufferTexture2D(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.TEXTURE_2D, tex, 0);
        (_many, _manyColour, _manyDepth, _one, _oneColour) = (many, colour, depth, one, tex);
    }

    private void Gone()
    {
        uint many = _many, colour = _manyColour, depth = _manyDepth, one = _one, tex = _oneColour;
        if (many == 0) return;
        GL.glDeleteFramebuffers(1, &many);
        GL.glDeleteRenderbuffers(1, &colour);
        GL.glDeleteRenderbuffers(1, &depth);
        GL.glDeleteFramebuffers(1, &one);
        GL.glDeleteTextures(1, &tex);
        _many = 0;
    }

    // ---- one picture

    /// <summary>Draws the place as the camera sees it, over all of the canvas.</summary>
    /// <param name="seen">How far along the place the colours go.</param>
    /// <param name="wave">How strong the border of the colours is seen while a spell moves it.</param>
    /// <param name="me">Where the wizard stands: what is between it and the camera is seen through.</param>
    public void Draw(Canvas2D canvas, PaperPlace place, in Camera camera, float seen, float time, Vector3 me, IReadOnlyList<PaperFigure> figures, IReadOnlyList<GroundRing> rings, float wave = 0)
    {
        canvas.Flush();
        int target;
        GL.glGetIntegerv(GL.FRAMEBUFFER_BINDING, &target);
        Enter(place);
        Size(canvas.Width, canvas.Height);
        GL.glBindFramebuffer(GL.FRAMEBUFFER, _many);
        GL.glViewport(0, 0, _wide, _high);
        GL.glDisable(GL.SCISSOR_TEST);
        GL.glDisable(GL.CULL_FACE);
        GL.glDepthMask(1);
        GL.glClearColor(0, 0, 0, 1);
        GL.glClear(GL.COLOR_BUFFER_BIT | GL.DEPTH_BUFFER_BIT);

        var look = Vector3.Normalize(camera.Target - camera.Eye);
        var right = Vector3.Normalize(Vector3.Cross(look, Vector3.UnitY));
        var up = Vector3.Cross(right, look);
        float tall = MathF.Tan(camera.FovYRadians / 2);
        var seeing = camera.ViewProjection;

        _ground.Use();
        Set(_ground, "uWave", wave);
        _sheet.Use();
        Set(_sheet, "uWave", wave);
        Set(_sheet, "uPixel", 2 * tall / _high);
        Sky(place, look, right * (tall * camera.Aspect), up * tall, seen);
        GL.glEnable(GL.DEPTH_TEST);
        GL.glDepthFunc(GL.LEQUAL);
        Ground(place, seeing, camera.Eye, seen, time, rings);
        Sheets(place, camera, seeing, look, right, seen, time, me, figures);

        GL.glDisable(GL.DEPTH_TEST);
        GL.glDepthMask(1);
        GL.glBindFramebuffer(GL.READ_FRAMEBUFFER, _many);
        GL.glBindFramebuffer(GL.DRAW_FRAMEBUFFER, _one);
        GL.glBlitFramebuffer(0, 0, _wide, _high, 0, 0, _wide, _high, GL.COLOR_BUFFER_BIT, GL.NEAREST);
        GL.glBindFramebuffer(GL.FRAMEBUFFER, (uint)target);
        GL.glViewport(0, 0, _wide, _high);
        GL.glDisable(GL.BLEND);
        _copy.Use();
        GL.glActiveTexture(GL.TEXTURE0);
        GL.glBindTexture(GL.TEXTURE_2D, _oneColour);
        Set(_copy, "uFrom", 0);
        GL.glBindVertexArray(_empty);
        GL.glDrawArrays(GL.TRIANGLES, 0, 3);
        GL.glBindVertexArray(0);
        GL.glEnable(GL.BLEND);
    }

    private void Sky(PaperPlace place, Vector3 look, Vector3 right, Vector3 up, float seen)
    {
        GL.glDisable(GL.DEPTH_TEST);
        GL.glDisable(GL.BLEND);
        _sky.Use();
        GL.glActiveTexture(GL.TEXTURE0);
        GL.glBindTexture(GL.TEXTURE_2D, SkyTexture(place));
        Set(_sky, "uSky", 0);
        Set(_sky, "uLook", look);
        Set(_sky, "uRight", right);
        Set(_sky, "uUp", up);
        Set(_sky, "uHaze", place.Haze);
        Set(_sky, "uRounds", place.IsRound ? 1f : 4f);
        Set(_sky, "uColour", Math.Clamp(.15f + .85f * seen / (float)place.Laid.MaxX, 0, 1));
        GL.glBindVertexArray(_empty);
        GL.glDrawArrays(GL.TRIANGLES, 0, 3);
    }

    private void Ground(PaperPlace place, in Matrix4x4 seeing, Vector3 eye, float seen, float time, IReadOnlyList<GroundRing> rings)
    {
        _ground.Use();
        void Take(uint unit, uint texture, string name) { GL.glActiveTexture(GL.TEXTURE0 + unit); GL.glBindTexture(GL.TEXTURE_2D, texture); Set(_ground, name, (int)unit); }
        uint grass = Texture(place.Ground, GL.REPEAT, GL.REPEAT), stones = Texture(place.Road, GL.REPEAT, GL.REPEAT);
        Take(2, _set!.Edges, "uEdges");
        Take(1, stones, "uRoad");
        Take(0, grass, "uGrass");
        Set(_ground, "uSeeing", seeing);
        Set(_ground, "uEye", eye);
        Set(_ground, "uGrassSize", place.Ground.Width, place.Ground.Height);
        Set(_ground, "uRoadSize", place.Road.Width, place.Road.Height);
        Set(_ground, "uMap", (float)place.Laid.MinX - 400, (float)place.Laid.MinZ - 400, place.EdgesWide * PaperPlace.EdgeStep, place.EdgesHigh * PaperPlace.EdgeStep);
        Set(_ground, "uHaze", place.Haze);
        Set(_ground, "uSeen", seen);
        Set(_ground, "uTime", time);
        int count = Math.Min(rings.Count, 8);
        Set(_ground, "uRings", count);
        for (int i = 0; i < count; i++)
        {
            Set(_ground, $"uRing[{i}]", rings[i].X, rings[i].Z, rings[i].R, rings[i].Turns ? 1 : 0);
            Set(_ground, $"uRingColour[{i}]", rings[i].Colour);
        }
        int ponds = Math.Min(place.Ponds.Count, 8);
        Set(_ground, "uPonds", ponds);
        for (int i = 0; i < ponds; i++)
        {
            var (x, z, r, school) = place.Ponds[i];
            Set(_ground, $"uPond[{i}]", new Vector3(x, z, r));
            Set(_ground, $"uPondColour[{i}]", Water(school));
        }
        // Water one walks through: everybody in it stands in rings.
        int feet = place.IsWater ? Math.Min(Feet.Count, 8) : 0;
        Set(_ground, "uWater", place.IsWater ? 1f : 0f);
        Set(_ground, "uFeet", feet);
        for (int i = 0; i < feet; i++) Set(_ground, $"uFoot[{i}]", Feet[i].X, Feet[i].Z);
        GL.glBindVertexArray(_empty);
        GL.glDrawArrays(GL.TRIANGLES, 0, 6);
    }

    /// <summary>Who stands on the ground, the nearest first; the first eight make rings in shallow water.</summary>
    public IReadOnlyList<(float X, float Z)> Feet { get; set; } = Array.Empty<(float, float)>();

    /// <summary>What the water of a school pond looks like: a hot spring, ice water, a night lake.</summary>
    private static Vector3 Water(string school) => school switch
    {
        "fire" => new(.98f, .55f, .30f),
        "ice" => new(.62f, .88f, 1f),
        "storm" => new(.36f, .42f, .86f),
        "myth" => new(.95f, .78f, .36f),
        "life" => new(.36f, .80f, .62f),
        "death" => new(.50f, .42f, .70f),
        _ => new(.34f, .72f, .84f),
    };

    private readonly record struct Sheet(float Away, PaperThing? Thing, int Figure, float Strength);
    private readonly List<Sheet> _order = new();
    private readonly Dictionary<PaperThing, float> _fades = new(ReferenceEqualityComparer.Instance as IEqualityComparer<PaperThing>);
    private float _time;

    /// <summary>How many pictures went to the graphics card so far.</summary>
    internal int Sent { get; private set; }
    internal long SentBytes { get; private set; }
    /// <summary>How many cut-outs the last picture had.</summary>
    internal int Drawn { get; private set; }
    private Vector3 _eye;
    /// <summary>When a house was in the way for the last time.</summary>
    private readonly Dictionary<PaperThing, float> _away = new(ReferenceEqualityComparer.Instance as IEqualityComparer<PaperThing>);
    /// <summary>What stands in the last picture and can not be seen through.</summary>
    internal List<PaperThing> Solid { get; } = new();
    /// <summary>The house in the way that is seen the most, from 0 to 1.</summary>
    internal float Fading { get; private set; }
    /// <summary>What lay in the picture this time and the time before.</summary>
    private HashSet<PaperThing> _now = new(ReferenceEqualityComparer.Instance), _last = new(ReferenceEqualityComparer.Instance);

    private void Sheets(PaperPlace place, in Camera camera, in Matrix4x4 seeing, Vector3 look, Vector3 right, float seen, float time, Vector3 me, IReadOnlyList<PaperFigure> figures)
    {
        _order.Clear();
        (_last, _now) = (_now, _last);
        _now.Clear();
        if (Vector3.Distance(camera.Eye, _eye) > 400 || Math.Abs(time - _time) > 1) { _last.Clear(); _fades.Clear(); _away.Clear(); }          // the camera jumped, through a door or on a journey
        _eye = camera.Eye;
        Fading = 0;
        Solid.Clear();
        float wideAngle = MathF.Tan(camera.FovYRadians / 2) * camera.Aspect, myAway = Vector3.Dot(me - camera.Eye, look);
        var flat = Vector3.Normalize(new Vector3(look.X, 0, look.Z));
        float mySide = Vector3.Dot(me - camera.Eye, right) / Math.Max(1, myAway);
        foreach (var t in place.Things)
        {
            var to = new Vector3(t.X, 0, t.Z) - camera.Eye;
            if (t.IsWall && Vector3.Dot(Ways(t, right).Front, to) > 0) continue;
            float away = Vector3.Dot(to, flat), side = Vector3.Dot(to, right), half = t.Wide / 2 + t.Deep;
            if (away < -half || Math.Abs(side) - half > (away + half) * wideAngle * 1.05f) continue;
            if (t.Stand != PaperStand.Far && (away > 15000 || t.High < 130 && away > 5500)) continue;
            // What the camera comes to goes softly to nothing before it is there.
            var (r, n) = Ways(t, right);
            float along = (Math.Abs(Vector3.Dot(r, flat)) * t.Wide + Math.Abs(Vector3.Dot(n, flat)) * t.Deep) / 2, close = t.IsWall || t.IsFixed ? 1 : Math.Clamp((away - along - 50) / 260, 0, 1), strength = 1;
            if (t.IsFixed && !t.IsWall)
            {
                // A house in the way is gone: seen through it would be two worlds at once.
                if (Hides(t, r, n, camera.Eye, me, right, _fades.ContainsKey(t) ? 110 : 50)) _away[t] = time;
                // It is all behind the wizard now, for the camera went round: at once as solid as it is, or a pale ghost stands far in front.
                else if (away - along > myAway) { _away.Remove(t); _fades.Remove(t); }
                if (_away.TryGetValue(t, out float since)) { if (time - since < .5f) strength = 0; else _away.Remove(t); }          // it stays away for a moment, or it blinks at a corner
            }
            else if (away < myAway - 20 && !t.IsWall)
            {
                // It hides the wizard: seen through, softly, until the camera is past it.
                float wide = (Math.Abs(Vector3.Dot(r, right)) * t.Wide + Math.Abs(Vector3.Dot(n, right)) * t.Deep) / 2;
                if (_fades.ContainsKey(t) || Math.Abs(side / away - mySide) * away < wide + 90) strength = t.High > 330 ? 0 : .3f;
            }
            if (t.IsFixed && !t.IsWall && away - along < 330) strength = 0;          // the camera is nearly in it
            _now.Add(t);
            if ((strength < 1 || _fades.ContainsKey(t)))
            {
                // What just came into the picture is at once as it should be: nobody saw it before.
                float was = !_last.Contains(t) ? strength : _fades.TryGetValue(t, out float f) ? f : 1, step = Math.Clamp(time - _time, 0, .1f) * 3.2f;
                strength = strength < was ? Math.Max(strength, was - step) : Math.Min(strength, was + step);
                if (strength < 1) _fades[t] = strength; else _fades.Remove(t);
            }
            strength *= close;
            if (strength > .5f) Solid.Add(t);
            if (strength < 1 && t.IsFixed) Fading = Math.Max(Fading, strength);
            if (strength > .01f) _order.Add(new Sheet(away, t, -1, strength));
        }
        for (int i = 0; i < figures.Count; i++)
        {
            var to = figures[i].Foot - camera.Eye;
            float away = Vector3.Dot(to, flat), wide = Math.Max(Math.Max(Math.Abs(figures[i].Left), Math.Abs(figures[i].Right)), Math.Max(Math.Abs(figures[i].Top), Math.Abs(figures[i].Bottom)));
            if (Math.Abs(Vector3.Dot(to, right)) - wide * 1.5f > (away + wide) * wideAngle * 1.05f) continue;          // beside the picture
            if (away > 50 && figures[i].Strength > 0) _order.Add(new Sheet(away + figures[i].Behind, null, i, figures[i].Strength));
        }
        _time = time;
        _order.Sort((a, b) => b.Away.CompareTo(a.Away));
        Drawn = _order.Count;

        _sheet.Use();
        Set(_sheet, "uSeeing", seeing);
        Set(_sheet, "uEye", camera.Eye);
        Set(_sheet, "uHaze", place.Haze);
        Set(_sheet, "uTex", 0);
        Set(_sheet, "uLight", 1);
        Set(_sheet, "uBlue", 0f);
        GL.glActiveTexture(GL.TEXTURE0);
        GL.glEnable(GL.BLEND);
        GL.glBlendFunc(GL.ONE, GL.ONE_MINUS_SRC_ALPHA);

        // Shadows first: they lie on the ground and hide nothing.
        GL.glDepthMask(0);
        GL.glDisable(GL.DEPTH_TEST);
        Set(_sheet, "uKind", 2);
        Set(_sheet, "uSeen", seen);
        foreach (var s in _order)
        {
            if (s.Thing is { } t)
            {
                if (t.Stand == PaperStand.Far || t.Hangs || t.IsWall || s.Away > 7000) continue;
                var (r, n) = Ways(t, right);
                if (!t.IsFixed) Shadow(new Vector3(t.X, 0, t.Z), right * (t.Wide * .36f), flat * Math.Min(170, t.Wide * .2f), .5f * s.Strength);
                else Shadow(new Vector3(t.X, 0, t.Z), r * (t.Wide * .58f), n * (t.Deep * .8f + 60), .5f * s.Strength);
            }
            else if (figures[s.Figure] is { IsPaper: true } f) Shadow(new Vector3(f.Foot.X, 0, f.Foot.Z), right * ((f.Right - f.Left) * .3f), flat * ((f.Right - f.Left) * .13f), .5f * f.Strength);
        }
        GL.glEnable(GL.DEPTH_TEST);

        // What is solid, near or far in any order, then the soft edges and what one sees through, the farthest first.
        GL.glDepthMask(1);
        Set(_sheet, "uPart", 0);
        foreach (var s in _order) if (s.Strength >= 1) Put(place, s, figures, right, seen);
        GL.glDepthMask(0);
        foreach (var s in _order)
        {
            Set(_sheet, "uPart", s.Strength >= 1 ? 1 : 2);
            Put(place, s, figures, right, seen);
        }
        GL.glDepthMask(1);
        GL.glBindVertexArray(0);
    }

    /// <summary>One of the lines from the camera to the wizard (their middle and both their sides) goes through the ground of the thing, lower than it is high.</summary>
    private static bool Hides(PaperThing t, Vector3 right, Vector3 front, Vector3 eye, Vector3 me, Vector3 cameraRight, float aside)
    {
        for (int i = -1; i <= 1; i++)
        {
            var from = new Vector3(eye.X - t.X, 0, eye.Z - t.Z);
            var way = me + cameraRight * (i * aside) - eye;
            float first = 0, last = .97f;
            if (Within(Vector3.Dot(from, right), way.X * right.X + way.Z * right.Z, t.Wide / 2, ref first, ref last)
                && Within(Vector3.Dot(from, front), way.X * front.X + way.Z * front.Z, Math.Max(20, t.Deep) / 2, ref first, ref last)
                && eye.Y * (1 - last) < t.High) return true;
        }
        return false;

        static bool Within(float at, float way, float half, ref float first, ref float last)
        {
            if (Math.Abs(way) < 1e-3f) return Math.Abs(at) < half;
            float a = (-half - at) / way, b = (half - at) / way;
            (first, last) = (Math.Max(first, Math.Min(a, b)), Math.Min(last, Math.Max(a, b)));
            return first < last;
        }
    }

    /// <summary>To its right on the picture, and out of its front.</summary>
    private static (Vector3 Right, Vector3 Front) Ways(PaperThing t, Vector3 cameraRight)
    {
        if (!t.IsFixed) return (cameraRight, Vector3.Cross(cameraRight, Vector3.UnitY));
        float a = t.Turn * MathF.PI / 180;
        return (new Vector3(MathF.Sin(a), 0, -MathF.Cos(a)), new Vector3(MathF.Cos(a), 0, MathF.Sin(a)));
    }

    private void Shadow(Vector3 at, Vector3 across, Vector3 along, float strength)
    {
        Set(_sheet, "uFoot", at - across - along);
        Set(_sheet, "uRight", across * 2);
        Set(_sheet, "uUp", along * 2);
        Set(_sheet, "uFront", Vector3.Zero);
        Set(_sheet, "uBox", 0, 0, 1, 1);
        Set(_sheet, "uStrength", strength);
        GL.glBindVertexArray(_quad);
        GL.glDrawArrays(GL.TRIANGLES, 0, 6);
    }

    /// <summary>The house whose windows shine blue, or null.</summary>
    public string? News { get; set; }

    private void Put(PaperPlace place, in Sheet s, IReadOnlyList<PaperFigure> figures, Vector3 cameraRight, float seen)
    {
        Set(_sheet, "uStrength", s.Strength);
        Set(_sheet, "uLighter", 0f);
        Set(_sheet, "uNear", s.Thing is null ? 75f : 0f);          // a wall beside a figure does not cut into its paper
        if (s.Thing is { } t)
        {
            var (right, front) = Ways(t, cameraRight);
            var foot = new Vector3(t.X, t.Up, t.Z);
            float k = t.Point, deep = t.Stand == PaperStand.Box ? Math.Max(20, t.Deep) : t.Stand == PaperStand.Flat ? 16 : 0;
            Set(_sheet, "uSeen", t.Stand == PaperStand.Far ? 1e9f : seen);
            Set(_sheet, "uMostHaze", t.Stand == PaperStand.Far ? .35f : .9f);
            Set(_sheet, "uRight", right);
            Set(_sheet, "uUp", Vector3.UnitY);
            Set(_sheet, "uFront", front);
            bool blue = t.Light is not null && t.Home is not null && t.Home == News;
            if (blue)
            {
                GL.glActiveTexture(GL.TEXTURE0 + 1);
                GL.glBindTexture(GL.TEXTURE_2D, Texture(t.Light!.Colour));
                GL.glActiveTexture(GL.TEXTURE0);
            }
            if (t.Body is { } body && _set!.Bodies.TryGetValue(body, out var made))
            {
                Set(_sheet, "uKind", 5);
                Set(_sheet, "uFoot", foot);
                Set(_sheet, "uBox", 0, 0, k, k);
                Set(_sheet, "uDeep", k);
                GL.glBindVertexArray(made.Array);
                GL.glBindTexture(GL.TEXTURE_2D, Texture(t.Of.Colour));
                Set(_sheet, "uBlue", blue ? 1f : 0f);
                GL.glDrawArrays(GL.TRIANGLES, 0, body.Fronts);
                Set(_sheet, "uBlue", 0f);
                GL.glBindTexture(GL.TEXTURE_2D, Texture((t.Back ?? t.Of).Colour));
                GL.glDrawArrays(GL.TRIANGLES, body.Fronts, made.Count - body.Fronts);
                return;
            }
            if (deep > 0 && _set!.Sides.TryGetValue(t.Of, out var sides))
            {
                bool painted = place.PaintedSides.TryGetValue(t.Of, out var cover);
                if (painted)
                {
                    sides = _set.Bodies[cover!];
                    GL.glBindTexture(GL.TEXTURE_2D, Texture(t.Back!.Colour));
                }
                Set(_sheet, "uKind", painted ? 5 : 1);
                Set(_sheet, "uFoot", foot);
                Set(_sheet, "uBox", 0, 0, k, k);
                Set(_sheet, "uDeep", deep);
                GL.glBindVertexArray(sides.Array);
                GL.glDrawArrays(GL.TRIANGLES, 0, sides.Count);
                // While it fades nothing sorts its sides: the one that looks away would lie over all others.
                if (s.Strength < 1 && Vector3.Dot(_eye - foot, front) > -deep / 2) { }
                else if (t.Back is { } back) Side(0, foot - front * (deep / 2), back.Colour);
                else Side(4, foot - front * (deep / 2), t.Of.Colour);           // the bare back
            }
            if (s.Strength >= 1 || deep <= 0 || Vector3.Dot(_eye - foot, front) > deep / 2)
            {
                Set(_sheet, "uBlue", blue ? 1f : 0f);
                Side(0, foot + front * (deep / 2), t.Of.Colour);
                Set(_sheet, "uBlue", 0f);
            }

            void Side(int kind, Vector3 at, Picture picture)
            {
                Set(_sheet, "uKind", kind);
                Set(_sheet, "uFoot", at);
                Set(_sheet, "uDeep", 0f);
                Set(_sheet, "uBox", (float)-t.Of.FootX * k, (float)(t.Of.FootY - t.Of.Colour.Height) * k, (float)(t.Of.Colour.Width - t.Of.FootX) * k, (float)t.Of.FootY * k);
                GL.glBindTexture(GL.TEXTURE_2D, Texture(picture));
                GL.glBindVertexArray(_quad);
                GL.glDrawArrays(GL.TRIANGLES, 0, 6);
            }
            return;
        }
        var f = figures[s.Figure];
        float lean = f.Lean * MathF.PI / 180, c = MathF.Cos(lean), d = MathF.Sin(lean);
        Set(_sheet, "uSeen", 1e9f);
        Set(_sheet, "uMostHaze", .7f);
        Set(_sheet, "uFoot", f.Foot + Vector3.Normalize(Vector3.Cross(Vector3.UnitY, cameraRight)) * f.Behind);       // really behind, or the two take turns
        Set(_sheet, "uRight", cameraRight * c - Vector3.UnitY * d);
        Set(_sheet, "uUp", Vector3.UnitY * c + cameraRight * d);
        Set(_sheet, "uFront", Vector3.Zero);
        Set(_sheet, "uDeep", 0f);
        Set(_sheet, "uBox", f.Left, f.Bottom, f.Right, f.Top);
        Set(_sheet, "uTurned", f.Flip ? 1f : 0f, f.Stamp != 0 ? 1f : 0f);
        Set(_sheet, "uLighter", f.Lighter);
        if (f.IsPaper)
        {
            Set(_sheet, "uKind", 0);
            GL.glBindTexture(GL.TEXTURE_2D, f.Picture is { } picture ? Texture(picture) : f.Stamp);
        }
        else
        {
            Set(_sheet, "uKind", 3);
            Set(_sheet, "uGlow", f.Glow);
        }
        GL.glBindVertexArray(_quad);
        GL.glDrawArrays(GL.TRIANGLES, 0, 6);
        Set(_sheet, "uTurned", 0f, 0f);
    }

    // ---- pictures drawn with the board

    private readonly Dictionary<string, uint> _stamps = new();

    /// <summary>A picture that is drawn with the board once, at the top left corner of the screen, and kept: a sign with its words.</summary>
    public uint Stamp(Canvas2D canvas, string name, int wide, int high, Action draw)
    {
        if (_stamps.TryGetValue(name, out uint kept)) return kept;
        canvas.Flush();
        int target;
        GL.glGetIntegerv(GL.FRAMEBUFFER_BINDING, &target);
        Size(canvas.Width, canvas.Height);
        GL.glBindFramebuffer(GL.FRAMEBUFFER, _many);
        GL.glDisable(GL.SCISSOR_TEST);
        GL.glClearColor(0, 0, 0, 0);
        GL.glClear(GL.COLOR_BUFFER_BIT);
        draw();
        canvas.Flush();
        GL.glDisable(GL.SCISSOR_TEST);
        GL.glBindFramebuffer(GL.READ_FRAMEBUFFER, _many);
        GL.glBindFramebuffer(GL.DRAW_FRAMEBUFFER, _one);
        GL.glBlitFramebuffer(0, 0, _wide, _high, 0, 0, _wide, _high, GL.COLOR_BUFFER_BIT, GL.NEAREST);
        uint t, to;
        GL.glGenTextures(1, &t);
        GL.glBindTexture(GL.TEXTURE_2D, t);
        GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, wide, high, 0, GL.RGBA, GL.UNSIGNED_BYTE, null);
        GL.glGenFramebuffers(1, &to);
        GL.glBindFramebuffer(GL.DRAW_FRAMEBUFFER, to);
        GL.glFramebufferTexture2D(GL.DRAW_FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.TEXTURE_2D, t, 0);
        GL.glBindFramebuffer(GL.READ_FRAMEBUFFER, _one);
        GL.glBlitFramebuffer(0, _high - high, wide, _high, 0, 0, wide, high, GL.COLOR_BUFFER_BIT, GL.NEAREST);
        GL.glBindFramebuffer(GL.FRAMEBUFFER, (uint)target);
        GL.glDeleteFramebuffers(1, &to);
        GL.glGenerateMipmap(GL.TEXTURE_2D);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, (int)GL.LINEAR_MIPMAP_LINEAR);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, (int)GL.LINEAR);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, (int)GL.CLAMP_TO_EDGE);
        GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, (int)GL.CLAMP_TO_EDGE);
        return _stamps[name] = t;
    }

    public void Dispose()
    {
        Gone();
        foreach (uint t in _newest.Select(n => n.Texture).Concat(_stamps.Values).Concat(_partly.Values.Select(p => p.Texture))) { uint texture = t; if (texture != 0) GL.glDeleteTextures(1, &texture); }
        foreach (var (array, buffer, _) in new[] { (_quad, _quadBuffer, 0), (_empty, 0u, 0) })
        {
            uint a = array, b = buffer;
            GL.glDeleteVertexArrays(1, &a);
            if (b != 0) GL.glDeleteBuffers(1, &b);
        }
        _newest.Clear();
        _sent.Clear();
        _stamps.Clear();
        _partly.Clear();
        foreach (var s in _shapes) Forget(s);
        _shapes.Clear();
        foreach (var p in new[] { _sheet, _ground, _sky, _copy }) p.Dispose();
        Living--;
    }

    // ---- the programs

    /// <summary>Pencil on cream paper, as <see cref="WalkScene"/> makes it.</summary>
    private const string Pencil = @"
vec3 pencil(vec3 c)
{
    float v = .30 + .70 * pow(clamp(dot(c, vec3(.30, .59, .11)), 0., 1.), .85);
    return vec3(.98, .953, .886) * v;
}
";

    private const string Border = @"
// The colours end where the pencil begins: softly, or while the spell runs with a jagged border and its stripes behind it.
vec3 coloured(vec3 c, float x, float along)
{
    float jag = (abs(fract(along / 430.) * 2. - 1.) - .5) * 300. + sin(along * .011) * 60.;
    float e = uSeen - x + jag * uWave;
    c = mix(pencil(c), c, clamp(e / mix(360., 30., uWave), 0., 1.));
    if (uWave > 0. && e > 0. && e < 620.)
    {
        vec3 s = e < 40. ? vec3(1., .97, .90) : e < 180. ? vec3(.45, .78, .95) : e < 215. ? vec3(1., .97, .90) : e < 365. ? vec3(1., .83, .25) : e < 400. ? vec3(1., .97, .90) : e < 580. ? vec3(.95, .42, .24) : vec3(1., .97, .90);
        c = mix(c, s * (.55 + .45 * dot(c, vec3(.33)) * 1.6), uWave * .82);
    }
    return c;
}
";

    private const string FullVertex = @"#version 330 core
out vec2 vAt;
void main()
{
    vAt = vec2(gl_VertexID == 1 ? 3. : -1., gl_VertexID == 2 ? 3. : -1.);
    gl_Position = vec4(vAt, 0., 1.);
}
";

    private const string CopyFragment = @"#version 330 core
uniform sampler2D uFrom;
in vec2 vAt;
out vec4 oColour;
void main() { oColour = vec4(texture(uFrom, vAt * .5 + .5).rgb, 1.); }
";

    private const string SkyFragment = @"#version 330 core
uniform sampler2D uSky;
uniform vec3 uLook, uRight, uUp, uHaze;
uniform float uRounds, uColour;
in vec2 vAt;
out vec4 oColour;
" + Pencil + @"
void main()
{
    vec3 d = normalize(uLook + uRight * vAt.x + uUp * vAt.y);
    float across = atan(d.z, d.x) / 6.2831853 * uRounds, high = asin(clamp(d.y, -1., 1.)) / .95;
    vec2 at = vec2(across, 1. - clamp(high, .002, .998));
    // The seam where the angle jumps would ask for the smallest picture.
    vec2 dx = dFdx(at), dy = dFdy(at);
    if (abs(dx.x) > uRounds * .5) dx.x = 0.;
    if (abs(dy.x) > uRounds * .5) dy.x = 0.;
    vec3 c = textureGrad(uSky, at, dx, dy).rgb;
    c = mix(c, uHaze, 1. - smoothstep(0., .10, high));
    oColour = vec4(mix(pencil(c), c, uColour), 1.);
}
";

    private const string GroundVertex = @"#version 330 core
uniform mat4 uSeeing;
uniform vec3 uEye;
out vec2 vAt;
void main()
{
    vec2 q = vec2(gl_VertexID == 1 || gl_VertexID == 2 || gl_VertexID == 4 ? 1. : -1., gl_VertexID == 2 || gl_VertexID == 4 || gl_VertexID == 5 ? 1. : -1.);
    vAt = uEye.xz + q * 30000.;
    gl_Position = uSeeing * vec4(vAt.x, 0., vAt.y, 1.);
}
";

    private const string GroundFragment = @"#version 330 core
uniform sampler2D uGrass, uRoad, uEdges;
uniform vec3 uEye, uHaze;
uniform vec2 uGrassSize, uRoadSize;
uniform vec4 uMap;
uniform float uSeen, uWave, uTime;
uniform int uRings;
uniform vec4 uRing[8];
uniform vec3 uRingColour[8];
uniform int uPonds;
uniform vec3 uPond[8], uPondColour[8];       // x, z and how far the water goes
uniform float uWater;                        // 1: beside the road is shallow water
uniform int uFeet;
uniform vec2 uFoot[8];
in vec2 vAt;
out vec4 oColour;
" + Pencil + Border + @"
float bump(vec2 p) { return sin(p.x * .021 + sin(p.y * .013) * 1.7) + sin(p.y * .024 + sin(p.x * .017) * 1.3); }
void main()
{
    float away = length(vAt - uEye.xz);
    vec3 grass = texture(uGrass, vAt / uGrassSize).rgb;
    // The same grass much larger over it, so nobody sees it repeat.
    float large = dot(texture(uGrass, vAt.yx / uGrassSize * .137).rgb, vec3(.33));
    float middle = dot(textureLod(uGrass, vec2(.5), 12.).rgb, vec3(.33));
    grass *= clamp(.35 + .65 * large / max(middle, .05), .7, 1.25);
    vec2 on = (vAt - uMap.xy) / uMap.zw;
    float edge = texture(uEdges, clamp(on, 0., 1.)).r + max(0., length(on - clamp(on, 0., 1.)) * uMap.z) + bump(vAt) * 7.;
    float soft = max(fwidth(edge), .5);
    vec3 road = texture(uRoad, vAt / uRoadSize).rgb;
    vec3 c = mix(road, grass, smoothstep(-soft, soft, edge));
    c *= mix(.72, 1., smoothstep(0., 90., edge) + step(edge, 0.));          // the grass is a little darker beside the road
    if (uWater > .5 && edge > 0.)
    {
        // One sees the sand through it, most of all at the edge, and foam runs up to the planks.
        float sand = .5 - .28 * smoothstep(0., 520., edge) + .07 * bump(vAt * .6);
        c = mix(c, vec3(.80, .86, .74) * (.92 + .05 * bump(vAt * 1.9)), clamp(sand, 0., .6));
        float thick = 5. + soft, near = edge - 46. - 14. * sin(uTime * .9 + vAt.x * .004) - bump(vAt * 2.1) * 6.;
        c = mix(c, vec3(.97, 1., .99), (1. - smoothstep(thick, thick + soft, abs(near))) * .75 * smoothstep(-.6, .5, bump(vAt * 1.3 + uTime * 3.)));
        // Where nobody gets on it is deep: dark, with the edge of the shallow drawn in.
        float deep = smoothstep(235., 315., edge);
        c = mix(c, grass * vec3(.40, .46, .66), deep * .92);
        c = mix(c, vec3(.13, .14, .30), (1. - smoothstep(thick * .8, thick * .8 + soft, abs(edge - 298.))) * .55 * smoothstep(-1.2, -.2, bump(vAt * 1.7)));
        for (int i = 0; i < uFeet; i++)
        {
            vec2 to = vAt - uFoot[i];
            float r = length(to);
            if (r > 190.) continue;
            for (int k = 0; k < 2; k++)
            {
                float t = fract(uTime * .55 + float(k) * .5 + float(i) * .37);
                c = mix(c, vec3(.97, 1., .99), (1. - smoothstep(4., 4. + soft, abs(r - 48. - t * 120. - bump(vAt * 3.) * 3.))) * (1. - t) * .85);
            }
            c = mix(c, c * .72, 1. - smoothstep(30., 62., r));          // where the feet go in
        }
    }
    float line = 1. - smoothstep(7. - soft, 7. + soft, abs(edge));
    c = mix(c, vec3(.17, .10, .08), line * clamp(14. / soft, 0., 1.) * .9);
    for (int i = 0; i < uPonds; i++)
    {
        vec2 to = vAt - uPond[i].xy;
        float round = length(to), r = uPond[i].z;
        if (round > r + 140.) continue;
        float turn = atan(to.y, to.x), d = round - r + (sin(turn * 3. + float(i) * 2.1) + .6 * sin(turn * 5. + float(i))) * r * .03, wide = max(fwidth(round), 1.);
        // Stones all round it, each a little different.
        float many = floor(r * 6.2831853 / 92.), at = (turn / 6.2831853 + .5) * many, n = floor(at), h = fract(sin(n * 12.9898 + float(i) * 78.2) * 43758.5453);
        vec2 on = vec2((fract(at) - .5) * 92., d - 32.) / vec2(41. - h * 5., 27. + h * 7.);
        float stone = (length(on) - 1.) * 30.;
        c *= mix(.62, 1., smoothstep(40., 110., d));
        // The water: darker in the middle, light rings that run outwards.
        vec3 water = uPondColour[i] * mix(.78, 1.06, smoothstep(-r, 0., d));
        float ring = sin(d * .062 + bump(vAt * 1.4) * .9 - uTime * 1.5);
        water = mix(water, vec3(.97, 1., .98), smoothstep(.90, .97, ring) * .62 * smoothstep(.0, .5, sin(turn * 4. + d * .02 + float(i)) * .5 + .5));
        water = mix(water, vec3(.17, .10, .08), (1. - smoothstep(6., 6. + wide, abs(d))) * .95);
        c = mix(c, water, 1. - smoothstep(4., 4. + wide, d));
        vec3 grey = mix(vec3(.80, .76, .74), vec3(.62, .58, .64), h) * (1.08 - .28 * smoothstep(-.2, 1., on.x * .5 + on.y * .6));
        c = mix(c, grey, 1. - smoothstep(0., wide, stone));
        c = mix(c, vec3(.17, .10, .08), (1. - smoothstep(4., 4. + wide, abs(stone))) * .95);
    }
    c = coloured(c, vAt.x, vAt.y);
    for (int i = 0; i < uRings; i++)
    {
        vec2 to = vAt - uRing[i].xy;
        float r = length(to), wide = max(fwidth(r), 1.), turn = atan(to.y, to.x) + uTime * .35;
        float ring = 1. - smoothstep(5., 5. + wide, abs(r - uRing[i].z));
        if (uRing[i].w > .5)
        {
            float dash = step(fract(turn / 6.2831853 * 8.), .55) * (1. - smoothstep(6., 6. + wide, abs(r - uRing[i].z * .86)));
            ring = max(ring, dash);
            c = mix(c, uRingColour[i], step(r, uRing[i].z) * .16);
        }
        else ring *= step(fract(turn / 6.2831853 * 14.), .6);
        c = mix(c, uRingColour[i], ring);
    }
    c = mix(c, uHaze, smoothstep(6000., 17000., away) * .97);
    oColour = vec4(c, 1.);
}
";

    private const string SheetVertex = @"#version 330 core
layout(location = 0) in vec3 aAt;
layout(location = 1) in vec2 aOut;
layout(location = 2) in vec3 aColour;
uniform mat4 uSeeing;
uniform vec3 uFoot, uRight, uUp, uFront, uEye;
uniform vec4 uBox;
uniform float uDeep, uNear;       // uNear: so much nearer it counts for what lies before what
uniform int uKind;
uniform vec2 uTurned;       // the picture looks the other way; its first row is the lowest
out vec2 vUv;
out vec3 vPlace;
out vec3 vOut;
out vec3 vColour;
void main()
{
    vec2 p = mix(uBox.xy, uBox.zw, aAt.xy);
    vPlace = uFoot + uRight * p.x + uUp * p.y + uFront * (aAt.z * uDeep);
    vUv = vec2(uTurned.x > .5 ? 1. - aAt.x : aAt.x, uTurned.y > .5 ? aAt.y : 1. - aAt.y);
    vColour = aColour;
    vOut = uRight * aOut.x + uUp * aOut.y + (uKind == 5 ? uFront * aColour.z : vec3(0.));
    gl_Position = uSeeing * vec4(vPlace, 1.);
    if (uNear > 0.)
    {
        vec4 near = uSeeing * vec4(vPlace + normalize(uEye - vPlace) * uNear, 1.);
        gl_Position.z = near.z / near.w * gl_Position.w;
    }
}
";

    private const string SheetFragment = @"#version 330 core
uniform sampler2D uTex, uLight;
uniform float uBlue;            // 1: the light of its windows is blue
uniform int uKind, uPart;       // kind 0 a picture, 1 the cut side of cardboard, 2 a shadow, 3 a light, 4 the bare back, 5 a body; part 0 what is solid, 1 the soft rest, 2 all
uniform float uStrength, uLighter, uSeen, uWave, uMostHaze, uPixel;
uniform vec3 uEye, uHaze, uGlow;
in vec2 vUv;
in vec3 vPlace;
in vec3 vOut;
in vec3 vColour;
out vec4 oColour;
" + Pencil + Border + @"
// The warm light becomes blue; the ink over it stays.
vec3 blued(vec3 paint, float light)
{
    float bright = dot(paint, vec3(.30, .59, .11));
    return mix(paint, mix(vec3(.10, .12, .30), vec3(.42, .76, 1.), smoothstep(.15, .85, bright)) , light * uBlue);
}
void main()
{
    if (uKind == 2)
    {
        vec2 q = vUv * 2. - 1.;
        float s = (1. - smoothstep(.25, 1., length(q))) * uStrength;
        oColour = vec4(vec3(.04, .09, .10) * s, s);
        return;
    }
    if (uKind == 3)
    {
        if (uPart == 0) discard;
        vec2 q = vUv * 2. - 1.;
        float s = pow(max(0., 1. - length(q)), 1.6) * uStrength;
        oColour = vec4(uGlow * s, s * .35);
        return;
    }
    vec4 c;
    if (uKind == 1)
    {
        if (uPart == 1) discard;
        vec3 n = normalize(vOut);
        float light = .74 + .22 * n.y - .12 * n.x;
        // Strokes of a crayon over the cardboard.
        float stroke = sin(vPlace.y * .16 + (vPlace.x + vPlace.z) * .11 + sin(vPlace.y * .031) * 2.) * .5 + sin(vPlace.y * .41 - (vPlace.x - vPlace.z) * .23) * .5;
        vec3 paint = mix(vColour, vec3(.93, .84, .68), .16 + .12 * stroke);
        c = vec4(paint * light, 1.);
    }
    else if (uKind == 5)
    {
        // On the picture: across (2 more where it is round, 4 more where it is only ink) and down; then the way out to the front.
        vec3 n = normalize(vOut), to = uEye - vPlace;
        float far = length(to), see = dot(n, to / far), across = vColour.x;
        float change = max(length(vec2(dFdx(see), dFdy(see))), 1e-5);
        vec4 p = texture(uTex, vec2(across < 2. ? across : across < 4. ? across - 2. : across - 6., vColour.y));
        bool isBlown = across >= 5.5, isRound = isBlown || across >= 1.5 && across < 3.5;
        if (uPart == 1 || see < (isRound ? -.2 : 0.)) discard;
        vec3 paint = p.a < .1 ? vec3(.93, .84, .68) : p.rgb / p.a;
        if (uBlue > 0. && across < 4.) paint = blued(paint, texture(uLight, vec2(across < 2. ? across : across - 2., vColour.y)).a);
        if (isBlown)
        {
            // Past its front the picture would be drawn out long: only its colours go on, with strokes of a crayon.
            vec4 soft = textureLod(uTex, vec2(across - 6., vColour.y), 5.);
            float stroke = sin(vPlace.y * .16 + (vPlace.x + vPlace.z) * .11 + sin(vPlace.y * .031) * 2.) * .5 + sin(vPlace.y * .41 - (vPlace.x - vPlace.z) * .23) * .5;
            paint = mix(soft.rgb / max(soft.a, .05) * (1. + .05 * stroke), paint, smoothstep(.42, .66, abs(vColour.z)));
        }
        paint *= .89 + .12 * n.y + .09 * dot(n.xz, vec2(-.6, .8));
        float wide = 13. / (far * uPixel);          // the ink line, in points of the screen
        if (isRound) paint = mix(paint, vec3(.12, .07, .09), 1. - smoothstep(wide * .75, wide * 1.15, max(see, 0.) / change));
        if (across >= 3.5 && !isBlown) paint = vec3(.12, .07, .09);
        c = vec4(paint, 1.);
    }
    else
    {
        c = texture(uTex, vUv);
        if (uBlue > 0. && uKind == 0 && c.a > .01) c.rgb = blued(c.rgb / c.a, texture(uLight, vUv).a) * c.a;
        if (uKind == 4)
        {
            // Brown cardboard; the ink of the front has come through a little.
            float ink = dot(c.rgb, vec3(.30, .59, .11)) / max(c.a, .001);
            vec3 board = vec3(.83, .72, .55) * (.97 + .03 * sin(vPlace.y * .5));
            c = vec4(mix(board * .55, board, smoothstep(.05, .6, ink)) * c.a, c.a);
        }
        if (uPart == 0 && c.a < .92 || uPart == 1 && (c.a >= .92 || c.a < .004)) discard;
    }
    float a = max(c.a, .001);
    vec3 plain = c.rgb / a;
    plain = coloured(plain, vPlace.x, vPlace.z + vPlace.y * .8);
    plain = mix(plain, vec3(1., .97, .90), uLighter);
    plain = mix(plain, uHaze, min(uMostHaze, smoothstep(6000., 17000., length(vPlace - uEye))));
    oColour = vec4(plain * c.a, c.a) * uStrength;
}
";
}
