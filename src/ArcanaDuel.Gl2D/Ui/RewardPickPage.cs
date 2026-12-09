using System;
using System.Collections.Generic;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// A card reward after a win or a level: one card of up to three to take, or a whole pack to keep. Fewer than three cards shows what there is, and none shows a
/// note and goes on. The cards are chosen by <see cref="RunRewards"/>; this page shows them and says which were taken (<see cref="Taken"/>), the router adds them.
/// The Gl2D twin of the WPF <c>RewardPickPage</c>.
/// </summary>
internal sealed class RewardPickPage : ScreenPage
{
    private readonly RewardOffer _offer;
    private readonly List<ActionButton> _takes = new();

    /// <summary>The cards the player took: one for a pick, all for a pack, none when there was nothing to offer.</summary>
    public event Action<IReadOnlyList<Spell>>? Taken;
    public event Action? Closed;

    /// <param name="level">The wizard's level, which the cards are shown at.</param>
    /// <param name="run">The run, for the wizard shown beside the cards; without it only the drawing is shown.</param>
    public RewardPickPage(RewardOffer offer, int level, RogueRun? run = null)
    {
        _offer = offer;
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

        Element? actions = null;
        if (offer.IsPack || offer.Cards.Count == 0)
        {
            ContinueButton = RunParts.Big(offer.IsPack ? "Take them all" : "Continue", () => Taken?.Invoke(offer.Cards));
            actions = ContinueButton;
        }

        var kind = offer.IsPack ? EventKind.Treasure : EventKind.Duel;
        RunParts.Rows(Body, RunParts.Head(title, null), RunParts.Standard(run, kind, title, lead, row, actions));
    }
    protected override void Leave() => Closed?.Invoke();

    /// <summary>The cards on show, in order.</summary>
    internal IReadOnlyList<Spell> Cards => _offer.Cards;
    internal bool IsPack => _offer.IsPack;
    /// <summary>The Take board under each card of a pick (none for a pack).</summary>
    internal IReadOnlyList<ActionButton> TakeButtons => _takes;
    /// <summary>"Take them all" of a pack, or "Continue" when there is nothing to offer; null for a pick.</summary>
    internal ActionButton? ContinueButton { get; private set; }

    /// <summary>Takes the card at this place of a pick (the Take board under it).</summary>
    internal void Take(int index) { if (!_offer.IsPack && index >= 0 && index < _offer.Cards.Count) Take(_offer.Cards[index]); }

    private void Take(Spell spell) => Taken?.Invoke(new[] { spell });
}
