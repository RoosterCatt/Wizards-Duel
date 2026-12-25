using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>Play with others: open a lobby on this computer, or join somebody's by their address.</summary>
internal sealed class OthersPage : Grid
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
    private readonly ContentControl _return = new() { HorizontalAlignment = HorizontalAlignment.Center, Focusable = false };
    private ActionButton? _goBack;

    public OthersPage(string playerName, string? lastAddress, string? problem = null, KeptPlace? place = null, string? career = null)
    {
        Background = Sketch.Felt;
        LookPage.Lay(this, PageGrounds.Online);
        if (NewLook.On)
        {
            (var typed, _address) = PageParts.Field("Address, like 25.12.34.56", 396, 100, "Address");
            _address.Text = lastAddress ?? "";
            _address.TextChanged += (_, _) => ShowProblem(null);
            KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; if (!_busy) Join(); } };
            Children.Add(_paper = new PaperHost());
            object slot = _paper.Keep(typed);
            _lay = () => _paper.Show(p => WelcomePages.Others(p, slot, playerName, _problem.Text, _place, career, _busy, () => HostWanted?.Invoke(), Join, at => ReturnWanted?.Invoke(at), () => Closed?.Invoke()));
            (_problem.Text, _place) = (problem ?? "", place);
            _lay();
            PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
            Loaded += (_, _) => { _address.Focus(); _address.SelectAll(); };
            return;
        }
        var page = new StackPanel { Margin = new Thickness(12) };
        var title = PageParts.Text(career is null ? "Play with others" : "Go to a friend", 34, Palette.Paper, 4, bold: true);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        page.Children.Add(title);
        var sub = PageParts.Text(career ?? $"You play as {playerName}.", 16, bottom: 8);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        page.Children.Add(sub);

        _problem.HorizontalAlignment = HorizontalAlignment.Center;
        _problem.TextAlignment = TextAlignment.Center;
        _problem.MaxWidth = 880;
        _problem.MinHeight = 46;
        page.Children.Add(_problem);
        page.Children.Add(_return);
        ShowPlace(place);

        _host = PageParts.Button("Open a lobby", "OpenLobby", () => HostWanted?.Invoke(), primary: true);
        _host.HorizontalAlignment = HorizontalAlignment.Left;
        var (hostPanel, hostBody) = PageParts.Panel("Host", 440);
        hostBody.Children.Add(PageParts.Text("The others join your lobby. You choose the rules and start the duel.", bottom: 6));
        hostBody.Children.Add(PageParts.Text("Windows may ask whether WizardsDuel may use the network. Allow it for public networks too, because Hamachi counts as one.", bottom: 14));
        hostBody.Children.Add(_host);

        (var box, _address) = PageParts.Field("Address, like 25.12.34.56", 396, 100, "Address");
        _address.Text = lastAddress ?? "";
        _address.TextChanged += (_, _) => ShowProblem(null);
        _join = PageParts.Button("Join", "Join", Join, primary: true);
        _join.IsDefault = true;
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

        var back = PageParts.Button("Back", "Back", () => Closed?.Invoke());
        back.HorizontalAlignment = HorizontalAlignment.Center;
        back.Margin = new Thickness(0, 12, 0, 0);
        page.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = back.Margin,
            Children = { back.With(b => b.Margin = new Thickness(0, 0, 12, 0)), PageParts.MenuButton() },
        });

        Children.Add(PageParts.Scroll(page, VerticalAlignment.Center));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
        Loaded += (_, _) => { _address.Focus(); _address.SelectAll(); };
        ShowProblem(problem);
    }

    // [new look] The page as it was drawn: laid out in WelcomePages, for both versions.
    private readonly PaperHost? _paper;
    private readonly Action _lay = () => { };
    private KeptPlace? _place;

    internal string Problem => _problem.Text;
    internal string Address { get => _address.Text; set => _address.Text = value; }

    /// <summary>[task 7.7] The way back into a run, while a place in it is kept; null takes it away.</summary>
    public void ShowPlace(KeptPlace? place)
    {
        if (_paper is not null)
        {
            _place = place;
            _lay();
            return;
        }
        _return.Content = null;
        _goBack = null;
        if (place is null) return;
        _goBack = PageParts.Button(ReturnTries.Button(place), "GoBackToRun", () => ReturnWanted?.Invoke(place), primary: true);
        _goBack.HorizontalAlignment = HorizontalAlignment.Left;
        
        var (panel, body) = PageParts.Panel("Your run", 896);
        body.Children.Add(PageParts.Text(ReturnTries.Kept, bottom: 10));
        body.Children.Add(_goBack);
        _return.Content = panel;
    }

    private void Join()
    {
        if (GuestLobby.ParseAddress(_address.Text, out string? why) is null) ShowProblem(why);
        else JoinWanted?.Invoke(_address.Text.Trim());
    }

    /// <summary>While joining: nothing can be started a second time. Back still works.</summary>
    public void SetBusy(bool busy)
    {
        _busy = busy;
        if (_paper is not null)
        {
            _address.IsEnabled = !busy;
            if (busy) _problem.Text = "";
            _lay();
            return;
        }
        _host.SetReason(busy ? "Joining a lobby now." : null);
        _join.SetReason(busy ? "Joining a lobby now." : null);
        _goBack?.SetReason(busy ? "Joining a lobby now." : null);
        _join.Content = busy ? "Joining..." : "Join";
        _address.IsEnabled = !busy;
        if (busy) ShowProblem(null);
    }

    public void ShowProblem(string? text)
    {
        if (_busy && text is not null) SetBusy(false);
        if (_problem.Text == (text ?? "")) return;
        _problem.Text = text ?? "";
        _lay();
    }
}
