using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>The vote at the start of a duel with others (user 2026-12-23): when the screens show it at different speeds, everybody picks one for all. Most picks win after about 20 seconds, a tie goes to the host's pick.</summary>
public sealed class SpeedTableTests
{
    private readonly HashSet<int> _in = new() { 0, 1, 2 };
    private readonly List<(int To, NetMessage Message)> _sent = new();
    private readonly List<(TimeSpan After, Action Work)> _later = new();
    private readonly SpeedTable _table;

    public SpeedTableTests() => _table = new SpeedTable(5, () => _in, id => $"P{id}", (to, m) => _sent.Add((to, m)), (after, work) => _later.Add((after, work)));

    private void Show(params PlaySpeed[] speeds) { for (int i = 0; i < speeds.Length; i++) _table.Shows(i, speeds[i]); }
    private void Over(TimeSpan time) { foreach (var (_, work) in _later.Where(l => l.After == time).ToArray()) work(); }
    private PlaySpeed?[] Settled => _sent.Select(s => s.Message).OfType<NetMessage.SpeedSettled>().Select(s => s.Applied).ToArray();
    private NetMessage.SpeedsDiffer Asked => _sent.Select(s => s.Message).OfType<NetMessage.SpeedsDiffer>().Last();

    [Fact]
    public void Everybody_at_the_same_speed_is_asked_nothing()
    {
        Show(PlaySpeed.Fast, PlaySpeed.Fast, PlaySpeed.Fast);
        Over(SpeedTable.TellTime);
        Assert.Empty(_sent);
        Assert.Equal(PlaySpeed.Fast, _table.Agreed);
    }

    [Fact]
    public void Different_speeds_ask_everybody_once_all_are_there_and_most_picks_win()
    {
        Show(PlaySpeed.Fast, PlaySpeed.Instant);
        Assert.Empty(_sent);                                    // the third has not said it yet
        _table.Shows(2, PlaySpeed.Fast);
        Assert.Equal(new[] { 0, 1, 2 }, _sent.Select(s => s.To));
        Assert.Equal(new[] { new SpeedOf("P0", PlaySpeed.Fast, null), new SpeedOf("P1", PlaySpeed.Instant, null), new SpeedOf("P2", PlaySpeed.Fast, null) }, Asked.People);
        Assert.Equal(20, Asked.Seconds);

        _table.Picks(1, PlaySpeed.Fast);
        _table.Picks(1, PlaySpeed.Normal);                      // changed their mind
        Assert.Equal(new SpeedOf("P1", PlaySpeed.Instant, PlaySpeed.Normal), Asked.People[1]);      // the others see it
        _table.Picks(0, PlaySpeed.Fast);
        Assert.Empty(Settled);
        _table.Picks(2, PlaySpeed.Normal);
        Assert.Equal(new PlaySpeed?[] { PlaySpeed.Normal, PlaySpeed.Normal, PlaySpeed.Normal }, Settled);
        Over(SpeedTable.PickTime);
        Assert.Equal(3, Settled.Length);                        // the clock of a settled vote does nothing
    }

    [Fact]
    public void When_the_time_is_over_the_picks_there_are_count_and_without_any_what_everybody_shows()
    {
        Show(PlaySpeed.Fast, PlaySpeed.Instant, PlaySpeed.Instant);
        _table.Picks(2, PlaySpeed.Normal);
        Over(SpeedTable.PickTime);
        Assert.Equal(PlaySpeed.Normal, Settled[0]);

        var sent = new List<NetMessage>();
        var later = new List<Action>();
        var silent = new SpeedTable(6, () => _in, _ => "P", (_, m) => sent.Add(m), (_, work) => later.Add(work));
        silent.Shows(0, PlaySpeed.Fast); silent.Shows(1, PlaySpeed.Instant); silent.Shows(2, PlaySpeed.Instant);
        later.Last()();
        Assert.Equal(PlaySpeed.Instant, sent.OfType<NetMessage.SpeedSettled>().First().Applied);
    }

    [Theory]
    [InlineData(new[] { PlaySpeed.Fast, PlaySpeed.Instant }, PlaySpeed.Instant, PlaySpeed.Instant)]       // a tie: the host's pick
    [InlineData(new[] { PlaySpeed.Fast, PlaySpeed.Instant }, PlaySpeed.Fast, PlaySpeed.Fast)]
    [InlineData(new[] { PlaySpeed.Fast, PlaySpeed.Fast, PlaySpeed.Instant }, PlaySpeed.Instant, PlaySpeed.Fast)]      // no tie: the host is one of many
    [InlineData(new[] { PlaySpeed.Fast, PlaySpeed.Instant }, null, PlaySpeed.Fast)]                       // the host is not in this duel: the slower one
    [InlineData(new[] { PlaySpeed.Fast, PlaySpeed.Fast, PlaySpeed.Instant, PlaySpeed.Instant, PlaySpeed.Normal }, PlaySpeed.Normal, PlaySpeed.Fast)]
    public void A_tie_goes_to_the_hosts_pick(PlaySpeed[] picks, PlaySpeed? hosts, PlaySpeed wins) => Assert.Equal(wins, SpeedTable.Winner(picks, hosts));

    [Fact]
    public void Nobody_waits_for_who_has_left_or_never_came()
    {
        Show(PlaySpeed.Fast, PlaySpeed.Instant);                // the third never shows it
        Over(SpeedTable.TellTime);
        Assert.Equal(2, _sent.Count);
        _table.Picks(0, PlaySpeed.Instant);
        _in.Remove(1);
        _table.Look();
        Assert.Equal(PlaySpeed.Instant, _table.Agreed);

        _sent.Clear();
        _in.Add(1);
        _table.Shows(1, PlaySpeed.Normal);                      // back in the duel: straight to what the others agreed on
        Assert.Equal((1, PlaySpeed.Instant), (_sent.Single().To, Settled.Single()));
    }

    [Fact]
    public void A_proposal_can_not_come_between_and_changes_what_who_comes_back_gets()
    {
        Show(PlaySpeed.Fast, PlaySpeed.Instant, PlaySpeed.Fast);
        _sent.Clear();
        _table.Wishes(0, PlaySpeed.Normal);
        Assert.Empty(_sent);
        Over(SpeedTable.PickTime);
        _table.Wishes(0, PlaySpeed.Normal);
        _table.Says(1, true); _table.Says(2, true);
        Assert.Equal(PlaySpeed.Normal, _table.Agreed);
    }

    [Fact]
    public void Nonsense_and_strangers_are_not_heard()
    {
        _table.Shows(9, PlaySpeed.Instant);
        _table.Shows(0, (PlaySpeed)77);
        Assert.Empty(_later);
        Show(PlaySpeed.Fast, PlaySpeed.Instant, PlaySpeed.Fast);
        _sent.Clear();
        _table.Picks(9, PlaySpeed.Normal);
        _table.Picks(0, (PlaySpeed)77);
        Assert.Empty(_sent);
        var people = new[] { new SpeedOf("Ben", PlaySpeed.Fast, null) };
        Assert.NotNull(SpeedTable.Heard(new NetMessage.SpeedsDiffer(1, people, 20)));
        Assert.Null(SpeedTable.Heard(new NetMessage.SpeedsDiffer(1, new[] { new SpeedOf("Ben", (PlaySpeed)9, null) }, 20)));
        Assert.Null(SpeedTable.Heard(new NetMessage.SpeedsDiffer(1, null!, 20)));
        Assert.Null(SpeedTable.Heard(new NetMessage.SpeedSettled(1, (PlaySpeed)9)));
    }
}
