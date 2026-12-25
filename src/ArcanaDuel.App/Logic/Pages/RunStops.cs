using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>What the page of a stop remembers between two times it is built (each version has its own): only what this player picked on it, never a number of the run.</summary>
internal interface IStopChoices
{
    BazaarTab Place { get; }
    SellTab Selling { get; set; }
    bool Wear { get; set; }
    CardDestination CombineTo { get; set; }
    CardDestination PrizeTo { get; set; }
    CardDestination BoughtTo { get; }
    string? PackKind { get; set; }
    /// <summary>"rest", "fill" or "strengthen"</summary>
    string? Fire { get; set; }
    /// <summary>The piece taken from this list of gear, or null.</summary>
    string? TakenOf(string list, IReadOnlyList<string> pieces);
    void Take(string list, string piece);
    double At { get; set; }
    /// <summary>Where the other lists of the page stand: the page is a new one for every view.</summary>
    ListPlaces Lists { get; }
}

/// <summary>A stop on the road of a party and what the page can do there: every choice is a call on the lobby.</summary>
/// <param name="Ask">Title, question and the word for yes; the answer comes back.</param>
/// <param name="Again">Builds the page again.</param>
internal sealed record Stop(RogueView View, int Me, Lobby Lobby, ContentPack Pack, IStopChoices Picked, Action<string, string, string, Action<bool>> Ask, Action Again, Action? EditDeck)
{
    /// <summary>The newest word about the others; <see cref="View"/> is what the page was opened with.</summary>
    public RogueView Now { get; set; } = View;
}

/// <summary>The rooms of a run together, in the new look: the pages of a solo run (<see cref="RunPages"/>, <see cref="RunBazaar"/>) with the party at the left and "Move on" for everybody.</summary>
internal static class RunStops
{
    /// <summary>These pages have the names their parts have in the old look.</summary>
    private static string Name(string id)
    {
        foreach (var (from, to) in new[] { ("StoryChoice_", "Story_"), ("DungeonPack_", "Pack_"), ("DungeonDest_", "PackDest_") })
            if (id.StartsWith(from, StringComparison.Ordinal)) return to + id[from.Length..];
        if (id.StartsWith("DungeonGear_", StringComparison.Ordinal)) return "TakeGear_" + id[(id.IndexOf('_', 12) + 1)..];
        return id;
    }

    private static bool Took(RogueView view, string start) => view.Took.Any(t => t.StartsWith(start, StringComparison.Ordinal));

    /// <summary>The party on a sheet at the left, and under it who is waited for and the board to go on.</summary>
    private static Action<Paper> Side(RogueView now, int me, Action<Paper, double, double, double>? go) => p =>
    {
        p.Page(36, 120, 560, 706, ruled: 0);
        p.Title("The party", 66, 140, 44);
        RunRoad.Party(p, now, me, 58, 216, 516, 100);
        go?.Invoke(p, 62, 720, 508);
    };

    private static void Go(Paper p, Stop s, double x, double y, double w)
    {
        bool done = s.View.Done.Contains(s.Me);
        string? wait = RunBankText.MoveOnWait(s.Now, s.Me);
        if (wait is not null) { p.Text(wait, x, y - 62, 21, Paper.Quiet, room: w, lines: 2); p.Spot("NodeWait", x, y - 84, w, 60, null); }
        p.Button("NodeLeave", done ? "Waiting for the party..." : "Move on", x, y, w, 88, s.Lobby.LeaveNode, done ? 32 : 46, done ? Paper.Purple : Paper.Green, done ? "You are ready. The party goes on when everyone is." : s.View.OpenChoice);
    }

    /// <summary>Before a fight of a question mark or a dungeon: it begins when everybody pressed the board.</summary>
    public static void Fight(Paper p, RogueView view, int me, Lobby lobby, ContentPack pack)
    {
        var ahead = view.Ahead!;
        var (title, lead) = RunWords.Before(ahead);
        var who = new Traveller(view.Me, pack, lobby.DrinkPotion) { Beside = Side(view, me, null) };
        double y = RunPages.Event(p, who, ahead.DungeonFight > 0 ? "Dungeon" : "Mystery", title, lead, null, "", 48);
        if (ahead.DungeonFight > 0)
        {
            RunPages.Steps(p, RunWords.DungeonFightNames, ahead.DungeonFight - 1, RunPages.Left, y + 4, RunPages.Wide);
            y += 88;
        }
        double end = RunPages.Sides(p, view.Me, RunFoes.Beside(view, me, pack), RunFoes.Foes(ahead.Fight, pack), RunPages.Left, y + 4, RunPages.Wide, 884);
        bool ready = view.Done.Contains(me);
        string still = view.WaitingFor.Count == 0 ? "" : $"Still to come: {string.Join(", ", view.WaitingFor)}.";
        p.Button("EventFight", ready ? "Waiting for the party..." : "Fight", RunPages.Left, end + 22, 480, 1022 - end - 22, lobby.LeaveNode, ready ? 34 : 66, Paper.Green, ready ? $"You are ready. {still}" : null);
        double at = p.Text("The fight begins when everybody is ready.", 1206, end + 58, 24, bold: false, room: 620, lines: 1);
        if (still.Length > 0) at = p.Text(still, 1206, at, 24, Paper.Bad, room: 620, lines: 1);
        if (ahead.DungeonFight > 0) p.Text(RunWords.DungeonPrize, 1206, at, 19, Paper.Quiet, false, room: 620, lines: 2);
    }

    public static void Page(Paper p, Stop s)
    {
        (p.Name, p.Lists) = (Name, s.Picked.Lists);
        var (view, lobby, pack, picked) = (s.View, s.Lobby, s.Pack, s.Picked);
        var who = new Traveller(view.Me, pack, lobby.DrinkPotion) { Beside = Side(s.Now, s.Me, (on, x, y, w) => Go(on, s, x, y, w)) };
        var levelUps = RunPools.Of(pack)?.LevelUps ?? LevelUps.BuiltIn;
        var kind = view.NodeKind ?? EventKind.Campfire;
        string heading = RunPages.KindName(kind);
        Gear? Worn(Gear piece) => RunGear.WornFor(view.Me, pack, piece);
        void Wear(bool on) { picked.Wear = on; s.Again(); }
        void Take(string list, string id)
        {
            picked.Take(list, id);
            if (picked.Wear) lobby.TakeGearEquipped(id); else lobby.TakeGear(id);
            s.Again();
        }
        switch (kind)
        {
            case EventKind.Bazaar when view.Shop is { } stock: Bazaar_(p, s, stock, who); break;
            case EventKind.Treasure when view.Chest is { } chest:
                string gains = $"You gain {RunEvents.ChestXp(view.Node!.Level)} XP.{RunWords.ChestReach(chest.Step, levelUps)}";
                string? mine = picked.TakenOf("chest", chest.GearPicks);
                p.Name = id => id.StartsWith("ChestGear_", StringComparison.Ordinal) ? $"TakeGear_{chest.GearPicks[int.Parse(id.AsSpan(10), System.Globalization.CultureInfo.InvariantCulture)]}" : id;
                RunPages.OpenChest(p, who, heading, chest.GearPicks.Count == 0 ? $"The chest is empty: there was no gear for you at this level. {gains}" : $"The chest holds gear. Take one piece. {gains}",
                    chest.GearPicks.Select(pack.GearById).ToArray(), Worn, picked.Wear, Wear, i => Take("chest", chest.GearPicks[i]), null,
                    i => mine is null ? null : chest.GearPicks[i] == mine ? "You took this one." : "You took another piece from this list.", i => chest.GearPicks[i] == mine);
                break;
            case EventKind.Mystery when view.Story is { } story:
                int took = Enumerable.Range(0, story.Choices.Count).FirstOrDefault(i => view.Took.Contains(RogueView.StoryTook + i), -1);
                if (view.StoryTaken is { } told) RunPages.Told(p, who, "A story", story, took, told.Words, took < 0 ? "" : story.Choices[took].Reward.Name, null);
                else RunPages.Story(p, who, "A story", story, lobby.ChooseStory);
                break;
            case EventKind.Dungeon when view.DungeonPrize is { } prize: Prize(p, s, prize, who, Worn, Wear, Take); break;
            case EventKind.Dungeon: RunPages.Event(p, who, heading, "The dungeon is cleared", "You fled one of its fights, so there is no prize for you.", null, ""); break;
            case EventKind.Campfire: Fire(p, s, who, levelUps); break;
            default: RunPages.Event(p, who, heading, "Nothing here", "Nothing here but the road on.", null, ""); break;
        }
    }

    private static void Bazaar_(Paper p, Stop s, BazaarStock stock, Traveller who)
    {
        var (view, lobby, pack, picked) = (s.View, s.Lobby, s.Pack, s.Picked);
        picked.Place.See(stock);
        void Buy(string id)
        {
            if (!picked.Wear) lobby.BuyGear(id);
            else if (Bazaar.WouldReplace(view.Me, stock, pack, id, equip: true) is { } replace) s.Ask("Replace your gear", replace.Question, "Sell it", yes => lobby.BuyGearEquipped(id, yes));
            else lobby.BuyGearEquipped(id, false);
        }
        RunBazaar.Page(p, new Shop(who, stock, picked.Place, picked.Selling, view.Said, Bazaar.RerollPrice(view.Rerolls), picked.Wear, picked.CombineTo, view.StashedBefore)
        {
            HasStash = true,
            Open = name => { if (picked.Place.Choose(name)) { picked.At = 0; s.Again(); } },
            OpenSelling = tab => { (picked.Selling, picked.At) = (tab, 0); s.Again(); },
            BuyCard = (_, tab, at) => lobby.BuySpell(tab, at, picked.BoughtTo), BuyCardId = (offer, _, _) => $"Buy_{offer.Spell.Id}",
            BuyGear = Buy, SetEquip = on => { picked.Wear = on; s.Again(); }, Reroll = () => lobby.RerollShop(), Fill = lobby.FillBottle, EditDeck = () => s.EditDeck?.Invoke(),
            ChooseCombine = to => { picked.CombineTo = to; s.Again(); }, Combine = id => lobby.Combine(id, picked.CombineTo),
            SellCard = spell =>
            {
                var from = picked.Selling;
                if (!SellList.AsksFirst(from)) lobby.SellSpell(spell.Id, from);
                else s.Ask("Sell", SellList.Question(view.Me, pack, spell), "Sell", yes => { if (yes) lobby.SellSpell(spell.Id, from); });
            },
            SellGear = piece => lobby.SellGear(piece.Id),
            SellWorn = piece => s.Ask("Sell", SellList.WornQuestion(piece), "Sell", yes => { if (yes) lobby.SellWorn(piece.Id, picked.Wear); }),
            PutIn = lobby.PutInStash, TakeBack = lobby.TakeBackStash,
            Leave = lobby.LeaveNode, LeaveId = "NodeLeave", LeaveText = view.Done.Contains(s.Me) ? "Waiting..." : "Move on", RerollId = "RerollShelves",
            WhyNotLeave = view.Done.Contains(s.Me) ? "You are ready. The party goes on when everyone is." : view.OpenChoice,
            Party = (on, x, y, w, h) =>
            {
                on.Title("The party", x + 10, y + 4, 34);
                double step = Math.Min(60, (h - 104) / Math.Max(1, s.Now.Party.Count));
                Small(on, s.Now, s.Me, x, y + 54, w, step);
                if (RunBankText.MoveOnWait(s.Now, s.Me) is not { } wait) return;
                on.Text(wait, x + 10, y + h - 26, 17, Paper.Quiet, room: w - 14, lines: 2);
                on.Spot("NodeWait", x, y + h - 46, w, 46, null);
            },
            At = picked.At, Moved = at => picked.At = at,
        });
    }

    /// <summary>The party in a narrow place: who, and how much health is left.</summary>
    private static void Small(Paper p, RogueView view, int me, double x, double y, double w, double step)
    {
        foreach (var m in view.Party)
        {
            double h = step - 6;
            p.Row(x, y, w, h, m.Id == me, m.Down || m.Left ? "#e0d8ea" : Paper.White);
            p.Medal(m.School, x + 26, y + h / 2, Math.Min(17, h * .36));
            p.Line(m.Name, x + 52, y + h * .46, Math.Min(20, h * .4), w - 180, m.Down ? Paper.Bad : Paper.Ink);
            p.Line($"Level {m.Level}, {m.Gold:N0} gold", x + 52, y + h * .84, Math.Min(15, h * .3), w - 180, Paper.Quiet, false);
            if (m.Down || m.Left) p.Line(m.Left ? "Left" : "Knocked out", x + w - 14, y + h / 2 + 6, 16, 110, Paper.Bad, align: 1);
            else
            {
                p.Bar(x + w - 118, y + h * .2, 104, m.MaxHealth <= 0 ? 0 : (double)m.Health / m.MaxHealth, PageGrounds.Health, 17);
                p.Line($"{m.Health:N0} of {m.MaxHealth:N0}", x + w - 14, y + h * .86, Math.Min(14, h * .28), 110, bold: false, align: 1);
            }
            p.Spot($"Member_{m.Id}", x, y, w, h, null);
            y += step;
        }
    }

    private static void Prize(Paper p, Stop s, DungeonReward prize, Traveller who, Func<Gear, Gear?> worn, Action<bool> wear, Action<string, string> take)
    {
        var (view, lobby, pack, picked) = (s.View, s.Lobby, s.Pack, s.Picked);
        bool took = Took(view, "pack:"), done = view.Done.Contains(s.Me);
        if (took && view.Took.First(t => t.StartsWith("pack:", StringComparison.Ordinal))[5..] is { Length: > 0 } mine) picked.PackKind = mine;
        var taken = prize.GearPicks.Select((list, i) => list.Count == 0 ? null : picked.TakenOf($"dungeon{i}", list)).ToArray();
        bool cards = !took && !done && (prize.Packs.Count > 0 || prize.SchoolSpell is not null);          // the cards are still to be taken
        string? first = prize.Packs.Count > 0 && picked.PackKind is null ? "Pick a kind of pack first." : prize.GearPicks.Where((l, i) => l.Count > 0 && taken[i] is null).Any() ? "Take a piece from each list of gear first." : null;
        var given = picked.PackKind is { } kind ? prize.CardsFor(kind) : prize.SchoolSpell is { } own ? new[] { own } : Array.Empty<Spell>();
        var stays = took ? Array.Empty<string>() : given.Select(c => (Card: c, Why: Runs.WhyStays(view.Me, c, picked.PrizeTo, pack))).Where(x => x.Why is not null).Select(x => $"{x.Card.Name}: {x.Why}").Distinct().ToArray();
        RunPages.Prize(p, who, "Dungeon cleared", prize, picked.PackKind, k => { if (!took) { picked.PackKind = k; s.Again(); } }, picked.PrizeTo, d => { if (!took) { picked.PrizeTo = d; s.Again(); } },
            taken, (list, id) => take($"dungeon{list}", id), worn, picked.Wear, wear, stays,
            cards ? first : done ? "You are ready. The party goes on when everyone is." : view.OpenChoice,
            () => { if (!cards) lobby.LeaveNode(); else if (picked.PackKind is { } chosen) lobby.TakePack(chosen, picked.PrizeTo); else lobby.TakeStartPack(picked.PrizeTo); },
            cards ? "TakePrize" : "NodeLeave", cards ? "Take the prize" : done ? "Waiting for the party..." : "Move on", cards ? null : RunBankText.MoveOnWait(s.Now, s.Me), took);
        // The page is full: the party is a line of small sheets beside the title.
        int n = Math.Max(1, s.Now.Party.Count);
        double wide = Math.Min(276, 1100.0 / n);
        for (int i = 0; i < s.Now.Party.Count; i++)
            Small(p, s.Now with { Party = new[] { s.Now.Party[i] } }, s.Me, 1850 - (n - i) * wide, 144, wide - 10, 62);
    }

    private static void Fire(Paper p, Stop s, Traveller who, LevelUps levelUps)
    {
        var (view, lobby, pack, picked) = (s.View, s.Lobby, s.Pack, s.Picked);
        var me = view.Me;
        bool open = picked.Fire is null;
        string? Why(string fire) => open ? null : picked.Fire == fire ? "You chose this one." : "You chose at the fire: one of the three is all it gives.";
        void Choose(string fire, Action send) { picked.Fire = fire; send(); s.Again(); }
        RunPages.Campfire(p, who, "Campfire", "You rest at the fire. Choose one of the three.",
        [
            new("CampRest", "Rest", RunWords.RestLead(me), open ? RunWords.RestGives(me, RunEvents.Rest(me, view.Node!).Run, pack) : "", "heal", Paper.Green, () => Choose("rest", () => lobby.Campfire(false)), Why("rest")),
            new("CampFill", "Fill potion", RunWords.FillLead(me), open ? RunWords.FillGives(me) : "", "potion", Paper.Blue, () => Choose("fill", lobby.CampfireFill), Why("fill") ?? RunPotion.WhyNotFill(me)),
            new("CampStrengthen", "Strengthen", RunWords.StrengthenLead, open ? RunWords.StrengthenGives(me, view.Node!, levelUps) : "", "powerpip", Paper.Chosen, () => Choose("strengthen", () => lobby.Campfire(true)), Why("strengthen")),
        ], (on, x, y, w, h) => RunPages.Combine(on, me, pack, Bazaar.CombineOptions(me, pack), picked.CombineTo, to => { picked.CombineTo = to; s.Again(); }, id => lobby.Combine(id, picked.CombineTo), view.Said, x, y, w, h));
    }
}
