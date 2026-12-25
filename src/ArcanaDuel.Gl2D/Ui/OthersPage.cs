using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// Play with others: open a lobby on this computer, or join somebody's by their address. The Gl2D twin of the WPF <c>OthersPage</c>, with the same events and methods.
/// <para>Where the toolkit has no twin of what WPF uses: the automation ids are gone (a test finds a board by its words); the box has no <c>SelectAll</c>, so the last address is
/// there with the caret at its end; a box that may not be written in while joining is read-only and takes no focus; Enter is the default board (Join) of the page; Esc goes to
/// the main screen, and where nobody listens (a page shown alone) it runs <see cref="Closed"/>.</para>
/// </summary>
public sealed class OthersPage : ScreenPage
{
    private readonly TextBox _address;
    private readonly TextBlock _problem = PageParts.Text("", 17, PageParts.Bad);
    private readonly ActionButton _host = null!;
    private readonly ActionButton _join = null!;
    private bool _busy;

    public event Action? HostWanted;
    public event Action<string>? JoinWanted;
    public event Action? Closed;
    /// <summary>[task 7.7] Back into the run whose place is kept.</summary>
    public event Action<KeptPlace>? ReturnWanted;
    private readonly StackPanel _return = new() { HorizontalAlignment = HorizontalAlignment.Center };

    public OthersPage(string playerName, string? lastAddress, string? problem = null, KeptPlace? place = null, string? career = null)
    {
        Background = LookPage.Of(PageGrounds.Online);
        if (NewLook.On)
        {
            (var typed, _address) = PageParts.Field("Address, like 25.12.34.56", 396, 100);
            _address.Text = lastAddress ?? "";
            _address.CaretIndex = _address.Text.Length;
            _address.TextChanged += () => ShowProblem(null);
            _address.Submitted += Join;
            Body.Children.Add(_paper = new PaperHost());
            _lay = () => _paper.Show(p => WelcomePages.Others(p, typed, playerName, _problem.Text, _place, career, _busy, () => HostWanted?.Invoke(), Join, at => ReturnWanted?.Invoke(at), () => Closed?.Invoke()));
            (_problem.Text, _place) = (problem ?? "", place);
            _lay();
            return;
        }
        var page = new StackPanel { Margin = new Thickness(12) };
        var title = PageParts.Heading(career is null ? "Play with others" : "Go to a friend", 34, bottom: 4);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        page.Children.Add(title);
        var sub = PageParts.Text(career ?? $"You play as {playerName}.", 16, bottom: 8);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        page.Children.Add(sub);

        _problem.HorizontalAlignment = HorizontalAlignment.Center;
        _problem.MaxWidth = 880;
        _problem.MinHeight = 46;
        page.Children.Add(_problem);
        page.Children.Add(_return);
        ShowPlace(place);

        _host = PageParts.Button("Open a lobby", () => HostWanted?.Invoke(), primary: true);
        _host.HorizontalAlignment = HorizontalAlignment.Left;
        var (hostPanel, hostBody) = PageParts.Panel("Host", 440);
        hostBody.Children.Add(PageParts.Text("The others join your lobby. You choose the rules and start the duel.", bottom: 6));
        hostBody.Children.Add(PageParts.Text("Windows may ask whether WizardsDuel may use the network. Allow it for public networks too, because Hamachi counts as one.", bottom: 14));
        hostBody.Children.Add(_host);

        (var box, _address) = PageParts.Field("Address, like 25.12.34.56", 396, 100);
        _address.Text = lastAddress ?? "";
        _address.CaretIndex = _address.Text.Length;
        _address.TextChanged += () => ShowProblem(null);
        _address.Submitted += Join;
        _join = PageParts.Button("Join", Join, primary: true);
        _join.HorizontalAlignment = HorizontalAlignment.Left;
        _join.Margin = new Thickness(0, 12, 0, 0);
        var (joinPanel, joinBody) = PageParts.Panel("Join", 440);
        joinBody.Children.Add(PageParts.Text(career is null ? "The host sees their address in the lobby. Type it here." : "Your friend opens their world with \"Friends come to me\" and sees the address there. Type it here.", bottom: 12));
        joinBody.Children.Add(box);
        joinBody.Children.Add(_join);

        var two = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        if (career is null) two.Children.Add(hostPanel);
        two.Children.Add(joinPanel);
        page.Children.Add(two);

        var (how, howBody) = PageParts.Panel("With Hamachi", 896);
        how.HorizontalAlignment = HorizontalAlignment.Center;
        howBody.Children.Add(PageParts.Text("1. Everybody starts Hamachi and joins the same Hamachi network.", bottom: 4));
        howBody.Children.Add(PageParts.Text(career is null ? "2. One of you opens a lobby and tells the others the address shown there. It starts with 25." : "2. One of you opens their world and tells the others the address shown there. It starts with 25.", bottom: 4));
        howBody.Children.Add(PageParts.Text("3. Everybody needs the same version of WizardsDuel."));
        page.Children.Add(how);

        Back = PageParts.Button("Back", () => Closed?.Invoke());
        Back.Margin = new Thickness(0, 0, 12, 0);
        page.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0),
            Children = { Back, PageParts.MenuButton() },
        });

        Body.Children.Add(PageParts.Scroll(page, VerticalAlignment.Center));
        ShowProblem(problem);
    }

    /// <summary>The page opens with the keys in the address box (WPF: <c>Loaded</c> focuses it).</summary>
    protected override Element FocusTarget => _address;

    protected override void Leave() => Closed?.Invoke();

    // [new look] The page as it was drawn: laid out in WelcomePages, for both versions.
    private readonly PaperHost? _paper;
    private readonly Action _lay = () => { };
    private KeptPlace? _place;
    private readonly ActionButton _backBoard = null!;

    /// <summary>[new look] The boards of the page by the ids of the WPF page.</summary>
    internal IReadOnlyDictionary<string, ActionButton> Boards => _paper!.Buttons;

    internal string Problem => _problem.Text;
    internal string Address { get => _address.Text; set => _address.Text = value; }

    /// <summary>The boards, the box and the page's state, for tests.</summary>
    internal ActionButton HostButton => _paper?.Buttons["OpenLobby"] ?? _host;
    internal ActionButton JoinButton => _paper?.Buttons["Join"] ?? _join;
    internal ActionButton Back { get => _paper?.Buttons["Back"] ?? _backBoard; private init => _backBoard = value; }
    internal TextBox AddressBox => _address;
    internal bool IsBusy => _busy;
    internal ActionButton? GoBackButton { get => _paper is null ? _goBack : _paper.Buttons.GetValueOrDefault("GoBackToRun"); private set => _goBack = value; }
    private ActionButton? _goBack;

    /// <summary>[task 7.7] The way back into a run, while a place in it is kept; null takes it away.</summary>
    public void ShowPlace(KeptPlace? place)
    {
        if (_paper is not null)
        {
            _place = place;
            _lay();
            return;
        }
        _return.Children.Clear();
        GoBackButton = null;
        if (place is not null)
        {
            GoBackButton = PageParts.Button(ReturnTries.Button(place), () => ReturnWanted?.Invoke(place), primary: true);
            GoBackButton.HorizontalAlignment = HorizontalAlignment.Left;
            var (panel, body) = PageParts.Panel("Your run", 896);
            body.Children.Add(PageParts.Text(ReturnTries.Kept, bottom: 10));
            body.Children.Add(GoBackButton);
            _return.Children.Add(panel);
        }
        OwnerHost?.InvalidateLayout();
    }

    private void Join()
    {
        if (_busy) return;
        if (GuestLobby.ParseAddress(_address.Text, out string? why) is null) ShowProblem(why);
        else JoinWanted?.Invoke(_address.Text.Trim());
    }

    /// <summary>Enter is the default board: it joins (the box says so itself when the keys are in it).</summary>
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Join(); e.Handled = true; }
        else base.OnKeyDown(e);
    }

    /// <summary>While joining: nothing can be started a second time. Back still works.</summary>
    public void SetBusy(bool busy)
    {
        _busy = busy;
        if (_paper is not null)
        {
            _address.IsReadOnly = busy;
            _address.Focusable = !busy;
            if (busy) _problem.Text = "";
            _lay();
            return;
        }
        _host.SetReason(busy ? "Joining a lobby now." : null);
        _join.SetReason(busy ? "Joining a lobby now." : null);
        GoBackButton?.SetReason(busy ? "Joining a lobby now." : null);
        _join.Text = busy ? "Joining..." : "Join";
        _address.IsReadOnly = busy;          // the toolkit's box has no IsEnabled
        _address.Focusable = !busy;
        if (busy) ShowProblem(null);
        OwnerHost?.InvalidateLayout();
    }

    public void ShowProblem(string? text)
    {
        if (_busy && text is not null) SetBusy(false);
        if (_problem.Text == (text ?? "")) return;
        PageParts.Say(_problem, text ?? "");
        _lay();
    }
}
