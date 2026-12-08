using System;
using System.Collections.Generic;
using System.Numerics;

namespace ArcanaDuel.Render.Anim;

/// <summary>Easing applied to a segment that STARTS at a key (spec 2.7: keyed curves with easing).</summary>
public enum Easing
{
    Linear,
    EaseIn,     // slow start
    EaseOut,    // slow end
    EaseInOut,  // smoothstep
}

internal static class Ease
{
    public static float Apply(Easing e, float u)
    {
        u = Math.Clamp(u, 0f, 1f);
        return e switch
        {
            Easing.EaseIn => u * u,
            Easing.EaseOut => 1f - (1f - u) * (1f - u),
            Easing.EaseInOut => u * u * (3f - 2f * u),
            _ => u,
        };
    }
}

/// <summary>Which transform component a channel keys.</summary>
public enum Channel { Rotation, Translation, Scale }

/// <summary>A keyed curve for one (bone, channel). Keys are sorted by time.</summary>
public sealed class BoneCurve
{
    public int Bone { get; }
    public Channel Channel { get; }

    private readonly List<float> _times = new();
    private readonly List<Quaternion> _quats = new();   // for Rotation
    private readonly List<Vector3> _vecs = new();        // for Translation/Scale
    private readonly List<Easing> _ease = new();

    public BoneCurve(int bone, Channel channel) { Bone = bone; Channel = channel; }

    public BoneCurve Key(float time, Quaternion value, Easing ease = Easing.EaseInOut)
    {
        if (Channel != Channel.Rotation) throw new InvalidOperationException("Rotation key on a non-rotation curve.");
        Insert(time, ease, q: value, v: default);
        return this;
    }

    public BoneCurve Key(float time, Vector3 value, Easing ease = Easing.EaseInOut)
    {
        if (Channel == Channel.Rotation) throw new InvalidOperationException("Vector key on a rotation curve.");
        Insert(time, ease, q: default, v: value);
        return this;
    }

    private void Insert(float time, Easing ease, Quaternion q, Vector3 v)
    {
        int at = _times.Count;
        while (at > 0 && _times[at - 1] > time) at--;
        _times.Insert(at, time);
        _quats.Insert(at, q);
        _vecs.Insert(at, v);
        _ease.Insert(at, ease);
    }

    public float LastTime => _times.Count == 0 ? 0f : _times[^1];

    /// <summary>Sample this curve at time t and write it into the pose bone.</summary>
    public void Apply(float t, Pose pose)
    {
        if (_times.Count == 0) return;
        int n = _times.Count;

        // Clamp to end-points (clips hold their first/last key outside the range).
        if (t <= _times[0]) { Write(0, pose); return; }
        if (t >= _times[n - 1]) { Write(n - 1, pose); return; }

        int i = 0;
        while (i < n - 1 && _times[i + 1] < t) i++;
        float t0 = _times[i], t1 = _times[i + 1];
        float u = t1 > t0 ? (t - t0) / (t1 - t0) : 0f;
        u = Ease.Apply(_ease[i], u);

        ref BoneTransform b = ref pose.Local[Bone];
        switch (Channel)
        {
            case Channel.Rotation: b.Rotation = Quaternion.Normalize(Quaternion.Slerp(_quats[i], _quats[i + 1], u)); break;
            case Channel.Translation: b.Translation = Vector3.Lerp(_vecs[i], _vecs[i + 1], u); break;
            case Channel.Scale: b.Scale = Vector3.Lerp(_vecs[i], _vecs[i + 1], u); break;
        }
    }

    private void Write(int i, Pose pose)
    {
        ref BoneTransform b = ref pose.Local[Bone];
        switch (Channel)
        {
            case Channel.Rotation: b.Rotation = _quats[i]; break;
            case Channel.Translation: b.Translation = _vecs[i]; break;
            case Channel.Scale: b.Scale = _vecs[i]; break;
        }
    }
}

/// <summary>
/// An animation clip (spec 2.7): keyed curves per bone channel with easing, sampled at a
/// time t. Sampling starts every bone at the bind pose, then overrides the channels the clip
/// keys, so a clip that only moves an arm leaves the rest of the body at rest.
/// </summary>
public sealed class Clip
{
    private readonly List<BoneCurve> _curves = new();

    public string Name { get; }
    public float Duration { get; set; }
    public bool Loop { get; set; }

    public Clip(string name, bool loop = true) { Name = name; Loop = loop; }

    public BoneCurve Curve(int bone, Channel channel)
    {
        var c = new BoneCurve(bone, channel);
        _curves.Add(c);
        if (channel == Channel.Rotation || channel == Channel.Translation || channel == Channel.Scale)
            Duration = Math.Max(Duration, 0f);
        return c;
    }

    /// <summary>Register an existing curve (lets callers build curves fluently).</summary>
    public Clip Add(BoneCurve curve)
    {
        _curves.Add(curve);
        Duration = Math.Max(Duration, curve.LastTime);
        return this;
    }

    /// <summary>Sample the clip at time t into <paramref name="dest"/> (started from bind).</summary>
    public void Sample(Skeleton skeleton, float t, Pose dest)
    {
        dest.SetToBind(skeleton);
        float tt = t;
        if (Loop && Duration > 0f)
        {
            tt = t % Duration;
            if (tt < 0f) tt += Duration;
        }
        foreach (var c in _curves) c.Apply(tt, dest);
    }
}
