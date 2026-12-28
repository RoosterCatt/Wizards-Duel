using ArcanaDuel.Content;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>
/// [P1, 0.8.4.4] The co-op vote shows who voted for which room in the OpenGL toolkit (the twin of the WPF <c>CoopVoteMarkersScreenTests</c>): a small wizard head and the name under the room on
/// the map, and the same list on the page that waits once my vote is in; then two real routers over a real lobby. Each test names its control.
/// </summary>
public sealed partial class RogueMultiplayerGlTests
{
    /// <summary>Where the markers of a room stand on the map: centred under the circle of the room, over its rim by a few pixels (in the gap before the next row).</summary>
    private static void AssertUnder(RunMapPage map, int nodeId, params VoteMarker[] markers)
    {
        var circle = map.NodeRect(nodeId);
        var boxes = markers.Select(HoverTip.OnScreen).ToArray();
        double left = boxes.Min(b => b.Left), right = boxes.Max(b => b.Right), top = boxes.Min(b => b.Top);
        Assert.Equal((circle.Left + circle.Right) / 2, (left + right) / 2, 2);
        Assert.InRange(top, circle.Bottom - circle.Height * 0.12, circle.Bottom + 2);
    }

    [Fact]
    public void P1_the_map_draws_a_head_and_a_name_under_each_voted_room_mine_outlined_a_changed_vote_moves_it_and_no_votes_draws_none()
    {
        var voted = RogueShots.CoopVoteView((0, 0), (1, 1));
        var rooms = Runs.NextNodes(voted.Me);
        var map = RogueShots.MapWith(voted.Me, voted, 0, competitive: false);
        map.ShowVotes(voted, 0);
        Mount(map);

        Assert.Equal(new[] { 0, 1 }, map.Votes.Select(m => m.Voter.Id).OrderBy(i => i));
        var (first, second) = (map.Votes.Single(m => m.Voter.Id == 0), map.Votes.Single(m => m.Voter.Id == 1));
        AssertUnder(map, rooms[0].Id, first);
        AssertUnder(map, rooms[1].Id, second);
        Assert.Contains("RoosterCat", Words(first));
        Assert.Contains("Ben", Words(second));
        Assert.NotEmpty(All<WizardFigure>(first));                                              // a head is drawn: the wizard figure cut to its hat and face
        Assert.All(All<WizardFigure>(first), f => Assert.Equal("fire", f.School));
        Assert.All(All<WizardFigure>(second), f => Assert.Equal("storm", f.School));
        Assert.NotEmpty(All<HeadCrop>(first));
        Assert.True(first.Mine && !second.Mine);
        Assert.True(first.BorderThickness.Left > second.BorderThickness.Left, "mine has the thicker outline");
        var other = RogueShots.MapWith(voted.Me, voted, 1, competitive: false);
        other.ShowVotes(voted, 1);
        Mount(other);
        Assert.True(other.Votes.Single(m => m.Voter.Id == 1).Mine && !other.Votes.Single(m => m.Voter.Id == 0).Mine, "on Ben's screen his own is the outlined one");

        // a changed vote (Ben: room 1 -> room 0) leaves ONE marker for Ben, now beside the first on the first room
        var changed = RogueShots.CoopVoteView((0, 0), (1, 1), (1, 0));
        map.ShowVotes(changed, 0);
        Mount(map);
        Assert.Equal(new[] { 0, 1 }, map.Votes.Select(m => m.Voter.Id).OrderBy(i => i));
        var (p0, p1) = (HoverTip.OnScreen(map.Votes.Single(m => m.Voter.Id == 0)), HoverTip.OnScreen(map.Votes.Single(m => m.Voter.Id == 1)));
        Assert.True(p1.Left >= p0.Right - 0.5 && Math.Abs(p1.Top - p0.Top) < 0.5, "two voters on one room sit side by side on one line");
        AssertUnder(map, rooms[0].Id, map.Votes.Single(m => m.Voter.Id == 0), map.Votes.Single(m => m.Voter.Id == 1));
        var three = RogueShots.CoopVoteView((0, 0), (1, 0), (2, 0));
        map.ShowVotes(three, 0);
        Mount(map);
        Assert.True(HoverTip.OnScreen(map.Votes.Single(m => m.Voter.Id == 2)).Top >= p0.Bottom - 0.5, "the third goes on a new line under the first two");

        // CONTROL: no votes, no markers
        map.ShowVotes(RogueShots.CoopVoteView(), 0);
        Mount(map);
        Assert.Empty(map.Votes);
    }

    [Fact]
    public void P1_the_page_that_waits_lists_the_votes_room_by_room_and_without_votes_lists_none()
    {
        var voted = RogueShots.CoopVoteView((0, 0), (1, 1), (2, 1));
        var rooms = Runs.NextNodes(voted.Me);
        var page = RogueScreens.CoopWait(voted, 0, "Your vote is in", "Waiting.");
        Mount(page);
        if (Seen.New)
        {
            Assert.Equal(new[] { $"VoteRoom_{rooms[0].Id}", $"VoteRoom_{rooms[1].Id}" }.Order(StringComparer.Ordinal), Seen.Ids(page, "VoteRoom_").Order(StringComparer.Ordinal));
            Rect At(string id) => HoverTip.OnScreen(Seen.The(page, id));
            Assert.All(new[] { (0, 0), (1, 1), (2, 1) }, v => Assert.True(At($"Vote_{v.Item1}").Left >= At($"VoteRoom_{rooms[v.Item2].Id}").Left && At($"Vote_{v.Item1}").Right <= At($"VoteRoom_{rooms[v.Item2].Id}").Right, $"{v} under its room"));
            Assert.Equal(new[] { true, false, false }, new[] { 0, 1, 2 }.Select(i => Seen.StandsOut(page, $"Vote_{i}")));
            var none = RogueScreens.CoopWait(RogueShots.CoopVoteView(), 0, "The run begins", "Waiting.");
            Mount(none);
            Assert.Empty(Seen.Ids(none, "Vote"));
            return;
        }
        Assert.Contains("The votes", Words(page));
        Assert.Equal(new[] { rooms[0].Id, rooms[1].Id }.OrderBy(i => i), All<VoteRoom>(page).Select(r => r.NodeId).OrderBy(i => i));
        Assert.Equal(new[] { 1, 2 }, All<VoteMarker>(All<VoteRoom>(page).Single(r => r.NodeId == rooms[1].Id)).Select(m => m.Voter.Id).OrderBy(i => i));
        Assert.Equal(new[] { 0 }, All<VoteMarker>(All<VoteRoom>(page).Single(r => r.NodeId == rooms[0].Id)).Select(m => m.Voter.Id));
        Assert.True(All<VoteMarker>(page).Single(m => m.Voter.Id == 0).Mine);

        // CONTROL: a wait with no votes (the run is starting) has no vote list
        var quiet = RogueScreens.CoopWait(RogueShots.CoopVoteView(), 0, "The run begins", "Waiting.");
        Mount(quiet);
        Assert.DoesNotContain("The votes", Words(quiet));
        Assert.Empty(All<VoteMarker>(quiet));
    }

    [Fact]
    public void P1_over_a_real_lobby_a_vote_cast_on_one_computer_is_a_marker_on_the_others_map_and_follows_a_changed_vote()
    {
        var (host, guest) = OnTheRoguelikePage(RoguelikeMode.Coop);
        Pump(() => false, 0.3, host, guest);
        ClickButton(host, "Start the run");
        TakeStartPacks(host, guest);
        Assert.True(Pump(() => host.CurrentRoute == AppRouter.Route.RunMap && guest.CurrentRoute == AppRouter.Route.RunMap, host, guest));
        var open = Assert.IsType<RunMapPage>(host.Current).Nodes.Where(n => n.Clickable).Select(n => n.Node.Id).ToArray();
        Assert.True(open.Length >= 2);
        Assert.Empty(Assert.IsType<RunMapPage>(guest.Current).Votes);                                  // CONTROL: before any vote the guest's map shows none

        Assert.IsType<RunMapPage>(host.Current).Nodes.First(n => n.Node.Id == open[0]).Element.Tap();  // the host votes the first room; the guest has not voted yet
        Assert.True(Pump(() => guest.Current is RunMapPage { Votes.Count: 1 }, host, guest), "the guest's map shows the host's vote");
        var seen = Assert.IsType<RunMapPage>(guest.Current);
        AssertUnder(seen, open[0], seen.Votes[0]);
        Assert.Equal(0, seen.Votes[0].Voter.Id);
        Assert.False(seen.Votes[0].Mine);                                                              // on the guest's screen the host's marker is not the outlined one
        Assert.True(Pump(() => host.Current is RogueBoardPage { Title: "Your vote is in" }, host, guest));
        Assert.True(Pump(() => (Seen.New ? Seen.Part(host.Current, "Vote_0") is not null && Seen.StandsOut(host.Current, "Vote_0") : All<VoteMarker>(host.Current).Count(m => m.Mine && m.Voter.Id == 0) == 1), host, guest), "the host's own page lists its vote, outlined");

        // the host goes Back and changes its vote: the guest sees the marker move, not a second one
        var wait = (RogueBoardPage)host.Current;
        ClickElement(host, wait.Buttons[Key("VoteBack")]);
        Assert.IsType<RunMapPage>(host.Current).Nodes.First(n => n.Node.Id == open[1]).Element.Tap();
        Assert.True(Pump(() => guest.Current is RunMapPage { Votes.Count: 1 } g && g.Votes[0].Voter.Id == 0 && Math.Abs(Seen.Middle(g.Votes[0]).X - (g.NodeRect(open[1]).Left + g.NodeRect(open[1]).Right) / 2) < 1, host, guest), "the guest's marker moved to the second room");
        var moved = Assert.IsType<RunMapPage>(guest.Current);
        AssertUnder(moved, open[1], moved.Votes[0]);
    }
}
