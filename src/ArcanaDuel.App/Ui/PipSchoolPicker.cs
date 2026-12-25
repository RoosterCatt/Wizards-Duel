using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Art;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>The button that says which school pips the player collects, and opens the seven to choose from.</summary>
internal sealed class PipSchoolPicker : Grid
{
    private readonly ActionButton _button = new("");
    private readonly Popup _choices = new() { Placement = PlacementMode.Top, StaysOpen = false, AllowsTransparency = true, VerticalOffset = -6 };
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal };
    private string? _school;
    private double _stored = -1;

    public event Action<string>? Chosen;

    public PipSchoolPicker()
    {
        _choices.PlacementTarget = _button;
        _choices.Child = new Border
        {
            Background = Theme.Brush("#1d4547"), BorderBrush = Theme.Gold, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(8, 7, 2, 8), Child = _row,
        };
        _button.Click += (_, _) => { Fill(); _choices.IsOpen = true; };
        Children.Add(_button);
        Children.Add(_choices);
    }

    internal string? School => _school;
    internal bool CanChoose => _button.IsEnabled;
    internal IReadOnlyList<ActionButton> Open() { Fill(); return _row.Children.OfType<ActionButton>().ToList(); }

    /// <param name="me">The player's wizard. Without a pip school nothing is shown.</param>
    public void Show(WizardView me, bool yourTurn)
    {
        Visibility = me.PipSchool is null ? Visibility.Collapsed : Visibility.Visible;
        if (me.PipSchool is not { } school) return;
        if (_school != school || _stored != me.StoredPower)
        {
            (_school, _stored) = (school, me.StoredPower);
            var mark = CardBrowser.SchoolMark(school, 19);
            string says = $"{Palette.SchoolName(school)} pips";
            FrameworkElement words = NewLook.On ? new LetteredText { Text = says } : Theme.Label(says, 14, Theme.Heading, Palette.Paper, bold: true);
            words.VerticalAlignment = VerticalAlignment.Center;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(mark);
            line.Children.Add(words);
            _button.Content = line;
        }
        _button.IsEnabled = yourTurn;
        _button.Opacity = yourTurn ? 1.0 : 0.5;
        ToolTipService.SetShowOnDisabled(_button, true);
        _button.ToolTip = $"Every round you store power. 1 power turns a power pip into a {Palette.SchoolName(school)} pip. "
            + $"You have {me.StoredPower.ToString("0.##", CultureInfo.InvariantCulture)} stored.\n"
            + "A school pip counts as 2 for spells of its school and of yours, and some cards cannot be cast without one.\n"
            + (yourTurn ? "Click to collect pips of another school. It does not use your turn." : "You can change the school on your turn.");
        if (!yourTurn) _choices.IsOpen = false;
    }

    private void Fill()
    {
        _row.Children.Clear();
        foreach (string school in Spell.SevenSchools)
        {
            var pick = new ActionButton("")
            {
                Content = CardBrowser.SchoolMark(school, 34).With(m => m.Margin = new Thickness(0)), Padding = new Thickness(5), Margin = new Thickness(0, 0, 6, 0),
                ToolTip = $"{Palette.SchoolName(school)} pips", Tag = school,
            };
            if (school == _school) (pick.BorderBrush, pick.BorderThickness) = (Theme.Gold, new Thickness(3));
            pick.Click += (_, _) => { _choices.IsOpen = false; Chosen?.Invoke(school); };
            _row.Children.Add(pick);
        }
    }
}
