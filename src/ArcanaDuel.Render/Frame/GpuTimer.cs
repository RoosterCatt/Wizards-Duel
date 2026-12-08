using System;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Frame;

/// <summary>
/// Measures GPU frame time with ARB_timer_query: a GL_TIMESTAMP is written at
/// <see cref="Begin"/> and <see cref="End"/>, and <see cref="ResolveMilliseconds"/>
/// returns the elapsed GPU time between them. The query ids are reused every frame
/// (no per-frame allocation). <see cref="ResolveMilliseconds"/> blocks until the
/// timestamps are ready (glGetQueryObjectui64v with GL_QUERY_RESULT).
/// </summary>
public sealed unsafe class GpuTimer : IDisposable
{
    private uint _startQuery;
    private uint _endQuery;
    private bool _disposed;

    public GpuTimer()
    {
        uint s, e;
        Gl.Gl.glGenQueries(1, &s);
        Gl.Gl.glGenQueries(1, &e);
        _startQuery = s;
        _endQuery = e;
    }

    /// <summary>Record the GPU timestamp at the start of the measured work.</summary>
    public void Begin() => Gl.Gl.glQueryCounter(_startQuery, Gl.Gl.TIMESTAMP);

    /// <summary>Record the GPU timestamp at the end of the measured work.</summary>
    public void End() => Gl.Gl.glQueryCounter(_endQuery, Gl.Gl.TIMESTAMP);

    /// <summary>Elapsed GPU time between Begin and End, in milliseconds (blocks until ready).</summary>
    public double ResolveMilliseconds()
    {
        ulong start, end;
        Gl.Gl.glGetQueryObjectui64v(_startQuery, Gl.Gl.QUERY_RESULT, &start);
        Gl.Gl.glGetQueryObjectui64v(_endQuery, Gl.Gl.QUERY_RESULT, &end);
        // Timestamps are in nanoseconds.
        return (end - start) / 1_000_000.0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        uint s = _startQuery, e = _endQuery;
        if (s != 0) Gl.Gl.glDeleteQueries(1, &s);
        if (e != 0) Gl.Gl.glDeleteQueries(1, &e);
        _startQuery = _endQuery = 0;
    }
}
