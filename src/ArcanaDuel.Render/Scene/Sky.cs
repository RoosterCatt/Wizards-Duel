using System;
using System.Numerics;
using ArcanaDuel.Render.Frame;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// A painted sky drawn behind the scene (spec: never flat beige). A fullscreen pass that
/// reconstructs the world-space view ray per pixel from the inverse view-projection and
/// paints a vertical gradient (warm low horizon → cooler high zenith) with a soft sun glow
/// and a few procedural clouds (deterministic fbm of the ray direction — no clock, so the
/// frame stays byte-identical). Outputs linear HDR into the scene buffer, so it goes through
/// the same bloom + tone map + grade as the rest of the frame.
///
/// Draw it first in the HDR pass with DEPTH_TEST disabled (which also disables depth writes),
/// so opaque geometry drawn afterwards overwrites it wherever the scene is in front.
/// </summary>
public sealed unsafe class Sky : IDisposable
{
    private readonly GlProgram _program;
    private readonly int _uInvViewProj, _uCamPos, _uSunDir, _uSunColor;
    private readonly int _uHorizon, _uZenith, _uCloudColor, _uCloudAmount;

    public Sky()
    {
        _program = new GlProgram(FullscreenTriangle.VertexSource, FragmentSource);
        _uInvViewProj = _program.UniformLocation("uInvViewProj");
        _uCamPos = _program.UniformLocation("uCamPos");
        _uSunDir = _program.UniformLocation("uSunDir");
        _uSunColor = _program.UniformLocation("uSunColor");
        _uHorizon = _program.UniformLocation("uHorizon");
        _uZenith = _program.UniformLocation("uZenith");
        _uCloudColor = _program.UniformLocation("uCloudColor");
        _uCloudAmount = _program.UniformLocation("uCloudAmount");
    }

    /// <summary>
    /// Draw the sky. <paramref name="fs"/> is the frame graph's shared fullscreen triangle.
    /// Caller has already disabled DEPTH_TEST and face culling and bound the scene framebuffer.
    /// </summary>
    public void Draw(FullscreenTriangle fs, Matrix4x4 invViewProj, in Camera camera, in PainterlySettings s)
    {
        _program.Use();
        Gl.Gl.glUniformMatrix4fv(_uInvViewProj, 1, 0, (float*)&invViewProj);
        Gl.Gl.glUniform3f(_uCamPos, camera.Eye.X, camera.Eye.Y, camera.Eye.Z);
        Vector3 sun = Vector3.Normalize(s.SunDirection);
        Gl.Gl.glUniform3f(_uSunDir, sun.X, sun.Y, sun.Z);
        Gl.Gl.glUniform3f(_uSunColor, s.SunColor.X, s.SunColor.Y, s.SunColor.Z);
        Gl.Gl.glUniform3f(_uHorizon, s.SkyHorizon.X, s.SkyHorizon.Y, s.SkyHorizon.Z);
        Gl.Gl.glUniform3f(_uZenith, s.SkyZenith.X, s.SkyZenith.Y, s.SkyZenith.Z);
        Gl.Gl.glUniform3f(_uCloudColor, s.CloudColor.X, s.CloudColor.Y, s.CloudColor.Z);
        Gl.Gl.glUniform1f(_uCloudAmount, s.CloudAmount);
        fs.Draw();
    }

    public void Dispose() => _program.Dispose();

    private const string FragmentSource = @"#version 450 core
in vec2 vUv;
uniform mat4 uInvViewProj;
uniform vec3 uCamPos;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform vec3 uHorizon;
uniform vec3 uZenith;
uniform vec3 uCloudColor;
uniform float uCloudAmount;
out vec4 FragColor;

float h2(vec2 p){ p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
float n2(vec2 p){
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = h2(i), b = h2(i + vec2(1,0)), c = h2(i + vec2(0,1)), d = h2(i + vec2(1,1));
    return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}
float fbm(vec2 p){
    float v = 0.0, a = 0.5;
    for (int i = 0; i < 5; i++) { v += a * n2(p); p *= 2.0; a *= 0.5; }
    return v;
}

void main()
{
    // Reconstruct the world-space ray for this pixel from the inverse view-projection.
    vec4 clip = vec4(vUv * 2.0 - 1.0, 1.0, 1.0);   // far plane
    vec4 wp = uInvViewProj * clip;
    vec3 world = wp.xyz / wp.w;
    vec3 ray = normalize(world - uCamPos);
    float up = clamp(ray.y * 0.5 + 0.5, 0.0, 1.0);

    // Vertical gradient: warm low horizon -> cool high zenith (warm band hugging the horizon, blue by ~35 degrees up).
    float t = smoothstep(0.0, 0.6, ray.y);
    vec3 sky = mix(uHorizon, uZenith, t);
    sky += uHorizon * 0.25 * pow(1.0 - up, 3.0);     // extra warmth hugging the horizon

    // Sun: a tight disc plus a broad glow.
    float sd = max(dot(ray, normalize(uSunDir)), 0.0);
    sky += uSunColor * pow(sd, 48.0) * 1.5;
    sky += uSunColor * 0.18 * pow(sd, 6.0);

    // A few soft clouds above the horizon (deterministic fbm of the ray direction).
    if (ray.y > 0.02)
    {
        vec2 uv = ray.xz / (ray.y + 0.15) * 1.2;
        float c = fbm(uv * 1.5);
        c = smoothstep(0.55 - uCloudAmount * 0.4, 0.95, c);
        c *= smoothstep(0.02, 0.35, ray.y) * uCloudAmount;
        vec3 lit = mix(uCloudColor * 0.5, uCloudColor, up);   // darker undersides
        sky = mix(sky, lit, c);
    }

    FragColor = vec4(max(sky, vec3(0.0)), 1.0);
}
";
}
