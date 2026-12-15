using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play.Roguelike;

namespace ArcanaDuel.App.Tests;

/// <summary>[E7b/U41, W1-b] Opening a run's deck editor after the pool file dropped (or re-Pushed without) a custom spell the run's deck still holds must not throw. The editor resolves every deck
/// card with the loud <c>_spells[id]</c> (DeckEditor.cs), so the screen prunes the deck with <see cref="Runs.DeckForPack"/> first — the vanished card is simply gone, as in a duel. The CONTROL
/// feeds the editor the RAW deck (vanished id still in it) and it throws, proving the drop is load-bearing.</summary>
public sealed class VanishedCustomDeckEditorTests
{
    private static ContentPack Pack => SampleContent.StarterPack;

    private static Run WithVanishedCustom()
    {
        var run = Runs.New(7, "fire", 2, Pack) with { Level = 50 };
        return run with { Deck = run.Deck! with { Cards = run.Deck!.Cards.Append(new DeckCard("custom.spell.gone", 2)).ToArray() } };
    }

    [Fact]
    public void OpeningTheRunDeckEditor_WithThePrunedDeck_DoesNotThrow_RawDeckDoes() => Sta.Run(() =>
    {
        var run = WithVanishedCustom();
        // The screen's deck (MainWindow.Run.cs): Runs.DeckForPack drops the vanished id before the editor sees it.
        var pruned = Runs.DeckForPack(run, Pack)!;
        Assert.DoesNotContain(pruned.Cards, c => c.SpellId == "custom.spell.gone");
        var editor = new DeckEditor(Pack, pruned, run.Level, Runs.DeckPool(run, pruned), _ => { }, schoolLocked: true);
        Assert.Null(Record.Exception(() => Sta.Layout(editor, 1280, 720)));

        // CONTROL: without the drop (the raw run deck), the editor throws when it resolves the vanished id.
        Assert.ThrowsAny<KeyNotFoundException>(() =>
        {
            var raw = new DeckEditor(Pack, run.Deck!, run.Level, Runs.DeckPool(run, run.Deck!), _ => { }, schoolLocked: true);
            Sta.Layout(raw, 1280, 720);
        });
    });
}
