using ArcanaDuel.Art;
using ArcanaDuel.Art.Look;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Sound;
using ArcanaDuel.Core;
using ArcanaDuel.Play;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Play.Net;

namespace ArcanaDuel.App.Ui;

/// <summary>The duel: the circle, the log, the hand and the action buttons, driven by a <see cref="DuelSession"/>. Steps
/// are pulled one at a time, animated at the chosen pace, then finished; commands are posted on clicks and keys; input is
/// gated on the player's own turn. Nothing here decides a rule — it all comes from Play.</summary>
internal sealed class DuelScreen : Grid
{
    private readonly CircleView _circle = new();
    private readonly LogPanel _log = new();
    private readonly HandBar _hand;
    private readonly HealthBall _ball = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(BallLeft, 0, 0, 0) };
    private const double BallLeft = 14, BallGap = 10;
    private readonly StepAnimator _anim = new();
    private readonly FrameClock _timer = new();

    private readonly TextBlock _roundText = Theme.Label("", NewLook.On ? 22 : 16, Theme.Heading, Palette.Paper, bold: true);
    private readonly TextBlock _turnText = Theme.Label("", 15, Theme.Heading, Palette.Gold, bold: true);
    private readonly TurnClock _turnClock = new() { Margin = new Thickness(0, 2, 0, 0) };
    private readonly FastSurge _surge = new();
    private readonly TextBlock _fastText = Theme.Label("", 14, Theme.Body, Sketch.Heading, bold: true).With(t => t.Margin = new Thickness(22, 1, 0, 0));
    private int _beeped;                   // the second of the red clock that has beeped
    private int _joinsHeard;
    private DateTime? _choosingSince;      // when the person here began to choose, for the clock
    private readonly TextBlock _globalText = Theme.Label("", 14, Theme.Body, Palette.Paper, bold: true).With(t => t.Margin = new Thickness(22, 1, 0, 0));
    private readonly TextBlock _orderText = Theme.Label("", 13, Theme.Body, "#cfe0d8");
    private readonly TextBlock _info = Theme.Label("", 14, Theme.Body, Palette.Paper, bold: true);
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    private readonly CombatButton _treasure = new("Draw");
    private readonly PipSchoolPicker _pipSchool = new();
    private readonly DockPanel _infoRow = new() { LastChildFill = true, Margin = new Thickness(18, 6, 18, 2) };
    private readonly VersionChoice _versions = new();
    private (int A, int B)? _fusing;       // the two cards whose versions are shown
    private readonly CombatButton _pass = new("Pass");
    private readonly CombatButton _cast = new("Cast", 38);
    private readonly CombatButton _cancel = new("Cancel", 38);
    private readonly CombatButton _takeBack = new("Take back", 38);
    private bool _heldPick;             // item 12 / U32: a pick is held only for the host's lock (multiplayer PvE host-judge); single-player never holds
    private int _refusedSeen;           // item 12: take-backs the host has refused and the screen has already reported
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
    private readonly Border _minionCover = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xa0, 0x08, 0x14, 0x12)), Visibility = Visibility.Collapsed, Cursor = Cursors.Hand,
    };
    private readonly Border _pauseCover = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0x90, 0x08, 0x14, 0x12)), Visibility = Visibility.Collapsed, Cursor = Cursors.Hand,
    };
    /// <summary>Item 9a: a small banner at the top of the arena for a speed vote in a duel with other people. Unlike the pause cover it does not
    /// cover the duel — the duel plays on while the vote runs.</summary>
    private readonly Border _speedPrompt = new()
    {
        Background = new SolidColorBrush(Color.FromArgb(0xe6, 0x10, 0x20, 0x1c)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0xff, 0x7f, 0xc8, 0xb0)), BorderThickness = new Thickness(1.5),
        CornerRadius = new CornerRadius(8), Padding = new Thickness(20, 12, 20, 12),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 16, 0, 0), Visibility = Visibility.Collapsed,
    };
    private readonly TextBlock _speedPromptText = Theme.Label("", 16, Theme.Body, Palette.Paper, bold: true).With(t => t.HorizontalAlignment = HorizontalAlignment.Center);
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

    private bool Choosing => _session?.IsChoosing ?? _shotChoosing;

    /// <summary>True while the duel is paused: no step goes on, the time to choose stands still and nothing can be chosen.</summary>
    internal bool Paused { get; private set; }

    /// <summary>Pauses or goes on; only in a duel that can be paused.</summary>
    internal void TogglePause()
    {
        if (_session is not { CanPause: true } || (!Paused && _timer is { IsEnabled: false })) return;
        Paused = !Paused;
        _pause.Content = Paused ? "Go on" : "Pause";
        _pauseCover.Visibility = Paused ? Visibility.Visible : Visibility.Collapsed;
        if (Paused) Sounds.EndCast();
        Focus();
    }

    public event Action<DuelStep.DuelOver>? Ended;
    public event Action<Exception>? Failed;
    public event Action<PlaySpeed>? SpeedChanged;
    /// <summary>Item 9a: the person here proposed a new speed in a duel with other people; the window sends it to the lobby to vote on.</summary>
    public event Action<PlaySpeed>? SpeedWanted;
    /// <summary>Item 9a: the person here answered another person's speed proposal (Yes or No).</summary>
    public event Action<bool>? SpeedAnswered;
    /// <summary>Every step once, as its turn to be shown comes.</summary>
    public event Action<DuelStep>? StepBegun;

    public DuelScreen()
    {
        _hand = new HandBar(_pass, _treasure, _flee);
        Background = Theme.Felt;
        Build();
        _timer.Tick += Pump;
        Focusable = true;
        PreviewKeyDown += OnKey;
        PreviewMouseLeftButtonDown += OnAnyClick;
        SizeChanged += (_, _) => OnResize();
    }

    /// <summary>Keeps the layout honest at small sizes: hide the log by default under a narrow window (the user can still
    /// show it), and scale the hand down so it never takes more than about a third of the window height.</summary>
    private void OnResize()
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;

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

        // The hand (a Viewbox of up to seven cards) at full width is ~264 px tall; shrink it as one if that exceeds the budget.
        _hand.LayoutTransform = null;
        _hand.Margin = new Thickness(0);
        _hand.Measure(new Size(Math.Max(1, w - taken - 14), double.PositiveInfinity));
        double natural = _hand.DesiredSize.Height;
        double budget = h * 0.32;
        double scale = natural > budget && natural > 1 ? Math.Clamp(budget / natural, 0.4, 1.0) : 1.0;
        _hand.LayoutTransform = scale < 1.0 ? new ScaleTransform(scale, scale) : null;
        bool middle = (w - _hand.DesiredSize.Width * scale) / 2 >= taken;
        _hand.Margin = new Thickness(middle ? 14 : taken, 0, 14, 0);
    }

    /// <summary>The place this duel is in. Only a picture: the duel does not know it.</summary>
    internal Place? Place { get; private set; }

    /// <summary>Goes to a place (new look only).</summary>
    internal void StandIn(Place place)
    {
        if (!NewLook.On) return;
        Place = place;
        Background = LookPage.Picture(place);
        _circle.StandIn(place);
    }

    public void Begin(DuelSession session, PlaySpeed speed)
    {
        _session = session;
        StandIn(Places.For(session.Seed));
        _heldPick = false;
        _refusedSeen = 0;
        _catchUp = session.IsReturn;        // back in a fight that went on: straight to where it is now
        _previewsShown = "";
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
        _pause.Content = "Pause";
        _pauseCover.Visibility = Visibility.Collapsed;
        _pause.Visibility = session.CanPause ? Visibility.Visible : Visibility.Collapsed;
        RenderState(session.View, Array.Empty<Seat>());
        OnResize();         // only now there are cards to make room for
        Doodles.Ask(session.SpellsInDuel);
        _lastTick = DateTime.UtcNow;
        _timer.Start();
        Focus();
    }

    public void Stop() => _timer.Stop();

    private string? _watching;
    private string? _awayShown;             // the fight waits for somebody whose line was lost
    private bool _catchUp;                  // item 9: fast-forward the backlog to the live edge once, at watch start
    internal bool CatchingUp => _catchUp;
    private ActionButton? _stopWatching;

    /// <summary>A duel of others, only to watch (user, 2026-12-05, item 12): no hand, no buttons but one to stop watching.</summary>
    public void Watch(DuelSession session, PlaySpeed speed, string title, Action stop)
    {
        _watching = $"You are watching {title}.";
        Begin(session, speed);
        _catchUp = true;        // a spectator joins at the newest point: the backlog is fast-forwarded (item 9)
        _hand.Visibility = Visibility.Collapsed;
        _ball.Visibility = Visibility.Collapsed;
        _info.Visibility = Visibility.Collapsed;    // it speaks to the person who plays; hidden it would still take room: beside a long sentence one letter to a line, as high as the ring
        _cast.Visibility = _cancel.Visibility = _pipSchool.Visibility = Visibility.Collapsed;       // the choices of the person who plays, too
        if (_stopWatching is null)
        {
            var words = PageParts.Text(_watching, 17, Palette.Paper, bold: true);
            words.VerticalAlignment = VerticalAlignment.Center;
            words.TextAlignment = TextAlignment.Right;
            words.TextWrapping = TextWrapping.NoWrap;
            words.TextTrimming = TextTrimming.CharacterEllipsis;
            words.ToolTip = _watching;
            words.Margin = new Thickness(0, 0, 16, 0);
            _infoRow.Children.Add(words);       // the last one of the row: it has what the button leaves
            _stopWatching = new ActionButton("Stop watching", primary: true);
            AutomationProperties.SetAutomationId(_stopWatching, "StopWatching");
            _buttons.Children.Add(_stopWatching);
            _stopWatching.Click += (_, _) => stop();
        }
    }

    internal bool IsWatching => _watching is not null;

    /// <summary>Gives up a duel that is still going on, without showing the rest of it. Every step that was left still goes to
    /// <see cref="StepBegun"/>, the end of the duel last. When the end is not there in time (a computer wizard still thinks), the screen goes on and shows it when it comes.</summary>
    public void FleeNow()
    {
        _timer.Stop();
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
        _timer.Start();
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
        OnResize();

        if (log is not null) { _log.Clear(); _log.Append(log); }

        _treasure.SetReason(yourTurn ? WhyNot.DrawTreasure(view, true) : WhyNot.NotYourTurn);
        _pass.SetReason(yourTurn ? WhyNot.Pass(view, true) : WhyNot.NotYourTurn);
        _flee.SetReason(null);

        if (selected is { } id && view.Hand.FirstOrDefault(c => c.Id == id) is { } card)
        {
            var options = Targeting.For(view, card);
            _cast.Visibility = (options.NeedsChoice && !PicksSeveral(options)) || card.Spell.IsEnchant ? Visibility.Collapsed : Visibility.Visible;
            _cancel.Visibility = Visibility.Visible;
            if (PicksSeveral(options)) RenderPicked(view, card, "");
            else ShowPreviewFor(view, card, options.Choices);
        }
        else
        {
            _cast.Visibility = Visibility.Collapsed;
            _cancel.Visibility = Visibility.Collapsed;
        }

        _info.Text = info ?? "Your turn. Pick a card, draw treasure, or pass.";

        if (held)   // item 12 / U32: a pick held for the host's lock (multiplayer host-judge). Take back only — the host, not this screen, locks the side in.
            ApplyHeldChrome(view);
    }

    /// <summary>The held-pick chrome (item 12 / U32), shared by the live hold and <c>--shot</c>: multiplayer host-judge shows Take back only and
    /// NO Confirm — the host, not this screen, locks the side in. Single-player never holds (its pick commits at once), so there is no Confirm.</summary>
    private void ApplyHeldChrome(DuelView view)
    {
        _cast.Visibility = Visibility.Collapsed;
        _cancel.Visibility = Visibility.Collapsed;
        _takeBack.Visibility = Visibility.Visible;
        _takeBack.SetReason(null);
        const string wait = "Your pick is in — take it back to choose again.";
        _pass.SetReason(wait);
        _treasure.SetReason(wait);
        var plan = view.Plans.FirstOrDefault(p => p.Seat == view.Player.Seat);
        string verb = plan is { } p ? $"You will cast {p.Spell.Name}." : "You will pass.";
        _info.Text = $"{verb} Waiting for your team — take it back to choose again.";
    }

    // ---- layout ----

    private void Build()
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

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
            b.Click += (_, _) => PickSpeed(captured);
            _speedButtons[sp] = b;
        }
        _flee.Click += (_, _) => DoFlee();

        var speedRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        speedRow.Children.Add(Theme.Label(NewLook.On ? "" : "Speed:", 13, Theme.Body, "#cfe0d8").With(t => t.Margin = new Thickness(0, 0, 8, 0)).With(t => t.VerticalAlignment = VerticalAlignment.Center));
        foreach (var b in _speedButtons.Values) speedRow.Children.Add(b);
        speedRow.Children.Add(new TextBlock { Width = 10 });
        _logToggle.Click += (_, _) => ToggleLog();
        AutomationProperties.SetAutomationId(_logToggle, "LogToggle");
        _pause.Click += (_, _) => TogglePause();
        AutomationProperties.SetAutomationId(_pause, "Pause");
        speedRow.Children.Add(_pause);
        speedRow.Children.Add(_logToggle);
        var settings = new ActionButton("Settings") { ToolTip = "Sound, music, speed and the Sandbox options. F1 does the same. A duel you play alone waits." };
        settings.Click += (_, _) => PageParts.OpenSettings(settings);
        AutomationProperties.SetAutomationId(settings, "Settings");
        speedRow.Children.Add(settings);
        var menu = new ActionButton("Menu") { ToolTip = "Back to the main screen. You are asked first: it is fleeing the duel." };
        menu.Click += (_, _) => PageParts.GoToMenu(menu);
        AutomationProperties.SetAutomationId(menu, "Menu");
        speedRow.Children.Add(menu);

        // A two-column grid, not a dock panel: the controls on the right keep their full width (so none of them is cut off at
        // 1280) and the round/turn/order block on the left takes the rest and wraps, so the order line can never run into
        // "Speed:".
        // The sheet of the new look is taller than the bare words: it stands closer to the edge, so the circle keeps its height and the wizards of 8 against 8 their size.
        var topBar = new Grid { Margin = NewLook.On ? new Thickness(18, 4, 18, 2) : new Thickness(18, 12, 18, 8) };
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        speedRow.Margin = new Thickness(12, 0, 0, 0);
        var said = LookPage.OnSheet(topLeft, PaperLook.Paper, new Thickness(14, 2, 16, 4));
        SetColumn(said, 0);
        SetColumn(speedRow, 1);
        topBar.Children.Add(said);
        topBar.Children.Add(speedRow);
        SetRow(topBar, 0);
        Children.Add(topBar);

        // Centre: circle + log.
        var centre = new Grid { Margin = new Thickness(14, 0, 14, 0) };
        centre.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        centre.ColumnDefinitions.Add(_logColumn);
        SetColumn(_circle, 0);
        SetColumn(_log, 1);
        _log.Margin = new Thickness(12, 0, 0, 0);
        centre.Children.Add(_circle);
        centre.Children.Add(_log);
        SetColumn(_turnClock, 0);
        centre.Children.Add(_turnClock);
        SetColumn(_surge, 0);
        centre.Children.Add(_surge);
        SetRow(centre, 1);
        Children.Add(centre);

        _circle.SeatClicked += OnSeatClicked;
        _circle.PlateClicked += OnPlateClicked;
        _circle.HasStats = seat => _session?.StatsOf(seat) is not null;
        _circle.MinionSpellsWanted += ShowMinionSpells;

        // Bottom: info + hand + buttons.
        _hand.Margin = new Thickness(14, 0, 14, 0);
        _hand.Picked += OnCardPicked;
        _hand.DiscardRequested += OnDiscard;
        _treasure.Click += (_, _) => DoTreasure();
        _pass.Click += (_, _) => DoPass();
        _pipSchool.Chosen += DoPipSchool;
        _cast.Click += (_, _) => DoCast();
        _cancel.Click += (_, _) => ClearSelection();
        _takeBack.Click += (_, _) => DoTakeBack();

        _buttons.Children.Add(_cast);
        _buttons.Children.Add(_cancel);
        _buttons.Children.Add(_takeBack);
        _buttons.Children.Add(_pipSchool);
        _takeBack.Visibility = Visibility.Collapsed;

        DockPanel.SetDock(_buttons, Dock.Right);
        _info.VerticalAlignment = VerticalAlignment.Center;
        _infoRow.Children.Add(_buttons);
        _infoRow.Children.Add(LookPage.OnSheet(_info, "#ffd768", new Thickness(16, 5, 18, 6)));

        var bottom = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        bottom.Children.Add(_infoRow);
        var handRow = new Grid();
        handRow.Children.Add(_hand);
        handRow.Children.Add(_ball);
        bottom.Children.Add(handRow);
        SetRow(bottom, 2);
        Children.Add(bottom);

        // Over the ring and the hand while paused: nothing can be clicked there, a click goes on.
        var paused = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        paused.Children.Add(new LetteredText { Text = "Paused", FontSize = 54, HorizontalAlignment = HorizontalAlignment.Center });
        paused.Children.Add(Theme.Label("Click here, press Space or Go on to play on.", 18, Theme.Body, Palette.Paper, bold: true)
            .With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); }));
        _pauseCover.Child = paused;
        _pauseCover.MouseLeftButtonDown += (_, e) => { if (Paused) TogglePause(); e.Handled = true; };
        SetRow(_pauseCover, 1);
        SetRowSpan(_pauseCover, 2);
        Children.Add(_pauseCover);

        _minionCover.MouseLeftButtonDown += (_, e) => { CloseCover(); e.Handled = true; };
        SetRowSpan(_minionCover, 3);
        Children.Add(_minionCover);

        // Item 9a: the speed-vote banner, above the ring (a vote does not cover or pause the duel).
        var speedBox = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        speedBox.Children.Add(_speedPromptText);
        var speedAnswer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0) };
        _speedYes.Click += (_, _) => DoSpeedAnswer(true);
        _speedNo.Click += (_, _) => DoSpeedAnswer(false);
        _speedNo.Margin = new Thickness(10, 0, 0, 0);
        AutomationProperties.SetAutomationId(_speedYes, "SpeedYes");
        AutomationProperties.SetAutomationId(_speedNo, "SpeedNo");
        speedAnswer.Children.Add(_speedYes);
        speedAnswer.Children.Add(_speedNo);
        speedBox.Children.Add(speedAnswer);
        _speedPrompt.Child = speedBox;
        SetRow(_speedPrompt, 1);
        Children.Add(_speedPrompt);
        SetRow(_speedChoice, 1);
        SetRowSpan(_speedChoice, 2);
        Children.Add(_speedChoice);

        _versions.Picked += s => { if (_fusing is { } two) Fuse(two.A, two.B, s.Id); };
        SetRowSpan(_versions, 3);
        Children.Add(_versions);
    }

    // ---- the pump ----

    private void Pump()
    {
        var session = _session;
        if (session is null) return;

        var now = DateTime.UtcNow;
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

        if (session.Error is { } err) { _timer.Stop(); Failed?.Invoke(err); return; }
        // A held pick (multiplayer host-judge) stops the time to choose like Pause: the time spent held does not count, so a take-back goes on from what was left.
        if (_heldPick && _choosingSince is { } heldSince) _choosingSince = heldSince.AddMilliseconds(dt);
        TickClock(session, now);

        // item 12 (multiplayer host-judge): the host's lock resolves the held pick with no local confirm, so the hold ends in the session
        // (HasHeldPick goes false) while this screen is still animating the resolution. Clear the held chrome the moment the session lets go,
        // not from the choosing backstop below (which the step animation skips past until round 2 is already choosing again).
        if (_heldPick && !session.HasHeldPick)
        {
            _heldPick = false;
            _takeBack.Visibility = Visibility.Collapsed;
        }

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
        else if (!choosing && _inputShown)
        {
            _inputShown = false; _selectedCard = null; _versions.Close();
            if (_heldPick) { _heldPick = false; _takeBack.Visibility = Visibility.Collapsed; }
            RenderWaiting();
        }

        if (choosing && _inputShown) RefreshPreviews(session);

        if (session.WaitingFor != _waitingFor)      // somebody at another computer begins or has finished choosing
        {
            _waitingFor = session.WaitingFor;
            if (!choosing) { RenderState(session.View, Array.Empty<Seat>()); RenderWaiting(); }
        }

        // item 12: a take-back that lost the race to the host's lock was refused — tell the person their original pick stands.
        if (session.TakeBacksRefused != _refusedSeen)
        {
            _refusedSeen = session.TakeBacksRefused;
            _info.Text = "Too late — your side was already locked in. Your pick stands.";
        }
    }

    /// <summary>Item 12a(a): a teammate at another computer picks while the person here is still choosing. The ring is drawn again only when what
    /// the previews say changes (the hand and the buttons stay as they are), as in the Linux game.</summary>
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

    /// <summary>Item 9: when a spectator joins, finish the backlog with no animation until the duel reaches its live edge — the engine
    /// is blocked waiting for a choice (<see cref="DuelSession.WaitingFor"/>) or has stopped. It stays running while it resolves the
    /// backlog (steps arrive on another thread, so a drained queue mid-backlog is not the edge): the catch-up spans pump ticks until the
    /// edge, then is cleared for good, so later live rounds animate normally.</summary>
    private void CatchUp(DuelSession session)
    {
        while (true)
        {
            if (_activeStep is { } active)
            {
                if (active is DuelStep.Cast cast && !_landed) Land(cast);
                FinishActive();                                   // fires Ended for a DuelOver and stops the timer
                if (active is DuelStep.DuelOver) { _catchUp = false; return; }
                continue;
            }
            if (session.TryTake() is not { } step)
            {
                // No step right now. The live edge is when the engine is waiting for a choice, or has stopped. Otherwise it is still
                // resolving the backlog on its thread: leave the catch-up on and drain more on the next tick.
                if (!session.IsRunning || session.IsLive) _catchUp = false;
                return;
            }
            BeginStep(step);                                      // may auto-finish an opening step; the loop top handles the rest
        }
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
        if ((!opening || step is DuelStep.DuelStarted) && !_catchUp) Sounds.Play(DuelSounds.AtStart(step, _speed));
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
        if (!_catchUp) Sounds.Play(DuelSounds.AtContact(step, _speed));
        ShowRing(step.After, Array.Empty<Seat>());
    }

    private void Skip()
    {
        _anim.Skip();
        if (_activeStep is DuelStep.Cast && !_landed) Sounds.EndCast();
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

        if (step is DuelStep.DuelOver over) { _timer.Stop(); Ended?.Invoke(over); return; }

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
        _circle.AtOnce = _session is null || _speed == PlaySpeed.Instant;
        _ball.Show(view.Player, _circle.AtOnce);
        var previews = Choosing && _session is { } ses ? ses.LivePreviews : null;   // item 12a(a): teammates' picks that arrived while the person here chooses
        _previewsShown = PreviewKey(previews);
        _circle.Show(view, _sideSize, targetable, Choosing ? view.Player.Seat : _waitingFor ?? view.Acting, _picked, previews);
        // OURS: a wide circle has a row of plates at the top, so the clock stands on the middle of the floor instead. In the boss fight (eight
        // along the back, four along the front) it stands in the free corner above the health ball, the dial over the words (user, 2026-12-06).
        bool corner = CircleLayout.IsWide(_sideSize) && CircleLayout.TeamSize(view, 0) <= 4;
        _turnClock.Stacked = corner;
        _turnClock.HorizontalAlignment = corner ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        _turnClock.VerticalAlignment = corner ? VerticalAlignment.Bottom : CircleLayout.IsWide(_sideSize) ? VerticalAlignment.Center : VerticalAlignment.Top;
        _turnClock.Margin = corner ? new Thickness(6, 0, 0, 4) : new Thickness(0, 2, 0, 0);
    }

    private void UpdateTopBar(DuelView view)
    {
        _roundText.Text = $"Round {Math.Max(1, view.Round)}";
        string whose = Choosing ? "Your turn"
            : _waitingFor is { } person ? $"{SeatName(view, person)} is choosing"
            : view.Acting is { } a ? (a.Team == 0 && a == view.Player.Seat ? "Your turn"
                : $"{SeatName(view, a)}'s turn") : "...";
        _turnText.Text = _awayShown ?? (Choosing ? "" : whose);       // the big words over the duel say it then
        if (_session is null) _turnClock.Show(Choosing ? "Your turn" : "", Choosing ? 23 : 0, Choosing ? 30 : 0);     // a picture shows the clock as it looks
        _globalText.Text = view.Global is { } g
            ? $"For everyone: {string.Join(", ", ModifierText.Phrases(g.Effects.Concat(g.CasterEffects).OfType<GlobalEffect>().SelectMany(e => e.Modifiers).ToArray()))}"
            : "";
        _globalText.ToolTip = view.Global is { } named ? $"{named.Name}. It lasts until another global spell takes its place." : null;
        _fastText.Text = view.FastPvP ? $"Fast PvP: damage +{Math.Round(view.FastBoost * 100)}%, pierce +{Math.Round(DuelState.FastPierce * 100)}%" : "";
        _fastText.ToolTip = view.FastPvP ? "Damage grows by 10% each round, up to 200%. Every attack has 20% more pierce. The cards show it." : null;

        string first = view.StartingTeam == 0 ? "Your side goes first" : "The other side goes first";
        // Short (first-name) order so the line stays compact and never collides with the speed controls.
        var names = view.TurnOrder.Where(s => view.Wizards.Any(w => w.Seat == s)).Select(s => ShortName(view, s));
        var (shown, full) = DisplayModels.OrderLine(first, names.ToArray());
        _orderText.Text = shown;
        _orderText.ToolTip = shown == full ? null : full;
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
        _cast.Visibility = Visibility.Visible;
        _cast.Text = _picked.Count == 0 ? "Cast" : $"Cast on {_picked.Count}";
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
        _cast.Visibility = Visibility.Collapsed;
        _cancel.Visibility = Visibility.Collapsed;
        _treasure.SetReason(WhyNot.DrawTreasure(session.View, false));
        _pass.SetReason(WhyNot.Pass(session.View, false));
        _info.Text = _waitingFor is { } person ? $"Waiting for {SeatName(session.View, person)} to choose." : WaitingText;
    }

    internal const string WaitingText = "Spells are being cast. Click or press Space to skip ahead.";
    internal string InfoText => _info.Text;

    /// <summary>The big words over the duel ("Your turn" while the person here chooses) and the seconds on its dial (0 = no dial).</summary>
    internal (string Words, int Seconds) TurnClockShown => (_turnClock.Visibility == Visibility.Visible ? _turnClock.Words : "", _turnClock.SecondsLeft);
    internal HealthBall Ball => _ball;
    internal CircleView Circle => _circle;

    internal HandBar Hand => _hand;
    internal bool CastShown => _cast.Visibility == Visibility.Visible;
    internal bool CancelShown => _cancel.Visibility == Visibility.Visible;
    internal bool TakeBackShown => _takeBack.Visibility == Visibility.Visible;
    internal bool HeldPick => _heldPick;
    // Test shims that run the real input handlers (item 12 take-back UI).
    internal void TestSelect(int cardId) { _selectedCard = cardId; _picked.Clear(); RenderInput(); }
    internal void TestClickSeat(Seat seat) => OnSeatClicked(seat);
    internal void TestPass() => DoPass();
    internal void TestTakeBack() => DoTakeBack();
    internal void TestPickSpeed(PlaySpeed speed) => PickSpeed(speed);
    internal void TestSpeedYes() => DoSpeedAnswer(true);
    internal void TestSpeedNo() => DoSpeedAnswer(false);
    internal void TestStep(DuelStep step) => ApplyVisuals(step);
    internal bool SpeedPromptShown => _speedPrompt.Visibility == Visibility.Visible;
    internal bool SpeedYesShown => _speedYes.Visibility == Visibility.Visible;
    internal string SpeedPromptText => _speedPromptText.Text;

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
                _cast.Visibility = Visibility.Collapsed;
                _cancel.Visibility = Visibility.Visible;
                _info.Text = why.Length > 0 ? $"{face.Title}: {why}" : $"Click the card that {face.Title} goes on.";
            }
            else if (PicksSeveral(options))
            {
                _cancel.Visibility = Visibility.Visible;
                _info.Text = why.Length > 0 ? $"{face.Title}: {why}"
                    : _picked.Count == 0 ? $"Choosing targets for {face.Title}. Click {Whom(view, options.Choices).Replace("a glowing", "one or more glowing").Replace("wizard", "wizards").Replace("minion", "minions")}{OrFuse(view, sel)}."
                    : $"{face.Title} on {string.Join(", ", options.Choices.Where(_picked.Contains).Select(s => ShortName(view, s)))}. Click Cast{(_picked.Count < options.Choices.Count ? ", or add another one" : "")}.";
                RenderPicked(view, selCard, why);
            }
            else if (options.NeedsChoice)
            {
                _cast.Visibility = Visibility.Collapsed;
                _cancel.Visibility = Visibility.Visible;
                _info.Text = why.Length > 0 ? $"{face.Title}: {why}"
                    : options.WholeTeam ? $"Choosing a team for {face.Title}. Click {Whom(view, options.Choices)} of the team to hit{OrFuse(view, sel)}."
                    : $"Choosing a target for {face.Title}. Click {Whom(view, options.Choices)}{OrFuse(view, sel)}.";
                ShowPreviewFor(view, selCard, options.Choices);
            }
            else
            {
                _cast.Visibility = Visibility.Visible;
                _cancel.Visibility = Visibility.Visible;
                _cast.Text = "Cast";
                _cast.SetReason(why.Length > 0 ? why : null);
                _info.Text = why.Length > 0 ? $"{face.Title}: {why}" : $"Ready to cast {face.Title} {LowerKind(face.Kind)}{(OrFuse(view, sel) is { Length: > 0 } fuse ? ". You can also click" + fuse[4..] : "")}.{(options.Clickable.Count > 0 ? " You can also click your own wizard." : "")}";
            }
            // It can be fused even when it cannot be cast.
            if (why.Length > 0 && session.IsChoosing && OrFuse(view, sel) is { Length: > 0 } instead) _info.Text = $"{face.Title}: {why}. You can click{instead[4..]}.";
        }
        else
        {
            _cast.Visibility = Visibility.Collapsed;
            _cancel.Visibility = Visibility.Collapsed;
            _info.Text = "Your turn. Pick a card, draw treasure, or pass. (Right-click a card to discard it.)";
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

    // ---- input ----

    internal bool MinionSpellsShown => _minionCover.Visibility == Visibility.Visible && !_coverIsStats;

    /// <summary>The numbers of a wizard of the own side stand over the duel.</summary>
    internal bool StatsShown => _minionCover.Visibility == Visibility.Visible && _coverIsStats;
    private bool _coverIsStats;

    internal void ShowMinionSpells(MinionKind kind)
    {
        if (MinionSpells.Panel(new[] { kind }, _session?.View.Player.Level ?? WizardLevels.Default) is { } panel) Cover(panel, stats: false);
    }

    /// <summary>All numbers of a wizard of the own side, as it came into the duel, over the screen until the next click.</summary>
    internal void ShowStats(WizardView who, Play.Roguelike.RunStats stats)
    {
        var all = new StackPanel { Width = 640 };
        all.Children.Add(Theme.Label(who.Name, 24, Theme.Heading, Palette.Paper, bold: true));
        all.Children.Add(Theme.Label($"{Palette.SchoolName(who.OwnSchoolId ?? who.SchoolId)} wizard, level {stats.Level}", 15, Theme.Body, Palette.Paper, bold: false).With(t => t.Margin = new Thickness(0, 0, 0, 10)));
        all.Children.Add(BackpackPopup.StatsPanel(stats));
        Cover(new Border
        {
            Child = all, Background = Theme.Felt, BorderBrush = Theme.Brush("#3a6e6f"), BorderThickness = new Thickness(1.6), CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 12, 18, 14),
        }, stats: true);
    }

    private void Cover(FrameworkElement panel, bool stats)
    {
        _coverIsStats = stats;
        panel.HorizontalAlignment = HorizontalAlignment.Center;
        panel.VerticalAlignment = VerticalAlignment.Center;
        var all = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        all.Children.Add(new Viewbox { Child = panel, StretchDirection = StretchDirection.DownOnly, MaxHeight = Math.Max(200, ActualHeight - 120) });
        all.Children.Add(Theme.Label("Click anywhere or press Esc to close.", 15, Theme.Body, Palette.Paper, bold: true)
            .With(t => { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); }));
        _minionCover.Child = all;
        _minionCover.Visibility = Visibility.Visible;
    }

    internal void CloseCover()
    {
        _minionCover.Visibility = Visibility.Collapsed;
        _minionCover.Child = null;
        Focus();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (_session is null) return;
        if (e.OriginalSource is TextBox) return;            // typing in a chat: no key of the duel
        if (_minionCover.Visibility == Visibility.Visible && e.Key == Key.Escape) { CloseCover(); e.Handled = true; return; }
        if (e.Key == Key.Pause && _session.CanPause) { TogglePause(); e.Handled = true; return; }
        if (Paused || PicksSpeed)
        {
            // Nothing is chosen while paused or while the speed is voted on; Space goes on.
            if (e.Key == Key.Space) TogglePause();
            if (e.Key is not (Key.M or Key.N or Key.L)) { e.Handled = true; return; }
        }
        if (_activeStep is not null && !_anim.IsDone && e.Key == Key.Space) { Skip(); e.Handled = true; return; }
        if (e.Key == Key.L) { ToggleLog(); e.Handled = true; return; }
        if (e.Key == Key.M) { _sound.OffOrOn(); e.Handled = true; return; }
        if (e.Key == Key.N) { _music.OffOrOn(); e.Handled = true; return; }
        if (e.Key == Key.Escape && !_session.IsChoosing) { PageParts.GoToMenu(this); e.Handled = true; return; }
        if (!_session.IsChoosing) return;
        if (_versions.IsOpen)
        {
            if (e.Key == Key.Escape) _versions.Close();
            else if (e.Key is >= Key.D1 and <= Key.D3 && e.Key - Key.D1 < _versions.Shown.Count) _versions.Pick(_versions.Shown[e.Key - Key.D1]);
            e.Handled = true;
            return;
        }

        var view = _session.View;
        switch (e.Key)
        {
            case >= Key.D1 and <= Key.D7:
                PickBySlot(e.Key - Key.D1);
                e.Handled = true;
                break;
            case Key.Delete when _selectedCard is { } id:
                OnDiscard(id);
                e.Handled = true;
                break;
            case Key.T:
                DoTreasure();
                e.Handled = true;
                break;
            case Key.P:
                DoPass();
                e.Handled = true;
                break;
            case Key.Enter when CastShown && _cast.IsEnabled:
                DoCast();
                e.Handled = true;
                break;
            case Key.Escape:
                // Esc first closes what is open; with nothing open it is the menu, which asks before fleeing (user, 2026-12-05).
                if (_selectedCard is not null) { Sounds.Play(Sfx.CardBack); ClearSelection(); }
                else PageParts.GoToMenu(this);
                e.Handled = true;
                break;
        }
    }

    private void OnAnyClick(object? sender, MouseButtonEventArgs e)
    {
        // A click outside the chat ends typing, so the keys of the duel work again.
        if (Keyboard.FocusedElement is TextBox && !(e.OriginalSource is DependencyObject d && IsInChat(d))) Focus();
        if (Paused || PicksSpeed) return;
        if (_activeStep is not null && !_anim.IsDone)
        {
            Skip();
            // Let the click through to controls too; skipping just hurries the current step.
        }
    }

    private static bool IsInChat(DependencyObject d)
    {
        for (DependencyObject? p = d; p is not null; p = p is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(p) : LogicalTreeHelper.GetParent(p))
            if (p is ChatView) return true;
        return false;
    }

    private void PickBySlot(int slot)
    {
        var hand = _session!.View.Hand;
        if (slot >= 0 && slot < hand.Count) OnCardPicked(hand[slot].Id);
    }

    private void OnCardPicked(int id)
    {
        if (_session is null || !_session.IsChoosing || _heldPick) return;
        if (_selectedCard is { } enchant && Enchanting.Fits(_session.View, enchant).Contains(id))
        {
            var result = _session.Enchant(enchant, id);
            if (result.Accepted) ClearSelection();
            else _info.Text = result.Reason ?? "That cannot be done.";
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
        Sounds.Play(_selectedCard is null ? Sfx.CardBack : Sfx.CardPicked);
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
        else _info.Text = result.Reason ?? "That cannot be done.";
    }

    private void OnSeatClicked(Seat seat)
    {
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
            Sounds.Play(off ? Sfx.CardBack : Sfx.CardPicked);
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
        if (_session is null || _heldPick || _selectedCard is not { } id) return;
        OnPicked(_picked.Count > 0 ? _session.CastOn(id, _picked.ToArray()) : _session.Cast(id, null), "That cannot be done.");
    }

    /// <summary>After a terminal pick (Cast/CastOn/Pass): in multiplayer PvE host-judge it is held for the host's lock (take back only);
    /// single-player PvE commits it at once (U32: no Confirm).</summary>
    private void OnPicked(CommandResult result, string fail)
    {
        if (!result.Accepted) { _info.Text = result.Reason ?? fail; return; }
        ClearSelection();
        if (_session is { CanHoldPick: true }) { _heldPick = true; RenderHeld(); }   // multiplayer host-judge hold only
    }

    private void RenderHeld()
    {
        if (_session is not { } session) return;
        // U32: only multiplayer PvE (host-judge) holds a pick — for the host's lock. The person may take it back until the side locks; there is
        // no Confirm (the host, not this screen, locks the side in). Single-player never reaches here (its pick commits at once).
        ApplyHeldChrome(session.View);
    }

    private void DoTakeBack()
    {
        if (_session is null || !_heldPick) return;
        var result = _session.TakeBack();
        if (!result.Accepted) { _info.Text = result.Reason ?? "That cannot be done."; return; }
        _heldPick = false;
        _takeBack.Visibility = Visibility.Collapsed;
        RenderInput();
    }

    private void OnDiscard(int id)
    {
        if (_session is null || !_session.IsChoosing || _heldPick) return;
        var result = _session.Discard(id);
        if (_selectedCard == id) { _selectedCard = null; _picked.Clear(); }
        if (!result.Accepted) _info.Text = result.Reason ?? "That card cannot be discarded now.";
        RenderInput();
    }

    private void DoTreasure()
    {
        if (_session is null || !_session.IsChoosing || _heldPick) return;
        var result = _session.DrawTreasure();
        if (!result.Accepted) _info.Text = result.Reason ?? "No treasure to draw.";
        RenderInput();
    }

    private void DoPipSchool(string school)
    {
        if (_session is null || !_session.IsChoosing) return;
        var result = _session.ChoosePipSchool(school);
        if (!result.Accepted) _info.Text = result.Reason ?? "That cannot be done now.";
    }

    /// <summary>The time to choose: it runs while the person here chooses, and at 0 they pass (user, 2026-12-05, item 13).</summary>
    private void TickClock(DuelSession session, DateTime now)
    {
        bool choosing = session.TurnSeconds > 0 && _inputShown && session.IsChoosing;
        bool running = choosing && !_heldPick;
        if (!running)
        {
            if (!choosing) { _choosingSince = null; _beeped = 0; }   // a held pick keeps both: the clock stands where it was (Pump moves _choosingSince on)
            _turnClock.Show(session.IsChoosing ? "Your turn" : "", 0, 0);
            return;
        }
        _choosingSince ??= now;
        double left = session.TurnSeconds - (now - _choosingSince.Value).TotalSeconds;
        ClockLeft = Math.Max(0, (int)Math.Ceiling(left));
        _turnClock.Show("Your turn", ClockLeft, session.TurnSeconds);
        // While the clock is red, a light beep for each second (user, 2026-12-05 night: "like the w101 timer").
        if (ClockLeft is > 0 and <= TurnClock.HurryFrom && ClockLeft != _beeped)
        {
            _beeped = ClockLeft;
            Sounds.Play(Sfx.ClockBeep, 0.9);
        }
        if (left > 0) return;
        _choosingSince = null;
        _versions.Close();
        DoPass();
        // Time is up: the auto-pass is final. Single-player commits it at once (U32: no Confirm); multiplayer leaves the tentative pass in for the host to lock.
        if (!session.IsChoosing) _info.Text = "Time is up. You passed.";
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
        if (_session is null || !_session.IsChoosing) return;
        OnPicked(_session.Pass(), "You cannot pass now.");
    }

    /// <summary>What the Flee question says when this duel is a fight of a roguelike run (a flee there keeps your wounds and counts as no loss); null = the plain words.</summary>
    internal string? FleeWords { get; set; }

    private void DoFlee()
    {
        if (_session is null) return;
        if (Sketch.Ask(Window.GetWindow(this), "Flee", FleeWords ?? "Flee the duel? This counts as a loss.", "Flee", "Stay")) _session.Flee();
    }

    private void ClearSelection()
    {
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
    }

    private void ShowLogToggle() =>
        _logToggle.Content = _logShown ? "Hide log" : _log.Unread > 0 ? $"Show log, {_log.Unread} new" : "Show log";

    /// <summary>An online duel: the team and lobby chats beside the log (user, 2026-12-05). Null for none.</summary>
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

    /// <summary>Item 9a: the person picked a speed. In a duel with other people it is a proposal they must agree to (the window sends it to the
    /// lobby and shows a waiting banner); otherwise it changes at once as before.</summary>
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
        _speedPrompt.Visibility = Visibility.Collapsed;
        if (!PicksSpeed) Sounds.EndCast();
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

    /// <summary>Item 9a: another person of this duel wants a speed; show the Yes/No prompt.</summary>
    public void AskSpeed(string from, PlaySpeed speed)
    {
        _speedPromptText.Text = $"{from} wants {speed} speed. Agree?";
        _speedYes.Visibility = Visibility.Visible;
        _speedNo.Visibility = Visibility.Visible;
        _speedPrompt.Visibility = Visibility.Visible;
    }

    /// <summary>Item 9a: this person proposed a speed; show that we wait for the others (no Yes/No here).</summary>
    private void ShowSpeedWait(PlaySpeed speed)
    {
        _speedPromptText.Text = $"Waiting for the others to agree to {speed} speed…";
        _speedYes.Visibility = Visibility.Collapsed;
        _speedNo.Visibility = Visibility.Collapsed;
        _speedPrompt.Visibility = Visibility.Visible;
    }

    /// <summary>Item 9a: the vote is settled. A set speed is applied for everybody; null keeps the old speed. The prompt clears either way.</summary>
    public void SettleSpeed(PlaySpeed? applied)
    {
        _speedPrompt.Visibility = Visibility.Collapsed;
        _speedChoice.Close();
        if (applied is { } s) SetSpeed(s);
    }

    private void DoSpeedAnswer(bool yes)
    {
        _speedPrompt.Visibility = Visibility.Collapsed;
        SpeedAnswered?.Invoke(yes);
    }

    private void UpdateSpeedButtons()
    {
        foreach (var (sp, b) in _speedButtons)
        {
            b.Picked = sp == _speed;
        }
    }
}
