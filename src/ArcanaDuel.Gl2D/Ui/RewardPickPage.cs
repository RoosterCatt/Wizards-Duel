using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A card reward after a win or a level: one card of up to three to take, or a whole pack to keep. Fewer than three cards shows what there is, and none shows a
/// note and goes on. The cards are chosen by <see cref="RunRewards"/>; this page shows them and says which were taken (<see cref="Taken"/>), the router adds them.
/// U36 (0.8.4.3): a 3-way destination choice — Collection only / Main deck / Treasure — starts as the "Add won cards to my deck" setting says; the router reads
/// <see cref="Destination"/> when a card is taken. A card that cannot reach the chosen pile stays in the collection and the page says why (<see cref="Runs.WhyStays"/>).
/// The Gl2D twin of the WPF <c>RewardPickPage</c>.
/// </summary>
internal sealed class RewardPickPage : ScreenPage
{
    private readonly RewardOffer _offer;
    private readonly RogueRun? _run;
    private readonly ContentPack? _pack;
    private CardDestination _dest;
    private readonly List<ActionButton> _takes = new();
    private readonly Dictionary<CardDestination, ActionButton> _destButtons = new();
    private TextBlock? _whyNote;

    /// <summary>The cards the player took: one for a pick, all for a pack, none when there was nothing to offer.</summary>
    public event Action<IReadOnlyList<Spell>>? Taken;
    public event Action? Closed;

    /// <param name="level">The wizard's level, which the cards are shown at.</param>
    /// <param name="run">The run, for the wizard shown beside the cards and the destination choice; without it only the drawing is shown.</param>
    /// <param name="pack">The content pack, for the destination choice's "why it stays" note; without it the choice is not shown.</param>
    /// <param name="startDest">The destination the choice starts at (U36: the "Add won cards to my deck" setting, via <see cref="Runs.DefaultDestination"/>).</param>
    public RewardPickPage(RewardOffer offer, int level, RogueRun? run = null, ContentPack? pack = null, CardDestination startDest = CardDestination.MainDeck)
    {
        _offer = offer;
        _run = run;
        _pack = pack;
        _dest = startDest;
        string title = offer.IsPack ? "A pack of cards" : offer.ForLevel is { } l ? $"Level {l} reached" : "Victory";
        string lead = offer.Cards.Count == 0 ? "There is no card to give your wizard right now."
            : offer.IsPack ? "Every card of the pack is yours." : offer.Cards.Count < 3 ? "These are the cards there are. Take one." : "Take one of these cards.";

        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Left };
        double scale = offer.IsPack ? 0.7 : 0.92;
        for (int i = 0; i < offer.Cards.Count; i++)
        {
            var spell = offer.Cards[i];
            var column = new StackPanel { Margin = new Thickness(6, 0, 6, 8) };
            column.Children.Add(RunParts.Card(spell, level, scale));
            if (!offer.IsPack)
            {
                var take = PageParts.Button("Take", () => Take(spell));
                take.HorizontalAlignment = HorizontalAlignment.Center;
                column.Children.Add(take);
                _takes.Add(take);
            }
            row.Children.Add(column);
        }

        // U36: the destination choice sits under the cards; shown only when the run and pack are known.
        Element content = row;
        if (_run is not null && _pack is not null && offer.Cards.Count > 0)
        {
            var stack = new StackPanel();
            stack.Children.Add(row);
            stack.Children.Add(DestinationPanel());
            content = stack;
        }

        Element? actions = null;
        if (offer.IsPack || offer.Cards.Count == 0)
        {
            ContinueButton = RunParts.Big(offer.IsPack ? "Take them all" : "Continue", () => Taken?.Invoke(offer.Cards));
            actions = ContinueButton;
        }

        var kind = offer.IsPack ? EventKind.Treasure : EventKind.Duel;
        RunParts.Rows(Body, RunParts.Head(title, null), RunParts.Standard(run, kind, title, lead, content, actions));
    }
    protected override void Leave() => Closed?.Invoke();

    /// <summary>The cards on show, in order.</summary>
    internal IReadOnlyList<Spell> Cards => _offer.Cards;
    internal bool IsPack => _offer.IsPack;
    /// <summary>The Take board under each card of a pick (none for a pack).</summary>
    internal IReadOnlyList<ActionButton> TakeButtons => _takes;
    /// <summary>"Take them all" of a pack, or "Continue" when there is nothing to offer; null for a pick.</summary>
    internal ActionButton? ContinueButton { get; private set; }
    /// <summary>Where a taken card goes besides the collection (U36): the router reads this when <see cref="Taken"/> fires.</summary>
    internal CardDestination Destination => _dest;
    /// <summary>The three destination boards (U36), by destination; empty when the choice is not shown.</summary>
    internal IReadOnlyDictionary<CardDestination, ActionButton> DestinationButtons => _destButtons;
    /// <summary>The words that say a card will stay in the collection (why), or "" when every offered card fits the chosen pile.</summary>
    internal string WhyNote => _whyNote?.Text ?? "";

    /// <summary>Takes the card at this place of a pick (the Take board under it).</summary>
    internal void Take(int index) { if (!_offer.IsPack && index >= 0 && index < _offer.Cards.Count) Take(_offer.Cards[index]); }

    private void Take(Spell spell) => Taken?.Invoke(new[] { spell });

    /// <summary>Sets the destination (U36): marks the boards and refreshes the "why it stays" note.</summary>
    internal void ChooseDestination(CardDestination dest)
    {
        _dest = dest;
        foreach (var (d, b) in _destButtons) b.Picked = d == dest;
        RefreshWhy();
    }

    private Element DestinationPanel()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        panel.Children.Add(PageParts.Text("Where it goes:", 16, PageParts.Quiet, 4, bold: true));
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (dest, label) in new[]
        {
            (CardDestination.Collection, "Collection only"),
            (CardDestination.MainDeck, "Main deck"),
            (CardDestination.Treasure, "Treasure"),
        })
        {
            var d = dest;
            var b = PageParts.Button(label, () => ChooseDestination(d));
            b.Margin = new Thickness(0, 0, 8, 0);
            b.Picked = dest == _dest;
            _destButtons[dest] = b;
            row.Children.Add(b);
        }
        panel.Children.Add(row);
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
        var reasons = _offer.Cards
            .Select(c => (Card: c, Why: Runs.WhyStays(_run, c, _dest, _pack)))
            .Where(x => x.Why is not null)
            .Select(x => $"{x.Card.Name}: {x.Why}")
            .Distinct()
            .ToArray();
        _whyNote.Text = reasons.Length == 0 ? "" : $"Stays in your collection — {string.Join(" ", reasons)}";
    }
}
