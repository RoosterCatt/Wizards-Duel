using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The first thing the game shows (user, 2026-12-05, item 9a): the name in our own letters over a full ring, the seven schools,
/// and the way in. Enter or Space plays.</summary>
internal sealed class TitleScreen : Grid
{
    public event Action? PlayWanted;
    public event Action? SchoolsWanted;
    /// <summary>Change player (user, 2026-12-07, 0.8.4.1 item 2): from the main screen, not the duel screen. Goes to the sign-in and comes back here.</summary>
    public event Action? PlayerWanted;
    /// <summary>Into a lobby, one's own or somebody else's (user, 2026-12-05: from the main screen).</summary>
    public event Action? OthersWanted;
    public event Action? QuitWanted;

    public TitleScreen(string version)
    {
        Background = Sketch.Felt;
        Focusable = true;
        ClipToBounds = true;

        if (NewLook.On)
        {
            Background = LookPage.Picture(Places.Square);
            Children.Add(PaperView.Of(p => PlayPages.Title(p, version, (team, mark) => (PlaceSign.Name(team, mark), PlaceSign.Colour(team, mark)), () => PlayWanted?.Invoke(), () => OthersWanted?.Invoke(),
                () => SchoolsWanted?.Invoke(), () => PlayerWanted?.Invoke(), () => PageParts.OpenSettings(this), () => QuitWanted?.Invoke())));
            Keys();
            return;
        }
        var ring = new CircleView { IsHitTestVisible = false, Opacity = NewLook.On ? 1 : 0.42 };
        ring.Show(Scene(), 4, Array.Empty<Seat>(), null);
        SceneBackdrop.HidePlates(ring);
        Children.Add(ring);
        if (!NewLook.On) Children.Add(new Border { Background = new RadialGradientBrush(Color.FromArgb(0, 8, 24, 26), Color.FromArgb(200, 8, 24, 26)) { RadiusX = 0.75, RadiusY = 0.75 }, IsHitTestVisible = false });

        var middle = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        middle.Children.Add(new TitleWords("WizardsDuel", NewLook.On ? 124 : 88) { HorizontalAlignment = HorizontalAlignment.Center });
        var tag = Theme.Label("Seven schools. One ring. Bring your best cards.", 20, Theme.Body, "#e9dcb8");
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
            var slip = LookPage.OnSheet(new StackPanel { Children = { tag, schools }, HorizontalAlignment = HorizontalAlignment.Center }, PaperLook.Paper, new Thickness(28, 9, 28, 12), lifted: true);
            slip.Margin = new Thickness(0, 4, 0, 18);
            middle.Children.Add(slip);
        }
        else
        {
            middle.Children.Add(tag);
            middle.Children.Add(schools);
        }

        var play = new ActionButton("Play", primary: true) { FontSize = 24, MinWidth = 220, IsDefault = true };
        play.Padding = new Thickness(30, 10, 30, 12);
        play.HorizontalAlignment = HorizontalAlignment.Center;
        if (NewLook.On) (play.FontSize, play.MinWidth) = (40, 300);
        play.Click += (_, _) => PlayWanted?.Invoke();
        AutomationProperties.SetAutomationId(play, "TitlePlay");
        middle.Children.Add(play);

        var more = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
        foreach (var (text, id, act) in new (string, string, Action)[]
                 {
                     ("Play with others", "PlayWithOthers", () => OthersWanted?.Invoke()),
                     ("Schools", "TitleSchools", () => SchoolsWanted?.Invoke()),
                     ("Change player", "ChangePlayer", () => PlayerWanted?.Invoke()),
                     ("Settings", "TitleSettings", () => PageParts.OpenSettings(this)),
                     ("Quit", "TitleQuit", () => QuitWanted?.Invoke()),
                 })
        {
            var b = PageParts.Button(text, id, act);
            b.MinWidth = 110;
            b.Margin = new Thickness(6, 0, 6, 0);
            more.Children.Add(b);
        }
        middle.Children.Add(more);

        var press = Theme.Label("Press Enter to play", 16, Theme.Body, "#9fb8b0");
        press.HorizontalAlignment = HorizontalAlignment.Center;
        press.Margin = new Thickness(0, 26, 0, 0);
        if (NewLook.On) press.Visibility = Visibility.Collapsed;       // the scene behind it is too lively for pale words
        press.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1.0, TimeSpan.FromSeconds(1.2)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        middle.Children.Add(press);
        Children.Add(middle);

        var corner = Theme.Label($"Version {version}", 13, Theme.Body, "#9fb8b0");
        corner.HorizontalAlignment = HorizontalAlignment.Right;
        corner.VerticalAlignment = VerticalAlignment.Bottom;
        corner.Margin = new Thickness(0, 0, 14, 10);
        Children.Add(LookPage.OnSheet(corner, PaperLook.Paper, new Thickness(10, 3, 10, 4)).With(c => c.Margin = NewLook.On ? new Thickness(0, 0, 10, 8) : c.Margin));
        if (NewLook.On) corner.Margin = new Thickness(0);

        Keys();
    }

    private void Keys()
    {
        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space) { PlayWanted?.Invoke(); e.Handled = true; }
            else if (e.Key == Key.Escape)            // pressed by accident all too easily, so it asks; the Quit board does not
            {
                e.Handled = true;
                if (Sketch.Ask(Window.GetWindow(this), "Quit", "Close the game?", "Quit", "Keep playing")) QuitWanted?.Invoke();
            }
        };
        Loaded += (_, _) => Focus();
    }

    /// <summary>Four a side, every school once and one more of fire, standing in the ring.</summary>
    private static DuelView Scene()
    {
        string[] order = { "fire", "ice", "storm", "myth", "life", "death", "balance", "storm" };
        var wizards = new List<WizardView>();
        for (int i = 0; i < 8; i++)
        {
            var seat = new Seat(i / 4, i % 4);
            wizards.Add(new WizardView(seat, Palette.SchoolName(order[i]), order[i], WizardLevels.Default, 1000, 1000, 0, 0,
                Array.Empty<CombatantEffect>(), false, i == 0));
        }
        return new DuelView(1, 0, DuelFormat.PvE, wizards.Select(w => w.Seat).ToArray(), null, wizards, Array.Empty<CardView>(), 0, 0);
    }
}

/// <summary>The name of the game in our own letters: gold with a dark edge and a soft shadow.</summary>
internal sealed class TitleWords : FrameworkElement
{
    private readonly Lettering _words;

    public TitleWords(string text, double height)
    {
        _words = new Lettering(text, height, heavy: 1.3);
        Width = _words.Width + 16;
        Height = height + 16;
        IsHitTestVisible = false;
    }

    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    protected override void OnRender(DrawingContext dc)
    {
        if (NewLook.On)
        {
            new LookBoard(dc, this).Words("WizardsDuel", ActualWidth / 2, 8, Height - 16, Inked.Title);
            return;
        }
        var shadow = _words.Shape.Clone();
        shadow.Transform = new TranslateTransform(12, 14);
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(120, 0, 0, 0)), null, shadow);
        var place = _words.Shape.Clone();
        place.Transform = new TranslateTransform(8, 8);
        var gold = new LinearGradientBrush(
            new GradientStopCollection { new(C("#fffbb0"), 0), new(C("#ffee00"), 0.45), new(C("#e0b400"), 1) }, 90);     // the yellow of Pass, Draw and Flee
        dc.DrawGeometry(gold, new Pen(Theme.Brush(Sketch.LetterEdge), 4) { LineJoin = PenLineJoin.Round }, place);
        dc.DrawGeometry(gold, null, place);
    }
}
