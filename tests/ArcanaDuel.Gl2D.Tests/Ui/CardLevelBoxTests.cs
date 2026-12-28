using ArcanaDuel.App.Logic;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using Xunit.Abstractions;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The bar on the bottom edge of every card face of the GL game (update 0.8.4.2), the twin of the WPF <c>CardLevelBoxTests</c>: a blue PvE mark, a
/// hexagon with the card's level, a red PvP mark; a mode the card is not allowed in is dimmed (no cross); Fast PvP's pierce box stands on top of the hexagon.</summary>
public class CardLevelBoxTests
{
    private readonly ITestOutputHelper output;
    public CardLevelBoxTests(ITestOutputHelper output) => this.output = output;

    private static IReadOnlyList<Spell> Pack => SampleContent.StarterPack.Spells;

    private const int W = 200, H = 290;

    /// <summary>A card laid out at the top left of its own host (the host is kept so the card can be drawn).</summary>
    private sealed record Shown(CardControl Card, UiHost Host)
    {
        /// <summary>Where a part of the card lies, from the card's top left corner.</summary>
        public Rect Box(Element part) => new(part.RenderBounds.X - Card.RenderBounds.X, part.RenderBounds.Y - Card.RenderBounds.Y, part.RenderBounds.Width, part.RenderBounds.Height);

        /// <summary>The card drawn through GL: straight RGBA, W x H, top row first.</summary>
        public byte[] Pixels() => Draw2DSurface.RenderRgba(W, H, canvas =>
        {
            canvas.Clear(Color.Parse("#143a3a").ToColorF());
            Host.Render(canvas);
        });
    }

    private static Shown Make(Spell spell, double pierce = 0, bool canPay = true)
    {
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(1, spell, false, canPay) { FastPierce = pierce }, 50), selected: false);
        var host = new UiHost { Root = card };
        host.Layout(W, H);
        return new Shown(card, host);
    }

    private static double Luminance(byte[] pixels, int x, int y)
    {
        int at = (y * W + x) * 4;
        return 0.299 * pixels[at] + 0.587 * pixels[at + 1] + 0.114 * pixels[at + 2];
    }

    /// <summary>How much the middle of a round mark stands out against itself: the span of brightness over its inner half.</summary>
    private static double Contrast(Shown shown, CardSign mark)
    {
        var pixels = shown.Pixels();
        var box = shown.Box(mark);
        var inner = new Rect(box.X + box.Width / 4, box.Y + box.Height / 4, box.Width / 2, box.Height / 2);
        var lights = Enumerable.Range((int)inner.Left, (int)inner.Width).SelectMany(x => Enumerable.Range((int)inner.Top, (int)inner.Height).Select(y => Luminance(pixels, x, y))).ToArray();
        return lights.Max() - lights.Min();
    }

    /// <summary>Yellow digit pixels (the colour of the level number) inside a box.</summary>
    private static int YellowIn(Shown shown, Rect box)
    {
        var pixels = shown.Pixels();
        int count = 0;
        for (int x = (int)box.Left; x < (int)box.Right; x++)
            for (int y = (int)box.Top; y < (int)box.Bottom; y++)
            {
                int at = (y * W + x) * 4;
                if (pixels[at] > 190 && pixels[at + 1] > 165 && pixels[at + 2] < 95) count++;       // the thin digits of this font are anti-aliased: not the full #ffe94a
            }
        return count;
    }

    [Fact]
    public void Card_ShowsLevelBox_WithLevel()
    {
        var cinder = Pack.Single(s => s.Id == "fire.cinder-strike");
        var card = Make(cinder);
        Assert.Equal(10, cinder.Level);
        Assert.Equal("10", card.Card.LevelBox.Number);
        Assert.Equal(Visibility.Visible, card.Card.LevelBox.Visibility);

        // The bar: PvE (blue), the hexagon, PvP (red), left to right on one line on the card's bottom edge, the hexagon in the middle.
        var (pve, level, pvp) = (card.Box(card.Card.PveMark), card.Box(card.Card.LevelBox), card.Box(card.Card.PvpMark));
        Assert.True(pve.Right <= level.Left + 4 && level.Right <= pvp.Left + 4, $"{pve} {level} {pvp}");
        Assert.InRange(level.X + level.Width / 2, CardControl.CardWidth / 2 - 2, CardControl.CardWidth / 2 + 2);
        Assert.InRange(level.Bottom, CardControl.CardHeight - 8, CardControl.CardHeight);
        Assert.All(new[] { pve, pvp }, mark => Assert.InRange(mark.Y + mark.Height / 2, level.Y + level.Height / 2 - 2, level.Y + level.Height / 2 + 2));
        Assert.True(card.Card.NeededHeight() <= CardControl.CardHeight + 0.5);

        // A level of 190 (above the cap of 180) is shown as it is.
        var high = Pack.Single(s => s.Id == "fire.calamari-revenge");
        Assert.Equal(190, high.Level);
        Assert.Equal("190", Make(high).Card.LevelBox.Number);

        // On every card, with and without Fast PvP's pierce: the number is the card's level, and the bar never lies over the words.
        var covered = new List<string>();
        foreach (var spell in Pack)
            foreach (double pierce in new[] { 0, 0.2 })
            {
                var face = Make(spell, spell.HurtsAnybody ? pierce : 0);
                Assert.Equal(spell.Level?.ToString() ?? "", face.Card.LevelBox.Number);
                double top = face.Box(face.Card.LevelBox).Top - (face.Card.PierceBox.Visibility == Visibility.Visible ? face.Box(face.Card.PierceBox).Height : 0);
                if (face.Card.PierceCoversWords) covered.Add(spell.Id);
                else foreach (var line in face.Card.Lines) Assert.True(face.Box(line).Bottom <= top + 0.5, $"{spell.Id}: a line of words reaches {face.Box(line).Bottom:0.0}, the bar starts at {top:0.0}");
                Assert.True(face.Card.NeededHeight() <= CardControl.CardHeight + 0.5, $"{spell.Id} pierce {pierce}: needs {face.Card.NeededHeight():0.0}");
            }
        output.WriteLine("pierce covers the foot of the words on: " + string.Join(", ", covered.Distinct().Order()));

        // Only the nine cards with the most words (eight versions and an item card) cannot keep their words clear of the pierce box; the box covers their last line
        // (the same nine as in the WPF game).
        Assert.Equal(new[]
        {
            "fire.caldera-tortoise.b", "fire.hot-coal-forecast.b", "fire.rocket-nobody-ordered.b", "fire.rocket-with-a-delay.b",
            "life.butterfly-effect.b", "life.gorilla-lost-the-crown.b", "life.wildbloom-burst.b", "balance.tie-dye-snake.b", "item.myth.barbarian-between-meals",
        }.Order(), covered.Distinct().Order());

        // CONTROL: the number really is drawn (yellow pixels in the hexagon).
        Assert.True(YellowIn(card, card.Box(card.Card.LevelBox)) > 10);
    }

    [Fact]
    public void Card_PvPBanned_MarkDimmed()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var banned = Pack.First(s => !s.AllowedInPvP);
        var card = Make(banned);
        Assert.True(card.Card.PvpMark.Muted);
        Assert.False(card.Card.PveMark.Muted);          // the card is allowed in PvE: that mark is as bright as ever
        Assert.Equal(Visibility.Visible, card.Card.PvpMark.Visibility);    // dimmed, not left out
        Assert.Equal(CardSignKind.PvPMark, card.Card.PvpMark.Kind);        // and not another kind of mark: nothing struck out

        // Low contrast against the same mark of a card that is allowed.
        var allowed = Make(Pack.First(s => s.AllowedInPvP && s.AllowedInPvE));
        Assert.False(allowed.Card.PvpMark.Muted);
        double dimmed = Contrast(card, card.Card.PvpMark), bright = Contrast(allowed, allowed.Card.PvpMark);
        output.WriteLine($"PvP mark contrast: dimmed {dimmed:0}, bright {bright:0}");
        Assert.True(dimmed < bright * 0.6, $"dimmed {dimmed:0}, bright {bright:0}");

        // The same for the other mode (no card of ours is banned from PvE, so a changed one stands in for it).
        var noPve = Make(Pack.First(s => s.AllowedInPvE && s.AllowedInPvP) with { AllowedInPvE = false });
        Assert.True(noPve.Card.PveMark.Muted);
        Assert.False(noPve.Card.PvpMark.Muted);
        Assert.True(Contrast(noPve, noPve.Card.PveMark) < Contrast(allowed, allowed.Card.PveMark) * 0.6);

        // CONTROL: the bright marks are not dim by a mistake of the measure, and every banned card of the pack is dimmed on the PvP side only.
        Assert.True(bright > 60);
        Assert.All(Pack.Where(s => !s.AllowedInPvP), s => Assert.Equal((false, true), (Make(s).Card.PveMark.Muted, Make(s).Card.PvpMark.Muted)));
    }

    [Fact]
    public void FastPierce_AboveLevelBox()
    {
        var spell = Pack.First(s => s.HurtsAnybody);
        var card = Make(spell, pierce: 0.2);
        Assert.Equal("+20%", card.Card.FastPierce);
        Assert.Equal(Visibility.Visible, card.Card.PierceBox.Visibility);

        // Directly on top of the hexagon: its bottom is not below the hexagon's top, and the two are in one column.
        var (pierce, level) = (card.Box(card.Card.PierceBox), card.Box(card.Card.LevelBox));
        Assert.True(pierce.Bottom <= level.Top + 0.5, $"pierce {pierce}, level box {level}");
        Assert.True(level.Top - pierce.Bottom < 4, $"the pierce box floats {level.Top - pierce.Bottom:0.0} above the level box");
        Assert.InRange(pierce.X + pierce.Width / 2, level.X + level.Width / 2 - 2, level.X + level.Width / 2 + 2);

        // The words stop above it.
        Assert.All(card.Card.Lines, line => Assert.True(card.Box(line).Bottom <= pierce.Top + 0.5));

        // CONTROL: with no pierce there is no box (the hexagon stays where it was), and a card without level has the same column.
        var plain = Make(spell);
        Assert.Equal(Visibility.Collapsed, plain.Card.PierceBox.Visibility);
        Assert.Null(plain.Card.FastPierce);
        Assert.Equal(level, plain.Box(plain.Card.LevelBox));
        var noLevel = Make(Pack.First(s => s.HurtsAnybody && s.Level is null), pierce: 0.2);
        Assert.True(noLevel.Box(noLevel.Card.PierceBox).Bottom <= noLevel.Box(noLevel.Card.LevelBox).Top + 0.5);
    }

    [Fact]
    public void Card_NoLevel_EmptyHexagon()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        var none = Pack.First(s => s.Level is null && s.AllowedInPvP);
        Assert.Null(none.Level);
        var card = Make(none);
        Assert.Equal("", card.Card.LevelBox.Number);                       // no number ...
        Assert.Equal(Visibility.Visible, card.Card.LevelBox.Visibility);   // ... but the hexagon is there
        Assert.True(card.Card.LevelBox.RenderBounds.Width > 20 && card.Card.LevelBox.RenderBounds.Height > 15);
        Assert.False(card.Card.PveMark.Muted || card.Card.PvpMark.Muted);       // the two round marks still say where it may be used
        Assert.Equal(Visibility.Visible, card.Card.PveMark.Visibility);
        Assert.Equal(Visibility.Visible, card.Card.PvpMark.Visibility);
        Assert.Equal(0, YellowIn(card, card.Box(card.Card.LevelBox)));    // nothing is written in it

        // The hexagon is really drawn: its dark field (#34405c) is there, round the middle, and the felt behind the card is not.
        var pixels = card.Pixels();
        var hexagon = card.Box(card.Card.LevelBox);
        int at = ((int)(hexagon.Y + hexagon.Height / 2) * W + (int)(hexagon.X + hexagon.Width / 2)) * 4;
        output.WriteLine($"middle of the empty hexagon: {pixels[at]},{pixels[at + 1]},{pixels[at + 2]}");
        Assert.True(Math.Abs(pixels[at] - 0x34) < 14 && Math.Abs(pixels[at + 1] - 0x40) < 14 && Math.Abs(pixels[at + 2] - 0x5c) < 14, "the field of the empty hexagon");

        // CONTROL: the same measure finds the number on a card that has one, in the same place.
        var withLevel = Make(Pack.Single(s => s.Id == "fire.cinder-strike"));
        Assert.Equal(card.Box(card.Card.LevelBox), withLevel.Box(withLevel.Card.LevelBox));
        Assert.True(YellowIn(withLevel, withLevel.Box(withLevel.Card.LevelBox)) > 10);
    }
}
