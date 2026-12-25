using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The seven schools side by side at one level (user, 2026-12-05, item 9): what each is about, its health, how often its hits
/// land, and the pips. Health and power pip chance come from <see cref="WizardLevels"/>, the accuracy from the cards themselves.</summary>
internal sealed class SchoolsPage : Grid
{
    /// <summary>What each school is about, in our own words.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Identity = new Dictionary<string, string>
    {
        ["fire"] = "Burns that keep hurting round after round. Good at wearing a foe down while it hits hard enough on its own.",
        ["ice"] = "The most health of all and strong shields. Ice lasts longest, takes the hits for its side and wins the long duels.",
        ["storm"] = "The biggest hits in the game, with the least health and the lowest accuracy. A storm wizard wins fast or not at all.",
        ["myth"] = "Minions that fight beside it, and spells that break shields and charms. Tricky and strong in a crowd.",
        ["life"] = "The healer. Heals that come every round, with the most accurate spells. Keeps the whole side standing.",
        ["death"] = "Spells that take health back for the caster, and weaknesses for the foe. Hard to finish off.",
        ["balance"] = "Helps every school: blades and traps for all, spells that hit with more than one school. The best friend in a team.",
    };

    private readonly ContentPack _pack;
    private readonly WrapPanel _cards = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _pips = PageParts.Text("", 16, Palette.Paper);
    private readonly StartScreen.LevelPick _level = new();

    public event Action? Closed;

    public SchoolsPage(int level, ContentPack? pack = null)
    {
        _pack = pack ?? SampleContent.StarterPack;
        Background = Sketch.Felt;
        _level.Level = WizardLevels.Fit(level);
        if (NewLook.On)
        {
            Children.Add(_paper);
            Lay();
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            return;
        }
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        var back = PageParts.Button("Back", "Back", () => Closed?.Invoke());
        back.Margin = new Thickness(0, 0, 18, 0);
        back.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(back);
        head.Children.Add(PageParts.MenuButton().With(m => m.VerticalAlignment = VerticalAlignment.Center));
        head.Children.Add(PageParts.Text("The seven schools", 28, Palette.Paper, bold: true));
        var at = PageParts.Text("at level", 17);
        at.Margin = new Thickness(24, 10, 10, 0);
        head.Children.Add(at);
        _level.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(_level);
        Children.Add(head);

        var body = new StackPanel();
        var pips = new Border
        {
            Background = Theme.FeltDeep, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 16, 12), Margin = new Thickness(14, 2, 14, 8),
            MaxWidth = 1180, Child = _pips,
        };
        _pips.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(pips);
        body.Children.Add(_cards);
        var scroll = PageParts.Scroll(body, VerticalAlignment.Top);
        SetRow(scroll, 1);
        Children.Add(scroll);

        _level.Changed += _ => Fill();
        Fill();
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    private readonly PaperHost _paper = new();

    /// <summary>[new look] The page as it was drawn: laid out in <see cref="WelcomePages"/>, for both versions.</summary>
    private void Lay() => _paper.Show(p => WelcomePages.Schools(p, _pack, _level.Level, s => Identity[s], s => Accuracy(_pack, s), () => Closed?.Invoke(), level =>
    {
        _level.Level = level;
        Lay();
    }));

    /// <summary>How often the school's own hits land: the accuracy most of its damage cards have.</summary>
    internal static double Accuracy(ContentPack pack, string school) =>
        pack.Spells.Where(s => s.SchoolId == school && s.IsDamaging && s.GoesInDecks && !s.ItemOnly && s.Version is null && s.PipCost > 0)
            .GroupBy(s => s.Accuracy).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).FirstOrDefault(1.0);

    private void Fill()
    {
        int level = _level.Level;
        int chance = (int)Math.Round(WizardLevels.PowerPipChance(level) * 100);
        _pips.Text = $"Pips. Every wizard gets a pip each round. At level {level} it is a power pip {chance} times in 100, worth two of its own school's pips. "
            + "In PvP the side that goes second gets one extra pip at the start, to make up for going second. In PvE nobody gets it: "
            + "everybody chooses at the same time and the side that goes first casts first.";

        _cards.Children.Clear();
        int most = Palette.SchoolOrder.Max(s => WizardLevels.Health(s, level));
        foreach (var school in Palette.SchoolOrder) _cards.Children.Add(Card(school, level, most));
    }

    private UIElement Card(string school, int level, int most)
    {
        string colour = Palette.SchoolColour(school);
        var all = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        top.Children.Add(SceneBackdrop.Medallion(school, 44));
        var name = PageParts.Text(Palette.SchoolName(school), 24, Palette.Paper, bold: true);
        name.Margin = new Thickness(10, 6, 0, 0);
        top.Children.Add(name);
        all.Children.Add(top);

        var about = PageParts.Text(Identity[school], 15, Palette.Paper);
        about.TextWrapping = TextWrapping.Wrap;
        about.Margin = new Thickness(0, 8, 0, 8);
        about.MinHeight = 64;
        all.Children.Add(about);

        int health = WizardLevels.Health(school, level);
        all.Children.Add(Bar("Health", health.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), health / (double)most, colour));
        double accuracy = Accuracy(_pack, school);
        all.Children.Add(Bar("Hits land", $"{Math.Round(accuracy * 100)} in 100", accuracy, colour));
        if (_pack.Schools.FirstOrDefault(s => s.Id == school)?.Opposes is { } opposite)
            all.Children.Add(PageParts.Text($"Opposite school: {Palette.SchoolName(opposite)}", 14).With(t => t.Margin = new Thickness(0, 6, 0, 0)));

        return new Border
        {
            Exact = NewLook.On, Width = 370, Margin = new Thickness(8), Padding = new Thickness(14, 12, 14, 12), CornerRadius = new CornerRadius(14),
            Background = NewLook.On ? Theme.Brush(PageLook.Tile(colour, false)) : Theme.Blend(colour, Palette.FeltDeep, 0.2), BorderBrush = Theme.Brush(colour), BorderThickness = new Thickness(1.6),
            Child = all,
        };
    }

    private static UIElement Bar(string what, string value, double part, string colour)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(82) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
        var label = PageParts.Text(what, 14);
        row.Children.Add(label);
        var track = new Border { Height = 12, CornerRadius = new CornerRadius(6), Background = Theme.Brush("#0e2426"), VerticalAlignment = VerticalAlignment.Center };
        var fill = new Border { Height = 12, CornerRadius = new CornerRadius(6), Background = Theme.Brush(colour), HorizontalAlignment = HorizontalAlignment.Left };
        var both = new Grid();
        both.Children.Add(track);
        both.Children.Add(fill);
        both.SizeChanged += (_, e) => fill.Width = Math.Max(0, e.NewSize.Width * Math.Clamp(part, 0, 1));
        if (NewLook.On)
        {
            both.Children.Clear();
            both.Height = 14;
            both.Children.Add(new RunParts.InkBar(part, colour));
        }
        SetColumn(both, 1);
        row.Children.Add(both);
        var number = PageParts.Text(value, 15, Palette.Paper, bold: true);
        number.TextAlignment = TextAlignment.Right;
        SetColumn(number, 2);
        row.Children.Add(number);
        return row;
    }
}
