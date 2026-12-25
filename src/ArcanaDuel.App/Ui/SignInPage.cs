using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>Says who is playing: type a username (a new one makes a new player) or click one that has played here before.
/// There is no password: it only decides whose stats count.</summary>
internal sealed class SignInPage : Grid
{
    private readonly PlayerStore _store;
    private readonly TextBox _name;
    private readonly TextBlock _problem = PageParts.Text("", 16, PageParts.Bad);

    public event Action<Player>? SignedIn;
    /// <summary>Back without a change. Only offered when somebody is signed in.</summary>
    public event Action? Closed;

    /// <param name="current">The player who is signed in now, or null.</param>
    public SignInPage(PlayerStore store, Player? current)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        Background = Sketch.Felt;
        if (NewLook.On)
        {
            // The page as it was drawn: laid out in WelcomePages, for both versions.
            (var typed, _name) = PageParts.Field("Username", 330, PlayerName.MaxLength, "Username");
            var paper = new PaperHost();
            object slot = paper.Keep(typed);
            double at = 0;
            var players = store.All().Select(p => (p, Now: current is not null && PlayerName.Same(p.Name, current.Name))).Select(p => KnownPlayer.Of(p.p, PageParts.Short(p.p.Stats.All), p.Now)).ToArray();
            _lay = () => paper.Show(p => WelcomePages.SignIn(p, slot, _problem.Text, players, () => SignIn(_name.Text), SignIn, current is null ? null : () => Closed?.Invoke(), at, to => at = to));
            _name.TextChanged += (_, _) => Say("");
            KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; SignIn(_name.Text); } };
            Children.Add(paper);
            _lay();
            PageParts.LeaveOnEscape(this, () => { if (current is not null) Closed?.Invoke(); });
            Loaded += (_, _) => _name.Focus();
            return;
        }

        var page = new StackPanel { Margin = new Thickness(20) };
        var title = PageParts.Text("Who is playing?", 34, Palette.Paper, 4, bold: true);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        page.Children.Add(title);
        var sub = PageParts.Text("Your duels are counted for your username. Upper and lower case make no difference.", 16, bottom: 18);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        page.Children.Add(sub);

        (var box, _name) = PageParts.Field("Username", 330, PlayerName.MaxLength, "Username");
        _name.TextChanged += (_, _) => _problem.Text = "";
        var go = PageParts.Button("Sign in", "SignIn", () => SignIn(_name.Text), primary: true);
        go.IsDefault = true;
        go.Margin = new Thickness(10, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(box);
        row.Children.Add(go);
        page.Children.Add(row);
        _problem.HorizontalAlignment = HorizontalAlignment.Center;
        _problem.MinHeight = 24;
        _problem.Margin = new Thickness(0, 6, 0, 10);
        page.Children.Add(_problem);

        var known = store.All();
        if (known.Count > 0)
        {
            var (panel, body) = PageParts.Panel("Played here before", 460);
            panel.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var p in known) body.Children.Add(Known(p, current is not null && PlayerName.Same(p.Name, current.Name)));
            page.Children.Add(panel);
        }
        if (current is not null)
        {
            var back = PageParts.Button("Back", "Back", () => Closed?.Invoke());
            back.HorizontalAlignment = HorizontalAlignment.Center;
            back.Margin = new Thickness(0, 12, 0, 0);
            page.Children.Add(new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = back.Margin,
                Children = { back.With(b => b.Margin = new Thickness(0, 0, 12, 0)), PageParts.MenuButton() },
            });
        }
        Children.Add(PageParts.Scroll(page, VerticalAlignment.Center));

        PageParts.LeaveOnEscape(this, () => { if (current is not null) Closed?.Invoke(); });
        Loaded += (_, _) => _name.Focus();
    }

    private readonly Action _lay = () => { };

    private void Say(string problem)
    {
        if (_problem.Text == problem) return;
        _problem.Text = problem;
        _lay();
    }

    internal string Problem => _problem.Text;

    private Border Known(Player p, bool current)
    {
        var name = PageParts.Text(p.Name, 18, Palette.Paper, bold: true);
        var score = PageParts.Text(current ? $"{PageParts.Short(p.Stats.All)}, playing now" : PageParts.Short(p.Stats.All), 15);
        score.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(score, Dock.Right);
        var line = new DockPanel();
        line.Children.Add(score);
        line.Children.Add(name);
        var row = new PlayerRow
        {
            Child = line, Background = Theme.Brush("#2f6162"), BorderBrush = current ? Theme.Brush(Sketch.Rim) : Theme.Brush("#3a6e6f"),
            BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 7, 14, 8), Margin = new Thickness(0, 0, 0, 7),
        };
        AutomationProperties.SetName(row, p.Name);
        row.Tapped += () => SignIn(p.Name);
        return row;
    }

    internal sealed class PlayerRow : StartScreen.Tappable { }

    internal void SignIn(string typed)
    {
        if (_store.SignIn(typed, out string? why) is { } player) SignedIn?.Invoke(player);
        else { Say(why ?? ""); _name.Focus(); }
    }
}
