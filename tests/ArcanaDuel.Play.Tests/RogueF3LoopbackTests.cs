using System.Diagnostics;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>
/// [F3] Two-computer determinism over REAL loopback sockets for the new per-player bazaar/deck actions (buy-gear G2, sell G6, deck-edit G7, combine G8): the host (player 0) performs the action, it is
/// relayed, and it lands IDENTICALLY on every computer's copy of player 0's run while never touching player 1 (the attribution control). The party is walked in lockstep with host-judged synthetic fight
/// results (<see cref="Lobby.RogueDone"/> of a built result, as the fight tests do) so a deep node (a gear-stocking bazaar) is reached without replaying whole duels. Each test names its control.
/// </summary>
[Collection(Alone.Name)]
public sealed partial class RogueF3LoopbackTests : IDisposable
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private readonly List<IDisposable> _open = new();
    public void Dispose() { foreach (var o in Enumerable.Reverse(_open)) o.Dispose(); }

    private HostLobby Host()
    {
        var lobby = HostLobby.Open(Pack, "Hosty", new DuelChoices { Format = DuelFormat.PvPAlternating, SideSize = 2, PlayerSchool = "fire" }, out string? why, port: 0);
        Assert.True(lobby is not null, why);
        _open.Add(lobby);
        return lobby!;
    }

    private async Task<GuestLobby> Guest(HostLobby host, string name, string school)
    {
        var (lobby, why) = await GuestLobby.Join(Pack, $"127.0.0.1:{host.Port}", name, school);
        Assert.True(lobby is not null, why);
        _open.Add(lobby!);
        return lobby!;
    }

    private static async Task Until(Func<bool> done, string what, double seconds = 30)
    {
        var sw = Stopwatch.StartNew();
        while (!done()) { Assert.True(sw.Elapsed.TotalSeconds < seconds, $"This did not happen: {what}"); await Task.Delay(5); }
    }

    private static List<LobbyEvent> Drain(Lobby lobby) { var l = new List<LobbyEvent>(); while (lobby.TryTake() is { } e) l.Add(e); return l; }

    private static async Task Seated(Lobby lobby)
    {
        bool seen = false;
        await Until(() => seen |= Drain(lobby).OfType<LobbyEvent.RogueFightStarting>().Any(), "the co-op fight is seated");
    }

    /// <summary>A host-judged party WIN with no duel played (an empty end state → every party seat survives), exactly as RogueCoopFightTests drives the loss/win mapping.</summary>
    private static DuelStep.DuelOver Win()
    {
        var empty = new DuelView(0, 0, DuelFormat.PvE, Array.Empty<Seat>(), null, Array.Empty<WizardView>(), Array.Empty<CardView>(), 0, 0);
        return new DuelStep.DuelOver(Winner: 0, Rounds: 1, Fled: false) { Before = empty, After = empty };
    }

    private async Task<(HostLobby Host, GuestLobby Ben)> StartRun(int seed)
    {
        var host = Host();
        var ben = await Guest(host, "Ben", "ice");
        host.GoTo(LobbyStep.Roguelike);
        host.SetRoguelike(RoguelikeMode.Coop);
        await Until(() => ben.State.Roguelike == RoguelikeMode.Coop, "Ben sees co-op");
        Assert.Null(host.StartRoguelike(null, seed: seed));
        await Until(() => host.RogueState is not null && ben.RogueState is not null, "both build a run session");
        return (host, ben);
    }

    /// <summary>Walks BOTH computers in lockstep (voting the same node each row, preferring a non-fight node; winning every fight with a host-judged synthetic result) until the host is AT a non-fight node
    /// satisfying <paramref name="ok"/>, with the guest also there. Deterministic: the shared seed drives the map and both vote the same node.</summary>
    private async Task WalkTo(HostLobby host, GuestLobby ben, Func<RogueSession, bool> ok, string what)
    {
        for (int step = 0; step < 48; step++)
        {
            var r = host.RogueState!;
            switch (r.Phase)
            {
                case RoguePhase.AtNode:
                    if (ok(r)) { await Until(() => ben.RogueState!.Phase == RoguePhase.AtNode, "the guest reaches the node too"); return; }
                    host.LeaveNode(); ben.LeaveNode();
                    await Until(() => host.RogueState!.Phase != RoguePhase.AtNode && ben.RogueState!.Phase != RoguePhase.AtNode, "both leave the node");
                    break;
                case RoguePhase.BeforeFight:
                    await PastThePage.Fight(host, ben);
                    await Until(() => host.RogueState!.Phase == RoguePhase.Fighting && ben.RogueState!.Phase == RoguePhase.Fighting, "both pass the page before the fight");
                    break;
                case RoguePhase.Fighting:
                    await Seated(host); await Seated(ben);
                    host.RogueDone(Win()); ben.RogueDone(Win());
                    await Until(() => host.RogueState!.Phase != RoguePhase.Fighting && ben.RogueState!.Phase != RoguePhase.Fighting
                                      && host.State.People.All(p => !p.InDuel), "both apply the won fight");
                    break;
                case RoguePhase.Choosing:
                    var nodes = r.LegalNodes();
                    var pick = nodes.FirstOrDefault(n => !Runs.LeadsToFight(r.RunOf(0), n)) ?? nodes[0];
                    host.VotePath(pick.Id); ben.VotePath(pick.Id);
                    await Until(() => host.RogueState!.Phase != RoguePhase.Choosing && ben.RogueState!.Phase != RoguePhase.Choosing, "both move to the voted node");
                    break;
                default:
                    throw new InvalidOperationException($"the run ended before reaching {what}");
            }
        }
        throw new InvalidOperationException($"did not reach {what} in the walk");
    }

    private static int Coll(Lobby l, int player, string id) => l.RogueState!.RunOf(player).Collection.GetValueOrDefault(id);
    private static bool InBag(Lobby l, int player, string id) => l.RogueState!.RunOf(player).GearBag.Contains(id);

    // ---- 0.8.4.4, task 6.1: the gear found, on each computer for its own player ----

    [Fact]
    public async Task Gear_bought_in_a_party_is_found_by_its_buyer_only_even_when_it_was_sold_again()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wd-found-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (host, ben) = await StartRun(7);
            await WalkTo(host, ben, r => r.ViewFor(0).NodeKind == EventKind.Bazaar && r.ViewFor(0).Shop!.Gear.Count > 0 && r.ViewFor(1).Shop!.Gear.Count > 0, "a bazaar with gear for both");
            foreach (var lobby in new Lobby[] { host, ben })
            {
                lobby.RogueState!.GiveGoldForTest(0, 100000);
                lobby.RogueState!.GiveGoldForTest(1, 100000);
            }
            string mine = host.RogueState!.ViewFor(0).Shop!.Gear[0];
            string his = ben.RogueState!.ViewFor(1).Shop!.Gear.First(g => g != mine);
            // Each buys one piece and sells it again: no piece is left in either run, on either computer.
            host.PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarBuyGear + mine);
            host.PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + mine);
            ben.PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarBuyGear + his);
            ben.PickReward(RogueChoiceKind.Bazaar, RogueSession.BazaarSellGear + his);
            await Until(() => new Lobby[] { host, ben }.All(l => l.RogueState!.RunOf(0).GearFound.Contains(mine) && l.RogueState!.RunOf(1).GearFound.Contains(his)
                && !InBag(l, 0, mine) && !InBag(l, 1, his)), "both deals are on both computers");

            var (hosts, bens) = (new PlayerStore(Path.Combine(folder, "host")), new PlayerStore(Path.Combine(folder, "ben")));
            var me = host.RecordLocalRunBadges(hosts, hosts.SignIn("Hosty", out _)!, Pack);
            var him = ben.RecordLocalRunBadges(bens, bens.SignIn("Ben", out _)!, Pack);
            Assert.Equal(new[] { mine }, me.GearFound);
            Assert.Equal(new[] { his }, him.GearFound);
            Assert.Equal(new[] { mine }, hosts.Find("Hosty")!.GearFound);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    [Fact]
    public async Task Gear_of_a_competitive_run_is_found_by_its_own_player()
    {
        string folder = Path.Combine(Path.GetTempPath(), "wd-found-" + Guid.NewGuid().ToString("N"));
        try
        {
            var host = Host();
            var ben = await Guest(host, "Ben", "ice");
            host.GoTo(LobbyStep.Roguelike);
            host.SetRoguelike(RoguelikeMode.Competitive);
            await Until(() => ben.State.Roguelike == RoguelikeMode.Competitive, "Ben sees competitive");
            Assert.Null(host.StartRoguelike(null, seed: 7));
            await Until(() => host.ContestState is not null && ben.ContestState is not null, "both build the contest");
            host.ReportProgress(-1, new PlayerScore(), RunGear.Take(host.ContestState!.RunOf(0), "gear.mine"));
            await Until(() => ben.ContestState!.RunOf(0).GearFound.Contains("gear.mine"), "the report reached Ben");
            var (hosts, bens) = (new PlayerStore(Path.Combine(folder, "host")), new PlayerStore(Path.Combine(folder, "ben")));
            Assert.Equal(new[] { "gear.mine" }, host.RecordLocalRunBadges(hosts, hosts.SignIn("Hosty", out _)!, Pack).GearFound);
            Assert.Empty(ben.RecordLocalRunBadges(bens, bens.SignIn("Ben", out _)!, Pack).GearFound);
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    }

    // ---- G7: deck edit lands on every computer ----

    [Fact]
    public async Task G7_DeckEdit_LandsOnEveryComputer()
    {
        var (host, ben) = await StartRun(7);
        // Win row 1 → Choosing (the deck editor is a backpack action, available between nodes).
        int row1 = host.RogueState!.LegalNodes()[0].Id;
        host.VotePath(row1); ben.VotePath(row1);
        await Until(() => host.RogueState!.FightingAt?.Id == row1 && ben.RogueState!.FightingAt?.Id == row1, "both fight row 1");
        await Seated(host); await Seated(ben);
        host.RogueDone(Win()); ben.RogueDone(Win());
        await Until(() => host.RogueState!.Phase == RoguePhase.Choosing && ben.RogueState!.Phase == RoguePhase.Choosing, "both back to choosing");

        var deck = host.RogueState!.RunOf(0).Deck!;
        var edited = deck with { Cards = deck.Cards.Skip(1).ToArray() };    // a legal fire deck (one card fewer)
        int benDeck0 = ben.RogueState!.RunOf(0).Deck!.Cards.Count;
        int p1Before = host.RogueState!.RunOf(ben.MyId).Deck!.Cards.Count;

        host.EditDeck(edited);
        await Until(() => host.RogueState!.RunOf(0).Deck!.Cards.Count == edited.Cards.Count
                          && ben.RogueState!.RunOf(0).Deck!.Cards.Count == edited.Cards.Count, "the deck edit is on both computers for player 0");
        // CONTROL: it changed player 0 (fewer cards than before) and left player 1's deck alone on both computers.
        Assert.NotEqual(benDeck0, edited.Cards.Count);
        Assert.Equal(p1Before, host.RogueState!.RunOf(ben.MyId).Deck!.Cards.Count);
        Assert.Equal(p1Before, ben.RogueState!.RunOf(ben.MyId).Deck!.Cards.Count);
    }

    // ---- G6: sell a spell at a bazaar, on every computer ----

    [Fact]
    public async Task G6_SellSpell_AtBazaar_LandsOnEveryComputer()
    {
        var (host, ben) = await StartRun(8);
        await WalkTo(host, ben, r => r.ViewFor(0).NodeKind == EventKind.Bazaar, "a bazaar");

        var inDeck = host.RogueState!.RunOf(0).Deck is { } d
            ? d.Cards.Select(c => c.SpellId).Concat(d.SideCards.Select(c => c.SpellId)).ToHashSet() : new HashSet<string>();
        var spell = Pack.Spells.First(sp => sp.Level is not null && sp.SchoolId == "fire" && sp.VersionOf is null && !inDeck.Contains(sp.Id));
        host.RogueState!.GiveCardsForTest(0, spell.Id, 1);
        ben.RogueState!.GiveCardsForTest(0, spell.Id, 1);                   // the same free copy on both, so the sell is accepted identically
        int owned = Coll(host, 0, spell.Id);

        host.SellSpell(spell.Id, SellTab.Collection);
        await Until(() => Coll(host, 0, spell.Id) == owned - 1 && Coll(ben, 0, spell.Id) == owned - 1, "the sale lands on both computers for player 0");
        // CONTROL: player 1 (the guest) never owned it, so its collection is untouched on both computers.
        Assert.Equal(0, Coll(host, ben.MyId, spell.Id));
        Assert.Equal(0, Coll(ben, ben.MyId, spell.Id));
    }

    // ---- G8: combine three copies into a version, at a campfire, on every computer ----

    [Fact]
    public async Task G8_Combine_AtCampfire_LandsOnEveryComputer()
    {
        var (host, ben) = await StartRun(19);
        await WalkTo(host, ben, r => r.ViewFor(0).NodeKind == EventKind.Campfire, "a campfire");

        const string baseId = "fire.cinder-strike", upgrade = "fire.cinder-strike.b";
        host.RogueState!.GiveCardsForTest(0, baseId, 3);
        ben.RogueState!.GiveCardsForTest(0, baseId, 3);
        int baseOwned = Coll(host, 0, baseId), upOwned = Coll(host, 0, upgrade);

        host.Combine(upgrade, CardDestination.Collection);
        await Until(() => Coll(host, 0, baseId) == baseOwned - 3 && Coll(ben, 0, baseId) == baseOwned - 3
                          && Coll(host, 0, upgrade) == upOwned + 1 && Coll(ben, 0, upgrade) == upOwned + 1, "the combine lands on both computers for player 0");
        // CONTROL: player 1 is untouched (it got no copies, so no combine happened for it).
        Assert.Equal(0, Coll(host, ben.MyId, upgrade));
        Assert.Equal(0, Coll(ben, ben.MyId, upgrade));
    }

    // ---- G2: buy a gear piece at a (deep) gear-stocking bazaar, on every computer ----

    [Fact]
    public async Task G2_BuyGear_AtBazaar_LandsOnEveryComputer()
    {
        var (host, ben) = await StartRun(1);
        await WalkTo(host, ben, r => r.ViewFor(0).NodeKind == EventKind.Bazaar && r.ViewFor(0).Shop!.Gear.Count > 0, "a bazaar stocking gear");

        var gearId = host.RogueState!.ViewFor(0).Shop!.Gear[0];
        host.RogueState!.GiveGoldForTest(0, 1_000_000);
        ben.RogueState!.GiveGoldForTest(0, 1_000_000);

        host.BuyGear(gearId);
        await Until(() => InBag(host, 0, gearId) && InBag(ben, 0, gearId), "the gear buy lands on both computers for player 0");
        // CONTROL: the piece went to player 0 only — never onto player 1 on either computer.
        Assert.False(InBag(host, ben.MyId, gearId));
        Assert.False(InBag(ben, ben.MyId, gearId));
    }
}
