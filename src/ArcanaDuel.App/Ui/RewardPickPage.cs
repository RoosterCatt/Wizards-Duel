using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Ui;

/// <summary>
/// A card reward after a win or a level: one card of up to three to take, or a whole pack to keep. Fewer than three cards shows what there is, and none shows a
/// note and goes on. The cards are chosen by <see cref="RunRewards"/>; this page shows them and says which were taken (<see cref="Taken"/>), the window adds them.
/// The page is one framed board (0.8.4.2, C7): the drawing and the wizard on the left (the wizard when the page is given the run), the words, the cards and the button on the right.
/// </summary>
internal sealed class RewardPickPage : Grid
{
    private readonly RewardOffer _offer;
    private readonly List<(Spell Spell, Button Take)> _cards = new();

    /// <summary>The cards the player took: one for a pick, all for a pack, none when there was nothing to offer.</summary>
    public event Action<IReadOnlyList<Spell>>? Taken;
    public event Action? Closed;

    /// <param name="level">The wizard's level, which the cards are shown at.</param>
    /// <param name="run">The run, for the wizard shown beside the cards; without it only the drawing is shown.</param>
    public RewardPickPage(RewardOffer offer, int level, Run? run = null)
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
                var take = PageParts.Button("Take", $"RewardTake_{i}", () => Take(spell));
                take.HorizontalAlignment = HorizontalAlignment.Center;
                column.Children.Add(take);
                _cards.Add((spell, take));
            }
            row.Children.Add(column);
        }

        UIElement? actions = null;
        if (offer.IsPack || offer.Cards.Count == 0)
            actions = RunParts.Big(offer.IsPack ? "Take them all" : "Continue", offer.IsPack ? "RewardTakeAll" : "RewardContinue", () => Taken?.Invoke(offer.Cards));

        var kind = offer.IsPack ? EventKind.Treasure : EventKind.Duel;
        RunParts.Rows(this, RunParts.Head(title, null), RunParts.Standard(run, kind, title, lead, row, actions));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    /// <summary>The cards on show, in order.</summary>
    internal IReadOnlyList<Spell> Cards => _offer.Cards;
    internal bool IsPack => _offer.IsPack;

    /// <summary>Takes the card at this place of a pick (the Take button under it).</summary>
    internal void Take(int index) { if (!_offer.IsPack && index >= 0 && index < _offer.Cards.Count) Take(_offer.Cards[index]); }

    private void Take(Spell spell) => Taken?.Invoke(new[] { spell });
}
