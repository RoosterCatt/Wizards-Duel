using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>[task 7.7] The line to the host was lost in the middle of a run with others: "Come back", or to the menu. The game also tries by itself a few times (<see cref="ReturnTries"/>). The Gl2D twin of the WPF
/// <c>LineLostPage</c>; <see cref="AppRouter.Tick"/> looks at the clock.</summary>
public sealed class LineLostPage : ScreenPage
{
    private readonly ReturnTries _tries;
    private readonly ShadowedText _title;
    private readonly TextBlock _lead = PageParts.Text("", 18, bottom: 14);
    private readonly TextBlock _status = PageParts.Text("", 17, Palette.Gold, 16);

    public event Action? ComeBackWanted;
    public event Action? Closed;

    public LineLostPage(ReturnTries tries)
    {
        Background = LookPage.Of(PageGrounds.LineLost);
        _tries = tries;
        _title = PageParts.Heading(tries.Title, 34, bottom: 14);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _status.MinHeight = 50;
        if (NewLook.On)
        {
            Body.Children.Add(_paper = new PaperHost());
            Refresh();
            return;
        }
        BackButton = PageParts.Button("Come back", () => ComeBackWanted?.Invoke(), primary: true);
        BackButton.Margin = new Thickness(0, 0, 12, 0);
        MenuButton = PageParts.Button("To the menu", () => Closed?.Invoke());
        var (panel, body) = PageParts.Panel($"Your run with {tries.Place.Host}", 640);
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(_lead);
        body.Children.Add(_status);
        body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { BackButton, MenuButton } });
        Body.Children.Add(PageParts.Scroll(new StackPanel { Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Center, Children = { _title, panel } }, VerticalAlignment.Center));
        Refresh();
    }

    protected override void Leave() => Closed?.Invoke();

    private readonly PaperHost? _paper;            // new look: the whole page
    private string _drawn = "";
    private readonly ActionButton _back = null!, _menu = null!;

    /// <summary>"Come back"; in the new look a hidden one when the run is over, because the page has none then.</summary>
    internal ActionButton BackButton { get => _paper is null ? _back : _paper.Buttons.GetValueOrDefault("ComeBack") ?? new ActionButton("Come back") { Visibility = Visibility.Collapsed }; private init => _back = value; }
    internal ActionButton MenuButton { get => _paper is null ? _menu : _paper.Buttons["LineLostMenu"]; private init => _menu = value; }
    internal string Words => $"{_title.Text}|{_lead.Text}|{_status.Text}";

    internal void Look()
    {
        if (_tries.IsDue(DateTime.UtcNow)) ComeBackWanted?.Invoke();
        Refresh();
    }

    public void Refresh()
    {
        _title.Text = _tries.Title;
        PageParts.Say(_lead, _tries.Lead);
        PageParts.Say(_status, _tries.Status(DateTime.UtcNow));
        if (_paper is not null)
        {
            string now = $"{Words}|{_tries.IsTrying}|{_tries.IsOver}";
            if (now == _drawn) return;
            _drawn = now;
            _paper.Show(p => WelcomePages.LineLost(p, _tries, _status.Text, () => ComeBackWanted?.Invoke(), () => Closed?.Invoke()));
            return;
        }
        BackButton.Visibility = _tries.IsOver ? Visibility.Collapsed : Visibility.Visible;
        BackButton.SetReason(_tries.IsTrying ? "Trying now." : null);
        OwnerHost?.InvalidateLayout();
    }
}
