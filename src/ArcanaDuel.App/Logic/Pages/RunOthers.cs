using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>The pages of a run with others that no solo run has, in the new look (docs/new-look-art/source/ui-rogue.js Run 08, 11, 12; ui-rest.js Rest 18 to 21): waiting, watching, boons, votes and
/// the ends. They show a <see cref="RogueView"/> and pass on clicks. The stops on the road of a party are in <see cref="RunStops"/>.</summary>
internal static class RunOthers
{
    private const string Halo = "#d8f4c0";

    private static string NameOf(RogueView view, int id) => view.Party.FirstOrDefault(m => m.Id == id)?.Name ?? "Somebody";
    private static bool Gathers(RogueView view) => view.Contest == ContestPhase.Running && view.Waiting.Count > 0;

    /// <summary>The bottles need the cards of the game; a page that has none shows the wizard without a drink.</summary>
    private static Traveller Who(RogueView view, Action? drink = null, ContentPack? pack = null) => new(view.Me, pack ?? SampleContent.StarterPack, drink);

    /// <summary>What the ended run paid this player.</summary>
    /// <returns>The line under it.</returns>
    private static double Paid(Paper p, IReadOnlyList<string> paid, bool competitive, double x, double y, double w)
    {
        double top = y;
        foreach (string line in paid) y = p.Text(line, x, y, 25, room: w, lines: 2) + 4;
        if (competitive && paid.Count > 0) y = p.Text(RunBankText.BoardOnly, x, y, 20, Paper.Quiet, false, room: w, lines: 2);
        if (paid.Count > 0) p.Spot("RunPaid", x, top - 24, w, y - top, null);
        return y;
    }

    // ---- a race

    /// <summary>At the gate of a PvP round, or while its duels and boons go on.</summary>
    public static void Wait(Paper p, RogueView view, int me, string title, string lead)
    {
        if (view.Mode == RoguelikeMode.Coop) { WaitTogether(p, view, me, title, lead); return; }
        bool gate = Gathers(view);
        p.Head(title);
        p.Page(36, 120, 1080, 928, tape: 1, top: 190);
        p.Title(gate ? "Waiting for the others" : "How it stands", 76, 146, 54);
        p.Text(lead, 80, 254, 25, bold: false, room: 990, lines: 1);
        RunRoad.Scores(p, view, me, gate, 72, 284, 1008, Math.Min(104, 740.0 / Math.Max(1, view.Scores.Count)));

        p.Sheet(1144, 120, 740, 470, "#d8e4ff", line: 4, lift: 12);
        p.Title("The gate", 1180, 140, 44);
        p.Art("rogue.pvp", Palette.SchoolColour(view.Me.School), 1514, 430, 260, 250);
        var all = view.Party.Where(m => !m.Left).ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            // Half of them stand left of the gate and half right of it, all looking at it. Who is still on the way is only a shadow.
            int left = (all.Length + 1) / 2;
            bool right = i >= left;
            int here = right ? all.Length - left : left, at = right ? i - left : i;
            double room = 260.0 / here, x = (right ? 1620 : 1160) + (at + .5) * room;
            bool there = !gate || RunWords.AtGate(view, all[i].Id);
            p.Disc(x, 540, there ? Palette.SchoolColour(all[i].School) : "#b8b4c8", Math.Min(52, room * .44));
            if (there) p.Wizard(all[i].School, x, 544, Math.Min(150, room * 1.7), left: right);
            else p.Title("?", x, 458, 60, .5);
        }
        RunRoad.Boon(p, view.MyBoon, 1144, 636, 740, 170);
        RunPages.Me(p, Who(view), 1144, 846, 740);
    }

    /// <summary>Somebody's own run has ended while the others go on: their duels can be watched.</summary>
    public static void Spectator(Paper p, RogueView view, int me, IReadOnlyList<LiveDuel> live, Action<int> watch, string title, string lead, IReadOnlyList<string> paid, string? news, Action leave)
    {
        p.Head(title);
        p.Disc(316, 590, Palette.SchoolColour(view.Me.School), 230);
        p.Wizard(view.Me.School, 316, 620, 480, "down");
        p.Page(36, 700, 560, 348, ruled: 0);
        double y = p.Text(lead, 66, 744, 23, bold: false, room: 500, lines: 3);
        Paid(p, paid, true, 66, y + 6, 500);
        p.Button("SpectatorLeave", "Leave the lobby", 66, 966, 320, 62, leave, 29, Paper.Purple);

        p.Sheet(626, 120, 1258, 330, Paper.Lilac, tape: 1, line: 4, lift: 12);
        p.Title("Duels to watch", 662, 140, 44);
        if (news is not null) { p.Line(news, 1846, 180, 24, 640, Paper.Good, align: 1); p.Spot("WatchNews", 1200, 150, 650, 44, null); }
        if (live.Count == 0) { p.Text(RunBankText.NoDuels, 666, 290, 28, room: 1160, lines: 3); p.Spot("NoDuels", 660, 256, 1180, 80, null); }
        double wide = live.Count == 0 ? 0 : Math.Min(392, (1202 - (live.Count - 1) * 14.0) / live.Count);
        for (int i = 0; i < live.Count; i++)
        {
            var duel = live[i];
            double x = 654 + i * (wide + 14);
            p.Sheet(x, 216, wide, 214, Paper.White, line: 3.4, lift: 5);
            var two = view.Party.Where(m => Named(duel.Title, m.Name)).OrderBy(m => duel.Title.IndexOf(m.Name, StringComparison.Ordinal)).Take(2).ToArray();
            if (two.Length == 2)
            {
                p.Wizard(two[0].School, x + wide * .2, 344, 114);
                p.Title("vs", x + wide / 2, 278, 36, .5);
                p.Wizard(two[1].School, x + wide * .8, 344, 114, left: true);
            }
            else p.Art("rogue.pvp", "#7348c4", x + wide / 2, 344, 150, 110);
            bool narrow = wide < 340;
            p.Line(duel.Title, x + 18, narrow ? 374 : 398, 21, narrow ? wide - 36 : wide - 176);
            if (duel.Over) p.Text("finished", x + wide - 18, 408, 20, Paper.Quiet, false, 1);
            else p.Button($"Watch{duel.Id}", "Watch", x + wide - 150, 380, 136, 44, () => watch(duel.Id), 23);
        }

        p.Page(626, 476, 1258, 572, ruled: 0);
        p.Title("Scoreboard", 662, 494, 44);
        p.Text("The last standings come when every wizard is done.", 1846, 534, 22, bold: false, align: 1);
        ScoresInTwo(p, view, me, 656, 570);

        static bool Named(string title, string name) => name.Length > 0 && System.Text.RegularExpressions.Regex.IsMatch(title, $@"(?<!\w){System.Text.RegularExpressions.Regex.Escape(name)}(?!\w)");
    }

    /// <summary>The scoreboard in two columns, the best at the top left.</summary>
    private static void ScoresInTwo(Paper p, RogueView view, int me, double x, double y)
    {
        int half = Math.Max(4, (view.Scores.Count + 1) / 2);
        RunRoad.Scores(p, view, me, Gathers(view), x, y, 594, 118, from: 0, count: half);
        RunRoad.Scores(p, view, me, Gathers(view), x + 606, y, 594, 118, from: half);
    }

    private static string SignOf(BoonEffect effect) => effect switch
    {
        BoonEffect.DamageBoost => "damage", BoonEffect.Resist => "shield", BoonEffect.Accuracy => "accuracy", BoonEffect.Crit => "critical", BoonEffect.StartingPips => "pip",
        BoonEffect.PowerPipChance => "powerpip", BoonEffect.MaxHealth or BoonEffect.PvPFullHeal or BoonEffect.CampfireHeal => "heal", BoonEffect.Gold or BoonEffect.BazaarPrice => "", _ => "aura",
    };

    /// <summary>What a PvP round brings: for each boon this player has a say in, three to pick from.</summary>
    public static void BoonAward(Paper p, RogueView view, Action<int, string, bool> decide, Action? change, bool changing)
    {
        p.Head("Boons for the round", view.Decisions.Any(d => d.Made) && !changing ? change : null);
        p.Page(36, 120, 560, 700, tape: 1, top: 110);
        p.Title("The duels are done", 70, 146, 40, room: 490);
        p.Text("A boon helps or hurts until the next PvP round, in fights only.", 70, 250, 25, bold: false, room: 490, lines: 2);
        p.Art("rogue.pvp", Palette.SchoolColour(view.Me.School), 316, 600, 330, 260);
        RunRoad.Boon(p, view.MyBoon, 62, 640, 508, 150);
        RunPages.Me(p, Who(view));

        p.Page(640, 120, 1244, 924, top: 120);
        if (view.Decisions.Count == 0)
        {
            p.Title("Nothing to choose", 1262, 420, 70, .5, 1140);
            p.Text("Nothing for you to choose this round. The others are choosing your boon.", 1262, 570, 30, bold: false, align: .5, room: 1100, lines: 2);
            return;
        }
        bool owes = view.Decisions.Any(d => !d.Made);
        double each = (owes ? 904.0 : 854) / view.Decisions.Count;
        for (int r = 0; r < view.Decisions.Count; r++)
        {
            var d = view.Decisions[r];
            double y = 138 + r * each, size = Math.Min(40, each * .12);
            string who = NameOf(view, d.Recipient);
            bool shut = d.Made && !changing;
            string why = d.Kind == BoonKind.Good ? $"{who} won their duel: a good boon." : $"{who} lost their duel: a bad boon.";
            string said = !d.Made ? why + (d.Voting ? " The most votes wins." : "")
                : changing ? "Your choice is in. Pick another boon to change it."
                : (d.Voting ? "Your vote is in. The most votes wins; a tie is settled by the run's seed." : "Your choice is in.") + (change is not null ? " Press Back to change it." : "");
            p.Title(d.Voting ? $"Vote for {who}" : $"Choose for {who}", 684, y, size, room: 1140);
            p.Line(said, 684, y + size + 36, 24, 1140, bold: false);
            double top = y + size + 56, high = Math.Min(330, y + each - 14 - top), wide = 1154.0 / Math.Max(1, d.Offers.Count) - 14;
            for (int i = 0; i < d.Offers.Count; i++)
            {
                var boon = d.Offers[i];
                bool on = boon.Id == d.Chosen;
                double x = 680 + i * (wide + 18), button = Math.Min(72, high * .28), sign = Math.Min(34, high * .13);
                p.Sheet(x, top, wide, high, on ? "#e4f8dc" : shut ? "#e0d8ea" : boon.Kind == BoonKind.Bad ? Paper.Pink : new[] { Paper.Leaf, Paper.Sun, Paper.Sky }[i % 3], line: on ? 6 : 3.6);
                if (SignOf(boon.Effect) is { Length: > 0 } name) p.Sign(name, x + 28 + sign, top + 24 + sign, sign); else p.Coin(x + 28 + sign, top + 24 + sign, sign);
                p.Line(boon.Name, x + 44 + sign * 2, top + 34 + sign, 29, wide - 64 - sign * 2, boon.Kind == BoonKind.Good ? Paper.Good : Paper.Bad);
                double text = top + sign * 2 + 62;
                p.Text(Boons.Describe(boon), x + 28, text, 24, bold: false, room: wide - 54, lines: Math.Max(1, (int)((top + high - button - 24 - text) / 32) + 1));
                p.Button($"Boon_{d.Recipient}_{boon.Id}", on ? d.Voting ? "Your vote" : "Your choice" : d.Voting ? "Vote" : "Give it", x + 24, top + high - button - 18, wide - 48, button, () => decide(d.Recipient, boon.Id, d.Voting),
                    button * .45, on ? Paper.Green : Paper.Red, shut ? "Already chosen. Press Back to change it." : null);
            }
        }
        if (!owes) p.Text("Waiting for the others to choose.", 684, 1022, 27);
    }

    /// <summary>The last table of a race: the best three on their steps, everybody in the list.</summary>
    public static void Standings(Paper p, RogueView view, int me, Action back, IReadOnlyList<string> paid)
    {
        var ordered = RunContest.FinalStandings(view.Scores.Select(s => (s.Id, s.Score)), view.Me.Seed);
        p.Head("Final standings");
        p.Sheet(36, 120, 820, 924, "#cfe8f4", line: 4, lift: 12);
        foreach (int place in new[] { 1, 0, 2 })
        {
            if (place >= ordered.Count) continue;
            double x = new[] { 446.0, 170, 722 }[place], high = new[] { 363.0, 275, 198 }[place];
            var who = view.Party.FirstOrDefault(m => m.Id == ordered[place].Id);
            p.Sheet(x - 122, 1010 - high, 244, high, new[] { "#ffcf3f", "#d8dce8", "#e0a060" }[place], line: 4);
            p.Title((place + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), x, 1034 - high, 90, .5);
            p.Line(who?.Name ?? "Somebody", x, who?.Badge is null ? 984 : 972, 26, 220, align: .5);
            if (who?.Badge is { } badge) p.Line(badge, x, 997, 18, 220, PagePieces.BadgeInk, align: .5);
            p.Wizard(who?.School ?? "fire", x, 1018 - high, place == 0 ? 300 : 240, place == 0 ? "cast" : "stand");
        }
        p.Confetti(446, 270, 760, 280, 60);

        p.Page(900, 120, 984, 924);
        bool won = ordered.Count > 0 && ordered[0].Id == me;
        p.Title(won ? "You won the run!" : $"{(ordered.Count > 0 ? NameOf(view, ordered[0].Id) : "")} won the run.", 940, 146, 60, room: 900);
        double y = RunRoad.Scores(p, view, me, false, 936, 246, 912, Math.Min(104, 520.0 / Math.Max(1, ordered.Count)));
        y = Paid(p, paid, true, 940, Math.Max(y + 24, 800), 900);
        p.Text("A fight is 1 point, a PvP win 3, a boss 5, a floor cleared 2. Ties go to the PvP points.", 940, y + 2, 20, bold: false, room: 900, lines: 1);
        p.Button("StandingsBack", "Back to the lobby", 940, 934, 560, 88, back, 42);
    }

    // ---- a party

    /// <summary>The party with their figures, for a page with room.</summary>
    public static void Large(Paper p, RogueView view, int me, double x, double y, double w, double h, Func<RogueMember, string?>? says = null)
    {
        double step = Math.Min(172, h / Math.Max(1, view.Party.Count));
        foreach (var m in view.Party)
        {
            double high = step - 16;
            bool lies = m.Down || view.Fell;
            p.Row(x, y, w, high, m.Id == me, m.Down || m.Left ? "#e0d8ea" : Paper.White);
            p.Wizard(m.School, x + 82, y + high - 8, high * (lies ? 1.15 : .86), lies ? "down" : "stand");
            string? word = says?.Invoke(m);
            PagePieces.Named(p, $"{m.Name}, level {m.Level}", m.Badge, x + 172, y + 44, 28, w - (word is null ? 200 : 390));
            if (word is not null) p.Text(word, x + w - 24, y + 44, 23, Paper.Good, align: 1);
            if (m.Down || m.Left) { p.Text(m.Left ? "Left: the computer plays" : "Knocked out: back after the next win", x + 172, y + 88, 23, m.Down ? Paper.Bad : Paper.Quiet, false, room: w - 200, lines: 1); }
            else
            {
                Line("health", m.Health, m.MaxHealth, PageGrounds.Health, y + 62);
                if (m.MaxMana > 0) Line("mana", m.Mana, m.MaxMana, PageGrounds.Mana, y + 92);
                void Line(string what, int now, int most, string colour, double top)
                {
                    p.Bar(x + 175, top, w - 430, most <= 0 ? 0 : (double)now / most, colour, 22);
                    p.Line($"{now:N0} of {most:N0} {what}", x + w - 240, top + 15, 20, 220, bold: false);
                }
            }
            p.Text($"{m.Gold:N0} gold", x + 172, y + high - 14, 21, bold: false);
            p.Spot($"Member_{m.Id}", x, y, w, high, null);
            y += step;
        }
    }

    /// <summary>A page of a party that only waits: my vote is in, the run begins, a fight ends.</summary>
    public static void WaitTogether(Paper p, RogueView view, int me, string title, string lead, Action? back = null, Action? drink = null, ContentPack? pack = null)
    {
        p.Head(title, back);
        p.Page(36, 120, 900, 704, ruled: 0, colour: "#f8e4b0");
        var rooms = view.Votes.GroupBy(v => v.Value).OrderBy(g => g.Key)
            .Select(g => (Node: view.Me.Map.Nodes.FirstOrDefault(n => n.Id == g.Key), Voters: g.OrderBy(v => v.Key).Select(v => view.Party.FirstOrDefault(m => m.Id == v.Key)).OfType<RogueMember>().ToArray()))
            .Where(r => r.Node is not null && r.Voters.Length > 0).ToArray();
        if (rooms.Length > 0)
        {
            p.Title("Which way?", 486, 146, 54, .5);
            p.Text(lead, 486, 252, 24, bold: false, align: .5, room: 820, lines: 2);
            double wide = Math.Min(396, (824 - (rooms.Length - 1) * 18.0) / rooms.Length), left = 486 - (rooms.Length * wide + (rooms.Length - 1) * 18) / 2;
            int most = rooms.Max(r => r.Voters.Length);
            for (int i = 0; i < rooms.Length; i++)
            {
                var (node, voters) = rooms[i];
                double x = left + i * (wide + 18);
                p.Sheet(x, 304, wide, 496, voters.Length == most ? "#fff6a0" : Paper.White, line: voters.Length == most ? 6 : 3.6, lift: 8);
                p.Art(RunPages.DrawingOf(node!.Kind), Palette.SchoolColour(view.Me.School), x + wide / 2, 484, wide - 50, 160);
                p.Title(RunPages.KindName(node.Kind), x + wide / 2, 494, 40, .5, wide - 40);
                p.Text($"level {node.Level}", x + wide / 2, 574, 21, bold: false, align: .5);
                for (int k = 0; k < voters.Length; k++)
                {
                    double y = 590 + k * 51;
                    p.Row(x + 20, y, wide - 40, 45, voters[k].Id == me);
                    p.Medal(voters[k].School, x + 48, y + 22, 16);
                    p.Line(voters[k].Name, x + 76, y + 31, 23, wide - 130);
                    p.Spot($"Vote_{voters[k].Id}", x + 20, y, wide - 40, 45, null);
                }
                p.Spot($"VoteRoom_{node.Id}", x, 304, wide, 280, null);
            }
        }
        else
        {
            p.Title(title, 486, 146, 54, .5, 820);
            p.Text(lead, 486, 256, 27, bold: false, align: .5, room: 800, lines: 3);
            p.Disc(486, 760, Palette.SchoolColour(view.Me.School), 210);
            p.Wizard(view.Me.School, 486, 768, 400);
        }
        RunPages.Me(p, Who(view, drink, pack), 36, 846, 900);
        p.Page(980, 120, 904, 924);
        p.Title("The party", 1020, 146, 50);
        Large(p, view, me, 1016, 246, 832, 760, rooms.Length == 0 ? null : m => m.Left ? null : view.Votes.ContainsKey(m.Id) ? "has chosen" : "still thinking");
    }

    /// <summary>The end of a run together.</summary>
    public static void OverTogether(Paper p, RogueView view, int me, Action back, IReadOnlyList<string> paid)
    {
        p.Head(view.Cleared ? "Floor cleared" : "The run is over");
        p.Sheet(36, 120, 900, 928, view.Cleared ? Paper.Sun : view.Fell ? "#ffd8d0" : PaperLook.Paper, tape: 1, line: 4, lift: 12);
        p.Title(view.Cleared ? "The last floor is cleared!" : view.Fell ? "The whole party fell" : "The run is over", 76, 146, 56, room: 820);
        p.Text(RunBankText.EndTogether(view), 80, 262, 26, bold: false, room: 810, lines: 3);
        double room = 820.0 / Math.Max(1, view.Party.Count);
        for (int i = 0; i < view.Party.Count; i++)
        {
            double x = 76 + (i + .5) * room;
            p.Disc(x, 654, Palette.SchoolColour(view.Party[i].School), Math.Min(110, room * .42));
            p.Wizard(view.Party[i].School, x, view.Fell ? 664 : 660, view.Fell ? Math.Min(270, room * 1.3) : 230, view.Fell ? "down" : view.Cleared ? "cast" : "stand");
        }
        if (view.Cleared) p.Confetti(486, 460, 800, 260, 60);
        Paid(p, paid, false, 80, 760, 810);
        p.Button("CoopOverBack", "Back to the lobby", 76, 918, 560, 100, back, 46);
        p.Page(980, 120, 904, 924);
        p.Title("The party", 1020, 146, 50);
        Large(p, view, me, 1016, 246, 832, 760);
    }
}
