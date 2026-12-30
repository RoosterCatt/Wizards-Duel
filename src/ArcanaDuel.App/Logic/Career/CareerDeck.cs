using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Careers;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Play.Sound;

namespace ArcanaDuel.App.Logic.Career;

/// <summary>
/// The spell deck of a career as an open book (user, 2026-12-26, with a picture of the page they know): on the left the deck in small squares, one for every copy, with the empty ones that are still free, and under it the cards
/// the worn gear brings; the gold card at the top changes to the treasure cards. On the right the cards to choose from, six on a page, with the schools above and a dot for every copy that may go in.
/// A click on a card puts it in, a click on a square takes it out. Every change is written down at once.
/// </summary>
internal sealed class CareerDeck : CareerPage
{
    public const int Across = 3, Down = 2, PerPage = Across * Down;
    public const string All = "all";
    private const string EmptyDot = "#c23a2c", FullDot = "#ffd021", Line = "#3a1a16";

    private readonly CareerGame _game;
    /// <summary>What there was to choose from when the book was opened: a card that is taken out can always go in again.</summary>
    private readonly IReadOnlyDictionary<string, int> _pool;
    private readonly IReadOnlyList<Spell> _cards;
    private readonly HashSet<string> _new;
    private int _page;
    private bool _asks;
    private (Spell Spell, double Y)? _shown;

    public CareerDeck(CareerGame game)
    {
        _game = game;
        var run = game.Mine.Wizard;
        var deck = Runs.DeckForPack(run, game.Pack) ?? DeckRules.Ready(game.Pack, run.School, DuelFormat.PvE, run.Level).FirstOrDefault() ?? throw new InvalidOperationException($"There is no {run.School} deck.");
        if (!ReferenceEquals(deck, run.Deck)) game.Change(game.Mine with { Wizard = Runs.WithDeck(run, deck) });
        _pool = CareerSpells.Pool(game.Mine, game.Pack, deck);
        _new = run.NewCardIds.ToHashSet(StringComparer.Ordinal);
        var order = Tabs.ToList();
        _cards = _pool.Where(p => p.Value > 0).Select(p => game.Pack.AnySpell(p.Key)).Where(s => s is { GoesInDecks: true }).Select(s => s!)
            .OrderBy(s => order.IndexOf(s.SchoolId.ToLowerInvariant()) is >= 0 and var at ? at : 99).ThenBy(s => s.Level ?? 0).ThenBy(s => s.FullName, StringComparer.Ordinal).ToArray();
    }

    internal CareerGame Game => _game;
    public event Action? Closed;
    /// <summary>Another page of the backpack is wanted: the book is one of them.</summary>
    public event Action<CareerDoor>? PageWanted;
    public event Action<Sfx>? Sound;

    /// <summary>The signs over the cards: all of them, the seven schools, and the four that are no school.</summary>
    public static readonly IReadOnlyList<string> Tabs = Palette.SchoolOrder.Prepend(All).Concat(CareerSpells.Shelves).ToArray();

    public string Tab { get; private set; } = All;
    /// <summary>The treasure cards are open instead of the deck.</summary>
    public bool Treasure { get; private set; }
    /// <summary>Why the last click did nothing.</summary>
    public string Hint { get; private set; } = "";
    public Deck Deck => _game.Mine.Wizard.Deck!;
    public DeckLimits Limits => RunGear.Limits(_game.Mine.Wizard, _game.Pack);
    /// <summary>The cards of the open tab, on all its pages. One whose every copy is in the other pile is not among them.</summary>
    public IReadOnlyList<Spell> Shown
    {
        get
        {
            var now = (Deck, Tab, Treasure);
            if (_shownFor is null || !ReferenceEquals(_shownFor.Value.Deck, now.Deck) || _shownFor.Value.Tab != now.Tab || _shownFor.Value.Treasure != now.Treasure)
                (_shownFor, _tabCards) = (now, _cards.Where(s => (Tab == All || string.Equals(s.SchoolId, Tab, StringComparison.OrdinalIgnoreCase)) && Dots(s).Most > 0).ToArray());
            return _tabCards;
        }
    }
    private (Deck Deck, string Tab, bool Treasure)? _shownFor;
    private Spell[] _tabCards = Array.Empty<Spell>();
    public int Pages => Math.Max(1, (Shown.Count + PerPage - 1) / PerPage);

    // ---- what a click does

    /// <summary>Why no more of this card goes in, or null.</summary>
    public string? WhyNot(Spell spell)
    {
        if (Learned(spell)) return DeckRules.WhyNotAdd(Deck, spell, Treasure, Limits);
        int have = _pool.GetValueOrDefault(spell.Id), used = DeckRules.Copies(Deck, spell.Id, false) + DeckRules.Copies(Deck, spell.Id, true);
        return DeckRules.WhyNotAdd(Deck, spell, Treasure, Limits) ?? (used < have ? null : have == 1 ? "You have only one of this card." : $"You have only {have} of this card.");
    }

    /// <summary>A learned spell: only the main deck has a limit for its copies, the treasure cards take as many as there is room for (user, 2026-12-27).</summary>
    private bool Learned(Spell spell) => CareerSpells.IsTrained(_game.Mine, spell.Id);

    /// <summary>The dots beside a card: how many of it may be in the open pile, and how many are.</summary>
    public (int In, int Most) Dots(Spell spell)
    {
        if (Learned(spell)) return DeckRules.Copies(Deck, spell.Id, Treasure) is var now && Treasure ? (now, Limits.Treasure) : (now, Math.Max(now, DeckRules.CopyLimit(Deck, spell, Limits)));
        int have = _pool.GetValueOrDefault(spell.Id), here = DeckRules.Copies(Deck, spell.Id, Treasure), free = have - DeckRules.Copies(Deck, spell.Id, !Treasure);
        return (here, Math.Max(here, Treasure ? free : Math.Min(free, DeckRules.CopyLimit(Deck, spell, Limits))));
    }

    public void PutIn(Spell spell)
    {
        Hint = WhyNot(spell) ?? "";
        if (Hint.Length > 0) return;
        Take(DeckRules.Add(Deck, spell, Treasure, Limits));
        Sound?.Invoke(Sfx.CardPicked);
    }

    public void TakeOut(Spell spell)
    {
        Hint = "";
        if (DeckRules.Copies(Deck, spell.Id, Treasure) == 0) return;
        Take(DeckRules.Remove(Deck, spell.Id, Treasure));
        Sound?.Invoke(Sfx.CardBack);
    }

    public void OpenTab(string tab) => (Tab, _page, Hint) = (tab, 0, "");
    public void Turn(int by) => _page = Math.Clamp(_page + by, 0, Pages - 1);

    private void Take(Deck deck) => _game.Change(_game.Mine with { Wizard = Runs.WithDeck(_game.Mine.Wizard, deck) });

    private void Empty()
    {
        var run = Runs.ClearDeck(_game.Mine.Wizard, _game.Pack);
        _game.Change(_game.Mine with { Wizard = Runs.WithDeck(run, DeckRules.Clear(run.Deck ?? Deck)) });
        (_asks, Hint) = (false, "");
    }

    private void Done() => Leave(null);

    private void Leave(CareerDoor? to)
    {
        // The stars are for what is new since the book was open last.
        _game.Change(_game.Mine with { Wizard = Runs.ClearNewCards(_game.Mine.Wizard) });
        if (to is { } page) PageWanted?.Invoke(page);
        else Closed?.Invoke();
    }

    /// <summary>The pages of the backpack, with the same names as there; this one is its deck.</summary>
    private void Tabs_(double x, double y, double w)
    {
        double at = x;
        foreach (var (id, text, to) in new (string, string, CareerDoor?)[] { ("PageGear", "Gear", CareerDoor.Backpack), ("PageStats", "Stats", CareerDoor.Stats), ("PageDeck", "Deck", null), ("PageSettings", "Settings", CareerDoor.Settings), ("PageMap", "Map", CareerDoor.Map), ("PageSave", "Save", CareerDoor.Save) })
        {
            Kit.Button(id, text, at, y, 170, 50, () => { if (to is not null) Leave(to); }, colour: to is null ? "#d8432a" : PaperLook.Blue);
            at += 178;
        }
        Kit.Button("PageClose", "Close", x + w - 170, y, 170, 50, Done, colour: PaperLook.Purple);
    }

    public override void Wheel(int notches) => Turn(-Math.Sign(notches));

    protected override void KeyPressed(CareerKey key)
    {
        if (_asks) { if (key == CareerKey.Back) _asks = false; return; }
        if (key is CareerKey.Back or CareerKey.Spells) Done();
        else if (key == CareerKey.Bag) Leave(CareerDoor.Backpack);
        else if (key == CareerKey.Stats) Leave(CareerDoor.Stats);
        else if (key == CareerKey.Map) Leave(CareerDoor.Map);
        else if (key is CareerKey.Left or CareerKey.Right) Turn(key == CareerKey.Left ? -1 : 1);
    }

    // ---- the drawing

    protected override void Draw()
    {
        var on = Kit.On;
        _shown = null;
        PageLook.DeskOf(on, Kit.W, Kit.H);
        double w = Math.Min(1800, Kit.W - 48), h = Kit.H - 106, x = (Kit.W - w) / 2, y = 82, pw = (w - 76) / 2, py = y + 26, ph = h - 52;
        Tabs_(x + 10, 20, w - 20);
        PaperLook.Box(on, x + 6, y + 10, w, h, 26, "#1d0b22");
        PaperLook.Box(on, x, y, w, h, 26, "#6a2f22", Line, 5);
        PaperLook.Box(on, x + 10, y + 10, w - 20, h - 20, 18, null, "#d8a03a", 3);
        double left = x + 30, right = x + w - 30 - pw;
        foreach (double at in new[] { left, right }) PaperLook.Box(on, at, py, pw, ph, 12, "#fbeac4", Line, 3.5);
        PaperLook.Box(on, x + w / 2 - 8, py - 8, 16, ph + 16, 6, "#4a1c16", Line, 2);
        LeftPage(left + 20, py + 16, pw - 40, ph - 32);
        RightPage(right + 20, py + 16, pw - 40, ph - 32);
        if (_asks) Ask();
        else if (_shown is { } big) Big(big.Spell, right + 14, big.Y);
    }

    private void LeftPage(double x, double y, double w, double h)
    {
        var (on, limits, colour) = (Kit.On, Limits, Palette.SchoolColour(Deck.School));
        int count = DeckRules.Count(Deck, Treasure), most = Treasure ? limits.Treasure : limits.Cards;

        // The gold card, the name of the deck, and how full it is.
        Kit.Button("Treasure", "", x, y, 84, 76, () => (Treasure, Hint) = (!Treasure, ""), colour: Treasure ? PaperLook.Blue : PaperLook.Purple,
            tip: Treasure ? "Back to your main deck." : "Your treasure cards: drawn only when you ask for one in a duel, and gone once they are cast.");
        for (int i = 0; i < 3; i++)
        {
            on.Push(x + 42, y + 58, 1, -24 + i * 24);
            PaperLook.Box(on, -13, -44, 26, 38, 4, Treasure ? new[] { "#7ab8e8", "#e8876a", "#8ac878" }[i] : new[] { "#e8a820", "#ffc83a", "#ffe27a" }[i], Line, 2.4);
            on.Pop();
        }
        PaperLook.Box(on, x + 98, y + 4, w - 98, 68, 12, Treasure ? "#e8b43a" : Logic.PageLook.Tile(colour, false), Line, 3);
        string name = Treasure ? "Treasure cards" : RunGear.Worn(_game.Mine.Wizard, _game.Pack).FirstOrDefault(g => g.Slot == "deck")?.Name ?? "Your first deck";
        Kit.Heading(name, x + 116, y + 18, 32, room: w - 320);
        Kit.Line($"{count} of {most}", x + w - 18, y + 50, 30, count >= most ? CareerKit.Bad : CareerKit.Ink, 1);

        // Below: the cards of the worn gear, and the words.
        var items = RunGear.ItemCardSources(_game.Mine.Wizard, _game.Pack);
        const double foot = 66;
        int inRow = 10, copies = items.Sum(i => i.Copies);
        double cell = w / inRow, itemsHigh = Treasure ? 0 : 34 + 2 * cell;
        if (!Treasure) Items(items, x, y + h - foot - itemsHigh, w, inRow, cell, each: copies <= 2 * inRow);

        // The deck itself, as large as its squares fit.
        double top = y + 92, high = h - 92 - foot - itemsHigh - 12;
        int n = Math.Max(most, count);
        var (cols, side) = Enumerable.Range(8, 9).Select(c => (Cols: c, Side: Math.Min(100, Math.Min(w / c, high / Math.Ceiling(n / (double)c))))).MaxBy(g => g.Side);
        double off = (w - cols * side) / 2;
        var pile = DeckRules.Pile(Deck, Treasure).SelectMany(c => Enumerable.Repeat(c.SpellId, c.Copies)).ToArray();
        for (int i = 0; i < n; i++)
        {
            double cx = x + off + i % cols * side, cy = top + i / cols * side;
            if (i >= pile.Length || _game.Pack.AnySpell(pile[i]) is not { } spell) { PaperLook.Box(on, cx + 2.5, cy + 2.5, side - 5, side - 5, 7, Treasure ? "#f3dc9a" : "#ead3a2", "#c8a870", 2); continue; }
            Square($"Square_{i}", spell, cx, cy, side, () => TakeOut(spell), $"{spell.FullName}. Click to take one out.");
        }

        Kit.Button("Clear", "Clear", x, y + h - 54, 130, 54, () => _asks = true, DeckRules.Count(Deck, false) + DeckRules.Count(Deck, true) == 0 ? "There is nothing in the deck to clear." : null, PaperLook.Purple);
        bool bad = Hint.Length > 0;
        string words = bad ? Hint : Kit.Over?.Tip ?? "Click a card on the right to put it in, click a square to take it out.";
        double size = 20;
        while (size > 14 && Kit.WordsHigh(words, w - 156, size) > 56) size--;
        Kit.Words(words, x + 150, y + h - 54 + Math.Max(0, 54 - Kit.WordsHigh(words, w - 156, size)) / 2, w - 156, size, bad ? CareerKit.Bad : CareerKit.Quiet);
    }

    /// <summary>What the worn gear brings: no part of the deck and not counted. A click leaves a card out of the next fights, or puts it back.</summary>
    private void Items(IReadOnlyList<(Spell Spell, int Copies, Gear Piece)> items, double x, double y, double w, int inRow, double cell, bool each)
    {
        Kit.Line("Item cards from your gear", x + 4, y + 22, 21, CareerKit.Quiet);
        PaperLook.Box(Kit.On, x - 4, y + 30, w + 8, 2 * cell + 8, 10, "#9aa2b4", Line, 3);
        var squares = each ? items.SelectMany(i => Enumerable.Repeat((i.Spell, Copies: 1, i.Piece), i.Copies)).ToArray() : items.ToArray();
        for (int i = 0; i < 2 * inRow; i++)
        {
            double cx = x + i % inRow * cell, cy = y + 34 + i / inRow * cell;
            if (i >= squares.Length) { PaperLook.Box(Kit.On, cx + 2.5, cy + 2.5, cell - 5, cell - 5, 7, "#b8bfce", "#7d8598", 2); continue; }
            var (spell, copies, piece) = squares[i];
            bool isOff = RunGear.IsItemCardOff(_game.Mine.Wizard, piece.Id, spell.Id);
            Square($"Item_{i}", spell, cx, cy, cell, () => _game.Change(_game.Mine with { Wizard = RunGear.SwitchItemCard(_game.Mine.Wizard, _game.Pack, piece.Id, spell.Id) }),
                isOff ? $"{spell.FullName} from {piece.Name} is left out. Click to have it in your fights again." : $"{spell.FullName} from {piece.Name}. Click to leave it out of your fights.", isOff);
            if (copies > 1) Kit.Heading($"x{copies}", cx + cell - 6, cy + cell - 30, 22, 1);
        }
    }

    /// <summary>The name of a card's drawing: an item card and a version borrow that of the card they come from.</summary>
    private string Art(Spell spell) => _art.TryGetValue(spell.Id, out var name) ? name : _art[spell.Id] = DisplayModels.Face(new CardView(0, spell, false, true), 180).SpellId;
    private readonly Dictionary<string, string> _art = new();

    /// <summary>A card as a small square: its drawing on the colour of its school.</summary>
    private void Square(string id, Spell spell, double x, double y, double side, Action click, string tip, bool off = false)
    {
        var on = Kit.On;
        string colour = Palette.SchoolColour(spell.SchoolId);
        bool over = !_asks && Kit.IsOver(x, y, side, side);
        double k = (side - 9) / 90;
        PaperLook.Box(on, x + 2.5, y + 2.5, side - 5, side - 5, 7, off ? "#c9c4c4" : Logic.PageLook.Tile(colour, over), over ? "#ffcf3f" : Line, over ? 4.5 : 2.6);
        on.Clip(x + 4.5, y + 4.5, side - 9, side - 9);
        on.Piece(Art(spell), colour, x + side / 2 - 60 * k, y + side / 2 - 45 * k, k, new Placed(off, off ? .45 : 0));
        on.Pop();
        if (over) _shown = (spell, y + side / 2);
        Kit.Spot(id, x, y, side, side, click, tip);
    }

    private void RightPage(double x, double y, double w, double h)
    {
        var on = Kit.On;
        double step = w / Tabs.Count;
        for (int i = 0; i < Tabs.Count; i++)
        {
            string tab = Tabs[i];
            double cx = x + (i + .5) * step, cy = y + 38;
            bool chosen = tab == Tab, any = tab == All || _cards.Any(s => string.Equals(s.SchoolId, tab, StringComparison.OrdinalIgnoreCase));
            if (chosen) PaperLook.Box(on, cx - step / 2 + 1, y, step - 2, 82, 10, "#ffdf7a", Line, 3);
            if (tab != All) on.Piece("ui/medal/" + tab, Palette.SchoolColour(tab), cx, cy, Math.Min(1.4, step / 46), new Placed(!any, any ? 0 : .5));
            else
                for (int c = 0; c < 3; c++)
                {
                    on.Push(cx, cy + 22, 1, -22 + c * 22);
                    PaperLook.Box(on, -11, -40, 22, 34, 4, new[] { "#7ab8e8", "#e8876a", "#8ac878" }[c], Line, 2.2);
                    on.Pop();
                }
            Kit.Spot($"Tab_{tab}", x + i * step, y, step, 80, () => OpenTab(tab), tab == All ? "All your cards." : any ? $"Your {CareerWords.ShelfName(tab)} cards." : $"You have no {CareerWords.ShelfName(tab)} cards yet.");
        }
        PaperLook.Box(on, x, y + 80, w, 4, 2, Line);

        var cards = Shown;
        _page = Math.Clamp(_page, 0, Pages - 1);
        const double foot = 66, dots = 30;
        double top = y + 98, high = (h - 98 - foot) / Down, wide = w / Across, k = Math.Min((wide - dots - 14) / CareerKit.CardW, (high - 16) / CareerKit.CardH), cw = CareerKit.CardW * k, ch = CareerKit.CardH * k;
        if (cards.Count == 0) Kit.Words(Tab == All ? "You have no cards." : $"You have no {CareerWords.ShelfName(Tab)} cards yet. Trainers teach spells, and the bazaar sells cards.", x + 40, top + 80, w - 80, 28, CareerKit.Quiet, .5);
        for (int i = 0; i < PerPage && _page * PerPage + i < cards.Count; i++)
        {
            var spell = cards[_page * PerPage + i];
            double cx = x + i % Across * wide + (wide - dots - cw) / 2 + dots, cy = top + i / Across * high + (high - ch) / 2;
            bool full = WhyNot(spell) is not null, over = !_asks && Kit.IsOver(cx, cy, cw, ch);
            Kit.Card(spell, cx, over && !full ? cy - 4 : cy, k, dim: full, chosen: over && !full);
            var (inside, most) = Dots(spell);
            int rows = Math.Min(most, 10);
            double apart = Math.Min(27, (ch - 20) / Math.Max(1, rows));
            bool counted = Treasure && Learned(spell);            // no limit: a number says more than dots
            if (counted && inside > 0) { PaperLook.Disc(on, cx - 15, cy + 24, 17, FullDot, Line, 2.6); Kit.Line($"{inside}", cx - 15, cy + 31, 21, align: .5); }
            for (int d = 0; !counted && d < rows; d++) PaperLook.Disc(on, cx - 17, cy + 16 + d * apart, Math.Min(9.5, apart * .4), d < inside ? FullDot : EmptyDot, Line, 2.4);
            if (_new.Contains(spell.Id)) { Kit.Sheet(cx + cw - 58, cy + ch - 34, 62, 30, "#ffe27a", lift: 3); Kit.Line("New", cx + cw - 27, cy + ch - 12, 19, CareerKit.Bad, .5); }
            Kit.Spot($"Card_{spell.Id}", cx - dots, cy, cw + dots, ch, () => PutIn(spell), full ? WhyNot(spell) : counted ? $"{inside} in your treasure cards. Click to put one in." : $"{inside} of {most} in {(Treasure ? "your treasure cards" : "the deck")}. Click to put one in.");
        }

        double fy = y + h - 54;
        Kit.Button("PageBack", "Before", x, fy, 150, 54, () => Turn(-1), _page > 0 ? null : "This is the first page.", PaperLook.Purple);
        Kit.Line($"{_page + 1} of {Pages}", x + 218, fy + 36, 25, align: .5);
        Kit.Button("PageOn", "More", x + 286, fy, 150, 54, () => Turn(1), _page < Pages - 1 ? null : "This is the last page.", PaperLook.Purple);
        Kit.Button("Done", "Done", x + w - 190, fy, 190, 54, Done, colour: PaperLook.Green);
    }

    /// <summary>The card a square stands for, large on the other page, so that it covers no square.</summary>
    private void Big(Spell spell, double x, double y)
    {
        const double k = 1.6, w = CareerKit.CardW * k, h = CareerKit.CardH * k;
        double left = x, top = Math.Clamp(y - h / 2, 20, Kit.H - h - 20);
        PaperLook.Box(Kit.On, left - 4, top + 8, w + 14, h + 4, 20, "#1d0b2288");
        Kit.Card(spell, left, top, k);
    }

    private void Ask()
    {
        Kit.Cover();
        const double w = 780, h = 330;
        double x = (Kit.W - w) / 2, y = (Kit.H - h) / 2;
        Kit.Sheet(x, y, w, h, lift: 14);
        Kit.Heading("Clear the deck", x + w / 2, y + 30, 40, .5);
        Kit.Words("Take every card out, the main cards and the treasure cards, and leave the item cards of your gear out? You keep all your cards and gear. A deck with no cards can not fight.", x + 44, y + 100, w - 88, 25, align: .5);
        Kit.Button("ClearYes", "Clear", x + 110, y + h - 88, 240, 62, Empty, colour: PaperLook.Purple);
        Kit.Button("ClearNo", "Keep it", x + w - 350, y + h - 88, 240, 62, () => _asks = false, colour: PaperLook.Green);
    }
}
