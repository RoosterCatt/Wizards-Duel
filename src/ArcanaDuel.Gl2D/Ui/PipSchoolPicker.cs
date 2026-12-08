using System;
using System.Collections.Generic;
using System.Globalization;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The button that says which school pips the player collects, and opens the seven to choose from: the Gl2D twin of the WPF <c>PipSchoolPicker</c>, the general one (the duel screen has its own,
/// <see cref="DuelPipSchoolPicker"/>, whose popup the screen puts over its rows). The toolkit has no <c>Popup</c>, so the seven stand in <see cref="Layer"/>, an element that spans the page the
/// button is on: it is put there when the seven first open (over everything on the page, as a WPF popup is) and is shut when one is picked, when the player clicks outside it, or when it is not the
/// player's turn. A picker that is on no page (a test) shows the seven in <see cref="Layer"/> only if the caller has put it somewhere.
/// </summary>
public sealed class PipSchoolPicker : Element
{
    private const double MarkSize = 19;

    private readonly ActionButton button = new("") { Padding = new Thickness(14 + MarkSize + 6, 6, 14, 7) };
    private readonly Grid face = Stacked();
    private readonly StackPanel row = new() { Orientation = Orientation.Horizontal };
    private readonly Popup layer;
    private string? school;
    private double stored = -1;

    /// <summary>The player picked a school (its id).</summary>
    public event Action<string>? Chosen;

    public PipSchoolPicker()
    {
        face.Children.Add(button);
        AddChild(face);
        layer = new Popup(row, () => button.RenderBounds);
        button.Click += () => { Fill(); IsOpen = true; };
    }

    /// <summary>The seven schools, over the page while open.</summary>
    public Element Layer => layer;

    /// <summary>The school of the pips now (null before the first <see cref="Show"/>).</summary>
    internal string? School => school;
    internal bool CanChoose => button.IsEnabled;
    internal ActionButton Button => button;
    internal string ButtonText => button.Text;

    /// <summary>True while the seven are open.</summary>
    internal bool IsOpen
    {
        get => layer.IsOpen;
        set
        {
            if (value && layer.Parent is null && ScreenPage.Of(this) is { } page)
            {
                // Put once over everything on the page (it spans every cell of the page's grid, as the parchment of Sketch.Ask does); shut, it is collapsed and takes nothing.
                Grid.SetRowSpan(layer, Math.Max(1, page.Over is Grid g ? g.RowDefinitions.Count : 1));
                Grid.SetColumnSpan(layer, Math.Max(1, page.Over is Grid c ? c.ColumnDefinitions.Count : 1));
                page.Over.Children.Add(layer);
            }
            layer.IsOpen = value;
            OwnerHost?.InvalidateLayout();
        }
    }

    /// <summary>Opens the seven and gives their buttons, one per school.</summary>
    internal IReadOnlyList<ActionButton> Open()
    {
        Fill();
        IsOpen = true;
        var list = new List<ActionButton>();
        foreach (var e in row.Children) if (e is Grid g && g.Children[0] is ActionButton b) list.Add(b);
        return list;
    }

    /// <param name="me">The player's wizard. Without a pip school nothing is shown.</param>
    public void Show(WizardView me, bool yourTurn)
    {
        var was = Visibility;
        Visibility = me.PipSchool is null ? Visibility.Collapsed : Visibility.Visible;
        if (was != Visibility) OwnerHost?.InvalidateLayout();
        if (me.PipSchool is not { } now) return;
        if (school != now || stored != me.StoredPower)
        {
            (school, stored) = (now, me.StoredPower);
            button.Text = $"{Palette.SchoolName(now)} pips";
            face.Children.Clear();
            face.Children.Add(button);
            var mark = SchoolMarkGlyph.Badge(now, MarkSize);
            mark.HorizontalAlignment = HorizontalAlignment.Left;
            mark.Margin = new Thickness(14 + 3, 0, 0, 1);
            face.Children.Add(mark);
            OwnerHost?.InvalidateLayout();
        }
        button.IsEnabled = yourTurn;
        button.Opacity = yourTurn ? 1.0 : 0.5;
        button.ToolTip = $"Every round you store power. 1 power turns a power pip into a {Palette.SchoolName(now)} pip. "
            + $"You have {me.StoredPower.ToString("0.##", CultureInfo.InvariantCulture)} stored.\n"
            + "A school pip counts as 2 for spells of its school and of yours, and some cards cannot be cast without one.\n"
            + (yourTurn ? "Click to collect pips of another school. It does not use your turn." : "You can change the school on your turn.");
        if (!yourTurn) IsOpen = false;
    }

    private void Fill()
    {
        row.Children.Clear();
        foreach (string pick in Spell.SevenSchools)
        {
            var choice = new ActionButton("") { Width = 54, Height = 50, Margin = new Thickness(0, 0, 6, 0), ToolTip = $"{Palette.SchoolName(pick)} pips" };
            var cell = Stacked();
            cell.Children.Add(choice);
            var badge = SchoolMarkGlyph.Badge(pick, 34);
            badge.Margin = new Thickness(0, 0, 6, 1);
            badge.HorizontalAlignment = HorizontalAlignment.Center;
            badge.VerticalAlignment = VerticalAlignment.Center;
            cell.Children.Add(badge);
            if (pick == school)
                cell.Children.Add(new Border
                {
                    BorderBrush = GlTheme.Gold, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(5), IsHitTestVisible = false,
                    Margin = new Thickness(0, 0, 6, 0),
                });
            var chosen = pick;
            choice.Click += () => { IsOpen = false; Chosen?.Invoke(chosen); };
            row.Children.Add(cell);
        }
    }

    /// <summary>A grid whose children share one cell that is as large as the largest (the toolkit's grid has no size of its own with a lone star row and column).</summary>
    private static Grid Stacked()
    {
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        return grid;
    }

    protected override Size MeasureOverride(Size available)
    {
        face.Measure(available);
        return face.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        face.Arrange(RenderBounds);
        return finalSize;
    }

    /// <summary>The box of the seven, above the button, while it is open: a click outside it shuts it (and is taken, so it does not press what is below).</summary>
    private sealed class Popup : Element
    {
        private readonly Border box;
        private readonly Func<Rect> anchor;
        private bool open;

        public Popup(Element row, Func<Rect> anchor)
        {
            this.anchor = anchor;
            box = new Border
            {
                Background = GlTheme.Brush("#1d4547"), BorderBrush = GlTheme.Gold, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 7, 2, 8), Child = row,
            };
            AddChild(box);
            Visibility = Visibility.Collapsed;
        }

        public bool IsOpen
        {
            get => open;
            set
            {
                if (open == value) return;
                open = value;
                Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                OwnerHost?.InvalidateLayout();
            }
        }

        protected override Size MeasureOverride(Size available)
        {
            box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return new Size(double.IsInfinity(available.Width) ? 0 : available.Width, double.IsInfinity(available.Height) ? 0 : available.Height);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var d = box.DesiredSize;
            var at = anchor();
            double x = Math.Clamp(at.X, RenderBounds.X, Math.Max(RenderBounds.X, RenderBounds.Right - d.Width));
            double y = Math.Max(RenderBounds.Y, at.Y - 6 - d.Height);        // above the button, as the WPF popup (Placement Top, 6 up)
            box.Arrange(new Rect(x, y, d.Width, d.Height));
            return finalSize;
        }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (!box.RenderBounds.Contains(e.Position)) IsOpen = false;
            e.Handled = true;
        }

        protected override bool HitSelf(Point p) => open && RenderBounds.Contains(p);
    }
}
