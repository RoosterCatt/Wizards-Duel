using ArcanaDuel.App.Logic.Career;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The slots of career mode as a page of the window.</summary>
internal sealed class CareerHomePage : ScreenPage
{
    private readonly CareerView view;

    public CareerHomePage(CareerHome home)
    {
        Home = home;
        Body.Children.Add(view = new CareerView(home));
    }

    public CareerHome Home { get; }
    protected override Element FocusTarget => view;
}
