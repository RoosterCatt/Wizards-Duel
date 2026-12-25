using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The editor of ONE computer wizard (0.8.4.1, item 11; the Gl2D twin of the WPF <c>ComputerPanel</c>): its school (Random or one of the seven), its deck (a random one, or a
/// ready-made or home-made one of that school) and, where it counts, how it plays (Easy, Medium or Hard; tapping the lit one again leaves it to the lobby's setting). It is the right-hand
/// column of <see cref="StartScreen"/> made reusable for the boss page (the three helpers) and the lobby (a computer-filled place). It only shows a <see cref="ComputerPick"/> and hands
/// the changed one on in <see cref="Changed"/>; whoever owns it keeps the picks.
/// <para>The list of decks is a <see cref="PopupLayer"/> (the toolkit has no popup): the page adds <see cref="Layer"/> to a stage that covers what the list may open over, and tells it where
/// the deck board is through <see cref="PopupLayer.Anchor"/> (read <see cref="DeckBounds"/>).</para>
/// </summary>
internal sealed class ComputerPanel : Border
{
    private ComputerPick pick = new(new Seat(0, 0));
    private Func<string, IReadOnlyList<Deck>> decksFor = _ => Array.Empty<Deck>();

    private readonly ShadowedText name = Sketch.OnBoard("", NewLook.On ? 27 : 19);
    private readonly TextBlock heading = PageParts.Label("School", 16, Palette.Paper, bold: true);
    private readonly List<(string? School, SchoolTile Tile)> tiles = new();
    private readonly DeckButton deck = new("Their deck");
    private readonly StackPanel deckList = new();
    private readonly List<(Difficulty Difficulty, PickButton Pick)> playPicks = new();
    private readonly TextBlock playsCaption = PageParts.Label("", 13, NewLook.On ? Sketch.ParchmentInk : "#f6e2c0");
    private readonly StackPanel playBox = new() { Margin = new Thickness(3, 6, 3, 0) };

    /// <summary>The player changed what this wizard is: the whole pick, with its place.</summary>
    public event Action<ComputerPick>? Changed;

    /// <param name="plays">Show Easy, Medium and Hard. Off where the computer's play style is not the player's to set (the boss fight's helpers always play well).</param>
    /// <param name="layer">Where the list of decks opens: the page puts it in a stage over the panel.</param>
    public ComputerPanel(bool plays, PopupLayer layer)
    {
        Layer = layer;
        if (NewLook.On) Width = 320;          // four schools side by side on a sheet of paper
        var sp = new StackPanel();
        name.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(name);
        heading.HorizontalAlignment = HorizontalAlignment.Center;
        heading.Margin = new Thickness(0, 0, 0, 5);
        sp.Children.Add(heading);

        var cells = new List<Element>();
        foreach (string? school in new string?[] { null }.Concat(Palette.SchoolOrder))
        {
            string? captured = school;
            var tile = new SchoolTile(school);
            tile.Tapped += () => SetSchool(captured);
            tiles.Add((school, tile));
            cells.Add(tile);
        }
        sp.Children.Add(StartScreen.Columns(NewLook.On ? 4 : 2, cells));

        deck.Margin = new Thickness(3, 8, 3, 2);
        deck.Click += () =>
        {
            DeckChoices();
            Layer.Open(deckList);
        };
        sp.Children.Add(deck);

        if (plays)
        {
            playsCaption.HorizontalAlignment = HorizontalAlignment.Center;
            playsCaption.Margin = new Thickness(0, 0, 0, 5);
            playBox.Children.Add(playsCaption);
            var row = new List<Element>();
            foreach (var (choice, text, tip) in new[]
                     {
                         (Difficulty.Easy, "Easy", "This wizard plays simply. Click again to leave it to the lobby's Computer wizards setting."),
                         (Difficulty.Medium, "Medium", "This wizard thinks ahead. Click again to leave it to the lobby's Computer wizards setting."),
                         (Difficulty.Hard, "Hard", "This wizard thinks ahead and reads how you play. Click again to leave it to the lobby's Computer wizards setting."),
                     })
            {
                var play = new PickButton(text, minWidth: 40, tip: tip) { Padding = new Thickness(2, 7, 2, 8), Margin = new Thickness(0, 0, 4, 0) };      // the column is narrow: with the usual room the words were cut off
                play.Tapped += () => Set(pick with { Difficulty = pick.Difficulty == choice ? null : choice });
                playPicks.Add((choice, play));
                row.Add(play);
            }
            playBox.Children.Add(StartScreen.Columns(3, row));
            sp.Children.Add(playBox);
        }
        Child = sp;
    }

    /// <summary>The popup the list of decks opens in (the page adds it to its stage).</summary>
    public PopupLayer Layer { get; }

    /// <summary>Where the deck board is on the screen, for the popup to open beside it.</summary>
    public Rect DeckBounds => deck.RenderBounds;

    /// <summary>The deck board.</summary>
    public DeckButton DeckBoard => deck;

    /// <summary>Whether Easy, Medium and Hard are shown (the lobby hides them in a boss fight; no effect on a panel made without them).</summary>
    internal bool PlaysShown
    {
        get => playBox.Visibility == Visibility.Visible;
        set
        {
            var to = value ? Visibility.Visible : Visibility.Collapsed;
            if (playBox.Visibility == to) return;
            playBox.Visibility = to;
            OwnerHost?.InvalidateLayout();
        }
    }

    /// <summary>The pick shown now.</summary>
    internal ComputerPick Pick => pick;

    /// <summary>The words over the panel ("Helper 1", "Computer, place 2").</summary>
    internal string Who => name.Text;

    /// <summary>The words over the school tiles.</summary>
    internal string Heading => heading.Text;

    /// <summary>The school tiles with their pick (null = Random), for a test.</summary>
    internal IReadOnlyList<(string? School, SchoolTile Tile)> Tiles => tiles;

    /// <summary>Easy, Medium and Hard, for a test (empty when the panel has no play style).</summary>
    internal IReadOnlyList<(Difficulty Difficulty, PickButton Pick)> PlayPicks => playPicks;

    /// <summary>Shows a computer wizard.</summary>
    /// <param name="who">Who it is: "Helper 1", "Computer 3".</param>
    /// <param name="over">Over the school tiles: "Helper's school".</param>
    /// <param name="shown">What is set for it now; its <see cref="ComputerPick.Seat"/> is the place it stands on.</param>
    /// <param name="decks">The decks that may be picked for a school: the ready-made ones that suit the duel, then the player's own.</param>
    public void Show(string who, string over, ComputerPick shown, Func<string, IReadOnlyList<Deck>> decks)
    {
        PageParts.SayShadowed(name, who);
        PageParts.Say(heading, over);
        pick = shown;
        decksFor = decks;
        Layer.IsOpen = false;
        Refresh();
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void Refresh()
    {
        foreach (var (school, tile) in tiles) tile.On = Same(school, pick.School);
        deck.Show(pick.Deck, "A random one", tip: pick.School is null ? "A random school plays a random deck. Pick a school to pick its deck."
            : "Click to pick the deck this wizard plays.");
        PageParts.Say(playsCaption, pick.Difficulty is null ? "Plays as the lobby says" : "Plays, this one only");
        foreach (var (choice, play) in playPicks) play.On = pick.Difficulty == choice;
        OwnerHost?.InvalidateLayout();
    }

    private void Set(ComputerPick next)
    {
        pick = next;
        Layer.IsOpen = false;
        Refresh();
        Changed?.Invoke(next);
    }

    private void SetSchool(string? school)
    {
        var next = pick;
        if (!Same(next.School, school)) next = next with { Deck = null };          // a deck belongs to its school
        Set(next with { School = school });
    }

    /// <summary>The choices of the deck list: Random, then the decks of the school (the list opens beside the board). The one it plays now is bright, the others dark.</summary>
    internal IReadOnlyList<ActionButton> DeckChoices()
    {
        deckList.Children.Clear();
        var made = new List<ActionButton>();
        void Add(string text, Deck? choice)
        {
            var b = new ActionButton(text) { FontSize = 15, Padding = new Thickness(10, 4, 10, 5), Margin = new Thickness(0, 0, 0, 4), Picked = pick.Deck?.Id == choice?.Id };
            b.Click += () => Set(pick with { Deck = choice });
            deckList.Children.Add(b);
            made.Add(b);
        }
        Add("A random one", null);
        if (pick.School is { } school)
            foreach (var d in decksFor(school)) Add(d.Name, d);
        return made;
    }
}
