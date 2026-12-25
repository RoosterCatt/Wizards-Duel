using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using ArcanaDuel.Core;
using System.Windows.Controls;
using System.Windows.Media;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Ui;

/// <summary>Where a plate stands: alone, or in a wizard and pet pair the plate in front or the one behind it (only its band shows).</summary>
internal enum PlateRole { Alone, Front, Back }

/// <summary>Everything about one person of a duel beside the ring: the plate with name, health and pips (<see cref="NamePlate"/>), the badge they wear,
/// the spell they chose and for a minion its Spells button. No chips for effects hang under it (user, 2026-12-07): the hover lists them all.</summary>
internal sealed class WizardBadge : StackPanel
{
    public Seat Seat { get; private set; }

    private readonly NamePlate _plate = new();
    private readonly TextBlock _badge = new()
    {
        FontFamily = Theme.Body, FontSize = 14, FontStyle = FontStyles.Italic, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush("#ffe7a6"),
        Margin = new Thickness(ChipsLeft + 4, 0, 0, 1), Visibility = Visibility.Collapsed, TextTrimming = TextTrimming.CharacterEllipsis,
        Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 1, Opacity = 0.9 },
    };
    private readonly WrapPanel _effects = new() { Margin = new Thickness(ChipsLeft, 2, 0, 0) };
    private readonly StackPanel _chosen = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(ChipsLeft, 3, 0, 1), Visibility = Visibility.Collapsed };
    private ChosenCard? _chosenShown;

    /// <summary>The level the chosen card is shown for.</summary>
    public int Level { get; set; } = WizardLevels.Default;
    private const double ChipsLeft = 6;
    private WizardChrome? _shown;
    private bool _acting, _targetable;

    public event Action<Seat>? Clicked;
    /// <summary>The "Spells" button of a minion was clicked (user, 2026-12-05): its spells as cards.</summary>
    public event Action<MinionKind>? MinionSpellsWanted;

    /// <summary>Shown while the mouse is on a minion's plate or figure.</summary>
    private readonly ActionButton _spells = new("Spells")
    {
        FontSize = 13, Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(ChipsLeft, 2, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
        Visibility = Visibility.Collapsed, ToolTip = "Its spells, as cards.",
    };
    private bool _hoverPlate, _hoverFigure;

    /// <summary>The mouse is on this one's figure in the ring.</summary>
    internal bool FigureHovered { set { _hoverFigure = value; ShowSpells(); } }

    internal bool SpellsShown => _spells.Visibility == Visibility.Visible;

    /// <summary>Pet places (item 8a, the stacked plates, user's picture 2026-12-07): where this plate stands in a wizard and pet pair.</summary>
    internal PlateRole Role { get; private set; }
    private bool _keepSpells;

    /// <summary>How large the plate was last drawn (1 = full): the circle puts the plate behind and the swap button by it.</summary>
    internal double PlateSize { get; private set; } = 1;

    /// <summary>Sets where this plate stands in a pair. The plate in <see cref="PlateRole.Front"/> keeps a band free under it, where the plate behind shows
    /// (<see cref="NamePlate.Band"/>); the mouse goes through that band to the plate behind. A minion of a pair always shows its Spells button, at the right
    /// end of that band, whichever plate is in front.</summary>
    internal void SetRole(PlateRole role)
    {
        (Role, _keepSpells) = (role, role != PlateRole.Alone);
        Background = role == PlateRole.Front ? null : Brushes.Transparent;
        Panel home = role == PlateRole.Alone ? this : _head;
        if (_spells.Parent != home)
        {
            ((Panel)_spells.Parent).Children.Remove(_spells);
            home.Children.Add(_spells);
        }
        if (role == PlateRole.Alone)
        {
            _spells.LayoutTransform = Transform.Identity;
            _spells.Margin = new Thickness(ChipsLeft, 2, 0, 0);
            (_spells.HorizontalAlignment, _spells.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
            _spells.FontSize = 13;
            _spells.Padding = new Thickness(8, 2, 8, 3);
            return;
        }
        Grid.SetRowSpan(_spells, 2);                       // over the plate and the band, at the band's right end: a cell would cut it
        (_spells.HorizontalAlignment, _spells.VerticalAlignment) = (HorizontalAlignment.Right, VerticalAlignment.Bottom);
        _spells.FontSize = 12;
        _spells.Padding = new Thickness(5, 1, 5, 1);
    }

    /// <summary>In a pair the Spells button is drawn as small as the band is, so it covers nothing of the plate in front (user, 2026-12-07: nothing blocked).</summary>
    private void FitSpells(double size)
    {
        _spells.LayoutTransform = Transform.Identity;
        _spells.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var natural = _spells.DesiredSize;
        if (natural.Width <= 0 || natural.Height <= 0) return;
        double f = Math.Min((NamePlate.Band - 1) * size / natural.Height, (SpellsRoom - 2) * size / natural.Width);
        _spells.LayoutTransform = new ScaleTransform(f, f);
    }

    /// <summary>The plate, and in a pair the band under it and the Spells button.</summary>
    private readonly Grid _head = new() { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition { Height = new GridLength(0) } } };

    /// <summary>Test seam: the Spells button.</summary>
    internal FrameworkElement SpellsButton => _spells;

    private void ShowSpells() =>
        _spells.Visibility = _shown?.Minion is not null && (_keepSpells || _hoverPlate || _hoverFigure || _spells.IsMouseOver) ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>As a click on the Spells button.</summary>
    internal void AskSpells() { if (_shown?.Minion is { } m) MinionSpellsWanted?.Invoke(m.Kind); }

    public WizardBadge()
    {
        Width = 200;
        Background = Brushes.Transparent;
        _head.Children.Add(_plate);
        Children.Add(_head);
        Children.Add(_badge);
        Children.Add(_chosen);
        Children.Add(_effects);
        Children.Add(_spells);
        MouseLeftButtonDown += (_, e) => { Clicked?.Invoke(Seat); e.Handled = true; };
        System.Windows.Automation.AutomationProperties.SetAutomationId(_spells, "MinionSpells");
        _spells.Click += (_, _) => AskSpells();
        MouseEnter += (_, _) => { _hoverPlate = true; ShowSpells(); };
        MouseLeave += (_, _) => { _hoverPlate = false; ShowSpells(); };
    }

    internal NamePlate Plate => _plate;

    /// <summary>The room the band keeps for a minion's Spells button, at size 1.</summary>
    private const double SpellsRoom = 50;

    /// <summary>Something it shows is another than when it was last sized.</summary>
    private bool _changed = true;
    private (double Size, double Width, PlateRole Role) _sized;

    /// <summary>All that decides how tall it is at a given size.</summary>
    internal (string? Name, bool Minion, bool Badge, ChosenCard? Chosen, PlateRole Role, bool Spells) Tall =>
        (_shown?.Name, _shown?.Minion is not null, _shown?.Badge is not null, _shown?.Chosen, Role, SpellsShown);

    /// <summary>One of the enemies clicked for a card on several.</summary>
    public bool IsPicked { get; private set; }

    public void Update(WizardChrome w, bool acting, bool targetable, bool picked = false)
    {
        if (_shown?.Chosen is { } was && WizardChrome.Same(was, w.Chosen)) w = w with { Chosen = was };
        _changed |= _shown is null || !_shown.LooksLike(w) || (_acting, _targetable, IsPicked) != (acting, targetable, picked);
        (_shown, Seat, _acting, _targetable, IsPicked) = (w, w.Seat, acting, targetable, picked);
        Opacity = w.IsDefeated ? 0.55 : 1.0;
        Cursor = targetable || w.HasStats ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
        SetSize(PlateSize, null, Width);        // the size it has: the circle asks for another one when it must
    }

    /// <summary>The form for a crowded ring in a small window: a smaller plate and at most so many lines of short effects (the glyph already says blade, trap or
    /// shield). What does not fit goes behind "+N more". The hover shows everything in full.</summary>
    /// <param name="size">How large the plate is, 1 = full.</param>
    /// <param name="lines">Null = as many as four effects need.</param>
    public void SetSize(double size, int? lines, double width)
    {
        if (_shown is not { } w) return;
        if (!_changed && _sized == (size, width, Role)) return;     // at every step of a duel most plates stay as they are
        (_changed, _sized) = (false, (size, width, Role));
        Width = width;
        PlateSize = size;
        bool back = Role == PlateRole.Back;
        // First names only on the own side, as in Wizard101; an enemy's name is whole. "Sir" alone would say nothing, so a minion keeps all of its name, and so does a
        // wizard whose first word is only "The" or a title or whose name has a subtitle (U13, PlateName): too long for a line, such a name goes in lines on a taller plate.
        string name = PlateName.Shown(w.Name, w.Minion is not null, isEnemy: w.Seat.Team != 0);
        _plate.BandReserve = back ? SpellsRoom * size : 0;
        _plate.Wide = width;
        _plate.Set(w, name, w.Minion is null ? (w.IsResting && !w.IsDefeated ? "rests" : "") : size < 1 || back ? w.ShortPipNote : w.PipNote, _acting, _targetable, IsPicked, size, sliver: back);
        _head.RowDefinitions[1].Height = new GridLength(Role == PlateRole.Front ? NamePlate.Band * size : 0);
        if (Role != PlateRole.Alone)
        {
            _spells.Margin = new Thickness(0, 0, Role == PlateRole.Front ? 3 : 3 + NamePlate.BackOut * size, 0);
            FitSpells(size);
        }
        string who = $"{w.Name}, {w.Title}{(w.IsDefeated ? ", defeated" : w.PipWords.Length > 0 ? ": " + w.PipWords : w.Minion is null ? ": no pips" : "")}";
        ToolTip = NameTip.For(w, w.Work ?? who);
        // No chips under the plate (user, 2026-12-07): blades, shields and the rest show only in the hover (NameTip) and as signs round the wizard.
        _effects.Children.Clear();
        _effects.Visibility = Visibility.Collapsed;
        ShowSpells();
        FillChosen(back ? null : w.Chosen);
        _badge.Text = w.Badge ?? "";
        _badge.Visibility = w.Badge is null || back ? Visibility.Collapsed : Visibility.Visible;
        _badge.ToolTip = w.Badge is null ? null : $"{w.Name} wears the badge {w.Badge}.";

        // The column measures this at once. WPF does not tell a panel that something deeper inside it changed until its
        // own next layout pass, so without this the old height comes back and the next plate covers the new line. The plate sits in _head: a new size of
        // the plate is otherwise not seen by the column (HudTests.Every_plate_shows_name_health_and_pips..., 4v4 at 1280x720, caught this).
        _effects.InvalidateMeasure();
        _head.InvalidateMeasure();
        InvalidateMeasure();
    }

    /// <summary>The spell this wizard chose, as a small card with the signs of where it goes; the mouse on it shows the whole card
    /// (user, 2026-12-05, item 14b, from a picture of Wizard101's PvE).</summary>
    private void FillChosen(ChosenCard? chosen)
    {
        if (chosen == _chosenShown) return;
        _chosenShown = chosen;
        _chosen.Children.Clear();
        _chosen.Visibility = chosen is null ? Visibility.Collapsed : Visibility.Visible;
        if (chosen is null) return;
        var card = new CardControl { LayoutTransform = new ScaleTransform(ChosenScale, ChosenScale), Cursor = System.Windows.Input.Cursors.Help };
        card.Update(DisplayModels.Face(new CardView(0, chosen.Spell, false, true), Level), selected: false);
        CardBrowser.ShowCardOnHover(card, chosen.Spell, Level);
        _chosen.Children.Add(card);
        if (chosen.Targets.Count == 0) return;
        var arrow = Theme.Label("→", 20, Theme.Heading, Palette.Paper, bold: true);
        arrow.VerticalAlignment = VerticalAlignment.Center;
        arrow.Margin = new Thickness(5, 0, 3, 0);
        if (!NewLook.On) _chosen.Children.Add(arrow);
        foreach (var (team, mark) in chosen.Targets) _chosen.Children.Add(new SignDot(team, mark, NewLook.On && _chosen.Children.Count == 1) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(1, 0, 1, 0) });
    }

    /// <summary>How large the chosen card is beside a plate.</summary>
    internal const double ChosenScale = 0.3;

    internal ChosenCard? ChosenShown => _chosenShown;
}

/// <summary>The sign of a place in its colour, in a dark round: whom a chosen spell goes to.</summary>
internal sealed class SignDot : FrameworkElement
{
    private readonly int _team, _mark;
    private readonly bool _arrow;

    /// <param name="arrow">New look: the first of a row has the arrow before it.</param>
    public SignDot(int team, int mark, bool arrow = false)
    {
        (_team, _mark, _arrow) = (team, mark, arrow);
        (Width, Height) = (arrow ? 24 + DuelLook.ArrowWide : 24, 24);
        ToolTip = $"At the {PlaceSign.Name(team, mark)}";
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (NewLook.On) { DuelLook.Aim(new LookBoard(dc, this), PlaceSign.Name(_team, _mark), PlaceSign.Colour(_team, _mark), _arrow); return; }
        var c = new Point(12, 12);
        dc.DrawEllipse(Theme.Brush("#140c06"), new Pen(Theme.Brush("#e9cf97"), 1.2), c, 11.4, 11.4);
        PlaceSign.Draw(dc, PlaceSign.Name(_team, _mark), c, 7.6, Theme.Brush(PlaceSign.Colour(_team, _mark)), Theme.Brush("#140c06"));
    }
}
