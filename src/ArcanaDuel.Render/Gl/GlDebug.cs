using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ArcanaDuel.Render.Gl;

/// <summary>One GL debug message recorded by the KHR_debug callback.</summary>
public readonly record struct GlMessage(uint Source, uint Type, uint Id, uint Severity, string Text)
{
    public bool IsError => Type == Gl.DEBUG_TYPE_ERROR;
    public bool IsHighSeverity => Severity == Gl.DEBUG_SEVERITY_HIGH;
}

/// <summary>
/// Enables KHR_debug output and records every message for the lifetime of the scope.
/// Call <see cref="ThrowIfProblem"/> (or inspect <see cref="Messages"/>) to fail a test
/// on any GL error or high-severity message. One scope is current at a time; nesting is not
/// supported (tests run without parallelism).
/// </summary>
public sealed unsafe class GlDebug : IDisposable
{
    private static readonly object Lock = new();
    private static GlDebug? _current;

    private readonly List<GlMessage> _messages = new();
    private bool _disposed;

    public IReadOnlyList<GlMessage> Messages => _messages;

    public GlDebug()
    {
        lock (Lock)
        {
            if (_current != null)
                throw new InvalidOperationException("A GlDebug scope is already active.");
            _current = this;
        }

        Gl.glEnable(Gl.DEBUG_OUTPUT);
        Gl.glEnable(Gl.DEBUG_OUTPUT_SYNCHRONOUS); // callback runs on the calling thread, in order
        Gl.glDebugMessageCallback((nint)(delegate* unmanaged<uint, uint, uint, uint, int, byte*, void*, void>)&Callback, null);
        // Enable all messages.
        Gl.glDebugMessageControl(Gl.DONT_CARE, Gl.DONT_CARE, Gl.DONT_CARE, 0, null, 1);
    }

    /// <summary>True if any recorded message is a GL error or high-severity message.</summary>
    public bool HasProblem()
    {
        foreach (var m in _messages)
            if (m.IsError || m.IsHighSeverity) return true;
        return false;
    }

    /// <summary>Throw with the offending messages if any error or high-severity message was recorded.</summary>
    public void ThrowIfProblem()
    {
        var sb = new StringBuilder();
        foreach (var m in _messages)
        {
            if (m.IsError || m.IsHighSeverity)
                sb.AppendLine($"[sev=0x{m.Severity:X} type=0x{m.Type:X} id={m.Id}] {m.Text}");
        }
        if (sb.Length > 0)
            throw new InvalidOperationException("GL debug reported problems:\n" + sb);
    }

    [UnmanagedCallersOnly]
    private static void Callback(uint source, uint type, uint id, uint severity, int length, byte* message, void* userParam)
    {
        GlDebug? sink = _current;
        if (sink == null) return;
        string text = length > 0 && message != null
            ? Encoding.ASCII.GetString(message, length).TrimEnd('\0', '\n')
            : "";
        sink._messages.Add(new GlMessage(source, type, id, severity, text));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Gl.glDebugMessageCallback(0, null);
        Gl.glDisable(Gl.DEBUG_OUTPUT);
        lock (Lock)
        {
            if (ReferenceEquals(_current, this)) _current = null;
        }
    }
}
