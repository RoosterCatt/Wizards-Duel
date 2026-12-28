using System;

namespace ArcanaDuel.Render.Gl;

/// <summary>
/// Thin binding to the OpenGL core entry points this engine needs (the game itself: 3.3).
/// Entry points are loaded by name through a resolver (wglGetProcAddress with an
/// opengl32.dll fallback for the GL 1.1 names) as <c>delegate* unmanaged</c> pointers.
/// A missing entry point throws, naming it.
/// M1 loads only what the triangle path needs; M2 adds more fields and one more Load line each.
/// </summary>
internal static unsafe class Gl
{
    // ---- GL enums used in M1 ----
    public const uint FRAGMENT_SHADER = 0x8B30;
    public const uint VERTEX_SHADER = 0x8B31;
    public const uint COMPILE_STATUS = 0x8B81;
    public const uint LINK_STATUS = 0x8B82;
    public const uint INFO_LOG_LENGTH = 0x8B84;

    public const uint ARRAY_BUFFER = 0x8892;
    public const uint ELEMENT_ARRAY_BUFFER = 0x8893;
    public const uint STATIC_DRAW = 0x88E4;

    public const uint FLOAT = 0x1406;
    public const uint UNSIGNED_INT = 0x1405;
    public const uint UNSIGNED_BYTE = 0x1401;

    public const uint FRAMEBUFFER = 0x8D40;
    public const uint COLOR_ATTACHMENT0 = 0x8CE0;
    public const uint DEPTH_ATTACHMENT = 0x8D00;
    public const uint RENDERBUFFER = 0x8D41;
    public const uint DEPTH_COMPONENT24 = 0x81A6;
    public const uint FRAMEBUFFER_COMPLETE = 0x8CD5;

    public const uint TEXTURE_2D = 0x0DE1;
    public const uint RGBA8 = 0x8058;
    public const uint RGBA = 0x1908;
    public const uint BGRA = 0x80E1;
    public const uint TEXTURE_MIN_FILTER = 0x2801;
    public const uint TEXTURE_MAG_FILTER = 0x2800;
    public const uint TEXTURE_WRAP_S = 0x2802;
    public const uint TEXTURE_WRAP_T = 0x2803;
    public const uint CLAMP_TO_EDGE = 0x812F;
    public const uint CLAMP_TO_BORDER = 0x812D;
    public const uint TEXTURE_BORDER_COLOR = 0x1004;
    public const uint LINEAR = 0x2601;
    public const uint NEAREST = 0x2600;

    public const uint DEPTH_COMPONENT = 0x1902;
    public const uint DEPTH_COMPONENT32F = 0x8CAC;
    public const uint TEXTURE0 = 0x84C0;
    public const uint NONE = 0;

    // ---- E1 (Block 3): HDR, MSAA resolve, timer queries ----
    public const uint RGBA16F = 0x881A;
    public const uint HALF_FLOAT = 0x140B;
    public const uint READ_FRAMEBUFFER = 0x8CA8;
    public const uint DRAW_FRAMEBUFFER = 0x8CA9;
    public const uint MAX_SAMPLES = 0x8D57;
    public const uint TIMESTAMP = 0x8E28;
    public const uint QUERY_RESULT = 0x8866;
    public const uint QUERY_RESULT_AVAILABLE = 0x8867;

    public const uint COLOR_BUFFER_BIT = 0x00004000;
    public const uint DEPTH_BUFFER_BIT = 0x00000100;
    public const uint DEPTH_TEST = 0x0B71;
    public const uint CULL_FACE = 0x0B44;
    public const uint FRONT = 0x0404;
    public const uint BACK = 0x0405;
    public const uint CW = 0x0900;
    public const uint CCW = 0x0901;
    public const uint LEQUAL = 0x0203;

    public const uint TRIANGLES = 0x0004;
    public const uint NO_ERROR = 0;
    public const uint VENDOR = 0x1F00;
    public const uint RENDERER = 0x1F01;
    public const uint VERSION = 0x1F02;

    public const uint PACK_ALIGNMENT = 0x0D05;
    public const uint UNPACK_ALIGNMENT = 0x0CF5;

    public const uint DEBUG_OUTPUT = 0x92E0;
    public const uint DEBUG_OUTPUT_SYNCHRONOUS = 0x8242;
    public const uint DEBUG_SEVERITY_HIGH = 0x9146;
    public const uint DEBUG_SEVERITY_MEDIUM = 0x9147;
    public const uint DEBUG_SEVERITY_LOW = 0x9148;
    public const uint DEBUG_SEVERITY_NOTIFICATION = 0x826B;
    public const uint DEBUG_TYPE_ERROR = 0x824C;
    public const uint DEBUG_TYPE_PERFORMANCE = 0x8250;
    public const uint DONT_CARE = 0x1100;
    public const uint TRUE = 1;
    public const uint FALSE = 0;

    // ---- Draw2D (Canvas2D batcher): blending, scissor, single-channel textures, dynamic buffers ----
    public const uint BLEND = 0x0BE2;
    public const uint SCISSOR_TEST = 0x0C11;
    public const uint ONE = 1;
    public const uint ONE_MINUS_SRC_ALPHA = 0x0303;
    public const uint R8 = 0x8229;
    public const uint RED = 0x1903;
    public const uint DYNAMIC_DRAW = 0x88E8;

    // ---- the paper world of career mode in three dimensions ----
    public const uint LINEAR_MIPMAP_LINEAR = 0x2703;
    public const uint REPEAT = 0x2901;
    public const uint MIRRORED_REPEAT = 0x8370;
    public const uint TEXTURE_MAX_ANISOTROPY = 0x84FE;
    public const uint FRAMEBUFFER_BINDING = 0x8CA6;
    public const uint R32F = 0x822E;

    // ---- function pointers ----
    public static delegate* unmanaged<uint, uint> glCreateShader;
    public static delegate* unmanaged<uint, int, byte**, int*, void> glShaderSource;
    public static delegate* unmanaged<uint, void> glCompileShader;
    public static delegate* unmanaged<uint, uint, int*, void> glGetShaderiv;
    public static delegate* unmanaged<uint, int, int*, byte*, void> glGetShaderInfoLog;
    public static delegate* unmanaged<uint, void> glDeleteShader;

    public static delegate* unmanaged<uint> glCreateProgram;
    public static delegate* unmanaged<uint, uint, void> glAttachShader;
    public static delegate* unmanaged<uint, uint, void> glDetachShader;
    public static delegate* unmanaged<uint, void> glLinkProgram;
    public static delegate* unmanaged<uint, uint, int*, void> glGetProgramiv;
    public static delegate* unmanaged<uint, int, int*, byte*, void> glGetProgramInfoLog;
    public static delegate* unmanaged<uint, void> glUseProgram;
    public static delegate* unmanaged<uint, void> glDeleteProgram;
    public static delegate* unmanaged<uint, byte*, int> glGetUniformLocation;
    public static delegate* unmanaged<int, int, byte, float*, void> glUniformMatrix4fv;
    public static delegate* unmanaged<int, float, void> glUniform1f;
    public static delegate* unmanaged<int, float, float, void> glUniform2f;
    public static delegate* unmanaged<int, int, void> glUniform1i;
    public static delegate* unmanaged<int, float, float, float, void> glUniform3f;
    public static delegate* unmanaged<int, float, float, float, float, void> glUniform4f;
    public static delegate* unmanaged<int, int, float*, void> glUniform3fv;

    public static delegate* unmanaged<int, uint*, void> glGenVertexArrays;
    public static delegate* unmanaged<uint, void> glBindVertexArray;
    public static delegate* unmanaged<int, uint*, void> glDeleteVertexArrays;

    public static delegate* unmanaged<int, uint*, void> glGenBuffers;
    public static delegate* unmanaged<uint, uint, void> glBindBuffer;
    public static delegate* unmanaged<uint, nint, void*, uint, void> glBufferData;
    public static delegate* unmanaged<int, uint*, void> glDeleteBuffers;

    public static delegate* unmanaged<uint, void> glEnableVertexAttribArray;
    public static delegate* unmanaged<uint, int, uint, byte, int, void*, void> glVertexAttribPointer;
    public static delegate* unmanaged<uint, int, uint, int, void*, void> glVertexAttribIPointer;

    public static delegate* unmanaged<int, uint*, void> glGenFramebuffers;
    public static delegate* unmanaged<uint, uint, void> glBindFramebuffer;
    public static delegate* unmanaged<uint, uint, uint, uint, int, void> glFramebufferTexture2D;
    public static delegate* unmanaged<uint, uint, uint, uint, void> glFramebufferRenderbuffer;
    public static delegate* unmanaged<uint, uint> glCheckFramebufferStatus;
    public static delegate* unmanaged<int, uint*, void> glDeleteFramebuffers;

    public static delegate* unmanaged<int, uint*, void> glGenRenderbuffers;
    public static delegate* unmanaged<uint, uint, void> glBindRenderbuffer;
    public static delegate* unmanaged<uint, uint, int, int, void> glRenderbufferStorage;
    public static delegate* unmanaged<int, uint*, void> glDeleteRenderbuffers;

    public static delegate* unmanaged<int, uint*, void> glGenTextures;
    public static delegate* unmanaged<uint, uint, void> glBindTexture;
    public static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> glTexImage2D;
    public static delegate* unmanaged<uint, uint, int, void> glTexParameteri;
    public static delegate* unmanaged<int, uint*, void> glDeleteTextures;

    public static delegate* unmanaged<uint, void> glActiveTexture;
    public static delegate* unmanaged<uint, void> glDrawBuffer;
    public static delegate* unmanaged<uint, void> glReadBuffer;
    public static delegate* unmanaged<uint, uint, float*, void> glTexParameterfv;
    public static delegate* unmanaged<int, int, int, int, void> glViewport;
    public static delegate* unmanaged<float, float, float, float, void> glClearColor;
    public static delegate* unmanaged<uint, void> glClear;
    public static delegate* unmanaged<uint, int, uint, void*, void> glDrawElements;
    public static delegate* unmanaged<uint, int, int, void> glDrawArrays;
    public static delegate* unmanaged<int, int, int, int, uint, uint, void*, void> glReadPixels;
    public static delegate* unmanaged<uint, int, void> glPixelStorei;

    public static delegate* unmanaged<uint> glGetError;
    public static delegate* unmanaged<uint, byte*> glGetString;
    public static delegate* unmanaged<uint, void> glEnable;
    public static delegate* unmanaged<uint, void> glDisable;
    public static delegate* unmanaged<uint, void> glCullFace;
    public static delegate* unmanaged<uint, void> glFrontFace;
    public static delegate* unmanaged<uint, void> glDepthFunc;

    public static delegate* unmanaged<nint, void*, void> glDebugMessageCallback;
    public static delegate* unmanaged<uint, uint, uint, int, uint*, byte, void> glDebugMessageControl;

    // ---- E1 (Block 3): MSAA resolve + GPU timer queries ----
    public static delegate* unmanaged<uint, int, uint, int, int, void> glRenderbufferStorageMultisample;
    public static delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void> glBlitFramebuffer;
    public static delegate* unmanaged<int, uint*, void> glGenQueries;
    public static delegate* unmanaged<int, uint*, void> glDeleteQueries;
    public static delegate* unmanaged<uint, uint, void> glQueryCounter;
    public static delegate* unmanaged<uint, uint, ulong*, void> glGetQueryObjectui64v;
    public static delegate* unmanaged<uint, uint, int*, void> glGetQueryObjectiv;

    // ---- Draw2D (Canvas2D batcher) ----
    public static delegate* unmanaged<uint, uint, void> glBlendFunc;
    public static delegate* unmanaged<int, int, int, int, void> glScissor;
    public static delegate* unmanaged<uint, nint, nint, void*, void> glBufferSubData;
    public static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> glTexSubImage2D;

    public static delegate* unmanaged<uint, void> glGenerateMipmap;
    public static delegate* unmanaged<uint, int*, void> glGetIntegerv;
    public static delegate* unmanaged<byte, void> glDepthMask;

    private static bool _loaded;

    /// <summary>Load all M1 entry points through the given resolver. Idempotent.</summary>
    public static void Load(Func<string, nint> getProc)
    {
        if (_loaded) return;

        glCreateShader = (delegate* unmanaged<uint, uint>)R(getProc, "glCreateShader");
        glShaderSource = (delegate* unmanaged<uint, int, byte**, int*, void>)R(getProc, "glShaderSource");
        glCompileShader = (delegate* unmanaged<uint, void>)R(getProc, "glCompileShader");
        glGetShaderiv = (delegate* unmanaged<uint, uint, int*, void>)R(getProc, "glGetShaderiv");
        glGetShaderInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)R(getProc, "glGetShaderInfoLog");
        glDeleteShader = (delegate* unmanaged<uint, void>)R(getProc, "glDeleteShader");

        glCreateProgram = (delegate* unmanaged<uint>)R(getProc, "glCreateProgram");
        glAttachShader = (delegate* unmanaged<uint, uint, void>)R(getProc, "glAttachShader");
        glDetachShader = (delegate* unmanaged<uint, uint, void>)R(getProc, "glDetachShader");
        glLinkProgram = (delegate* unmanaged<uint, void>)R(getProc, "glLinkProgram");
        glGetProgramiv = (delegate* unmanaged<uint, uint, int*, void>)R(getProc, "glGetProgramiv");
        glGetProgramInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)R(getProc, "glGetProgramInfoLog");
        glUseProgram = (delegate* unmanaged<uint, void>)R(getProc, "glUseProgram");
        glDeleteProgram = (delegate* unmanaged<uint, void>)R(getProc, "glDeleteProgram");
        glGetUniformLocation = (delegate* unmanaged<uint, byte*, int>)R(getProc, "glGetUniformLocation");
        glUniformMatrix4fv = (delegate* unmanaged<int, int, byte, float*, void>)R(getProc, "glUniformMatrix4fv");
        glUniform1f = (delegate* unmanaged<int, float, void>)R(getProc, "glUniform1f");
        glUniform2f = (delegate* unmanaged<int, float, float, void>)R(getProc, "glUniform2f");
        glUniform1i = (delegate* unmanaged<int, int, void>)R(getProc, "glUniform1i");
        glUniform3f = (delegate* unmanaged<int, float, float, float, void>)R(getProc, "glUniform3f");
        glUniform4f = (delegate* unmanaged<int, float, float, float, float, void>)R(getProc, "glUniform4f");
        glUniform3fv = (delegate* unmanaged<int, int, float*, void>)R(getProc, "glUniform3fv");

        glGenVertexArrays = (delegate* unmanaged<int, uint*, void>)R(getProc, "glGenVertexArrays");
        glBindVertexArray = (delegate* unmanaged<uint, void>)R(getProc, "glBindVertexArray");
        glDeleteVertexArrays = (delegate* unmanaged<int, uint*, void>)R(getProc, "glDeleteVertexArrays");

        glGenBuffers = (delegate* unmanaged<int, uint*, void>)R(getProc, "glGenBuffers");
        glBindBuffer = (delegate* unmanaged<uint, uint, void>)R(getProc, "glBindBuffer");
        glBufferData = (delegate* unmanaged<uint, nint, void*, uint, void>)R(getProc, "glBufferData");
        glDeleteBuffers = (delegate* unmanaged<int, uint*, void>)R(getProc, "glDeleteBuffers");

        glEnableVertexAttribArray = (delegate* unmanaged<uint, void>)R(getProc, "glEnableVertexAttribArray");
        glVertexAttribPointer = (delegate* unmanaged<uint, int, uint, byte, int, void*, void>)R(getProc, "glVertexAttribPointer");
        glVertexAttribIPointer = (delegate* unmanaged<uint, int, uint, int, void*, void>)R(getProc, "glVertexAttribIPointer");

        glGenFramebuffers = (delegate* unmanaged<int, uint*, void>)R(getProc, "glGenFramebuffers");
        glBindFramebuffer = (delegate* unmanaged<uint, uint, void>)R(getProc, "glBindFramebuffer");
        glFramebufferTexture2D = (delegate* unmanaged<uint, uint, uint, uint, int, void>)R(getProc, "glFramebufferTexture2D");
        glFramebufferRenderbuffer = (delegate* unmanaged<uint, uint, uint, uint, void>)R(getProc, "glFramebufferRenderbuffer");
        glCheckFramebufferStatus = (delegate* unmanaged<uint, uint>)R(getProc, "glCheckFramebufferStatus");
        glDeleteFramebuffers = (delegate* unmanaged<int, uint*, void>)R(getProc, "glDeleteFramebuffers");

        glGenRenderbuffers = (delegate* unmanaged<int, uint*, void>)R(getProc, "glGenRenderbuffers");
        glBindRenderbuffer = (delegate* unmanaged<uint, uint, void>)R(getProc, "glBindRenderbuffer");
        glRenderbufferStorage = (delegate* unmanaged<uint, uint, int, int, void>)R(getProc, "glRenderbufferStorage");
        glDeleteRenderbuffers = (delegate* unmanaged<int, uint*, void>)R(getProc, "glDeleteRenderbuffers");

        glGenTextures = (delegate* unmanaged<int, uint*, void>)R(getProc, "glGenTextures");
        glBindTexture = (delegate* unmanaged<uint, uint, void>)R(getProc, "glBindTexture");
        glTexImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)R(getProc, "glTexImage2D");
        glTexParameteri = (delegate* unmanaged<uint, uint, int, void>)R(getProc, "glTexParameteri");
        glDeleteTextures = (delegate* unmanaged<int, uint*, void>)R(getProc, "glDeleteTextures");

        glActiveTexture = (delegate* unmanaged<uint, void>)R(getProc, "glActiveTexture");
        glDrawBuffer = (delegate* unmanaged<uint, void>)R(getProc, "glDrawBuffer");
        glReadBuffer = (delegate* unmanaged<uint, void>)R(getProc, "glReadBuffer");
        glTexParameterfv = (delegate* unmanaged<uint, uint, float*, void>)R(getProc, "glTexParameterfv");
        glViewport = (delegate* unmanaged<int, int, int, int, void>)R(getProc, "glViewport");
        glClearColor = (delegate* unmanaged<float, float, float, float, void>)R(getProc, "glClearColor");
        glClear = (delegate* unmanaged<uint, void>)R(getProc, "glClear");
        glDrawElements = (delegate* unmanaged<uint, int, uint, void*, void>)R(getProc, "glDrawElements");
        glDrawArrays = (delegate* unmanaged<uint, int, int, void>)R(getProc, "glDrawArrays");
        glReadPixels = (delegate* unmanaged<int, int, int, int, uint, uint, void*, void>)R(getProc, "glReadPixels");
        glPixelStorei = (delegate* unmanaged<uint, int, void>)R(getProc, "glPixelStorei");

        glGetError = (delegate* unmanaged<uint>)R(getProc, "glGetError");
        glGetString = (delegate* unmanaged<uint, byte*>)R(getProc, "glGetString");
        glEnable = (delegate* unmanaged<uint, void>)R(getProc, "glEnable");
        glDisable = (delegate* unmanaged<uint, void>)R(getProc, "glDisable");
        glCullFace = (delegate* unmanaged<uint, void>)R(getProc, "glCullFace");
        glFrontFace = (delegate* unmanaged<uint, void>)R(getProc, "glFrontFace");
        glDepthFunc = (delegate* unmanaged<uint, void>)R(getProc, "glDepthFunc");

        glDebugMessageCallback = (delegate* unmanaged<nint, void*, void>)Find(getProc, "glDebugMessageCallback");
        glDebugMessageControl = (delegate* unmanaged<uint, uint, uint, int, uint*, byte, void>)Find(getProc, "glDebugMessageControl");

        glRenderbufferStorageMultisample = (delegate* unmanaged<uint, int, uint, int, int, void>)R(getProc, "glRenderbufferStorageMultisample");
        glBlitFramebuffer = (delegate* unmanaged<int, int, int, int, int, int, int, int, uint, uint, void>)R(getProc, "glBlitFramebuffer");
        glGenQueries = (delegate* unmanaged<int, uint*, void>)R(getProc, "glGenQueries");
        glDeleteQueries = (delegate* unmanaged<int, uint*, void>)R(getProc, "glDeleteQueries");
        glQueryCounter = (delegate* unmanaged<uint, uint, void>)R(getProc, "glQueryCounter");
        glGetQueryObjectui64v = (delegate* unmanaged<uint, uint, ulong*, void>)R(getProc, "glGetQueryObjectui64v");
        glGetQueryObjectiv = (delegate* unmanaged<uint, uint, int*, void>)R(getProc, "glGetQueryObjectiv");

        glBlendFunc = (delegate* unmanaged<uint, uint, void>)R(getProc, "glBlendFunc");
        glScissor = (delegate* unmanaged<int, int, int, int, void>)R(getProc, "glScissor");
        glBufferSubData = (delegate* unmanaged<uint, nint, nint, void*, void>)R(getProc, "glBufferSubData");
        glTexSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)R(getProc, "glTexSubImage2D");

        glGenerateMipmap = (delegate* unmanaged<uint, void>)R(getProc, "glGenerateMipmap");
        glGetIntegerv = (delegate* unmanaged<uint, int*, void>)R(getProc, "glGetIntegerv");
        glDepthMask = (delegate* unmanaged<byte, void>)R(getProc, "glDepthMask");

        _loaded = true;
    }

    private static nint R(Func<string, nint> getProc, string name) => Find(getProc, name);

    /// <summary>Where a function of the driver is. The two of the debug output came with OpenGL 4.3 and are only for our tests: 0 without them.</summary>
    internal static nint Find(Func<string, nint> getProc, string name)
    {
        nint p = getProc(name);
        if (p == 0 && !name.StartsWith("glDebug", StringComparison.Ordinal))
            throw new InvalidOperationException($"OpenGL entry point not found: {name}");
        return p;
    }

    /// <summary>Read a glGetString value as a managed string.</summary>
    public static string GetStringValue(uint name)
    {
        byte* p = glGetString(name);
        if (p == null) return "";
        int len = 0;
        while (p[len] != 0) len++;
        return System.Text.Encoding.ASCII.GetString(p, len);
    }
}
