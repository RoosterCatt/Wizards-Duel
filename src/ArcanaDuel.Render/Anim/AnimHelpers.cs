using System;
using System.Numerics;

namespace ArcanaDuel.Render.Anim;

/// <summary>
/// Procedural animation helpers (spec 2.7): sine sway, look-at (aim a bone at a target),
/// two-bone IK (law of cosines) and damped springs for secondary motion (hats, robes,
/// tails, ears). Pure math, no GL, fully unit-testable.
/// </summary>
public static class AnimHelpers
{
    /// <summary>A sine wave for idle sway: amplitude * sin(2π·freqHz·t + phase).</summary>
    public static float Sine(float t, float freqHz, float amplitude, float phase = 0f)
        => amplitude * MathF.Sin(MathF.Tau * freqHz * t + phase);

    /// <summary>
    /// The minimal (shortest-arc) rotation taking unit vector <paramref name="from"/> onto
    /// unit vector <paramref name="to"/>. Transform(from, FromTo(from,to)) == to.
    /// </summary>
    public static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        from = SafeNormalize(from);
        to = SafeNormalize(to);
        float d = Vector3.Dot(from, to);
        if (d >= 0.9999995f) return Quaternion.Identity;
        if (d <= -0.9999995f)
        {
            // Opposite vectors: rotate 180° about any perpendicular axis.
            Vector3 axis = Vector3.Cross(Vector3.UnitX, from);
            if (axis.LengthSquared() < 1e-6f) axis = Vector3.Cross(Vector3.UnitY, from);
            return Quaternion.CreateFromAxisAngle(SafeNormalize(axis), MathF.PI);
        }
        Vector3 c = Vector3.Cross(from, to);
        var q = new Quaternion(c.X, c.Y, c.Z, 1f + d);
        return Quaternion.Normalize(q);
    }

    /// <summary>World-space rotation (as a quaternion) of a world matrix with no scale.</summary>
    public static Quaternion RotationOf(in Matrix4x4 world) => Quaternion.CreateFromRotationMatrix(world);

    /// <summary>
    /// Rotate <paramref name="bone"/>'s local transform so that its local axis
    /// <paramref name="aimLocalAxis"/> points along the world direction <paramref name="worldDir"/>,
    /// accounting for the parent's current world rotation. Bind translation/scale are kept.
    /// Requires <paramref name="world"/> to hold the CURRENT world transforms of the ancestors.
    /// </summary>
    public static void AimBone(Skeleton s, Pose pose, Matrix4x4[] world, int bone, Vector3 aimLocalAxis, Vector3 worldDir)
    {
        int parent = s.Parents[bone];
        Quaternion parentRot = parent < 0 ? Quaternion.Identity : RotationOf(world[parent]);
        // Bring the world direction into the parent's frame, then find the local rotation
        // that maps the bind aim axis onto it.
        Vector3 targetInParent = Vector3.Transform(SafeNormalize(worldDir), Quaternion.Inverse(parentRot));
        Quaternion local = FromTo(SafeNormalize(aimLocalAxis), targetInParent);
        pose.Local[bone].Rotation = local;
    }

    /// <summary>Aim a bone's local axis at a world point (look-at), given current world transforms.</summary>
    public static void AimBoneAtPoint(Skeleton s, Pose pose, Matrix4x4[] world, int bone, Vector3 aimLocalAxis, Vector3 targetWorld)
    {
        Vector3 bonePos = world[bone].Translation;
        AimBone(s, pose, world, bone, aimLocalAxis, targetWorld - bonePos);
    }

    /// <summary>
    /// Two-bone IK (law of cosines). Given the root (shoulder/hip) world position, the two
    /// segment lengths and a world target, returns the mid (elbow/knee) and end (hand/foot)
    /// positions, with the mid bent toward <paramref name="poleWorld"/>. If the target is out
    /// of reach the limb straightens toward it (end lands on the reach sphere, not the target).
    /// </summary>
    public static void SolveTwoBoneIk(
        Vector3 root, float l1, float l2, Vector3 target, Vector3 poleWorld,
        out Vector3 mid, out Vector3 end)
    {
        Vector3 toTarget = target - root;
        float dist = toTarget.Length();
        float minReach = MathF.Abs(l1 - l2) + 1e-4f;
        float maxReach = l1 + l2 - 1e-4f;
        float clamped = Math.Clamp(dist, minReach, maxReach);
        Vector3 dir = dist > 1e-6f ? toTarget / dist : Vector3.UnitX;

        // Angle at the root between (root->target) and (root->mid), law of cosines.
        float cosRoot = (l1 * l1 + clamped * clamped - l2 * l2) / (2f * l1 * clamped);
        cosRoot = Math.Clamp(cosRoot, -1f, 1f);
        float sinRoot = MathF.Sqrt(MathF.Max(0f, 1f - cosRoot * cosRoot));

        // In-plane perpendicular bending toward the pole.
        Vector3 toPole = poleWorld - root;
        Vector3 planeNormal = Vector3.Cross(dir, toPole);
        if (planeNormal.LengthSquared() < 1e-8f)
        {
            // Pole colinear with the limb: pick a stable perpendicular.
            planeNormal = Vector3.Cross(dir, Vector3.UnitY);
            if (planeNormal.LengthSquared() < 1e-8f) planeNormal = Vector3.Cross(dir, Vector3.UnitZ);
        }
        planeNormal = SafeNormalize(planeNormal);
        Vector3 bendDir = SafeNormalize(Vector3.Cross(planeNormal, dir)); // perpendicular to dir, toward pole side

        mid = root + l1 * (dir * cosRoot + bendDir * sinRoot);
        Vector3 midToTarget = target - mid;
        end = mid + l2 * SafeNormalize(midToTarget);
    }

    /// <summary>
    /// Pose a two-bone limb (upper bone -> mid bone -> end bone) to reach a target with IK.
    /// Orients the upper bone toward the elbow and the fore bone toward the effector, using the
    /// bind child offsets as each bone's aim axis. After this the end bone's world position is
    /// at (or toward) the target. <paramref name="world"/> is used as scratch and left holding
    /// the final world transforms.
    /// </summary>
    public static void PoseTwoBoneIk(
        Skeleton s, Pose pose, Matrix4x4[] world,
        int upperBone, int midBone, int endBone, Vector3 target, Vector3 poleWorld)
    {
        pose.ComputeWorld(s, world);
        Vector3 root = world[upperBone].Translation;
        float l1 = s.BindLocal[midBone].Translation.Length();
        float l2 = s.BindLocal[endBone].Translation.Length();
        SolveTwoBoneIk(root, l1, l2, target, poleWorld, out Vector3 mid, out Vector3 end);

        // Upper bone aims at the elbow.
        AimBone(s, pose, world, upperBone, SafeNormalize(s.BindLocal[midBone].Translation), mid - root);
        pose.ComputeWorld(s, world);
        // Fore bone aims from the (now moved) elbow at the effector.
        Vector3 elbow = world[midBone].Translation;
        AimBone(s, pose, world, midBone, SafeNormalize(s.BindLocal[endBone].Translation), end - elbow);
        pose.ComputeWorld(s, world);
    }

    private static Vector3 SafeNormalize(Vector3 v)
    {
        float len = v.Length();
        return len > 1e-8f ? v / len : Vector3.UnitX;
    }
}

/// <summary>A damped spring for one scalar of secondary motion (semi-implicit Euler).</summary>
public struct Spring1
{
    public float Value;
    public float Velocity;
    public float Stiffness;   // higher = snappier
    public float Damping;     // lower = more overshoot (underdamped)

    public Spring1(float value, float stiffness, float damping)
    {
        Value = value; Velocity = 0f; Stiffness = stiffness; Damping = damping;
    }

    /// <summary>Advance toward <paramref name="target"/> by <paramref name="dt"/> seconds.</summary>
    public float Step(float target, float dt)
    {
        float accel = Stiffness * (target - Value) - Damping * Velocity;
        Velocity += accel * dt;
        Value += Velocity * dt;
        return Value;
    }
}

/// <summary>A damped spring for a 3D offset (secondary motion for hats, tails, ears).</summary>
public struct Spring3
{
    public Vector3 Value;
    public Vector3 Velocity;
    public float Stiffness;
    public float Damping;

    public Spring3(Vector3 value, float stiffness, float damping)
    {
        Value = value; Velocity = Vector3.Zero; Stiffness = stiffness; Damping = damping;
    }

    public Vector3 Step(Vector3 target, float dt)
    {
        Vector3 accel = Stiffness * (target - Value) - Damping * Velocity;
        Velocity += accel * dt;
        Value += Velocity * dt;
        return Value;
    }
}
