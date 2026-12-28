using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The bar on the bottom edge of every card face (update 0.8.4.2): a blue PvE mark, a hexagon with the card's level, a red PvP mark;
/// a mode the card is not allowed in is dimmed (no cross); Fast PvP's pierce box stands on top of the hexagon.</summary>
public class CardLevelBoxTests
{
    private static IReadOnlyList<Spell> Pack => SampleContent.StarterPack.Spells;

    private static CardControl Make(Spell spell, double pierce = 0, bool canPay = true)
    {
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(1, spell, false, canPay) { FastPierce = pierce }, 50), selected: false);
        card.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
        card.Arrange(new Rect(0, 0, CardControl.CardWidth, CardControl.CardHeight));
        card.UpdateLayout();
        return card;
    }

    private static Rect Box(CardControl card, FrameworkElement part) =>
        part.TransformToAncestor(card).TransformBounds(new Rect(0, 0, part.ActualWidth, part.ActualHeight));

    /// <summary>The card as pixels (B, G, R, A), 96 dpi, one pixel to a unit.</summary>
    private static byte[] Pixels(CardControl card)
    {
        var bitmap = new RenderTargetBitmap((int)CardControl.CardWidth, (int)CardControl.CardHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(card);
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        return pixels;
    }

    private static double Luminance(byte[] pixels, int x, int y)
    {
        int at = (y * (int)CardControl.CardWidth + x) * 4;
        return 0.114 * pixels[at] + 0.587 * pixels[at + 1] + 0.299 * pixels[at + 2];
    }

    /// <summary>How much the middle of a round mark stands out against itself: the span of brightness over its inner half.</summary>
    private static double Contrast(CardControl card, CardSign mark)
    {
        var pixels = Pixels(card);
        var box = Box(card, mark);
        var inner = new Rect(box.X + box.Width / 4, box.Y + box.Height / 4, box.Width / 2, box.Height / 2);
        var lights = Enumerable.Range((int)inner.Left, (int)inner.Width).SelectMany(x => Enumerable.Range((int)inner.Top, (int)inner.Height).Select(y => Luminance(pixels, x, y))).ToArray();
        return lights.Max() - lights.Min();
    }

    /// <summary>Yellow digit pixels (the colour of the level number) inside a box.</summary>
    private static int YellowIn(CardControl card, Rect box)
    {
        var pixels = Pixels(card);
        int count = 0;
        for (int x = (int)box.Left; x < (int)box.Right; x++)
            for (int y = (int)box.Top; y < (int)box.Bottom; y++)
            {
                int at = (y * (int)CardControl.CardWidth + x) * 4;
                if (pixels[at + 2] > 220 && pixels[at + 1] > 190 && pixels[at] < 140) count++;
            }
        return count;
    }

    [Fact]
    public void Card_ShowsLevelBox_WithLevel()
    {
        Sta.Run(() =>
        {
            var cinder = Pack.Single(s => s.Id == "fire.cinder-strike");
            var card = Make(cinder);
            Assert.Equal(10, cinder.Level);
            Assert.Equal("10", card.LevelBox.Number);
            Assert.Equal(Visibility.Visible, card.LevelBox.Visibility);

            // The bar: PvE (blue), the hexagon, PvP (red), left to right on one line on the card's bottom edge, the hexagon in the middle.
            var (pve, level, pvp) = (Box(card, card.PveMark), Box(card, card.LevelBox), Box(card, card.PvpMark));
            Assert.True(pve.Right <= level.Left + 4 && level.Right <= pvp.Left + 4, $"{pve} {level} {pvp}");
            Assert.InRange(level.X + level.Width / 2, CardControl.CardWidth / 2 - 2, CardControl.CardWidth / 2 + 2);
            Assert.InRange(level.Bottom, CardControl.CardHeight - 8, CardControl.CardHeight);
            Assert.All(new[] { pve, pvp }, mark => Assert.InRange(mark.Y + mark.Height / 2, level.Y + level.Height / 2 - 2, level.Y + level.Height / 2 + 2));
            Assert.True(card.NeededHeight() <= CardControl.CardHeight + 0.5);

            // A level of 190 (above the cap of 180) is shown as it is.
            var high = Pack.Single(s => s.Id == "fire.calamari-revenge");
            Assert.Equal(190, high.Level);
            Assert.Equal("190", Make(high).LevelBox.Number);

            // On every card, with and without Fast PvP's pierce: the number is the card's level, and the bar never lies over the words.
            var covered = new List<string>();
            foreach (var spell in Pack)
                foreach (double pierce in new[] { 0, 0.2 })
                {
                    var face = Make(spell, spell.HurtsAnybody ? pierce : 0);
                    Assert.Equal(spell.Level?.ToString() ?? "", face.LevelBox.Number);
                    double top = Box(face, face.LevelBox).Top - (face.PierceBox.Visibility == Visibility.Visible ? Box(face, face.PierceBox).Height : 0);
                    if (face.PierceCoversWords) covered.Add(spell.Id);
                    else foreach (var line in face.Lines) Assert.True(Box(face, line).Bottom <= top + 0.5, $"{spell.Id}: a line of words reaches {Box(face, line).Bottom:0.0}, the bar starts at {top:0.0}");
                    Assert.True(face.NeededHeight() <= CardControl.CardHeight + 0.5, $"{spell.Id} pierce {pierce}: needs {face.NeededHeight():0.0}");
                }

            // Only the nine cards with the most words (eight versions and an item card) cannot keep their words clear of the pierce box; the box covers their last line.
            Assert.Equal(new[]
            {
                "fire.caldera-tortoise.b", "fire.hot-coal-forecast.b", "fire.rocket-nobody-ordered.b", "fire.rocket-with-a-delay.b",
                "life.butterfly-effect.b", "life.gorilla-lost-the-crown.b", "life.wildbloom-burst.b", "balance.tie-dye-snake.b", "item.myth.barbarian-between-meals",
            }.Order(), covered.Order());

            // CONTROL: the number really is drawn (yellow pixels in the hexagon), and a card with no level has none there.
            Assert.True(YellowIn(card, Box(card, card.LevelBox)) > 10);
        });
    }

    [Fact]
    public void Card_PvPBanned_MarkDimmed()
    {
        Sta.Run(() =>
        {
            using var _ = Sta.OldLook();                 // the paint of its marks
            var banned = Pack.First(s => !s.AllowedInPvP);
            var card = Make(banned);
            Assert.True(card.PvpMark.Muted);
            Assert.False(card.PveMark.Muted);          // the card is allowed in PvE: that mark is as bright as ever
            Assert.Equal(Visibility.Visible, card.PvpMark.Visibility);    // dimmed, not left out
            Assert.Equal(CardSignKind.PvPMark, card.PvpMark.Kind);        // and not another kind of mark: nothing struck out

            // Low contrast against the same mark of a card that is allowed.
            var allowed = Make(Pack.First(s => s.AllowedInPvP && s.AllowedInPvE));
            Assert.False(allowed.PvpMark.Muted);
            double dimmed = Contrast(card, card.PvpMark), bright = Contrast(allowed, allowed.PvpMark);
            Assert.True(dimmed < bright * 0.6, $"dimmed {dimmed:0}, bright {bright:0}");

            // The same for the other mode (no card of ours is banned from PvE, so a changed one stands in for it).
            var noPve = Make(Pack.First(s => s.AllowedInPvE && s.AllowedInPvP) with { AllowedInPvE = false });
            Assert.True(noPve.PveMark.Muted);
            Assert.False(noPve.PvpMark.Muted);
            Assert.True(Contrast(noPve, noPve.PveMark) < Contrast(allowed, allowed.PveMark) * 0.6);

            // CONTROL: the bright marks are not dim by a mistake of the measure, and every banned card of the pack is dimmed on the PvP side only.
            Assert.True(bright > 60);
            Assert.All(Pack.Where(s => !s.AllowedInPvP), s => Assert.Equal((false, true), (Make(s).PveMark.Muted, Make(s).PvpMark.Muted)));
        });
    }

    [Fact]
    public void FastPierce_AboveLevelBox()
    {
        Sta.Run(() =>
        {
            var spell = Pack.First(s => s.HurtsAnybody);
            var card = Make(spell, pierce: 0.2);
            Assert.Equal("+20%", card.FastPierce);
            Assert.Equal(Visibility.Visible, card.PierceBox.Visibility);

            // Directly on top of the hexagon: its bottom is not below the hexagon's top, and the two are in one column.
            var (pierce, level) = (Box(card, card.PierceBox), Box(card, card.LevelBox));
            Assert.True(pierce.Bottom <= level.Top + 0.5, $"pierce {pierce}, level box {level}");
            Assert.True(level.Top - pierce.Bottom < 4, $"the pierce box floats {level.Top - pierce.Bottom:0.0} above the level box");
            Assert.InRange(pierce.X + pierce.Width / 2, level.X + level.Width / 2 - 2, level.X + level.Width / 2 + 2);

            // The words stop above it.
            Assert.All(card.Lines, line => Assert.True(Box(card, line).Bottom <= pierce.Top + 0.5));

            // CONTROL: with no pierce there is no box (the hexagon stays where it was), and a card without level has the same column.
            var plain = Make(spell);
            Assert.Equal(Visibility.Collapsed, plain.PierceBox.Visibility);
            Assert.Null(plain.FastPierce);
            Assert.Equal(level, Box(plain, plain.LevelBox));
            var noLevel = Make(Pack.First(s => s.HurtsAnybody && s.Level is null), pierce: 0.2);
            Assert.True(Box(noLevel, noLevel.PierceBox).Bottom <= Box(noLevel, noLevel.LevelBox).Top + 0.5);
        });
    }

    [Fact]
    public void Card_NoLevel_EmptyHexagon()
    {
        Sta.Run(() =>
        {
            var none = Pack.First(s => s.Level is null && s.AllowedInPvP);
            Assert.Null(none.Level);
            var card = Make(none);
            Assert.Equal("", card.LevelBox.Number);                       // no number ...
            Assert.Equal(Visibility.Visible, card.LevelBox.Visibility);   // ... but the hexagon is there
            Assert.True(card.LevelBox.ActualWidth > 20 && card.LevelBox.ActualHeight > 15);
            Assert.False(card.PveMark.Muted || card.PvpMark.Muted);       // the two round marks still say where it may be used
            Assert.Equal(Visibility.Visible, card.PveMark.Visibility);
            Assert.Equal(Visibility.Visible, card.PvpMark.Visibility);
            Assert.Equal(0, YellowIn(card, Box(card, card.LevelBox)));    // nothing is written in it

            // CONTROL: the same measure finds the number on a card that has one, in the same place.
            var withLevel = Make(Pack.Single(s => s.Id == "fire.cinder-strike"));
            Assert.Equal(Box(card, card.LevelBox), Box(withLevel, withLevel.LevelBox));
            Assert.True(YellowIn(withLevel, Box(withLevel, withLevel.LevelBox)) > 10);
        });
    }
}
