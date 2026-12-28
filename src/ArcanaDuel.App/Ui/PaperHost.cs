using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic.Pages;

namespace ArcanaDuel.App.Ui;

/// <summary>Holds a <see cref="Paper"/> that is drawn again when something changes: the keys stay with the board that had them, and a box to type in is never taken off the page (<see cref="Keep"/>).</summary>
internal sealed class PaperHost : Grid
{
    private readonly ContentControl _paper = new() { Focusable = false, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly Canvas _front = new() { Width = Paper.W, Height = Paper.H };
    private readonly List<(FrameworkElement Part, FrameworkElement Slot)> _kept = new();

    private readonly ListPlaces _lists = new();

    public PaperHost()
    {
        Children.Add(_paper);
        Children.Add(new Viewbox { Stretch = Stretch.Uniform, Focusable = false, Child = _front });
    }

    /// <summary>A part that stays on the page while the paper under it is drawn again. Gives what the layout puts down in its place.</summary>
    public object Keep(FrameworkElement part)
    {
        part.HorizontalAlignment = HorizontalAlignment.Left;
        part.VerticalAlignment = VerticalAlignment.Top;
        Ground.SetPaper(part, true);
        var slot = new FrameworkElement { IsHitTestVisible = false };
        _kept.Add((part, slot));
        _front.Children.Add(part);
        return slot;
    }

    public void Show(Action<Paper> fill)
    {
        string? id = _paper.IsKeyboardFocusWithin && Keyboard.FocusedElement is DependencyObject had ? AutomationProperties.GetAutomationId(had) : null;
        foreach (var (_, slot) in _kept) (slot.Parent as Panel)?.Children.Remove(slot);
        _paper.Content = PaperView.Of(fill, _lists);
        foreach (var (part, slot) in _kept)
        {
            part.Visibility = slot.Parent is null ? Visibility.Collapsed : Visibility.Visible;
            if (slot.Parent is null) continue;
            (part.Width, part.Height, part.LayoutTransform) = (slot.Width, slot.Height, slot.LayoutTransform);
            Canvas.SetLeft(part, Canvas.GetLeft(slot));
            Canvas.SetTop(part, Canvas.GetTop(slot));
        }
        if (id is null) return;
        UpdateLayout();
        if (Find(id) is not UIElement again || !again.Focus()) (Parent as UIElement)?.Focus();
    }

    /// <summary>The board, place or part with this automation id, or null.</summary>
    public FrameworkElement? Find(string id) => id.Length == 0 ? null : Find(_paper.Content as DependencyObject, id);

    /// <summary>The same on any page of the new look.</summary>
    internal static FrameworkElement? Find(DependencyObject? from, string id)
    {
        if (from is null) return null;
        if (from is FrameworkElement e && AutomationProperties.GetAutomationId(e) == id) return e;
        foreach (var child in LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>())
            if (Find(child, id) is { } found) return found;
        return null;
    }
}
