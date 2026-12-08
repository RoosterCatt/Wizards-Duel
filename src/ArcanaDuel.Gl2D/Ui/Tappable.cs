using System;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>A sticker board that can be clicked or chosen with the keyboard (Enter or Space): the Gl2D twin of the WPF <c>StartScreen.Tappable</c>.</summary>
public abstract class Tappable : StickerBorder
{
    public event Action? Tapped;

    protected Tappable() => Focusable = true;

    /// <summary>Does what a tap does (the mouse and the keys come here).</summary>
    public void Tap() => Tapped?.Invoke();

    public override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (e.Button != MouseButton.Left) return;
        Tapped?.Invoke();
        e.Handled = true;
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Space) { Tapped?.Invoke(); e.Handled = true; }
    }
}
