using System;
using System.Text;

namespace ArcanaDuel.Render.Gl;

/// <summary>A compiled + linked shader program. Info logs are surfaced on failure.</summary>
public sealed unsafe class GlProgram : IDisposable
{
    public uint Handle { get; }
    private bool _disposed;

    public GlProgram(string vertexSource, string fragmentSource)
    {
        uint vs = Compile(Gl.VERTEX_SHADER, vertexSource);
        uint fs;
        try
        {
            fs = Compile(Gl.FRAGMENT_SHADER, fragmentSource);
        }
        catch
        {
            Gl.glDeleteShader(vs);
            throw;
        }

        Handle = Gl.glCreateProgram();
        Gl.glAttachShader(Handle, vs);
        Gl.glAttachShader(Handle, fs);
        Gl.glLinkProgram(Handle);

        int status;
        Gl.glGetProgramiv(Handle, Gl.LINK_STATUS, &status);

        Gl.glDetachShader(Handle, vs);
        Gl.glDetachShader(Handle, fs);
        Gl.glDeleteShader(vs);
        Gl.glDeleteShader(fs);

        if (status == 0)
        {
            string log = GetProgramLog(Handle);
            Gl.glDeleteProgram(Handle);
            throw new InvalidOperationException("Shader link failed:\n" + log);
        }
    }

    public void Use() => Gl.glUseProgram(Handle);

    public int UniformLocation(string name)
    {
        Span<byte> bytes = stackalloc byte[Encoding.ASCII.GetByteCount(name) + 1];
        int n = Encoding.ASCII.GetBytes(name, bytes);
        bytes[n] = 0;
        fixed (byte* p = bytes)
            return Gl.glGetUniformLocation(Handle, p);
    }

    private static uint Compile(uint type, string source)
    {
        uint shader = Gl.glCreateShader(type);
        byte[] utf8 = Encoding.UTF8.GetBytes(source);
        fixed (byte* src = utf8)
        {
            byte* srcPtr = src;
            int len = utf8.Length;
            Gl.glShaderSource(shader, 1, &srcPtr, &len);
        }
        Gl.glCompileShader(shader);

        int status;
        Gl.glGetShaderiv(shader, Gl.COMPILE_STATUS, &status);
        if (status == 0)
        {
            string log = GetShaderLog(shader);
            Gl.glDeleteShader(shader);
            string kind = type == Gl.VERTEX_SHADER ? "vertex" : "fragment";
            throw new InvalidOperationException($"{kind} shader compile failed:\n{log}");
        }
        return shader;
    }

    private static string GetShaderLog(uint shader)
    {
        int len;
        Gl.glGetShaderiv(shader, Gl.INFO_LOG_LENGTH, &len);
        if (len <= 0) return "(no log)";
        byte[] buf = new byte[len];
        fixed (byte* p = buf)
            Gl.glGetShaderInfoLog(shader, len, null, p);
        return Encoding.ASCII.GetString(buf).TrimEnd('\0', '\n');
    }

    private static string GetProgramLog(uint program)
    {
        int len;
        Gl.glGetProgramiv(program, Gl.INFO_LOG_LENGTH, &len);
        if (len <= 0) return "(no log)";
        byte[] buf = new byte[len];
        fixed (byte* p = buf)
            Gl.glGetProgramInfoLog(program, len, null, p);
        return Encoding.ASCII.GetString(buf).TrimEnd('\0', '\n');
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Gl.glDeleteProgram(Handle);
    }
}
