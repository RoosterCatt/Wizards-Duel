using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>A page that shows or uses something of the settings: it hears what is chosen while they lie over it.</summary>
internal interface IHearsSettings
{
    void Heard(Settings now);
}

/// <summary>The parts the plain pages share (sign in, stats, play with others, the lobby).</summary>
internal static class PageParts
{
    public const string Quiet = "#cfe0d8";
    public const string Bad = "#ffb7a6", Good = "#8fd06a";

    /// <summary>A box to type one line in, with a hint while it is empty.</summary>
    public static (Border Box, TextBox Input) Field(string hint, double width, int maxLength, string automationId)
    {
        var input = new TextBox
        {
            FontFamily = Theme.Body, FontSize = 20, Foreground = Theme.Brush(Sketch.ParchmentInk), CaretBrush = Theme.Brush(Sketch.ParchmentInk), Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 0, 8, 0),
            MaxLength = maxLength,
        };
        System.Windows.Documents.Typography.SetNumeralStyle(input, FontNumeralStyle.Lining);
        AutomationProperties.SetAutomationId(input, automationId);
        AutomationProperties.SetName(input, hint);
        var ghost = Theme.Label(hint, 18, Theme.Body, "#8a7350");
        ghost.Margin = new Thickness(11, 0, 0, 0);
        ghost.VerticalAlignment = VerticalAlignment.Center;
        ghost.IsHitTestVisible = false;
        input.TextChanged += (_, _) => ghost.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var inner = new Grid();
        inner.Children.Add(ghost);
        inner.Children.Add(input);
        // A strip of parchment to write on.
        return (new StickerBorder
        {
            Child = inner, Width = width, Height = 44, CornerRadius = new CornerRadius(6), Background = Sketch.Sheet,
            BorderBrush = Theme.Brush(Sketch.ParchmentLine), BorderThickness = new Thickness(2),
        }, input);
    }

    /// <summary>A panel with a heading.</summary>
    public static (Border Panel, StackPanel Body) Panel(string heading, double width)
    {
        var body = new StackPanel();
        var h = Theme.Label(heading, 20 * Theme.TextScale, Theme.Heading, Palette.Paper, bold: true);
        h.Margin = new Thickness(0, 0, 0, 10);
        body.Children.Add(h);
        return (new StickerBorder
        {
            Child = body, Width = width, Padding = new Thickness(20, 14, 20, 18), Margin = new Thickness(10), CornerRadius = new CornerRadius(12),
            Background = Theme.Blend(Palette.FeltDeep, Palette.Felt, 0.9), BorderBrush = Theme.Brush(Sketch.RimDull), BorderThickness = new Thickness(2),
        }, body);
    }

    public static TextBlock Text(string text, double size = 16, string colour = Quiet, double bottom = 0, bool bold = false)
    {
        var t = Theme.Label(text, size * Theme.TextScale, bold ? Theme.Heading : Theme.Body, colour, bold);
        t.Margin = new Thickness(0, 0, 0, bottom);
        if (bold && size >= 26 && colour == Palette.Paper) Sketch.Title(t);         // the heading of a page: gold, as the titles of the game
        return t;
    }

    public static ActionButton Button(string text, string automationId, Action click, bool primary = false)
    {
        var b = new ActionButton(text, primary) { FontSize = 19, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0) };
        AutomationProperties.SetAutomationId(b, automationId);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>"12 duels, 7 won".</summary>
    public static string Short(Score s) => s.Duels == 0 ? "no duels yet" : $"{Count(s.Duels, "duel")}, {s.Won} won";

    public static string Count(int n, string one) => $"{n} {(n == 1 ? one : one + "s")}";

    /// <summary>Back to the main screen (user, 2026-12-05): Esc and the Menu button of every page. The window decides what that means
    /// where one is (it asks before a lobby with others or a duel is left).</summary>
    public static readonly RoutedUICommand Menu = new("Menu", "Menu", typeof(PageParts));

    /// <summary>The settings over whatever page is on the screen (user, 2026-12-29); the parameter is the tab. The window opens them, and F1 does it anywhere.</summary>
    public static readonly RoutedUICommand Settings = new("Settings", "Settings", typeof(PageParts));

    /// <summary>Opens the settings over the page <paramref name="from"/> is on.</summary>
    public static void OpenSettings(IInputElement from, int tab = ArcanaDuel.App.Logic.Pages.OptionPages.GameTab)
    {
        if (Settings.CanExecute(tab, from)) Settings.Execute(tab, from);
    }

    /// <summary>The Menu button of a page.</summary>
    public static ActionButton MenuButton()
    {
        // A click, not the button's Command: a command button is only enabled once WPF asks again, which it does on input.
        var b = new ActionButton("Menu") { FontSize = 19, Padding = new Thickness(18, 8, 18, 9), Margin = new Thickness(0, 0, 12, 0) };
        b.Click += (_, _) => GoToMenu(b);
        AutomationProperties.SetAutomationId(b, "Menu");
        b.ToolTip = "Back to the main screen. Esc does the same.";
        return b;
    }

    /// <summary>Goes to the main screen from <paramref name="from"/>; false when nothing there takes the command (a page shown alone).</summary>
    public static bool GoToMenu(IInputElement from)
    {
        if (!Menu.CanExecute(null, from)) return false;
        Menu.Execute(null, from);
        return true;
    }

    /// <summary>Esc closes this page as its own way back does, and never goes to the main screen: a page over career mode (user, 2026-12-25).</summary>
    public static void EscapeLeaves(DependencyObject page) => page.SetValue(LeavesProperty, true);
    internal static bool Leaves(DependencyObject page) => (bool)page.GetValue(LeavesProperty);
    private static readonly DependencyProperty LeavesProperty = DependencyProperty.RegisterAttached("Leaves", typeof(bool), typeof(PageParts), new PropertyMetadata(false));

    /// <summary>Esc goes to the main screen (or runs <paramref name="leave"/> when the page is shown alone), and the page gets the keys
    /// when it opens.</summary>
    public static void LeaveOnEscape(Panel page, Action leave)
    {
        page.Focusable = true;
        page.FocusVisualStyle = null;
        page.Loaded += (_, _) => { if (!page.IsKeyboardFocusWithin) page.Focus(); };
        page.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (Leaves(page) || !GoToMenu(page)) leave();
        };
    }

    /// <summary>Content in the middle of the page, with a scrollbar when the window is too small for it.</summary>
    public static ScrollViewer Scroll(UIElement content, VerticalAlignment vertical) => new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Focusable = false,
        Resources = { [typeof(System.Windows.Controls.Primitives.ScrollBar)] = CardBrowser.BarStyle() },
        Content = new Grid { VerticalAlignment = vertical, HorizontalAlignment = HorizontalAlignment.Center, Children = { content } },
    };
}
