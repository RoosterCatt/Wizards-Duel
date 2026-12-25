using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The name plate in a <see cref="WizardBadge"/> (the Gl2D <c>NamePlate</c> comes in its own port): it is told what to show, and is the element that is laid out.</summary>
public interface IBadgePlate
{
    /// <summary>The element that stands at the top of the badge.</summary>
    Element View { get; }

    /// <summary>As the WPF <c>NamePlate.Set</c>: the wizard, the name to show, the line of pips (or a minion's note), whose turn it is, whether it can be picked, whether it is picked,
    /// the size (1 = full), and whether it lies behind its partner's in a pair (only its band shows).</summary>
    void Set(WizardChrome w, string name, string note, bool acting, bool targetable, bool picked, double size, bool sliver = false);
}

/// <summary>Where a plate stands: alone, or in a wizard and pet pair the plate in front or the one behind it (only its band shows).</summary>
public enum PlateRole { Alone, Front, Back }

/// <summary>
/// The Gl2D twin of the WPF <c>WizardBadge</c>: everything about one person of a duel beside the ring. The plate with name, health and pips on top (no chips for
/// effects hang under it, user 2026-12-07: the hover lists them all, <see cref="NameTip"/>), the badge the person wears, the spell they chose as a small card, and
/// for a minion a "Spells" button while the mouse is on it (always in a pair). The plate is a stand-in
/// (<see cref="StandInPlate"/>) until the real one is set as <see cref="Plate"/>; the small card of a chosen spell comes from <see cref="ChosenView"/> (the card
/// element is another part's).
/// </summary>
public sealed class WizardBadge : Element
{
    private const double ChipsLeft = 6;

    private readonly StackPanel stack = new() { Orientation = Orientation.Vertical };
    private readonly TextBlock badge = new()
    {
        FontSize = 14, FontWeight = FontWeight.Bold, Foreground = GlTheme.Brush("#ffe7a6"),
        Margin = new Thickness(ChipsLeft + 4, 0, 0, 1), Visibility = Visibility.Collapsed,
    };
    private readonly Border chosen = new() { Margin = new Thickness(ChipsLeft, 3, 0, 1), Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly WrapPanel effects = new() { Margin = new Thickness(ChipsLeft, 2, 0, 0) };
    private readonly ActionButton spells = new("Spells")
    {
        FontSize = 13, Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(ChipsLeft, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
        Visibility = Visibility.Collapsed, ToolTip = "Its spells, as cards.",
    };
    private IBadgePlate plate;
    private WizardChrome? shown;
    private ChosenCard? chosenShown;
    private bool acting, targetable, hoverPlate, hoverFigure;

    public WizardBadge()
    {
        Width = 200;
        plate = new StandInPlate();
        spellsBox = new PartScale(spells, PartScale.Fixed(1)) { Margin = new Thickness(ChipsLeft, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        stack.Children.Add(plate.View);
        stack.Children.Add(band);
        stack.Children.Add(badge);
        stack.Children.Add(chosen);
        stack.Children.Add(effects);
        stack.Children.Add(spellsBox);
        AddChild(stack);
        spells.Click += AskSpells;
    }

    /// <summary>Which seat this badge is for (set by <see cref="Update"/>).</summary>
    public Seat Seat { get; private set; }

    /// <summary>The level the chosen card is shown for.</summary>
    public int Level { get; set; } = WizardLevels.Default;

    /// <summary>One of the enemies clicked for a card on several.</summary>
    public bool IsPicked { get; private set; }

    /// <summary>The plate on top. Changing it takes effect at once; the new one is told what to show at the next <see cref="Update"/> or <see cref="SetSize"/>.</summary>
    public IBadgePlate Plate
    {
        get => plate;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, plate)) return;
            int at = stack.Children.ToList().IndexOf(plate.View);
            stack.Children.Remove(plate.View);
            plate = value;
            stack.Children.Insert(at, plate.View);
            Refresh();
        }
    }

    /// <summary>Makes the small card of the chosen spell (and the signs of where it goes): the card element is another part's. Null shows nothing there.</summary>
    public Func<ChosenCard, int, Element?>? ChosenView { get; set; }

    /// <summary>The chosen spell shown now, or null.</summary>
    public ChosenCard? ChosenShown => chosenShown;

    /// <summary>The "Spells" button of a minion was asked for (clicked): its spells as cards.</summary>
    public event Action<MinionKind>? MinionSpellsWanted;

    /// <summary>The badge was clicked (to aim a spell at it).</summary>
    public event Action<Seat>? Clicked;

    /// <summary>The mouse is on this one's figure in the ring.</summary>
    public bool FigureHovered { set { hoverFigure = value; ShowSpells(); } }

    /// <summary>Whether the "Spells" button is showing.</summary>
    public bool SpellsShown => spells.Visibility == Visibility.Visible;

    /// <summary>Pet places (item 8a, the stacked plates, user's picture 2026-12-07): where this plate stands in a wizard and pet pair.</summary>
    public PlateRole Role { get; private set; }
    private bool keepSpells;

    /// <summary>How large the plate was last drawn (1 = full): the circle puts the plate behind and the swap button by it.</summary>
    public double PlateSize { get; private set; } = 1;

    /// <summary>The room the band keeps for a minion's Spells button, at size 1.</summary>
    private const double SpellsRoom = 50;

    /// <summary>The Spells button, in a box that draws it as small as the band in a pair.</summary>
    private readonly PartScale spellsBox;

    /// <summary>The room under the plate in front of a pair, where the plate behind shows: it lets the mouse through.</summary>
    private readonly Border band = new() { Visibility = Visibility.Collapsed };

    /// <summary>Sets where this plate stands in a pair. The plate in <see cref="PlateRole.Front"/> keeps a band free under it, where the plate behind shows
    /// (<see cref="NamePlate.Band"/>); the mouse goes through that band to the plate behind. A minion of a pair always shows its Spells button, at the right end
    /// of that band, whichever plate is in front.</summary>
    public void SetRole(PlateRole role)
    {
        (Role, keepSpells) = (role, role != PlateRole.Alone);
        bool paired = role != PlateRole.Alone;
        if (paired == stack.Children.Contains(spellsBox))
        {
            if (paired) { stack.Children.Remove(spellsBox); AddChild(spellsBox); }
            else { RemoveChild(spellsBox); stack.Children.Add(spellsBox); }
        }
        spellsBox.Margin = paired ? new Thickness(0) : new Thickness(ChipsLeft, 2, 0, 0);
        if (!paired) spellsBox.Rule = PartScale.Fixed(1);
        spells.FontSize = paired ? 12 : 13;
        spells.Padding = paired ? new Thickness(5, 1, 5, 1) : new Thickness(8, 2, 8, 3);
        Relayout();
    }

    /// <summary>Test seam: the Spells button (in its box: where it is drawn).</summary>
    public Element SpellsButton => spellsBox;

    /// <summary>In a pair the Spells button is drawn as small as the band is, so it covers nothing of the plate in front (user, 2026-12-07: nothing blocked).</summary>
    private void FitSpells(double size)
    {
        spells.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var natural = spells.DesiredSize;
        if (natural.Width <= 0 || natural.Height <= 0) return;
        double f = Math.Min((NamePlate.Band - 1) * size / natural.Height, (SpellsRoom - 2) * size / natural.Width);
        spellsBox.Rule = PartScale.Fixed(f);
    }

    /// <summary>The elements, so a test can ask where each one landed.</summary>
    public IReadOnlyList<Element> Parts => stack.Children.ToList();

    /// <summary>The effect chips (and the "+N more" chip) as laid out now.</summary>
    public IReadOnlyList<Element> Chips => effects.Children.ToList();

    /// <summary>The words of the badge under the name, or empty.</summary>
    public string BadgeText => badge.Visibility == Visibility.Visible ? badge.Text : "";

    /// <summary>As a click on the Spells button.</summary>
    public void AskSpells() { if (shown?.Minion is { } m) MinionSpellsWanted?.Invoke(m.Kind); }

    /// <summary>Show a person. A defeated one is faded.</summary>
    public void Update(WizardChrome w, bool acting, bool targetable, bool picked = false)
    {
        ArgumentNullException.ThrowIfNull(w);
        (shown, Seat, this.acting, this.targetable, IsPicked) = (w, w.Seat, acting, targetable, picked);
        Opacity = w.IsDefeated ? 0.55 : 1.0;
        SetSize(1, null, Width);
    }

    /// <summary>
    /// The form for a crowded ring in a small window: a smaller plate and at most so many lines of short effects (the glyph already says blade, trap or
    /// shield). What does not fit goes behind "+N more". The hover shows everything in full.
    /// </summary>
    /// <param name="size">How large the plate is, 1 = full.</param>
    /// <param name="lines">Null = as many as four effects need.</param>
    /// <param name="width">How wide the badge is.</param>
    public void SetSize(double size, int? lines, double width)
    {
        if (shown is not { } w) return;
        Width = width;
        // First names only on the own side; an enemy's name is whole. A minion keeps all of its name ("Sir" alone would say nothing), and so does a wizard whose first word
        // is only "The" or a title or whose name has a subtitle (U13, PlateName): too long for a line, such a name goes in lines on a taller plate.
        string name = PlateName.Shown(w.Name, w.Minion is not null, isEnemy: w.Seat.Team != 0);
        PlateSize = size;
        bool back = Role == PlateRole.Back;
        if (plate is NamePlate drawn) { drawn.BandReserve = back ? SpellsRoom * size : 0; drawn.Wide = width; }
        plate.Set(w, name, w.Minion is null ? (w.IsResting && !w.IsDefeated ? "rests" : "") : size < 1 || back ? w.ShortPipNote : w.PipNote, acting, targetable, IsPicked, size, sliver: back);
        band.Visibility = Role == PlateRole.Front ? Visibility.Visible : Visibility.Collapsed;
        band.Height = NamePlate.Band * size;
        string who = $"{w.Name}, {w.Title}{(w.IsDefeated ? ", defeated" : w.PipWords.Length > 0 ? ": " + w.PipWords : w.Minion is null ? ": no pips" : "")}";
        ToolTip = NameTip.For(w, w.Work ?? who);
        // No chips under the plate (user, 2026-12-07): blades, shields and the rest show only in the hover (NameTip) and as signs round the wizard.
        effects.Children.Clear();
        effects.Visibility = Visibility.Collapsed;
        ShowSpells();
        if (Role != PlateRole.Alone) FitSpells(size);
        FillChosen(back ? null : w.Chosen);
        badge.Text = w.Badge ?? "";
        badge.Visibility = w.Badge is null || back ? Visibility.Collapsed : Visibility.Visible;
        badge.ToolTip = w.Badge is null ? null : $"{w.Name} wears the badge {w.Badge}.";
        Relayout();
    }

    private void Refresh() { if (shown is not null) SetSize(1, null, Width); }

    private void Relayout() => OwnerHost?.InvalidateLayout();

    private void ShowSpells()
    {
        spells.Visibility = shown?.Minion is not null && (keepSpells || hoverPlate || hoverFigure || spells.IsMouseOver) ? Visibility.Visible : Visibility.Collapsed;
        spellsBox.Visibility = spells.Visibility;          // the box and its margin go with the button
        Relayout();
    }

    /// <summary>The spell this wizard chose, as a small card with the signs of where it goes (the card itself comes from <see cref="ChosenView"/>).</summary>
    private void FillChosen(ChosenCard? card)
    {
        if (card == chosenShown) return;
        chosenShown = card;
        var view = card is null ? null : ChosenView?.Invoke(card, Level);
        chosen.Child = view;
        chosen.Visibility = view is null ? Visibility.Collapsed : Visibility.Visible;
    }

    // ---- layout, input ----

    protected override Size MeasureOverride(Size availableSize)
    {
        stack.Measure(availableSize);
        if (Role != PlateRole.Alone) spellsBox.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return stack.DesiredSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        stack.Arrange(new Rect(RenderBounds.X, RenderBounds.Y, finalSize.Width, finalSize.Height));
        if (Role != PlateRole.Alone)
        {
            // At the right end of the band, its bottom on the band's: the band is under the plate in front, the last of the plate behind.
            var size = spellsBox.DesiredSize;
            double right = RenderBounds.X + finalSize.Width - (Role == PlateRole.Front ? 3 : 3 + NamePlate.BackOut * PlateSize);
            double bottom = RenderBounds.Y + plate.View.DesiredSize.Height + (Role == PlateRole.Front ? band.Height : 0);
            spellsBox.Arrange(new Rect(right - size.Width, bottom - size.Height, size.Width, size.Height));
        }
        return finalSize;
    }

    /// <summary>The plate in front of a pair lets the mouse through its band to the plate behind.</summary>
    protected override bool HitSelf(Point p)
    {
        if (!RenderBounds.Contains(p)) return false;
        if (Role != PlateRole.Front) return true;
        double top = RenderBounds.Y + plate.View.DesiredSize.Height;
        return p.Y < top || p.Y >= top + band.Height;
    }

    public override void OnMouseEnter(MouseEventArgs e) { hoverPlate = true; ShowSpells(); }
    public override void OnMouseLeave(MouseEventArgs e) { hoverPlate = false; ShowSpells(); }

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != ArcanaDuel.Render.Windowing.MouseButton.Left) return;
        Clicked?.Invoke(Seat);
        e.Handled = true;
    }
}

/// <summary>
/// A plain plate for a <see cref="WizardBadge"/> until the Gl2D <c>NamePlate</c> is set as its <see cref="WizardBadge.Plate"/>: a dark board with the name,
/// the health and the note under it, in the colour of the school. It is not the look of the real plate.
/// </summary>
public sealed class StandInPlate : IBadgePlate
{
    private readonly Border board = new()
    {
        Background = GlTheme.Brush("#140c06"), BorderBrush = GlTheme.Brush("#e9cf97"), BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8),
        Padding = new Thickness(8, 3, 8, 4),
    };
    private readonly TextBlock name = new() { FontSize = 17, FontWeight = FontWeight.Bold, Foreground = GlTheme.Paper };
    private readonly TextBlock health = new() { FontSize = 13, Foreground = GlTheme.Brush("#e9cf97") };
    private readonly TextBlock note = new() { FontSize = 12, Foreground = GlTheme.Brush("#cfe6da") };

    public StandInPlate()
    {
        var rows = new StackPanel { Orientation = Orientation.Vertical };
        rows.Children.Add(name);
        rows.Children.Add(health);
        rows.Children.Add(note);
        board.Child = rows;
    }

    public Element View => board;

    public void Set(WizardChrome w, string nameText, string noteText, bool acting, bool targetable, bool picked, double size, bool sliver = false)
    {
        name.Text = nameText;
        name.FontSize = 17 * Math.Clamp(size, 0.5, 1);
        name.Foreground = GlTheme.Brush(w.ColourHex);
        health.Text = w.HealthText;
        note.Text = noteText;
        note.Visibility = noteText.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        board.BorderBrush = GlTheme.Brush(acting ? "#ffd84a" : picked ? "#ff9a2e" : targetable ? "#ffffff" : "#e9cf97");
    }
}
