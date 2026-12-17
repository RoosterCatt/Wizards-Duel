using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.Play.Tests;

/// <summary>The draft rules of a lobby are the SAME rules when what is in them is the same, whichever copy of the list holds it. A guest gets a new lobby
/// state, with a new list of kinds, every time the host says anything, and its draft is kept only while the rules it was made for equal the lobby's.</summary>
public sealed class DraftRulesEqualityTests
{
    private static PackKind[] Kinds() => new[] { new PackKind(PackTheme.School, "fire", 50), new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Basic) };

    [Fact]
    public void Draft_rules_with_the_same_content_are_equal_though_their_lists_are_two_lists()
    {
        var a = new DraftRules(6, 20, Kinds(), 1234) { PlayersPick = true };
        var b = new DraftRules(6, 20, Kinds(), 1234) { PlayersPick = true };
        Assert.NotSame(a.Kinds, b.Kinds);
        Assert.True(a == b);
        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());

        // The controls: every part of the rules still tells two of them apart.
        Assert.NotEqual(a, a with { Packs = 7 });
        Assert.NotEqual(a, a with { Minutes = 30 });
        Assert.NotEqual(a, a with { Seed = 1235 });
        Assert.NotEqual(a, a with { PlayersPick = false });
        Assert.NotEqual(a, a with { Kinds = Kinds().Take(2).ToArray() });                                   // fewer kinds
        Assert.NotEqual(a, a with { Kinds = Kinds().Reverse().ToArray() });                                  // the same kinds in another order
        Assert.NotEqual(a, a with { Kinds = new[] { new PackKind(PackTheme.School, "fire", 60), new PackKind(PackTheme.Fusion), new PackKind(PackTheme.Basic) } });
        Assert.False(a.Equals(null));
    }

    [Fact]
    public void The_draft_rules_a_guest_reads_from_the_host_equal_the_rules_the_host_holds()
    {
        // As on the wire: the host's lobby state goes out as a line, and the guest parses a NEW state out of it, every time.
        var rules = new TournamentRules { Draft = new DraftRules(6, 20, Kinds(), 1234) { PlayersPick = true } };
        var state = new LobbyState(DuelFormat.PvPAlternating, 1, Difficulty.Easy, Array.Empty<LobbyPerson>()) { Tournament = rules };
        var first = Assert.IsType<NetMessage.LobbyIs>(NetMessage.Parse(new NetMessage.LobbyIs(state).ToLine())).Lobby;
        var second = Assert.IsType<NetMessage.LobbyIs>(NetMessage.Parse(new NetMessage.LobbyIs(state).ToLine())).Lobby;

        Assert.NotSame(first.Tournament!.Draft!.Kinds, second.Tournament!.Draft!.Kinds);                   // a new list every time
        Assert.Equal(rules.Draft, first.Tournament.Draft);                                                  // but the same rules
        Assert.Equal(first.Tournament.Draft, second.Tournament.Draft);
        Assert.Equal(rules, first.Tournament);                                                              // and so the same tournament rules

        // The control: a host that changes the draft is told apart.
        var other = rules with { Draft = rules.Draft with { Seed = 99 } };
        Assert.NotEqual(other.Draft, first.Tournament.Draft);
        Assert.NotEqual(other, first.Tournament);
    }
}
