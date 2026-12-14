using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[U4] The run deck editor's tile for a card counts the copies of EACH owned version (A, B, C), not only the one the tile shows (WPF twin: PoolBadgeScreenTests).</summary>
public sealed class PoolBadgeGlTests
{
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;
    private const string Wurm = "balance.dune-skipper";
    private const string Dot = " \u00B7 ";

    private static IEnumerable<Element> Walk(Element e)
    {
        yield return e;
        foreach (var c in e.VisualChildren)
            foreach (var d in Walk(c)) yield return d;
    }

    private static TextBlock[] TileTexts(IReadOnlyDictionary<string, int> pool, Deck deck)
    {
        var editor = new DeckEditor(Pack, deck, 50, pool, _ => { }, schoolLocked: true);
        var host = new UiHost(Fonts) { Root = editor };
        Draw2DSurface.RenderRgba(1280, 720, c => { host.Layout(1280, 720); host.Render(c); });
        var tile = editor.Browser.Live.Single(l => l.Spell.Family == Wurm).Control;     // one tile for the whole family
        return Walk(tile).OfType<TextBlock>().ToArray();
    }

    [Fact]
    public void Two_A_and_one_B_show_both_counts_on_the_one_tile()
    {
        var deck = DeckRules.New("run.balance", "Mine", "balance") with { Cards = [new DeckCard(Wurm, 1)] };
        var pool = new Dictionary<string, int> { [Wurm] = 2, [Wurm + ".b"] = 1 };
        Assert.Contains($"A 1/2{Dot}B 0/1", TileTexts(pool, deck).Select(t => t.Text));
    }

    [Fact]
    public void A_card_with_one_owned_version_keeps_its_used_of_owned_badge()
    {
        var deck = DeckRules.New("run.balance", "Mine", "balance") with { Cards = [new DeckCard(Wurm, 1)] };
        Assert.Contains("1 of 2", TileTexts(new Dictionary<string, int> { [Wurm] = 2 }, deck).Select(t => t.Text));
    }

    [Fact]
    public void The_badge_of_three_versions_fits_inside_the_tile()
    {
        var deck = DeckRules.New("run.balance", "Mine", "balance") with { Cards = [new DeckCard(Wurm, 1)] };
        var pool = new Dictionary<string, int> { [Wurm] = 3, [Wurm + ".b"] = 2, [Wurm + ".c"] = 1 };
        string badge = $"A 1/3{Dot}B 0/2{Dot}C 0/1";
        double width = TileTexts(pool, deck).Single(t => t.Text == badge).RenderBounds.Width;
        Assert.True(width + 21 < CardControl.CardWidth, $"the badge text is {width:0.#} wide (padding and border add about 21), the tile {CardControl.CardWidth}");
    }
}
