using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>The settings lie over whatever page is on the screen (user, 2026-12-29: "accessible at any point in the game without having to go back"). The page below stays as it is; a duel that can wait does.</summary>
internal sealed partial class MainWindow
{
    private RulesPage? _settingsPage;
    private Over? _over;                       // where they lie (none in a window that is not shown yet)
    private IInputElement? _keysBefore;        // what had the keys before the settings came
    private DuelScreen? _waits;                // the duel that waits for the settings

    /// <summary>The settings while they are open.</summary>
    internal RulesPage? SettingsPage => _settingsPage;

    private void ListenForSettings()
    {
        CommandBindings.Add(new CommandBinding(PageParts.Settings, (_, e) => OpenSettings(e.Parameter is int tab ? tab : OptionPages.GameTab)));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.F1) return;
            e.Handled = true;
            if (e.IsRepeat) return;
            if (_settingsPage is null) OpenSettings(); else CloseSettings();
        };
        // The page below goes on, and must not take the keys from the settings.
        PreviewGotKeyboardFocus += (_, e) =>
        {
            if (_over is not null && _settingsPage is { } page && e.NewFocus is Visual to && !ReferenceEquals(to, page) && !page.IsAncestorOf(to)) e.Handled = true;
        };
    }

    /// <summary>Opens the settings, or their other tab when they are open.</summary>
    internal void OpenSettings(int tab = OptionPages.GameTab)
    {
        if (_settingsPage is { } open) { open.ShowTab(tab); return; }
        // In a lobby the host's rules count; they stay as they are while they are locked or somebody is in a duel there.
        var of = _lobby;
        bool look = of is not null && (of is not HostLobby || of.State.RulesLocked || of.State.People.Any(p => p.InDuel));
        var page = new RulesPage(of?.State.Rules ?? _settings.Rules, look, _settings, tab, _player?.AllOpen);
        page.Changed += rules =>
        {
            if (of is HostLobby host) host.SetGameRules(rules);
            Remember(_settings with { Rules = rules });
            (Content as IHearsSettings)?.Heard(_settings);
        };
        page.AllOpenChanged += on => { if (_player is { } me) _player = _players.SetAllOpen(me, on, out _); };
        page.SettingChanged += change =>
        {
            var before = _settings.Speed;
            Remember(change(_settings));
            if (_settings.Speed != before && _duel is { } fight && ReferenceEquals(fight, Content))
            {
                var wanted = _settings.Speed;
                if (_session is { OthersHere: true }) Remember(_settings with { Speed = before });        // the others are asked first; when they agree it is remembered
                fight.PickSpeed(wanted);
            }
            (Content as IHearsSettings)?.Heard(_settings);
        };
        page.Closed += CloseSettings;
        if (_duel is { Paused: false } screen && ReferenceEquals(screen, Content) && _session is { CanPause: true })
        {
            screen.TogglePause();
            _waits = screen;
        }
        _keysBefore = Keyboard.FocusedElement;
        _settingsPage = page;
        if (Content is CareerScreen career) career.Covered = true;
        KeyboardNavigation.SetTabNavigation(page, KeyboardNavigationMode.Cycle);
        if (Content is Visual below && VisualTreeHelper.GetParent(below) is UIElement place && AdornerLayer.GetAdornerLayer(place) is { } layer) layer.Add(_over = new Over(place, layer, page));
        page.Focus();
    }

    internal void CloseSettings()
    {
        if (_settingsPage is null) return;
        var (keys, waits) = (_keysBefore, _waits);
        TakeSettingsAway();
        if (Content is CareerScreen career) career.Covered = false;
        if (waits is { Paused: true } && ReferenceEquals(waits, _duel)) waits.TogglePause();
        // Not back to the board that opened them: Enter would open them again.
        for (var at = keys as Visual; at is not null; at = VisualTreeHelper.GetParent(at) as Visual)
            if (at is UIElement { Focusable: true, IsVisible: true } part and not System.Windows.Controls.Primitives.ButtonBase and not StartScreen.Tappable) { part.Focus(); return; }
        (Content as UIElement)?.Focus();
    }

    private void TakeSettingsAway()
    {
        if (_over is { } over) over.Layer.Remove(over);
        (_settingsPage, _over, _keysBefore, _waits) = (null, null, null, null);
    }

    /// <summary>Another page came below the settings: they stay on top of it, but never over a duel that begins.</summary>
    private void KeepSettingsOver(object? page)
    {
        if (_settingsPage is null) return;
        if (page is null or DuelScreen) { TakeSettingsAway(); return; }
        (_keysBefore, _waits) = (null, null);
        if (page is CareerScreen career) career.Covered = true;
    }

    private sealed class Over : Adorner
    {
        private readonly UIElement _page;
        public AdornerLayer Layer { get; }

        public Over(UIElement place, AdornerLayer layer, UIElement page) : base(place)
        {
            (Layer, _page) = (layer, page);
            AddVisualChild(page);
            AddLogicalChild(page);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _page;

        protected override Size MeasureOverride(Size constraint)
        {
            _page.Measure(AdornedElement.RenderSize);
            return AdornedElement.RenderSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _page.Arrange(new Rect(finalSize));
            return finalSize;
        }
    }
}
