using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace ArcanaDuel.App.Ui;

/// <summary>A button of the game: deep red with a gold rim, as the menu buttons of Wizard101 (the user's picture of its options page),
/// drawn as a doodle sticker (<see cref="Sketch"/>). The one to press has a wider rim. When it cannot be used it dims and its tooltip says
/// why (from <c>WhyNot</c>).</summary>
internal class ActionButton : Button
{
    private bool _picked = true, _toggle;
    private readonly bool _board;

    public ActionButton(string text, bool primary = false) : this(text, primary, board: true) { }

    /// <param name="board">False for a button that draws itself (the boards of a duel): a plain template.</param>
    protected ActionButton(string text, bool primary, bool board)
    {
        _board = board;
        Content = text;
        FontFamily = Theme.Heading;
        FontSize = 16;
        FontWeight = FontWeights.Bold;
        Padding = new Thickness(14, 6, 14, 7);
        Margin = new Thickness(0, 0, 8, 0);
        Cursor = Cursors.Hand;
        if (board)
        {
            BorderThickness = new Thickness(primary ? 3 : 2.4);       // the one to press: a wider rim, the same colours
            Template = Board();
            Paint();
        }
        else
        {
            BorderThickness = new Thickness(primary ? 0 : 1.4);
            Foreground = primary ? Theme.Ink : Theme.Paper;
            Background = primary ? Theme.Gold : Theme.Brush("#2f6162");
            BorderBrush = Theme.Brush("#3a6e6f");
            Template = Plain();
        }
    }

    /// <summary>Enables or disables the button; a non-null reason dims it and shows the reason on hover.</summary>
    public virtual void SetReason(string? reason)
    {
        IsEnabled = reason is null;
        Opacity = reason is null ? 1.0 : 0.5;
        ToolTip = reason;
    }

    /// <summary>In a row of boards that is a choice: true for the picked one (bright), false for the others (darker wood).</summary>
    public bool Picked
    {
        get => _picked;
        set
        {
            (_picked, _toggle) = (value, true);
            Paint();
        }
    }

    /// <summary>New look: it is a tab of a page, in this colour.</summary>
    internal string? TabColour { get; set; }

    private void Paint()
    {
        if (!_board) return;
        var (wood, rim, letters) = Sketch.Board(_picked, IsMouseOver && IsEnabled);
        (Background, BorderBrush, Foreground) = (wood, rim, _toggle && _picked ? Theme.Brush(Sketch.Heading) : letters);
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        Paint();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Paint();
    }

    /// <summary>The board of a button without anything on it.</summary>
    protected static FrameworkElementFactory BoardOnly()
    {
        var border = new FrameworkElementFactory(typeof(StickerBorder));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(StickerBorder.InnerLineProperty, true);
        border.SetValue(MarginProperty, new Thickness(3, 3, 4, 5));      // room for the sticker edge and the shadow
        Bind(border);
        return border;
    }

    private ControlTemplate Board()
    {
        var border = BoardOnly();
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        content.SetBinding(MarginProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
        content.SetValue(ContentPresenter.ContentTemplateSelectorProperty, WordsOnly.Instance);     // words in our cut letters, a drawing as it is
        border.AppendChild(content);
        return new ControlTemplate(typeof(ActionButton)) { VisualTree = border };
    }

    private static readonly System.Windows.Media.Effects.DropShadowEffect LetterEdge = Edge();

    private static System.Windows.Media.Effects.DropShadowEffect Edge()
    {
        var e = new System.Windows.Media.Effects.DropShadowEffect
        {
            Color = (Color)ColorConverter.ConvertFromString(Sketch.LetterEdge), ShadowDepth = 1.6, Direction = 290, BlurRadius = 0, Opacity = 1,
        };
        e.Freeze();
        return e;
    }

    /// <summary>Puts words in our cut letters; anything else (a drawing, a panel) is shown as it is.</summary>
    private sealed class WordsOnly : DataTemplateSelector
    {
        public static readonly WordsOnly Instance = new();
        private static readonly DataTemplate Words = Make();

        private static DataTemplate Make()
        {
            var words = new FrameworkElementFactory(typeof(LetteredText));
            words.SetBinding(LetteredText.TextProperty, new Binding());
            var t = new DataTemplate { VisualTree = words };
            t.Seal();
            return t;
        }

        public override DataTemplate? SelectTemplate(object item, DependencyObject container) => item is string ? Words : null;
    }

    private ControlTemplate Plain()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
        Bind(border);
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        content.SetBinding(MarginProperty, new Binding("Padding") { RelativeSource = RelativeSource.TemplatedParent });
        border.AppendChild(content);
        return new ControlTemplate(typeof(ActionButton)) { VisualTree = border };
    }

    private static void Bind(FrameworkElementFactory border)
    {
        border.SetBinding(Border.BackgroundProperty, new Binding("Background") { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderBrushProperty, new Binding("BorderBrush") { RelativeSource = RelativeSource.TemplatedParent });
        border.SetBinding(Border.BorderThicknessProperty, new Binding("BorderThickness") { RelativeSource = RelativeSource.TemplatedParent });
    }
}
