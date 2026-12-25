using ArcanaDuel.App.Logic;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The weight of text, as WPF <c>FontWeight</c> (only the two the screens use).</summary>
public enum FontWeight { Normal, Bold }

/// <summary>Whether a <see cref="TextBlock"/> wraps, as WPF <c>TextWrapping</c>.</summary>
public enum TextWrapping { NoWrap, Wrap }

/// <summary>One run of text with its own weight and/or colour, as WPF's <c>Run</c> inline.</summary>
public sealed class Run
{
    public string Text { get; set; } = "";
    public FontWeight? FontWeight { get; set; }
    public Brush? Foreground { get; set; }

    public Run() { }
    public Run(string text) => Text = text;
    public Run(string text, FontWeight weight) { Text = text; FontWeight = weight; }
    public Run(string text, Brush foreground) { Text = text; Foreground = foreground; }
}

/// <summary>
/// A block of text drawn through the <see cref="GlyphAtlas"/>, as WPF's <c>TextBlock</c>: a weight and colour for the whole block, or
/// per-run weights/colours in <see cref="Inlines"/>; optional word wrapping. Measures and draws at <see cref="FontSize"/> pixels.
/// Atlases are cached by (weight, size) in the font provider, so a size used every frame is rasterised once.
/// </summary>
public sealed class TextBlock : Element
{
    private static UiFonts? sharedFonts;

    public string Text { get; set; } = "";
    public double FontSize { get; set; } = 16;
    public Brush Foreground { get; set; } = SolidColorBrush.Hex("#000000");
    public FontWeight FontWeight { get; set; } = FontWeight.Normal;
    public TextWrapping TextWrapping { get; set; } = TextWrapping.NoWrap;

    /// <summary>Each line in the middle of the block (WPF <c>TextAlignment.Center</c>), for words that wrap.</summary>
    public bool CentreLines { get; set; }

    /// <summary>Per-run text. When empty, the whole block is <see cref="Text"/> in the block's weight/colour.</summary>
    public List<Run> Inlines { get; } = new();

    /// <summary>The fonts to measure and draw with. Defaults to the host's, else a shared Lato.</summary>
    public IFontProvider? FontProvider { get; set; }

    private IFontProvider Fonts => FontProvider ?? OwnerHost?.Fonts ?? (sharedFonts ??= UiFonts.Lato());

    private readonly record struct Piece(string Text, bool Bold, Brush Brush, double Width);
    private readonly List<List<Piece>> lines = new();
    private double lineHeight;

    private IEnumerable<Run> EffectiveRuns()
    {
        if (Inlines.Count > 0) return Inlines;
        return new[] { new Run(Text) { FontWeight = FontWeight, Foreground = Foreground } };
    }

    protected override Size MeasureOverride(Size available)
    {
        var fonts = Fonts;
        lineHeight = fonts.Atlas(FontWeight == FontWeight.Bold, FontSize).LineHeight;
        lines.Clear();

        bool wrap = TextWrapping == TextWrapping.Wrap && !double.IsInfinity(available.Width);
        var current = new List<Piece>();
        double lineW = 0, maxW = 0;

        void Break()
        {
            lines.Add(current);
            maxW = Math.Max(maxW, lineW);
            current = new List<Piece>();
            lineW = 0;
        }

        foreach (var run in EffectiveRuns())
        {
            bool bold = (run.FontWeight ?? FontWeight) == FontWeight.Bold;
            var brush = run.Foreground ?? Foreground;
            var atlas = fonts.Atlas(bold, FontSize);
            string text = run.Text ?? "";
            if (!wrap)
            {
                // No wrapping: one piece per run (and per explicit newline), measured whole so a single run matches the atlas exactly.
                foreach (var seg in SplitNewlines(text))
                {
                    if (seg.NewlineBefore) Break();
                    if (seg.Text.Length == 0) continue;
                    double w = atlas.Measure(seg.Text, kern: true).Width;
                    current.Add(new Piece(seg.Text, bold, brush, w));
                    lineW += w;
                }
                continue;
            }
            foreach (var word in SplitWords(text))
            {
                if (word.NewlineBefore) Break();
                if (word.Text.Length == 0) continue;
                double w = atlas.Measure(word.Text, kern: true).Width;
                if (lineW + w > available.Width && lineW > 0) Break();
                current.Add(new Piece(word.Text, bold, brush, w));
                lineW += w;
            }
        }
        Break();
        return new Size(maxW, lines.Count * lineHeight);
    }

    protected override Size ArrangeOverride(Size finalSize) => finalSize;

    public override void OnRender(DrawingContext dc)
    {
        var fonts = Fonts;
        double top = RenderBounds.Y;
        bool paper = NewLook.On && Ground.IsPaper(Parent);
        if (NewLook.On && IsHeading)
        {
            var board = new LookBoard(dc, RenderBounds);
            double size = FontSize * .76;
            if (lines.Count > 1)
            {
                var (rows, small) = PageLook.Lay(board.Wide, Text, size, Math.Max(1, RenderBounds.Width), lines.Count);
                double from = (lines.Count - rows.Count) * lineHeight / 2;
                for (int i = 0; i < rows.Count; i++)
                    board.Words(rows[i], CentreLines ? RenderBounds.Width / 2 : 0, from + i * lineHeight + (lineHeight - small) / 2 - small * .04, small, PageLook.Heading(Foreground is SolidColorBrush said ? Ground.Hex(said.Color) : "#ffffff"), CentreLines ? .5 : 0);
                return;
            }
            double wide = Math.Max(1, board.Wide(Text, size)), k = Math.Min(1, Math.Max(RenderBounds.Width, lines[0].Sum(p => p.Width)) / wide), left = CentreLines ? (RenderBounds.Width - wide * k) / 2 : 0;
            board.Words(Text, left, (lineHeight - size * k) / 2 - size * .04, size * k, PageLook.Heading(Foreground is SolidColorBrush f ? Ground.Hex(f.Color) : "#ffffff"), 0);
            return;
        }
        foreach (var line in lines)
        {
            double x = RenderBounds.X;
            if (CentreLines && line.Count > 0)
            {
                // A word is measured with the space after it: the one at the end of the line does not count.
                var last = line[^1];
                double space = last.Width - fonts.Atlas(last.Bold, FontSize).Measure(last.Text.TrimEnd(' '), kern: true).Width;
                x += (RenderBounds.Width - line.Sum(p => p.Width) + space) / 2;
            }
            foreach (var piece in line)
            {
                var atlas = fonts.Atlas(piece.Bold, FontSize);
                float baseline = (float)(top + atlas.Ascent);
                atlas.Draw(dc.Canvas, piece.Text, (float)x, baseline, Solid(paper ? OnPaper(piece.Brush) : piece.Brush), kern: true);
                x += piece.Width;
            }
            top += lineHeight;
        }
    }

    /// <summary>The ink for words that are not a <see cref="TextBlock"/>: by what they lie on, as in one.</summary>
    internal static Brush On(Element? parent, Brush brush) => NewLook.On && Ground.IsPaper(parent) ? OnPaper(brush) : brush;

    private static Brush OnPaper(Brush brush) => brush is SolidColorBrush { Color: { A: > 0 } c } ? GlTheme.Brush(PageLook.OnPaper(Ground.Hex(c))) : brush;

    /// <summary>New look: false for large bold words that are no heading.</summary>
    internal bool MayBeCut { get; set; } = true;

    /// <summary>Large bold words in up to three lines are cut out of paper in the new look.</summary>
    private bool IsHeading => MayBeCut && FontWeight == FontWeight.Bold && FontSize >= 18 && Inlines.Count == 0 && (lines.Count == 1 || lines.Count <= 3 && PageLook.IsLongHeading(Text)) && Text is { Length: > 0 and < 60 } t && (FontSize >= 20 || !char.IsAsciiDigit(t[0])) && ArcanaDuel.App.Logic.Letters.CanWrite(t);

    private static ColorF Solid(Brush brush)
    {
        if (brush is SolidColorBrush s)
        {
            var c = s.Color.ToColorF();
            return new ColorF(c.R, c.G, c.B, c.A * (float)Math.Clamp(brush.Opacity, 0, 1));
        }
        return ColorF.Black;
    }

    private readonly record struct Token(string Text, bool NewlineBefore);

    private static IEnumerable<Token> SplitNewlines(string s)
    {
        bool nl = false;
        foreach (var part in s.Split('\n'))
        {
            yield return new Token(part, nl);
            nl = true;
        }
    }

    // Words keep their trailing space so wrapping measures words with the space that follows.
    private static IEnumerable<Token> SplitWords(string s)
    {
        foreach (var token in SplitNewlines(s))
        {
            bool nl = token.NewlineBefore;
            int i = 0;
            string line = token.Text;
            while (i < line.Length)
            {
                int start = i;
                while (i < line.Length && line[i] != ' ') i++;
                while (i < line.Length && line[i] == ' ') i++;
                yield return new Token(line.Substring(start, i - start), nl);
                nl = false;
            }
            if (line.Length == 0) yield return new Token("", nl);
        }
    }
}
