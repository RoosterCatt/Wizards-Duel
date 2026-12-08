using System;
using System.Numerics;
using ArcanaDuel.Render.Gl;

namespace ArcanaDuel.Render.Scene;

/// <summary>Light + material parameters for the painterly shader (spec 2.4).</summary>
public struct PainterlySettings
{
    public Vector3 SunDirection;   // direction TO the sun (will be normalized)
    public Vector3 SunColor;
    public Vector3 SkyColor;       // hemisphere ambient, up
    public Vector3 GroundColor;    // hemisphere ambient, down
    public Vector3 ShadowTint;     // coloured shadow side
    public Vector4 BaseTint;       // multiplies vertex colour
    public Vector3 Emission;
    public Vector3 RimColor;
    public float RimStrength;
    public float BrushStrength;    // 0 = flat, ~0.15 = visible strokes
    public bool Outline;
    public Vector4 OutlineColor;
    public float OutlineWidth;     // model-space hull expansion

    public Vector3 FogColor;
    public float FogDensity;       // 0 = no distance fog
    public float FogStart;         // metres before which fog is zero (near objects unaffected)
    public float FogHeight;        // world Y where fog starts thinning
    public float FogFalloff;       // how fast fog thins with height

    // Painted-sky gradient + clouds (drawn behind the scene by Sky.cs; linear HDR).
    public Vector3 SkyHorizon;     // warm low horizon colour
    public Vector3 SkyZenith;      // cooler high colour
    public Vector3 CloudColor;     // lit cloud colour
    public float CloudAmount;      // 0 = clear, ~0.4 = a few soft clouds

    /// <summary>
    /// Rich late-golden-light default. Warm low key (#ffd9a0), cool blue-violet sky fill,
    /// deep blue-violet shadow side, saturated albedos, fog starting past 30 m (nothing nearer is fogged) and thick
    /// enough that the far ground edge dissolves into the pale horizon. Tuned so a
    /// mid object's shadow side reads ~30-35% of its lit side (measured in GradeCheckTests).
    /// </summary>
    public static PainterlySettings GoldenKey => new()
    {
        // Low sun, ~28° above the horizon, raking across (direction TO the sun).
        SunDirection = Vector3.Normalize(new Vector3(-0.60f, 0.48f, 0.64f)),
        SunColor = new Vector3(1.34f, 1.20f, 1.00f),    // warm HDR key (golden, R:B 1.34)
        SkyColor = new Vector3(0.22f, 0.26f, 0.42f),    // cool blue-violet hemisphere fill (up)
        GroundColor = new Vector3(0.11f, 0.09f, 0.07f), // warm dark bounce (down)
        ShadowTint = new Vector3(0.20f, 0.21f, 0.36f),  // blue-violet coloured shadow side
        BaseTint = Vector4.One,
        Emission = Vector3.Zero,
        RimColor = new Vector3(1.0f, 0.85f, 0.6f),
        RimStrength = 0.35f,
        BrushStrength = 0.12f,
        Outline = false,
        OutlineColor = new Vector4(0.05f, 0.03f, 0.04f, 1f),
        OutlineWidth = 0.012f,
        FogColor = new Vector3(0.90f, 0.80f, 0.72f),    // == SkyHorizon: pale, cooler and lighter than the lit stone
        FogDensity = 0.10f,
        FogStart = 30f,
        FogHeight = 0.5f,
        FogFalloff = 0.5f,
        SkyHorizon = new Vector3(0.90f, 0.80f, 0.72f),
        SkyZenith = new Vector3(0.08f, 0.22f, 0.60f),
        CloudColor = new Vector3(1.25f, 1.08f, 0.88f),
        CloudAmount = 0.65f,
    };
}

/// <summary>
/// The painterly lit program: wrapped diffuse with a coloured shadow side, hemisphere
/// ambient modulated by baked per-vertex occlusion, a rim light, vertex colour times a
/// procedural brush-stroke texture, plus an inverted-hull outline mode. Final output is
/// gamma-corrected for the 8-bit target.
/// </summary>
public sealed unsafe class PainterlyProgram : IDisposable
{
    private readonly GlProgram _program;

    private readonly int _uMvp, _uModel, _uCamPos, _uMode;
    private readonly int _uSunDir, _uSunColor, _uSky, _uGround, _uShadowTint;
    private readonly int _uBaseTint, _uEmission, _uRimColor, _uRimStrength, _uBrush;
    private readonly int _uOutlineColor, _uOutlineWidth;
    private readonly int _uLightVP, _uShadowMap, _uShadowTexel, _uShadowEnabled;
    private readonly int _uFogColor, _uFogDensity, _uFogStart, _uFogHeight, _uFogFalloff;
    private readonly int _uHdrOutput, _uPointCount, _uPointPos, _uPointColor;

    /// <summary>Up to 16 point lights (spells light the scene), spec 2.4.</summary>
    public const int MaxPointLights = 16;

    // Persistent upload buffers for the point-light arrays (no per-frame allocation).
    private readonly float[] _pointPos = new float[MaxPointLights * 3];
    private readonly float[] _pointColor = new float[MaxPointLights * 3];

    public PainterlyProgram()
    {
        _program = new GlProgram(VertexSource, FragmentSource);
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
    }

    /// <summary>
    /// 1 = output linear HDR (for the RGBA16F scene buffer; tone map happens later in the
    /// frame graph); 0 = gamma-correct for a direct 8-bit target (the sculpt previews).
    /// Default (uniform unset) is 0, so the existing preview path is unchanged.
    /// </summary>
    public void SetHdrOutput(bool hdr) => Gl.Gl.glUniform1i(_uHdrOutput, hdr ? 1 : 0);

    /// <summary>
    /// Upload up to 16 point lights (position in world space, linear RGB colour that already
    /// bakes in intensity). Counts past <see cref="MaxPointLights"/> are clamped.
    /// </summary>
    public unsafe void SetPointLights(ReadOnlySpan<Vector3> positions, ReadOnlySpan<Vector3> colors)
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

    /// <summary>Per-object material overrides (base tint, emission, rim) between draws.</summary>
    public void SetMaterial(Vector4 baseTint, Vector3 emission, float rimStrength)
    {
        Gl.Gl.glUniform4f(_uBaseTint, baseTint.X, baseTint.Y, baseTint.Z, baseTint.W);
        Gl.Gl.glUniform3f(_uEmission, emission.X, emission.Y, emission.Z);
        Gl.Gl.glUniform1f(_uRimStrength, rimStrength);
    }

    /// <summary>Configure the sun shadow map (bound to texture unit <paramref name="unit"/>) and height fog.</summary>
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

    public void Use() => _program.Use();

    private static void SetMat(int loc, Matrix4x4 m)
    {
        // System.Numerics is row-vector: MVP_n = Model*View*Proj = (Proj*View*Model)^T = M_gl^T.
        // Its row-major memory, read by GL with transpose = GL_FALSE (column-major), is exactly
        // M_gl, so the shader's (M * vec4(pos,1)) is correct. (transpose = GL_TRUE would shear it.)
        Gl.Gl.glUniformMatrix4fv(loc, 1, 0, (float*)&m);
    }

    /// <summary>Set the per-frame uniforms shared by every draw (camera + lights + material).</summary>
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

    /// <summary>Set the model matrix and draw mode (0 = lit, 1 = inverted-hull outline).</summary>
    public void SetModel(Matrix4x4 model, int mode)
    {
        SetMat(_uMvp, model); // caller passes MVP here
        Gl.Gl.glUniform1i(_uMode, mode);
    }

    /// <summary>Set MVP and model separately plus the draw mode.</summary>
    public void SetMatrices(Matrix4x4 mvp, Matrix4x4 model, int mode)
    {
        SetMat(_uMvp, mvp);
        SetMat(_uModel, model);
        Gl.Gl.glUniform1i(_uMode, mode);
    }

    public void Dispose() => _program.Dispose();

    private const string VertexSource = @"#version 450 core
layout(location = 0) in vec3 aPos;
layout(location = 1) in vec3 aNormal;
layout(location = 2) in vec4 aColor;
layout(location = 3) in float aOcclusion;
layout(location = 4) in vec2 aUv;
layout(location = 5) in uint aBoneIndices;
layout(location = 6) in vec4 aBoneWeights;

uniform mat4 uMvp;
uniform mat4 uModel;
uniform int  uMode;        // 0 lit, 1 outline
uniform float uOutlineWidth;

out vec3 vWorldPos;
out vec3 vWorldNormal;
out vec4 vColor;
out float vOcc;

void main()
{
    vec3 pos = aPos;
    if (uMode == 1)
        pos += aNormal * uOutlineWidth;   // inverted-hull expand

    vWorldPos = (uModel * vec4(pos, 1.0)).xyz;
    vWorldNormal = normalize((uModel * vec4(aNormal, 0.0)).xyz);
    vColor = aColor;
    vOcc = aOcclusion;
    gl_Position = uMvp * vec4(pos, 1.0);
}
";

    internal const string FragmentSource = @"#version 450 core
in vec3 vWorldPos;
in vec3 vWorldNormal;
in vec4 vColor;
in float vOcc;

uniform int  uMode;
uniform vec3 uCamPos;
uniform vec3 uSunDir;
uniform vec3 uSunColor;
uniform vec3 uSkyColor;
uniform vec3 uGroundColor;
uniform vec3 uShadowTint;
uniform vec4 uBaseTint;
uniform vec3 uEmission;
uniform vec3 uRimColor;
uniform float uRimStrength;
uniform float uBrushStrength;
uniform vec4 uOutlineColor;

uniform mat4 uLightViewProj;
uniform sampler2D uShadowMap;
uniform float uShadowTexel;
uniform int uShadowEnabled;
uniform vec3 uFogColor;
uniform float uFogDensity;
uniform float uFogStart;
uniform float uFogHeight;
uniform float uFogFalloff;

uniform int  uHdrOutput;          // 1 = linear HDR out (tonemap later), 0 = gamma to 8-bit
uniform int  uPointCount;         // active point lights, 0..16
uniform vec3 uPointPos[16];       // world-space positions
uniform vec3 uPointColor[16];     // linear RGB, intensity baked in

out vec4 FragColor;

// Soft sun shadow: 20 golden-angle (Vogel) PCF taps over a +-18 texel disc, the pattern turned
// per pixel by interleaved-gradient noise of gl_FragCoord (deterministic, no clock) so the
// penumbra is a smooth ramp instead of a hard line or visible bands. Each tap compares against
// the receiver-plane depth at that tap (from screen derivatives), so a wide kernel does not
// self-shadow flat or gently curved receivers. Returns 1 = fully lit, 0 = fully shadowed.
float sunShadow(vec3 worldPos, vec3 N, float ndl)
{
    if (uShadowEnabled == 0) return 1.0;
    // Normal-offset bias: push the lookup point out along the surface normal by a few shadow
    // texels (world size from the light matrix's x scale), more as the surface turns from the sun.
    float texelWorld = uShadowTexel / (0.5 * length(vec3(uLightViewProj[0][0], uLightViewProj[1][0], uLightViewProj[2][0])));
    vec4 lc = uLightViewProj * vec4(worldPos + N * (texelWorld * (2.0 + 6.0 * (1.0 - ndl))), 1.0);
    vec3 proj = lc.xyz / lc.w;
    proj = proj * 0.5 + 0.5;               // [-1,1] -> [0,1]

    // Receiver-plane depth gradient d(depth)/d(shadow uv), from the screen-space derivatives.
    vec3 sx = dFdx(proj), sy = dFdy(proj);
    float det = sx.x * sy.y - sx.y * sy.x;
    vec2 grad = vec2(0.0);
    if (abs(det) > 1e-14)
        grad = vec2(sx.z * sy.y - sy.z * sx.y, sy.z * sx.x - sx.z * sy.x) / det;
    float gl = length(grad);
    if (gl > 40.0) grad *= 40.0 / gl;       // silhouette / helper-lane guard

    if (proj.z > 1.0) return 1.0;           // beyond far plane: lit
    float bias = 0.0006 + 0.0012 * (1.0 - ndl);
    float rot = 6.2831853 * fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(0.06711056, 0.00583715))));
    float lit = 0.0;
    for (int i = 0; i < 20; i++)
    {
        float a = float(i) * 2.3999632 + rot;
        float r = sqrt((float(i) + 0.5) / 20.0) * 18.0;
        vec2 off = vec2(cos(a), sin(a)) * (r * uShadowTexel);
        float d = texture(uShadowMap, proj.xy + off).r;
        lit += (proj.z + dot(grad, off) - bias) <= d ? 1.0 : 0.0;
    }
    return lit / 20.0;
}

// Cheap value noise for procedural brush strokes (our own, no texture file).
float hash(vec3 p)
{
    p = fract(p * 0.3183099 + 0.1);
    p *= 17.0;
    return fract(p.x * p.y * p.z * (p.x + p.y + p.z));
}
float vnoise(vec3 x)
{
    vec3 i = floor(x);
    vec3 f = fract(x);
    f = f * f * (3.0 - 2.0 * f);
    float n000 = hash(i + vec3(0,0,0));
    float n100 = hash(i + vec3(1,0,0));
    float n010 = hash(i + vec3(0,1,0));
    float n110 = hash(i + vec3(1,1,0));
    float n001 = hash(i + vec3(0,0,1));
    float n101 = hash(i + vec3(1,0,1));
    float n011 = hash(i + vec3(0,1,1));
    float n111 = hash(i + vec3(1,1,1));
    return mix(mix(mix(n000,n100,f.x), mix(n010,n110,f.x), f.y),
               mix(mix(n001,n101,f.x), mix(n011,n111,f.x), f.y), f.z);
}

void main()
{
    if (uMode == 2)   // depth-only pass (shadow map)
    {
        FragColor = vec4(1.0);
        return;
    }
    if (uMode == 1)   // inverted-hull outline
    {
        FragColor = uOutlineColor;
        return;
    }

    vec3 N = normalize(vWorldNormal);
    vec3 V = normalize(uCamPos - vWorldPos);
    vec3 L = normalize(uSunDir);

    // Brush-stroke modulation: directional strokes from layered world-space noise.
    float strokes = vnoise(vWorldPos * 9.0 + N * 2.0) * 0.6
                  + vnoise(vWorldPos * 23.0) * 0.4;
    float brush = 1.0 - uBrushStrength * (0.5 - strokes);
    vec3 baseColor = vColor.rgb * uBaseTint.rgb * brush;

    // Wrapped diffuse with a SMALL wrap, so the dark side reads as shadow (not half-lit).
    float ndl = dot(N, L);
    float wrap = 0.15;
    float lambert = clamp((ndl + wrap) / (1.0 + wrap), 0.0, 1.0);
    float shadow = sunShadow(vWorldPos, N, clamp(ndl, 0.0, 1.0));
    // Terminator fade: where the surface already turns from the sun the diffuse falloff carries
    // the darkening, so the shadow map fades to lit and cannot fight it (no ragged self-shadow).
    shadow = mix(1.0, shadow, smoothstep(0.0, 0.25, ndl));
    float sunAmount = lambert * shadow;

    // Warm key light, NO lifted floor (the shadow side is carried by ambient + the
    // blue-violet shadow fill only, so blacks stay deep and colours stay saturated).
    vec3 keyLit = baseColor * uSunColor * sunAmount;

    // Hemisphere ambient (cool sky above, warm bounce below), darkened by baked occlusion.
    float hemi = N.y * 0.5 + 0.5;
    vec3 ambient = mix(uGroundColor, uSkyColor, hemi) * baseColor * vOcc;

    // Coloured (blue-violet) shadow-side fill where the key does not reach.
    vec3 shadowFill = uShadowTint * baseColor * (1.0 - sunAmount) * vOcc;

    // Stylised sheen: a broad soft dab of key colour where the half-vector meets the normal
    // (painted highlight, not glossy plastic). Only where the key reaches.
    vec3 H = normalize(L + V);
    float dab = smoothstep(0.94, 1.0, dot(N, H));
    float sheen = dab * dab * smoothstep(0.0, 0.25, ndl) * shadow * 0.18;
    vec3 specular = uSunColor * sheen;

    // Rim light.
    float rim = pow(1.0 - max(dot(N, V), 0.0), 3.0) * uRimStrength;
    vec3 rimLight = uRimColor * rim;

    // Point lights (spells light the scene): inverse-square with a soft 1+ denominator.
    vec3 pointLight = vec3(0.0);
    for (int i = 0; i < uPointCount; i++)
    {
        vec3 d = uPointPos[i] - vWorldPos;
        float dist2 = dot(d, d);
        vec3 Lp = d * inversesqrt(max(dist2, 1e-6));
        float ndlp = max(dot(N, Lp), 0.0);
        float atten = 1.0 / (1.0 + dist2);
        pointLight += baseColor * uPointColor[i] * ndlp * atten;
    }

    vec3 color = keyLit + ambient + shadowFill + specular + rimLight + pointLight + uEmission;

    // Height fog: starts past uFogStart metres (near objects unaffected), thinning above uFogHeight.
    if (uFogDensity > 0.0)
    {
        float dist = length(uCamPos - vWorldPos);
        float distFog = 1.0 - exp(-max(dist - uFogStart, 0.0) * uFogDensity);
        float heightFog = exp(-max(vWorldPos.y - uFogHeight, 0.0) * uFogFalloff);
        float fog = clamp(distFog * heightFog, 0.0, 1.0);
        color = mix(color, uFogColor, fog);
    }

    if (uHdrOutput == 1)
    {
        // Linear HDR: tone map, grade and gamma happen later in the frame graph.
        FragColor = vec4(max(color, vec3(0.0)), 1.0);
        return;
    }

    // Gamma for the direct 8-bit target (preview path).
    color = pow(max(color, vec3(0.0)), vec3(1.0 / 2.2));
    FragColor = vec4(color, 1.0);
}
";
}
