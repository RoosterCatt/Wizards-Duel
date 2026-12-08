using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// Update 0.8.4.1, item 10: a finished tournament duel in the lobby shows as "finished" and has no Watch button; a running one keeps its
/// Watch button. Drives the lobby's shared <c>Watchable</c> panel builder. Control named in the test.
/// </summary>
public sealed class FinishedDuelLobbyTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static FrameworkElement? Watchable(Lobby lobby, LobbyState state)
    {
        var m = typeof(LobbyPage).GetMethod("Watchable", BindingFlags.NonPublic | BindingFlags.Static)!;
        return (FrameworkElement?)m.Invoke(null, new object[] { lobby, state, 792.0 });
    }

    [Fact]
    public void A_finished_duel_in_the_lobby_shows_as_finished_and_has_no_watch_button()
    {
        Sta.Run(() =>
        {
            var lobby = HostLobby.Alone(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 1 }, out string? why)!;
            Assert.True(lobby is not null, why);
            using var _ = lobby;

            var state = lobby.State with
            {
                Live = new[]
                {
                    new LiveDuel(1, "Ben against Aric", Over: false),
                    new LiveDuel(2, "Cleo against Dan", Over: true),
                },
            };

            var panel = Watchable(lobby, state);
            Assert.NotNull(panel);
            var ids = Sta.Descendants(panel!).OfType<FrameworkElement>()
                .Select(e => AutomationProperties.GetAutomationId(e)).Where(s => !string.IsNullOrEmpty(s)).ToArray();

            // The running duel keeps its Watch button; the finished one shows "finished" and has none.
            Assert.Contains("Watch1", ids);
            Assert.Contains("Finished2", ids);
            Assert.DoesNotContain("Watch2", ids);            // control: dropping the `duel.Over` branch would put Watch2 here and fail this
            Assert.DoesNotContain("Finished1", ids);
        });
    }
}
