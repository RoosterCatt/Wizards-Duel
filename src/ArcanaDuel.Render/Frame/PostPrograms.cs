using System;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Frame;

/// <summary>Bright-pass: keep only the part of the HDR colour above a soft-knee threshold.</summary>
public sealed unsafe class BrightPassProgram : IDisposable
{
    private readonly GlProgram _p;
    private readonly int _uTex, _uThreshold, _uKnee;

    public BrightPassProgram()
    {
        _p = new GlProgram(FullscreenTriangle.VertexSource, Frag);
        _uTex = _p.UniformLocation("uTex");
        _uThreshold = _p.UniformLocation("uThreshold");
        _uKnee = _p.UniformLocation("uKnee");
    }

    public void Use(int texUnit, float threshold, float knee)
    {
        _p.Use();
        Gl.Gl.glUniform1i(_uTex, texUnit);
        Gl.Gl.glUniform1f(_uThreshold, threshold);
        Gl.Gl.glUniform1f(_uKnee, knee);
    }

    public void Dispose() => _p.Dispose();

    private const string Frag = @"#version 450 core
in vec2 vUv;
uniform sampler2D uTex;
uniform float uThreshold;
uniform float uKnee;
out vec4 FragColor;
void main()
{
    vec3 c = texture(uTex, vUv).rgb;
    float l = max(max(c.r, c.g), c.b);
    float soft = clamp(l - uThreshold + uKnee, 0.0, 2.0 * uKnee);
    soft = soft * soft / (4.0 * uKnee + 1e-5);
    float contrib = max(soft, l - uThreshold) / max(l, 1e-5);
    FragColor = vec4(c * contrib, 1.0);
}
";
}

/// <summary>Separable 9-tap Gaussian blur (one axis per invocation).</summary>
public sealed unsafe class BlurProgram : IDisposable
{
    private readonly GlProgram _p;
    private readonly int _uTex, _uDir;

    public BlurProgram()
    {
        _p = new GlProgram(FullscreenTriangle.VertexSource, Frag);
        _uTex = _p.UniformLocation("uTex");
        _uDir = _p.UniformLocation("uDir");
    }

    public void Use(int texUnit, float dirX, float dirY)
    {
        _p.Use();
        Gl.Gl.glUniform1i(_uTex, texUnit);
        Gl.Gl.glUniform2f(_uDir, dirX, dirY);
    }

    public void Dispose() => _p.Dispose();

    private const string Frag = @"#version 450 core
in vec2 vUv;
uniform sampler2D uTex;
uniform vec2 uDir;    // texel-sized step along one axis
out vec4 FragColor;
void main()
{
    float w0 = 0.227027, w1 = 0.1945946, w2 = 0.1216216, w3 = 0.054054, w4 = 0.016216;
    vec3 c = texture(uTex, vUv).rgb * w0;
    c += texture(uTex, vUv + uDir * 1.0).rgb * w1;
    c += texture(uTex, vUv - uDir * 1.0).rgb * w1;
    c += texture(uTex, vUv + uDir * 2.0).rgb * w2;
    c += texture(uTex, vUv - uDir * 2.0).rgb * w2;
    c += texture(uTex, vUv + uDir * 3.0).rgb * w3;
    c += texture(uTex, vUv - uDir * 3.0).rgb * w3;
    c += texture(uTex, vUv + uDir * 4.0).rgb * w4;
    c += texture(uTex, vUv - uDir * 4.0).rgb * w4;
    FragColor = vec4(c, 1.0);
}
";
}

/// <summary>Composite: scene + bloom, ACES tone map, colour grade, vignette → LDR sRGB.</summary>
public sealed unsafe class CompositeProgram : IDisposable
{
    private readonly GlProgram _p;
    private readonly int _uScene, _uBloom0, _uBloom1, _uBloomIntensity, _uExposure, _uGradeGain, _uVignette;

    public CompositeProgram()
    {
        _p = new GlProgram(FullscreenTriangle.VertexSource, Frag);
        _uScene = _p.UniformLocation("uScene");
        _uBloom0 = _p.UniformLocation("uBloom0");
        _uBloom1 = _p.UniformLocation("uBloom1");
        _uBloomIntensity = _p.UniformLocation("uBloomIntensity");
        _uExposure = _p.UniformLocation("uExposure");
        _uGradeGain = _p.UniformLocation("uGradeGain");
        _uVignette = _p.UniformLocation("uVignette");
    }

    public void Use(int sceneUnit, int bloom0Unit, int bloom1Unit,
        float bloomIntensity, float exposure, System.Numerics.Vector3 gradeGain, float vignette)
    {
        _p.Use();
        Gl.Gl.glUniform1i(_uScene, sceneUnit);
        Gl.Gl.glUniform1i(_uBloom0, bloom0Unit);
        Gl.Gl.glUniform1i(_uBloom1, bloom1Unit);
        Gl.Gl.glUniform1f(_uBloomIntensity, bloomIntensity);
        Gl.Gl.glUniform1f(_uExposure, exposure);
        Gl.Gl.glUniform3f(_uGradeGain, gradeGain.X, gradeGain.Y, gradeGain.Z);
        Gl.Gl.glUniform1f(_uVignette, vignette);
    }

    public void Dispose() => _p.Dispose();

    private const string Frag = @"#version 450 core
in vec2 vUv;
uniform sampler2D uScene;
uniform sampler2D uBloom0;
uniform sampler2D uBloom1;
uniform float uBloomIntensity;
uniform float uExposure;
uniform vec3  uGradeGain;
uniform float uVignette;
out vec4 FragColor;

vec3 aces(vec3 x)
{
    const float a = 2.51, b = 0.03, c = 2.43, d = 0.59, e = 0.14;
    return clamp((x * (a * x + b)) / (x * (c * x + d) + e), 0.0, 1.0);
}

void main()
{
    vec3 scene = texture(uScene, vUv).rgb;
    vec3 bloom = texture(uBloom0, vUv).rgb + texture(uBloom1, vUv).rgb;
    vec3 hdr = (scene + bloom * uBloomIntensity) * uExposure;
    vec3 mapped = aces(hdr);

    // Saturation restore: ACES desaturates near-clip colours and skews saturated red to orange.
    float lum = dot(mapped, vec3(0.2126, 0.7152, 0.0722));
    mapped = max(mix(vec3(lum), mapped, 1.45), 0.0);

    // Contrast / black point: the power curve pulls the lifted toe down (deep blacks) and
    // deepens colour chroma, so near-black stays near-black instead of mid grey.
    mapped = pow(mapped, vec3(1.5)) * uGradeGain;

    vec2 dc = vUv - 0.5;
    float vig = clamp(1.0 - uVignette * dot(dc, dc) * 2.0, 0.0, 1.0);
    mapped *= vig;

    mapped = pow(clamp(mapped, 0.0, 1.0), vec3(1.0 / 2.2));
    FragColor = vec4(mapped, 1.0);
}
";
}

/// <summary>Light FXAA on the LDR composite (edge-directed blend). Native-resolution.</summary>
public sealed unsafe class FxaaProgram : IDisposable
{
    private readonly GlProgram _p;
    private readonly int _uTex, _uTexel;

    public FxaaProgram()
    {
        _p = new GlProgram(FullscreenTriangle.VertexSource, Frag);
        _uTex = _p.UniformLocation("uTex");
        _uTexel = _p.UniformLocation("uTexel");
    }

    public void Use(int texUnit, float texelX, float texelY)
    {
        _p.Use();
        Gl.Gl.glUniform1i(_uTex, texUnit);
        Gl.Gl.glUniform2f(_uTexel, texelX, texelY);
    }

    public void Dispose() => _p.Dispose();

    private const string Frag = @"#version 450 core
in vec2 vUv;
uniform sampler2D uTex;
uniform vec2 uTexel;
out vec4 FragColor;

float luma(vec3 c) { return dot(c, vec3(0.299, 0.587, 0.114)); }

void main()
{
    vec3 rgbM = texture(uTex, vUv).rgb;
    float lM  = luma(rgbM);
    float lNW = luma(texture(uTex, vUv + vec2(-1.0, -1.0) * uTexel).rgb);
    float lNE = luma(texture(uTex, vUv + vec2( 1.0, -1.0) * uTexel).rgb);
    float lSW = luma(texture(uTex, vUv + vec2(-1.0,  1.0) * uTexel).rgb);
    float lSE = luma(texture(uTex, vUv + vec2( 1.0,  1.0) * uTexel).rgb);

    float lMin = min(lM, min(min(lNW, lNE), min(lSW, lSE)));
    float lMax = max(lM, max(max(lNW, lNE), max(lSW, lSE)));

    vec2 dir;
    dir.x = -((lNW + lNE) - (lSW + lSE));
    dir.y =  ((lNW + lSW) - (lNE + lSE));

    float reduce = max((lNW + lNE + lSW + lSE) * 0.25 * 0.125, 1.0 / 128.0);
    float rcp = 1.0 / (min(abs(dir.x), abs(dir.y)) + reduce);
    dir = clamp(dir * rcp, -8.0, 8.0) * uTexel;

    vec3 rgbA = 0.5 * (texture(uTex, vUv + dir * (1.0 / 3.0 - 0.5)).rgb +
                       texture(uTex, vUv + dir * (2.0 / 3.0 - 0.5)).rgb);
    vec3 rgbB = rgbA * 0.5 + 0.25 * (texture(uTex, vUv + dir * -0.5).rgb +
                                     texture(uTex, vUv + dir *  0.5).rgb);
    float lB = luma(rgbB);
    FragColor = vec4((lB < lMin || lB > lMax) ? rgbA : rgbB, 1.0);
}
";
}
