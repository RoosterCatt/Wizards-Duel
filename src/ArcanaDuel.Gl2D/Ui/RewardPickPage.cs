using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A card reward after a win or a level: one card of up to three to take, or a whole pack to keep. Fewer than three cards shows what there is, and none shows a
/// note and goes on. The cards are chosen by <see cref="RunRewards"/>; this page shows them and says which were taken (<see cref="Taken"/>), the router adds them.
/// U26/U29 (0.8.4.3): a VICTORY pack (<see cref="RewardOffer.PackChoices"/> set) first asks a 3-way kind choice — Universal, a school of your choice, or the seeded "other" kind — and
/// then shows that kind's 4-card level-up layout; "Take them all" keeps the chosen kind's cards.
/// U36 (0.8.4.3): a 3-way destination choice — Collection only / Main deck / Treasure — starts as the "Add won cards to my deck" setting says; the router reads
/// <see cref="Destination"/> when a card is taken. A card that cannot reach the chosen pile stays in the collection and the page says why (<see cref="Runs.WhyStays"/>).
/// The Gl2D twin of the WPF <c>RewardPickPage</c>.
/// </summary>
internal sealed class RewardPickPage : ScreenPage
{
    private readonly RewardOffer _offer;
    private readonly int _level;
    private RogueRun? _run;
    private readonly Action? _drink;          // a click on the bottles beside the wizard; null = no bottles (the start of a run)
    private readonly ContentPack? _pack;
    private CardDestination _dest;
    private readonly Border _head = new();
    private readonly Border _view = new();
    private readonly List<ActionButton> _takes = new();
    private readonly Dictionary<CardDestination, ActionButton> _destButtons = new();
    private readonly Dictionary<string, Element> _kindButtons = new();
    private TextBlock? _whyNote;
    private PackKindOption? _chosen;         // U26: the kind of victory pack chosen so far (null = not yet); nothing is taken until "Take them all".

    /// <summary>The cards the player took: one for a pick, all for a pack, none when there was nothing to offer.</summary>
    public event Action<IReadOnlyList<Spell>>? Taken;
    public event Action? Closed;

    /// <summary>The player picked another place for the cards: the window remembers it for the next page (<see cref="Settings.LastCardPlace"/>).</summary>
    public event Action<CardDestination>? PlaceChosen;

    /// <param name="level">The wizard's level, which the cards are shown at.</param>
    /// <param name="run">The run, for the wizard shown beside the cards and the destination choice; without it only the drawing is shown.</param>
    /// <param name="pack">The content pack, for the destination choice's "why it stays" note; without it the choice is not shown.</param>
    /// <param name="startDest">The destination the choice starts at (U36: the "Add won cards to my deck" setting, via <see cref="Runs.DefaultDestination"/>).</param>
    public RewardPickPage(RewardOffer offer, int level, RogueRun? run = null, ContentPack? pack = null, CardDestination startDest = CardDestination.MainDeck, Action? drink = null)
    {
        _offer = offer;
        _level = level;
        _run = run;
        _drink = drink;
        _pack = pack;
        _dest = startDest;
        RunParts.Rows(Body, _head, _view);
        Render();
    }
    protected override void Leave() => Closed?.Invoke();

    /// <summary>The cards on show, in order: the chosen victory-pack kind's cards, or the offer's own cards.</summary>
    internal IReadOnlyList<Spell> Cards => _chosen?.Cards ?? _offer.Cards;
    internal bool IsPack => _offer.IsPack;
    /// <summary>[U20] The title the page shows: for a pack it names the count of the pack on show ("A pack of 5 cards"), else "Victory" / "Level N reached".</summary>
    internal string Title { get; private set; } = "";
    /// <summary>The Take board under each card of a pick (none for a pack).</summary>
    internal IReadOnlyList<ActionButton> TakeButtons => _takes;
    /// <summary>"Take them all" of a pack, or "Continue" when there is nothing to offer; null for a pick.</summary>
    internal ActionButton? ContinueButton { get; private set; }
    /// <summary>The victory-pack kind chosen so far (U26), or null.</summary>
    internal string? ChosenKind => _chosen?.Kind;
    /// <summary>The kind boards of a victory-pack choice (U26), by kind id; empty when there is no choice.</summary>
    internal IReadOnlyDictionary<string, Element> PackKindButtons => _kindButtons;
    /// <summary>Where a taken card goes besides the collection (U36): the router reads this when <see cref="Taken"/> fires.</summary>
    internal CardDestination Destination => _dest;
    /// <summary>The three destination boards (U36), by destination; empty when the choice is not shown.</summary>
    internal IReadOnlyDictionary<CardDestination, ActionButton> DestinationButtons => _destButtons;
    /// <summary>The words that say a card will stay in the collection (why), or "" when every offered card fits the chosen pile.</summary>
    internal string WhyNote => _whyNote?.Text ?? "";

    /// <summary>Takes the card at this place of a pick (the Take board under it).</summary>
    internal void Take(int index) { if (!_offer.IsPack && index >= 0 && index < _offer.Cards.Count) Take(_offer.Cards[index]); }

    private void Take(Spell spell) => Taken?.Invoke(new[] { spell });

    /// <summary>Chooses the kind of victory pack (U26); the choice may change until "Take them all". Nothing is taken here.</summary>
    internal void ChoosePackKind(string kind)
    {
        if (_offer.PackChoices is not { } choices) return;
        _chosen = choices.FirstOrDefault(o => o.Kind == kind);
        Render();
    }

    internal ActionButton? PotionButton { get; private set; }

    /// <summary>[user 2026-12-22] The run changed while the page is on (a bottle was drunk): the wizard beside the cards shows it.</summary>
    internal void ShowRun(RogueRun run)
    {
        if (run == _run) return;
        _run = run;
        Render();
    }

    /// <summary>[new look] The page as it was drawn (<see cref="RunGifts.Reward"/>).</summary>
    private void Paint(string title)
    {
        string lead = _offer.PackChoices is not null ? _chosen is null ? "Choose a kind of pack. You keep all of its cards." : $"The {_chosen.Name} pack. You keep all of its cards."
            : _offer.Cards.Count == 0 ? "There is no card to give your wizard right now."
            : _offer.IsPack ? "Every card of the pack is yours." : _offer.Cards.Count < 3 ? "These are the cards there are. Take one." : "Take one of these cards.";
        bool goes = _run is not null && _pack is not null && Cards.Count > 0;
        if (goes) { _whyNote ??= RunParts.Words("", 15, Palette.Gold, 0); RefreshWhy(); }
        var gift = new RunGifts.Gift(_offer, Cards, _level, title, lead, _chosen, goes ? _dest : null, goes ? WhyNote : "")
        {
            Take = Take, ChooseKind = ChoosePackKind, ChooseGoes = ChooseDestination,
            TakeAll = () => { if (_offer.PackChoices is null || _chosen is not null) Taken?.Invoke(Cards); },
        };
        var who = _run is { } run ? new Traveller(run, _pack ?? SampleContent.StarterPack, _drink) : null;
        var made = PaperView.Fill(this, Body, PageGrounds.OfRun(title), p => RunGifts.Reward(p, who, gift));
        foreach (var (id, button) in made.Buttons)
        {
            if (id.StartsWith("RewardTake_", StringComparison.Ordinal)) _takes.Add(button);
            else if (id is "RewardTakeAll" or "RewardContinue") ContinueButton = button;
            else if (id.StartsWith("RewardDest_", StringComparison.Ordinal)) _destButtons[Enum.Parse<CardDestination>(id[11..])] = button;
        }
        foreach (var (id, place) in made.Spots) if (id.StartsWith("RewardPack_", StringComparison.Ordinal)) _kindButtons[id[11..]] = place;
    }

    private void Render()
    {
        _takes.Clear();
        _destButtons.Clear();
        _kindButtons.Clear();
        ContinueButton = null;
        string title = _offer.IsPack ? RunRewards.PackTitle(_chosen?.Cards.Count ?? _offer.PackCount) : _offer.ForLevel is { } l ? $"Level {l} reached" : "Victory";
        Title = title;
        if (NewLook.On) { Paint(title); return; }

        Element content;
        Element? actions = null;
        string lead;

        if (_offer.PackChoices is { } choices)
        {
            lead = _chosen is null ? "Choose a kind of pack. You keep all of its cards." : $"The {_chosen.Name} pack. You keep all of its cards.";
            var stack = new StackPanel();
            stack.Children.Add(ChoicePanel(choices));
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            double scale = Cards.Count > 4 ? 0.56 : 0.7;        // the five cards of a story's pack stand in one row too
            foreach (var spell in Cards)
            {
                var card = RunParts.Card(spell, _level, scale);
                card.Margin = new Thickness(6, 0, 6, 8);
                row.Children.Add(card);
            }
            stack.Children.Add(_run is not null && _pack is not null && Cards.Count > 0 ? WithDestination(row, beside: true) : row);
            content = stack;
            ContinueButton = RunParts.Big("Take them all", () => { if (_chosen is not null) Taken?.Invoke(_chosen.Cards); });
            ContinueButton.SetReason(_chosen is null ? "Pick a kind of pack first." : null);
            actions = ContinueButton;
        }
        else
        {
            lead = _offer.Cards.Count == 0 ? "There is no card to give your wizard right now."
                : _offer.IsPack ? "Every card of the pack is yours." : _offer.Cards.Count < 3 ? "These are the cards there are. Take one." : "Take one of these cards.";
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
            double scale = _offer.IsPack ? 0.7 : 0.92;
            for (int i = 0; i < _offer.Cards.Count; i++)
            {
                var spell = _offer.Cards[i];
                var column = new StackPanel { Margin = new Thickness(6, 0, 6, 8) };
                column.Children.Add(RunParts.Card(spell, _level, scale));
                if (!_offer.IsPack)
                {
                    var take = PageParts.Button("Take", () => Take(spell));
                    take.HorizontalAlignment = HorizontalAlignment.Center;
                    column.Children.Add(take);
                    _takes.Add(take);
                }
                row.Children.Add(column);
            }
            content = row;
            if (_run is not null && _pack is not null && _offer.Cards.Count > 0)
            {
                content = WithDestination(row, beside: !_offer.IsPack);
            }
            if (_offer.IsPack || _offer.Cards.Count == 0)
            {
                ContinueButton = RunParts.Big(_offer.IsPack ? "Take them all" : "Continue", () => Taken?.Invoke(_offer.Cards));
                actions = ContinueButton;
            }
        }

        var eventKind = _offer.IsPack ? EventKind.Treasure : EventKind.Duel;
        _head.Child = RunParts.Head(title, null);
        Background = LookPage.Of(PageGrounds.OfRun(title));
        _view.Child = RunParts.Standard(_run, _pack, eventKind, title, lead, content, actions, potion: PotionButton = _run is { } now && _drink is { } drink ? RunParts.Potion(now, _pack, drink) : null);
    }

    /// <summary>[U26] The 3-way kind choice: Universal, the seven schools (a school of your choice), and the seeded "other" kind (Enchantment/Support, when the other is not a school).
    /// Universal and the other kind share the first row: three rows leave no room for the cards.</summary>
    private Element ChoicePanel(IReadOnlyList<PackKindOption> choices)
    {
        var panel = new StackPanel();
        var first = new StackPanel { Orientation = Orientation.Horizontal };
        panel.Children.Add(first);
        void Group(Panel place, string caption, IEnumerable<PackKindOption> options)
        {
            var list = options.ToArray();
            if (list.Length == 0) return;
            var group = new StackPanel { Margin = place == first ? new Thickness(0, 0, 32, 0) : new Thickness(0) };
            group.Children.Add(PageParts.Text(caption, 16, PageParts.Quiet, 2, bold: true));
            var wrap = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) };
            foreach (var option in list)
            {
                string kind = option.Kind;
                var b = PageParts.Button(option.Name, () => ChoosePackKind(kind));
                b.FontSize = 16;
                b.Padding = new Thickness(14, 3, 14, 4);
                b.Margin = new Thickness(0, 0, 8, 0);
                b.Picked = kind == _chosen?.Kind;
                _kindButtons[kind] = b;
                wrap.Children.Add(b);
            }
            group.Children.Add(wrap);
            place.Children.Add(group);
        }
        Group(first, "Universal:", choices.Where(o => o.IsUniversal));
        Group(first, "Or a surprise kind:", choices.Where(o => !o.IsUniversal && !o.IsSchool));
        Group(panel, "A school of your choice:", choices.Where(o => o.IsSchool));
        return panel;
    }

    /// <summary>Sets the destination (U36): marks the boards and refreshes the "why it stays" note.</summary>
    internal void ChooseDestination(CardDestination dest)
    {
        bool other = _dest != dest;
        _dest = dest;
        foreach (var (d, b) in _destButtons) b.Picked = d == dest;
        RefreshWhy();
        if (other) PlaceChosen?.Invoke(dest);
        if (NewLook.On) Render();
    }

    /// <summary>The cards with the three places they can go to, and under both why a card stays in the collection.</summary>
    /// <param name="beside">The places stand in a column right of the cards (four cards, or five small ones, leave room for it), else in a row under them.</param>
    private StackPanel WithDestination(Element cards, bool beside)
    {
        var places = new StackPanel { Margin = beside ? new Thickness(12, 0, 0, 0) : new Thickness(0, 6, 0, 0) };
        places.Children.Add(PageParts.Text("Where it goes:", 16, PageParts.Quiet, 4, bold: true));
        var row = new StackPanel { Orientation = beside ? Orientation.Vertical : Orientation.Horizontal };
        foreach (var (dest, label) in new[]
        {
            (CardDestination.Collection, "Collection only"),
            (CardDestination.MainDeck, "Main deck"),
            (CardDestination.Treasure, "Treasure"),
        })
        {
            var d = dest;
            var b = PageParts.Button(label, () => ChooseDestination(d));
            b.FontSize = 16;
            b.Padding = new Thickness(14, 4, 14, 5);
            b.Margin = beside ? new Thickness(0, 0, 0, 6) : new Thickness(0, 0, 8, 0);
            b.Picked = dest == _dest;
            _destButtons[dest] = b;
            row.Children.Add(b);
        }
        places.Children.Add(row);
        var both = new StackPanel { Orientation = beside ? Orientation.Horizontal : Orientation.Vertical };
        both.Children.Add(cards);
        both.Children.Add(places);
        var panel = new StackPanel();
        panel.Children.Add(both);
        _whyNote = PageParts.Text("", 15, Palette.Gold, 0);
        _whyNote.TextWrapping = TextWrapping.Wrap;
        _whyNote.Margin = new Thickness(0, 4, 0, 0);
        panel.Children.Add(_whyNote);
        RefreshWhy();
        return panel;
    }

    private void RefreshWhy()
    {
        if (_whyNote is null || _run is null || _pack is null) return;
        var reasons = Cards
            .Select(c => (Card: c, Why: Runs.WhyStays(_run, c, _dest, _pack)))
            .Where(x => x.Why is not null)
            .Select(x => $"{x.Card.Name}: {x.Why}")
            .Distinct()
            .ToArray();
        _whyNote.Text = reasons.Length == 0 ? "" : $"Stays in your collection — {string.Join(" ", reasons)}";
    }
}
