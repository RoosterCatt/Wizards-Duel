using System;
using System.Collections.Generic;
using System.Text;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Words as shapes: the outlines of Lato Bold laid out in one or more lines, as a WPF <c>FormattedText.BuildGeometry</c> gives them (the card's
/// title and numbers are filled and then outlined, which needs the letters as a path). The same few words come again and again, so each is worked
/// out once. The font reader is not safe to use from two threads at once, so everything here goes through one lock.
/// </summary>
public static class CardLetters
{
    /// <summary>How tall a line is, for letters of height 1, when there are several (the WPF card uses 1.12).</summary>
    public const double LineSpacing = 1.12;

    /// <summary>The words as a path with their size. <see cref="Letters"/> has its top-left at (0, 0).</summary>
    public readonly record struct Laid(Geometry Letters, double Width, double Height, int LineCount);

    private static readonly object Gate = new();
    private static readonly TrueType Face = UiFonts.Lato().Atlas(true, 12).Face;
    private static readonly Dictionary<(string Text, double Size, double Width, int Lines), Laid> Built = new();
    private static readonly Dictionary<int, PathGeometry> Glyphs = new();

    /// <summary>
    /// The text in Lato Bold at <paramref name="size"/> pixels. With <paramref name="maxLines"/> 1 it is one line of its natural width and height and
    /// nothing is broken or cut. With more, it breaks at spaces to fit <paramref name="width"/> (a word wider than that breaks inside), the lines
    /// are centred in <paramref name="width"/> and <see cref="LineSpacing"/> apart, and what does not fit in the last line is cut with an ellipsis.
    /// </summary>
    public static Laid Lay(string text, double size, double width, int maxLines)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = (text, size, maxLines > 1 ? width : 0, maxLines);
        lock (Gate)
        {
            if (Built.TryGetValue(key, out var known)) return known;
            return Built[key] = Make(text, size, key.Item3, maxLines);
        }
    }

    /// <summary>The width of one line of text in Lato Bold (with its kerning).</summary>
    public static double Measure(string text, double size)
    {
        lock (Gate) return Advance(text, size / Face.UnitsPerEm);
    }

    private static double Advance(string text, double s)
    {
        double w = 0;
        int prev = -1;
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsControl(rune)) continue;
            int g = Face.GlyphIndex(rune.Value);
            if (prev >= 0) w += Face.Kerning(prev, g) * s;
            w += Face.AdvanceWidth(g) * s;
            prev = g;
        }
        return w;
    }

    private static Laid Make(string text, double size, double width, int maxLines)
    {
        double s = size / Face.UnitsPerEm;
        double ascent = Face.Ascent * s, descent = Face.Descent * s, natural = (Face.Ascent - Face.Descent + Face.LineGap) * s;
        List<string> lines = maxLines > 1 ? Wrap(text, s, width, maxLines) : new List<string> { text };
        double lineHeight = maxLines > 1 ? size * LineSpacing : natural;

        var path = new PathGeometry();
        double widest = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            double lineWidth = Advance(lines[i], s);
            widest = Math.Max(widest, lineWidth);
            double pen = maxLines > 1 ? (width - lineWidth) / 2 : 0;
            // In a tall line the letters stand in the middle of it; in the natural one the baseline is the font's ascent.
            double baseline = i * lineHeight + (maxLines > 1 ? (lineHeight - (ascent - descent)) / 2 : 0) + ascent;
            int prev = -1;
            foreach (var rune in lines[i].EnumerateRunes())
            {
                if (Rune.IsControl(rune)) continue;
                int g = Face.GlyphIndex(rune.Value);
                if (prev >= 0) pen += Face.Kerning(prev, g) * s;
                Append(path, Outline(g), s, pen, baseline);
                pen += Face.AdvanceWidth(g) * s;
                prev = g;
            }
        }
        return new Laid(new Geometry(path), widest, lines.Count * lineHeight, lines.Count);
    }

    private static PathGeometry Outline(int glyph)
    {
        if (!Glyphs.TryGetValue(glyph, out var path)) Glyphs[glyph] = path = Face.Outline(glyph);
        return path;
    }

    /// <summary>Copy a glyph (font units, y up) into <paramref name="to"/> as pixels: scaled, turned over, and put with its pen at <paramref name="x"/> on the baseline <paramref name="y"/>.</summary>
    private static void Append(PathGeometry to, PathGeometry glyph, double s, double x, double y)
    {
        PointD P(PointD p) => new(x + p.X * s, y - p.Y * s);
        foreach (var sub in glyph.SubPaths)
        {
            var start = P(sub.Start);
            to.MoveTo(start.X, start.Y);
            foreach (var seg in sub.Segments)
            {
                var end = P(seg.End);
                switch (seg.Kind)
                {
                    case SegmentKind.Line: to.LineTo(end.X, end.Y); break;
                    case SegmentKind.Quad:
                        var c = P(seg.C1);
                        to.QuadTo(c.X, c.Y, end.X, end.Y);
                        break;
                    default:
                        var c1 = P(seg.C1);
                        var c2 = P(seg.C2);
                        to.CubicTo(c1.X, c1.Y, c2.X, c2.Y, end.X, end.Y);
                        break;
                }
            }
            if (sub.Closed) to.Close();
        }
    }

    private static List<string> Wrap(string text, double s, double width, int maxLines)
    {
        var lines = new List<string>();
        string current = "";
        foreach (string word0 in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string word = word0;
            string joined = current.Length == 0 ? word : current + " " + word;
            if (Advance(joined, s) <= width + 0.01) { current = joined; continue; }
            if (current.Length > 0) { lines.Add(current); current = ""; }
            // A word wider than the place breaks inside.
            while (word.Length > 1 && Advance(word, s) > width + 0.01)
            {
                int take = 1;
                while (take < word.Length - 1 && Advance(word[..(take + 1)], s) <= width + 0.01) take++;
                lines.Add(word[..take]);
                word = word[take..];
            }
            current = word;
        }
        if (current.Length > 0) lines.Add(current);
        if (lines.Count == 0) lines.Add("");

        if (lines.Count > maxLines)
        {
            string last = string.Join(' ', lines.GetRange(maxLines - 1, lines.Count - maxLines + 1));
            lines.RemoveRange(maxLines - 1, lines.Count - maxLines + 1);
            while (last.Length > 0 && Advance(last + "…", s) > width + 0.01) last = last[..^1];
            lines.Add(last + "…");
        }
        return lines;
    }
}
