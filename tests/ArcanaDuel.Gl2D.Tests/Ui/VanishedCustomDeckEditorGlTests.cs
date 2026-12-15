using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play.Roguelike;
using ArcanaDuel.Render.Draw2D;
using RogueRun = ArcanaDuel.Play.Roguelike.Run;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>[E7b/U41, W1-b] The Gl2D twin of <c>VanishedCustomDeckEditorTests</c>: opening a run's deck editor after the pool file dropped a custom spell the deck still holds must not throw. The
/// editor resolves every deck card with the loud <c>_spells[id]</c>, so the screen prunes with <see cref="Runs.DeckForPack"/> first. CONTROL: the RAW deck (vanished id in it) throws.</summary>
[Collection("GlSounds")]
public sealed class VanishedCustomDeckEditorGlTests
{
    private const int W = 1280, H = 720;
    private static readonly UiFonts Fonts = UiFonts.Lato();
    private static ContentPack Pack => SampleContent.StarterPack;

    private static RogueRun WithVanishedCustom()
    {
        var run = Runs.New(7, "fire", 2, Pack) with { Level = 50 };
        return run with { Deck = run.Deck! with { Cards = run.Deck!.Cards.Append(new DeckCard("custom.spell.gone", 2)).ToArray() } };
    }

    private static void Frame(Element page) => Draw2DSurface.RenderRgba(W, H, c => { var host = new UiHost(Fonts) { Root = page }; host.Layout(W, H); host.Render(c); });

    [Fact]
    public void OpeningTheRunDeckEditor_WithThePrunedDeck_DoesNotThrow_RawDeckDoes()
    {
        var run = WithVanishedCustom();
        var pruned = Runs.DeckForPack(run, Pack)!;
        Assert.DoesNotContain(pruned.Cards, c => c.SpellId == "custom.spell.gone");
        var editor = new DeckEditor(Pack, pruned, run.Level, Runs.DeckPool(run, pruned), _ => { }, schoolLocked: true);
        Assert.Null(Record.Exception(() => Frame(editor)));

        // CONTROL: without the drop (the raw run deck), the editor throws when it resolves the vanished id.
        Assert.ThrowsAny<KeyNotFoundException>(() =>
        {
            var raw = new DeckEditor(Pack, run.Deck!, run.Level, Runs.DeckPool(run, run.Deck!), _ => { }, schoolLocked: true);
            Frame(raw);
        });
    }
}
