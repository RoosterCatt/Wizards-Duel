using System.Windows.Controls;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>[U4] The run deck editor's tile for a card counts the copies of EACH owned version (A, B, C), not only the one the tile shows (Linux twin: PoolBadgeGlTests).</summary>
public sealed class PoolBadgeScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private const string Wurm = "balance.dune-skipper";
    private const string Dot = " \u00B7 ";

    private static string[] TileTexts(IReadOnlyDictionary<string, int> pool, Deck deck, out double badgeWidth, string? find = null)
    {
        var editor = new DeckEditor(Pack, deck, 50, pool, _ => { }, schoolLocked: true);
        Sta.Layout(editor, 1280, 720);
        var tile = editor.Browser.Live.Single(l => l.Spell.Family == Wurm).Control;     // one tile for the whole family
        var texts = Sta.Descendants(tile).OfType<TextBlock>().ToArray();
        badgeWidth = find is null ? 0 : texts.Single(t => t.Text == find).ActualWidth;
        return texts.Select(t => t.Text).ToArray();
    }

    [Fact]
    public void Two_A_and_one_B_show_both_counts_on_the_one_tile() => Sta.Run(() =>
    {
        var deck = DeckRules.New("run.balance", "Mine", "balance") with { Cards = [new DeckCard(Wurm, 1)] };
        var pool = new Dictionary<string, int> { [Wurm] = 2, [Wurm + ".b"] = 1 };
        Assert.Contains($"A 1/2{Dot}B 0/1", TileTexts(pool, deck, out _));
    });

    [Fact]
    public void A_card_with_one_owned_version_keeps_its_used_of_owned_badge() => Sta.Run(() =>
    {
        var deck = DeckRules.New("run.balance", "Mine", "balance") with { Cards = [new DeckCard(Wurm, 1)] };
        Assert.Contains("1 of 2", TileTexts(new Dictionary<string, int> { [Wurm] = 2 }, deck, out _));
    });

    [Fact]
    public void The_badge_of_three_versions_fits_inside_the_tile() => Sta.Run(() =>
    {
        var deck = DeckRules.New("run.balance", "Mine", "balance") with { Cards = [new DeckCard(Wurm, 1)] };
        var pool = new Dictionary<string, int> { [Wurm] = 3, [Wurm + ".b"] = 2, [Wurm + ".c"] = 1 };
        string badge = $"A 1/3{Dot}B 0/2{Dot}C 0/1";
        Assert.Contains(badge, TileTexts(pool, deck, out double width, badge));
        Assert.True(width + 21 < CardControl.CardWidth, $"the badge text is {width:0.#} wide (padding and border add about 21), the tile {CardControl.CardWidth}");
    });
}
