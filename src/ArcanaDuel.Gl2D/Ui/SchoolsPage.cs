using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The seven schools side by side at one level: what each is about, its health, how often its hits land, and the pips. Health and power pip chance come from
/// <see cref="WizardLevels"/>, the accuracy from the cards themselves. The Gl2D twin of the WPF <c>SchoolsPage</c>.
/// <para>The bars are <see cref="Meter"/>s (the toolkit has no <c>SizeChanged</c> to size a fill by). Esc and the Menu board go to the main screen
/// (<see cref="ScreenPage.MenuWanted"/>); a page shown alone closes on Esc.</para>
/// </summary>
public sealed class SchoolsPage : ScreenPage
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

    private readonly ContentPack pack;
    private readonly WrapPanel cards = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock pips = PageParts.Text("", 16, Palette.Paper);
    private readonly LevelPick level = new();

    /// <summary>Back to where the player came from.</summary>
    public event Action? Closed;

    public SchoolsPage(int level, ContentPack? pack = null)
    {
        this.pack = pack ?? SampleContent.StarterPack;
        this.level.Level = WizardLevels.Fit(level);
        if (NewLook.On)
        {
            Body.Children.Add(paper);
            Lay();
            return;
        }
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 8, 20, 8) };
        BackButton = PageParts.Button("Back", () => Closed?.Invoke());
        BackButton.Margin = new Thickness(0, 0, 18, 0);
        BackButton.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(BackButton);
        var menu = PageParts.MenuButton();
        menu.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(menu);
        head.Children.Add(PageParts.Text("The seven schools", 28, Palette.Paper, bold: true));
        var at = PageParts.Text("at level", 17);
        at.Margin = new Thickness(24, 10, 10, 0);
        head.Children.Add(at);
        this.level.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(this.level);
        Body.Children.Add(head);

        var body = new StackPanel();
        body.Children.Add(new Border
        {
            Background = GlTheme.FeltDeep, CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 10, 16, 12), Margin = new Thickness(14, 2, 14, 8),
            MaxWidth = 1180, Child = pips,
        });
        body.Children.Add(cards);
        var scroll = PageParts.Scroll(body, VerticalAlignment.Top);
        Grid.SetRow(scroll, 1);
        Body.Children.Add(scroll);

        this.level.Changed += _ => Fill();
        Fill();
    }

    /// <summary>The Back board.</summary>
    public ActionButton BackButton { get => NewLook.On ? paper.Buttons["Back"] : backButton; private init => backButton = value; }
    private readonly ActionButton backButton = null!;

    private readonly PaperHost paper = new();

    /// <summary>[new look] The page as it was drawn: laid out in <see cref="WelcomePages"/>, for both versions.</summary>
    private void Lay() => paper.Show(p => WelcomePages.Schools(p, pack, level.Level, s => Identity[s], s => Accuracy(pack, s), () => Closed?.Invoke(), at =>
    {
        level.Level = at;
        Lay();
    }));

    /// <summary>[new look] The boards of the page by the ids of the WPF page.</summary>
    internal IReadOnlyDictionary<string, ActionButton> Boards => paper.Buttons;

    /// <summary>The level picker of the heading.</summary>
    public LevelPick LevelPicker => level;

    /// <summary>The words about the pips, for the level shown.</summary>
    public string PipsText => pips.Text;

    /// <summary>How often the school's own hits land: the accuracy most of its damage cards have.</summary>
    internal static double Accuracy(ContentPack pack, string school) =>
        pack.Spells.Where(s => s.SchoolId == school && s.IsDamaging && s.GoesInDecks && !s.ItemOnly && s.Version is null && s.PipCost > 0)
            .GroupBy(s => s.Accuracy).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => g.Key).FirstOrDefault(1.0);

    protected override void Leave() => Closed?.Invoke();

    private void Fill()
    {
        int at = level.Level;
        int chance = (int)Math.Round(WizardLevels.PowerPipChance(at) * 100);
        PageParts.Say(pips, $"Pips. Every wizard gets a pip each round. At level {at} it is a power pip {chance} times in 100, worth two of its own school's pips. "
            + "In PvP the side that goes second gets one extra pip at the start, to make up for going second. In PvE nobody gets it: "
            + "everybody chooses at the same time and the side that goes first casts first.");

        cards.Children.Clear();
        int most = Palette.SchoolOrder.Max(s => WizardLevels.Health(s, at));
        foreach (var school in Palette.SchoolOrder) cards.Children.Add(Card(school, at, most));
        OwnerHost?.InvalidateLayout();
    }

    private Element Card(string school, int level, int most)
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
        about.Margin = new Thickness(0, 8, 0, 8);
        about.MinHeight = 64;
        all.Children.Add(about);

        int health = WizardLevels.Health(school, level);
        all.Children.Add(Bar("Health", health.ToString("N0", CultureInfo.InvariantCulture), health / (double)most, colour));
        double accuracy = Accuracy(pack, school);
        all.Children.Add(Bar("Hits land", $"{Math.Round(accuracy * 100)} in 100", accuracy, colour));
        if (pack.Schools.FirstOrDefault(s => s.Id == school)?.Opposes is { } opposite)
        {
            var against = PageParts.Text($"Opposite school: {Palette.SchoolName(opposite)}", 14);
            against.Margin = new Thickness(0, 6, 0, 0);
            all.Children.Add(against);
        }

        return new Border
        {
            Exact = NewLook.On, Width = 370, Margin = new Thickness(8), Padding = new Thickness(14, 12, 14, 12), CornerRadius = new CornerRadius(14),
            Background = NewLook.On ? GlTheme.Brush(PageLook.Tile(colour, false)) : GlTheme.Blend(colour, Palette.FeltDeep, 0.2), BorderBrush = GlTheme.Brush(colour), BorderThickness = new Thickness(1.6),
            Child = all,
        };
    }

    private static Element Bar(string what, string value, double part, string colour)
    {
        var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        row.RowDefinitions.Add(new RowDefinition(GridLength.Auto));       // a grid with only a star row has no height of its own in the toolkit
        row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(82)));
        row.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        row.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(92)));
        var label = PageParts.Text(what, 14);
        label.TextWrapping = TextWrapping.NoWrap;
        row.Children.Add(label);
        var meter = new Meter(part, colour) { VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(meter, 1);
        row.Children.Add(meter);
        var number = PageParts.Text(value, 15, Palette.Paper, bold: true);
        number.TextWrapping = TextWrapping.NoWrap;
        number.HorizontalAlignment = HorizontalAlignment.Right;        // the number ends at the right of its column
        Grid.SetColumn(number, 2);
        row.Children.Add(number);
        return row;
    }

    /// <summary>A bar 12 high: a dark track with a rounded fill of <c>part</c> of its width in the school's colour.</summary>
    private sealed class Meter : Element
    {
        private static readonly SolidColorBrush Track = GlTheme.Brush("#0e2426");
        private readonly double part;
        private readonly SolidColorBrush fill;
        private readonly string ink;

        public Meter(double part, string colour)
        {
            this.part = Math.Clamp(part, 0, 1);
            fill = GlTheme.Brush(colour);
            ink = colour;
            Height = NewLook.On ? 14 : 12;
            IsHitTestVisible = false;
        }

        public override void OnRender(DrawingContext dc)
        {
            var b = RenderBounds;
            if (NewLook.On)
            {
                PaperLook.Bar(new LookBoard(dc, b), 0, 0, b.Width, b.Height, part, ink);
                return;
            }
            dc.DrawRoundedRectangle(Track, null, b, 6, 6);
            double w = Math.Max(0, b.Width * part);
            if (w > 0) dc.DrawRoundedRectangle(fill, null, new Rect(b.X, b.Y, w, b.Height), 6, 6);
        }
    }
}
