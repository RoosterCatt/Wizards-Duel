using System;
using System.Linq;
using ArcanaDuel.Art;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Says who is playing: type a username (a new one makes a new player) or click one that has played here before. There is no password: it only decides whose
/// stats count. The Gl2D twin of the WPF <c>SignInPage</c>.</summary>
public sealed class SignInPage : ScreenPage
{
    private readonly PlayerStore store;
    private readonly TextBox name;
    private readonly Player? current;
    private readonly TextBlock problem = PageParts.Text("", 16, PageParts.Bad);

    public event Action<Player>? SignedIn;
    /// <summary>Back without a change. Only offered when somebody is signed in.</summary>
    public event Action? Closed;

    /// <param name="current">The player who is signed in now, or null.</param>
    public SignInPage(PlayerStore store, Player? current)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.current = current;
        if (NewLook.On)
        {
            // The page as it was drawn: laid out in WelcomePages, for both versions.
            (var typed, name) = PageParts.Field("Username", 330, PlayerName.MaxLength);
            double at = 0;
            var players = store.All().Select(p => KnownPlayer.Of(p, PageParts.Short(p.Stats.All), current is not null && PlayerName.Same(p.Name, current.Name))).ToArray();
            lay = () => paper.Show(p => WelcomePages.SignIn(p, typed, problem.Text, players, () => SignIn(name.Text), SignIn, current is null ? null : () => Closed?.Invoke(), at, to => at = to));
            name.TextChanged += () => Say("");
            name.Submitted += () => SignIn(name.Text);
            Body.Children.Add(paper);
            lay();
            return;
        }

        var page = new StackPanel { Margin = new Thickness(20) };
        var title = PageParts.Heading("Who is playing?", 34, bottom: 4);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        page.Children.Add(title);
        var sub = PageParts.Text("Your duels are counted for your username. Upper and lower case make no difference.", 16, bottom: 18);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        page.Children.Add(sub);

        (var box, name) = PageParts.Field("Username", 330, PlayerName.MaxLength);
        name.TextChanged += () => PageParts.Say(problem, "");
        name.Submitted += () => SignIn(name.Text);       // Enter, as the default button of the WPF page
        SignInButton = PageParts.Button("Sign in", () => SignIn(name.Text), primary: true);
        SignInButton.Margin = new Thickness(10, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(box);
        row.Children.Add(SignInButton);
        page.Children.Add(row);
        problem.HorizontalAlignment = HorizontalAlignment.Center;
        problem.MinHeight = 24;
        problem.Margin = new Thickness(0, 6, 0, 10);
        page.Children.Add(problem);

        var known = store.All();
        if (known.Count > 0)
        {
            var (panel, body) = PageParts.Panel("Played here before", 460);
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var p in known)
            {
                var line = Known(p, current is not null && PlayerName.Same(p.Name, current.Name));
                rows.Add((p.Name, line));
                body.Children.Add(line);
            }
            page.Children.Add(panel);
        }
        if (current is not null)
        {
            var back = PageParts.Button("Back", () => Closed?.Invoke());
            back.Margin = new Thickness(0, 0, 12, 0);
            BackButton = back;
            page.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0),
                Children = { back, PageParts.MenuButton() },
            });
        }
        Body.Children.Add(PageParts.Scroll(page, VerticalAlignment.Center));
    }

    /// <summary>The box the name is typed in.</summary>
    public TextBox NameBox => name;

    /// <summary>The Sign in board.</summary>
    public ActionButton SignInButton { get => NewLook.On ? paper.Buttons["SignIn"] : signIn; private init => signIn = value; }
    private readonly ActionButton signIn = null!;

    private readonly PaperHost paper = new();
    private readonly Action lay = () => { };

    /// <summary>[new look] The boards of the page by their ids: SignIn, Back, Menu, and PlayAs_ with a name.</summary>
    internal System.Collections.Generic.IReadOnlyDictionary<string, ActionButton> Boards => paper.Buttons;

    private void Say(string words)
    {
        if (problem.Text == words) return;
        PageParts.Say(problem, words);
        lay();
    }

    /// <summary>The Back board, when somebody is signed in already.</summary>
    public ActionButton? BackButton { get => NewLook.On ? paper.Buttons.GetValueOrDefault("Back") : back; private init => back = value; }
    private readonly ActionButton? back;

    /// <summary>The players who have played here, in the order they are listed.</summary>
    internal System.Collections.Generic.IReadOnlyList<(string Name, Element Row)> Rows => NewLook.On
        ? paper.Spots.Where(s => s.Key.StartsWith("Player_", StringComparison.Ordinal)).Select(s => (s.Key["Player_".Length..], s.Value)).ToArray() : rows;
    private readonly System.Collections.Generic.List<(string Name, Element Row)> rows = new();

    /// <summary>What it says is wrong (empty when nothing is).</summary>
    public string Problem => problem.Text;

    protected override Element FocusTarget => name;

    protected override void Leave()
    {
        if (current is not null) Closed?.Invoke();
    }

    private Tappable Known(Player p, bool isCurrent)
    {
        var who = PageParts.Text(p.Name, 18, Palette.Paper, bold: true);
        var score = PageParts.Text(isCurrent ? $"{PageParts.Short(p.Stats.All)}, playing now" : PageParts.Short(p.Stats.All), 15);
        score.VerticalAlignment = VerticalAlignment.Center;
        score.TextWrapping = TextWrapping.NoWrap;
        DockPanel.SetDock(score, Dock.Right);
        var line = new DockPanel();
        line.Children.Add(score);
        line.Children.Add(who);
        var row = new PlayerRow
        {
            Child = line, Background = GlTheme.Brush("#2f6162"), BorderBrush = GlTheme.Brush(isCurrent ? Sketch.Rim : "#3a6e6f"),
            BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 7, 14, 8), Margin = new Thickness(0, 0, 0, 7),
        };
        row.Tapped += () => SignIn(p.Name);
        return row;
    }

    private sealed class PlayerRow : Tappable { }

    /// <summary>Signs in as the name typed (or clicked): the player, or the reason it cannot be.</summary>
    public void SignIn(string typed)
    {
        if (store.SignIn(typed, out string? why) is { } player) SignedIn?.Invoke(player);
        else { Say(why ?? ""); name.Focus(); }
    }
}
