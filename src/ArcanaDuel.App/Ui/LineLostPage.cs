using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>[task 7.7] The line to the host was lost in the middle of a run with others: "Come back", or to the menu. The game also tries by itself a few times (<see cref="ReturnTries"/>).</summary>
internal sealed class LineLostPage : Grid
{
    private readonly ReturnTries _tries;
    private readonly TextBlock _title = PageParts.Text("", 34, Palette.Paper, 14, bold: true);
    private readonly TextBlock _lead = PageParts.Text("", 18, bottom: 14);
    private readonly TextBlock _status = PageParts.Text("", 17, Palette.Gold, 16);
    private readonly ActionButton _back;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromMilliseconds(200) };

    public event Action? ComeBackWanted;
    public event Action? Closed;

    public LineLostPage(ReturnTries tries)
    {
        _tries = tries;
        Background = Sketch.Felt;
        LookPage.Lay(this, PageGrounds.LineLost);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetAutomationId(_title, "LineLostTitle");
        AutomationProperties.SetAutomationId(_status, "LineLostStatus");
        _status.MinHeight = 50;
        _back = PageParts.Button("Come back", "ComeBack", () => ComeBackWanted?.Invoke(), primary: true);
        _back.Margin = new Thickness(0, 0, 12, 0);
        var menu = PageParts.Button("To the menu", "LineLostMenu", () => Closed?.Invoke());
        var (panel, body) = PageParts.Panel($"Your run with {tries.Place.Host}", 640);
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(_lead);
        body.Children.Add(_status);
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { _back, menu } });
        var page = new StackPanel { Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Center, Children = { _title, panel } };
        Children.Add(PageParts.Scroll(page, VerticalAlignment.Center));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
        _clock.Tick += (_, _) => Look();
        Loaded += (_, _) => _clock.Start();
        Unloaded += (_, _) => _clock.Stop();
        Refresh();
    }

    internal string Words => $"{_title.Text}|{_lead.Text}|{_status.Text}";

    internal void Look()
    {
        if (_tries.IsDue(DateTime.UtcNow)) ComeBackWanted?.Invoke();
        Refresh();
    }

    public void Refresh()
    {
        (_title.Text, _lead.Text, _status.Text) = (_tries.Title, _tries.Lead, _tries.Status(DateTime.UtcNow));
        _back.Visibility = _tries.IsOver ? Visibility.Collapsed : Visibility.Visible;
        _back.SetReason(_tries.IsTrying ? "Trying now." : null);
    }
}
