using System;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>
/// The base of a whole page of the game (title, sign in, start, a coming-soon board ...): felt behind it, a <see cref="Body"/> grid in front (the root the parchment
/// dialog <see cref="Sketch.Ask"/> is put over), the keys of the page, and the focus taken when the page is first drawn. The WPF pages are <c>Grid</c>s (sealed in
/// the toolkit), so this is a <see cref="Border"/> with a grid in it.
/// <para><b>Esc and the Menu button</b> do what WPF's <c>PageParts.Menu</c> command does: they raise <see cref="MenuWanted"/>, and the router goes to the main screen. A page
/// shown alone (nobody listening) runs <see cref="Leave"/> instead.</para>
/// </summary>
public abstract class ScreenPage : Border
{
    private bool focusTaken;

    protected ScreenPage()
    {
        Background = Sketch.Felt;
        Focusable = true;
        Child = Body;
    }

    /// <summary>Where a page puts its parts. Panels hold what is in them: a <see cref="Grid"/> spans its cells.</summary>
    protected Grid Body { get; } = new();

    /// <summary>The root of the page, for dialogs (<c>Sketch.Ask(page.Over, ...)</c>).</summary>
    public Panel Over => Body;

    /// <summary>Esc or the Menu button: back to the main screen. Only the router listens.</summary>
    public event Action? MenuWanted;

    /// <summary>The board with the cog, or "Sandbox options" in the backpack: the settings, with this tab open, over the page (user, 2026-12-29).</summary>
    public event Action<int>? SettingsWanted;

    internal void OpenSettings(int tab) => SettingsWanted?.Invoke(tab);

    /// <summary>Something was chosen in the settings while this page is below them.</summary>
    internal virtual void Heard(ArcanaDuel.Play.Settings now) { }

    /// <summary>The settings lie over this page: it does not take the keys back when it is drawn.</summary>
    internal bool Covered
    {
        get => covered;
        set
        {
            if (covered == value) return;
            covered = value;
            OnCovered(value);
        }
    }

    private bool covered;

    /// <summary>The settings came over the page, or went.</summary>
    protected virtual void OnCovered(bool now) { }

    /// <summary>The part that has the keys when the page opens (the page itself unless a page says another).</summary>
    protected virtual Element FocusTarget => this;

    /// <summary>What Esc does where nobody listens to <see cref="MenuWanted"/> (a page shown alone).</summary>
    protected virtual void Leave() { }

    /// <summary>Esc closes the page as its own way back does, and never goes to the main screen: a page over career mode (user, 2026-12-25).</summary>
    public bool EscapeLeaves { get; set; }

    /// <summary>Asks to go to the main screen; false when nobody is there to take it.</summary>
    internal bool GoToMenu()
    {
        if (MenuWanted is not { } handler) return false;
        handler();
        return true;
    }

    public override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        if (EscapeLeaves || !GoToMenu()) Leave();
    }

    public override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (focusTaken || covered || OwnerHost is not { } host) return;
        focusTaken = true;
        if (host.FocusedElement is null || !IsAbove(host.FocusedElement)) host.SetFocus(FocusTarget);
    }

    private bool IsAbove(Element e)
    {
        for (var p = e; p is not null; p = p.Parent) if (ReferenceEquals(p, this)) return true;
        return false;
    }

    /// <summary>The page the element is on, or null.</summary>
    internal static ScreenPage? Of(Element? e)
    {
        for (var p = e; p is not null; p = p.Parent) if (p is ScreenPage page) return page;
        return null;
    }
}
