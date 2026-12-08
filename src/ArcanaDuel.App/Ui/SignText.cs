using System.Globalization;
using System.Windows;
using System.Windows.Media;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>Text with little pictures in it, centred: what <see cref="CardSigns"/> says about a card. Breaks only at spaces, so a number
/// stays with its signs.</summary>
internal sealed class SignText : FrameworkElement
{
    /// <summary>How tall a sign is, for letters of height 1.</summary>
    private const double SignSize = 1.32;
    private const string VerbColour = "#6a1250";

    /// <summary>One bit of a line: letters or a sign, and where it starts.</summary>
    private readonly record struct Bit(double X, double Width, FormattedText? Letters, string? Sign);

    private sealed record Layout(IReadOnlyList<(IReadOnlyList<Bit> Bits, double Width)> Lines, double LineHeight)
    {
        public Size Size => new(Lines.Count == 0 ? 0 : Lines.Max(l => l.Width), Lines.Count * LineHeight);
    }

    // The same few hundred lines again and again: each is worked out once.
    private static readonly Dictionary<(string Text, double Size, double Width, string Colour, bool Dim), Layout> Known = new();

    private string _text = "", _colour = "#000000";
    private double _size = 15;
    private bool _dim;

    public SignText() => IsHitTestVisible = false;

    public string Text { get => _text; set { _text = value; InvalidateMeasure(); InvalidateVisual(); } }
    public double FontSize { get => _size; set { _size = value; InvalidateMeasure(); InvalidateVisual(); } }
    public string Colour { get => _colour; set { _colour = value; InvalidateVisual(); } }

    /// <summary>Less colour in the signs, for a card that cannot be paid for.</summary>
    public bool Dim { get => _dim; set { _dim = value; InvalidateVisual(); } }

    private Layout Lay(double width)
    {
        var key = (_text, _size, Math.Round(width, 1), _colour, _dim);
        if (Known.TryGetValue(key, out var known)) return known;

        double sign = _size * SignSize, space = _size * 0.26, narrow = _size * 0.16;
        var lines = new List<(IReadOnlyList<Bit>, double)>();
        var line = new List<Bit>();
        double x = 0;
        foreach (string word in _text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = new List<Bit>();
            double w = 0;
            foreach (string part in Parts(word))
            {
                if (part == " ") { w += narrow; continue; }
                if (part[0] == '{') { bits.Add(new Bit(w, sign, null, part[1..^1])); w += sign; continue; }
                var letters = Letters(part);
                bits.Add(new Bit(w, letters.WidthIncludingTrailingWhitespace, letters, null));
                w += letters.WidthIncludingTrailingWhitespace;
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

    /// <summary>"(3{round})" is "(3", "{round}", ")".</summary>
    internal static IEnumerable<string> Parts(string word)
    {
        for (int i = 0; i < word.Length;)
        {
            int end = word[i] == '{' ? word.IndexOf('}', i) + 1 : word[i] == ' ' ? i + 1 : word.IndexOfAny(new[] { '{', ' ' }, i);
            if (end <= 0) end = word.Length;
            yield return word[i..end];
            i = end;
        }
    }

    private FormattedText Letters(string text)
    {
        bool verb = CardSigns.Verbs.Contains(text);
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(Theme.Heading, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), _size, Theme.Brush(verb && !_dim ? VerbColour : _colour), 1.0);
        return ft;
    }

    internal double HeightIn(double width) => Lay(width).Size.Height;
    internal int LineCount(double width) => Lay(width).Lines.Count;

    /// <summary>The widest line: with less room than this something would stand out.</summary>
    internal double WidestLine(double width) => Lay(width).Size.Width;

    protected override Size MeasureOverride(Size available) => Lay(available.Width) is var all && double.IsInfinity(available.Width)
        ? all.Size : new Size(Math.Min(available.Width, all.Size.Width), all.Size.Height);

    protected override void OnRender(DrawingContext dc)
    {
        var all = Lay(ActualWidth);
        double y = 0, scale = _size * SignSize / (2 * Doodles.SignReach);
        foreach (var (bits, width) in all.Lines)
        {
            double left = (ActualWidth - width) / 2, mid = y + all.LineHeight / 2;
            foreach (var bit in bits)
                if (bit.Letters is { } letters) dc.DrawText(letters, new Point(left + bit.X, mid - letters.Height / 2));
                else
                {
                    dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, left + bit.X + bit.Width / 2, mid));
                    dc.DrawDrawing(Doodles.Sign(bit.Sign!, _dim));
                    dc.Pop();
                }
            y += all.LineHeight;
        }
    }
}
