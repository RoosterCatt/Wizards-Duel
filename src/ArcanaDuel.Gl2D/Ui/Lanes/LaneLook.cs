using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Lanes;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Where things stand on the tilted board of Monster Lanes, and how monsters, guards and cards are drawn. Units are those of <see cref="CareerKit"/>: the screen is 1080 high.</summary>
/// <param name="place">The island the match is on.</param>
internal sealed class LaneLook(CareerKit kit, ContentPack pack, Place? place = null)
{
    /// <summary>Mine blue and smooth, the enemy's orange with spikes: never told apart by the colour alone (Inkwell's plan).</summary>
    public const string Mine = "#2f8fd8", Theirs = "#f07a1c";
    public const double Near = 720, Far = 248, LaneWide = 418;

    private readonly Dictionary<string, CharacterDef> _who = pack.Characters.ToDictionary(c => c.Id);
    private readonly Dictionary<string, MinionKind> _minions = pack.Minions.ToDictionary(m => m.Id);
    private readonly Dictionary<string, string?> _colours = new();

    public static string SideColour(int side) => side == 0 ? Mine : Theirs;
    /// <summary>How large things are at this part of the way, 1 = nearest.</summary>
    private static double Deep(double along) => 1 / (1 + .42 * along);

    /// <summary>The middles of the two rings the wizards stand in, on the screen.</summary>
    public const double MyRing = 822, TheirRing = 124;

    /// <summary>
    /// How far the lanes left and right are from the middle one here, in <see cref="LaneWide"/>: they bow outwards and run together into both rings (user, 2026-12-29: "Can we curve the lanes a bit ... so it looks like
    /// it leads into the wizards").
    /// </summary>
    public static double Bow(double along)
    {
        // As wide on the screen in the upper half as in the lower one, or the bend before my ring would be too sharp.
        return 428 / (LaneWide * Deep(along)) * Math.Max(0, 1 - Math.Pow(FromMiddle(along), 2.5));
    }

    /// <summary>Half a lane here, in units of the ground: slimmer to the rings, so that each lane goes under them by itself (user, 2026-12-29: "make the roads go under each wizards Duel circle ... so it looks seamless").</summary>
    public static double Half(double along) => 150 - 92 * Math.Min(1, FromMiddle(along) * FromMiddle(along));

    /// <summary>0 half way between the rings on the screen, 1 in the middle of one.</summary>
    private static double FromMiddle(double along) => Math.Abs(Near - (Near - Far) * 1.42 * along * Deep(along) - (MyRing + TheirRing) / 2) / ((MyRing - TheirRing) / 2);

    /// <summary>A place on the board. <paramref name="along"/>: 0 at my end, 1 at the other; <paramref name="lane"/>: 0 to 2, 1.5 = between the middle and the right one.</summary>
    public (double X, double Y, double Size) At(double lane, double along)
    {
        double k = Deep(along);
        return (kit.W / 2 + (lane - 1) * LaneWide * Bow(along) * k, Near - (Near - Far) * 1.42 * along * k, 1.24 * k);
    }

    /// <summary>Where a monster or guard of a duel stands round its middle: four abreast, the first two in the middle.</summary>
    public static (double X, double Y) Place(int place, bool below, double size) => ((place switch { 0 => -44, 1 => 44, 2 => -130, _ => 130 }) * size, (below ? 64 : -50) * size);

    /// <summary>The four places beside a wizard: the wizard in the middle. In a team two wizards, and a guard on both sides of them.</summary>
    public (double X, double Y, double Size) Home(int side, int place, bool team = false)
    {
        double x = team ? place switch { 0 => -64, 1 => 64, 2 => -178, _ => 178 } : place switch { 0 => 0, 1 => -118, 2 => 118, _ => -214 }, k = side == 0 ? 1.2 : .86;
        return (kit.W / 2 + x * k, side == 0 ? 848 : 94, k);
    }

    /// <summary>Where the monsters stand that attack the wizard of this side.</summary>
    public (double X, double Y, double Size) Attack(int side, int place)
    {
        double x = place switch { 0 => -60, 1 => 60, 2 => -176, _ => 176 }, k = side == 0 ? 1.24 : .9;
        return (kit.W / 2 + x * k, side == 0 ? 764 : 172, k);
    }

    public static string KindName(LaneKind kind) => kind switch { LaneKind.Attack => "Attack", LaneKind.Defend => "Defender", LaneKind.Heal => "Healer", LaneKind.Support => "Support", _ => "Boss" };
    /// <summary>What a monster of this kind does besides hitting (user, 2026-12-29: "defenders shield, healers heal, support makes others do more damage").</summary>
    public static string KindDoes(LaneKind kind) => kind switch
    {
        LaneKind.Attack => "It only hits, and it has the most ways to.",
        LaneKind.Defend => "It shields its friends, then hits.",
        LaneKind.Heal => "It heals its friends, then hits.",
        LaneKind.Support => "Friends hit harder, enemies take more.",
        _ => "It hits everybody at once, and helps only itself.",
    };
    /// <summary>The sign of a kind, with its middle there.</summary>
    public void Kind(LaneKind kind, double x, double y, double k = 1, bool dim = false)
    {
        PaperLook.Disc(kit.On, x, y, 19 * k, dim ? "#c9bda6" : "#fffaf0", PaperLook.Ink, 2.6 * k);
        kit.On.Piece($"sign.kind-{kind.ToString().ToLowerInvariant()}", "#d8432a", x, y, .62 * k, new Placed(Dim: dim));
    }

    public string NameOf(string id) => _who[id].Build.Name;
    public string SchoolOf(string id) => _who[id].Build.SchoolId;
    public MinionKind Minion(string id) => _minions[id];
    public Spell? SpellOf(string id) => pack.AnySpell(id);

    /// <summary>A monster in this size soon: it is painted beside the game.</summary>
    public void Ask(string id, double size, bool back)
    {
        string name = RunFoes.DrawingOf(id, _who[id].Roguelike?.Looks);
        kit.On.Ask(back && ArtBook.Game.Has(name + ".back") ? name + ".back" : name, Palette.SchoolColour(SchoolOf(id)), size);
    }

    /// <summary>The ground of a duel seen close up.</summary>
    public void Floor(double x, double y, double rx, double ry)
    {
        kit.On.Push(x, y);
        if (!Stones(rx, ry, face: true)) kit.On.Shape(Oval(rx, ry), "#2a123033", "#a8683a", 4);
        kit.On.Pop();
    }

    public void Monster(string id, double x, double y, double size, bool back, double hop = 0, double turn = 0, bool dim = false, double lighter = 0)
    {
        string name = RunFoes.DrawingOf(id, _who[id].Roguelike?.Looks);
        kit.Creature(back && ArtBook.Game.Has(name + ".back") ? name + ".back" : name, SchoolOf(id), x, y, size, left: !back, hop: hop, turn: turn, dim: dim, lighter: lighter);
    }

    public void Guard(string id, double x, double y, double size, bool mine, double hop = 0, bool down = false) =>
        kit.Creature(mine && ArtBook.Game.Has(id + ".back") ? id + ".back" : id, Minion(id).SchoolId, x, y, size, left: !mine, hop: hop, turn: down ? 80 : 0, dim: down, lighter: down ? .5 : 0);

    /// <summary>Shapes are cut out anew for every size, so whoever grows on the way does it in steps: a new size in every picture made the game stop for a moment every two seconds.</summary>
    public static double Step(double size) => Math.Round(size * 16) / 16;

    /// <summary>The ring under somebody's feet.</summary>
    public void Ring(double x, double y, double size, int side)
    {
        var on = kit.On;
        on.Push(x, y, Step(size));
        if (side == 0) on.Shape(Smooth, "#2f8fd855", Mine, 4);
        else on.Shape(Spikes, "#f07a1c55", Theirs, 3.4);
        on.Pop();
    }

    private static readonly string Smooth = Oval(38, 11), Spikes = Star(41, 13, 14);

    public static string Oval(double rx, double ry) => FormattableString.Invariant($"M{-rx} 0 A{rx} {ry} 0 1 1 {rx} 0 A{rx} {ry} 0 1 1 {-rx} 0 Z");

    private static string Star(double rx, double ry, int many) => "M" + string.Join(" L", Enumerable.Range(0, many * 2).Select(i =>
    {
        double a = i * Math.PI / many, k = i % 2 == 0 ? 1 : .78;
        return FormattableString.Invariant($"{Math.Round(rx * k * Math.Cos(a), 1)} {Math.Round(ry * k * Math.Sin(a), 1)}");
    })) + " Z";

    /// <summary>A health bar with its middle there.</summary>
    public void Bar(double x, double y, double wide, double high, double size, int health, int most, int side)
    {
        double k = Step(size);
        kit.On.Push(x - wide * k / 2, y, k);
        PaperLook.Bar(kit.On, 0, 0, wide, high, most <= 0 ? 0 : Math.Round(health / (double)most, 2), SideColour(side));
        kit.On.Pop();
    }

    /// <summary>The spell of a small duel as one large picture.</summary>
    /// <param name="pop">How far it has come out, 0 to 1: only the picture grows, the glow keeps its size.</param>
    public void Spell(string id, double x, double y, double size, double pop, bool landed)
    {
        if (!_colours.TryGetValue(id, out string? colour)) _colours[id] = colour = pack.AnySpell(id) is { } spell ? Palette.SchoolColour(spell.SchoolId) : null;
        if (colour is null) return;
        var on = kit.On;
        if (landed) Shine(x, y, size, colour, pop);
        on.Piece(id, colour, x - 60 * size * pop, y - 45 * size * pop, size * pop, new Placed(Dim: !landed, Lighter: landed ? 0 : .3));
    }

    /// <summary>The ground of a small duel.</summary>
    public void Circle(double x, double y, double size, double strength)
    {
        kit.On.Push(x, y, Step(size), 0, strength);
        if (!Stones(166, 74, face: true)) kit.On.Shape(Whole, "#2a123066", "#ffe27a", 4);
        kit.On.Pop();
    }

    /// <summary>The ring before a wizard, where the last duel is.</summary>
    public void HomeRing(int side)
    {
        kit.On.Push(kit.W / 2 - (side == 0 ? 22 : 12), side == 0 ? MyRing : TheirRing);
        if (side == 0) Stones(336, 108, face: false); else Stones(226, 68, face: false);
        kit.On.Pop();
    }

    /// <summary>The ring of a real duel with its middle here.</summary>
    private bool Stones(double rx, double ry, bool face)
    {
        double w = rx / CircleLayout.RadiusX, h = ry / CircleLayout.RadiusY;
        kit.On.Glow(0, ry * .12, rx * 1.2, ry * 1.35, "#1a0a20", .5);
        kit.On.Push(-w / 2, -h / 2);
        bool painted = DuelLook.Ring(kit.On, w, h, (place ?? Places.Square).Felt, wide: false, [], face);
        kit.On.Pop();
        return painted;
    }

    private static readonly string Whole = Oval(166, 74);

    private double _warm;

    /// <summary>Everything of a duel once, before the desk is drawn over it: the first duel of a match then has nothing to make.</summary>
    /// <param name="decks">Who may come and what they cast: painted beside the game.</param>
    public void Warm(params LaneDeck[] decks)
    {
        if (_warm == kit.Scale) return;
        _warm = kit.Scale;
        foreach (string id in decks.SelectMany(d => d.Monsters).Distinct())
        {
            string name = RunFoes.DrawingOf(id, _who[id].Roguelike?.Looks), colour = Palette.SchoolColour(SchoolOf(id));
            foreach (double size in new[] { .88, 1.24 }) { kit.On.Ask(name, colour, size); if (ArtBook.Game.Has(name + ".back")) kit.On.Ask(name + ".back", colour, size); }
        }
        var spells = decks.SelectMany(d => d.Monsters).SelectMany(m => _who[m].Build.Deck!.Cards.Select(c => c.SpellId))
            .Concat(decks.SelectMany(d => d.Guards).SelectMany(g => _minions[g].Ways.SelectMany(w => w).SelectMany(s => s.Spells).Select(s => s.Id)))
            .Concat(decks.SelectMany(d => d.Spells))
            .Concat(decks.SelectMany(d => pack.DeckById($"deck.wizard-{d.School}").Cards.Select(c => c.SpellId)));
        foreach (string id in spells.Distinct()) if (pack.AnySpell(id) is { } spell) kit.On.Ask(id, Palette.SchoolColour(spell.SchoolId), 1);
        for (double size = Step(.86); size <= Step(1.24); size += 1 / 16.0)
        {
            Circle(400, 300, size, .5);
            Circle(400, 300, size, 1);
            foreach (int side in new[] { 0, 1 }) { Ring(400, 300, size, side); Bar(400, 300, 66, 12, size, 1, 2, side); }
            foreach (string school in Palette.SchoolOrder) Shine(400, 300, size, Palette.SchoolColour(school), 1);
        }
        foreach (bool heals in new[] { true, false }) Flying("+-0123456789", 400, 300, heals);
        kit.On.Words("Fizzle", 400, 300, 26, Inked.Grey);
    }

    private void Shine(double x, double y, double size, string colour, double strength)
    {
        kit.On.Push(x, y, Step(size), 0, strength);
        kit.On.Glow(0, 0, 86, 66, ArtColours.Fresh(colour), .7);
        kit.On.Pop();
    }

    /// <summary>A number that flies up. Digit by digit: a word is painted anew for every text, a digit only once.</summary>
    public void Flying(string number, double x, double y, bool heals)
    {
        const double size = 23;
        var ink = new Inked(heals ? "#7dff8a" : "#ff5a4a");
        double at = x - number.Sum(c => Digit(c)) / 2;
        foreach (char c in number)
        {
            kit.On.Words(c.ToString(), at, y, size, ink, 0);
            at += Digit(c);
        }
        double Digit(char c) => _wide.TryGetValue(c, out double w) ? w : _wide[c] = kit.On.Wide(c.ToString(), size) + 1;
    }
    private readonly Dictionary<char, double> _wide = new();

    // ---- cards

    public const double CardW = 168, CardH = 170;

    /// <summary>A monster as a card: its picture, what it costs, its school, health and damage.</summary>
    public void Card(LaneCard card, double x, double y, double k = 1, bool dim = false, bool chosen = false, string? key = null, double lift = 0)
    {
        var on = kit.On;
        string school = SchoolOf(card.Id), colour = Palette.SchoolColour(school);
        on.Push(x, y - lift, k);
        PaperLook.Sheet(on, 0, 0, CardW, CardH, new SheetOf(PageLook.Tile(colour, chosen), Seed: 3, Edge: chosen ? PageLook.PosterChosen : null, Lift: chosen ? 12 : 6, Round: 14));
        on.Pop();
        on.Push(x, y - lift, k);
        PaperLook.Box(on, 10, 46, CardW - 20, 76, 10, dim ? "#d9cfc4" : "#fffaf0cc");
        string name = RunFoes.DrawingOf(card.Id, _who[card.Id].Roguelike?.Looks);
        on.Piece(name, colour, CardW / 2 - 60 * .92, 121 - 80 * .92, .92, new Placed(Dim: dim));
        Name(NameOf(card.Id), CardW / 2 + 16, CardW - 56);
        on.Piece("school." + school, ArtColours.Fresh(colour), CardW - 24, 106, .62, new Placed(dim));
        Cost(card.Cost, 20, 20, 21, dim);
        Kind(card.Kind, 24, 64, .84, dim);
        Fitted($"{card.Health} health", CardW / 2, 141, 19, CardW - 24);
        Fitted($"{card.Damage} power", CardW / 2, 161, 19, CardW - 24);
        if (key is not null)
        {
            PaperLook.Box(on, 10, 98, 24, 24, 6, "#2a1230cc");
            on.Text(key, 22, 117, 19, "#fff6e0", .5);
        }
        on.Pop();

        // A long name takes two lines.
        void Name(string text, double tx, double room)
        {
            const double size = 18;
            if (on.TextWide(text, size) <= room) { Fitted(text, tx, 30, size, room); return; }
            var words = text.Split(' ');
            int cut = Enumerable.Range(1, Math.Max(1, words.Length - 1)).MinBy(i => Math.Max(on.TextWide(string.Join(' ', words[..i]), size), on.TextWide(string.Join(' ', words[i..]), size)));
            Fitted(string.Join(' ', words[..cut]), tx, 21, size, room);
            Fitted(string.Join(' ', words[cut..]), tx, 40, size, room);
        }

        void Fitted(string text, double tx, double ty, double size, double room)
        {
            if (on.TextWide(text, size) is var wide && wide > room) size *= room / wide;
            on.Text(text, tx, ty, size, dim ? "#5a4c52" : CareerKit.Ink, .5);
        }
    }

    private readonly Dictionary<string, IReadOnlyList<LaneMove>> _moves = new();
    public const double AboutW = 500;
    private IReadOnlyList<LaneMove> Moves(LaneCard card) => _moves.TryGetValue(card.Id, out var all) ? all : _moves[card.Id] = LaneWords.Of(pack, card);
    public double AboutH(LaneCard card) => 150 + 50 * Moves(card).Count;

    /// <summary>Everything about a monster: its type, and each spell it casts by itself, with its own numbers.</summary>
    /// <param name="note">A line at the foot, as why it can not be taken.</param>
    public void About(LaneCard card, double x, double y, string? note = null)
    {
        var on = kit.On;
        kit.Sheet(x, y, AboutW, AboutH(card) + (note is null ? 0 : 34), PaperLook.Paper, tape: 1, lift: 16);
        Cost(card.Cost, x + 38, y + 42, 22);
        kit.Line(NameOf(card.Id), x + 72, y + 40, 25, room: AboutW - 250);
        kit.Line($"{card.Health} health, {card.Damage} power", x + 72, y + 66, 19, CareerKit.Quiet, room: AboutW - 250);
        Kind(card.Kind, x + AboutW - 150, y + 44, 1.05);
        kit.Line(KindName(card.Kind), x + AboutW - 122, y + 52, 23, room: 108);
        kit.Line(KindDoes(card.Kind), x + 24, y + 104, 19, room: AboutW - 48);
        double at = y + 118;
        foreach (var move in Moves(card))
        {
            on.Piece(move.Spell.Id, Palette.SchoolColour(move.Spell.SchoolId), x + 24, at + 2, .46, new Placed());
            Cost(move.Spell.PipCost, x + 98, at + 23, 13);
            kit.Line(move.Spell.Name, x + 122, at + 20, 19, room: AboutW - 200);
            kit.Line(move.Does, x + 122, at + 41, 17, CareerKit.Quiet, bold: false, room: AboutW - 146);
            kit.Line($"{move.Copies}x", x + AboutW - 24, at + 20, 18, CareerKit.Quiet, 1);
            at += 50;
        }
        if (note is not null) kit.Line(note, x + AboutW / 2, at + 26, 19, CareerKit.Bad, .5, room: AboutW - 48);
    }

    /// <summary>The place for <see cref="About"/> beside something on the page: on its right if there is room, else on its left, and always whole.</summary>
    public void AboutBeside(LaneCard card, double x, double y, double w, double h, string? note = null)
    {
        double high = AboutH(card) + (note is null ? 0 : 34), left = x + w + 14 + AboutW < kit.W - 8 ? x + w + 14 : Math.Max(8, x - 14 - AboutW);
        About(card, left, Math.Clamp(y + h / 2 - high / 2, 10, Math.Max(10, kit.H - high - 14)), note);
    }

    /// <summary>A card one does not own yet has a lock on it.</summary>
    public void Lock(double x, double y, double k = 1)
    {
        var on = kit.On;
        on.Push(x, y, k);
        PaperLook.Disc(on, 0, 0, 27, "#2a1230d8", "#ffe27a", 3);
        on.Shape("M-7 -3 L-7 -9 A7 7 0 0 1 7 -9 L7 -3", null, "#ffe9b0", 4);
        on.Shape("M-11 -3 L11 -3 L11 13 L-11 13 Z", "#f0a21c", "#2a1230", 2);
        on.Pop();
    }

    private readonly Dictionary<string, Spell> _side = new();
    /// <summary>A side spell as it is here, with its own numbers.</summary>
    public Spell SideSpell(string id) => _side.TryGetValue(id, out var spell) ? spell : _side[id] = LaneSpells.Of(id).Of(pack);

    /// <summary>The card of a side spell: as large as one of a monster, with a round edge at the top so that the two are told apart.</summary>
    public void SideCard(LaneSpell card, double x, double y, double k = 1, bool dim = false, bool chosen = false, string? key = null, double lift = 0)
    {
        var on = kit.On;
        var spell = SideSpell(card.Id);
        string colour = Palette.SchoolColour(spell.SchoolId);
        on.Push(x, y - lift, k);
        PaperLook.Sheet(on, 0, 0, CardW, CardH, new SheetOf(PageLook.Tile(colour, chosen), Seed: 5, Edge: chosen ? PageLook.PosterChosen : card.Harms ? "#c0392b" : "#2f9a4a", Lift: chosen ? 12 : 6, Round: 34));
        on.Pop();
        on.Push(x, y - lift, k);
        PaperLook.Box(on, 14, 46, CardW - 28, 78, 14, dim ? "#d9cfc4" : "#fffaf0cc");
        on.Piece(card.Id, colour, CardW / 2 - 60 * .82, 85 - 45 * .82, .82, new Placed(Dim: dim));
        string ink = dim ? "#5a4c52" : CareerKit.Ink;
        double size = 18, wide = on.TextWide(spell.Name, size), room = CardW - 58;
        if (wide > room) size *= Math.Max(.72, room / wide);
        if (on.TextWide(spell.Name, size) <= room) on.Text(spell.Name, CardW / 2 + 16, 30, size, ink, .5);
        else
        {
            var words = spell.Name.Split(' ');
            int cut = Enumerable.Range(1, Math.Max(1, words.Length - 1)).MinBy(i => Math.Max(on.TextWide(string.Join(' ', words[..i]), 17), on.TextWide(string.Join(' ', words[i..]), 17)));
            foreach (var (line, ty) in new[] { (string.Join(' ', words[..cut]), 21.0), (string.Join(' ', words[cut..]), 40.0) })
                on.Text(line, CardW / 2 + 16, ty, Math.Min(17, 17 * room / Math.Max(1, on.TextWide(line, 17))), ink, .5);
        }
        Cost(card.Cost, 22, 22, 21, dim);
        on.Text(card.Does, CardW / 2, 142, Math.Min(19, 19 * (CardW - 24) / Math.Max(1, on.TextWide(card.Does, 19))), ink, .5);
        on.Text(card.For, CardW / 2, 161, 17, dim ? ink : "#4a3040", .5);
        if (key is not null)
        {
            PaperLook.Box(on, 14, 98, 24, 24, 6, "#2a1230cc");
            on.Text(key, 26, 117, 19, "#fff6e0", .5);
        }
        on.Pop();
    }

    /// <summary>What it costs, in a gold pip.</summary>
    public void Cost(int cost, double x, double y, double r, bool dim = false)
    {
        var on = kit.On;
        PaperLook.Disc(on, x, y, r, dim ? "#c9bda6" : "#fff08a>#f0a21c", PaperLook.Ink, 3);
        on.Text($"{cost}", x, y + r * .42, r * 1.25, CareerKit.Ink, .5);
    }

    /// <summary>Ten pips, the last one filling.</summary>
    public void Pips(double x, double y, double step, int thousandths)
    {
        var on = kit.On;
        for (int i = 0; i < LaneRules.MostPips / LaneRules.Pip; i++)
        {
            double part = Math.Clamp(thousandths / (double)LaneRules.Pip - i, 0, 1), cx = x + i * step, r = step * .36;
            PaperLook.Disc(on, cx, y, r, "#3a2140", PaperLook.Ink, 3);
            if (part >= 1) PaperLook.Disc(on, cx, y, r - 2, "#fff08a>#f0a21c", "#8a4a10", 1.6);
            else if (part > 0) PaperLook.Disc(on, cx, y, Math.Round((r - 2) * Math.Sqrt(part), 1), "#c98a2a");
        }
    }

    // ---- the board

    private (double W, string Whole, string[] Lanes, string Lines)? _ground;
    private string[] _arrows = [];

    /// <summary>The ground: three lanes that get narrower to the far end. <paramref name="lit"/>: a card can go into these.</summary>
    public void Ground(Func<int, bool> lit, int over)
    {
        if (_ground?.W != kit.W)
        {
            // From one end to the other on the left and back on the right.
            string Strip(double left, double right, double more, double from, double to)
            {
                const int parts = 24;
                var points = Enumerable.Range(0, parts + 1).Select(i => Beside(left, from + (to - from) * i / parts, -1, more)).Concat(Enumerable.Range(0, parts + 1).Select(i => Beside(right, to - (to - from) * i / parts, 1, more)));
                return "M" + string.Join(" L", points.Select(p => FormattableString.Invariant($"{p.X:0.#} {p.Y:0.#}"))) + " Z";
            }
            (double X, double Y) Beside(double lane, double along, double by, double more = 0) { var (x, y, _) = At(lane, along); return (x + by * (Half(along) + more) * Deep(along), y); }
            var dashes = new List<string>();
            foreach (double between in new[] { .5, 1.5 })
                for (int i = 0; i < 12; i++)
                {
                    var (a, b) = (At(between, i / 12.0), At(between, (i + .55) / 12));
                    dashes.Add(FormattableString.Invariant($"M{a.X:0.#} {a.Y:0.#} L{b.X:0.#} {b.Y:0.#}"));
                }
            _ground = (kit.W, Strip(0, 2, 90, -.12, 1.3), Enumerable.Range(0, 3).Select(l => Strip(l, l, -14, .02, 1)).ToArray(), string.Join(" ", dashes));
            // Which way they walk.
            _arrows = Enumerable.Range(0, 3).Select(l => string.Join(" ", new[] { .2, .5, .8 }.Select(z =>
            {
                var (a, b, c) = (Beside(l, z - .025, -.34), Beside(l, z + .03, 0), Beside(l, z - .025, .34));
                return FormattableString.Invariant($"M{a.X:0.#} {a.Y:0.#} L{b.X:0.#} {b.Y:0.#} L{c.X:0.#} {c.Y:0.#}");
            }))).ToArray();
        }
        var on = kit.On;
        var (_, whole, lanes, lines) = _ground.Value;
        if (LaneBoard.Of((place ?? Places.Square).Id, kit.W, kit.Scale) is { } board) on.Photo(board, 0, 0, Math.Ceiling(kit.W), CareerKit.High);
        else
        {
            on.Shape(whole, "#4f8f4c>#7dbb5e", PaperLook.Ink, 6);
            foreach (string lane in lanes) on.Shape(lane, "#dcbf83", "#8a6a3a", 3);
            on.Shape(lines, null, "#3f7a3e", 5);
        }
        for (int i = 0; i < 3; i++)
        {
            if (!lit(i)) continue;
            on.Shape(lanes[i], i == over ? "#ffe05a80" : "#ffe05a40", i == over ? "#fffbe0" : "#ffe98a", i == over ? 7 : 4);
            on.Shape(_arrows[i], null, i == over ? "#fffbe0" : "#fff4b8a0", i == over ? 12 : 8);
        }
    }

    /// <summary>The lane under this point of the screen, or -1.</summary>
    public int LaneAt(double x, double y)
    {
        if (y > Near + 40 || y < Far - 40) return -1;
        // How far along that height is: the picture's own rule the other way round.
        double part = Math.Clamp((Near - y) / (Near - Far), 0, 1), along = part / (1.42 - .42 * part), k = Deep(along);
        double lane = (x - kit.W / 2) / (LaneWide * k * Bow(along)) + 1;
        return lane is > -.5 and < 2.5 ? (int)Math.Round(lane) : -1;
    }
}
