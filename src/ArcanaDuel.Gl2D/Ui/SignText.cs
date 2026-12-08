using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Text with little pictures in it, centred: what <see cref="CardSigns"/> says about a card. Breaks only at spaces, so a number
/// stays with its signs. Letters are Lato Bold; a sign is a <see cref="CardArt.Sign"/>.</summary>
public sealed class SignText : Element
{
    /// <summary>How tall a sign is, for letters of height 1.</summary>
    private const double SignSize = 1.32;
    private const string VerbColour = "#6a1250";

    /// <summary>One bit of a line: letters or a sign, and where it starts.</summary>
    private readonly record struct Bit(double X, double Width, string? Letters, string? Sign);

    private sealed record Layout(IReadOnlyList<(IReadOnlyList<Bit> Bits, double Width)> Lines, double LineHeight)
    {
        public Size Size => new(Lines.Count == 0 ? 0 : Lines.Max(l => l.Width), Lines.Count * LineHeight);
    }

    // The same few hundred lines again and again: each is worked out once.
    private static readonly Dictionary<(string Text, double Size, double Width), Layout> Known = new();

    private string text = "", colour = "#000000";
    private double size = 15;

    public SignText() => IsHitTestVisible = false;

    public string Text { get => text; set => text = value ?? ""; }
    public double FontSize { get => size; set => size = value; }
    public string Colour { get => colour; set => colour = value; }

    /// <summary>Less colour in the signs, for a card that cannot be paid for.</summary>
    public bool Dim { get; set; }

    private Layout Lay(double width)
    {
        var key = (text, size, Math.Round(width, 1));
        lock (Known)
        {
            if (Known.TryGetValue(key, out var known)) return known;

            double sign = size * SignSize, space = size * 0.26, narrow = size * 0.16;
            var lines = new List<(IReadOnlyList<Bit>, double)>();
            var line = new List<Bit>();
            double x = 0;
            foreach (string word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var bits = new List<Bit>();
                double w = 0;
                foreach (string part in Parts(word))
                {
                    if (part == " ") { w += narrow; continue; }
                    if (part[0] == '{') { bits.Add(new Bit(w, sign, null, part[1..^1])); w += sign; continue; }
                    double letters = CardLetters.Measure(part, size);
                    bits.Add(new Bit(w, letters, part, null));
                    w += letters;
                }
                if (line.Count > 0 && x + space + w > width + 0.01)
                {
                    lines.Add((line, x));
                    (line, x) = (new List<Bit>(), 0);
                }
                double start = line.Count > 0 ? x + space : 0;
                line.AddRange(bits.Select(b => b with { X = b.X + start }));
                x = start + w;
            }
            if (line.Count > 0) lines.Add((line, x));
            return Known[key] = new Layout(lines, Math.Ceiling(sign * 1.02));
        }
    }

    /// <summary>"(3{round})" is "(3", "{round}", ")".</summary>
    public static IEnumerable<string> Parts(string word)
    {
        for (int i = 0; i < word.Length;)
        {
            int end = word[i] == '{' ? word.IndexOf('}', i) + 1 : word[i] == ' ' ? i + 1 : word.IndexOfAny(new[] { '{', ' ' }, i);
            if (end <= 0) end = word.Length;
            yield return word[i..end];
            i = end;
        }
    }

    public double HeightIn(double width) => Lay(width).Size.Height;
    public int LineCount(double width) => Lay(width).Lines.Count;

    /// <summary>The widest line: with less room than this something would stand out.</summary>
    public double WidestLine(double width) => Lay(width).Size.Width;

    protected override Size MeasureOverride(Size available) => Lay(available.Width) is var all && double.IsInfinity(available.Width)
        ? all.Size : new Size(Math.Min(available.Width, all.Size.Width), all.Size.Height);

    public override void OnRender(DrawingContext dc)
    {
        var all = Lay(RenderBounds.Width);
        double y = RenderBounds.Y, scale = size * SignSize / (2 * CardArt.SignReach);
        var atlas = dc.Fonts.Atlas(true, size);
        foreach (var (bits, width) in all.Lines)
        {
            double left = RenderBounds.X + (RenderBounds.Width - width) / 2, mid = y + all.LineHeight / 2;
            foreach (var bit in bits)
                if (bit.Letters is { } letters)
                {
                    bool verb = CardSigns.Verbs.Contains(letters);
                    dc.DrawText(letters, true, size, GlTheme.Brush(verb && !Dim ? VerbColour : colour), new Point(left + bit.X, mid - atlas.LineHeight / 2));
                }
                else
                {
                    dc.PushTransform(new ArcanaDuel.Render.Draw2D.Matrix2D((float)scale, 0, 0, (float)scale, (float)(left + bit.X + bit.Width / 2), (float)mid));
                    CardArt.Sign(bit.Sign!, Dim).Draw(dc);
                    dc.Pop();
                }
            y += all.LineHeight;
        }
    }
}
