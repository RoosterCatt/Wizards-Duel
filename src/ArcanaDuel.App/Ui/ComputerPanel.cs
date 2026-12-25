using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// The editor of ONE computer wizard (0.8.4.1, item 11): its school (Random or one of the seven), its deck (a random one, or a ready-made or
/// home-made one of that school) and, where it counts, how it plays (Easy, Medium or Hard; tapping the lit one again leaves it to the lobby's setting).
/// It is the right-hand column of <see cref="StartScreen"/> made reusable for the boss page (the three helpers) and the lobby (a computer-filled
/// place). It only shows a <see cref="ComputerPick"/> and hands the changed one on in <see cref="Changed"/>; whoever owns it keeps the picks.
/// </summary>
internal sealed class ComputerPanel : StackPanel
{
    private ComputerPick _pick = new(new Seat(0, 0));
    private Func<string, IReadOnlyList<Deck>> _decksFor = _ => Array.Empty<Deck>();

    private readonly TextBlock _name = Theme.Label("", 19, Theme.Heading, Sketch.Letters, bold: true);
    private readonly TextBlock _heading = Theme.Label("School", 16, Theme.Heading, Palette.Paper, bold: true);
    private readonly List<(string? School, StartScreen.SchoolTile Tile)> _tiles = new();
    private readonly StartScreen.DeckButton _deck = new("Their deck", "ComputerDeck");
    private readonly Popup _choices = new() { Placement = PlacementMode.Left, StaysOpen = false, AllowsTransparency = true, HorizontalOffset = -6 };
    private readonly StackPanel _deckList = new();
    private readonly List<(Difficulty Difficulty, StartScreen.PickButton Pick)> _playPicks = new();
    private readonly TextBlock _playsCaption = Theme.Label("", 13, Theme.Body, "#f6e2c0");
    private readonly StackPanel _playBox = new() { Margin = new Thickness(3, 6, 3, 0) };

    /// <summary>The player changed what this wizard is: the whole pick, with its place.</summary>
    public event Action<ComputerPick>? Changed;

    /// <param name="plays">Show Easy, Medium and Hard. Off where the computer's play style is not the player's to set (the boss fight's helpers always play well).</param>
    public ComputerPanel(bool plays)
    {
        if (NewLook.On)          // four schools side by side on a sheet of paper
        {
            Width = 320;
            _name.FontSize = 27;
            _playsCaption.Foreground = Theme.Brush(Sketch.ParchmentInk);
        }
        Sketch.OnBoard(_name);
        _name.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetAutomationId(_name, "ComputerPanelName");
        Children.Add(_name);
        _heading.HorizontalAlignment = HorizontalAlignment.Center;
        _heading.Margin = new Thickness(0, 0, 0, 5);
        Children.Add(_heading);

        var grid = new UniformGrid { Columns = NewLook.On ? 4 : 2 };
        foreach (string? school in new string?[] { null }.Concat(Palette.SchoolOrder))
        {
            string? captured = school;
            var tile = new StartScreen.SchoolTile(school);
            tile.Tapped += () => SetSchool(captured);
            AutomationProperties.SetAutomationId(tile, $"Computer{Palette.SchoolName(school ?? "random")}");
            _tiles.Add((school, tile));
            grid.Children.Add(tile);
        }
        Children.Add(grid);

        _deck.Margin = new Thickness(3, 8, 3, 2);
        _deck.Click += (_, _) =>
        {
            DeckChoices();
            _choices.IsOpen = true;
        };
        _choices.PlacementTarget = _deck;
        _choices.Child = new Border
        {
            Background = Theme.Brush("#1d4547"), BorderBrush = Theme.Gold, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 7, 8, 4), MaxHeight = 420,
            Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _deckList },
        };
        Children.Add(_deck);
        Children.Add(_choices);

        if (plays)
        {
            _playsCaption.HorizontalAlignment = HorizontalAlignment.Center;
            _playsCaption.Margin = new Thickness(0, 0, 0, 5);
            _playBox.Children.Add(_playsCaption);
            var row = new UniformGrid { Columns = 3 };
            foreach (var (difficulty, text, tip) in new[]
                     {
                         (Difficulty.Easy, "Easy", "This wizard plays simply. Click again to leave it to the lobby's Computer wizards setting."),
                         (Difficulty.Medium, "Medium", "This wizard thinks ahead. Click again to leave it to the lobby's Computer wizards setting."),
                         (Difficulty.Hard, "Hard", "This wizard thinks ahead and reads how you play. Click again to leave it to the lobby's Computer wizards setting."),
                     })
            {
                var pick = new StartScreen.PickButton(text, minWidth: 40, tip: tip);
                pick.Tapped += () => Set(_pick with { Difficulty = _pick.Difficulty == difficulty ? null : difficulty });
                AutomationProperties.SetAutomationId(pick, $"Computer{text}");
                _playPicks.Add((difficulty, pick));
                row.Children.Add(pick);
            }
            _playBox.Children.Add(row);
            Children.Add(_playBox);
        }
    }

    /// <summary>Whether Easy, Medium and Hard are shown (the lobby hides them in a boss fight; no effect on a panel made without them).</summary>
    internal bool PlaysShown
    {
        get => _playBox.Visibility == Visibility.Visible;
        set => _playBox.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The pick shown now.</summary>
    internal ComputerPick Pick => _pick;

    /// <summary>The school tiles with their pick (null = Random), for a test.</summary>
    internal IReadOnlyList<(string? School, StartScreen.SchoolTile Tile)> Tiles => _tiles;

    /// <summary>Easy, Medium and Hard, for a test (empty when the panel has no play style).</summary>
    internal IReadOnlyList<(Difficulty Difficulty, StartScreen.PickButton Pick)> PlayPicks => _playPicks;

    /// <summary>Shows a computer wizard.</summary>
    /// <param name="name">Who it is: "Helper 1", "Computer 3".</param>
    /// <param name="heading">Over the school tiles: "Helper's school".</param>
    /// <param name="pick">What is set for it now; its <see cref="ComputerPick.Seat"/> is the place it stands on.</param>
    /// <param name="decksFor">The decks that may be picked for a school: the ready-made ones that suit the duel, then the player's own.</param>
    public void Show(string name, string heading, ComputerPick pick, Func<string, IReadOnlyList<Deck>> decksFor)
    {
        _name.Text = name;
        _heading.Text = heading;
        _pick = pick;
        _decksFor = decksFor;
        _choices.IsOpen = false;
        Refresh();
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void Refresh()
    {
        foreach (var (school, tile) in _tiles) tile.On = Same(school, _pick.School);
        _deck.Show(_pick.Deck, "A random one", tip: _pick.School is null ? "A random school plays a random deck. Pick a school to pick its deck."
            : "Click to pick the deck this wizard plays.");
        _playsCaption.Text = _pick.Difficulty is null ? "Plays as the lobby says" : "Plays, this one only";
        foreach (var (difficulty, pick) in _playPicks) pick.On = _pick.Difficulty == difficulty;
    }

    private void Set(ComputerPick pick)
    {
        _pick = pick;
        _choices.IsOpen = false;
        Refresh();
        Changed?.Invoke(pick);
    }

    private void SetSchool(string? school)
    {
        var pick = _pick;
        if (!Same(pick.School, school)) pick = pick with { Deck = null };          // a deck belongs to its school
        Set(pick with { School = school });
    }

    /// <summary>The choices of the deck list: Random, then the decks of the school (the list opens beside the button).</summary>
    internal IReadOnlyList<ActionButton> DeckChoices()
    {
        _deckList.Children.Clear();
        void Add(string text, Deck? deck)
        {
            var b = new ActionButton(text) { FontSize = 15, Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(0, 0, 0, 4), HorizontalContentAlignment = HorizontalAlignment.Left };
            if (_pick.Deck?.Id == deck?.Id) (b.BorderBrush, b.BorderThickness) = (Theme.Gold, new Thickness(3));
            b.Click += (_, _) => Set(_pick with { Deck = deck });
            AutomationProperties.SetAutomationId(b, deck is null ? "ComputerDeckRandom" : $"ComputerDeck{deck.Id}");
            _deckList.Children.Add(b);
        }
        Add("A random one", null);
        if (_pick.School is { } school)
            foreach (var deck in _decksFor(school)) Add(deck.Name, deck);
        return _deckList.Children.OfType<ActionButton>().ToArray();
    }
}
