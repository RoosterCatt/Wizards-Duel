using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The settings lie over whatever page is on the screen (user, 2026-12-29: "accessible at any point in the game without having to go back"). The page below stays as it is; a duel that can wait does.</summary>
public sealed partial class AppRouter
{
    private RulesPage? settingsPage;
    private Element? hadKeys;                  // what had the keys before the settings came
    private DuelScreen? waits;                 // the duel that waits for the settings

    /// <summary>The settings while they are open.</summary>
    internal RulesPage? SettingsPage => settingsPage;

    /// <summary>Opens the settings, or their other tab when they are open.</summary>
    internal void OpenSettings(int tab = OptionPages.GameTab)
    {
        if (settingsPage is { } open) { open.ShowTab(tab); return; }
        // In a lobby the host's rules count; they stay as they are while they are locked or somebody is in a duel there.
        var of = lobby;
        bool look = of is not null && (of is not HostLobby || of.State.RulesLocked || of.State.People.Any(p => p.InDuel));
        var page = new RulesPage(of?.State.Rules ?? settings.Rules, look, settings, tab, player?.AllOpen);
        page.Changed += rules =>
        {
            if (of is HostLobby host) host.SetGameRules(rules);
            Remember(settings with { Rules = rules });
            current?.Heard(settings);
        };
        page.AllOpenChanged += on => { if (player is { } me) player = players.SetAllOpen(me, on, out _); };
        page.SettingChanged += change =>
        {
            var before = settings.Speed;
            Remember(change(settings));
            if (settings.Speed != before && duel is { } fight && ReferenceEquals(fight, current))
            {
                var wanted = settings.Speed;
                if (session is { OthersHere: true }) Remember(settings with { Speed = before });        // the others are asked first; when they agree it is remembered
                fight.PickSpeed(wanted);
            }
            current?.Heard(settings);
        };
        page.Closed += CloseSettings;
        if (duel is { Paused: false } screen && ReferenceEquals(screen, current) && session is { CanPause: true })
        {
            screen.TogglePause();
            waits = screen;
        }
        hadKeys = Host.FocusedElement;
        settingsPage = page;
        if (current is not null) current.Covered = true;
        Host.PointerHidden = false;
        root.Children.Add(page);
        Host.InvalidateLayout();
        Host.SetFocus(page);
    }

    internal void CloseSettings()
    {
        if (settingsPage is not { } page) return;
        settingsPage = null;
        root.Children.Remove(page);
        if (current is not null) current.Covered = false;
        if (waits is { Paused: true } screen && ReferenceEquals(screen, duel)) screen.TogglePause();
        var keys = hadKeys;
        while (keys is Tappable or ActionButton || keys is { Focusable: false }) keys = keys.Parent;        // not back to the board that opened them: Enter would open them again
        Host.SetFocus(keys ?? (Element?)current ?? ending);
        (waits, hadKeys) = (null, null);
        Host.InvalidateLayout();
    }

    private static bool Holds(Element page, Element? part)
    {
        for (; part is not null; part = part.Parent) if (ReferenceEquals(part, page)) return true;
        return false;
    }

    /// <summary>Another page came below the settings: they stay on top of it, but never over a duel that begins.</summary>
    private void KeepSettingsOver(Element page)
    {
        if (settingsPage is not { } open) return;
        (waits, hadKeys) = (null, null);
        if (page is DuelScreen) { settingsPage = null; return; }
        if (page is ScreenPage below) below.Covered = true;
        root.Children.Add(open);
        Host.SetFocus(open);
    }
}
