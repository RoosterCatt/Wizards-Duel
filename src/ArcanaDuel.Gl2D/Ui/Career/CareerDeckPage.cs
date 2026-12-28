using ArcanaDuel.App.Logic.Career;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The spell deck of a career as a page of the window.</summary>
internal sealed class CareerDeckPage : ScreenPage
{
    private readonly CareerView view;

    public CareerDeckPage(CareerDeck deck)
    {
        Book = deck;
        deck.Sound += what => GlSounds.Play(what);
        Body.Children.Add(view = new CareerView(deck));
    }

    public CareerDeck Book { get; }
    protected override Element FocusTarget => view;

    /// <summary>Esc closes the book, wherever the keys are.</summary>
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !e.Handled) { e.Handled = true; Book.Key(CareerKey.Back, true); Book.Key(CareerKey.Back, false); }
        else base.OnKeyDown(e);
    }
}
