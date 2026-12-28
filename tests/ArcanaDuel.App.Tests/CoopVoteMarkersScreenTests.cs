using System.Windows;
using System.Windows.Controls;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>
/// [P1, 0.8.4.4] The co-op vote shows who voted for which room: a small wizard head and the name under the room (on the map), and the same list on the page that waits once my
/// vote is in. A page built from a view with two votes, then the REAL windows over a real lobby: a vote cast on one computer is on the map of the other. Every test names its control.
/// </summary>
public sealed partial class CoopF2ScreenTests
{
    private static FrameworkElement[] Markers(DependencyObject page) => All<FrameworkElement>(page).Where(e => Id(e).StartsWith("Vote_", StringComparison.Ordinal)).ToArray();

    private static bool Laid(FrameworkElement page) { Sta.Layout(page, 1280, 720); return true; }

    private static FrameworkElement Plate(DependencyObject page, int player) => Markers(page).Single(e => Id(e) == $"Vote_{player}");

    private static Rect Box(RunMapPage map, FrameworkElement e) => e.TransformToAncestor(map).TransformBounds(new Rect(e.RenderSize));

    /// <summary>Where the markers of a room stand on the map: centred under the circle of the room, over its rim by a few pixels (in the gap before the next row).</summary>
    private static void AssertUnder(RunMapPage map, int nodeId, params FrameworkElement[] markers)
    {
        var node = map.Nodes.First(n => n.Node.Id == nodeId).Element;
        var circle = Box(map, node);
        var boxes = markers.Select(m => Box(map, m)).ToArray();
        double left = boxes.Min(b => b.Left), right = boxes.Max(b => b.Right), top = boxes.Min(b => b.Top);
        Assert.Equal((circle.Left + circle.Right) / 2, (left + right) / 2, 2);                           // centred on the room
        Assert.InRange(top, circle.Bottom - circle.Height * 0.12, circle.Bottom + 2);                    // just under (and a little over) its rim
    }

    [Fact]
    public void P1_the_map_draws_a_head_and_a_name_under_each_voted_room_mine_outlined_a_changed_vote_moves_it_and_no_votes_draws_none() => Sta.Run(() =>
    {
        var voted = RogueShots.CoopVoteView((0, 0), (1, 1));
        var rooms = Runs.NextNodes(voted.Me);
        var map = RogueShots.MapWith(voted.Me, voted, 0, competitive: false);
        map.ShowVotes(voted, 0);
        Sta.Layout(map, 1280, 720);

        // two votes, two markers, each under ITS room, with the voter's name
        Assert.Equal(new[] { "Vote_0", "Vote_1" }, Markers(map).Select(Id).OrderBy(i => i, StringComparer.Ordinal));
        AssertUnder(map, rooms[0].Id, Plate(map, 0));
        AssertUnder(map, rooms[1].Id, Plate(map, 1));
        Assert.Contains("RoosterCat", Sta.Said(Plate(map, 0)));
        Assert.Contains("Ben", Sta.Said(Plate(map, 1)));
        static double Line(FrameworkElement plate) => ((Border)plate).BorderThickness.Left;
        if (!ArcanaDuel.Art.NewLook.On) Assert.True(All<FrameworkElement>(Plate(map, 0)).Any(e => e is Canvas { ClipToBounds: true }), "a head is drawn (the wizard figure cut to its hat and face)");
        // my own marker is outlined, the other is not
        if (!ArcanaDuel.Art.NewLook.On) Assert.True(Line(Plate(map, 0)) > Line(Plate(map, 1)), "mine has the thicker outline");
        var other = RogueShots.MapWith(voted.Me, voted, 1, competitive: false);
        other.ShowVotes(voted, 1);
        Sta.Layout(other, 1280, 720);
        if (!ArcanaDuel.Art.NewLook.On) Assert.True(Line(Plate(other, 1)) > Line(Plate(other, 0)), "on Ben's screen his own is outlined");

        // a changed vote (Ben: room 1 -> room 0) leaves ONE marker for Ben, now on the first room, beside the first marker
        var changed = RogueShots.CoopVoteView((0, 0), (1, 1), (1, 0));
        map.ShowVotes(changed, 0);
        Sta.Layout(map, 1280, 720);
        Assert.Equal(new[] { "Vote_0", "Vote_1" }, Markers(map).Select(Id).OrderBy(i => i, StringComparer.Ordinal));
        AssertUnder(map, rooms[0].Id, Plate(map, 0), Plate(map, 1));
        var (p0, p1) = (Box(map, Plate(map, 0)), Box(map, Plate(map, 1)));
        Assert.True(p1.Left >= p0.Right - 0.5 && Math.Abs(p1.Top - p0.Top) < 0.5, "two voters on one room sit side by side on one line");
        var three = RogueShots.CoopVoteView((0, 0), (1, 0), (2, 0));
        map.ShowVotes(three, 0);
        Sta.Layout(map, 1280, 720);
        Assert.True(Box(map, Plate(map, 2)).Top >= p0.Bottom - 0.5, "the third goes on a new line under the first two");

        // CONTROL: no votes, no markers (and a vote cleared by the road being taken leaves none)
        map.ShowVotes(RogueShots.CoopVoteView(), 0);
        Sta.Layout(map, 1280, 720);
        Assert.Empty(Markers(map));
    });

    [Fact]
    public void P1_the_page_that_waits_lists_the_votes_room_by_room_and_without_votes_lists_none() => Sta.Run(() =>
    {
        var voted = RogueShots.CoopVoteView((0, 0), (1, 1), (2, 1));
        var rooms = Runs.NextNodes(voted.Me);
        var page = RogueScreens.CoopWait(voted, 0, "Your vote is in", "Waiting.");
        Sta.Layout(page, 1280, 720);
        if (!ArcanaDuel.Art.NewLook.On) Assert.Contains("The votes", Words(page));
        Assert.Equal(new[] { $"VoteRoom_{rooms[0].Id}", $"VoteRoom_{rooms[1].Id}" }.OrderBy(i => i, StringComparer.Ordinal),
            All<FrameworkElement>(page).Select(Id).Where(i => i.StartsWith("VoteRoom_", StringComparison.Ordinal)).OrderBy(i => i, StringComparer.Ordinal));
        Assert.Equal(new[] { "Vote_1", "Vote_2" }, In(rooms[1].Id));
        Assert.Equal(new[] { "Vote_0" }, In(rooms[0].Id));
        // Who votes for a room stands in it; in the new look in its column, under its picture.
        string[] In(int room)
        {
            var box = All<FrameworkElement>(page).Single(e => Id(e) == $"VoteRoom_{room}");
            if (!ArcanaDuel.Art.NewLook.On) return Markers(box).Select(Id).OrderBy(i => i, StringComparer.Ordinal).ToArray();
            var column = Sta.Box(page, box);
            return Markers(page).Where(v => Sta.Box(page, v) is var b && b.Left >= column.Left && b.Right <= column.Right).Select(Id).OrderBy(i => i, StringComparer.Ordinal).ToArray();
        }

        // CONTROL: a wait with no votes (the run is starting) has no vote list
        var quiet = RogueScreens.CoopWait(RogueShots.CoopVoteView(), 0, "The run begins", "Waiting.");
        Sta.Layout(quiet, 1280, 720);
        Assert.DoesNotContain("The votes", Words(quiet));
        Assert.Empty(Markers(quiet));
    });

    [Fact]
    public void P1_over_a_real_lobby_a_vote_cast_on_one_computer_is_a_marker_on_the_others_map_and_both_windows_follow_a_changed_vote()
    {
        Sta.Run(() =>
        {
            var (host, guest) = Joined();
            try
            {
                Started(1, host, guest);
                var open = Page<RunMapPage>(host).Nodes.Where(n => n.Clickable).Select(n => n.Node).ToArray();
                Assert.True(open.Length >= 2, "two open places to choose between");
                Assert.Empty(Markers(Page<RunMapPage>(guest)));                         // CONTROL: before any vote the guest's map shows none

                Vote(host, open[0].Id);                                                  // the host votes the first room; the guest has not voted yet
                Assert.True(Sta.Pump(() => guest.Content is RunMapPage g && Laid(g) && Markers(g).Length == 1, Wait), "the guest's map shows the host's vote");
                var guestMap = Page<RunMapPage>(guest);
                AssertUnder(guestMap, open[0].Id, Plate(guestMap, 0));
                if (!ArcanaDuel.Art.NewLook.On) Assert.True(((Border)Plate(guestMap, 0)).BorderThickness.Left < 2, "on the guest's screen the host's marker is not the outlined one");
                Assert.True(Sta.Pump(() => host.Content is RogueBoardPage w && Laid(w) && Has(w, "Vote_0"), Wait), "the host's own page lists its vote");
                if (!ArcanaDuel.Art.NewLook.On) Assert.True(((Border)Plate((DependencyObject)host.Content, 0)).BorderThickness.Left >= 2, "the host's own marker is outlined");

                // the host changes its vote (Back, then the other room): the guest sees the marker move, not a second one
                Press(host, "Back");
                Vote(host, open[1].Id);
                Assert.True(Sta.Pump(() => host.Content is RogueBoardPage, Wait));
                Assert.True(Sta.Pump(() =>
                {
                    if (guest.Content is not RunMapPage g || !Laid(g)) return false;
                    var m = Markers(g);
                    if (m.Length != 1) return false;
                    var circle = g.Nodes.First(n => n.Node.Id == open[1].Id).Element;
                    return Box(g, m[0]) is var plate && Box(g, circle) is var room && plate.Left + plate.Width / 2 >= room.Left && plate.Left + plate.Width / 2 <= room.Right;
                }, Wait), "the guest's marker moved to the second room");
                var moved = Page<RunMapPage>(guest);
                AssertUnder(moved, open[1].Id, Plate(moved, 0));

                // the guest votes the same room: both markers are on that room, on both computers, until the road is taken
                Vote(guest, open[1].Id);
                Assert.True(Sta.Pump(() => host.Lobby!.RogueState!.FightingAt?.Id == open[1].Id, Wait), "the road is taken");
            }
            finally { Finish(guest, host); }
        });
    }
}
