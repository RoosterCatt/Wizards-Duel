using ArcanaDuel.Art.Look;
using ArcanaDuel.Art;
using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Net;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The duel: the circle, the log, the hand and the action buttons, driven by a <see cref="DuelSession"/>. The Gl2D twin of the WPF <c>DuelScreen</c>, the same public
/// surface. Steps are pulled one at a time, animated at the chosen pace, then finished; commands are posted on clicks and keys; input is gated on the player's own turn.
/// Nothing here decides a rule — it all comes from Play. The pump runs on a toolkit <see cref="DispatcherTimer"/> (16 ms) that the host's frame clock ticks; how long a step
/// takes to show is read from <see cref="Clock"/> (the wall clock, as WPF), and only ever changes the pace of the picture, never the duel.
/// <para>It is a <see cref="ScreenPage"/> (a page of the game): the router puts it in the root, listens to <see cref="Ended"/>, <see cref="Failed"/> and
/// <see cref="SpeedChanged"/>, and to <c>MenuWanted</c> (Esc with nothing open, and the Menu button), which in a duel is fleeing it, so it is asked first.</para>
/// <para>Where the toolkit differs from WPF: the keys are letters and digits, which arrive as typed text (<see cref="OnTextInput"/>), and Delete and Pause are keys of the
/// window (Delete discards the card that is picked, Pause pauses; Backspace also discards, left from before those two keys were there); a click that a button or a card takes does not reach the screen, so those
/// call <c>Hurry</c> themselves to skip the step that is being shown.</para></summary>
public sealed class DuelScreen : ScreenPage
{
    private readonly CircleView _circle = new();
    private readonly LogPanel _log = new();
    private readonly HandBar _hand;
    private readonly HealthBall _ball = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(BallLeft, 0, 0, 0) };
    private const double BallLeft = 14, BallGap = 10;
    private readonly StepAnimator _anim = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };

    private readonly TextBlock _roundText = PageParts.Label("", NewLook.On ? 22 : 16, Palette.Paper, bold: true);
    private readonly TextBlock _turnText = PageParts.Label("", 15, Palette.Gold, bold: true);
    private readonly TurnClock _turnClock = new() { Margin = new Thickness(0, 2, 0, 0) };
    private readonly FastSurge _surge = new();
    private readonly TextBlock _fastText = Margined(PageParts.Label("", 14, Sketch.Heading, bold: true));
    private int _beeped;                   // the second of the red clock that has beeped
    private int _joinsHeard;
    private DateTime? _choosingSince;      // when the person here began to choose, for the clock
    private readonly TextBlock _globalText = Margined(PageParts.Label("", 14, Palette.Paper, bold: true));
    private readonly TextBlock _orderText = PageParts.Label("", 13, "#cfe0d8");
    private readonly TextBlock _info = PageParts.Label("", 14, Palette.Paper, bold: true);
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    private readonly CombatButton _treasure = new("Draw");
    private readonly DuelPipSchoolPicker _pipSchool = new();
    private readonly DockPanel _infoRow = new() { LastChildFill = true, Margin = new Thickness(18, 6, 18, 2) };
    private readonly VersionChoice _versions = new();
    private (int A, int B)? _fusing;       // the two cards whose versions are shown
    private readonly CombatButton _pass = new("Pass");
    private readonly CombatButton _cast = new("Cast", 38);
    private readonly CombatButton _cancel = new("Cancel", 38);
    private readonly CombatButton _takeBack = new("Take back", 38);
    private bool _heldPick;                // item 12 / U32: a pick is held only for the host's lock (multiplayer PvE host-judge); single-player never holds
    private int _refusedSeen;              // item 12: take-backs the host has refused and the screen has already reported
    private string? _awayShown;            // the fight waits for somebody whose line was lost
    private bool _catchUp;                 // item 9: fast-forward the backlog to the live edge once, at watch start
    private readonly CombatButton _flee = new("Flee");
    private readonly ActionButton _logToggle = new("Hide log");
    private const double LogWidth = 248;
    private const double LogAutoHideBelow = 1500;   // below this window width the log is hidden by default (user can show it)
    private readonly ColumnDefinition _logColumn = new() { Width = new GridLength(LogWidth) };
    private bool _logShown = true;
    private bool _logUserToggled;
    private readonly Dictionary<PlaySpeed, ActionButton> _speedButtons = new();
    private readonly SoundButton _sound = new(), _music = new(music: true);
    /// <summary>Only in a duel without other people (user, 2026-12-05): stops the clock and the showing of steps.</summary>
    private readonly ActionButton _pause = new("Pause") { Visibility = Visibility.Collapsed };
    /// <summary>The spells of a minion, as cards, over the duel (user, 2026-12-05). A click or Esc closes it.</summary>
    private readonly Cover _minionCover = new() { Background = new SolidColorBrush(Color.FromArgb(0xa0, 0x08, 0x14, 0x12)), Visibility = Visibility.Collapsed };
    private readonly Cover _pauseCover = new() { Background = new SolidColorBrush(Color.FromArgb(0x90, 0x08, 0x14, 0x12)), Visibility = Visibility.Collapsed };
    /// <summary>Item 9a: a small banner at the top of the arena for a speed vote in a duel with other people. Unlike the pause cover it does not
    /// cover the duel: it takes only its own small place, and the duel plays on while the vote runs.</summary>
    private readonly Border _speedPrompt = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xe6, 0x10, 0x20, 0x1c)), BorderBrush = new SolidColorBrush(Color.FromArgb(0xff, 0x7f, 0xc8, 0xb0)),
        BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(8), Padding = new Thickness(20, 12, 20, 12),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 16, 0, 0), Visibility = Visibility.Collapsed,
    };
    private readonly TextBlock _speedPromptText = PageParts.Label("", 16, Palette.Paper, bold: true);
    private readonly ActionButton _speedYes = new("Yes"), _speedNo = new("No");
    private readonly SpeedChoice _speedChoice = new();

    private DuelSession? _session;
    private int _sideSize = 1;
    private PlaySpeed _speed = PlaySpeed.Normal;
    private DuelStep? _activeStep;
    private bool _landed;                  // the spell that is on the screen
    private bool _opened;                  // the first turn has come: from here on steps take their time
    private bool _inputShown;
    private int? _selectedCard;
    /// <summary>The enemies clicked so far for a card on one to four of them.</summary>
    private readonly List<Seat> _picked = new();
    private DateTime _lastTick;
    private bool _shotChoosing;
    private Seat? _waitingFor;
    private UiHost? _host;                 // the host that ticks the timer
    private Size _sized;                   // what the layout was last made for
    private bool _resizeWanted = true;
    private (string Words, int Left, int Total) _clockShown = ("", -1, -1);
    private double _height = 720;

    private static TextBlock Margined(TextBlock t)
    {
        t.Margin = new Thickness(22, 1, 0, 0);
        return t;
    }

    private static TextBlock Centred(TextBlock t)
    {
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 8, 0, 0);
        return t;
    }

    private bool Choosing => _session?.IsChoosing ?? _shotChoosing;

    /// <summary>When it is now, for the pace of the steps and the time to choose. The wall clock; a test sets a clock of its own that it moves by hand.</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    /// <summary>True while the duel is paused: no step goes on, the time to choose stands still and nothing can be chosen.</summary>
    internal bool Paused { get; private set; }

    /// <summary>Pauses or goes on; only in a duel that can be paused.</summary>
    internal void TogglePause()
    {
        if (_session is not { CanPause: true } || (!Paused && _timer is { IsEnabled: false })) return;
        Paused = !Paused;
        _pause.Text = Paused ? "Go on" : "Pause";
        _pauseCover.Visibility = Paused ? Visibility.Visible : Visibility.Collapsed;
        if (Paused) GlSounds.EndCast();
        Dirty();
        Refocus();
    }

    public event Action<DuelStep.DuelOver>? Ended;
    public event Action<Exception>? Failed;
    public event Action<PlaySpeed>? SpeedChanged;
    /// <summary>Item 9a: the person here proposed a new speed in a duel with other people; the router sends it to the lobby to vote on.</summary>
    public event Action<PlaySpeed>? SpeedWanted;
    /// <summary>Item 9a: the person here answered another person's speed proposal (Yes or No).</summary>
    public event Action<bool>? SpeedAnswered;
    /// <summary>Every step once, as its turn to be shown comes.</summary>
    public event Action<DuelStep>? StepBegun;

    public DuelScreen()
    {
        _hand = new HandBar(_pass, _treasure, _flee) { HorizontalAlignment = HorizontalAlignment.Center };
        Build();
        Focusable = true;
    }

    // ---- the timer ----

    private void StartTimer()
    {
        _timer.Tick -= Pump;
        _timer.Tick += Pump;
        _pumped = 0;
        _timer.Start();
        Attach();
    }

    /// <summary>Stops showing the duel: the timer lets go of this screen (the host keeps the timer itself, which is empty).</summary>
    public void Stop()
    {
        if (_timer.IsEnabled) PaintedArt.Moving = false;
        _timer.Stop();
        _timer.Tick -= Pump;
        _host = null;
    }

    /// <summary>The host ticks the timer once the screen is on it (the first layout).</summary>
    private void Attach()
    {
        if (!_timer.IsEnabled || OwnerHost is not { } host || ReferenceEquals(_host, host)) return;
        _host = host;
        host.Run(_timer);
    }

    private void Dirty() => OwnerHost?.InvalidateLayout();

    /// <summary>Takes the keys back after a button was pressed (a focused button would take Space and Enter for itself).</summary>
    private void Refocus() => OwnerHost?.SetFocus(this);

    // ---- layout ----

    /// <summary>Keeps the layout honest at small sizes: hide the log by default under a narrow window (the user can still
    /// show it), and scale the hand down so it never takes more than about a third of the window height.</summary>
    private void OnResize(double w, double h)
    {
        _sized = new Size(w, h);
        _resizeWanted = false;
        if (w <= 0 || h <= 0) return;
        _height = h;

        if (!_logUserToggled)
        {
            bool want = w >= LogAutoHideBelow;
            if (want != _logShown) ApplyLogShown(want);
        }

        // The turn clock grows with the window, so it stands out on a big screen too.
        _turnClock.Scale = Math.Clamp(h / 720, 1, 1.8);
        _surge.Scale = _turnClock.Scale;

        // The health ball stands in the bottom left corner. On a wide window the hand stays in the middle, else it makes room.
        double ball = Math.Min(h * 0.28, w * 0.142);
        (_ball.Height, _ball.Width) = (ball, ball * HealthBall.FrameWidth / HealthBall.FrameHeight);
        double taken = BallLeft + _ball.Width + BallGap;

        // The hand (up to seven cards) at full width is ~264 px tall; shrink it as one if that exceeds the budget. It already shrinks by itself to the width it is given.
        _hand.Scale = 1;
        _hand.Margin = new Thickness(0);
        _hand.Measure(new Size(Math.Max(1, w - taken - 14), double.PositiveInfinity));
        double fitted = _hand.Drawn, natural = _hand.DesiredSize.Height;
        double budget = h * 0.32;
        double scale = natural > budget && natural > 1 ? Math.Clamp(budget / natural, 0.4, 1.0) : 1.0;
        _hand.Scale = Math.Min(1, fitted * scale);
        bool middle = (w - _hand.DesiredSize.Width * scale) / 2 >= taken;
        _hand.Margin = new Thickness(middle ? 14 : taken, 0, 14, 0);
    }

    protected override Size MeasureOverride(Size available)
    {
        Attach();
        if (!double.IsInfinity(available.Width) && !double.IsInfinity(available.Height) && (_resizeWanted || available != _sized)) OnResize(available.Width, available.Height);
        return base.MeasureOverride(available);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // A parent that measured with no height (the toolkit's grid does) leaves the room to be learnt here: lay out again for it.
        if (_resizeWanted || finalSize != _sized)
        {
            OnResize(finalSize.Width, finalSize.Height);
            Measure(finalSize);
        }
        return base.ArrangeOverride(finalSize);
    }

    // ---- begin, watch, stop ----

    /// <summary>The place this duel is in. Only a picture: the duel does not know it.</summary>
    internal Place? Place { get; private set; }

    /// <summary>Goes to a place (new look only).</summary>
    internal void StandIn(Place place)
    {
        if (!NewLook.On) return;
        Place = place;
        Background = new PlaceBrush(place);
    }

    public void Begin(DuelSession session, PlaySpeed speed)
    {
        _session = session;
        StandIn(Places.For(session.Seed));
        _heldPick = false;
        _refusedSeen = 0;
        _catchUp = session.IsReturn;        // back in a fight that went on: straight to where it is now
        _awayShown = null;
        _previewsShown = "";
        SetShown(_takeBack, false);
        SetShown(_speedPrompt, false);
        _speed = speed;
        _anim.Speed = speed;
        UpdateSpeedButtons();
        _hand.Reset();
        _hand.DeckName = session.OwnPlan.Deck?.Name;
        _log.Clear();
        _log.Level = session.View.Player.Level;
        _circle.ClearFloats();
        _opened = false;
        _activeStep = null;
        _inputShown = false;
        _selectedCard = null;
        _picked.Clear();
        _versions.Close();
        _waitingFor = null;
        Paused = false;
        _speedChoice.Close();
        _votesLater = null;
        _joinsHeard = session.JoinsHeard;
        _pause.Text = "Pause";
        _pauseCover.Visibility = Visibility.Collapsed;
        _pause.Visibility = session.CanPause ? Visibility.Visible : Visibility.Collapsed;
        RenderState(session.View, Array.Empty<Seat>());
        _resizeWanted = true;           // only now there are cards to make room for
        Dirty();
        _lastTick = Clock();
        StartTimer();
        Refocus();
    }

    private string? _watching;
    private ActionButton? _stopWatching;

    /// <summary>A duel of others, only to watch (user, 2026-12-05, item 12): no hand, no buttons but one to stop watching.</summary>
    public void Watch(DuelSession session, PlaySpeed speed, string title, Action stop)
    {
        _watching = $"You are watching {title}.";
        Begin(session, speed);
        _catchUp = true;                            // a spectator joins at the newest point: the backlog is fast-forwarded (item 9)
        _hand.Visibility = Visibility.Collapsed;
        _ball.Visibility = Visibility.Collapsed;
        _info.Visibility = Visibility.Collapsed;    // it speaks to the person who plays
        _cast.Visibility = _cancel.Visibility = _pipSchool.Visibility = Visibility.Collapsed;       // the choices of the person who plays, too
        if (_stopWatching is null)
        {
            // The last one of the row: it has what the button leaves, and is cut there (beside the button it pushed that out of the window).
            _infoRow.Children.Add(new LobbyPage.Trimmed(PageParts.Text("", 17, Palette.Paper, bold: true), _watching, 17 * PageParts.TextScale, bold: true)
            {
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0), ToolTip = _watching,
            });
            _stopWatching = new ActionButton("Stop watching", primary: true);
            _buttons.Children.Add(_stopWatching);
            _stopWatching.Click += () => stop();
        }
        Dirty();
    }

    internal bool IsWatching => _watching is not null;

    /// <summary>Gives up a duel that is still going on, without showing the rest of it. Every step that was left still goes to
    /// <see cref="StepBegun"/>, the end of the duel last. When the end is not there in time (a computer wizard still thinks), the screen goes on and shows it when it comes.</summary>
    public void FleeNow()
    {
        Stop();
        if (_session is not { } session) return;
        _speedChoice.Close();
        session.Flee();
        if (_activeStep is { } shown) { _activeStep = null; session.Finished(shown); if (shown is DuelStep.DuelOver) return; }
        var limit = DateTime.UtcNow + FleeWait;
        while (DateTime.UtcNow < limit && session.Error is null)
        {
            bool running = session.IsRunning;          // looked up before the take: the end may come between the two, and it must not be left lying there with the clock stopped
            if (session.TryTake() is not { } step) { if (!running) return; Thread.Sleep(1); continue; }
            StepBegun?.Invoke(step);
            session.Finished(step);
            if (step is DuelStep.DuelOver) return;
        }
        StartTimer();
    }

    /// <summary>How long <see cref="FleeNow"/> holds the window for the end of the duel.</summary>
    internal TimeSpan FleeWait { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Renders a fixed snapshot with no live session, for <c>--shot</c>: the same controls the player sees, fed a
    /// crafted <see cref="DuelView"/>.</summary>
    public void ShowSnapshot(DuelView view, PlaySpeed speed, bool yourTurn, int? selected,
        IReadOnlyCollection<Seat> targetable, string? info, IReadOnlyList<LogLine>? log, IReadOnlyList<Seat>? picked = null, bool held = false)
    {
        _session = null;
        StandIn(Places.For(view.Wizards.Count * 31 + view.Round));
        _shotChoosing = yourTurn;
        _speed = speed;
        _anim.Speed = speed;
        _selectedCard = selected;
        _picked.Clear();
        if (picked is not null) _picked.AddRange(picked);
        UpdateSpeedButtons();
        _hand.Reset();
        RenderState(view, targetable);
        _resizeWanted = true;

        if (log is not null) { _log.Clear(); _log.Append(log); }

        _treasure.SetReason(yourTurn ? WhyNot.DrawTreasure(view, true) : WhyNot.NotYourTurn);
        _pass.SetReason(yourTurn ? WhyNot.Pass(view, true) : WhyNot.NotYourTurn);
        _flee.SetReason(null);

        if (selected is { } id && view.Hand.FirstOrDefault(c => c.Id == id) is { } card)
        {
            var options = Targeting.For(view, card);
            SetShown(_cast, !((options.NeedsChoice && !PicksSeveral(options)) || card.Spell.IsEnchant));
            SetShown(_cancel, true);
            if (PicksSeveral(options)) RenderPicked(view, card, "");
            else ShowPreviewFor(view, card, options.Choices);
        }
        else
        {
            SetShown(_cast, false);
            SetShown(_cancel, false);
        }

        SayInfo(info ?? "Your turn. Pick a card, draw treasure, or pass.");
        if (held) ApplyHeldChrome(view);     // item 12 / U32: a pick held for the host's lock (multiplayer host-judge). Take back only, no Confirm.
        Dirty();
    }

    /// <summary>The held-pick chrome (item 12 / U32), shared by the live hold and <c>--shot</c>: multiplayer host-judge shows Take back only and NO
    /// Confirm, because the host, not this screen, locks the side in. Single-player never holds (its pick commits at once), so there is no Confirm.</summary>
    private void ApplyHeldChrome(DuelView view)
    {
        SetShown(_cast, false);
        SetShown(_cancel, false);
        SetShown(_takeBack, true);
        _takeBack.SetReason(null);
        const string wait = "Your pick is in — take it back to choose again.";
        _pass.SetReason(wait);
        _treasure.SetReason(wait);
        var plan = view.Plans.FirstOrDefault(p => p.Seat == view.Player.Seat);
        string verb = plan is { } p ? $"You will cast {p.Spell.Name}." : "You will pass.";
        SayInfo($"{verb} Waiting for your team — take it back to choose again.");
    }

    // ---- layout of the parts ----

    private void Build()
    {
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Star()));
        Body.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        // Top bar.
        var topLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var topLine = new StackPanel { Orientation = Orientation.Horizontal };
        topLine.Children.Add(_roundText);
        topLine.Children.Add(new TextBlock { Width = 18 });
        topLine.Children.Add(_turnText);
        topLine.Children.Add(_globalText);
        topLine.Children.Add(_fastText);
        _orderText.TextWrapping = TextWrapping.Wrap;
        topLeft.Children.Add(topLine);
        topLeft.Children.Add(_orderText);

        foreach (var sp in new[] { PlaySpeed.Normal, PlaySpeed.Fast, PlaySpeed.Instant })
        {
            var b = new ActionButton(sp.ToString());
            var captured = sp;
            b.Click += () => { PickSpeed(captured); Refocus(); };
            _speedButtons[sp] = b;
        }
        _flee.Click += DoFlee;

        var speedRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var speedWords = PageParts.Label(NewLook.On ? "" : "Speed:", 13, "#cfe0d8");
        speedWords.Margin = new Thickness(0, 0, 8, 0);
        speedWords.VerticalAlignment = VerticalAlignment.Center;
        speedRow.Children.Add(speedWords);
        foreach (var b in _speedButtons.Values) speedRow.Children.Add(b);
        speedRow.Children.Add(new TextBlock { Width = 10 });
        _logToggle.Click += () => { ToggleLog(); Refocus(); };
        _pause.Click += TogglePause;
        speedRow.Children.Add(_pause);
        speedRow.Children.Add(_logToggle);
        var settings = new ActionButton("Settings") { ToolTip = "Sound, music, speed and the Sandbox options. F1 does the same. A duel you play alone waits." };
        settings.Click += () => PageParts.OpenSettings(settings);
        speedRow.Children.Add(settings);
        var menu = new ActionButton("Menu") { ToolTip = "Back to the main screen. You are asked first: it is fleeing the duel." };
        menu.Click += () => PageParts.GoToMenu(menu);
        speedRow.Children.Add(menu);

        // A two-column grid, not a dock panel: the controls on the right keep their full width (so none of them is cut off at
        // 1280) and the round/turn/order block on the left takes the rest and wraps, so the order line can never run into
        // "Speed:".
        // The sheet of the new look is taller than the bare words: it stands closer to the edge, so the circle keeps its height and the wizards of 8 against 8 their size.
        var topBar = new Grid { Margin = NewLook.On ? new Thickness(18, 4, 18, 2) : new Thickness(18, 12, 18, 8) };
        topBar.RowDefinitions.Add(new RowDefinition(GridLength.Auto));        // a grid with only a star row has no height of its own in the toolkit
        topBar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        topBar.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        speedRow.Margin = new Thickness(12, 0, 0, 0);
        var said = Slip.Of(topLeft, PaperLook.Paper, new Thickness(14, 2, 16, 4));
        Grid.SetColumn(said, 0);
        Grid.SetColumn(speedRow, 1);
        topBar.Children.Add(said);
        topBar.Children.Add(speedRow);
        Grid.SetRow(topBar, 0);
        Body.Children.Add(topBar);

        // Centre: circle + log.
        var centre = new Grid { Margin = new Thickness(14, 0, 14, 0) };
        centre.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star()));
        centre.ColumnDefinitions.Add(_logColumn);
        Grid.SetColumn(_circle, 0);
        Grid.SetColumn(_log, 1);
        _log.Margin = new Thickness(12, 0, 0, 0);
        centre.Children.Add(_circle);
        centre.Children.Add(_log);
        Grid.SetColumn(_turnClock, 0);
        centre.Children.Add(_turnClock);
        Grid.SetColumn(_surge, 0);
        centre.Children.Add(_surge);
        Grid.SetRow(centre, 1);
        Body.Children.Add(centre);

        _circle.SeatClicked += OnSeatClicked;
        _circle.PlateClicked += OnPlateClicked;
        _circle.HasStats = seat => _session?.StatsOf(seat) is not null;
        _circle.MinionSpellsWanted += ShowMinionSpells;
        _ball.Cracked += () => GlSounds.Play(Sfx.BallCracks);

        // Bottom: info + hand + buttons.
        _hand.Margin = new Thickness(14, 0, 14, 0);
        _hand.Picked += OnCardPicked;
        _hand.DiscardRequested += OnDiscard;
        _treasure.Click += DoTreasure;
        _pass.Click += DoPass;
        _pipSchool.Chosen += DoPipSchool;
        _cast.Click += DoCast;
        _cancel.Click += ClearSelection;
        _takeBack.Click += DoTakeBack;

        _buttons.Children.Add(_cast);
        _buttons.Children.Add(_cancel);
        _buttons.Children.Add(_takeBack);
        _takeBack.Visibility = Visibility.Collapsed;
        _buttons.Children.Add(_pipSchool);

        DockPanel.SetDock(_buttons, Dock.Right);
        _info.VerticalAlignment = VerticalAlignment.Center;
        _infoRow.Children.Add(_buttons);
        _infoRow.Children.Add(Slip.Of(_info, "#ffd768", new Thickness(16, 5, 18, 6)));

        var bottom = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        bottom.Children.Add(_infoRow);
        var handRow = new Grid();
        handRow.RowDefinitions.Add(new RowDefinition(GridLength.Auto));      // a grid with only a star row has no height of its own in the toolkit
        handRow.Children.Add(_hand);
        handRow.Children.Add(_ball);
        bottom.Children.Add(handRow);
        Grid.SetRow(bottom, 2);
        Body.Children.Add(bottom);

        // Over the ring and the hand while paused: nothing can be clicked there, a click goes on.
        var paused = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        paused.Children.Add(new LetteredText { Text = "Paused", LetterHeight = 54 * 0.74, HorizontalAlignment = HorizontalAlignment.Center });
        paused.Children.Add(Centred(PageParts.Label("Click here, press Space or Go on to play on.", 18, Palette.Paper, bold: true)));
        _pauseCover.Child = paused;
        _pauseCover.Clicked = () => { if (Paused) TogglePause(); };
        Grid.SetRow(_pauseCover, 1);
        Grid.SetRowSpan(_pauseCover, 2);
        Body.Children.Add(_pauseCover);

        // Item 9a: the speed-vote banner, over the top of the arena (a vote does not cover or pause the duel).
        var speedBox = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        _speedPromptText.HorizontalAlignment = HorizontalAlignment.Center;
        speedBox.Children.Add(_speedPromptText);
        var speedAnswer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        _speedYes.Click += () => DoSpeedAnswer(true);
        _speedNo.Click += () => DoSpeedAnswer(false);
        _speedNo.Margin = new Thickness(10, 0, 0, 0);
        speedAnswer.Children.Add(_speedYes);
        speedAnswer.Children.Add(_speedNo);
        speedBox.Children.Add(speedAnswer);
        _speedPrompt.Child = speedBox;
        Grid.SetRow(_speedPrompt, 1);
        Body.Children.Add(_speedPrompt);
        Grid.SetRow(_speedChoice, 1);
        Grid.SetRowSpan(_speedChoice, 2);
        Body.Children.Add(_speedChoice);

        _minionCover.Clicked = CloseCover;
        Grid.SetRowSpan(_minionCover, 3);
        Body.Children.Add(_minionCover);

        _versions.Picked += s => { if (_fusing is { } two) Fuse(two.A, two.B, s.Id); };
        Grid.SetRowSpan(_versions, 3);
        Body.Children.Add(_versions);

        Grid.SetRowSpan(_pipSchool.Layer, 3);
        Body.Children.Add(_pipSchool.Layer);
    }

    /// <summary>A board over the duel that does one thing on a left click and takes every click.</summary>
    private sealed class Cover : Border
    {
        public Action? Clicked { get; set; }

        public override void OnMouseDown(MouseButtonEventArgs e)
        {
            if (e.Button == MouseButton.Left) Clicked?.Invoke();
            e.Handled = true;
        }
    }

    // ---- the pump ----

    private const int Opening = 30;
    private int _pumped;

    private void Pump()
    {
        var session = _session;
        if (session is null) return;

        // Its first frames wait for their pictures; and the size of a card is known only after them.
        if (++_pumped == Opening)
        {
            PaintedArt.Moving = true;
            CardArt.Ask(session.SpellsInDuel);
        }
        var now = Clock();
        double dt = (now - _lastTick).TotalMilliseconds;
        _lastTick = now;
        if (Paused)
        {
            // The time to choose stands where it was.
            if (_choosingSince is { } since) _choosingSince = since.AddMilliseconds(dt);
            return;
        }
        if (_votesLater is { } votes && session.OthersHere) VoteWith(votes);
        if (_joinsHeard != session.JoinsHeard)
        {
            // Somebody joins: the whole time to choose again, for everybody.
            _joinsHeard = session.JoinsHeard;
            if (_choosingSince is not null) (_choosingSince, _beeped) = (now, 0);
        }
        if (PicksSpeed && session.Error is null)
        {
            // Everybody picks one speed: as in a pause, the duel stands and the time to choose with it. The host's word ends it.
            if (_choosingSince is { } since) _choosingSince = since.AddMilliseconds(dt);
            _speedChoice.Tick(dt);
            if (_speedChoice.IsOverdue) SettleSpeed(null);
            return;
        }
        _ball.Tick(dt);
        _circle.Tick(dt);

        if (session.Error is { } err) { Stop(); Failed?.Invoke(err); return; }
        // A held pick (multiplayer host-judge) stops the time to choose like Pause: the time spent held does not count, so a take-back goes on from what was left.
        if (_heldPick && _choosingSince is { } heldSince) _choosingSince = heldSince.AddMilliseconds(dt);
        TickClock(session, now);

        // item 12 (multiplayer host-judge): the host's lock resolves the held pick with no local confirm, so the hold ends in the session (HasHeldPick goes
        // false) while this screen may still be animating the resolution. Clear the held chrome the moment the session lets go.
        if (_heldPick && !session.HasHeldPick) ClearHeld();

        if (session.AwayText != _awayShown)         // it counts down, also over a cast that is still shown
        {
            _awayShown = session.AwayText;
            UpdateTopBar(session.View);
        }

        if (_catchUp) { CatchUp(session); return; }

        if (_activeStep is not null)
        {
            bool done = _anim.Advance(dt);
            if (_activeStep is DuelStep.Cast cast)
            {
                if (!_landed && (done || _anim.Progress >= StepTiming.Contact)) Land(cast);
                _circle.SetCastProgress(done ? 1.0 : _anim.Progress);
            }
            if (done) FinishActive();
            return;
        }

        var step = session.TryTake();
        if (step is not null) { BeginStep(step); return; }

        bool choosing = session.IsChoosing;
        if (choosing && !_inputShown) { _inputShown = true; RenderInput(); }
        else if (!choosing && _inputShown) { _inputShown = false; _selectedCard = null; _versions.Close(); if (_heldPick) ClearHeld(); RenderWaiting(); }

        if (choosing && _inputShown) RefreshPreviews(session);

        if (session.WaitingFor != _waitingFor)      // somebody at another computer begins or has finished choosing
        {
            _waitingFor = session.WaitingFor;
            if (!choosing) { RenderState(session.View, Array.Empty<Seat>()); RenderWaiting(); }
        }

        // item 12: a take-back that lost the race to the host's lock was refused: tell the person their original pick stands.
        if (session.TakeBacksRefused != _refusedSeen)
        {
            _refusedSeen = session.TakeBacksRefused;
            SayInfo("Too late — your side was already locked in. Your pick stands.");
        }
    }

    /// <summary>Item 12a(a): a teammate at another computer picks while the person here is still choosing. The ring is drawn again only when what the
    /// previews say changes (the picture of the hand and the buttons stay as they are).</summary>
    private void RefreshPreviews(DuelSession session)
    {
        if (PreviewKey(session.LivePreviews) == _previewsShown) return;
        IReadOnlyCollection<Seat> targetable = Array.Empty<Seat>();
        if (_selectedCard is { } id && session.View.Hand.FirstOrDefault(c => c.Id == id) is { } card && !card.Spell.IsEnchant) targetable = Targeting.For(session.View, card).Clickable;
        ShowRing(session.View, targetable);
    }

    private string _previewsShown = "";

    private static string PreviewKey(IReadOnlyList<PlanView>? previews) =>
        previews is null ? "" : string.Join(",", previews.Select(p => $"{p.Seat.Team}.{p.Seat.Position}:{p.Spell.Id}"));

    /// <summary>Item 9: when a spectator joins, finish the backlog with no animation until the duel reaches its live edge: the engine is blocked
    /// waiting for a choice (<see cref="DuelSession.WaitingFor"/>) or has stopped. It stays on while the engine is still resolving the backlog (steps
    /// arrive on another thread, so a drained queue mid-backlog is not the edge): the catch-up spans pump ticks until the edge, then is cleared for
    /// good, so later live rounds animate normally.</summary>
    private void CatchUp(DuelSession session)
    {
        while (true)
        {
            if (_activeStep is { } active)
            {
                if (active is DuelStep.Cast cast && !_landed) Land(cast);
                FinishActive();                                   // fires Ended for a DuelOver and stops the timer
                if (active is DuelStep.DuelOver) { EndCatchUp(); return; }
                continue;
            }
            if (session.TryTake() is not { } step)
            {
                // No step right now. The live edge is when the engine waits for a choice, or has stopped. Otherwise it is still resolving the backlog on its thread.
                if (!session.IsRunning || session.IsLive) EndCatchUp();
                return;
            }
            BeginStep(step);                                      // may finish an opening step by itself; the loop top handles the rest
        }
    }

    /// <summary>The backlog is shown: what its steps floated over the circle is not news any more.</summary>
    private void EndCatchUp()
    {
        _catchUp = false;
        _circle.ClearFloats();
    }

    private void BeginStep(DuelStep step)
    {
        _activeStep = step;
        _waitingFor = null;
        StepBegun?.Invoke(step);
        if (!_session!.IsChoosing) RenderWaiting();   // the step can arrive before the pump has seen that the turn is over
        bool opening = !_opened && StepTiming.IsOpening(step);
        _opened |= !opening;
        _anim.Begin(step, quick: opening);
        if ((!opening || step is DuelStep.DuelStarted) && !_catchUp) GlSounds.Play(DuelSounds.AtStart(step, _speed));
        // Fast PvP: the damage grows at each new round, and the screen shows it (user, 2026-12-05 night).
        if (step is DuelStep.RoundStarted { Round: >= 1 and <= DuelSounds.FastRounds } r && step.After.FastPvP)
            _surge.Show((int)Math.Round(DuelState.FastBoostAt(r.Round) * 100));
        ApplyVisuals(step);
        if (_anim.IsDone) FinishActive();
    }

    /// <summary>The spell arrives: only now does anybody look different.</summary>
    private void Land(DuelStep.Cast step)
    {
        _landed = true;
        if (!_catchUp) GlSounds.Play(DuelSounds.AtContact(step, _speed));
        ShowRing(step.After, Array.Empty<Seat>());
    }

    private void Skip()
    {
        _anim.Skip();
        if (_activeStep is DuelStep.Cast && !_landed) GlSounds.EndCast();
    }

    /// <summary>A click or a key that hurries the step that is on the screen, if there is one.</summary>
    private void Hurry()
    {
        if (Paused || PicksSpeed) return;
        if (_activeStep is not null && !_anim.IsDone) Skip();
    }

    private void FinishActive()
    {
        var step = _activeStep!;
        _activeStep = null;
        if (step is DuelStep.Cast cast)
        {
            _circle.ClearCast();
            FloatHits(cast);
        }
        _session!.Finished(step);
        _anim.Clear();

        if (step is DuelStep.DuelOver over) { Stop(); Ended?.Invoke(over); return; }

        if (_session.IsChoosing) { _inputShown = true; RenderInput(); }
        else { _inputShown = false; RenderState(_session.View, Array.Empty<Seat>()); }
    }

    /// <summary>The numbers of a cast stay a while after it, rising over who took them (user, 2026-12-05, items 6a and 6c).</summary>
    private void FloatHits(DuelStep.Cast cast)
    {
        foreach (var hit in cast.Hits)
        {
            if (hit.Damage > 0) _circle.Float(hit.Target, string.Join(" ", (hit.Strikes.Count > 1 ? hit.Strikes : new[] { hit.Damage }).Select(n => $"−{n}")), Palette.SchoolColour(cast.Spell.SchoolId), 34, linger: true);
            else if (hit.Healing > 0) _circle.Float(hit.Target, $"+{hit.Healing}", Palette.SchoolColour("life"), 34, linger: true);
        }
    }

    private void ApplyVisuals(DuelStep step)
    {
        _landed = step is not DuelStep.Cast || _anim.IsDone;
        RenderState(step.After, Array.Empty<Seat>(), _landed ? null : CastViews.UntilContact((DuelStep.Cast)step));
        _log.Append(LogText.Short(step));

        switch (step)
        {
            case DuelStep.Cast c:
                // The cast plays as an animation driven by the step clock (card fly-up, school-colour shape, reaction, big
                // number). At Instant the step is already done, so this is cleared at once and the after-state just shows.
                _circle.BeginCast(c);
                _circle.SetCastProgress(_anim.IsDone ? 1.0 : 0.0);
                break;
            case DuelStep.OverTimeTicked t:
                _circle.Float(t.Seat, t.IsHeal ? $"+{t.Amount}" : $"−{t.Amount}",
                    Palette.SchoolColour(t.IsHeal ? "life" : t.SchoolId));
                break;
            case DuelStep.PactTurned { Damage: > 0 } p:
                _circle.Float(p.Maker, $"−{p.Damage}", Palette.SchoolColour("shadow"));
                break;
            case DuelStep.PactTurned p when _speed != PlaySpeed.Instant:
                _circle.Float(p.Maker, p.Turn switch { PactTurn.Fed => "Pact: fed", PactTurn.Grew => "Pact: grows", _ => "Pact: over" }, Palette.SchoolColour("shadow"), 18);
                break;
            case DuelStep.BossSays b when _speed != PlaySpeed.Instant:
                _circle.Float(b.Seat, b.Words, Palette.SchoolColour(BossSchool(step, b.Seat)), 18, linger: true, lasts: StepTiming.MessageTime(b.Words, _speed).TotalMilliseconds);
                break;
            case DuelStep.SpellChanged ch when _speed != PlaySpeed.Instant:
                string tag = ch.ToBoss ? "Mine now!" : "Cheat!";
                _circle.Float(ch.Boss, tag, Palette.SchoolColour(BossSchool(step, ch.Boss)), 20, linger: true, lasts: StepTiming.MessageTime(tag, _speed).TotalMilliseconds);
                break;
            case DuelStep.ShapeEnded s when _speed != PlaySpeed.Instant:
                _circle.Float(s.Seat, "Back to normal", Palette.Muted, 18);
                break;
            case DuelStep.Arrived m when _speed != PlaySpeed.Instant:
                if (step.After.Wizards.FirstOrDefault(w => w.Seat == m.Seat) is { } here) _circle.Float(m.Seat, m.Seat.Team == 0 ? "Joins you!" : "One more!", Palette.SchoolColour(here.SchoolId), 22);
                break;
            case DuelStep.MinionCame m when _speed != PlaySpeed.Instant:
                if (step.After.Wizards.FirstOrDefault(w => w.Seat == m.Seat) is { } came) _circle.Float(m.Seat, came.Name, Palette.SchoolColour(came.SchoolId), 18);
                break;
            case DuelStep.MinionLeft m when _speed != PlaySpeed.Instant:
                _circle.Float(m.Seat, m.Reason switch { MinionExit.Defeated => "Defeated", MinionExit.Sacrificed => "Given up", MinionExit.Replaced => "Makes room", _ => "Done!" }, Palette.Muted, 18);
                break;
        }
    }

    private static string BossSchool(DuelStep step, Seat seat) => step.After.Wizards.FirstOrDefault(w => w.Seat == seat)?.SchoolId ?? "balance";

    // ---- rendering ----

    /// <param name="ring">What the ring shows, when that is not the same yet.</param>
    private void RenderState(DuelView view, IReadOnlyCollection<Seat> targetable, DuelView? ring = null)
    {
        _circle.ClearPreview();   // re-set below only while choosing a target
        ShowRing(ring ?? view, targetable);
        _hand.Show(view, _selectedCard);
        if (!IsWatching) _pipSchool.Show(view.Player, Choosing);
        UpdateTopBar(view);
    }

    private void ShowRing(DuelView view, IReadOnlyCollection<Seat> targetable)
    {
        _sideSize = CircleLayout.SideSize(view);
        _circle.AtOnce = _session is null || _speed == PlaySpeed.Instant || _catchUp;
        _ball.Show(view.Player, _circle.AtOnce);
        var previews = Choosing && _session is { } ses ? ses.LivePreviews : null;        // item 12a(a): teammates' picks that arrived while the person here chooses
        _previewsShown = PreviewKey(previews);
        _circle.Show(view, _sideSize, targetable, Choosing ? view.Player.Seat : _waitingFor ?? view.Acting, _picked, previews);
        // OURS: a wide circle has a row of plates at the top, so the clock stands on the middle of the floor instead. In the boss fight (eight
        // along the back, four along the front) it stands in the free corner above the health ball, the dial over the words (user, 2026-12-06).
        bool corner = CircleLayout.IsWide(_sideSize) && CircleLayout.TeamSize(view, 0) <= 4;
        var horizontal = corner ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        var vertical = corner ? VerticalAlignment.Bottom : CircleLayout.IsWide(_sideSize) ? VerticalAlignment.Center : VerticalAlignment.Top;
        var margin = corner ? new Thickness(6, 0, 0, 4) : new Thickness(0, 2, 0, 0);
        if (_turnClock.Stacked != corner || _turnClock.HorizontalAlignment != horizontal || _turnClock.VerticalAlignment != vertical || _turnClock.Margin != margin)
        {
            _turnClock.Stacked = corner;
            _turnClock.HorizontalAlignment = horizontal;
            _turnClock.VerticalAlignment = vertical;
            _turnClock.Margin = margin;
            Dirty();
        }
    }

    private void UpdateTopBar(DuelView view)
    {
        PageParts.Say(_roundText, $"Round {Math.Max(1, view.Round)}");
        string whose = Choosing ? "Your turn"
            : _waitingFor is { } person ? $"{SeatName(view, person)} is choosing"
            : view.Acting is { } a ? (a.Team == 0 && a == view.Player.Seat ? "Your turn"
                : $"{SeatName(view, a)}'s turn") : "...";
        PageParts.Say(_turnText, _awayShown ?? (Choosing ? "" : whose));       // the big words over the duel say it then
        if (_session is null) ShowClock(Choosing ? "Your turn" : "", Choosing ? 23 : 0, Choosing ? 30 : 0);     // a picture shows the clock as it looks
        PageParts.Say(_globalText, view.Global is { } g
            ? $"For everyone: {string.Join(", ", ModifierText.Phrases(g.Effects.Concat(g.CasterEffects).OfType<GlobalEffect>().SelectMany(e => e.Modifiers).ToArray()))}"
            : "");
        _globalText.ToolTip = view.Global is { } named ? $"{named.Name}. It lasts until another global spell takes its place." : null;
        PageParts.Say(_fastText, view.FastPvP ? $"Fast PvP: damage +{Math.Round(view.FastBoost * 100)}%, pierce +{Math.Round(DuelState.FastPierce * 100)}%" : "");
        _fastText.ToolTip = view.FastPvP ? "Damage grows by 10% each round, up to 200%. Every attack has 20% more pierce. The cards show it." : null;

        string first = view.StartingTeam == 0 ? "Your side goes first" : "The other side goes first";
        // Short (first-name) order so the line stays compact and never collides with the speed controls.
        var names = view.TurnOrder.Where(s => view.Wizards.Any(w => w.Seat == s)).Select(s => ShortName(view, s));
        var (shown, full) = DisplayModels.OrderLine(first, names.ToArray());
        PageParts.Say(_orderText, shown);
        _orderText.ToolTip = shown == full ? null : full;
    }

    /// <summary>The clock changes: the toolkit lays out again only when it is told.</summary>
    private void ShowClock(string words, int left, int total)
    {
        if (_clockShown == (words, left, total)) return;
        _clockShown = (words, left, total);
        _turnClock.Show(words, left, total);
        Dirty();
    }

    /// <summary>What there is to click on: wizards, minions or both.</summary>
    internal static string Whom(DuelView view, IReadOnlyList<Seat> choices)
    {
        int minions = view.Wizards.Count(w => w.Minion is not null && choices.Contains(w.Seat));
        return minions == 0 ? "a glowing wizard" : minions == choices.Count ? "a glowing minion" : "a glowing wizard or minion";
    }

    /// <summary>With one enemy left there is nothing to add up: a click casts, as with any other card.</summary>
    private static bool PicksSeveral(TargetOptions options) => options.Several && options.Choices.Count > 1;

    /// <summary>The button and the middle of the circle while one to four enemies are picked.</summary>
    private void RenderPicked(DuelView view, CardView card, string why)
    {
        SetShown(_cast, true);
        SetText(_cast, _picked.Count == 0 ? "Cast" : $"Cast on {_picked.Count}");
        _cast.SetReason(why.Length > 0 ? why : _picked.Count == 0 ? $"Click the {(card.Spell.Mode == TargetMode.SelectedAllies ? "friends" : "enemies")} it goes on first." : null);
        var (head, lines) = SharedPreview(view, card, _picked);
        _circle.SetPreview(head, lines);
    }

    /// <summary>What a card on one to four enemies would do: the base damage for as many as are picked, and what each of them has in the way. Before
    /// the first click, the base damage for every number of them.</summary>
    internal static (string Title, IReadOnlyList<string> Lines) SharedPreview(DuelView view, CardView card, IReadOnlyList<Seat> picked)
    {
        var enemies = Targeting.For(view, card).Choices;
        if (card.Spell.Mode == TargetMode.SelectedAllies)
        {
            var chosen = card.Spell.ForEnemies(Math.Max(1, picked.Count));
            return (picked.Count == 0 ? "Pick one or more friends" : picked.Count == 1 ? "For one" : $"For each of {picked.Count}",
                CardText.LineTexts(chosen with { CasterEffects = Array.Empty<SpellEffect>(), UsedUp = false }));
        }
        AttackPreviewResult? On(Seat seat, int n) => AttackPreview.For(view, card.Spell, seat, enemies: n);
        static string Each(int n) => n == 1 ? "" : $" to each of {n}";
        if (picked.Count == 0)
        {
            var all = Enumerable.Range(1, enemies.Count).Select(n => On(enemies[0], n) is { DoesNothing: false } p ? Amount(p) + (n == 1 ? " to one" : Each(n)) : null).OfType<string>().ToArray();
            string most = enemies.Count switch { 2 => "or two", 3 => "to three", _ => "to four" };
            return ($"Pick one {most} enemies", all.Length == 0 ? Array.Empty<string>() : new[] { $"Base damage {string.Join(", ", all)}" });
        }
        var ordered = enemies.Where(picked.Contains).ToArray();
        var previews = ordered.Select(s => (Name: ShortName(view, s), Of: On(s, ordered.Length))).ToArray();
        var lines = new List<string>();
        if (previews.Select(p => p.Of).FirstOrDefault(p => p is { DoesNothing: false }) is { } first)
        {
            lines.Add($"Base damage {Amount(first)}{Each(ordered.Length)}");
            lines.Add($"Your blades: {Labels(first.Blades)}");
        }
        foreach (var (name, of) in previews)
        {
            var there = of is null ? Array.Empty<CombatantEffect>() : of.TargetTraps.Concat(of.TargetShields).ToArray();
            lines.Add(of is { DoesNothing: true } ? $"{name}: it would do nothing" : $"{name}: {(there.Length == 0 ? "nothing in the way" : Labels(there))}");
        }
        return (ordered.Length == 1 ? $"Aim at {SeatName(view, ordered[0])}" : $"Aim at {ordered.Length} enemies", lines);
    }

    private static string Amount(AttackPreviewResult p) => string.Join(" + ", p.Hits.Select(h => h.Min == h.Max ? $"{h.Min}" : $"{h.Min} to {h.Max}")
        .Concat(p.OverTime.Select(d => d.AtEnd ? $"{d.PerTick} after {d.Ticks} rounds" : $"{d.PerTick} a round for {d.Ticks} rounds")));

    private static string SeatName(DuelView view, Seat seat) =>
        view.Wizards.FirstOrDefault(w => w.Seat == seat)?.Name ?? "?";

    private static string ShortName(DuelView view, Seat seat)
    {
        var name = SeatName(view, seat);
        if (view.Wizards.Any(w => w.Seat == seat && w.Minion is not null)) return name;   // "Sir" alone says nothing
        if (PlateName.StartsWithTitle(name)) return name;                                  // "The" alone says nothing either
        int space = name.IndexOf(' ');
        return space > 0 ? name[..space] : name;
    }

    /// <summary>The bottom line and buttons while it is not the player's turn: nothing from the last choice stays up.</summary>
    private void RenderWaiting()
    {
        if (_session is not { } session) return;
        SetShown(_cast, false);
        SetShown(_cancel, false);
        _treasure.SetReason(WhyNot.DrawTreasure(session.View, false));
        _pass.SetReason(WhyNot.Pass(session.View, false));
        SayInfo(_waitingFor is { } person ? $"Waiting for {SeatName(session.View, person)} to choose." : WaitingText);
    }

    internal const string WaitingText = "Spells are being cast. Click or press Space to skip ahead.";
    internal string InfoText => _info.Text;

    /// <summary>The big words over the duel ("Your turn" while the person here chooses) and the seconds on its dial (0 = no dial).</summary>
    internal (string Words, int Seconds) TurnClockShown => (_turnClock.Visibility == Visibility.Visible ? _turnClock.Words : "", _turnClock.SecondsLeft);
    internal HealthBall Ball => _ball;
    internal CircleView Circle => _circle;
    internal void TestStep(DuelStep step) => ApplyVisuals(step);
    internal HandBar Hand => _hand;
    internal bool CastShown => _cast.Visibility == Visibility.Visible;
    internal bool CancelShown => _cancel.Visibility == Visibility.Visible;
    internal CombatButton CastButton => _cast;
    internal CombatButton CancelButton => _cancel;
    internal CombatButton PassButton => _pass;
    internal CombatButton DrawButton => _treasure;
    internal CombatButton FleeButton => _flee;
    internal DuelPipSchoolPicker PipSchool => _pipSchool;
    internal VersionChoice Versions => _versions;
    internal IReadOnlyDictionary<PlaySpeed, ActionButton> SpeedButtons => _speedButtons;
    internal ActionButton PauseButton => _pause;
    internal bool InputShown => _inputShown;
    internal DuelStep? ActiveStep => _activeStep;
    internal bool Landed => _landed;
    internal int? SelectedCard => _selectedCard;
    internal IReadOnlyList<Seat> PickedSeats => _picked;

    private void RenderInput()
    {
        var session = _session;
        if (session is null) return;
        var view = session.View;

        IReadOnlyCollection<Seat> targetable = Array.Empty<Seat>();
        if (_selectedCard is { } id && view.Hand.FirstOrDefault(c => c.Id == id) is { } card)
        {
            var options = Targeting.For(view, card);
            targetable = options.Clickable;
        }
        RenderState(view, targetable);

        // Button reasons from Play's WhyNot (the session has the last word, but these match it).
        _treasure.SetReason(WhyNot.DrawTreasure(view, session.IsChoosing));
        _pass.SetReason(WhyNot.Pass(view, session.IsChoosing));
        _flee.SetReason(null);

        if (_selectedCard is { } sel && view.Hand.FirstOrDefault(c => c.Id == sel) is { } selCard)
        {
            var options = Targeting.For(view, selCard);
            string why = WhyNot.Cast(view, sel, session.IsChoosing) ?? "";
            var face = DisplayModels.Face(selCard, view.Player.Level);
            if (selCard.Spell.IsEnchant)
            {
                SetShown(_cast, false);
                SetShown(_cancel, true);
                SayInfo(why.Length > 0 ? $"{face.Title}: {why}" : $"Click the card that {face.Title} goes on.");
            }
            else if (PicksSeveral(options))
            {
                SetShown(_cancel, true);
                SayInfo(why.Length > 0 ? $"{face.Title}: {why}"
                    : _picked.Count == 0 ? $"Choosing targets for {face.Title}. Click {Whom(view, options.Choices).Replace("a glowing", "one or more glowing").Replace("wizard", "wizards").Replace("minion", "minions")}{OrFuse(view, sel)}."
                    : $"{face.Title} on {string.Join(", ", options.Choices.Where(_picked.Contains).Select(s => ShortName(view, s)))}. Click Cast{(_picked.Count < options.Choices.Count ? ", or add another one" : "")}.");
                RenderPicked(view, selCard, why);
            }
            else if (options.NeedsChoice)
            {
                SetShown(_cast, false);
                SetShown(_cancel, true);
                SayInfo(why.Length > 0 ? $"{face.Title}: {why}"
                    : options.WholeTeam ? $"Choosing a team for {face.Title}. Click {Whom(view, options.Choices)} of the team to hit{OrFuse(view, sel)}."
                    : $"Choosing a target for {face.Title}. Click {Whom(view, options.Choices)}{OrFuse(view, sel)}.");
                ShowPreviewFor(view, selCard, options.Choices);
            }
            else
            {
                SetShown(_cast, true);
                SetShown(_cancel, true);
                SetText(_cast, "Cast");
                _cast.SetReason(why.Length > 0 ? why : null);
                SayInfo(why.Length > 0 ? $"{face.Title}: {why}" : $"Ready to cast {face.Title} {LowerKind(face.Kind)}{(OrFuse(view, sel) is { Length: > 0 } fuse ? ". You can also click" + fuse[4..] : "")}.{(options.Clickable.Count > 0 ? " You can also click your own wizard." : "")}");
            }
            // It can be fused even when it cannot be cast.
            if (why.Length > 0 && session.IsChoosing && OrFuse(view, sel) is { Length: > 0 } instead) SayInfo($"{face.Title}: {why}. You can click{instead[4..]}.");
        }
        else
        {
            SetShown(_cast, false);
            SetShown(_cancel, false);
            SayInfo("Your turn. Pick a card, draw treasure, or pass. (Right-click a card to discard it.)");
        }
    }

    /// <summary>", or Glacier Ram to make Ram with a Lighter": what else a click does while a card is picked that goes with others.</summary>
    private static string OrFuse(DuelView view, int picked)
    {
        var ways = Fusing.Partners(view, picked).Select(id => (With: view.Hand.First(c => c.Id == id).Spell.Name, Into: Fusing.Into(view, picked, id)!.Name)).Distinct().ToArray();
        return ways.Length == 0 ? "" : ", or " + string.Join(" or ", ways.Select(w => $"{w.With} to make {w.Into}"));
    }

    private static string LowerKind(string kind) => kind.Length > 0 ? char.ToLowerInvariant(kind[0]) + kind[1..] : kind;

    /// <summary>During target choosing, fills the centre preview panel (not the bottom info line) with the attack's base
    /// damage and the charms and wards it would meet: base damage, your blades, their traps, their shields, one line each.</summary>
    private void ShowPreviewFor(DuelView view, CardView card, IReadOnlyList<Seat> choices)
    {
        if (!(card.Spell.IsDamaging || card.Spell.Better is not null) || choices.Count == 0) return;
        var target = _previewSeat is { } s && choices.Contains(s) ? s : choices[0];
        var preview = AttackPreview.For(view, card.Spell, target);
        if (preview is null) return;
        _circle.SetPreview($"Aim at {SeatName(view, target)}", PreviewLines(preview));
    }

    private static IReadOnlyList<string> PreviewLines(AttackPreviewResult preview)
    {
        if (preview.DoesNothing) return preview.Lines;
        var hit = preview.Hits.FirstOrDefault();
        string dmg = hit is null ? "No direct damage"
            : hit.Min == hit.Max ? $"Base damage {hit.Min}" : $"Base damage {hit.Min} to {hit.Max}";
        return new[]
        {
            preview.Removed.Count == 0 ? dmg : $"{dmg}, removes {Labels(preview.Removed)}",
            $"Your blades: {Labels(preview.Blades)}",
            $"Their traps: {Labels(preview.TargetTraps)}",
            $"Their shields: {Labels(preview.TargetShields)}",
        };
    }

    private static string Labels(IReadOnlyList<CombatantEffect> fx) =>
        fx.Count == 0 ? "none" : string.Join(", ", fx.Select(EffectText.Label));

    private Seat? _previewSeat;

    // The toolkit lays out again only when it is told: words, a shown board, a different width.
    private void SayInfo(string text) => PageParts.Say(_info, text);

    private void SetText(ActionButton button, string text)
    {
        if (button.Text == text) return;
        button.Text = text;
        Dirty();
    }

    private void SetShown(Element element, bool shown)
    {
        var now = shown ? Visibility.Visible : Visibility.Collapsed;
        if (element.Visibility == now) return;
        element.Visibility = now;
        Dirty();
    }

    // ---- input ----

    internal bool MinionSpellsShown => _minionCover.Visibility == Visibility.Visible && !_coverIsStats;

    /// <summary>The numbers of a wizard of the own side stand over the duel.</summary>
    internal bool StatsShown => _minionCover.Visibility == Visibility.Visible && _coverIsStats;
    private bool _coverIsStats;

    internal void ShowMinionSpells(MinionKind kind)
    {
        if (MinionSpells.Panel(new[] { kind }, _session?.View.Player.Level ?? WizardLevels.Default) is { } panel) CoverWith(panel, stats: false);
    }

    /// <summary>All numbers of a wizard of the own side, as it came into the duel, over the screen until the next click.</summary>
    internal void ShowStats(WizardView who, Play.Roguelike.RunStats stats)
    {
        var all = new StackPanel { Width = 660 };
        all.Children.Add(PageParts.Label(who.Name, 24, Palette.Paper, bold: true));
        all.Children.Add(PageParts.Label($"{Palette.SchoolName(who.OwnSchoolId ?? who.SchoolId)} wizard, level {stats.Level}", 15, Palette.Paper, bold: false));
        var table = BackpackPopup.StatsPanel(stats);
        table.Margin = new Thickness(0, 10, 0, 0);
        all.Children.Add(table);
        CoverWith(new Border
        {
            Child = all, Background = GlTheme.Felt, BorderBrush = GlTheme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 12, 18, 14),
        }, stats: true);
    }

    private void CoverWith(Element panel, bool stats)
    {
        _coverIsStats = stats;
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.VerticalAlignment = VerticalAlignment.Center;
        var all = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        // Never larger than it is, as small as it takes to fit the height (the WPF Viewbox with DownOnly).
        all.Children.Add(new PartScale(panel, (room, natural) => PartScale.FitDown(new Size(room.Width, Math.Max(200, _height - 120)), natural)));
        all.Children.Add(Centred(PageParts.Label("Click anywhere or press Esc to close.", 15, Palette.Paper, bold: true)));
        _minionCover.Child = all;
        _minionCover.Visibility = Visibility.Visible;
        Dirty();
    }

    internal void CloseCover()
    {
        _minionCover.Visibility = Visibility.Collapsed;
        _minionCover.Child = null;
        Dirty();
        Refocus();
    }

    /// <summary>The keys that are keys of the window: Esc, Enter, Space, Delete (WPF's discard), Pause and Backspace (a second way to discard).</summary>
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (_session is null) { base.OnKeyDown(e); return; }
        if (_minionCover.Visibility == Visibility.Visible && e.Key == Key.Escape) { CloseCover(); e.Handled = true; return; }
        if (e.Key == Key.Pause && _session.CanPause && OwnerHost?.FocusedElement is not TextBox) { TogglePause(); e.Handled = true; return; }   // as WPF: not while typing in a chat
        if (Paused || PicksSpeed)
        {
            // Nothing is chosen while paused or while the speed is voted on; Space goes on.
            if (e.Key == Key.Space) TogglePause();
            e.Handled = true;
            return;
        }
        if (_activeStep is not null && !_anim.IsDone && e.Key == Key.Space) { Skip(); e.Handled = true; return; }
        if (e.Key == Key.Escape && !_session.IsChoosing) { GoToMenu(); e.Handled = true; return; }
        if (!_session.IsChoosing) return;
        if (_versions.IsOpen)
        {
            if (e.Key == Key.Escape) _versions.Close();
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Key.Delete or Key.Backspace when _selectedCard is { } id:
                OnDiscard(id);
                e.Handled = true;
                break;
            case Key.Enter when CastShown && _cast.IsEnabled:
                DoCast();
                e.Handled = true;
                break;
            case Key.Escape:
                // Esc first closes what is open; with nothing open it is the menu, which asks before fleeing (user, 2026-12-05).
                if (_selectedCard is not null) { GlSounds.Play(Sfx.CardBack); ClearSelection(); }
                else GoToMenu();
                e.Handled = true;
                break;
        }
    }

    /// <summary>The keys of letters and digits (the window sends them as typed text): 1 to 7 pick a card, T draws treasure, P passes, L the log, M and N the sound and the music.</summary>
    public override void OnTextInput(TextInputEventArgs e)
    {
        if (_session is null) return;
        char key = char.ToLowerInvariant(e.Char);
        if ((Paused || PicksSpeed) && key is not ('m' or 'n' or 'l')) { e.Handled = true; return; }
        switch (key)
        {
            case 'l': ToggleLog(); e.Handled = true; return;
            case 'm': _sound.OffOrOn(); e.Handled = true; return;
            case 'n': _music.OffOrOn(); e.Handled = true; return;
        }
        if (!_session.IsChoosing) return;
        if (_versions.IsOpen)
        {
            if (key is >= '1' and <= '3' && key - '1' < _versions.Shown.Count) _versions.Pick(_versions.Shown[key - '1']);
            e.Handled = true;
            return;
        }
        switch (key)
        {
            case >= '1' and <= '7':
                PickBySlot(key - '1');
                e.Handled = true;
                break;
            case 't':
                DoTreasure();
                e.Handled = true;
                break;
            case 'p':
                DoPass();
                e.Handled = true;
                break;
        }
    }

    /// <summary>A click on nothing in particular (the felt, the ring where no wizard is): it hurries the step that is being shown.</summary>
    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        Refocus();
        Hurry();
    }

    private void PickBySlot(int slot)
    {
        var hand = _session!.View.Hand;
        if (slot >= 0 && slot < hand.Count) OnCardPicked(hand[slot].Id);
    }

    private void OnCardPicked(int id)
    {
        Hurry();
        if (_session is null || !_session.IsChoosing || _heldPick) return;
        if (_selectedCard is { } enchant && Enchanting.Fits(_session.View, enchant).Contains(id))
        {
            var result = _session.Enchant(enchant, id);
            if (result.Accepted) ClearSelection();
            else SayInfo(result.Reason ?? "That cannot be done.");
            return;
        }
        if (_selectedCard is { } first && Fusing.Versions(_session.View, first, id) is { Count: > 0 } versions)
        {
            if (versions.Count == 1) { Fuse(first, id, null); return; }
            _fusing = (first, id);
            ShowVersions(versions, _session.View.Player.Level);
            return;
        }
        _selectedCard = _selectedCard == id ? null : id;
        GlSounds.Play(_selectedCard is null ? Sfx.CardBack : Sfx.CardPicked);
        _picked.Clear();
        _previewSeat = null;
        RenderInput();
    }

    internal void ShowVersions(IReadOnlyList<Spell> versions, int level) =>
        _versions.Open(versions, versions[0].Name, "Click the version you want to make. It does not use your turn.", level);

    private void Fuse(int a, int b, string? version)
    {
        _versions.Close();
        if (_session is null || !_session.IsChoosing) return;
        var result = _session.Fuse(a, b, version);
        if (result.Accepted) ClearSelection();
        else SayInfo(result.Reason ?? "That cannot be done.");
    }

    private void OnSeatClicked(Seat seat)
    {
        Hurry();
        if (_session is null || !_session.IsChoosing || _heldPick || _selectedCard is not { } id) return;
        var view = _session.View;
        var card = view.Hand.FirstOrDefault(c => c.Id == id);
        if (card is null) return;
        var options = Targeting.For(view, card);
        if (!options.Clickable.Contains(seat)) return;
        if (options.NeedsChoice && PicksSeveral(options))
        {
            bool off = _picked.Remove(seat);
            if (!off) _picked.Add(seat);
            GlSounds.Play(off ? Sfx.CardBack : Sfx.CardPicked);
            RenderInput();
            return;
        }

        OnPicked(_session.Cast(id, options.NeedsChoice ? seat : null), "That cannot be done.");
    }

    /// <summary>A click on a plate: a picked card goes there when it can, else a wizard of the own side shows all its numbers (user, 2026-12-22, playtest: "click a friend's name to see their stats").</summary>
    private void OnPlateClicked(Seat seat)
    {
        bool aims = _session is { IsChoosing: true } s && !_heldPick && _selectedCard is { } id && s.View.Hand.FirstOrDefault(c => c.Id == id) is { } card && Targeting.For(s.View, card).Clickable.Contains(seat);
        if (!aims && _session?.StatsOf(seat) is { } stats) ShowStats(_session.View.Wizards.First(w => w.Seat == seat), stats);
        else OnSeatClicked(seat);
    }

    /// <summary>The Cast button: a card that needs no target, or one on the enemies that were picked for it.</summary>
    private void DoCast()
    {
        Hurry();
        Refocus();
        if (_session is null || _heldPick || _selectedCard is not { } id) return;
        OnPicked(_picked.Count > 0 ? _session.CastOn(id, _picked.ToArray()) : _session.Cast(id, null), "That cannot be done.");
    }

    /// <summary>After a terminal pick (Cast, CastOn, Pass): in multiplayer PvE host-judge it is held for the host's lock (take back only);
    /// single-player PvE commits it at once (U32: no Confirm).</summary>
    private void OnPicked(CommandResult result, string fail)
    {
        if (!result.Accepted) { SayInfo(result.Reason ?? fail); return; }
        ClearSelection();
        if (_session is { CanHoldPick: true }) { _heldPick = true; RenderHeld(); }
    }

    private void RenderHeld()
    {
        if (_session is not { } session) return;
        // U32: only multiplayer PvE (host-judge) holds a pick — for the host's lock. The person may take it back until the side locks; there is no
        // Confirm (the host, not this screen, locks the side in). Single-player never reaches here (its pick commits at once).
        ApplyHeldChrome(session.View);
    }

    /// <summary>The hold is over (taken back, locked by the host or the turn passed): the Take back board goes.</summary>
    private void ClearHeld()
    {
        _heldPick = false;
        SetShown(_takeBack, false);
    }

    private void DoTakeBack()
    {
        Refocus();
        if (_session is null || !_heldPick) return;
        var result = _session.TakeBack();
        if (!result.Accepted) { SayInfo(result.Reason ?? "That cannot be done."); return; }
        ClearHeld();
        RenderInput();
    }

    private void OnDiscard(int id)
    {
        Hurry();
        if (_session is null || !_session.IsChoosing || _heldPick) return;
        var result = _session.Discard(id);
        if (_selectedCard == id) { _selectedCard = null; _picked.Clear(); }
        if (!result.Accepted) SayInfo(result.Reason ?? "That card cannot be discarded now.");
        RenderInput();
    }

    private void DoTreasure()
    {
        Hurry();
        Refocus();
        if (_session is null || !_session.IsChoosing || _heldPick) return;
        var result = _session.DrawTreasure();
        if (!result.Accepted) SayInfo(result.Reason ?? "No treasure to draw.");
        RenderInput();
    }

    private void DoPipSchool(string school)
    {
        Refocus();
        if (_session is null || !_session.IsChoosing) return;
        var result = _session.ChoosePipSchool(school);
        if (!result.Accepted) SayInfo(result.Reason ?? "That cannot be done now.");
    }

    /// <summary>The time to choose: it runs while the person here chooses, and at 0 they pass (user, 2026-12-05, item 13).</summary>
    private void TickClock(DuelSession session, DateTime now)
    {
        bool choosing = session.TurnSeconds > 0 && _inputShown && session.IsChoosing;
        bool running = choosing && !_heldPick;
        if (!running)
        {
            if (!choosing) { _choosingSince = null; _beeped = 0; }   // a held pick keeps both: the clock stands where it was (Pump moves _choosingSince on)
            ShowClock(session.IsChoosing ? "Your turn" : "", 0, 0);
            return;
        }
        _choosingSince ??= now;
        double left = session.TurnSeconds - (now - _choosingSince.Value).TotalSeconds;
        ClockLeft = Math.Max(0, (int)Math.Ceiling(left));
        ShowClock("Your turn", ClockLeft, session.TurnSeconds);
        // While the clock is red, a light beep for each second (user, 2026-12-05 night: "like the w101 timer").
        if (ClockLeft is > 0 and <= TurnClock.HurryFrom && ClockLeft != _beeped)
        {
            _beeped = ClockLeft;
            GlSounds.Play(Sfx.ClockBeep, 0.9);
        }
        if (left > 0) return;
        _choosingSince = null;
        _versions.Close();
        DoPass();
        // Time is up: the auto-pass is final. Single-player commits it at once (U32: no Confirm); multiplayer leaves the tentative pass in for the host to lock.
        if (!session.IsChoosing) SayInfo("Time is up. You passed.");
    }

    /// <summary>What the Fast PvP surge said last, and the Fast PvP line of the top bar.</summary>
    internal (string Surge, string Line) FastShown => (_surge.Words, _fastText.Text);

    /// <summary>For a picture: the surge as it stands at its fullest.</summary>
    internal void HoldSurge(int percent)
    {
        _surge.Show(percent);
        _surge.Hold();
    }

    /// <summary>Whole seconds left on the clock while the person here chooses.</summary>
    internal int ClockLeft { get; private set; }

    private void DoPass()
    {
        Hurry();
        Refocus();
        if (_session is null || !_session.IsChoosing) return;
        OnPicked(_session.Pass(), "You cannot pass now.");
    }

    /// <summary>What the Flee question says when this duel is a fight of a roguelike run (a flee there keeps your wounds and counts as no loss); null = the plain words.</summary>
    internal string? FleeWords { get; set; }

    private void DoFlee()
    {
        Refocus();
        if (_session is null) return;
        Sketch.Ask(Over, "Flee", FleeWords ?? "Flee the duel? This counts as a loss.", "Flee", "Stay", answered: yes =>
        {
            if (yes) _session?.Flee();
            Refocus();
        });
    }

    private void ClearSelection()
    {
        Refocus();
        _selectedCard = null;
        _picked.Clear();
        _previewSeat = null;
        if (_session?.IsChoosing ?? false) RenderInput();
    }

    private void ToggleLog()
    {
        _logUserToggled = true;   // once the player decides, stop auto-hiding on resize
        ApplyLogShown(!_logShown);
    }

    private void ApplyLogShown(bool shown)
    {
        _logShown = shown;
        _log.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        _logColumn.Width = new GridLength(shown ? LogWidth : 0);
        _log.Shown(shown);
        ShowLogToggle();
        Dirty();
    }

    private void ShowLogToggle() =>
        SetText(_logToggle, _logShown ? "Hide log" : _log.Unread > 0 ? $"Show log, {_log.Unread} new" : "Show log");

    /// <summary>An online duel: the team and lobby chats beside the log (user, 2026-12-05). Null for none. Chat is not in this version yet: the log takes it and shows nothing of it.</summary>
    public void ShowChat(Lobby? lobby)
    {
        _log.AttachChat(lobby);
        _log.Shown(_logShown);
        _log.UnreadChanged -= ShowLogToggle;
        _log.UnreadChanged += ShowLogToggle;
        ShowLogToggle();
    }

    /// <summary>Takes the chat lines that came; the window calls it often.</summary>
    public void SyncChat() => _log.SyncChat();

    internal LogPanel Log => _log;

    private void SetSpeed(PlaySpeed speed)
    {
        _speed = speed;
        _anim.Speed = speed;
        UpdateSpeedButtons();
        SpeedChanged?.Invoke(speed);
    }

    /// <summary>Item 9a: the person picked a speed. In a duel with other people it is a proposal they must agree to (the router sends it to the lobby and a
    /// waiting banner shows); otherwise it changes at once as before.</summary>
    internal void PickSpeed(PlaySpeed speed)
    {
        if (PicksSpeed) { _speedChoice.Pick(speed); return; }       // the buttons at the top count as a pick, too
        if (speed == _speed) return;
        if (_session is { OthersHere: true }) { ShowSpeedWait(speed); SpeedWanted?.Invoke(speed); }
        else SetSpeed(speed);
    }

    /// <summary>True while everybody in the duel picks one speed: nothing goes on and nothing can be chosen.</summary>
    internal bool PicksSpeed => _speedChoice.Shown;
    internal SpeedChoice SpeedChoice => _speedChoice;
    internal PlaySpeed SpeedIs => _speed;

    /// <summary>The players show the duel at different speeds: it stands still until one is picked for all (<see cref="SettleSpeed"/>).</summary>
    public void AskSpeeds(IReadOnlyList<SpeedOf> people, int seconds)
    {
        SetShown(_speedPrompt, false);
        if (!PicksSpeed) GlSounds.EndCast();
        _speedChoice.Show(people, seconds);
    }

    private ISpeedVotes? _votesLater;       // a duel that began alone: told as soon as somebody joins it

    /// <summary>In a duel with others: tells them the speed here, and from now on takes the votes there. After <see cref="Begin"/>.</summary>
    public void VoteWith(ISpeedVotes? votes)
    {
        _votesLater = votes is not null && _session is { OthersHere: false, IsWatching: false } ? votes : null;        // somebody may still join
        if (votes is null || _session is not { OthersHere: true }) return;
        SpeedWanted += votes.ProposeSpeed;
        SpeedAnswered += votes.VoteSpeed;
        _speedChoice.Picked += votes.PickSpeed;
        votes.ShowsAt(_speed);
    }

    /// <summary>What the lobby or the world says about the speed of the duel here. False: it is about something else.</summary>
    public bool HearSpeed(LobbyEvent said)
    {
        switch (said)
        {
            case LobbyEvent.SpeedProposed p: AskSpeed(p.From, p.Speed); return true;
            case LobbyEvent.SpeedSettled s: SettleSpeed(s.Applied); return true;
            case LobbyEvent.SpeedsDiffer d: AskSpeeds(d.People, d.Seconds); return true;
            default: return false;
        }
    }

    /// <summary>Item 9a: another person of this duel wants a speed; show the Yes / No prompt.</summary>
    public void AskSpeed(string from, PlaySpeed speed)
    {
        PageParts.Say(_speedPromptText, $"{from} wants {speed} speed. Agree?");
        SetShown(_speedYes, true);
        SetShown(_speedNo, true);
        SetShown(_speedPrompt, true);
    }

    /// <summary>Item 9a: this person proposed a speed; show that the others are asked (no Yes / No here).</summary>
    private void ShowSpeedWait(PlaySpeed speed)
    {
        PageParts.Say(_speedPromptText, $"Waiting for the others to agree to {speed} speed…");
        SetShown(_speedYes, false);
        SetShown(_speedNo, false);
        SetShown(_speedPrompt, true);
    }

    /// <summary>Item 9a: the vote is settled. A set speed is applied for everybody; null keeps the old speed. The prompt goes either way.</summary>
    public void SettleSpeed(PlaySpeed? applied)
    {
        SetShown(_speedPrompt, false);
        _speedChoice.Close();
        if (applied is { } s) SetSpeed(s);
    }

    private void DoSpeedAnswer(bool yes)
    {
        SetShown(_speedPrompt, false);
        SpeedAnswered?.Invoke(yes);
        Refocus();
    }

    internal bool SpeedPromptShown => _speedPrompt.Visibility == Visibility.Visible;
    internal bool SpeedYesShown => _speedYes.Visibility == Visibility.Visible;
    internal string SpeedPromptText => _speedPromptText.Text;
    internal ActionButton SpeedYesButton => _speedYes;
    internal ActionButton SpeedNoButton => _speedNo;
    internal CombatButton TakeBackButton => _takeBack;
    internal bool TakeBackShown => _takeBack.Visibility == Visibility.Visible;
    internal bool HeldPick => _heldPick;
    internal bool CatchingUp => _catchUp;

    private void UpdateSpeedButtons()
    {
        foreach (var (sp, b) in _speedButtons)
        {
            b.Picked = sp == _speed;
        }
    }
}
