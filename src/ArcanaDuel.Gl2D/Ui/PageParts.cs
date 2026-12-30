using System;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The parts the plain pages share (sign in, the coming-soon board, the start screen's buttons): the Gl2D twin of the WPF <c>PageParts</c>.</summary>
public static class PageParts
{
    public const string Quiet = "#cfe0d8";
    public const string Bad = "#ffb7a6", Good = "#8fd06a";

    /// <summary>The words of the menu pages a little larger (WPF <c>Theme.TextScale</c>). Only pages use it, never the duel or the cards.</summary>
    public const double TextScale = 1.12;

    /// <summary>A line of words in a colour (WPF <c>Theme.Label</c>): wraps where it is given a width. The toolkit has no text alignment, so a centred line is a block that is centred.</summary>
    public static TextBlock Label(string text, double size, string? colour = null, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = GlTheme.Brush(colour ?? Palette.Paper), FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
        TextWrapping = TextWrapping.Wrap,
    };

    /// <summary>Words of a page (WPF <c>PageParts.Text</c>), scaled by <see cref="TextScale"/>.</summary>
    public static TextBlock Text(string text, double size = 16, string colour = Quiet, double bottom = 0, bool bold = false)
    {
        var t = Label(text, size * TextScale, colour, bold);
        t.Margin = new Thickness(0, 0, 0, bottom);
        if (bold && size >= 26 && colour == Palette.Paper) t.Foreground = GlTheme.Brush(Sketch.Heading);   // a page title or big number: gold, as WPF PageParts.Text routes a bold paper 26+ through Sketch.Title
        return t;
    }

    /// <summary>The heading of a page: gold letters with a hard dark shadow, as the titles of the game (WPF <c>PageParts.Text</c> of a bold paper-coloured 26 or more, then <c>Sketch.Title</c>).</summary>
    public static ShadowedText Heading(string text, double size, double bottom = 0) =>
        new(text, size * TextScale, true, GlTheme.Brush(Sketch.Heading), GlTheme.Brush(Sketch.LetterEdge), 2.6, 300) { Margin = new Thickness(0, 0, 0, bottom) };

    /// <summary>A box to type one line in, with a hint while it is empty.</summary>
    public static (StickerBorder Box, TextBox Input) Field(string hint, double width, int maxLength) => Sketch.Field(hint, width, maxLength);

    /// <summary>A panel with a heading.</summary>
    public static (StickerBorder Panel, StackPanel Body) Panel(string heading, double width)
    {
        var body = new StackPanel();
        var h = Label(heading, 20 * TextScale, Palette.Paper, bold: true);
        h.Margin = new Thickness(0, 0, 0, 10);
        body.Children.Add(h);
        return (new StickerBorder
        {
            Child = body, Width = width, Padding = new Thickness(20, 14, 20, 18), Margin = new Thickness(10), CornerRadius = new CornerRadius(12),
            Background = GlTheme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = GlTheme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        }, body);
    }

    public static ActionButton Button(string text, Action click, bool primary = false)
    {
        var b = new ActionButton(text, primary) { FontSize = 19, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0) };
        b.Click += click;
        return b;
    }

    /// <summary>Changes the words of a block that is on a page already: the toolkit lays a page out again only when told, so this tells it.</summary>
    public static void Say(TextBlock block, string text)
    {
        if (block.Text == text) return;
        block.Text = text;
        block.OwnerHost?.InvalidateLayout();
    }

    /// <summary>The same for words with a shadow.</summary>
    public static void SayShadowed(ShadowedText block, string text)
    {
        if (block.Text == text) return;
        block.Text = text;
        block.OwnerHost?.InvalidateLayout();
    }

    /// <summary>"12 duels, 7 won".</summary>
    public static string Short(Score s) => s.Duels == 0 ? "no duels yet" : $"{Count(s.Duels, "duel")}, {s.Won} won";

    public static string Count(int n, string one) => $"{n} {(n == 1 ? one : one + "s")}";

    /// <summary>The Menu button of a page: it asks the page it is on to go to the main screen (what Esc does).</summary>
    public static ActionButton MenuButton()
    {
        var b = new ActionButton("Menu") { FontSize = 19, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 0, 12, 0), ToolTip = "Back to the main screen. Esc does the same." };
        b.Click += () => GoToMenu(b);
        return b;
    }

    /// <summary>Opens the settings over the page <paramref name="from"/> is on.</summary>
    public static void OpenSettings(Element from, int tab = ArcanaDuel.App.Logic.Pages.OptionPages.GameTab) => ScreenPage.Of(from)?.OpenSettings(tab);

    /// <summary>Goes to the main screen from the page <paramref name="from"/> is on; false when nothing there takes it (a page shown alone).</summary>
    public static bool GoToMenu(Element from) => ScreenPage.Of(from)?.GoToMenu() ?? false;

    /// <summary>Content in the middle of the page, with a scrollbar when the window is too small for it. (The content centres itself: the toolkit's grid with a star cell has no size of its own,
    /// so it cannot carry the centring the way the WPF page's grid does.)</summary>
    public static ScrollViewer Scroll(Element content, VerticalAlignment vertical)
    {
        content.HorizontalAlignment = HorizontalAlignment.Center;
        content.VerticalAlignment = vertical;
        return new ScrollViewer { Content = content };
    }
}
