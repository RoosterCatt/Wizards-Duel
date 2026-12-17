using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>Task 2.3, the Gl2D player page: the twin of the WPF <c>HabitPageTests</c>. "What Hard knows about you" says what Hard has learned of this player and
/// "Forget me" clears it; a page made without a store has neither. Laid out and drawn off screen only; Gl2D tests run serial.</summary>
public sealed class HabitPageGlTests : IDisposable
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private readonly string folder = Path.Combine(Path.GetTempPath(), "wizardsduel-habitpagegl-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }

    private static Player Fresh() => new("RoosterCat", DateTime.UtcNow, Array.Empty<DuelRecord>());

    private static HabitCounts Fight() => new(10, 6, 18, 2, 1, 1, new Dictionary<string, int> { ["storm"] = 4, ["fire"] = 2 });

    private static UiHost Host(Element page)
    {
        var host = new UiHost(Fonts) { Root = page };
        Show(host);
        return host;
    }

    private static void Show(UiHost host) => Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static void Click(UiHost host, Element e)
    {
        var p = new Point(e.RenderBounds.X + e.RenderBounds.Width / 2, e.RenderBounds.Y + e.RenderBounds.Height / 2);
        host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, (int)p.X, (int)p.Y));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, (int)p.X, (int)p.Y, Button: MouseButton.Left));
        host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, (int)p.X, (int)p.Y, Button: MouseButton.Left));
    }

    [Fact]
    public void The_page_says_what_Hard_knows_and_Forget_me_clears_it()
    {
        var store = new HabitStore(folder);
        store.Merge("RoosterCat", Fight());
        var page = new StatsPage(Fresh(), SampleContent.StarterPack.Spells, store);
        var host = Host(page);

        Assert.Contains(Walk(page).OfType<TextBlock>(), t => t.Text == HabitWords.Heading);
        var forget = Assert.IsType<ActionButton>(page.ForgetButton);
        Assert.Contains(forget, Walk(page));
        Assert.Equal(new[]
        {
            "Learned from 1 fight against Hard.",
            "You attack most with: Storm, Fire.",
            "You usually hit with about 3.0 pips.",
            "Of your casts, 20% are shields, 10% heals and 10% blades.",
        }, page.HabitLines);

        Click(host, forget);
        Show(host);
        Assert.Null(store.Find("RoosterCat"));                                            // the record is gone from the disk
        Assert.Single(page.HabitLines);
        Assert.StartsWith("Hard has not learned anything about you yet", page.HabitLines[0]);
        Assert.Empty(Directory.GetFiles(folder, "habit-*.json"));
    }

    [Fact]
    public void A_player_Hard_knows_nothing_about_sees_that_and_a_page_without_a_store_has_no_such_panel()
    {
        var page = new StatsPage(Fresh(), SampleContent.StarterPack.Spells, new HabitStore(folder));
        Host(page);
        Assert.StartsWith("Hard has not learned anything", Assert.Single(page.HabitLines));
        Assert.NotNull(page.ForgetButton);

        var without = new StatsPage(Fresh(), SampleContent.StarterPack.Spells);            // the control: as before
        Host(without);
        Assert.Null(without.ForgetButton);
        Assert.Empty(without.HabitLines);
        Assert.DoesNotContain(Walk(without).OfType<TextBlock>(), t => t.Text == HabitWords.Heading);
    }
}
