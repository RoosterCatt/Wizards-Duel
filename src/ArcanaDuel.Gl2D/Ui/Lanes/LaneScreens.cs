using ArcanaDuel.App.Logic;
using ArcanaDuel.Gl2D.Sound;
using ArcanaDuel.Play.Sound;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>The page before a match of Monster Lanes, in the window.</summary>
internal sealed class LaneSetupPage : ScreenPage
{
    private readonly CareerView _view;

    public LaneSetupPage(LaneSetup setup)
    {
        Setup = setup;
        Body.Children.Add(_view = new CareerView(setup));
    }

    public LaneSetup Setup { get; }
    protected override Element FocusTarget => _view;
}

/// <summary>A match of Monster Lanes in the window.</summary>
internal sealed class LaneMatchPage : ScreenPage
{
    private readonly CareerView _view;

    public LaneMatchPage(LanePage match)
    {
        Lanes = match;
        match.Sound += (what, school) => GlSounds.Play(new SoundCue(new SoundId(what, school), .7));
        Body.Children.Add(_view = new CareerView(match));
    }

    public LanePage Lanes { get; }
    protected override Element FocusTarget => _view;

    /// <summary>The first pictures wait for what is painted. After them the match goes on, and what is missing comes in a moment later (<see cref="AppRouter"/> ends that when the page is left).</summary>
    public override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (++_drawn == 5) PaintedArt.Moving = true;
    }
    private int _drawn;

    /// <summary>Under the settings the match stands still.</summary>
    protected override void OnCovered(bool now)
    {
        Lanes.LetGo();
        Lanes.Covered = now;
    }

    /// <summary>1 to 4 pick a monster, 5 and 6 a side spell.</summary>
    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is >= Key.D1 and <= Key.D6)
        {
            if (_held.Add(e.Key)) Lanes.Pick(e.Key - Key.D1);          // held down it comes again and again
            e.Handled = true;
            return;
        }
        base.OnKeyDown(e);
    }
    private readonly HashSet<Key> _held = new();

    public override void OnKeyUp(KeyEventArgs e)
    {
        _held.Remove(e.Key);
        base.OnKeyUp(e);
    }

    public override void OnLostFocus()
    {
        _held.Clear();
        base.OnLostFocus();
    }
}
