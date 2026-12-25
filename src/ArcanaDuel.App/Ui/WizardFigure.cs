using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Media;

namespace ArcanaDuel.App.Ui;

/// <summary>Which side of the circle a wizard looks to, and what it is doing. Away = your side, looking right into the ring;
/// Toward = the other side, looking left into the ring.</summary>
internal enum Facing { Toward, Away }
internal enum Pose { Stand, Cast, Hit, Down }

/// <summary>
/// A stick-figure wizard: a round tan head, dot eyes, a big spotted hat, a bell of a robe and limbs of one pen line, with a
/// cream sticker edge around the whole figure. Our own drawings, a parody of the doodle stick figures Wizard101 fans know
/// (user, 2026-12-03: "we can take from them, just parody it"); no picture of theirs is used. Each school has its own hat,
/// hair, face and staff. Four poses: stand, cast (a hop with the staff up), hit (thrown back, eyes shut) and down (flat on
/// the ground, crosses for eyes, hat off). Drawn in a 0..100 wide, 0..160 tall frame, looking right; the other side
/// is the mirror image. A minion is one of the doodles of <c>doodles.txt</c> instead, half as tall as a wizard.
/// </summary>
internal sealed class WizardFigure : FrameworkElement
{
    private const string Ink = DoodlePart.Ink;
    private const double Limb = 3.1;

    private readonly List<DoodlePart> _parts = new();
    private string _school = "fire";
    private string _colour = "#c8452b";
    private Facing _facing = Facing.Away;
    private Pose _pose = Pose.Stand;

    public WizardFigure() => IsHitTestVisible = false;

    private IReadOnlyList<string> _wearing = Array.Empty<string>();

    /// <summary>The looks (<c>gear.hat.fire</c>, the <c>Look</c> of each worn piece, C7) of the gear this wizard wears. Only the hat, robe, boots and wand show on the figure; a piece
    /// that is worn in another slot, or has no drawing, changes nothing. Empty = the wizard as it always was.</summary>
    public IReadOnlyList<string>? Wearing
    {
        get => _wearing;
        set
        {
            value ??= Array.Empty<string>();
            if (_wearing.SequenceEqual(value)) return;
            _wearing = value;
            InvalidateVisual();
        }
    }

    /// <summary>Draws the worn piece of this slot where the figure's own is, and says whether there was one (then the figure's own is left out). <paramref name="place"/> moves it in the
    /// 100 x 160 frame.</summary>
    private bool Wear(string slot, Matrix place)
    {
        string? key = _wearing.FirstOrDefault(k => k.StartsWith("gear." + slot + ".", StringComparison.Ordinal));
        if (key is null || Minion is not null) return false;
        if (Doodles.Parts(key, _school == "death" ? "#8a8fb0" : _colour, place) is not { } parts) return false;
        _parts.AddRange(parts);
        return true;
    }

    /// <summary>The id of the minion that stands here, or of what a wizard turned into. Null for a wizard.</summary>
    internal string? Minion { get; private set; }

    /// <summary>That picture is what a wizard turned into, so it is as large as one.</summary>
    internal bool IsShape { get; private set; }

    public void Set(string school, string colourHex, Facing facing, Pose pose, string? minion = null, bool isShape = false)
    {
        if (minion is not null && (minion.StartsWith("foe.", StringComparison.Ordinal) || minion.StartsWith("shape.", StringComparison.Ordinal)) && !Doodles.Has(minion))
            (minion, isShape) = (null, false);   // a run's enemy or a shape not drawn yet: a wizard
        if (_school == school && _colour == colourHex && _facing == facing && _pose == pose && Minion == minion && IsShape == isShape) return;
        (Minion, IsShape) = (minion, isShape);
        _school = school;
        _colour = colourHex;
        _facing = facing;
        _pose = pose;
        InvalidateVisual();
    }

    private Drawing? _shown;
    private string _shownFor = "";

    /// <summary>The figure in the new look, or null while it is painted. While a new pose is painted the last one stands there; a wizard's other poses are asked for with the first.</summary>
    private Drawing? Painted(string name, string wear)
    {
        string who = $"{(Minion is null ? _school : name)}|{_colour}|{wear}";
        if (who != _shownFor) (_shown, _shownFor) = (null, who);
        if (Doodles.Figure(name, _colour, wear, InvalidateVisual) is { } made) _shown = made;
        if (Minion is null)
            foreach (var pose in Enum.GetValues<Pose>())
                if (pose != _pose) Doodles.AskFigure($"wizard.{_school}.{pose.ToString().ToLowerInvariant()}", _colour, wear);
        return _shown;
    }

    /// <summary>It has a picture in the new look; the old drawing is only for one that has none.</summary>
    private static bool IsPainted(string name) => Doodles.HasFigure(name) && !Doodles.CannotPaint(name);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        dc.PushTransform(new ScaleTransform(w / 100.0, h / 160.0));
        // A little smaller than the frame, feet in the same place, so a raised staff stays inside the stage; mirrored for the other side.
        dc.PushTransform(new ScaleTransform(_facing == Facing.Toward ? -0.92 : 0.92, 0.92, 50, 157));

        if (Minion is { } kind)
        {
            DrawMinion(dc, IsPainted(kind) ? Painted(kind, "") : Doodles.For(kind, _colour));
            dc.Pop();
            dc.Pop();
            return;
        }

        // The ground shadow stays put; the body moves for the pose.
        dc.DrawEllipse(Faded("#0a1a1b", 0.42), null, new Point(50, 155), _pose == Pose.Down ? 42 : 25, 5.5);

        // Somebody whose school is not known yet: a pale wizard with a question mark.
        if (NewLook.On && !Logic.Palette.IsMainSchool(_school) && IsPainted("wizard.storm.stand"))
        {
            dc.PushOpacity(0.4);
            dc.DrawDrawing(Doodles.Figure("wizard.storm.stand", "#8a86a0", "", InvalidateVisual));
            dc.Pop();
            if (_facing == Facing.Toward) dc.PushTransform(new ScaleTransform(-1, 1, 50, 0));
            new LookBoard(dc, this).Words("?", 50, 62, 44, Inked.Title);
            if (_facing == Facing.Toward) dc.Pop();
            dc.Pop();
            dc.Pop();
            return;
        }

        // The new look: one painted picture for each school and pose, in the same frame, with the gear that is worn in its place.
        string figure = $"wizard.{_school}.{_pose.ToString().ToLowerInvariant()}";
        if (IsPainted(figure))
        {
            dc.DrawDrawing(Painted(figure, string.Join('|', _wearing)));
            dc.Pop();
            dc.Pop();
            return;
        }

        switch (_pose)
        {
            case Pose.Down:
                // The hat has landed upright on the ground behind; the wizard lies flat in front of it, feet towards the ring.
                var roll = new TransformGroup();
                roll.Children.Add(new ScaleTransform(0.74, 0.74, 50, 46));
                roll.Children.Add(new RotateTransform(-9, 50, 46));
                roll.Children.Add(new TranslateTransform(8, 88));
                dc.PushTransform(roll);
                Hat();
                Flush(dc);
                dc.Pop();

                var lie = new TransformGroup();
                lie.Children.Add(new ScaleTransform(0.78, 0.78, 50, 105));
                lie.Children.Add(new RotateTransform(-86, 50, 105));
                lie.Children.Add(new TranslateTransform(0, 41));
                dc.PushTransform(lie);
                Body();
                Head();
                Flush(dc);
                dc.Pop();
                break;

            case Pose.Hit:
                var rock = new TransformGroup();
                rock.Children.Add(new RotateTransform(-15, 46, 152));
                rock.Children.Add(new TranslateTransform(-3, 0));
                dc.PushTransform(rock);
                Body();
                Head();
                Hat();
                Flush(dc);
                dc.Pop();
                // Ouch marks on the side the blow came from.
                foreach (string mark in new[] { "M80 44 L92 36", "M83 56 L97 54", "M80 67 L92 73" }) Line(mark, 3.2, "#ffd24a");
                Flush(dc);
                break;

            case Pose.Cast:
                dc.PushTransform(new TranslateTransform(0, -6));     // both feet off the ground
                Body();
                Head();
                Hat();
                Flush(dc);
                dc.Pop();
                break;

            default:
                Body();
                Head();
                Hat();
                Flush(dc);
                break;
        }

        dc.Pop();
        dc.Pop();
    }

    // ---- a minion ----

    /// <summary>Its feet stand where a wizard's do (the ground of a doodle is at 80 of 90). It hops for a spell, rocks from a blow and
    /// ends up upside down.</summary>
    private void DrawMinion(DrawingContext dc, Drawing? doodle)
    {
        const double ground = 80, middle = 60;
        double size = IsShape ? 1.62 : 1.14;
        dc.DrawEllipse(Faded("#0a1a1b", 0.42), null, new Point(50, 155), 34, 5.5);
        var m = Matrix.Identity;
        m.Translate(-middle, -ground);
        m.Scale(size, size);
        switch (_pose)
        {
            case Pose.Cast: m.Rotate(7); m.Translate(0, -12); break;
            case Pose.Hit: m.Rotate(-14); m.Translate(-4, 0); break;
            case Pose.Down: m.Rotate(180); m.Translate(0, -88 * size / 1.14); break;
        }
        m.Translate(50, 154);
        dc.PushTransform(new MatrixTransform(m));
        dc.DrawDrawing(doodle);
        dc.Pop();
        string[] marks = _pose switch
        {
            _ when IsShape => Array.Empty<string>(),       // it fills the place where they would be
            Pose.Cast => new[] { "M104 70 L112 64", "M107 84 L117 83", "M92 60 L96 51" },
            Pose.Hit => new[] { "M96 84 L108 76", "M99 96 L113 94", "M96 107 L108 113" },
            _ => Array.Empty<string>(),
        };
        foreach (string mark in marks) Line(mark, 3, "#ffd24a");
        Flush(dc);
    }

    // ---- the body ----

    private void Body()
    {
        string robe = _school == "death" ? "#6b6f8a" : _colour;      // Death's own grey would vanish on the dark board
        string shade = Mix(robe, "#1a1420", 0.74);
        string trim = Trim();

        // Legs and shoes.
        (string Back, string Front, double BackX, double BackY, double FrontX, double FrontY) legs = _pose switch
        {
            Pose.Cast => ("M44 121 Q36 130 33 143", "M56 121 Q66 128 66 141", 33, 145, 66, 143),
            Pose.Hit => ("M45 121 L42 149", "M56 121 Q66 130 72 138", 42, 151, 73, 139),
            _ => ("M45 121 Q43 136 43 149", "M56 121 Q58 136 57 149", 43, 151, 57, 151),
        };
        Line(legs.Back, Limb, Ink);
        Line(legs.Front, Limb, Ink);
        Shoe(legs.BackX, legs.BackY, trim);
        Shoe(legs.FrontX, legs.FrontY, trim);

        // The far arm goes behind the robe, the staff arm in front.
        (string Arm, double X, double Y) far = _pose switch
        {
            Pose.Cast => ("M43 84 Q30 82 22 63", 21, 60),
            Pose.Hit => ("M43 84 Q28 86 18 76", 16, 75),
            Pose.Down => ("M43 84 Q30 80 22 70", 20, 68),
            _ => ("M42 84 Q26 92 33 108", 34, 109),
        };
        Line(far.Arm, Limb, Ink);
        Dot(far.X, far.Y, 4.0, Skin(), Ink, 1.5);

        // A bell of a robe with a wobbly hem, one flat shade on the far side, a rope belt and two hem spots.
        if (!Wear("robe", Matrix.Identity))
        {
            Shape("M42 73 Q39 98 28 121 Q35 127 42 122 Q50 128 58 122 Q65 127 72 120 Q61 98 58 73 Q50 77 42 73 Z", robe, 2.0);
            Detail("M42 74 Q39 98 29 121 Q35 126 40 123 Q45 99 47 76 Z", shade);
            DetailLine("M37 99 Q50 105 63 98", 3.0, trim);
            DetailLine("M58 101 Q61 107 59 112", 2.2, trim);
            DetailDot(51, 115, 2.6, trim);
            DetailDot(64, 114, 2.2, trim);
        }

        if (_pose == Pose.Down) return;

        // The staff: a crooked stick with the school's own sign on top, in the hand nearest the ring.
        if (_pose == Pose.Cast)
        {
            Line("M66 108 Q74 72 85 24", 3.6, "#8a5a2b", Ink);
            Sign(86, 16, 1.15);
            foreach (string ray in new[] { "M100 8 L107 3", "M102 19 L110 20", "M70 8 L64 2", "M86 0 L87 -8" }) Line(ray, 2.6, "#ffd24a");
            Line("M57 84 Q70 84 78 66", Limb, Ink);
            Dot(77.5, 62, 4.2, Skin(), Ink, 1.5);
        }
        else
        {
            Line("M80 152 Q77 110 81 78 Q79 58 80 40", 3.6, "#8a5a2b", Ink);
            Sign(80, 31, 1.0);
            Line("M57 84 Q66 96 78 95", Limb, Ink);
            Dot(79.5, 94.5, 4.2, Skin(), Ink, 1.5);
        }
    }

    private void Shoe(double x, double y, string colour)
    {
        if (Wear("boots", new Matrix(1, 0, 0, 1, x, y))) return;
        Shape(FormattableString.Invariant($"M{x - 4} {y + 3.4} Q{x - 5} {y - 3} {x} {y - 2.6} Q{x + 9} {y - 2} {x + 9} {y + 3.4} Z"), colour, 1.7);
    }

    // ---- the head ----

    private void Head()
    {
        string skin = Skin(), hair = Hair();

        // Hair that falls behind the head.
        switch (_school)
        {
            case "ice":       // long and straight
                Shape("M34 46 Q27 66 31 84 Q37 88 41 82 L59 82 Q64 88 69 83 Q72 64 66 46 Z", hair, 1.9);
                break;
            case "life":      // a big curly mop
                Shape("M36 44 Q26 46 28 55 Q21 60 27 67 Q25 76 34 75 Q38 80 43 75 L58 75 Q63 80 67 75 Q76 76 73 67 Q79 60 72 55 Q74 46 64 44 Z", hair, 1.9);
                break;
            case "myth":      // two plaits
                Shape("M35 58 Q27 63 30 70 Q25 76 30 82 Q27 88 31 93 Q36 92 35 86 Q39 80 35 75 Q39 68 39 62 Z", hair, 1.7);
                Shape("M65 58 Q73 63 70 70 Q75 76 70 82 Q73 88 69 93 Q64 92 65 86 Q61 80 65 75 Q61 68 61 62 Z", hair, 1.7);
                break;
            case "storm":     // stands on end
                Shape("M37 46 L25 43 L31 51 L21 54 L31 59 L24 67 L36 66 L64 66 L77 67 L69 59 L79 54 L69 51 L75 43 L63 46 Z", hair, 1.9);
                break;
        }

        Shape("M33 57 Q33 39 50 39.5 Q67.5 40 67 57 Q67 74 50 74 Q33 74.5 33 57 Z", skin, 2.0);

        if (_school == "fire")      // a short pointed beard along the jaw
            Shape("M34 61 Q38 63 41 66 Q52 71 66 61 Q67 71 60 76 L57 83 L52 77 L47 84 L43 76 Q35 72 34 61 Z", hair, 1.8);

        Face();

        switch (_school)
        {
            case "balance":   // a fine big moustache
                Shape("M55 63 Q46 60 40 66 Q37 69 34 66 Q37 74 46 71 Q52 70 55 66 Q58 70 64 71 Q72 73 74 65 Q71 69 68 66 Q63 60 55 63 Z", hair, 1.5);
                break;
            case "death":     // a thin drooping one
                DetailLine("M55 64 Q48 63 45 69 L44 78", 2.2, hair);
                DetailLine("M55 64 Q62 63 65 68 L66 77", 2.2, hair);
                break;
        }
    }

    private void Face()
    {
        const double lx = 48.5, rx = 61, y = 56.5;

        if (_pose == Pose.Down)
        {
            foreach (double x in new[] { lx, rx })
            {
                DetailLine(FormattableString.Invariant($"M{x - 3} {y - 3} L{x + 3} {y + 3}"), 2.1, Ink);
                DetailLine(FormattableString.Invariant($"M{x + 3} {y - 3} L{x - 3} {y + 3}"), 2.1, Ink);
            }
            DetailLine("M48 66 Q52 63 55 66 Q58 69 62 65", 2.0, Ink);
            Detail("M55 66.5 Q56 73 59.5 71 Q61 69 59.5 66.5 Z", "#e2685c");      // tongue out
            return;
        }
        if (_pose == Pose.Hit)
        {
            DetailLine("M45.5 53 L51 56.5 L45.5 60", 2.1, Ink);                    // eyes squeezed shut
            DetailLine("M64 53 L58.5 56.5 L64 60", 2.1, Ink);
            DetailLine("M47 67 L50.5 64.5 L54 67.5 L57.5 64.5 L61 67", 2.0, Ink);
            return;
        }

        bool cast = _pose == Pose.Cast;
        if (_school == "death" && !cast)
        {
            // Not impressed by any of this.
            DetailDot(lx, y + 0.6, 2.4, Ink);
            DetailDot(rx, y + 0.6, 2.4, Ink);
            DetailLine("M44.5 54 L52.5 54", 2.0, Ink);
            DetailLine("M57 54 L65 54", 2.0, Ink);
            DetailLine("M51 67 L60 66.6", 2.0, Ink);
            return;
        }

        double eye = cast ? 2.9 : 2.5;
        foreach (double x in new[] { lx, rx })
        {
            Detail(FormattableString.Invariant($"M{x - eye} {y} A{eye} {eye * 1.35} 0 1 0 {x + eye} {y} A{eye} {eye * 1.35} 0 1 0 {x - eye} {y} Z"), Ink);
            DetailDot(x + 0.8, y - 1.3, 0.9, "#ffffff");
        }
        _parts.Add(new DoodlePart(Geo("M39 63 A3.6 2.5 0 1 0 46 63 A3.6 2.5 0 1 0 39 63 Z"), Faded("#e2685c", 0.35), "", 0, true));

        if (cast)
        {
            // Shouting the spell.
            DetailLine("M44.5 50 Q48 47 51.5 49.5", 1.9, Ink);
            DetailLine("M58 49.5 Q61.5 47 65 50", 1.9, Ink);
            if (_school != "balance") Detail("M49 63.5 Q56 61.5 62 63 Q62 72.5 55.5 72 Q49.5 71.5 49 63.5 Z", "#7a2d20");
            if (_school != "balance") Detail("M52 69.5 Q55.5 67 59.5 69.5 Q57.5 72 55.5 71.8 Q53.5 71.6 52 69.5 Z", "#e2685c");
            return;
        }

        switch (_school)
        {
            case "fire":      // up for a fight
                DetailLine("M44.5 50.5 L52 53", 2.3, Ink);
                DetailLine("M57.5 53 L65 50.5", 2.3, Ink);
                DetailLine("M49 65 Q56 69.5 62 63", 2.0, Ink);
                break;
            case "storm":     // far too pleased
                DetailLine("M44.5 50 Q48 47 51.5 50", 1.8, Ink);
                DetailLine("M58 50 Q61.5 47 65 50", 1.8, Ink);
                Shape("M46 63 Q55 65 64 62 Q62 71 55 71 Q48 71 46 63 Z", "#ffffff", 1.7, detail: true);
                DetailLine("M55 64 L55 70.6", 1.1, Ink);
                break;
            case "myth":      // one eyebrow up
                DetailLine("M44.5 52 L51.5 51.5", 1.9, Ink);
                DetailLine("M57.5 49.5 Q61.5 45.5 65 49", 1.9, Ink);
                DetailLine("M50 66 Q56 69 62 64", 2.0, Ink);
                break;
            case "balance":
                DetailLine("M44.5 51 Q48 49 51.5 51", 1.9, Ink);
                DetailLine("M58 51 Q61.5 49 65 51", 1.9, Ink);
                break;
            default:          // a plain friendly smile
                DetailLine("M47 64 Q55 72 63 63", 2.0, Ink);
                break;
        }
    }

    // ---- the hat ----

    private void Hat()
    {
        if (Wear("hat", Matrix.Identity)) return;
        string hat = _school == "death" ? "#4d4f69" : Mix(_colour, "#241a30", 0.82);
        string trim = Trim();
        const string seat = "Q50 37 34 45 Z";       // where every crown sits on the brim
        (double X, double Y, double R)[] spots = { (46, 34, 3.2), (57, 27, 2.6), (49, 20, 2.1) };

        switch (_school)
        {
            case "fire":      // a tall cone with the tip blown forward
                Shape("M34 45 Q39 22 52 7 Q62 -4 78 5 Q67 7 64 16 Q66 31 67 44 " + seat, hat, 2.0);
                spots = new[] { (45.0, 33.0, 3.2), (57.0, 25.0, 2.7), (56.0, 12.0, 2.0) };
                break;
            case "ice":       // a straight cone with a snowball on top
                Shape("M34 45 Q42 24 50 7 Q59 24 67 44 " + seat, hat, 2.0);
                Dot(50, 6, 5.2, "#ffffff", Ink, 1.8);
                break;
            case "storm":     // bent twice, like a bolt
                Shape("M34 45 L40 27 L34 22 L54 -3 L54 12 L63 11 L67 44 " + seat, hat, 2.0);
                spots = new[] { (46.0, 34.0, 3.2), (57.0, 30.0, 2.6), (49.0, 16.0, 2.1) };
                break;
            case "myth":      // a cone with two silly wings
                Shape("M38 36 Q22 34 16 18 Q23 22 26 20 Q28 26 33 24 Q35 30 41 28 Z", trim, 1.7);
                Shape("M62 36 Q78 34 84 18 Q77 22 74 20 Q72 26 67 24 Q65 30 59 28 Z", trim, 1.7);
                Shape("M34 45 Q42 22 50 2 Q59 22 67 44 " + seat, hat, 2.0);
                break;
            case "life":      // a floppy mushroom of a hat with a leaf
                Line("M51 14 Q50 8 53 3", 2.6, "#6b4a2e", Ink);
                Shape("M53 5 Q60 -5 70 1 Q65 10 53 5 Z", "#8fd06a", 1.6);
                Shape("M34 45 Q25 18 50 12 Q76 16 67 44 " + seat, hat, 2.0);
                spots = new[] { (43.0, 31.0, 3.6), (57.0, 34.0, 2.6), (55.0, 21.0, 3.2) };
                break;
            case "death":     // the tip has given up and hangs down the back, with a bell
                Shape("M34 45 Q33 22 45 12 Q32 6 25 18 Q22 25 23 32 L18 31 Q15 16 22 8 Q34 -6 52 4 Q65 14 67 44 " + seat, hat, 2.0);
                Dot(20.5, 35, 4.0, "#ffd24a", Ink, 1.6);
                spots = new[] { (46.0, 33.0, 3.2), (57.0, 25.0, 2.7), (49.0, 15.0, 2.1) };
                break;
            case "balance":   // a low crown with a dent
                Shape("M36 45 Q35 24 43 17 Q50 22 57 16 Q66 24 65 44 Q50 37 36 45 Z", hat, 2.0);
                spots = new[] { (45.0, 32.0, 3.2), (57.0, 28.0, 2.6) };
                break;
            default:          // not picked yet: a plain cone
                Shape("M34 45 Q42 22 50 2 Q59 22 67 44 " + seat, hat, 2.0);
                break;
        }

        foreach (var (x, y, r) in spots) DetailDot(x, y, r, trim);

        // The brim, the same wobble on every hat; Balance's is wide.
        if (_school == "balance") Shape("M17 47 Q30 41 37 41 Q50 47 64 41 Q75 41 84 46 Q68 53 50 51 Q30 53 17 47 Z", hat, 2.0);
        else Shape("M24 46 Q31 42 35 41.5 Q50 47 66 41 Q72 42 77 45 Q66 52 50 50.5 Q34 52 24 46 Z", hat, 2.0);
        DetailLine("M36 41.5 Q50 47.5 65 41", 2.6, trim);
    }

    // ---- the staff's sign ----

    private void Sign(double x, double y, double s)
    {
        if (Wear("wand", new Matrix(s, 0, 0, s, x, y))) return;
        string P(string path)      // a path drawn round 0,0, moved to the staff's tip
        {
            var g = Geometry.Parse(path).Clone();
            g.Transform = new MatrixTransform(s, 0, 0, s, x, y);
            return g.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        switch (_school)
        {
            case "fire":
                Shape(P("M1 -12 Q9 -3 6 5 Q3 10 -2 9 Q-9 6 -6 -2 Q-4 -3 -3 0 Q-2 -7 1 -12 Z"), "#ff9a2e", 1.8);
                Detail(P("M1 -3 Q4 2 2 6 Q-2 8 -3 4 Q-1 2 1 -3 Z"), "#ffe27a");
                break;
            case "ice":
                Shape(P("M0 -11 L7 -2 L1 10 L-7 -1 Z"), "#c8ecff", 1.8);
                DetailLine(P("M-7 -1 L0 1 L7 -2"), 1.2, "#5c9cc4");
                break;
            case "storm":
                Shape(P("M2 -12 L-8 2 L-1 2 L-4 11 L8 -3 L1 -3 Z"), "#ffe04d", 1.8);
                break;
            case "myth":      // an eye
                Shape(P("M-10 0 Q0 -10 10 0 Q0 10 -10 0 Z"), "#ffffff", 1.8);
                Detail(P("M-4 0 A4 4 0 1 0 4 0 A4 4 0 1 0 -4 0 Z"), "#b88a12");
                Detail(P("M-1.8 0 A1.8 1.8 0 1 0 1.8 0 A1.8 1.8 0 1 0 -1.8 0 Z"), Ink);
                break;
            case "life":
                Shape(P("M0 9 Q-13 2 -8 -8 Q0 -10 0 -2 Q0 -10 8 -8 Q13 2 0 9 Z"), "#8fd06a", 1.8);
                DetailLine(P("M0 8 L0 -1"), 1.2, "#3d7a38");
                break;
            case "death":     // a round little skull
                Shape(P("M-8 -2 Q-8 -11 0 -11 Q8 -11 8 -2 Q8 3 5 4 L5 9 L-5 9 L-5 4 Q-8 3 -8 -2 Z"), "#f1eefb", 1.8);
                Detail(P("M-5.4 -2 A2.1 2.5 0 1 0 -1.2 -2 A2.1 2.5 0 1 0 -5.4 -2 Z M1.2 -2 A2.1 2.5 0 1 0 5.4 -2 A2.1 2.5 0 1 0 1.2 -2 Z"), Ink);
                DetailLine(P("M-2 5.5 L-2 8.6 M2 5.5 L2 8.6"), 1.2, Ink);
                break;
            case "balance":
                Line(P("M-10 -5 L10 -5 M0 -10 L0 8"), 2.4, "#ffd24a", Ink);
                Shape(P("M-14 -2 L-5 -2 Q-6 4 -9.5 4 Q-13 4 -14 -2 Z"), "#ffd24a", 1.5);
                Shape(P("M5 -2 L14 -2 Q13 4 9.5 4 Q6 4 5 -2 Z"), "#ffd24a", 1.5);
                break;
            default:          // not picked yet: a star
                Shape(P("M0 -10 L3 -3 L10 -3 L4.5 1.5 L6.5 9 L0 4.5 L-6.5 9 L-4.5 1.5 L-10 -3 L-3 -3 Z"), "#f7ead0", 1.6);
                break;
        }
    }

    // ---- colours ----

    private string Skin() => _school switch
    {
        "storm" => "#c98f5f",
        "myth" => "#c48d5c",
        "life" => "#a9734a",
        "death" => "#dcd8ea",
        "balance" => "#dba873",
        _ => "#f2cb9b",
    };

    private string Hair() => _school switch
    {
        "fire" => "#e0782f",
        "ice" => "#f4f7fa",
        "storm" => "#f0dc8a",
        "myth" => "#3a2a3c",
        "life" => "#4a2c1c",
        "death" => "#34324a",
        "balance" => "#6e4526",
        _ => "#b9a98c",
    };

    private string Trim() => _school switch
    {
        "death" => "#c9c4e4",
        "myth" => "#fff0b8",
        "balance" => "#ffe3a1",
        _ => "#ffd24a",
    };

    // ---- drawing ----

    private void Shape(string path, string fill, double ink, bool detail = false) =>
        _parts.Add(new DoodlePart(Geo(path), Theme.Brush(fill), Ink, ink, detail));

    private void Line(string path, double width, string colour) => _parts.Add(new DoodlePart(Geo(path), null, colour, width, false));

    /// <summary>A line with a pen edge of its own (the staff).</summary>
    private void Line(string path, double width, string colour, string edge)
    {
        _parts.Add(new DoodlePart(Geo(path), null, edge, width + 2.4, false));
        _parts.Add(new DoodlePart(Geo(path), null, colour, width, true));
    }

    private void Dot(double x, double y, double r, string fill, string line, double ink) =>
        _parts.Add(new DoodlePart(Circle(x, y, r), Theme.Brush(fill), line, ink, false));

    private void Detail(string path, string fill) => _parts.Add(new DoodlePart(Geo(path), Theme.Brush(fill), "", 0, true));
    private void DetailDot(double x, double y, double r, string fill) => _parts.Add(new DoodlePart(Circle(x, y, r), Theme.Brush(fill), "", 0, true));
    private void DetailLine(string path, double width, string colour) => _parts.Add(new DoodlePart(Geo(path), null, colour, width, true));

    /// <summary>Draws what was collected.</summary>
    private void Flush(DrawingContext dc)
    {
        DoodlePart.Draw(dc, _parts);
        _parts.Clear();
    }

    private static Geometry Geo(string path)
    {
        var g = Geometry.Parse(path);
        g.Freeze();
        return g;
    }

    private static Geometry Circle(double x, double y, double r)
    {
        var g = new EllipseGeometry(new Point(x, y), r, r);
        g.Freeze();
        return g;
    }

    private static SolidColorBrush Faded(string hex, double opacity)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
        b.Freeze();
        return b;
    }

    private static string Mix(string hex, string onto, double amount)
    {
        var a = (Color)ColorConverter.ConvertFromString(hex);
        var b = (Color)ColorConverter.ConvertFromString(onto);
        byte M(byte x, byte y) => (byte)Math.Round(x * amount + y * (1 - amount));
        return $"#{M(a.R, b.R):X2}{M(a.G, b.G):X2}{M(a.B, b.B):X2}";
    }
}
