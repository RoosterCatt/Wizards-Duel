using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A plain choice button in a row (PvE or PvP, a wizard count). Gold when chosen. The Gl2D twin of the WPF <c>StartScreen.PickButton</c>.</summary>
public sealed class PickButton : Tappable
{
    private readonly Words words;
    private bool on;

    public PickButton(string text, double minWidth, string? tip)
    {
        CornerRadius = new CornerRadius(5);
        Margin = new Thickness(0, 0, 10, 0);
        MinWidth = minWidth;
        Padding = new Thickness(14, 7, 14, 8);
        words = new Words(text) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        Child = words;
        ToolTip = tip;
    }

    public bool On
    {
        get => on;
        set => on = value;
    }

    private string? poster;

    /// <summary>New look: the button as a poster, a picture over its words on paper of its own colour.</summary>
    internal void AsPoster(Element picture, string paper, double width)
    {
        poster = paper;
        (Width, Padding, words.Size, words.Margin) = (width, new Thickness(12, 14, 12, 16), 28, new Thickness(0, 8, 0, 0));
        Child = null;
        Child = new StackPanel { Children = { picture, words } };
    }

    /// <summary>What it says.</summary>
    public string Text
    {
        get => words.Text;
        set { words.Text = value; OwnerHost?.InvalidateLayout(); }
    }

    public override void OnRender(DrawingContext dc)
    {
        if (poster is { } paper)
        {
            (Exact, InnerLine, BorderThickness) = (true, false, new Thickness(3));
            (Background, BorderBrush) = (GlTheme.Brush(paper), on ? GlTheme.Brush(PageLook.PosterChosen) : null);
            base.OnRender(dc);
            return;
        }
        // A menu board: bright red when it is the one chosen, darker when not, brighter under the mouse; the chosen one's words in yellow, as "ON".
        var (wood, rim, letters) = Sketch.Board(on, IsMouseOver);
        (Background, BorderBrush, words.Foreground) = (wood, rim, on ? GlTheme.Brush(Sketch.Heading) : letters);
        BorderThickness = new Thickness(on ? 3 : 2.4);
        InnerLine = true;
        base.OnRender(dc);
    }

    /// <summary>The words of a board in our cut letters (what <see cref="Lettering"/> does with a sign the letters do not have, such as the minus, it does here too).</summary>
    private sealed class Words : Element
    {
        private string text;

        public Words(string text)
        {
            this.text = text;
            IsHitTestVisible = false;
        }

        public string Text { get => text; set => text = value ?? ""; }
        public Brush Foreground { get; set; } = GlTheme.Brush(Sketch.Letters);

        private bool OnPoster => Size > 20;

        private Lettering Letters => Lettering.Of(text, Size * 0.74, 1.15);

        /// <summary>The size of the words.</summary>
        public double Size { get; set; } = 18;

        protected override Size MeasureOverride(Size available) => new(Letters.Width + 3, Letters.Height + 3);

        public override void OnRender(DrawingContext dc)
        {
            if (NewLook.On)
            {
                var on = new LookBoard(dc, RenderBounds);
                double size = Size * .74, wide = Math.Max(1, on.Wide(text, size));
                size *= Math.Min(1.12, Math.Min(Letters.Width, (OnPoster ? RenderBounds.Width + 10 : Parent?.RenderBounds.Width ?? 999) - 10) / wide);
                on.Words(text, RenderBounds.Width / 2, (RenderBounds.Height - size) / 2, size, OnPoster ? Inked.Title : PageLook.OnButton(Parent is PickButton { On: true }, Parent is PickButton { IsMouseOver: true }));
                return;
            }
            var edge = GlTheme.Brush(Sketch.LetterEdge);
            Letters.Draw(dc, RenderBounds.X + 1.5, RenderBounds.Y + 1.5, Foreground, edge, 2.2);
        }
    }
}

/// <summary>The level of every wizard in the duel, with a button for lower and one for higher. The mouse wheel does NOT change it (it scrolls the page: 0.8.4.1, item 13). The Gl2D twin of the WPF <c>StartScreen.LevelPick</c>.</summary>
public sealed class LevelPick : Border
{
    private readonly TextBlock number = PageParts.Label("", 18, Sketch.Letters, bold: true);
    private readonly PickButton lower = new("\u2212", 38, "A lower level");
    private readonly PickButton higher = new("+", 38, "A higher level");
    private int level = WizardLevels.Default;

    /// <summary>The player picked this level.</summary>
    public event Action<int>? Changed;

    public LevelPick()
    {
        Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));        // so the gaps between the boards are part of it
        ToolTip = "Every wizard in the duel has this level. It decides health and power pips, and in PvP which cards may be used.";
        lower.Tapped += () => Pick(level - WizardLevels.Step);
        higher.Tapped += () => Pick(level + WizardLevels.Step);
        // Round, as the red arrow buttons of the options in the menus.
        foreach (var round in new[] { lower, higher }) { round.CornerRadius = new CornerRadius(19); round.Height = 38; round.Padding = new Thickness(0, 4, 0, 5); }
        var middle = new Border { Width = 44, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, Child = number };
        number.HorizontalAlignment = HorizontalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(lower);
        row.Children.Add(middle);
        row.Children.Add(higher);
        Child = row;
        Level = level;
    }

    public PickButton Lower => lower;
    public PickButton Higher => higher;

    /// <summary>The number shown.</summary>
    public string Shown => number.Text;

    public int Level
    {
        get => level;
        set
        {
            level = WizardLevels.Fit(value);
            PageParts.Say(number, level.ToString(System.Globalization.CultureInfo.InvariantCulture));
            lower.Opacity = level > WizardLevels.Lowest ? 1 : 0.45;
            higher.Opacity = level < WizardLevels.Highest ? 1 : 0.45;
        }
    }

    private void Pick(int next)
    {
        if (WizardLevels.Fit(next) == level) return;
        Level = next;
        Changed?.Invoke(level);
    }

    // No OnMouseWheel: the wheel only scrolls the page, it never changes a level (user, 0.8.4.1, item 13). The round boards step it.
}

/// <summary>One school as a mark with its name: our own emblem on a round medallion in the school's colour, the name under it. A gold frame and a tick when chosen.
/// <c>null</c> is Random (a die). The Gl2D twin of the WPF <c>StartScreen.SchoolTile</c>.</summary>
public sealed class SchoolTile : Tappable
{
    public const string RandomId = "random";

    private readonly string colour;
    private readonly Border medallion = new() { Width = 42, Height = 42, CornerRadius = new CornerRadius(21), BorderThickness = new Thickness(2) };
    private readonly Tick tick = new();
    private bool on;

    public SchoolTile(string? school)
    {
        string id = school ?? RandomId;
        colour = Palette.SchoolColour(school);
        string name = school is null ? "Random" : Palette.SchoolName(school);
        Name = name;

        CornerRadius = new CornerRadius(9);
        Margin = new Thickness(3);
        Padding = new Thickness(4, 6, 4, 6);
        ToolTip = school is null ? "A school and one of its decks, ready-made or your own, picked at random when the duel starts." : $"{name} school";

        medallion.Child = new SchoolMarkGlyph(id, GlTheme.Blend(colour, Palette.Paper, 0.38).Color) { Margin = new Thickness(7) };
        medallion.HorizontalAlignment = HorizontalAlignment.Center;

        var label = PageParts.Label(name, 14, Palette.Paper, bold: true);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.Margin = new Thickness(0, 4, 0, 0);

        var stack = new StackPanel();
        stack.Children.Add(medallion);
        stack.Children.Add(label);
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));       // a grid with only a star row has no height of its own in the toolkit
        grid.Children.Add(stack);
        grid.Children.Add(tick);
        Child = grid;
        Restyle();
    }

    /// <summary>The name of the school ("Random" for none).</summary>
    public string Name { get; }

    public bool On
    {
        get => on;
        set { on = value; Restyle(); }
    }

    private void Restyle()
    {
        Background = GlTheme.Blend(colour, Palette.FeltDeep, on ? 0.55 : 0.22);
        BorderBrush = on ? GlTheme.Brush(Sketch.Rim) : GlTheme.Blend(colour, Palette.FeltDeep, 0.7);
        BorderThickness = new Thickness(on ? 3 : 1.4);
        if (NewLook.On) (Exact, Background, BorderBrush) = (true, GlTheme.Brush(PageLook.Tile(colour, on)), on ? GlTheme.Brush(PaperLook.Gold) : null);
        medallion.Background = GlTheme.Blend(colour, "#0e2426", on ? 0.62 : 0.36);
        medallion.BorderBrush = GlTheme.Brush(colour);
        tick.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The tick of the chosen one, in the top right corner.</summary>
    private sealed class Tick : Element
    {
        private static readonly Geometry Mark = Geometry.Parse("M1 6 L5 10 L13 1");
        private static readonly Pen Ink = new(GlTheme.Brush(Sketch.Rim), 2.6, LineCap.Round, LineJoin.Round);

        public Tick()
        {
            Width = 15; Height = 12;
            HorizontalAlignment = HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Top;
            Margin = new Thickness(0, -3, -1, 0);
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc)
        {
            dc.PushTransform(Matrix2D.Translate((float)RenderBounds.X, (float)RenderBounds.Y));
            dc.DrawGeometry(null, Ink, Mark);
            dc.Pop();
        }
    }
}

/// <summary>The deck that is played now; a click goes to the decks. The Gl2D twin of the WPF <c>StartScreen.DeckButton</c>.</summary>
public sealed class DeckButton : Tappable
{
    private const int MostLetters = 18;      // the toolkit has no trimming: a long name is cut short with dots
    private readonly ShadowedText name = Sketch.OnBoard("", NewLook.On ? 19 : 15);
    private readonly TextBlock caption = PageParts.Label("Your deck", 13, "#f6e2c0");
    private readonly string label;

    public DeckButton(string label = "Your deck")
    {
        this.label = label;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        Child = new StackPanel { Children = { caption, name } };
        Background = Sketch.Wood;
        BorderBrush = GlTheme.Brush(Sketch.Rim);
        BorderThickness = new Thickness(2.4);
        CornerRadius = new CornerRadius(5);
        Margin = new Thickness(3, 3, 4, 5);
        InnerLine = true;
        Padding = new Thickness(8, 3, 8, 6);
    }

    /// <summary>The deck's name as it is shown.</summary>
    public string Shown => name.Text;

    /// <summary>The small words above the name.</summary>
    public string Caption => caption.Text;

    /// <summary>A click (or Enter): the decks.</summary>
    public event Action? Click { add => Tapped += value; remove => Tapped -= value; }

    /// <param name="deck">null = the school is random.</param>
    /// <param name="none">What to say then.</param>
    /// <param name="problem">Why the deck is no good for the duel that is picked, or null.</param>
    /// <param name="tip">The tip, when it is not the player's own deck.</param>
    public void Show(Deck? deck, string none, string? problem = null, string? tip = null)
    {
        string words = deck?.Name ?? none;
        name.Text = words.Length > MostLetters ? words[..(MostLetters - 1)] + "\u2026" : words;
        caption.Text = problem is null ? label : $"{label}, too few cards";
        if (NewLook.On) (caption.Visibility, name.Margin) = (problem is null ? Visibility.Collapsed : Visibility.Visible, new Thickness(4, 5, 4, 5));
        caption.Foreground = GlTheme.Brush(problem is null ? "#f6e2c0" : PageParts.Bad);
        ToolTip = tip ?? (deck is null ? "Click to look at your decks."
            : $"{deck.Name}: {Size(deck)}. {(problem is null ? "" : problem + " ")}Click to pick another deck or to make your own.");
        OwnerHost?.InvalidateLayout();
    }

    internal static string Size(Deck deck)
    {
        int cards = DeckRules.Count(deck, false), treasure = DeckRules.Count(deck, true);
        return treasure == 0 ? PageParts.Count(cards, "card") : $"{PageParts.Count(cards, "card")}, {PageParts.Count(treasure, "treasure card")}";
    }
}

/// <summary>A slider for how loud the sounds or the music are, 0 to 100% (<see cref="VolumeSlide"/>). The Gl2D twin of the WPF <c>SoundButton</c> (through <see cref="GlSounds"/>).</summary>
public sealed class SoundButton : ActionButton
{
    private readonly bool music;
    private double before;        // what it was before it was turned off with a key
    private bool dragged;

    public SoundButton(bool music = false) : base("")
    {
        this.music = music;
        before = music ? 0.5 : 0.8;
        MinWidth = 126;
        ToolTip = music ? "How loud the music is: drag, or turn the mouse wheel. In a duel, N turns it off and on." : "How loud the sounds are: drag, or turn the mouse wheel. In a duel, M turns them off and on.";
        Show();
    }

    /// <summary>The mouse let go of the knob.</summary>
    public event Action? LetGo;

    private double Volume => music ? GlSounds.MusicVolume : GlSounds.Volume;

    protected override bool OwnFace => true;

    public void OffOrOn()
    {
        double now = Volume;
        if (now > 0) before = now;
        Set(now > 0 ? 0 : before, keep: true);
    }

    private void Set(double volume, bool keep)
    {
        GlSounds.Set(volume, music, keep);
        Show();
    }

    /// <summary>"Sound: 80%".</summary>
    public void Show() => Text = VolumeSlide.Words(Volume, music);

    protected override Size MeasureOverride(Size available)
    {
        var board = base.MeasureOverride(available);
        return new Size(Math.Max(110, board.Width), board.Height);
    }

    public override void OnRender(DrawingContext dc)
    {
        Show();         // the volume may have been changed by a key
        base.OnRender(dc);
        var b = RenderBounds;
        VolumeSlide.Draw(new LookBoard(dc, b), b.Width, b.Height, FontSize * .74, Volume, music, IsOver || dragged);
    }

    private void Follow(Point mouse) => Set(VolumeSlide.At(PartScale.Local(this, mouse).X - RenderBounds.X, RenderBounds.Width, RenderBounds.Height), keep: false);

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        dragged = true;
        Focus();
        Follow(e.Position);
        e.Handled = true;
    }

    public override void OnMouseMove(MouseEventArgs e)
    {
        if (!dragged) return;
        Follow(e.Position);
        e.Handled = true;
    }

    public override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left || !dragged) return;
        dragged = false;
        Set(Volume, keep: true);
        e.Handled = true;
        LetGo?.Invoke();
    }

    public override void OnMouseLeave(MouseEventArgs e) { }        // the knob stays in the hand

    public override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Set(VolumeSlide.Turn(Volume, Math.Sign(e.Delta)), keep: true);
        e.Handled = true;
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is not (Key.Left or Key.Right)) return;
        Set(VolumeSlide.Turn(Volume, e.Key == Key.Right ? 1 : -1), keep: true);
        e.Handled = true;
    }
}
