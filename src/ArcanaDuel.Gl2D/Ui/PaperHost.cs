using System;
using System.Collections.Generic;
using System.Linq;
using ArcanaDuel.App.Logic.Pages;

namespace ArcanaDuel.Gl2D.Ui;

/// <summary>Holds a <see cref="Paper"/> that is drawn again when something changes: the keys stay with the board that had them. A box to type in is put on the new paper and keeps them too. The Gl2D twin of the WPF
/// <c>PaperHost</c>.</summary>
internal sealed class PaperHost : Border
{
    private PaperView? page;
    private readonly ListPlaces lists = new();

    /// <summary>The boards of the page as it is now, by their ids.</summary>
    public IReadOnlyDictionary<string, ActionButton> Buttons => page?.Buttons ?? new();
    public IReadOnlyDictionary<string, Action> Clicks => page?.Clicks ?? new();
    /// <summary>All places and cards of the page with an id, those without a click too.</summary>
    public IReadOnlyDictionary<string, Element> Spots => page?.Spots ?? new();
    public IReadOnlyList<string> Said => page?.Said ?? new();

    public void Show(Action<Paper> fill)
    {
        var host = OwnerHost;
        var had = host?.FocusedElement;
        bool ours = Holds(had);
        string? id = Buttons.FirstOrDefault(b => ReferenceEquals(b.Value, had)).Key;
        Child = PaperView.Of(fill, out page, lists);
        if (ours && !Holds(had)) host!.SetFocus(id is not null && Buttons.TryGetValue(id, out var again) ? again : ScreenPage.Of(this));
        host?.InvalidateLayout();
    }

    private bool Holds(Element? e)
    {
        for (var p = e; p is not null; p = p.Parent) if (ReferenceEquals(p, this)) return true;
        return false;
    }
}
