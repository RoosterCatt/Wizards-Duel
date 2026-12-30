using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The page of a lobby for Monster Lanes (user, 2026-12-29: "this monster duels should also work in multiplayer"): two places against each other, my deck, and the start. Whoever has no place watches. It shows the
/// <see cref="Lobby"/> and passes clicks on.</summary>
public sealed class LaneLobbyScreen : LobbyPage
{
    private readonly Lobby _lobby;
    private readonly HostLobby? _host;
    private readonly LaneDeck _deck;
    private string? _note;

    /// <param name="deck">What this player has chosen; what can not be played is left out, and the starter deck takes its place.</param>
    public LaneLobbyScreen(Lobby lobby, LaneDeck? deck, Func<IReadOnlyList<LocalAddress>>? findAddresses = null)
    {
        Background = LookPage.Of(PageGrounds.Online);
        _lobby = lobby ?? throw new ArgumentNullException(nameof(lobby));
        _host = lobby as HostLobby;
        _note = deck is not null && deck.WhyNot(lobby.LaneCardsPack) is { } why ? $"Starter deck: {why}" : null;
        _deck = deck is null || _note is not null ? LaneDeck.Starter(Palette.IsMainSchool(deck?.School) ? deck!.School : "fire") : deck;
        Layers(_lobby, findAddresses);
        _lobby.SetLaneDeck(_deck);
        Refresh();
    }

    protected override bool OnPaper => true;

    /// <summary>My deck is to be changed.</summary>
    public event Action? DeckWanted;
    /// <summary>The host starts the match.</summary>
    public event Action? StartWanted;

    public override void TakeDecks() { }

    /// <summary>Why it did not start.</summary>
    public void Refused(string why)
    {
        _note = why;
        Refresh();
    }

    public override void Refresh()
    {
        var (state, me) = (_lobby.State, _lobby.Me);
        string host = state.People.First(p => p.IsHost).Name;
        string title = _host is not null ? "Your lobby: Monster Duels" : $"{host}'s lobby: Monster Duels";
        Lay(p =>
        {
            LobbyPages.Head(p, TopOf(title, _lobby), address: true);
            // Two against two: two smaller sheets on each side.
            for (int player = 0; player < state.LanePlayers.Count; player++) Place(p, state, me, player, 36 + LaneMatch.SideOf(player) * 948, state.LaneTeams ? 116 + player / 2 * 264 : 116, state.LaneTeams ? 256 : 520);
            p.Title("VS", 960, state.LaneTeams ? 338 : 330, state.LaneTeams ? 58 : 84, .5);
            Mine(p, me);
            Go(p, state, me, host);
        });
    }

    private const string BadgeInk = "#5a34a8";
    private void Place(Paper p, LobbyState state, LobbyPerson me, int player, double x, double y, double h)
    {
        const double w = 900;
        int side = LaneMatch.SideOf(player);
        bool small = state.LaneTeams;
        var who = state.LanePlayers[player];
        bool mine = who?.Id == me.Id, right = side == 1, away = who is null && state.LanesOn is not null;
        p.Sheet(x, y, w, h, side == 0 ? "#dcecff" : "#ffe0d8", tape: player < 2 ? 1 : 0, line: mine ? 5.4 : 4, lift: 12, seed: player);
        double tx = right ? x + w - 40 : x + 40, align = right ? 1 : 0, wx = right ? x + 220 : x + w - 220;
        p.Title(who?.Name ?? "Computer", tx, y + (small ? 16 : 30), small ? 40 : 50, align, 480);
        p.Text(who is null ? $"{state.Difficulty}" : (who.IsHost ? "Host" : who.InDuel ? "In the match" : who.Ready ? "Ready" : "Not ready yet") + (mine ? " (you)" : ""),
            tx, y + (small ? who?.Badge is null ? 88 : 80 : 122), small ? 22 : 26, who is null || who.IsHost || who.InDuel ? Paper.Quiet : who.Ready ? Paper.Good : Paper.Bad, align: align, room: 480);
        // My own deck is shown below; everybody else's here.
        var deck = mine || away ? null : _lobby.LaneDeckOf(player);
        string? school = deck?.School ?? who?.LaneSchool;
        double foot = deck is null ? y + h - (small ? 22 : 40) : y + (small ? 158 : 338);
        p.Wizard(school ?? "balance", wx, foot, deck is null ? small ? 214 : 390 : small ? 140 : 296, who is { Ready: true } ? "cast" : "stand", left: right, dim: who is null);
        if (school is not null) p.Text($"{Palette.SchoolName(school)}, {LanePack.WizardHealth(school)} health", tx, y + (small ? who?.Badge is null ? 120 : 132 : 166), small ? 20 : 24, bold: false, align: align, room: 480);
        if (who?.Badge is { } badge) p.Line(badge, tx, y + (small ? 107 : 200), small ? 19 : 24, small ? 380 : 480, BadgeInk, align: align);
        if (deck is not null) Preview(p, player, deck, x + (small ? 40 : 22), y + (small ? 166 : 356), w - (small ? 80 : 44), small);
        double bx = right ? x + w - 40 - 340 : x + 40;
        if (away || me.InDuel) return;
        double by = y + (small ? 156 : who is null ? 206 : 226), bh = small ? 62 : 66, bw = 340;
        // With a deck below there is room for it only beside the words.
        if (small && who is null) (bx, by, bh, bw) = (right ? x + 330 : x + w - 570, y + 86, 58, 240);
        bool plays = state.LanePlayers.Any(q => q?.Id == me.Id);
        if (who is null) p.Button($"LaneSeat_{player}", !plays ? "Sit here" : small && me.Place.Team == side ? "Move here" : "Change sides", bx, by, bw, bh, () => _lobby.PickPlace(LobbyState.LaneSeat(player)), small ? 26 : 32, Paper.Blue);
        else if (mine) p.Button("LaneGetUp", "Watch instead", bx, by, 340, bh, () => _lobby.PickPlace(LobbyState.NoSeat), 30, Paper.Purple, tip: "Give your place away");
        if (who is null && _host is not null && !small)
            for (int i = 0; i < 3; i++)
            {
                var one = (Difficulty)i;
                p.Button($"LaneLobbyLevel_{one}", one.ToString(), (right ? x + w - 40 - 414 : x + 40) + i * 138, y + 284, 130, 56, () => _host.SetLaneDifficulty(one), 25, one == state.Difficulty ? Paper.Chosen : Paper.Purple, chosen: one == state.Difficulty);
            }
    }

    /// <summary>What a deck holds, small: monsters, guards and side spells. The mouse says more.</summary>
    private void Preview(Paper p, int player, LaneDeck deck, double x, double y, double w, bool small)
    {
        var pack = _lobby.LaneCardsPack;
        int at = 0;
        void Tile(double tx, double ty, double tw, double th, string art, string school, string paper, int? cost, string tip)
        {
            p.Sheet(tx, ty, tw, th, paper, line: 2.4, lift: 3, seed: at);
            p.Art(art, Palette.SchoolColour(school), tx + tw / 2, ty + th - 8, tw - 12, th - 16);
            if (cost is { } c)
            {
                p.Draw(on => PaperLook.Disc(on, tx + 13, ty + 13, 12, "#f0a21c"));
                p.Text($"{c}", tx + 13, ty + 19, 17, align: .5);
            }
            p.Spot($"LaneSeen_{player}_{at++}", tx, ty, tw, th, null, tip);
        }
        static string Moves(IEnumerable<LaneMove> all) => string.Join('\n', all.Select(m => $"{m.Spell.Name}: {m.Signs}"));
        void Monsters(double tx, double ty, double step, double th)
        {
            foreach (string id in deck.Monsters)
            {
                var kind = pack.Characters.First(c => c.Id == id);
                var card = LaneCards.Of(id);
                Tile(tx, ty, step - 6, th, RunFoes.DrawingOf(id, kind.Roguelike?.Looks), kind.Build.SchoolId, "#fff6dc", card.Cost, $"{kind.Build.Name}\n{LaneLook.KindName(card.Kind)}, {card.Health}\u00a0{{heal}} {card.Damage}\u00a0{{damage}}\n{Moves(LaneWords.Of(pack, card))}");
                tx += step;
            }
        }
        // The guards with their names: in a team the one guard stands beside its wizard (user: "dont forget to show minion too").
        void Guards()
        {
            foreach (var (id, i) in deck.Guards.Select((g, i) => (g, i)))
            {
                var kind = pack.Minions.First(m => m.Id == id);
                string colour = Palette.SchoolColour(kind.SchoolId), tip = $"{kind.Name}\nMinion, {LanePack.GuardHealth(kind)}\u00a0{{heal}}\n{Moves(LaneWords.Of(kind))}";
                if (small)
                {
                    double gx = LaneMatch.SideOf(player) == 1 ? x + 60 : x + w - 60;
                    p.Art(id, colour, gx, y - 36, 118, 96, flip: LaneMatch.SideOf(player) == 1);
                    p.Line(kind.Name, gx, y - 12, 18, 170, align: .5);
                    p.Spot($"LaneSeen_{player}_guard", gx - 70, y - 134, 140, 126, null, tip);
                    continue;
                }
                double tx = x + i * 164;
                p.Sheet(tx, y + 90, 158, 62, "#e8dcf8", line: 2.4, lift: 3, seed: 20 + i);
                p.Art(id, colour, tx + 38, y + 146, 64, 50);
                p.Text(kind.Name, tx + 74, y + 114, 16, room: 78, lines: 2);
                p.Spot($"LaneSeen_{player}_guard{i}", tx, y + 90, 158, 62, null, tip);
            }
        }
        void Spells(double tx, double ty, double step, double th)
        {
            foreach (string id in deck.Spells)
            {
                var spell = pack.AnySpell(id)!;
                Tile(tx, ty, step - 6, th, id, spell.SchoolId, LaneSpells.Of(id).Harms ? "#ffe0d8" : "#e4f4d8", null, $"{spell.Name}\n{LaneWords.Signs(LaneSpells.Of(id).Of(pack))}");
                tx += step;
            }
        }
        if (small)
        {
            Monsters(x, y, 66, 76);
            Spells(x + w - 6 * 47 + 6, y + 8, 47, 62);
        }
        else
        {
            Monsters(x, y, (w + 6) / LaneCards.DeckSize, 84);
            Spells(x + w - 6 * 60 + 6, y + 90, 60, 62);
        }
        Guards();
    }

    private void Mine(Paper p, LobbyPerson me)
    {
        const double x = 36, y = 656, w = 1220;
        p.Page(x, y, w, 396, ruled: 0);
        p.Title("Your deck", x + 30, y + 20, 42);
        p.Button("LaneLobbyDeck", "Change my deck", x + w - 330, y + 18, 300, 62, () => DeckWanted?.Invoke(), 27, Paper.Blue, me.InDuel ? "You are in the match." : null, tip: null);
        var pack = _lobby.LaneCardsPack;
        for (int i = 0; i < _deck.Spells.Count; i++)
        {
            var spell = pack.AnySpell(_deck.Spells[i])!;
            double sx = x + 300 + i * 92;
            p.Sheet(sx, y + 16, 84, 66, LaneSpells.Of(spell.Id).Harms ? "#ffe0d8" : "#e4f4d8", line: 2.4, lift: 3, seed: i);
            p.Art(spell.Id, Palette.SchoolColour(spell.SchoolId), sx + 42, y + 76, 72, 54);
            p.Spot($"LaneMine_{i}", sx, y + 16, 84, 66, null, $"{spell.Name}\n{LaneWords.Signs(LaneSpells.Of(spell.Id).Of(pack))}");
        }
        double step = (w - 48) / LaneCards.DeckSize;
        for (int i = 0; i < _deck.Monsters.Count; i++)
        {
            string id = _deck.Monsters[i];
            var kind = pack.Characters.First(c => c.Id == id);
            double cx = x + 24 + step * (i + .5);
            p.Sheet(cx - step / 2 + 5, y + 96, step - 10, 176, "#fff6dc", line: 2.8, lift: 4, seed: i);
            p.Art(RunFoes.DrawingOf(id, kind.Roguelike?.Looks), Palette.SchoolColour(kind.Build.SchoolId), cx, y + 218, step - 26, 108);
            double dx = cx - step / 2 + 26;
            p.Draw(on => PaperLook.Disc(on, dx, y + 116, 19, "#f0a21c"));
            p.Text($"{LaneCards.Of(id).Cost}", dx, y + 124, 24, align: .5);
            p.Text(kind.Build.Name, cx, y + 238, 18, align: .5, room: step - 22, lines: 2);
        }
        double left = x + 24;
        var state = _lobby.State;
        var brought = state.LaneTeams ? _deck.ForTeam() : _deck;
        for (int i = 0; i < brought.Guards.Count; i++, left += (w - 48) / 3)
        {
            var kind = pack.Minions.First(m => m.Id == brought.Guards[i]);
            p.Sheet(left + 5, y + 284, (w - 48) / 3 - 10, 96, "#e8dcf8", line: 2.8, lift: 4, seed: i + 3);
            p.Art(kind.Id, Palette.SchoolColour(kind.SchoolId), left + 60, y + 370, 84, 80);
            p.Line(kind.Name, left + 116, y + 326, 23, (w - 48) / 3 - 132);
            p.Line($"Minion, {LanePack.GuardHealth(kind)} health", left + 116, y + 358, 19, (w - 48) / 3 - 132, Paper.Quiet, bold: false);
        }
        int pips = brought.FirstPips(pack, state.LaneTeams, state.LaneSaved) / LaneRules.Pip;
        if (brought.Guards.Count == 0) p.Text($"No minion. {pips} pips to start.", x + 34, y + 338, 24, Paper.Bad, room: w - 60);
        else if (brought.Guards.Count < 3) p.Text($"{pips} pips to start", left + 20, y + 338, 24, Paper.Quiet, room: x + w - left - 40);
    }

    private void Go(Paper p, LobbyState state, LobbyPerson me, string host)
    {
        const double x = 1276, y = 656, w = 608;
        p.Page(x, y, w, 396, ruled: 0);
        Rules(p, state, x + 30, y + 146, w - 60);
        bool plays = state.LanePlayers.Any(q => q?.Id == me.Id);
        string? why = state.WhyNotStartLanes();
        if (state.LanesOn is not null && !me.InDuel) p.Button("LaneWatch", "Watch the match", x + 30, y + 28, w - 60, 112, _lobby.WatchLanes, 44, Paper.Green);
        else if (_host is not null) p.Button("LaneStart", "Start", x + 30, y + 28, w - 60, 112, () => StartWanted?.Invoke(), 54, whyNot: why);
        else p.Button("LaneReady", !plays ? "You watch" : me.Ready ? "Ready!" : "I am ready", x + 30, y + 28, w - 60, 112, () => _lobby.SetReady(!me.Ready), 50, me.Ready ? Paper.Green : Paper.Red, plays ? me.InDuel ? "You are in the match." : null : "You watch this match.");
        p.Text(_note ?? (_host is null && plays && !me.Ready && !me.InDuel ? "Say when you are ready." : why ?? (_host is not null ? "Start when you like." : $"Waiting for {host} to start.")), x + w / 2, y + 254, 22, align: .5, room: w - 60, lines: 2);
        var watch = state.People.Where(q => state.LanePlayers.All(s => s?.Id != q.Id)).Select(q => q.Name).ToArray();
        p.Text(watch.Length == 0 ? "Nobody watches." : $"Watching: {string.Join(", ", watch)}", x + 30, y + 312, 20, Paper.Quiet, bold: false, room: w - 60, lines: 1);
        LobbyPages.News(p, TopOf("", _lobby), x + 30, y + 330, w - 60, 56, sheet: false);
    }

    /// <summary>One or two on each side, the computers' level in a team, and what becomes of guard points that are not spent. The host chooses, everybody sees it.</summary>
    private void Rules(Paper p, LobbyState state, double x, double y, double w)
    {
        string? not = _host is null ? "The host chooses this." : state.LanesOn is not null ? "The match is on." : null;
        for (int i = 0; i < 2; i++)
        {
            bool teams = i == 1;
            p.Button(teams ? "LaneTwo" : "LaneOne", teams ? "2 v 2" : "1 v 1", x + i * 126, y, 118, 50, () => _host?.SetLaneTeams(teams), 25, teams == state.LaneTeams ? Paper.Chosen : Paper.Purple, teams == state.LaneTeams ? null : not, chosen: teams == state.LaneTeams,
                tip: teams ? "Two on each side, one minion each" : "One on each side, up to three minions");
        }
        if (!state.LaneTeams)
            p.Button("LaneSaved", $"Unspent points: {(state.LaneSaved ? "pips" : "lost")}", x + 264, y, w - 264, 50, () => _host?.SetLaneSaved(!state.LaneSaved), 21, state.LaneSaved ? Paper.Chosen : Paper.Purple, not, chosen: state.LaneSaved, tip: "Points you do not spend become pips.");
        else
            for (int i = 0; i < 3; i++)
            {
                var one = (Difficulty)i;
                p.Button($"LaneLobbyLevel_{one}", one.ToString(), x + 264 + i * 96, y, 90, 50, () => _host?.SetLaneDifficulty(one), 20, one == state.Difficulty ? Paper.Chosen : Paper.Purple, one == state.Difficulty ? null : not, chosen: one == state.Difficulty, tip: "The computer");
            }
    }
}
