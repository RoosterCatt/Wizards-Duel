using ArcanaDuel.Content;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Play.Tests;

/// <summary>[task 7.9] The rooms of a co-op run as in a solo run: the page before a fight, the choices that must be made, the prize of a dungeon; and that nobody who is away holds up the others.</summary>
public sealed partial class RogueCoopFleeTests
{
    /// <summary>A run whose first rooms are question marks; the one <see cref="Vote"/> goes to became this. (All of them alike took minutes to find.)</summary>
    private static Run Question(string school, MysteryKind kind, EventKind? became = null)
    {
        for (int seed = 4711; ; seed++)
        {
            var run = Runs.New(seed, school, 1, Pack);
            int row = run.Map.Nodes.Min(n => n.Row);
            run = run with { Health = 200, Map = run.Map with { Nodes = run.Map.Nodes.Select(n => n.Row == row ? n with { Kind = EventKind.Mystery } : n).ToArray() } };
            if (Mystery.Roll(run, Runs.NextNodes(run)[0]) is var o && o.Kind == kind && o.Event == became) return run;
        }
    }

    /// <summary>Nobody fights before everybody has passed the page; the page says who waits, and it is the fight that comes.</summary>
    [Theory]
    [InlineData(MysteryKind.Ambush, null, 2)]
    [InlineData(MysteryKind.Team, null, 3)]
    [InlineData(MysteryKind.PvP, null, 2)]
    [InlineData(MysteryKind.Event, EventKind.Duel, 4)]
    public async Task The_page_before_a_question_marks_fight(MysteryKind kind, EventKind? became, int players)
    {
        var all = await Start(players, s => Question(s, kind, became));
        await Vote(all);
        await Same(all, "before the fight", RoguePhase.BeforeFight);
        var ahead = all[1].RogueState!.ViewFor(1).Ahead!;
        Assert.Equal((kind, 0), (ahead.Rolled!.Kind, ahead.DungeonFight));
        Assert.True(Store.TryLoad("Hosty", out var saved, out _));
        Assert.Single(saved!.FightTries);                                      // the try is in the save, as alone
        foreach (var l in all.Skip(1)) l.LeaveNode();
        await Until(() => all.All(l => l.RogueState!.ViewFor(0).Done.Count == players - 1), "all but the host are ready");
        await Task.Delay(200);
        Assert.All(all, l => Assert.Equal(0, Fights(l)));                     // CONTROL: the host has not passed it
        Assert.Equal(new[] { "Hosty" }, all[1].RogueState!.ViewFor(1).WaitingFor);
        all[0].LeaveNode();
        await Until(() => all.All(l => Fights(l) == 1), "the fight");
        var fought = Events(all[1]).OfType<LobbyEvent.RogueFightStarting>().Single().Plan;
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(ahead.Fight.Plan.SideB), System.Text.Json.JsonSerializer.Serialize(fought.SideB));
        await Fight(all, all.ToDictionary(l => l, _ => 0));
        await Same(all, "after the fight", RoguePhase.Choosing);
        await Vote(all);
    }

    /// <summary>Who is away is not waited for on the page, before the first and before the second fight of a dungeon; who comes back there is waited for again and presses for themselves.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(2, false)]
    public async Task Away_on_the_page_before_a_fight(int fight, bool back)
    {
        var all = await Start(3, s => First(s, EventKind.Dungeon));
        await Vote(all);
        var had = all.ToDictionary(l => l, _ => 0);
        for (int i = 1; i < fight; i++) await Fight(all, had);
        await Same(all, "the page", RoguePhase.BeforeFight);
        Assert.Equal(fight, all[2].RogueState!.ViewFor(2).Ahead!.DungeonFight);
        var rest = new[] { all[0], all[2] };
        if (back)
        {
            all[2].LeaveNode();
            await Until(() => all[0].RogueState!.ViewFor(0).Done.Count == 1, "Cy is ready");
            await Lost(all[1], rest);
            all[1] = await Back(all[0], all[1]);
            had[all[1]] = 0;
            await Same(all, "back on the page", RoguePhase.BeforeFight);
            all[0].LeaveNode();
            await Until(() => all.All(l => l.RogueState!.ViewFor(0).Done.Count == 2), "two are ready");
            Assert.Equal(new[] { "Ben" }, all[0].RogueState!.ViewFor(0).WaitingFor);
            all[1].LeaveNode();
        }
        else
        {
            foreach (var l in rest) l.LeaveNode();
            await Until(() => rest.All(l => l.RogueState!.ViewFor(0).Done.Count == 2), "the others are ready");
            await Lost(all[1], rest);                                             // the last one they wait for goes: they fight at once
            all = rest;
        }
        await Until(() => all.All(l => l.RogueState!.Phase == RoguePhase.Fighting), "the fight begins");
        while (all[0].RogueState!.Phase is RoguePhase.Fighting or RoguePhase.BeforeFight)
        {
            await Fight(all, had);
            await Until(() => all.All(l => l.RogueState!.Phase != RoguePhase.Fighting), "the fight is over");
        }
        await Leave(all);
        await Vote(all);
    }

    /// <summary>The save of a party that stops in the middle of a dungeon stands before the dungeon, as alone: the dungeon starts again, with no wound and no prize of it.</summary>
    [Fact]
    public async Task A_party_that_stops_in_a_dungeon_starts_it_again()
    {
        var all = await Start(2, s => First(s, EventKind.Dungeon));
        await Vote(all);
        var had = all.ToDictionary(l => l, _ => 0);
        await Fight(all, had);
        await Same(all, "before the second fight", RoguePhase.BeforeFight);
        int health = all[0].RogueState!.RunOf(0).Health;
        foreach (var l in all) l.Dispose();
        all = await Start(2, resume: true);
        await Same(all, "resumed", RoguePhase.Choosing);
        var run = all[0].RogueState!.RunOf(0);
        Assert.Empty(run.Done);
        Assert.Equal(0, run.Xp);
        await Vote(all);
        await Same(all, "the dungeon again", RoguePhase.BeforeFight);
        Assert.Equal(1, all[1].RogueState!.ViewFor(1).Ahead!.DungeonFight);
        Assert.Equal(2, all[0].RogueState!.RunOf(0).FightTries.Values.Single());         // its dice are new
        had = all.ToDictionary(l => l, _ => 0);
        for (int i = 0; i < 3; i++) await Fight(all, had);
        await Leave(all);
    }

    /// <summary>What a room asks for is asked until it is chosen, on every computer the same; coming back changes nothing of it, and who is away with an open choice holds nobody up.</summary>
    [Theory]
    [InlineData(EventKind.Treasure, true)]
    [InlineData(EventKind.Treasure, false)]
    [InlineData(EventKind.Campfire, true)]
    [InlineData(EventKind.Campfire, false)]
    [InlineData(EventKind.Mystery, true)]
    [InlineData(EventKind.Mystery, false)]
    [InlineData(EventKind.Dungeon, true)]
    [InlineData(EventKind.Dungeon, false)]
    public async Task An_open_choice(EventKind kind, bool back)
    {
        var all = await Start(3, s => First(s, kind) is var run ? run with { Level = 50, Map = run.Map with { Nodes = run.Map.Nodes.Select(n => n with { Level = 50 }).ToArray() } } : run);          // a chest of this level has gear
        await Vote(all);
        var had = all.ToDictionary(l => l, _ => 0);
        if (kind == EventKind.Dungeon) for (int i = 0; i < 3; i++) await Fight(all, had);
        await Same(all, "in the room", RoguePhase.AtNode);
        void Choose(Lobby l)
        {
            var view = l.RogueState!.ViewFor(l.MyId);
            if (kind == EventKind.Treasure) l.TakeGear(view.Chest!.GearPicks[0]);
            else if (kind == EventKind.Campfire) l.Campfire(strengthen: true);
            else if (kind == EventKind.Dungeon)
            {
                foreach (var list in view.DungeonPrize!.GearPicks.Where(g => g.Count > 0)) l.TakeGear(list[0]);
                l.TakePack(view.DungeonPrize.Packs[0].Kind, CardDestination.Collection);
            }
            else l.ChooseStory(1);
        }
        Assert.All(all, l => Assert.NotNull(l.RogueState!.ViewFor(l.MyId).OpenChoice));
        Assert.All(all, l => Assert.Equal(all[0].RogueState!.RunOf(0).Map.Nodes.Min(n => n.Row), l.RogueState!.ViewFor(l.MyId).Node!.Row));
        Choose(all[0]); Choose(all[2]);
        await Until(() => all.All(l => l.RogueState!.ViewFor(0).OpenChoice is null && l.RogueState.ViewFor(2).OpenChoice is null), "two have chosen");
        Assert.NotNull(all[1].RogueState!.ViewFor(1).OpenChoice);                 // CONTROL
        var rest = new[] { all[0], all[2] };
        await Lost(all[1], rest);
        if (back)
        {
            all[1] = await Back(all[0], all[1]);
            await Same(all, "back in the room", RoguePhase.AtNode);
            Assert.NotNull(all[1].RogueState!.ViewFor(1).OpenChoice);
            Choose(all[1]);
            await Until(() => all.All(l => l.RogueState!.ViewFor(1).OpenChoice is null), "Ben has chosen");
        }
        else all = rest;
        foreach (var l in all) l.LeaveNode();
        await Same(all, "the room is left", RoguePhase.Choosing);
        await Vote(all);
    }

    /// <summary>The last one the others wait for is gone, with a choice of their own still open: the run goes on for the others at once, and nothing is taken for who is away.</summary>
    [Theory]
    [InlineData("start pack")]
    [InlineData("card picks")]
    [InlineData("prize")]
    [InlineData("bazaar")]
    [InlineData("fallen, in a room")]
    [InlineData("fled, in the fight")]
    public async Task The_last_one_goes_away(string state)
    {
        var kind = state switch { "prize" => EventKind.Dungeon, "bazaar" => EventKind.Bazaar, "fallen, in a room" => EventKind.Campfire, _ => EventKind.Duel };
        var all = await Start(3, state == "start pack" ? null : s => First(s, kind));
        var (gone, rest) = (all[1], new[] { all[0], all[2] });
        var had = all.ToDictionary(l => l, _ => 0);
        if (state is "start pack" or "card picks")
        {
            if (state == "card picks")
            {
                await Vote(all);
                await Fight(all, had);
                await Same(all, "after the fight", RoguePhase.Choosing);
                Assert.NotEmpty(all[0].RogueState!.ViewFor(1).Rewards);
            }
            int room = all[0].RogueState!.LegalNodes()[0].Id;
            foreach (var l in rest) l.VotePath(room);
            await Until(() => rest.All(l => l.RogueState!.ViewFor(0).Votes.Count == 2), "two votes are in");
            Assert.Equal(RoguePhase.Choosing, all[0].RogueState!.Phase);                 // CONTROL: they wait
        }
        else
        {
            await Vote(all);
            if (state == "fled, in the fight")
            {
                await Until(() => all.All(l => Fights(l) == 1), "the fight");
                gone.RogueDone(await Play(gone, 1, 1));
                await Lost(gone, rest);
                await Fight(rest, had, fled: 1);
                await Same(rest, "the others have won", RoguePhase.Choosing);
                await Vote(rest);
                return;
            }
            if (kind == EventKind.Dungeon) for (int i = 0; i < 3; i++) await Fight(all, had);
            await Same(all, "in the room", RoguePhase.AtNode);
            if (state == "fallen, in a room")
                foreach (var l in all)
                {
                    var party = (System.Collections.IEnumerable)typeof(RogueSession).GetField("_party", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(l.RogueState)!;
                    object member = party.Cast<object>().ElementAt(1);
                    var run = member.GetType().GetProperty("Run")!;
                    run.SetValue(member, (Run)run.GetValue(member)! with { Health = 0 });
                }
            Assert.Equal(state == "fallen, in a room", all[0].RogueState!.ViewFor(0).Party[1].Down);
            foreach (var l in rest) l.LeaveNode();
            await Until(() => rest.All(l => l.RogueState!.ViewFor(0).Done.Count == 2), "two are ready");
            Assert.Equal(RoguePhase.AtNode, all[0].RogueState!.Phase);                   // CONTROL: they wait
        }
        int cards = all[0].RogueState!.RunOf(1).Collection.Values.Sum();
        await Lost(gone, rest);
        await Until(() => rest.All(l => l.RogueState!.Phase != (kind == EventKind.Duel ? RoguePhase.Choosing : RoguePhase.AtNode)), "the run goes on");
        Assert.Equal(cards, all[0].RogueState!.RunOf(1).Collection.Values.Sum());
    }

    /// <summary>The prize when no pack could be made: the school spell is given all the same, once.</summary>
    [Fact]
    public async Task The_school_spell_without_a_pack()
    {
        var all = await Start(2, s => First(s, EventKind.Dungeon));
        await Vote(all);
        var had = all.ToDictionary(l => l, _ => 0);
        for (int i = 0; i < 3; i++) await Fight(all, had);
        await Same(all, "the prize", RoguePhase.AtNode);
        foreach (var l in all)          // there is always a pack in a real run: this one is taken away on both computers
        {
            var prizes = (Dictionary<int, DungeonReward>)typeof(RogueSession).GetField("_prize", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(l.RogueState)!;
            prizes[1] = prizes[1] with { Packs = Array.Empty<DungeonPack>() };
        }
        var prize = all[1].RogueState!.ViewFor(1).DungeonPrize!;
        string spell = prize.SchoolSpell!.Id;
        Run Ben() => all[0].RogueState!.RunOf(1);
        int before = Ben().Collection.GetValueOrDefault(spell);
        all[1].TakeStartPack(CardDestination.Collection);
        all[1].TakeStartPack(CardDestination.Collection);
        await Until(() => all[0].RogueState!.ViewFor(1).Took.Contains("pack:"), "the spell is taken");
        foreach (var gear in prize.GearPicks.Where(l => l.Count > 0)) all[1].TakeGear(gear[0]);
        await Until(() => all.All(l => l.RogueState!.ViewFor(1).OpenChoice is null), "nothing is open");
        Assert.Equal(before + 1, Ben().Collection[spell]);
        await Leave(all);
    }
}
