using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The roguelike page of a lobby (0.8.4.3, E9, P5c): the host picks how the run is played — <b>Competitive</b> (everybody on their own run, meeting at PvP rounds, most points wins; 2 to 8
/// wizards) or <b>Co-op</b> (one party shares one run; up to 4) — and starts it; every guest sees the pick and who plays. It shows the <see cref="Lobby"/> and passes clicks on: who plays
/// comes from <see cref="LobbyState.RunRoster"/> and why a run cannot start from <see cref="LobbyState.WhyNotStartRun"/>, so no run rule is held here. The Gl2D twin of the WPF
/// <c>RogueLobbyScreen</c> (Lato is wider and the boards have our cut capitals; the layout is the same).
/// </summary>
public sealed class RogueLobbyScreen : LobbyPage
{
    private readonly Lobby _lobby;
    private readonly HostLobby? _host;
    private readonly Func<IReadOnlyList<LocalAddress>>? _findAddresses;
    private readonly Func<byte[]?>? _poolBytes;      // [F1] the host's pool file (or the embedded default) the router reads; null (a screen built alone): the run starts on the built-in pack
    private readonly RunStore? _saves;               // [F3/G20] where an online run is saved (the router's online store); null (a screen built alone): nothing to resume
    private readonly ActionButton _resume;           // [F3/G20] the host's "Resume the saved run" board
    private readonly List<(RoguelikeMode Mode, PickButton Pick)> _modes = new();
    private readonly List<(string? School, SchoolTile Tile)> _schools = new();
    private readonly TextBlock _about = PageParts.Text("", 17, Palette.Paper, 8);
    private readonly TextBlock _limit = PageParts.Text("", 15);
    private readonly StackPanel _players = new();
    private readonly TextBlock _hint = PageParts.Text("", 16);
    private readonly ActionButton _go;
    private readonly TextBlock _playersHead = PageParts.Text("Wizards", 20, Palette.Paper, 6, bold: true);
    private readonly List<string> _names = new();

    public RogueLobbyScreen(Lobby lobby, Func<IReadOnlyList<LocalAddress>>? findAddresses = null, Func<byte[]?>? poolBytes = null, RunStore? saves = null)
    {
        _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
        _host = lobby as HostLobby;
        _findAddresses = findAddresses;
        _poolBytes = poolBytes;
        _saves = saves;
        _resume = PageParts.Button("Resume the saved run", ResumeRun);
        _resume.Visibility = Visibility.Collapsed;
        _go = _host is not null ? PageParts.Button("Start the run", Start, primary: true) : PageParts.Button("", () => { }, primary: true);
        Build();
        Refresh();
    }

    /// <summary>Takes a school for the run (guests and the host alike); the run builds each wizard from it.</summary>
    internal void PickSchool(string? school) => _lobby.PickSchool(school);
    public override void TakeDecks() => PickSchool(_lobby.Me.School);

    private void Start()
    {
        if (_host!.StartRoguelike(_poolBytes?.Invoke()) is { } why) PageParts.Say(_hint, why);
    }

    /// <summary>[F3/G20] Resumes the saved run (host only): Play rebuilds it from the saved runs of everybody seated and returns to the node each was at; when it cannot, the reason is the hint.</summary>
    internal void ResumeRun()
    {
        if (_host is null || _saves is null) return;
        if (_host.ResumeRoguelike(_saves, _poolBytes?.Invoke()) is { } why) PageParts.Say(_hint, why);
    }

    private void Build()
    {
        foreach (var height in new[] { GridLength.Auto, GridLength.Star(), GridLength.Auto })
            Body.RowDefinitions.Add(new RowDefinition(height));
        Body.Children.Add(Head(_host is not null ? "Your lobby: Roguelike" : $"{_lobby.State.People.First(p => p.IsHost).Name}'s lobby: Roguelike", _lobby, _findAddresses));

        var body = new Grid { Margin = new Thickness(8, 0, 8, 8) };
        body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        body.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));

        var how = new StackPanel();
        how.Children.Add(PageParts.Text("How to play", 20, Palette.Paper, 6, bold: true));
        var picks = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var (mode, text, tip) in new[]
        {
            (RoguelikeMode.Competitive, "Competitive", "Everybody plays their own run on the same map and meets at PvP rounds. Most points wins."),
            (RoguelikeMode.Coop, "Co-op", "One party shares one run. You vote the road and fight together."),
        })
        {
            var pick = new PickButton(text, 150, tip) { Margin = new Thickness(0, 0, 10, 0), Padding = new Thickness(14, 6, 14, 7) };
            var chosen = mode;
            pick.Tapped += () => { if (_host is not null && !_lobby.State.RulesLocked) _host.SetRoguelike(chosen); };      // a guest only looks; a lobby in a run is locked
            _modes.Add((mode, pick));
            picks.Children.Add(pick);
        }
        how.Children.Add(picks);
        how.Children.Add(_about);
        how.Children.Add(_limit);
        if (_host is null) how.Children.Add(PageParts.Text("The host chooses how it is played.", 14, PageParts.Quiet, 0).Above(8));
        var left = RunParts.Board(how);
        Grid.SetColumn(left, 0);
        body.Children.Add(left);

        var who = new DockPanel();
        DockPanel.SetDock(_playersHead, Dock.Top);
        who.Children.Add(_playersHead);
        who.Children.Add(new ScrollViewer { Content = _players });
        var right = RunParts.Board(who);
        Grid.SetColumn(right, 1);
        body.Children.Add(right);
        Grid.SetRow(body, 1);
        Body.Children.Add(body);

        // The strip: your school, then the button.
        var schools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 8) };
        var yours = PageParts.Text("Your school", 16, Palette.Paper, 0, bold: true);
        (yours.VerticalAlignment, yours.Margin) = (VerticalAlignment.Center, new Thickness(0, 0, 10, 0));
        schools.Children.Add(yours);
        foreach (string? school in new string?[] { null }.Concat(Palette.SchoolOrder))
        {
            var tile = new SchoolTile(school) { MinWidth = 78 };
            tile.Tapped += () => PickSchool(school);
            _schools.Add((school, tile));
            schools.Children.Add(tile);
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _go.FontSize = 18;
        _go.Padding = new Thickness(26, 9, 26, 10);
        row.Children.Add(_go);
        _resume.FontSize = 18;
        _resume.Padding = new Thickness(26, 9, 26, 10);
        _resume.Margin = new Thickness(12, 0, 0, 0);
        row.Children.Add(_resume);
        _hint.Width = 360;
        (_hint.Margin, _hint.VerticalAlignment, _hint.TextWrapping) = (new Thickness(14, 0, 0, 0), VerticalAlignment.Center, TextWrapping.Wrap);
        row.Children.Add(_hint);
        var strip = new StackPanel();
        strip.Children.Add(schools);
        strip.Children.Add(row);
        var bar = BarOf(strip, new Thickness(16, 8, 16, 12));
        Grid.SetRow(bar, 2);
        Body.Children.Add(bar);
    }

    // ---- what changes ----

    /// <summary>The mode shown now (the host's pick), for a test.</summary>
    internal RoguelikeMode Mode => _lobby.State.Roguelike ?? RoguelikeMode.Competitive;
    internal string HintText => _hint.Text;
    internal string AboutText => _about.Text;
    internal string LimitText => _limit.Text;
    internal ActionButton GoButton => _go;
    /// <summary>[F3/G20] The host's "Resume the saved run" board: shown only in Co-op and only when every seated wizard has a saved run (<see cref="HostLobby.RogueSaveExists"/>).</summary>
    internal ActionButton ResumeButton => _resume;
    /// <summary>The names of the wizards who will play, in the order shown.</summary>
    internal IReadOnlyList<string> Players => _names;
    internal IReadOnlyList<(RoguelikeMode Mode, PickButton Pick)> ModeButtons => _modes;
    /// <summary>The school tiles of the strip, for a test (null = random).</summary>
    internal IReadOnlyList<(string? School, SchoolTile Tile)> SchoolTiles => _schools;

    public override void Refresh()
    {
        var state = _lobby.State;
        var me = _lobby.Me;
        var mode = Mode;
        foreach (var (m, pick) in _modes)
        {
            pick.On = m == mode;
            pick.Opacity = _host is null && m != mode ? 0.6 : 1;
        }
        foreach (var (school, tile) in _schools) tile.On = string.Equals(school, me.School, StringComparison.OrdinalIgnoreCase);
        PageParts.Say(_about, mode == RoguelikeMode.Competitive
            ? "Everybody plays their own run on the same map. Every 4th step is a PvP room, whatever road you take: you all meet there and fight another player. Win your duel for points, the rewards of a normal duel and a boon; lose and your opponent picks a boon that hurts. The most points at the end wins."
            : "One party shares one run. You vote for the road, fight each fight together against more enemies, and each wizard keeps their own gold, cards and gear. The run ends when every wizard is down or the floor's boss falls.");
        PageParts.Say(_limit, (mode == RoguelikeMode.Competitive ? $"{RunContestMin} to {RunContestMax} wizards." : $"Up to {RunCoopMax} wizards.") + (state.Rules.CheatsOffWords is { } off ? $" {off}" : ""));

        var roster = state.RunRoster(mode);
        PageParts.Say(_playersHead, $"Wizards in the run ({roster.Count})");
        _players.Children.Clear();
        _names.Clear();
        for (int i = 0; i < roster.Count; i++)
        {
            _players.Children.Add(Plate(roster[i], i + 1, me));
            _names.Add(roster[i].Name);
        }
        var sitting = state.People.Where(p => roster.All(r => r.Id != p.Id)).ToArray();
        if (sitting.Length > 0)
        {
            _players.Children.Add(PageParts.Text($"Sitting this run out ({sitting.Length}): no place, or more than the mode takes.", 14, PageParts.Quiet, 2).Above(10));
            foreach (var p in sitting)
                _players.Children.Add(PageParts.Text(p.Name, 15, PageParts.Quiet, 0).Indented(36));
        }
        OwnerHost?.InvalidateLayout();

        string? why = state.WhyNotStartRun(mode);
        _resume.Visibility = _host is not null && _saves is not null && mode == RoguelikeMode.Coop && _host.RogueSaveExists(_saves) ? Visibility.Visible : Visibility.Collapsed;      // [F3/G20] co-op only: a competitive resume would restore the position and silently reset scores and PvP-round progress (F-q20)
        if (_host is not null)
        {
            _go.SetReason(why);
            PageParts.Say(_hint, why ?? (sitting.Length > 0 ? "Ready to start. Whoever sits out can watch the lobby." : "Everybody here plays. Start when you are ready."));
        }
        else
        {
            string host = state.People.First(p => p.IsHost).Name;
            _go.Text = "Waiting for the host";
            _go.SetReason($"Only {host} starts the run.");
            PageParts.Say(_hint, why ?? $"Waiting for {host} to start.");
        }
    }

    private static int RunContestMin => ArcanaDuel.Play.Roguelike.RunContest.MinPlayers;
    private static int RunContestMax => ArcanaDuel.Play.Roguelike.RunContest.MaxPlayers;
    private static int RunCoopMax => ArcanaDuel.Play.Roguelike.RunCoop.MaxPlayers;

    private static Element Plate(LobbyPerson person, int number, LobbyPerson me)
    {
        var medal = SceneBackdrop.Medallion(person.School, 32);
        (medal.Margin, medal.VerticalAlignment) = (new Thickness(0, 0, 9, 0), VerticalAlignment.Center);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        string line1 = person.Name + (person.IsHost ? "  (host)" : "");
        words.Children.Add(new Trimmed(PageParts.Text("", 17, person.Id == me.Id ? Sketch.Letters : Palette.Paper, 0, bold: true), line1, 17 * PageParts.TextScale, true));
        words.Children.Add(PageParts.Text(person.School is null ? "Random school" : $"{Palette.SchoolName(person.School)} wizard", 13, PageParts.Quiet, 0));
        var count = PageParts.Text($"{number}.", 15, PageParts.Quiet, 0);
        (count.Width, count.VerticalAlignment) = (28, VerticalAlignment.Center);
        DockPanel.SetDock(count, Dock.Left);
        DockPanel.SetDock(medal, Dock.Left);
        var line = new DockPanel();
        line.Children.Add(count);
        line.Children.Add(medal);
        line.Children.Add(words);
        return new Border
        {
            Child = line, Padding = new Thickness(5, 3, 4, 3), Margin = new Thickness(0, 1, 6, 1), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1.4),
            BorderBrush = GlTheme.Brush(person.Id == me.Id ? Sketch.Rim : "#3a6e6f"), Background = GlTheme.Brush("#2f6162"),
        };
    }
}

/// <summary>Small helpers the roguelike pages of a run with others share: a margin set in a line of a chain (the WPF screens do it with <c>With</c>).</summary>
internal static class RogueParts
{
    /// <summary>The element with this much space above it.</summary>
    public static T Above<T>(this T e, double top) where T : Element
    {
        e.Margin = new Thickness(e.Margin.Left, top, e.Margin.Right, e.Margin.Bottom);
        return e;
    }

    /// <summary>The element moved in from the left.</summary>
    public static T Indented<T>(this T e, double left) where T : Element
    {
        e.Margin = new Thickness(left, e.Margin.Top, e.Margin.Right, e.Margin.Bottom);
        return e;
    }
}
