using System;
using System.Collections.Generic;
using System.Numerics;

namespace ArcanaDuel.Render.Anim;

/// <summary>Pose blending and layering (spec 2.7).</summary>
public static class PoseBlend
{
    /// <summary>
    /// Blend <paramref name="a"/> and <paramref name="b"/> by <paramref name="weight"/>
    /// (0 = a, 1 = b) into <paramref name="dest"/>. Translation and scale lerp; rotation
    /// slerps. At weight 0 the result equals a exactly; at weight 1 it equals b.
    /// </summary>
    public static void Blend(Pose a, Pose b, float weight, Pose dest)
    {
        float w = Math.Clamp(weight, 0f, 1f);
        for (int i = 0; i < dest.Local.Length; i++)
        {
            ref BoneTransform d = ref dest.Local[i];
            BoneTransform ba = a.Local[i], bb = b.Local[i];
            d.Translation = Vector3.Lerp(ba.Translation, bb.Translation, w);
            d.Scale = Vector3.Lerp(ba.Scale, bb.Scale, w);
            d.Rotation = Quaternion.Normalize(Quaternion.Slerp(ba.Rotation, bb.Rotation, w));
        }
    }

    /// <summary>
    /// Layer an <paramref name="overlay"/> pose over a <paramref name="basePose"/> using a
    /// per-bone mask (0 = base only, 1 = overlay only) scaled by <paramref name="layerWeight"/>.
    /// This is how an upper-body clip (arms/head) plays over a base idle (spec 2.7).
    /// </summary>
    public static void Layer(Pose basePose, Pose overlay, float[] mask, float layerWeight, Pose dest)
    {
        if (mask.Length < dest.Local.Length) throw new ArgumentException("Mask shorter than bone count.");
        float lw = Math.Clamp(layerWeight, 0f, 1f);
        for (int i = 0; i < dest.Local.Length; i++)
        {
            float w = Math.Clamp(mask[i], 0f, 1f) * lw;
            ref BoneTransform d = ref dest.Local[i];
            BoneTransform bb = basePose.Local[i], ov = overlay.Local[i];
            d.Translation = Vector3.Lerp(bb.Translation, ov.Translation, w);
            d.Scale = Vector3.Lerp(bb.Scale, ov.Scale, w);
            d.Rotation = Quaternion.Normalize(Quaternion.Slerp(bb.Rotation, ov.Rotation, w));
        }
    }
}

/// <summary>
/// Timed animation events (spec 2.7): a callback list fired as the clock crosses each time.
/// An event at time t fires exactly once each time the clock sweeps past it. Looping is
/// handled by <see cref="Advance"/>: a wrapped step fires the tail of the old cycle and the
/// head of the new one.
/// </summary>
public sealed class AnimEvents
{
    private readonly struct Evt { public readonly float Time; public readonly Action Fire; public Evt(float t, Action f) { Time = t; Fire = f; } }
    private readonly List<Evt> _events = new();

    public float Duration { get; }
    public bool Loop { get; }

    public AnimEvents(float duration = 0f, bool loop = false) { Duration = duration; Loop = loop; }

    public AnimEvents At(float time, Action callback)
    {
        _events.Add(new Evt(time, callback));
        return this;
    }

    /// <summary>
    /// Advance the clock from <paramref name="from"/> to <paramref name="to"/>, firing every
    /// event whose time lies in the half-open interval (from, to]. For a looping clock where
    /// <paramref name="to"/> has already wrapped below <paramref name="from"/>, fires
    /// (from, Duration] then (0, to].
    /// </summary>
    public void Advance(float from, float to)
    {
        if (Loop && Duration > 0f && to < from)
        {
            FireRange(from, Duration + 1e-6f);   // tail of the cycle (inclusive of an event exactly at Duration)
            FireRange(-1e-6f, to);                // head of the next cycle
            return;
        }
        FireRange(from, to);
    }

    private void FireRange(float from, float to)
    {
        foreach (var e in _events)
            if (e.Time > from && e.Time <= to)
                e.Fire();
    }
}
