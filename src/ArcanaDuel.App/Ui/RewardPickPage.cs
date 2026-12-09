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
/// </summary>
internal sealed class RewardPickPage : Grid
{
    private readonly RewardOffer _offer;
    private readonly List<(Spell Spell, Button Take)> _cards = new();

    /// <summary>The cards the player took: one for a pick, all for a pack, none when there was nothing to offer.</summary>
    public event Action<IReadOnlyList<Spell>>? Taken;
    public event Action? Closed;

    /// <param name="level">The wizard's level, which the cards are shown at.</param>
    public RewardPickPage(RewardOffer offer, int level)
    {
        _offer = offer;
        string title = offer.IsPack ? "A pack of cards" : offer.ForLevel is { } l ? $"Level {l} reached" : "Victory";
        var body = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(14, 0, 14, 16) };
        body.Children.Add(RunParts.Words(offer.Cards.Count == 0 ? "There is no card to give your wizard right now."
            : offer.IsPack ? "Every card of the pack is yours." : offer.Cards.Count < 3 ? "These are the cards there are. Take one." : "Take one of these cards.", 19, Palette.Paper, 12)
            .With(t => t.HorizontalAlignment = HorizontalAlignment.Center));

        var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        double scale = offer.IsPack ? 0.72 : 0.92;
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
        body.Children.Add(row);

        if (offer.IsPack || offer.Cards.Count == 0)
        {
            var go = PageParts.Button(offer.IsPack ? "Take them all" : "Continue", offer.IsPack ? "RewardTakeAll" : "RewardContinue", () => Taken?.Invoke(offer.Cards), primary: true);
            go.HorizontalAlignment = HorizontalAlignment.Center;
            go.Margin = new Thickness(0, 10, 0, 0);
            body.Children.Add(go);
        }

        RunParts.Rows(this, RunParts.Head(title, null), PageParts.Scroll(body, VerticalAlignment.Center));
        PageParts.LeaveOnEscape(this, () => Closed?.Invoke());
    }

    /// <summary>The cards on show, in order.</summary>
    internal IReadOnlyList<Spell> Cards => _offer.Cards;
    internal bool IsPack => _offer.IsPack;

    /// <summary>Takes the card at this place of a pick (the Take button under it).</summary>
    internal void Take(int index) { if (!_offer.IsPack && index >= 0 && index < _offer.Cards.Count) Take(_offer.Cards[index]); }

    private void Take(Spell spell) => Taken?.Invoke(new[] { spell });
}
