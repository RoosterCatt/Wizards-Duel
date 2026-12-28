using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Logic.Career;

namespace ArcanaDuel.App.Ui;

/// <summary>The spell deck of a career as a page of the window.</summary>
internal sealed class CareerDeckPage : Grid
{
    public CareerDeckPage(CareerDeck deck)
    {
        Book = deck;
        deck.Sound += what => Sound.Sounds.Play(what);
        var view = new CareerView(deck);
        AutomationProperties.SetAutomationId(view, "CareerDeck");
        Children.Add(view);
    }

    public CareerDeck Book { get; }

    /// <summary>Esc closes the book, wherever the keys are.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !e.Handled) { e.Handled = true; Book.Key(CareerKey.Back, true); Book.Key(CareerKey.Back, false); }
        else base.OnKeyDown(e);
    }
}
