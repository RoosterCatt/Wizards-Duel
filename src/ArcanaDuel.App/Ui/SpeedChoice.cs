using ArcanaDuel.Art;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>Lies over a duel with others whose players show it at different speeds, and asks for one for all (user 2026-12-23). The duel waits under it.</summary>
internal sealed class SpeedChoice : Border
{
    private readonly StackPanel _people = new() { Margin = new Thickness(0, 10, 0, 12) };
    private readonly TextBlock _rule = Theme.Label("", 15, Theme.Body, "#cfe0d8").With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 12, 0, 0); });
    private double _left;

    public event Action<PlaySpeed>? Picked;

    public SpeedChoice()
    {
        Background = new SolidColorBrush(Color.FromArgb(0x90, 0x08, 0x14, 0x12));
        Visibility = Visibility.Collapsed;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var speed in Enum.GetValues<PlaySpeed>())
        {
            var b = Buttons[speed] = new ActionButton(speed.ToString()) { Margin = new Thickness(6, 0, 6, 0), Picked = false };
            AutomationProperties.SetAutomationId(b, "SpeedPick" + speed);
            b.Click += (_, _) => Pick(speed);
            row.Children.Add(b);
        }
        var box = new StackPanel();
        box.Children.Add(Theme.Label(SpeedWords.Title, 22, NewLook.On ? Theme.Heading : Theme.Body, Palette.Paper, bold: true).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        box.Children.Add(_people);
        box.Children.Add(row);
        box.Children.Add(_rule);
        Child = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xf0, 0x10, 0x20, 0x1c)), BorderBrush = new SolidColorBrush(Color.FromArgb(0xff, 0x7f, 0xc8, 0xb0)), BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(28, 18, 28, 18), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = box,
        };
        MouseLeftButtonDown += (_, e) => e.Handled = true;
    }

    internal Dictionary<PlaySpeed, ActionButton> Buttons { get; } = new();
    public bool Shown => Visibility == Visibility.Visible;
    /// <summary>The host's word that ends it is overdue.</summary>
    public bool IsOverdue => _left < -SpeedWords.Grace;
    internal string[] Words => _people.Children.OfType<TextBlock>().Select(t => t.Text).ToArray();

    /// <summary>Shows who plays at what and who has picked; again after every pick.</summary>
    public void Show(IReadOnlyList<SpeedOf> people, int seconds)
    {
        if (!Shown) foreach (var b in Buttons.Values) b.Picked = false;
        _people.Children.Clear();
        foreach (var p in people) _people.Children.Add(Theme.Label(SpeedWords.Of(p), 17, Theme.Body, Palette.Paper).With(t => t.HorizontalAlignment = HorizontalAlignment.Center));
        _left = seconds;
        _rule.Text = SpeedWords.Rule(_left);
        Visibility = Visibility.Visible;
    }

    public void Tick(double ms)
    {
        _left -= ms / 1000;
        string words = SpeedWords.Rule(_left);
        if (_rule.Text != words) _rule.Text = words;
    }

    public void Pick(PlaySpeed speed)
    {
        foreach (var (s, b) in Buttons) b.Picked = s == speed;
        Picked?.Invoke(speed);
    }

    public void Close() => Visibility = Visibility.Collapsed;
}
