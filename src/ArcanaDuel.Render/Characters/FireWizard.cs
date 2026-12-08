using System.Numerics;
using static ArcanaDuel.Render.Characters.Surf;
using Rig = ArcanaDuel.Render.Anim.StickRig;

namespace ArcanaDuel.Render.Characters;

/// <summary>
/// The Fire wizard, the 3D brother of the one in the 2D version: red spotted hat with a curled tip, ginger beard, red robe
/// with gold trim, yellow boots and a torch for a staff. A big head on a small body, a painted face, an ink line round
/// every piece. Feet at 0, facing +Z, his right hand (the staff) at -X.
/// </summary>
public static class FireWizard
{
    private static readonly Vector4 Skin = Hex("#f0b98d"), Blush = Hex("#e8875f"), Ginger = Hex("#cf6f2a"), GingerDark = Hex("#9c4a1a");
    private static readonly Vector4 Red = Hex("#a83228"), RedDark = Hex("#74211f"), Gold = Hex("#d8a548"), GoldDark = Hex("#a9782c");
    private static readonly Vector4 Ink = Hex("#3a1c10"), White = Hex("#ffffff"), Wood = Hex("#8a5a30"), WoodDark = Hex("#6b4324"), Boot = Hex("#cf9f45");

    private static readonly Vector3 Head = new(0f, 1.20f, 0.02f), HeadR = new(0.300f, 0.315f, 0.285f);

    public static List<CharacterPart> Build()
    {
        var parts = new List<CharacterPart>();
        void Add(Mesh m, bool line = true, Vector3 glow = default) => parts.Add(new CharacterPart(m, line, glow));

        Face(Add);
        Beard(Add);
        Hat(Add);
        Body(Add);
        Arms(Add);
        Staff(Add);
        return parts;
    }

    /// <summary>A point of the face drawing (x to the viewer's right, y up, from the middle of the head) on the head.</summary>
    private static Vector3 OnFace(Vector2 p, float height)
    {
        float k = 1 - p.X * p.X / (HeadR.X * HeadR.X) - p.Y * p.Y / (HeadR.Y * HeadR.Y);
        var at = new Vector3(p.X, p.Y, HeadR.Z * MathF.Sqrt(MathF.Max(0.0005f, k)));
        Vector3 n = Vector3.Normalize(at / (HeadR * HeadR));
        return Head + at + n * height;
    }

    /// <summary>A point of the head by direction: angle round from the front (0) and height from the middle.</summary>
    private static Vector3 OnHead(float angle, float y, float height)
    {
        float k = MathF.Sqrt(MathF.Max(0.0005f, 1 - y * y / (HeadR.Y * HeadR.Y)));
        var at = new Vector3(MathF.Sin(angle) * HeadR.X * k, y, MathF.Cos(angle) * HeadR.Z * k);
        Vector3 n = Vector3.Normalize(at / (HeadR * HeadR));
        return Head + at + n * height;
    }

    private static void Face(Action<Mesh, bool, Vector3> add)
    {
        add(Make("head", 64, 48, Egg(Head, HeadR), (u, v) =>
        {
            Vector3 p = Egg(Vector3.Zero, HeadR)(u, v);
            float cheek = 0;
            foreach (int s in new[] { -1, 1 }) cheek = MathF.Max(cheek, 1 - Smooth(0.02f, 0.10f, (new Vector2(p.X - s * 0.175f, p.Y + 0.085f)).Length()));
            return Mix(Skin, Blush, p.Z > 0 ? cheek * 0.55f : 0);
        }, Rig.Head), true, default);

        foreach (int s in new[] { -1, 1 })
        {
            var mid = new Vector2(s * 0.108f, 0.005f);
            void Dot(string n, Vector2 at, float rx, float ry, float h, Vector4 c) =>
                add(Painted(n, OnFace, at, Oval(rx, ry, -s * 0.06f), h, c, Rig.Head, Head), false, default);
            Dot("eyeRim", mid, 0.066f, 0.084f, 0.003f, Ink);
            Dot("eyeWhite", mid + new Vector2(0, -0.003f), 0.058f, 0.074f, 0.005f, White);
            var look = mid + new Vector2(-s * 0.012f, -0.010f);
            Dot("iris", look, 0.039f, 0.048f, 0.007f, Hex("#7a4a1c"));
            Dot("pupil", look, 0.026f, 0.034f, 0.009f, Hex("#160b08"));
            Dot("shine", look + new Vector2(0.013f, 0.018f), 0.012f, 0.014f, 0.011f, White);

            Vector3 Brow(float x, float y) => OnFace(new Vector2(s * x, y), 0.016f);
            add(Tube("brow", new[] { Brow(0.040f, 0.112f), Brow(0.085f, 0.134f), Brow(0.140f, 0.132f), Brow(0.192f, 0.094f) },
                new[] { 0.019f, 0.024f, 0.021f, 0.008f }, Ginger, Rig.Head, Vector3.UnitY, 0.8f), true, default);

            add(Make("ear", 24, 16, Egg(Head + new Vector3(s * 0.300f, -0.03f, -0.01f), new Vector3(0.035f, 0.062f, 0.045f)), (_, _) => Mix(Skin, Blush, 0.25f), Rig.Head), true, default);

            Vector3 M(float x, float y, float h) => OnFace(new Vector2(s * x, y), h);
            add(Tube("moustache", new[] { M(0.004f, -0.118f, 0.030f), M(0.060f, -0.128f, 0.038f), M(0.125f, -0.150f, 0.036f), M(0.180f, -0.135f, 0.034f), M(0.205f, -0.095f, 0.030f) },
                new[] { 0.026f, 0.038f, 0.033f, 0.020f, 0.006f }, Ginger, Rig.Head, Vector3.UnitY, 0.8f, 20, 48), true, default);
        }

        add(Make("nose", 32, 20, Egg(OnFace(new Vector2(0, -0.070f), 0.018f), new Vector3(0.050f, 0.043f, 0.048f)), (_, _) => Mix(Skin, Blush, 0.45f), Rig.Head), true, default);
    }

    private static void Beard(Action<Mesh, bool, Vector3> add)
    {
        const float reach = 1.72f;                                              // how far round the beard goes (from the front)
        // The beard: from a line on the cheeks, out over the chin and down to a point, with locks.
        Vector3 F(float u, float v)
        {
            float th = (u * 2 - 1) * reach, side = MathF.Abs(u * 2 - 1);
            float top = -0.165f + 0.20f * side * side;
            Vector3 a = OnHead(th, top, -0.012f);
            Vector3 b = OnHead(th, top, 0.05f) + new Vector3(0, -0.16f, 0.03f * (1 - side));
            float lock_ = 0.5f + 0.5f * MathF.Cos(side * 3.5f * MathF.Tau);
            var c = Head + new Vector3(MathF.Sin(th) * 0.135f, -0.60f + 0.40f * MathF.Pow(side, 1.1f) - 0.045f * lock_, 0.14f * (1 - side * 0.9f) + 0.06f);
            Vector3 p = a * ((1 - v) * (1 - v)) + b * (2 * v * (1 - v)) + c * (v * v);
            float ridge = 0.016f * (lock_ - 0.5f) * MathF.Sin(MathF.Min(1, v * 1.3f) * MathF.PI * 0.8f);
            return p + Vector3.Normalize(new Vector3(MathF.Sin(th), -0.1f, MathF.Cos(th))) * ridge;
        }
        add(Make("beard", 120, 40, F, (u, v) =>
        {
            float lock_ = 0.5f + 0.5f * MathF.Cos(MathF.Abs(u * 2 - 1) * 3.5f * MathF.Tau);
            return Mix(GingerDark, Ginger, 0.35f + 0.65f * lock_);
        }, Rig.Head, Head + new Vector3(0, -0.2f, -0.1f)), true, default);

        // A smile between moustache and beard.
        add(Painted("mouth", (p, h) => OnFace(p, h + MathF.Max(0, -0.165f - p.Y) * 0.75f), new Vector2(0, -0.170f), u =>
        {
            float a = u * MathF.Tau;
            return new Vector2(MathF.Cos(a) * 0.056f, MathF.Sin(a) * (MathF.Sin(a) > 0 ? 0.012f : 0.052f));
        }, 0.040f, Hex("#5a1210"), Rig.Head, Head), false, default);

        // Hair round the back, from ear to ear, with a ragged lower edge.
        add(Make("hair", 96, 20, (u, v) =>
        {
            float from = 1.12f + 0.42f * Smooth(0.25f, 0.6f, v);
            float th = from + u * (MathF.Tau - 2 * from);
            float low = -0.235f - 0.030f * MathF.Cos(u * 9 * MathF.Tau);
            float y = 0.24f + (low - 0.24f) * v;
            float edge = MathF.Sin(MathF.Min(1, u * 8) * MathF.PI / 2) * MathF.Sin(MathF.Min(1, (1 - u) * 8) * MathF.PI / 2);
            return OnHead(th, y, (-0.01f + 0.055f * MathF.Sin(MathF.Min(1, v * 1.15f) * MathF.PI * 0.88f)) * edge - 0.01f * (1 - edge));
        }, (u, _) => Mix(GingerDark, Ginger, 0.5f + 0.5f * MathF.Cos(u * 9 * MathF.Tau)), Rig.Head, Head), true, default);
    }

    private static void Hat(Action<Mesh, bool, Vector3> add)
    {
        // Built upright round (0,0,0) = the middle of the brim, then pushed back on the head.
        Matrix4x4 on = Matrix4x4.CreateRotationX(-0.24f) * Matrix4x4.CreateRotationZ(0.05f) * Matrix4x4.CreateTranslation(Head + new Vector3(0, 0.185f, -0.020f));
        void Put(Mesh m, bool line = true) => add(Moved(m, on), line, default);

        Vector3 Brim(float u, float v)
        {
            float a = u * MathF.Tau;
            float wave = 0.022f * MathF.Sin(3 * a + 0.6f) + 0.014f * MathF.Sin(5 * a + 2f);
            const float inner = 0.24f, outer = 0.545f;
            float r, y;
            if (v < 0.45f) { float t = v / 0.45f; r = inner + (outer - inner) * t; y = 0.018f; }
            else if (v > 0.55f) { float t = (v - 0.55f) / 0.45f; r = outer - (outer - inner) * t; y = -0.018f; }
            else { float t = (v - 0.45f) / 0.10f * MathF.PI; r = outer + 0.018f * MathF.Sin(t); y = 0.018f * MathF.Cos(t); }
            float f = (r - inner) / (outer - inner);
            y += -0.075f * f * f + wave * f + 0.03f * f * MathF.Abs(MathF.Cos(a));          // droops, a little less at the sides
            return new Vector3(MathF.Cos(a) * r, y, MathF.Sin(a) * r * 0.97f);
        }
        Put(Make("brim", 96, 40, Brim, (_, v) => v < 0.5f ? Red : Hex("#74211f", 0.8f), Rig.Hat, new Vector3(0, -0.001f, 0)));

        Vector3[] line = { new(0, -0.02f, 0), new(0, 0.16f, 0), new(0.015f, 0.34f, -0.015f), new(0.065f, 0.50f, -0.03f), new(0.165f, 0.60f, -0.03f), new(0.275f, 0.60f, -0.01f), new(0.325f, 0.53f, 0.01f) };
        float[] wide = { 0.318f, 0.272f, 0.205f, 0.140f, 0.088f, 0.048f, 0.020f };
        var crown = Loft(line, wide, Vector3.UnitZ, 1f, (u, t) => 0.035f * MathF.Sin(t * 30f + MathF.Cos(u * MathF.Tau) * 1.4f) * Smooth(0.25f, 0.6f, t), 0.1f, 0.9f);
        Put(Make("crown", 64, 80, crown, (_, v) => Mix(RedDark, Red, 0.55f + v * 0.9f), Rig.Hat));

        Put(Make("band", 64, 24, Loft(new Vector3[] { new(0, 0.030f, 0), new(0, 0.115f, 0) }, new[] { 0.330f, 0.308f }, Vector3.UnitZ, 1f, null, 0.04f, 0.04f), (_, _) => Gold, Rig.Hat));

        // Gold spots, like the 2D hat.
        foreach (var (u, v, r) in new[] { (0.02f, 0.40f, 0.050f), (0.20f, 0.33f, 0.036f), (0.40f, 0.44f, 0.045f), (0.60f, 0.34f, 0.040f), (0.82f, 0.36f, 0.042f), (0.93f, 0.56f, 0.032f), (0.14f, 0.55f, 0.030f), (0.55f, 0.58f, 0.028f) })
        {
            Vector3 c0 = crown(u, v);
            Vector3 du = Vector3.Normalize(crown(u + 0.01f, v) - c0), dv = Vector3.Normalize(crown(u, v + 0.01f) - c0);
            float pu = 0.01f / (crown(u + 0.01f, v) - c0).Length(), pv = 0.01f / (crown(u, v + 0.01f) - c0).Length();
            Vector3 axis = Along(line, (v - 0.1f) / 0.8f);
            Put(Painted("spot", (p, h) =>
            {
                Vector3 at = crown(u + p.X * pu, v + p.Y * pv);
                return at + Vector3.Normalize(at - axis) * h;
            }, Vector2.Zero, Oval(r, r * 0.95f), 0.004f, Gold, Rig.Hat, axis, 28, 6), false);
        }
    }

    private static readonly Vector3[] BodyLine = { new(0, 0.96f, -0.01f), new(0, 0.86f, -0.01f), new(0, 0.70f, 0.0f), new(0, 0.55f, 0.01f), new(0, 0.38f, 0.0f), new(0, 0.16f, 0f) };
    private static readonly float[] BodyWide = { 0.095f, 0.190f, 0.205f, 0.205f, 0.270f, 0.345f };

    private static void Body(Action<Mesh, bool, Vector3> add)
    {
        static float Fold(float u, float t) => 0.055f * Smooth(0.60f, 1f, t) * MathF.Sin(u * 9 * MathF.Tau + 0.7f);
        var robe = Loft(BodyLine, BodyWide, Vector3.UnitX, 0.84f, Fold, 0.3f, 0.02f);
        add(Make("robe", 108, 90, robe, (u, v) =>
        {
            if (v > 0.9f) return Hex("#4a0d0d", 0.4f);                                                  // the dark inside of the hem
            float t = (v - 0.1f) / 0.8f;
            float fold = Smooth(0.6f, 1f, t) * (0.5f - 0.5f * MathF.Sin(u * 9 * MathF.Tau + 0.7f));
            return Mix(Red, RedDark, fold * 0.8f);
        }, Rig.Spine), true, default);

        // Gold hem, and a wavy gold line above it like the one on the 2D robe.
        Vector3 Ring(float u, float t, float h)
        {
            Vector3 p = robe(u, 0.1f + 0.8f * t), c = Along(BodyLine, t);
            return p + Vector3.Normalize(new Vector3(p.X - c.X, 0, p.Z - c.Z)) * h;
        }
        Mesh Trim(string n, Func<float, float> at, float half, float thick, Vector4 col) => Make(n, 144, 16, (u, v) =>
        {
            float a = v * MathF.Tau;
            return Ring(u, at(u) + half * MathF.Cos(a), thick * MathF.Sin(a));
        }, (_, _) => col, Rig.Spine, null);
        add(Trim("hem", _ => 0.955f, 0.036f, 0.016f, Gold), true, default);
        add(Trim("wave", u => 0.80f + 0.022f * MathF.Sin(u * 7 * MathF.Tau), 0.010f, 0.007f, Gold), false, default);
        add(Trim("belt", _ => 0.56f, 0.030f, 0.024f, Hex("#6b3a1c")), true, default);

        Vector3 front = Ring(0.75f, 0.56f, 0.02f);
        if (front.Z < 0) front = Ring(0.25f, 0.56f, 0.02f);
        add(Make("buckle", 48, 16, (u, v) =>
        {
            float a = u * MathF.Tau, b = v * MathF.Tau;
            float sq = 1 / MathF.Pow(MathF.Pow(MathF.Abs(MathF.Cos(a)), 5) + MathF.Pow(MathF.Abs(MathF.Sin(a)), 5), 0.2f);
            float r = 0.042f * sq + 0.011f * MathF.Cos(b);
            return front + new Vector3(MathF.Cos(a) * r, MathF.Sin(a) * r, 0.012f + 0.011f * MathF.Sin(b));
        }, (_, _) => Gold, Rig.Spine, null), true, default);

        foreach (int s in new[] { -1, 1 })
        {
            int foot = s < 0 ? Rig.RFoot : Rig.LFoot;
            float x = s * 0.115f;
            add(Tube("leg", new Vector3[] { new(x, 0.34f, 0), new(x, 0.12f, 0) }, new[] { 0.060f, 0.055f }, Hex("#4a2a1c"), foot), true, default);
            add(Tube("boot", new Vector3[] { new(x, 0.175f, -0.012f), new(x, 0.085f, -0.010f), new(x * 1.04f, 0.060f, 0.065f), new(x * 1.12f, 0.062f, 0.165f), new(x * 1.18f, 0.100f, 0.235f), new(x * 1.18f, 0.150f, 0.232f) },
                new[] { 0.074f, 0.074f, 0.070f, 0.060f, 0.034f, 0.014f }, Boot, foot, Vector3.UnitX, 0.92f, 28, 60), true, default);
            add(Make("bootTop", 40, 12, (u, v) =>
            {
                float a = u * MathF.Tau, b = v * MathF.Tau, r = 0.076f + 0.015f * MathF.Cos(b);
                return new Vector3(x + MathF.Cos(a) * r, 0.180f + 0.020f * MathF.Sin(b), -0.012f + MathF.Sin(a) * r);
            }, (_, _) => GoldDark, foot), true, default);
        }
    }

    private static readonly Vector3 StaffFoot = new(-0.400f, 0.0f, 0.28f), StaffTop = new(-0.660f, 1.50f, 0.16f);

    private static void Arms(Action<Mesh, bool, Vector3> add)
    {
        Vector3 grip = Vector3.Lerp(StaffFoot, StaffTop, 0.445f);
        // Right arm to the staff, left arm a little out from the body, both in wide sleeves.
        Arm(Rig.RUpper, Rig.RFore, Rig.RHand, new Vector3(-0.150f, 0.850f, -0.005f), new Vector3(-0.330f, 0.690f, 0.00f), grip + new Vector3(0.055f, -0.02f, -0.060f), grip, true);
        Arm(Rig.LUpper, Rig.LFore, Rig.LHand, new Vector3(0.150f, 0.850f, -0.005f), new Vector3(0.320f, 0.680f, -0.01f), new Vector3(0.430f, 0.535f, 0.080f), new Vector3(0.462f, 0.478f, 0.108f), false);

        void Arm(int upper, int fore, int hand, Vector3 shoulder, Vector3 elbow, Vector3 wrist, Vector3 palm, bool grips)
        {
            Vector3 along = Vector3.Normalize(wrist - elbow);
            Vector3 cuff = wrist - along * 0.02f;
            var sleeve = Loft(new[] { shoulder, Vector3.Lerp(shoulder, elbow, 0.55f) + new Vector3(0, 0.02f, 0), elbow, Vector3.Lerp(elbow, cuff, 0.6f), cuff },
                new[] { 0.092f, 0.092f, 0.090f, 0.108f, 0.128f }, Vector3.UnitZ, 0.95f, null, 0.5f, -0.45f);      // the end is pushed in: an open sleeve
            add(Make("sleeve", 40, 70, sleeve, (_, v) => v > 0.905f ? Hex("#4a0d0d", 0.35f) : Mix(RedDark, Red, 0.75f + v * 0.4f), fore), true, default);
            Vector3 x = Vector3.Normalize(Vector3.Cross(along, Vector3.UnitY)), y = Vector3.Cross(x, along);
            add(Make("cuff", 48, 14, (u, v) =>
            {
                float a = u * MathF.Tau, b = v * MathF.Tau, r = 0.128f + 0.013f * MathF.Cos(b);
                return cuff + (x * MathF.Cos(a) + y * MathF.Sin(a)) * r + along * (0.020f * MathF.Sin(b));
            }, (_, _) => Gold, fore), true, default);

            add(Tube("wrist", new[] { elbow + along * 0.08f, wrist, Vector3.Lerp(wrist, palm, 0.7f) }, new[] { 0.040f, 0.042f, 0.046f }, Skin, hand, Vector3.UnitZ), true, default);
            if (grips)
            {
                Vector3 up = Vector3.Normalize(StaffTop - StaffFoot);
                for (int i = 0; i < 4; i++)                                                       // four fingers round the staff
                {
                    Vector3 c = palm + up * (0.048f - i * 0.033f);
                    Vector3 P(float deg, float r) { float a = deg * MathF.PI / 180; return c + new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r); }
                    add(Tube("finger", new[] { P(-35, 0.055f), P(20, 0.050f), P(80, 0.050f), P(140, 0.048f), P(190, 0.044f) }, new[] { 0.021f, 0.021f, 0.021f, 0.020f, 0.017f }, Skin, hand, Vector3.UnitY, 1f, 16, 32), true, default);
                }
                add(Tube("thumb", new[] { palm + new Vector3(0.045f, -0.01f, -0.05f), palm + new Vector3(0.00f, 0.045f, -0.052f), palm + new Vector3(-0.035f, 0.078f, -0.03f) }, new[] { 0.026f, 0.024f, 0.018f }, Skin, hand, Vector3.UnitZ), true, default);
            }
            else
            {
                Vector3 d = Vector3.Normalize(palm - wrist);
                add(Make("palm", 28, 20, Egg(palm, new Vector3(0.042f, 0.056f, 0.050f)), (_, _) => Skin, hand), true, default);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 root = palm + d * 0.02f + new Vector3(0.000f, 0, (i - 1.5f) * 0.027f);
                    add(Tube("finger", new[] { root, root + d * 0.050f + new Vector3(0.006f, 0, (i - 1.5f) * 0.006f), root + d * 0.080f + new Vector3(-0.014f, -0.012f, (i - 1.5f) * 0.008f) }, new[] { 0.021f, 0.020f, 0.016f }, Skin, hand, Vector3.UnitZ, 1f, 16, 24), true, default);
                }
                add(Tube("thumb", new[] { palm + new Vector3(-0.01f, 0.01f, 0.035f), palm + new Vector3(-0.02f, -0.015f, 0.075f), palm + new Vector3(-0.03f, -0.045f, 0.085f) }, new[] { 0.023f, 0.021f, 0.016f }, Skin, hand, Vector3.UnitX, 1f, 16, 24), true, default);
            }
        }
    }

    private static void Staff(Action<Mesh, bool, Vector3> add)
    {
        var line = new Vector3[7];
        for (int i = 0; i < 7; i++) line[i] = Vector3.Lerp(StaffFoot, StaffTop, i / 6f) + new Vector3(i is 1 or 5 ? 0.010f : i == 3 ? -0.006f : 0, 0, 0);
        add(Tube("staff", line, new[] { 0.030f, 0.026f, 0.029f, 0.025f, 0.027f, 0.030f, 0.046f }, Wood, Rig.RHand, Vector3.UnitX, 1f, 20, 80,
            (u, t) => 0.10f * MathF.Sin(u * MathF.Tau * 2 + t * 25)), true, default);
        Vector3 top = StaffTop;
        add(Make("ring", 40, 12, (u, v) =>
        {
            float a = u * MathF.Tau, b = v * MathF.Tau, r = 0.050f + 0.013f * MathF.Cos(b);
            return top + new Vector3(MathF.Cos(a) * r, -0.02f + 0.013f * MathF.Sin(b), MathF.Sin(a) * r);
        }, (_, _) => GoldDark, Rig.RHand), true, default);

        // Three tongues and a bright heart.
        Mesh Flame(string n, float size, float height, Vector4 c, Vector3 off, float sway) => Tube(n, new[] { top + off, top + off + new Vector3(sway * 0.2f, height * 0.25f, 0), top + off + new Vector3(sway * 0.1f, height * 0.5f, 0), top + off + new Vector3(sway * 0.6f, height * 0.78f, 0), top + off + new Vector3(sway * 1.5f, height, 0) },
            new[] { 0.55f * size, size, 0.78f * size, 0.36f * size, 0.02f * size }, c, Rig.RHand, Vector3.UnitX, 0.9f, 28, 60);
        add(Flame("flame", 0.092f, 0.34f, Hex("#d9541a"), new Vector3(0, 0.02f, 0), 0.035f), true, new Vector3(0.42f, 0.09f, 0.0f));
        add(Flame("flameLeft", 0.052f, 0.20f, Hex("#d9541a"), new Vector3(-0.055f, 0.03f, 0.01f), -0.030f), true, new Vector3(0.42f, 0.09f, 0.0f));
        add(Flame("flameRight", 0.050f, 0.17f, Hex("#d9541a"), new Vector3(0.060f, 0.03f, 0.01f), 0.035f), true, new Vector3(0.42f, 0.09f, 0.0f));
        add(Flame("flameHeart", 0.055f, 0.20f, Hex("#f2b840"), new Vector3(0, 0.035f, 0.048f), 0.018f), false, new Vector3(0.65f, 0.36f, 0.04f));
    }
}
