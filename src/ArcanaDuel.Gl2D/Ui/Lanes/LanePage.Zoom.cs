using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A small duel close up (user, 2026-12-29: "people could zoom in if they want"): a sheet over the middle of the board, which goes on behind it. It steps aside while a monster is picked, so that the lanes can be clicked; with a side spell it stays, and a click on a figure throws it there.
/// </summary>
internal sealed partial class LanePage
{
    private const double SheetW = 1220, SheetTop = 178, SheetH = 690, FigureSize = 1.7;
    private readonly List<Number> _near = new();
    private readonly HashSet<(int Id, int Side)> _large = new();            // asked for in the large size already

    /// <summary>The duel that is seen close up.</summary>
    internal int? Zoomed { get; private set; }

    internal void ZoomTo(LaneFight? f)
    {
        if (f is null || Busy || IsOver) return;
        Zoomed = f.Id;
        _near.Clear();
        Sound?.Invoke(Sfx.CardPicked, null);
    }

    /// <summary>Everybody in a duel and where they stand on the sheet: mine (side 0) below, theirs above.</summary>
    internal IReadOnlyList<(int Id, int Side, double X, double Y)> CloseUp(LaneFight f)
    {
        var all = f.Places.Where(p => p.Inside && Match.Monster(p.Id) is not null).Select(p => Put(p.Id, Seen(p.Side), p.Place)).ToList();
        if (f.Wizard is { } side)
        {
            all.AddRange(Match.Defenders(side).Select(d => Put(d.Id, Seen(side), HomePlace(d.Id))));
        }
        return all;
        (int, int, double, double) Put(int id, int seen, int place)
        {
            var (x, y) = ZoomPlace(seen, place);
            return (id, seen, x, y);
        }
    }

    private (double X, double Y) ZoomPlace(int seen, int place) => (Kit.W / 2 + place switch { 0 => -92, 1 => 92, 2 => -276, _ => 276 }, place < 2 ? seen == 0 ? 742 : 462 : seen == 0 ? 690 : 512);

    private (double X, double Y)? Near(LaneFight f, int id)
    {
        foreach (var c in CloseUp(f)) if (c.Id == id) return (c.X, c.Y);
        return null;
    }

    /// <summary>The duel whose close-up is on the screen now.</summary>
    private LaneFight? Near() => Zoomed is { } id && (_picked is null || Throws) && !IsOver ? Match.Fights.FirstOrDefault(d => d.Id == id) : null;

    private void DrawZoom()
    {
        if (Near() is not { } f) return;
        var on = Kit.On;
        double left = Kit.W / 2 - SheetW / 2, middle = Kit.W / 2;
        Kit.Cover();
        Kit.Spot("ZoomAway", 0, 0, Kit.W, HandTop - 30, () => Zoomed = null);
        Kit.Sheet(left, SheetTop, SheetW, SheetH, PaperLook.Pale, tape: 2, lift: 14);
        Kit.Spot("ZoomSheet", left, SheetTop, SheetW, SheetH, () => { if (Throws) PlayInto(f.Id); });
        _look.Floor(middle, 594, 380, 136);

        var round = f.Now is { Casts.Count: > 0 } now ? now : null;
        double at = round is null ? 0 : Part(f) * round.Casts.Count;
        int cast = round is null ? 0 : Math.Min((int)at, round.Casts.Count - 1);
        double t = at - cast;

        var places = CloseUp(f);
        foreach (var (who, side, _, _) in places) if (who > 0 && _large.Add((who, side))) _look.Ask(Match.Monster(who)!.Card.Id, FigureSize, back: side == 0);
        foreach (var (side, place) in OutOf(f)) { var (x, y) = ZoomPlace(Seen(side), place); _look.Cross(x, y, FigureSize); }
        foreach (var (who, side, x, y) in places.OrderBy(p => p.Y)) Figure(f, who, side, x, y);
        foreach (var (who, side, x, y) in places)
        {
            if (Throws && ShownHealth(f, who) > 0) Kit.Spot($"Near_{who}", x - 78, y - 160, 156, 190, () => PlayInto(f.Id, who));
            int health = ShownHealth(f, who), most = who > 0 ? Match.Monster(who)!.MaxHealth : Match.Defender(who).MaxHealth;
            double bar = side == 0 ? y + 16 : y - 176;
            if (health > 0) _look.Bar(x, bar, 118, 15, 1.24, health, most, side);
            if (side == 0)
            {
                // The stones of the ring lie behind the names of the outer ones.
                double wide = Math.Min(178, on.TextWide(NameOfFighter(who), 19)) + 16;
                PaperLook.Box(on, x - wide / 2, bar + 22, wide, 48, 10, "#fffaf0e6", "#00000000", 0);
            }
            Kit.Line(NameOfFighter(who), x, side == 0 ? bar + 42 : bar - 10, 19, align: .5, room: 178);
            Kit.Line(health > 0 ? $"{health}" : "down", x, side == 0 ? bar + 64 : bar - 32, 18, health > 0 ? CareerInk : BadInk, .5);
        }

        Kit.Heading(f.Wizard is { } w ? $"{Whose(w)} wizard" : LaneNames[f.Lane], left + 34, SheetTop + 26, 30, room: 230);
        Kit.Line(f.Round == 0 ? "It begins" : $"Round {f.Round}", left + 34, SheetTop + 92, 24, QuietInk);
        Kit.Button("ZoomClose", "Back", left + SheetW - 172, SheetTop + 24, 144, 52, () => Zoomed = null, colour: PaperLook.Purple);

        if (round is not null)
        {
            var one = round.Casts[cast];
            if ((one.Thrower is null ? _look.SpellOf(one.SpellId) : _look.SideSpell(one.SpellId)) is { } spell)
            {
                Kit.Card(spell, left + 30, SheetTop + 206, 1.05, dim: t >= Lands && !one.Landed);
                Kit.Line(NameOf(one), left + 30 + 1.05 * Lookup / 2, SheetTop + 190, 20, align: .5, room: 200);
            }
            // The spell goes from whoever casts it to whom it is for.
            if (t < 1 && (one.Thrower is { } thrower ? (Kit.W / 2, Seen(thrower) == 0 ? 860 : 420) : Near(f, one.Who)) is { } from)
            {
                var goals = one.On.Select(o => Near(f, o)).OfType<(double X, double Y)>().DefaultIfEmpty(from).ToArray();
                double go = Math.Clamp((t - .15) / (Lands - .15), 0, 1), leave = t > .82 ? (1 - t) / .18 : 1;
                go = go * go * (3 - 2 * go);
                foreach (var to in goals)
                {
                    on.Push(from.X + (to.X - from.X) * go, from.Y - 90 + (to.Y - from.Y) * go, 1, 0, leave);
                    _look.Spell(one.SpellId, 0, 0, .9, Math.Min(1, t * 5), t < Lands || one.Landed);
                    if (t >= Lands && !one.Landed) on.Words(one.Thrower is null ? "Fizzle" : "Blocked", 0, -14, 30, Inked.Grey);
                    on.Pop();
                    if (!one.Landed) break;
                }
            }
            // Only what has begun: the rest of the round is not told.
            double line = SheetTop + 132;
            for (int i = Math.Max(0, cast - 5); i <= cast; i++, line += 66)
            {
                var said = round.Casts[i];
                bool over = i < cast || t >= Lands;
                Kit.Line(NameOf(said), left + SheetW - 226, line, 18, QuietInk, room: 200);
                Kit.Line((_look.SpellOf(said.SpellId)?.Name ?? "") + (over && !said.Landed ? (said.Thrower is null ? " (fizzled)" : " (blocked)") : ""), left + SheetW - 226, line + 25, 21, over && !said.Landed ? QuietInk : CareerInk, room: 200);
            }
        }
        double next = left + 76;
        int waiting = f.Waiting.Count();
        foreach (var hangs in f.Waiting)
        {
            _look.Spell(hangs.Spell, next, SheetTop + SheetH - 84 + Math.Sin(Kit.Time * 4 + next) * 4, .6, 1, true);
            next += waiting <= 2 ? 92 : 160.0 / (waiting - 1);       // never over whoever stands on the left
        }
        if (next > left + 76) Kit.Line("Next round", left + 34, SheetTop + SheetH - 26, 20, QuietInk);
        if (Throws) Kit.Line($"Click whom it is for: {Match.Side(_me).Spells[_picked!.Value - LaneRules.Hand].For.ToLowerInvariant()}", middle, SheetTop + 42, 24, BadInk, .5, room: 560);
        foreach (var n in _near)
        {
            double part = (Kit.Time - n.From) / 1.1;
            on.Push(n.X, n.Y - 50 * part, 1.5, 0, Math.Min(1, 2.2 - 2.2 * part));
            _look.Flying(n.Text, 0, 0, n.Heals);
            on.Pop();
        }
    }

    private void Figure(LaneFight f, int id, int side, double x, double y)
    {
        double casts = Casting(f, id), hop = casts * 22;
        int health = ShownHealth(f, id);
        _look.Ring(x, y, FigureSize, side);
        if (id > 0) { if (Match.Monster(id) is { } m) _look.Monster(m.Card.Id, x, y, FigureSize, back: side == 0, hop: hop, dim: health == 0, lighter: health == 0 ? .4 : 0); }
        else if (Match.Defender(id).Minion is { } minion) _look.Guard(minion, x, y, FigureSize, side == 0, hop, down: health == 0);
        else Kit.Wizard(Match.Side(LaneMatch.PlayerOf(id)).Deck.School, "", x, y, FigureSize * .62, left: side == 1, hop: hop, pose: health == 0 ? "down" : side == 0 ? "back" : casts > .2 ? "cast" : "stand");
        if (health == 0) _look.Cross(x, y - 6, FigureSize);
    }

    private string NameOf(LaneCast cast) => cast.Thrower is { } side ? !Watches && side == Mine ? Match.IsTeams ? "Your team" : "You" : Watches || IsOnline ? TeamName(side) : "The enemy" : NameOfFighter(cast.Who);
    private string NameOfFighter(int id) => id > 0 ? Match.Monster(id) is { } m ? _look.NameOf(m.Card.Id) : ""
        : Match.Defender(id).Minion is { } guard ? _look.Minion(guard).Name : $"{Of(LaneMatch.PlayerOf(id))} wizard";

    private static readonly string[] LaneNames = ["Left lane", "Middle lane", "Right lane"];
    private const double Lookup = App.Logic.Career.CareerKit.CardW;
    private const string CareerInk = App.Logic.Career.CareerKit.Ink, QuietInk = App.Logic.Career.CareerKit.Quiet, BadInk = App.Logic.Career.CareerKit.Bad;
}
