using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests.Roguelike;

/// <summary>
/// 0.8.4.3 E9 (net layer): the new roguelike run messages survive a round trip on the wire — one line of JSON out, the same record back, with its own
/// discriminator (so it is not confused with another message). Every test names its control: a reading that would fail if the message lost a field or
/// its type tag. The messages carry ONLY choices (and the host's one authoritative seed/roster/pairing); nothing here decides a run.
/// </summary>
public sealed class RogueNetMessageTests
{
    private static NetMessage Round(NetMessage m)
    {
        var back = NetMessage.Parse(m.ToLine());
        Assert.NotNull(back);
        Assert.Equal(m.GetType(), back!.GetType());     // control: the discriminator kept the exact type
        return back;
    }

    /// <summary>RogueStart carries the host-drawn seed, the sub-mode and the whole roster. CONTROL: the parsed message is a RogueStart (not some other type) and
    /// every field is back, so a dropped seed or a lost player id would fail.</summary>
    [Fact]
    public void RogueStart_RoundTrips()
    {
        var m = new NetMessage.RogueStart(7, 123456, RoguelikeMode.Competitive, new[] { 0, 2, 5, 9 });
        var s = Assert.IsType<NetMessage.RogueStart>(Round(m));
        Assert.Equal(7, s.Run);
        Assert.Equal(123456, s.Seed);
        Assert.Equal(RoguelikeMode.Competitive, s.Mode);
        Assert.Equal(new[] { 0, 2, 5, 9 }, s.Players);

        // control: the co-op sub-mode travels distinctly, not folded to the default
        Assert.Equal(RoguelikeMode.Coop, Assert.IsType<NetMessage.RogueStart>(Round(m with { Mode = RoguelikeMode.Coop })).Mode);
    }

    /// <summary>A per-node choice keeps its kind and its picked id. CONTROL: each kind round-trips as itself (a path pick stays Path, not Reward), so a mangled
    /// enum would fail; and the picked text is byte-for-byte back.</summary>
    [Theory]
    [InlineData(RogueChoiceKind.Path, "42")]
    [InlineData(RogueChoiceKind.Reward, "card.fire-cat")]
    [InlineData(RogueChoiceKind.Bazaar, "gear.hat-3")]
    [InlineData(RogueChoiceKind.Chest, "card.imp")]
    [InlineData(RogueChoiceKind.Deck, "deck.custom-1")]
    [InlineData(RogueChoiceKind.Gear, "gear.robe-7")]
    [InlineData(RogueChoiceKind.Story, "option-b")]
    public void RogueChoice_RoundTrips_EveryKind(RogueChoiceKind kind, string picked)
    {
        var m = new NetMessage.RogueChoice(3, 11, kind, picked);
        var c = Assert.IsType<NetMessage.RogueChoice>(Round(m));
        Assert.Equal((3, 11, kind, picked), (c.Run, c.NodeId, c.Kind, c.Picked));
    }

    /// <summary>The co-op path vote and the two competitive boon messages round-trip with their ids and rounds. CONTROL: the boon-vote keeps BOTH the recipient and
    /// the boon id (so a one-field loss would collapse them), and each is parsed as its own type.</summary>
    [Fact]
    public void Votes_And_Boons_RoundTrip()
    {
        var path = Assert.IsType<NetMessage.RoguePathVote>(Round(new NetMessage.RoguePathVote(3, 17)));
        Assert.Equal((3, 17), (path.Run, path.NodeId));

        var pick = Assert.IsType<NetMessage.RogueBoonPick>(Round(new NetMessage.RogueBoonPick(3, 2, "G5")));
        Assert.Equal((3, 2, "G5"), (pick.Run, pick.Round, pick.BoonId));

        var vote = Assert.IsType<NetMessage.RogueBoonVote>(Round(new NetMessage.RogueBoonVote(3, 2, 9, "B4")));
        Assert.Equal((3, 2, 9, "B4"), (vote.Run, vote.Round, vote.Recipient, vote.BoonId));
    }

    /// <summary>The authoritative pairing round-trips its duels and the odd one out. CONTROL: the pairs keep their order and both ids, and a null odd-one-out stays
    /// null while a set one survives — so a dropped pair or a lost odd-one-out would fail.</summary>
    [Fact]
    public void RoguePairing_RoundTrips()
    {
        var m = new NetMessage.RoguePairing(3, 1, new[] { new RoguePair(0, 5), new RoguePair(2, 9) }, OddOneOut: 7);
        var p = Assert.IsType<NetMessage.RoguePairing>(Round(m));
        Assert.Equal((3, 1, 7), (p.Run, p.Round, p.OddOneOut));
        Assert.Equal(new[] { (0, 5), (2, 9) }, p.Duels.Select(d => (d.A, d.B)));

        var even = Assert.IsType<NetMessage.RoguePairing>(Round(m with { OddOneOut = null }));    // control: no odd one out stays null
        Assert.Null(even.OddOneOut);
    }
}
