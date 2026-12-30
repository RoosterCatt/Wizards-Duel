using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The first thing the game shows (the Gl2D twin of the WPF <c>TitleScreen</c>): the name in our own letters over a full ring, the seven schools, and the way in.
/// Enter or Space plays, Esc quits.</summary>
public sealed class TitleScreen : ScreenPage
{
    public event Action? PlayWanted;
    public event Action? SchoolsWanted;
    /// <summary>Change player (0.8.4.1, item 2): from the main screen, not the duel screen. Goes to the sign-in and comes back here.</summary>
    public event Action? PlayerWanted;
    /// <summary>Into a lobby, one's own or somebody else's.</summary>
    public event Action? OthersWanted;
    public event Action? QuitWanted;

    private readonly TextBlock press = PageParts.Label("Press Enter to play", 16, "#9fb8b0");
    private bool pulsing;

    public TitleScreen(string version)
    {
        if (NewLook.On)
        {
            Background = new PlaceBrush(Places.Square);
            Body.Children.Add(PaperView.Of(p => PlayPages.Title(p, version, (team, mark) => (PlaceSign.Name(team, mark), PlaceSign.Colour(team, mark)), () => PlayWanted?.Invoke(), () => OthersWanted?.Invoke(),
                () => SchoolsWanted?.Invoke(), () => PlayerWanted?.Invoke(), () => PageParts.OpenSettings(this), () => QuitWanted?.Invoke()), out var made));
            SettingsBoard = made.Buttons["TitleSettings"];
            Play = made.Buttons["TitlePlay"];
            foreach (string id in new[] { "PlayWithOthers", "TitleSchools", "ChangePlayer", "TitleQuit" }) Others.Add(made.Buttons[id]);
            return;
        }
        var ring = new BackdropRing { IsHitTestVisible = false, Opacity = NewLook.On ? 1 : 0.42 };
        if (NewLook.On) Background = new PlaceBrush(Places.Square);
        ring.Show(4, Scene());
        Body.Children.Add(ring);
        var dark = new RadialGradientBrush { RadiusX = 0.75, RadiusY = 0.75 };       // the dark corners (WPF RadialGradientBrush(#00081a1a, #c8081a1a))
        dark.GradientStops.Add(new GradientStop(Color.FromArgb(0, 8, 24, 26), 0));
        dark.GradientStops.Add(new GradientStop(Color.FromArgb(200, 8, 24, 26), 1));
        if (!NewLook.On) Body.Children.Add(new Border { Background = dark, IsHitTestVisible = false });

        var middle = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        middle.Children.Add(new TitleWords("WizardsDuel", NewLook.On ? 124 : 88) { HorizontalAlignment = HorizontalAlignment.Center });
        var tag = PageParts.Label("Seven schools. One ring. Bring your best cards.", 20, "#e9dcb8");
        tag.HorizontalAlignment = HorizontalAlignment.Center;
        tag.Margin = new Thickness(0, 10, 0, 22);

        var schools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 30) };
        foreach (var school in Palette.SchoolOrder)
        {
            var medal = SceneBackdrop.Medallion(school, 46);
            medal.Margin = new Thickness(7, 0, 7, 0);
            medal.ToolTip = Palette.SchoolName(school);
            schools.Children.Add(medal);
        }
        if (NewLook.On)
        {
            tag.Margin = new Thickness(0, 0, 0, 8);
            schools.Margin = new Thickness(0);
            var slip = Slip.Of(new StackPanel { Children = { tag, schools }, HorizontalAlignment = HorizontalAlignment.Center }, PaperLook.Paper, new Thickness(28, 9, 28, 12), lifted: true);
            slip.Margin = new Thickness(0, 4, 0, 18);
            middle.Children.Add(slip);
        }
        else
        {
            middle.Children.Add(tag);
            middle.Children.Add(schools);
        }

        var play = new ActionButton("Play", primary: true) { FontSize = 24, MinWidth = 220, Padding = new Thickness(30, 10, 30, 12), HorizontalAlignment = HorizontalAlignment.Center };
        play.Click += () => PlayWanted?.Invoke();
        if (NewLook.On) (play.FontSize, play.MinWidth) = (40, 300);
        Play = play;
        middle.Children.Add(play);

        var more = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var (text, act) in new (string, Action)[]
                 {
                     ("Play with others", () => OthersWanted?.Invoke()),
                     ("Schools", () => SchoolsWanted?.Invoke()),
                     ("Change player", () => PlayerWanted?.Invoke()),
                     ("Settings", () => PageParts.OpenSettings(this)),
                     ("Quit", () => QuitWanted?.Invoke()),
                 })
        {
            var b = PageParts.Button(text, act);
            b.MinWidth = 110;
            b.Margin = new Thickness(6, 0, 6, 0);
            more.Children.Add(b);
            if (text == "Settings") SettingsBoard = b; else Others.Add(b);
        }
        middle.Children.Add(more);

        press.HorizontalAlignment = HorizontalAlignment.Center;
        press.Margin = new Thickness(0, 26, 0, 0);
        if (NewLook.On) press.Visibility = Visibility.Collapsed;       // the scene behind it is too lively for pale words
        middle.Children.Add(press);
        Body.Children.Add(middle);

        var corner = PageParts.Label($"Version {version}", 13, "#9fb8b0");
        corner.HorizontalAlignment = HorizontalAlignment.Right;
        corner.VerticalAlignment = VerticalAlignment.Bottom;
        corner.Margin = new Thickness(0, 0, 14, 10);
        var low = Slip.Of(corner, PaperLook.Paper, new Thickness(10, 3, 10, 4));
        if (NewLook.On) (low.Margin, corner.Margin) = (new Thickness(0, 0, 10, 8), new Thickness(0));
        Body.Children.Add(low);
    }

    /// <summary>The Play board.</summary>
    public ActionButton Play { get; }

    /// <summary>The Settings board.</summary>
    public ActionButton SettingsBoard { get; private set; } = null!;

    /// <summary>Play with others, Schools, Change player and Quit, in that order.</summary>
    public List<ActionButton> Others { get; } = new();

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space) { PlayWanted?.Invoke(); e.Handled = true; }
        else if (e.Key == Key.Escape)                // pressed by accident all too easily, so it asks; the Quit board does not
        {
            e.Handled = true;
            Sketch.Ask(Body, "Quit", "Close the game?", "Quit", "Keep playing", answered: yes => { if (yes) QuitWanted?.Invoke(); });
        }
    }

    public override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (NewLook.On || pulsing || OwnerHost is not { } host) return;
        pulsing = true;       // "Press Enter to play" fades in and out for as long as the page is up
        host.Run(new DoubleAnimation(0.25, 1.0, TimeSpan.FromSeconds(1.2), v => press.Opacity = v) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
    }

    /// <summary>Four a side, every school once and one more of storm, standing in the ring.</summary>
    private static IEnumerable<(Seat, string)> Scene()
    {
        string[] order = { "fire", "ice", "storm", "myth", "life", "death", "balance", "storm" };
        for (int i = 0; i < 8; i++) yield return (new Seat(i / 4, i % 4), order[i]);
    }
}

/// <summary>The name of the game in our own letters: gold with a dark edge and a soft shadow.</summary>
public sealed class TitleWords : Element
{
    private readonly Lettering words;
    private static readonly SolidColorBrush Shadow = new(Color.FromArgb(120, 0, 0, 0));
    private static readonly LinearGradientBrush Gold = BuildGold();

    public TitleWords(string text, double height)
    {
        words = new Lettering(text, height, heavy: 1.3);
        Width = words.Width + 16;
        Height = height + 16;
        IsHitTestVisible = false;
    }

    // The yellow of Pass, Draw and Flee, from top to bottom.
    private static LinearGradientBrush BuildGold()
    {
        var g = new LinearGradientBrush(new Point(0.5, 0), new Point(0.5, 1));
        g.GradientStops.Add(new GradientStop(Color.Parse("#fffbb0"), 0));
        g.GradientStops.Add(new GradientStop(Color.Parse("#ffee00"), 0.45));
        g.GradientStops.Add(new GradientStop(Color.Parse("#e0b400"), 1));
        return g;
    }

    public override void OnRender(DrawingContext dc)
    {
        var b = RenderBounds;
        if (NewLook.On)
        {
            new LookBoard(dc, b).Words("WizardsDuel", b.Width / 2, 8, Height - 16, Inked.Title);
            return;
        }
        words.Draw(dc, b.X + 12, b.Y + 14, Shadow);
        words.Draw(dc, b.X + 8, b.Y + 8, Gold, GlTheme.Brush(Sketch.LetterEdge), 4);
    }
}
