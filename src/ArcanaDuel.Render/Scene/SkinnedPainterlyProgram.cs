using System;
using System.Numerics;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Scene;

/// <summary>
/// The skinned variant of <see cref="PainterlyProgram"/> (spec 2.5 skinned + 2.4 look).
/// Linear-blend matrix-palette skinning (up to 64 bones, 4 weights): the vertex shader
/// blends four bone matrices by weight, skins position and normal, then runs the SAME
/// lighting/outline as the static painterly shader so skinned and static characters match.
///
/// The fragment shader IS <see cref="PainterlyProgram.FragmentSource"/> (one shared string, so
/// the two cannot drift) — only the vertex stage differs (skinning). A static mesh skinned
/// with an identity palette renders byte-identically to the static program (proved by the
/// render tests).
///
/// Matrix convention is the engine's fixed one: System.Numerics row-major matrices uploaded
/// with transpose = GL_FALSE, so the shader's <c>M * vec4(pos,1)</c> equals Transform(pos, M).
/// Palette_i = InverseBind_i * world_i, so the bind pose yields identity matrices.
/// </summary>
public sealed unsafe class SkinnedPainterlyProgram : IDisposable
{
    private readonly GlProgram _program;

    private readonly int _uMvp, _uModel, _uCamPos, _uMode;
    private readonly int _uSunDir, _uSunColor, _uSky, _uGround, _uShadowTint;
    private readonly int _uBaseTint, _uEmission, _uRimColor, _uRimStrength, _uBrush;
    private readonly int _uOutlineColor, _uOutlineWidth;
    private readonly int _uLightVP, _uShadowMap, _uShadowTexel, _uShadowEnabled;
    private readonly int _uFogColor, _uFogDensity, _uFogStart, _uFogHeight, _uFogFalloff;
    private readonly int _uHdrOutput, _uPointCount, _uPointPos, _uPointColor;
    private readonly int _uBones;

    public const int MaxPointLights = 16;

    private readonly float[] _pointPos = new float[MaxPointLights * 3];
    private readonly float[] _pointColor = new float[MaxPointLights * 3];

    public SkinnedPainterlyProgram()
    {
        _program = new GlProgram(VertexSource, PainterlyProgram.FragmentSource);
        _uMvp = _program.UniformLocation("uMvp");
        _uModel = _program.UniformLocation("uModel");
        _uCamPos = _program.UniformLocation("uCamPos");
        _uMode = _program.UniformLocation("uMode");
        _uSunDir = _program.UniformLocation("uSunDir");
        _uSunColor = _program.UniformLocation("uSunColor");
        _uSky = _program.UniformLocation("uSkyColor");
        _uGround = _program.UniformLocation("uGroundColor");
        _uShadowTint = _program.UniformLocation("uShadowTint");
        _uBaseTint = _program.UniformLocation("uBaseTint");
        _uEmission = _program.UniformLocation("uEmission");
        _uRimColor = _program.UniformLocation("uRimColor");
        _uRimStrength = _program.UniformLocation("uRimStrength");
        _uBrush = _program.UniformLocation("uBrushStrength");
        _uOutlineColor = _program.UniformLocation("uOutlineColor");
        _uOutlineWidth = _program.UniformLocation("uOutlineWidth");
        _uLightVP = _program.UniformLocation("uLightViewProj");
        _uShadowMap = _program.UniformLocation("uShadowMap");
        _uShadowTexel = _program.UniformLocation("uShadowTexel");
        _uShadowEnabled = _program.UniformLocation("uShadowEnabled");
        _uFogColor = _program.UniformLocation("uFogColor");
        _uFogDensity = _program.UniformLocation("uFogDensity");
        _uFogStart = _program.UniformLocation("uFogStart");
        _uFogHeight = _program.UniformLocation("uFogHeight");
        _uFogFalloff = _program.UniformLocation("uFogFalloff");
        _uHdrOutput = _program.UniformLocation("uHdrOutput");
        _uPointCount = _program.UniformLocation("uPointCount");
        _uPointPos = _program.UniformLocation("uPointPos");
        _uPointColor = _program.UniformLocation("uPointColor");
        _uBones = _program.UniformLocation("uBones");
    }

    public void Use() => _program.Use();

    public void SetHdrOutput(bool hdr) => Gl.Gl.glUniform1i(_uHdrOutput, hdr ? 1 : 0);

    /// <summary>Upload the bone matrix palette (model-space skinning matrices, ≤64).</summary>
    public void UploadPalette(Matrix4x4[] palette, int count)
    {
        int n = Math.Min(count, SkinningModelBones);
        if (n <= 0) return;
        fixed (Matrix4x4* p = palette)
            Gl.Gl.glUniformMatrix4fv(_uBones, n, 0, (float*)p);
    }

    private const int SkinningModelBones = 64;

    public void SetPointLights(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> colors)
    {
        int n = Math.Min(positions.Length, Math.Min(colors.Length, MaxPointLights));
        for (int i = 0; i < n; i++)
        {
            _pointPos[i * 3] = positions[i].X; _pointPos[i * 3 + 1] = positions[i].Y; _pointPos[i * 3 + 2] = positions[i].Z;
            _pointColor[i * 3] = colors[i].X; _pointColor[i * 3 + 1] = colors[i].Y; _pointColor[i * 3 + 2] = colors[i].Z;
        }
        Gl.Gl.glUniform1i(_uPointCount, n);
        fixed (float* p = _pointPos) Gl.Gl.glUniform3fv(_uPointPos, n > 0 ? n : 1, p);
        fixed (float* c = _pointColor) Gl.Gl.glUniform3fv(_uPointColor, n > 0 ? n : 1, c);
    }

    public void SetMaterial(Vector4 baseTint, Vector3 emission, float rimStrength)
    {
        Gl.Gl.glUniform4f(_uBaseTint, baseTint.X, baseTint.Y, baseTint.Z, baseTint.W);
        Gl.Gl.glUniform3f(_uEmission, emission.X, emission.Y, emission.Z);
        Gl.Gl.glUniform1f(_uRimStrength, rimStrength);
    }

    public void SetShadowAndFog(Matrix4x4 lightViewProj, float texelSize, bool enabled, uint unit, in PainterlySettings s)
    {
        SetMat(_uLightVP, lightViewProj);
        Gl.Gl.glUniform1i(_uShadowMap, (int)unit);
        Gl.Gl.glUniform1f(_uShadowTexel, texelSize);
        Gl.Gl.glUniform1i(_uShadowEnabled, enabled ? 1 : 0);
        Gl.Gl.glUniform3f(_uFogColor, s.FogColor.X, s.FogColor.Y, s.FogColor.Z);
        Gl.Gl.glUniform1f(_uFogDensity, s.FogDensity);
        Gl.Gl.glUniform1f(_uFogStart, s.FogStart);
        Gl.Gl.glUniform1f(_uFogHeight, s.FogHeight);
        Gl.Gl.glUniform1f(_uFogFalloff, s.FogFalloff);
    }

    public void SetFrame(in Camera camera, in PainterlySettings s)
    {
        Vector3 sun = Vector3.Normalize(s.SunDirection);
        Gl.Gl.glUniform3f(_uCamPos, camera.Eye.X, camera.Eye.Y, camera.Eye.Z);
        Gl.Gl.glUniform3f(_uSunDir, sun.X, sun.Y, sun.Z);
        Gl.Gl.glUniform3f(_uSunColor, s.SunColor.X, s.SunColor.Y, s.SunColor.Z);
        Gl.Gl.glUniform3f(_uSky, s.SkyColor.X, s.SkyColor.Y, s.SkyColor.Z);
        Gl.Gl.glUniform3f(_uGround, s.GroundColor.X, s.GroundColor.Y, s.GroundColor.Z);
        Gl.Gl.glUniform3f(_uShadowTint, s.ShadowTint.X, s.ShadowTint.Y, s.ShadowTint.Z);
        Gl.Gl.glUniform4f(_uBaseTint, s.BaseTint.X, s.BaseTint.Y, s.BaseTint.Z, s.BaseTint.W);
        Gl.Gl.glUniform3f(_uEmission, s.Emission.X, s.Emission.Y, s.Emission.Z);
        Gl.Gl.glUniform3f(_uRimColor, s.RimColor.X, s.RimColor.Y, s.RimColor.Z);
        Gl.Gl.glUniform1f(_uRimStrength, s.RimStrength);
        Gl.Gl.glUniform1f(_uBrush, s.BrushStrength);
        Gl.Gl.glUniform4f(_uOutlineColor, s.OutlineColor.X, s.OutlineColor.Y, s.OutlineColor.Z, s.OutlineColor.W);
        Gl.Gl.glUniform1f(_uOutlineWidth, s.OutlineWidth);
    }

    /// <summary>Set MVP and model matrices plus the draw mode (0 lit, 1 outline, 2 depth).</summary>
    public void SetMatrices(Matrix4x4 mvp, Matrix4x4 model, int mode)
    {
        SetMat(_uMvp, mvp);
        SetMat(_uModel, model);
        Gl.Gl.glUniform1i(_uMode, mode);
    }

    private static void SetMat(int loc, Matrix4x4 m) => Gl.Gl.glUniformMatrix4fv(loc, 1, 0, (float*)&m);

    public void Dispose() => _program.Dispose();

    // ---- Skinned vertex stage: 4-weight linear-blend matrix palette. ----
    private const string VertexSource = @"#version 450 core
layout(location = 0) in vec3 aPos;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec4 aColor;
layout(location = 3) in float aOcclusion;
layout(location = 4) in vec2 aUv;
layout(location = 5) in uint aBoneIndices;   // 4 ids packed one per byte
layout(location = 6) in vec4 aBoneWeights;   // weights for the 4 ids, sum to 1

uniform mat4 uMvp;
uniform mat4 uModel;
uniform int  uMode;        // 0 lit, 1 outline, 2 depth
uniform float uOutlineWidth;
uniform mat4 uBones[64];   // palette_i = InverseBind_i * world_i

out vec3 vWorldPos;
out vec3 vWorldNormal;
out vec4 vColor;
out float vOcc;

void main()
{
    uint i0 = (aBoneIndices      ) & 0xFFu;
    uint i1 = (aBoneIndices >> 8 ) & 0xFFu;
    uint i2 = (aBoneIndices >> 16) & 0xFFu;
    uint i3 = (aBoneIndices >> 24) & 0xFFu;

    mat4 skin = aBoneWeights.x * uBones[i0]
              + aBoneWeights.y * uBones[i1]
              + aBoneWeights.z * uBones[i2]
              + aBoneWeights.w * uBones[i3];

    vec3 pos = (skin * vec4(aPos, 1.0)).xyz;
    vec3 nrm = mat3(skin) * aNormal;

    if (uMode == 1)
        pos += normalize(nrm) * uOutlineWidth;   // inverted-hull expand (skinned normal)

    vWorldPos = (uModel * vec4(pos, 1.0)).xyz;
    vWorldNormal = normalize((uModel * vec4(nrm, 0.0)).xyz);
    vColor = aColor;
    vOcc = aOcclusion;
    gl_Position = uMvp * vec4(pos, 1.0);
}
";

    // The fragment stage is the ONE shared source, PainterlyProgram.FragmentSource;
    // only the vertex stage above differs (skinning).
}
