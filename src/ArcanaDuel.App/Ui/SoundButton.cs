using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ArcanaDuel.App.Logic.Pages;
using ArcanaDuel.App.Sound;

namespace ArcanaDuel.App.Ui;

/// <summary>A slider for how loud the sounds or the music are, 0 to 100% (<see cref="VolumeSlide"/>): drag, click, the mouse wheel or the arrow keys. It is heard at once and saved when the mouse lets go.</summary>
internal sealed class SoundButton : ActionButton
{
    private readonly bool _music;
    private double _before;        // what it was before it was turned off with a key
    private bool _dragged;
    private Face? _face;

    public SoundButton(bool music = false) : base("")
    {
        _music = music;
        _before = music ? 0.5 : 0.8;
        MinWidth = 126;
        ToolTip = music ? "How loud the music is: drag, or turn the mouse wheel. In a duel, N turns it off and on." : "How loud the sounds are: drag, or turn the mouse wheel. In a duel, M turns them off and on.";
        Template = Slider();
        Loaded += (_, _) => Show();
        Show();
    }

    private double Volume => _music ? Sounds.MusicVolume : Sounds.Volume;

    public void OffOrOn()
    {
        double now = Volume;
        if (now > 0) _before = now;
        Set(now > 0 ? 0 : _before, keep: true);
    }

    private void Set(double volume, bool keep)
    {
        Sounds.Set(volume, _music, keep);
        Show();
    }

    private void Show()
    {
        Content = VolumeSlide.Words(Volume, _music);        // what a screen reader says; the face draws it
        _face?.InvalidateVisual();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        Show();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Show();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        e.Handled = true;
        _dragged = CaptureMouse();
        Set(VolumeSlide.At(e.GetPosition(this).X, ActualWidth, ActualHeight), keep: !_dragged);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!_dragged) { base.OnMouseMove(e); return; }
        Set(VolumeSlide.At(e.GetPosition(this).X, ActualWidth, ActualHeight), keep: false);
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_dragged) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_dragged) return;
        _dragged = false;
        Set(Volume, keep: true);
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Set(VolumeSlide.Turn(Volume, Math.Sign(e.Delta)), keep: true);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right)
        {
            Set(VolumeSlide.Turn(Volume, e.Key == Key.Right ? 1 : -1), keep: true);
            e.Handled = true;
        }
        else base.OnKeyDown(e);
    }

    /// <summary>The board of a button with <see cref="Face"/> in place of the words.</summary>
    private static ControlTemplate Slider()
    {
        var all = new FrameworkElementFactory(typeof(Grid));
        all.AppendChild(BoardOnly());
        all.AppendChild(new FrameworkElementFactory(typeof(Face)));
        return new ControlTemplate(typeof(ActionButton)) { VisualTree = all };
    }

    /// <summary>Draws the words, the line and the knob.</summary>
    private sealed class Face : FrameworkElement
    {
        public Face() => IsHitTestVisible = false;

        protected override Size MeasureOverride(Size availableSize)
        {
            if (TemplatedParent is not SoundButton of) return default;
            of._face = this;
            return new Size(110, of.FontSize * .74 + 25);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (TemplatedParent is SoundButton of) VolumeSlide.Draw(new LookBoard(dc, this), ActualWidth, ActualHeight, of.FontSize * .74, of.Volume, of._music, of.IsMouseOver);
        }
    }
}
