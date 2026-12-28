using ArcanaDuel.Art;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Logic.Pages;

/// <summary>Start, rewards and end of a run in the new look (docs/new-look-art/source/ui-rogue.js Run 06, 07, 09, 10, ui-pages.js Page 03, ui-more.js More 09, 12).</summary>
internal static class RunGifts
{
    private const double Left = RunPages.Left, Wide = RunPages.Wide;

    // ---- cards

    /// <summary>A reward as the page of it knows it.</summary>
    internal sealed record Gift(RewardOffer Offer, IReadOnlyList<Spell> Cards, int Level, string Title, string Lead, PackKindOption? Kind, CardDestination? Goes, string Why)
    {
        public required Action<int> Take { get; init; }
        public required Action TakeAll { get; init; }
        public required Action<string> ChooseKind { get; init; }
        public required Action<CardDestination> ChooseGoes { get; init; }
    }

    public static void Reward(Paper p, Traveller? who, Gift gift)
    {
        bool pack = gift.Offer.IsPack, none = gift.Cards.Count == 0 && gift.Offer.PackChoices is null;
        if (who is not null) RunPages.Event(p, who, pack ? "A pack of cards" : gift.Title, gift.Title, gift.Lead, pack ? null : none ? "stand" : "cast", "#ffcf3f", 52, wizard: !pack);
        else
        {
            p.Head(pack ? "A pack of cards" : gift.Title);
            if (!pack) p.Art("rogue.duel", "#ffcf3f", 316, 806, 470, 520);
            p.Page(640, 120, 1244, 924, tape: 2, top: 150);
            p.Title(gift.Title, 690, 152, 52, room: 1140);
            p.Text(gift.Lead, Left, 266, 27, bold: false, room: Wide, lines: 2);
        }
        if (pack)
        {
            string name = gift.Kind?.Name ?? "?";
            string? school = gift.Kind is { IsSchool: true } k ? k.Kind : null;
            RunPages.Pack(p, name, school, 136, 270, 360, 470);
            if (who is not null) p.Title($"Your {Palette.SchoolName(who.Run.School)} wizard", 316, 776, 38, .5, 540);
        }
        else p.Confetti(316, 300, 520, 160, none ? 0 : 40);

        double top = 296;
        if (gift.Offer.PackChoices is { } kinds)
        {
            RunPages.PackKinds(p, kinds, x => $"RewardPack_{x}", gift.ChooseKind, Left, top, Wide, 178, gift.Kind?.Kind);
            top = 492;
        }
        int n = gift.Cards.Count;
        double foot = gift.Goes is null ? 832 : 806;
        if (n > 0)
        {
            double take = pack ? 0 : 92, high = foot - top - take;
            double w = Math.Min(330, Math.Min(high / 1.5, (Wide - (n - 1) * 22) / n)), step = Math.Min(380, (Wide - w) / Math.Max(1, n - 1));
            double first = n == 1 ? Left + w / 2 + 60 : Left + (Wide - step * (n - 1)) / 2;
            for (int i = 0; i < n; i++)
            {
                int at = i;
                p.Card(gift.Cards[i], gift.Level, first + i * step, top + high / 2, w);
                if (!pack) p.Button($"RewardTake_{i}", "Take", first + i * step - 125, top + high + 14, 250, 74, () => gift.Take(at), 38);
            }
        }
        else if (!none)
        {
            double one = 200;
            for (int i = 0; i < 4; i++)
            {
                p.Sheet(Left + 110 + i * 232, top + 10, one, 300, Paper.Lilac, line: 3.6);
                p.Title("?", Left + 210 + i * 232, top + 90, 130, .5);
            }
        }
        if (gift.Goes is { } goes)
        {
            bool side = pack;       // the big button stands beside it
            double y = 838;
            p.Text("Where it goes", Left, y + 34, 25);
            p.Pick(new[] { CardDestination.Collection, CardDestination.MainDeck, CardDestination.Treasure }, d => d switch { CardDestination.Collection => "Collection only", CardDestination.MainDeck => "Main deck", _ => "Treasure" },
                d => $"RewardDest_{d}", d => d == goes, gift.ChooseGoes, side ? Left : Left + 200, side ? y + 50 : y, side ? 212 : 270, 58, 10, side ? 23 : 25);
            if (gift.Why.Length > 0) p.Text(gift.Why, Left, side ? y + 142 : y + 96, 20, Paper.Bad, room: side ? 656 : Wide, lines: 3);
        }
        if (pack) p.Button("RewardTakeAll", "Take them all", 1390, 862, 440, 130, gift.TakeAll, 46, whyNot: gift.Offer.PackChoices is not null && gift.Kind is null ? "Pick a kind of pack first." : null);
        else if (none) p.Button("RewardContinue", "Continue", Left, 860, 560, 126, gift.TakeAll, 58);
    }

    // ---- the end of a floor

    public static void Floors(Paper p, double x, double y, int done, double w = 212, double h = 170)
    {
        for (int i = 0; i < 5; i++)
        {
            bool on = i < done;
            double left = x + i * (w + 14);
            p.Sheet(left, y, w, h, on ? Paper.Yellow : Paper.White, line: on ? 5 : 3, lift: 5);
            p.Art("rogue.boss", "#8a7a9a", left + w / 2, y + h - 56, w * .56, h * .54, dim: !on);
            p.Line($"Floor {i + 1}", left + w / 2, y + h - 20, 24, w - 20, on ? Paper.Ink : Paper.Quiet, align: .5);
            p.Spot($"Floor_{i + 1}", left, y, w, h, null, on ? "Cleared" : "Not cleared yet");
        }
    }

    public static void Over(Paper p, Traveller who, bool cleared, string title, string lead, int floorsCleared, IReadOnlyList<string> bank, Run? next, FloorWithOthers? others, Action go, Action close)
    {
        string school = who.Run.School;
        RunPages.Event(p, who, cleared ? "Floor cleared" : "The run is over", title, null, cleared ? "rogue.boss" : "down", cleared ? "#ffcf3f" : Palette.SchoolColour(school), 62, wizard: !cleared);
        if (cleared) p.Confetti(316, 300, 520, 260, 90);
        double y = p.Text(lead, Left, 284, 27, bold: false, room: Wide, lines: 4);
        p.Text(floorsCleared == 0 ? "No floors cleared yet." : $"Floors cleared so far: {floorsCleared} of 5.", Left, y + 14, 25);
        Floors(p, Left, y + 34, floorsCleared);
        y += 226;
        foreach (string line in bank)
        {
            p.Row(Left, y, Wide, 62, true);
            p.Line(line, Left + 26, y + 40, 25, Wide - 52);
            p.Spot("RunOverBank", Left, y, Wide, 62, null);
            y += 72;
        }
        if (others?.Wait is { } wait) { p.Text(wait, Left, y + 30, 26, Paper.Bad, room: Wide, lines: 2); p.Spot("RunOverWait", Left, y, Wide, 44, null); y += 46; }
        if (others?.SaveHint is { } hint) { p.Text(hint, Left, y + 26, 21, Paper.Quiet, false, room: Wide, lines: 2); p.Spot("RunOverSaveHint", Left, y, Wide, 54, null); }
        bool on = next is not null && others is not { Ready: true };
        if (on) p.Button("RunOverContinue", RunBankText.GoOn(next!), Left, 880, 640, 130, go, 50);
        p.Button("RunOverModes", next is null ? "Back to the modes" : others?.Stop ?? RunBankText.StopHere, on ? 1370 : Left, 880, on ? 456 : 640, 130, close, on ? 42 : 50, next is null ? Paper.Red : Paper.Blue);
    }

    // ---- the start

    /// <summary>The start of a run: school, floor and what the points buy.</summary>
    internal sealed record Start(string School, int Floor, IReadOnlyList<int> Floors, int Points, int StashGold, RunUpgrades Upgrades, string Note)
    {
        public required Action<string> ChooseSchool { get; init; }
        public required Action<int> ChooseFloor { get; init; }
        public required Action<RunUpgrades> Want { get; init; }
        public required Action Go { get; init; }
        public required Action Back { get; init; }
    }

    public static void Begin(Paper p, Start s)
    {
        p.Head("Roguelike", s.Back);
        p.Page(36, 120, 1848, 928);
        p.Text("Climb five floors. Each floor is a map of branching paths, with a boss at the top. Your wizard keeps its level, cards and gold from fight to fight, and a lost fight ends the run.", 76, 176, 24, bold: false, room: 1760, lines: 1);
        p.Title("Your school", 80, 224, 34);
        p.Schools(Palette.SchoolOrder.Append("random").ToArray(), s.School, x => $"RunSchool_{x}", s.ChooseSchool, 76, 268, 142, 112, 10);
        if (s.School == "random") { p.Disc(1590, 580, "#8a7a9a", 170); p.Title("?", 1590, 300, 250, .5); }
        else { p.Disc(1590, 580, Palette.SchoolColour(s.School), 170); p.Wizard(s.School, 1590, 586, 390, "cast"); }

        p.Title(RunBankText.FloorTitle, 80, 406, 34);
        for (int n = 1; n <= 5; n++)
        {
            int floor = n;
            double x = 76 + (n - 1) * 226;
            bool open = s.Floors.Contains(n), on = n == s.Floor;
            p.Sheet(x, 450, 208, 126, on ? Paper.Yellow : open ? Paper.White : "#dccfd6", line: on ? 6 : 3.4);
            p.Title(n.ToString(), x + 58, 472, 72, .5);
            p.Art("rogue.boss", "#8a7a9a", x + 146, 560, 90, 74, dim: !open);
            var arc = Arcs.For(n);
            p.Spot($"RunFloor_{n}", x, 450, 208, 126, open ? () => s.ChooseFloor(floor) : null, $"Level {arc.StartLevel} to {arc.EndLevel}.{(open ? "" : " Clear the floor before it first.")}");
        }
        var chosen = Arcs.For(s.Floor);
        p.Text($"Floor {s.Floor}: your wizard starts at level {chosen.StartLevel} with full health; the boss waits near level {chosen.BossMinLevel}.", 80, 608, 23, room: 1150, lines: 1);
        p.Text(s.Floors.Count == 1 ? "Clear a floor's boss to open the next floor as a place to start." : "You may start on any floor you have opened: the floor you failed on, or the one after your highest cleared floor.", 80, 638, 20, Paper.Quiet, false, room: 1150, lines: 1);

        p.Title(RunBankText.UpgradesTitle, 80, 666, 34);
        p.Text(RunBankText.YouHave(s.Points), 560, 692, 25);
        p.Spot("RunPoints", 550, 664, 300, 36, null, RunBankText.HowEarned);
        p.Text(RunBankText.HowEarned, 860, 692, 19, Paper.Quiet, false, room: 980, lines: 1);
        var u = s.Upgrades;
        Buy(0, "RunUpgradeGear", RunBankText.GearName, RunBankText.GearDoes(s.Floor), RunBank.GearPrice, u.Gear, u with { Gear = !u.Gear });
        Buy(1, "RunUpgradeCards", RunBankText.CardsName, RunBankText.CardsDo, RunBank.CardsPrice, u.Cards, u with { Cards = !u.Cards });
        int most = RunBank.MaxGold(s.StashGold, s.Floor);
        p.Sheet(968, 716, 428, 296, Paper.Sun, line: 3.6);
        p.Title($"{u.Gold} gold", 1182, 736, 54, .5);
        p.Spot("RunGoldTaken", 1000, 730, 364, 64, null);
        p.Text(RunBankText.GoldLine(s.StashGold, s.Floor), 994, 838, 21, bold: false, room: 380, lines: 3);
        Gold(0, "RunGoldLess", "-25", u.Gold - 25, u.Gold > 0 ? null : "You take no gold along.");
        Gold(1, "RunGoldMore", "+25", u.Gold + 25, u.Gold < most ? null : "That is the most you can take.");
        Gold(2, "RunGoldMost", "Most", most, u.Gold < most ? null : "That is the most you can take.");
        if (s.Note.Length > 0) p.Text(s.Note, 1426, 752, 21, Paper.Bad, room: 418, lines: 3);
        p.Button("RunStart", "Start the run", 1426, 836, 418, 176, s.Go, 48);

        void Buy(int i, string id, string name, string does, int price, bool on, RunUpgrades with)
        {
            double x = 76 + i * 446;
            p.Sheet(x, 716, 428, 296, on ? Paper.Pink : Paper.White, line: on ? 6 : 3.6);
            if (i == 0) p.Art("gearpart.robe.3", "#7348c4", x + 90, 876, 130, 120); else RunPages.Pack(p, "", null, x + 40, 750, 100, 130);
            p.Title(name, x + 176, 742, 31, room: 236);
            p.Text(does, x + 176, 804, 21, bold: false, room: 236, lines: 5);
            p.Button(id, on ? "Taken" : RunBankText.Points(price), x + 24, 922, 380, 74, () => s.Want(with), 33, on ? Paper.Chosen : Paper.Red, on ? null : RunBank.WhyNot(s.Points, s.StashGold, with, s.Floor), chosen: on);
        }

        void Gold(int i, string id, string text, int to, string? why) => p.Button(id, text, 992 + i * 128, 922, 120, 74, () => s.Want(u with { Gold = Math.Clamp(to, 0, most) }), 30, "#b8641a", why);
    }

    /// <summary>The piece of gear bought for the start.</summary>
    public static void StartGear(Paper p, Traveller who, IReadOnlyList<Gear> pieces, Func<Gear, Gear?> worn, Action<int> take)
    {
        double y = RunPages.Event(p, who, RunBankText.GearName, "Take one piece", "Your wizard puts it on at once.", "rogue.chest", "#e8791a");
        double one = Math.Min(556, (Wide - (pieces.Count - 1) * 18) / Math.Max(1, pieces.Count));
        for (int i = 0; i < pieces.Count; i++)
        {
            int at = i;
            RunPages.BigPiece(p, pieces[i], who.Pack, worn(pieces[i]), Left + i * (one + 18), y + 8, one, 980 - y, $"StartGear_{i}", "Take", () => take(at));
        }
    }
}
