using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.IO;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The drawn card: every card of the pack laid out for real, then measured. Round 1 item D and round 2 item 5.</summary>
public class CardTests
{
    private static IReadOnlyList<Spell> Pack => SampleContent.StarterPack.Spells;

    private static CardControl Make(Spell spell, bool canPay = true, bool treasure = false, bool selected = false)
    {
        var card = new CardControl();
        card.Update(DisplayModels.Face(new CardView(1, spell, treasure, canPay), 50), selected);
        card.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
        card.Arrange(new Rect(0, 0, CardControl.CardWidth, CardControl.CardHeight));
        card.UpdateLayout();
        return card;
    }

    private static IEnumerable<TextBlock> Texts(DependencyObject root) => Sta.Descendants(root).OfType<TextBlock>();

    private static Rect Box(CardControl card, FrameworkElement part) =>
        part.TransformToAncestor(card).TransformBounds(new Rect(0, 0, part.ActualWidth, part.ActualHeight));

    private static FrameworkElement TitleOf(CardControl card) => Sta.Descendants(card).OfType<OutlineText>().Single(t => t.Text == card.Title);

    [Fact]
    public void Every_title_in_the_pack_fits_in_the_header_above_the_signs()
    {
        Sta.Run(() =>
        {
            Assert.True(Pack.Count >= 100);
            var problems = new List<string>();
            foreach (var spell in Pack)
            {
                var card = Make(spell);
                Assert.Equal(spell.Name, card.Title);
                var box = Box(card, TitleOf(card));
                if (box.Left < 4 || box.Right > CardControl.CardWidth - 4 || box.Top < 0) problems.Add($"{spell.Name}: title outside the card, {box}");
                if (box.Bottom > Box(card, card.Cost).Top + 5) problems.Add($"{spell.Name}: title runs into the pip sign");
                if (card.TitleSize < 12) problems.Add($"{spell.Name}: title text below 12 ({card.TitleSize})");
                if (!CardControl.TitleFits(spell.Name, card.TitleSize)) problems.Add($"{spell.Name}: does not fit at {card.TitleSize}");
            }
            Assert.True(problems.Count == 0, string.Join("\n", problems));
            // Control: a name that cannot fit is noticed.
            Assert.False(CardControl.TitleFits("A Very Long Name That Nobody Would Ever Give To A Card", 12));
        });
    }

    [Fact]
    public void The_signs_stand_in_their_corners_and_never_on_each_other()
    {
        Sta.Run(() =>
        {
            foreach (var spell in Pack)
                foreach (bool treasure in new[] { false, true })
                {
                    var card = Make(spell, treasure: treasure);
                    var signs = Sta.Descendants(card).OfType<CardSign>().Where(s => s.Visibility == Visibility.Visible).Select(s => (s.Kind, Box: Box(card, s))).ToArray();
                    Rect Of(CardSignKind kind) => signs.Single(s => s.Kind == kind).Box;
                    Assert.True(Of(CardSignKind.Pips).Right < 60 && Of(CardSignKind.Accuracy).Right < 60, spell.Name);
                    Assert.True(Of(CardSignKind.Ring).Left > 116 && Of(CardSignKind.Kind).Left > 116, spell.Name);
                    Assert.True(Of(CardSignKind.Pips).Top < Of(CardSignKind.Accuracy).Top && Of(CardSignKind.Ring).Top < Of(CardSignKind.Kind).Top, spell.Name);
                    foreach (var a in signs)
                    {
                        double over = ArcanaDuel.Art.NewLook.On ? 4 : 0;          // a stuck-on sign may look over the edge
                        Assert.True(a.Box.Left >= -over && a.Box.Right <= CardControl.CardWidth + over, $"{spell.Name}: {a}");
                        foreach (var b in signs.Where(b => b.Kind > a.Kind))
                        {
                            var both = Rect.Intersect(a.Box, b.Box);
                            Assert.True(both.IsEmpty || both.Height <= 5 || both.Width <= 5, $"{spell.Name}: {a} and {b}");
                        }
                    }
                }
        });
    }

    [Fact]
    public void School_pips_stand_between_the_cost_and_the_school()
    {
        Sta.Run(() =>
        {
            var plain = Pack.First(s => s.IsDamaging);
            Assert.Empty(Make(plain with { SchoolPips = Array.Empty<string>() }).SchoolPips.Children);
            var card = Make(plain with { SchoolPips = new[] { "fire", "ice", "life" } }, canPay: false);
            Assert.Equal(3, card.SchoolPips.Children.Count);
            var row = Box(card, card.SchoolPips);
            var ring = Sta.Descendants(card).OfType<CardSign>().Single(s => s.Kind == CardSignKind.Ring);
            Assert.True(row.Left >= Box(card, card.Cost).Right - 10 && row.Right <= Box(card, ring).Left, $"{row}");
        });
    }

    [Fact]
    public void Every_card_has_all_its_words_inside_the_card()
    {
        Sta.Run(() =>
        {
            var tooTall = Pack.Select(s => (s.Name, Need: Make(s).NeededHeight())).Where(x => x.Need > CardControl.CardHeight + 0.5).ToList();
            Assert.True(tooTall.Count == 0, string.Join("\n", tooTall.Select(x => $"{x.Name}: needs {x.Need:0} of {CardControl.CardHeight}")));

            // Treasure banner takes room too.
            var treasure = Pack.Select(s => (s.Name, Need: Make(s, treasure: true).NeededHeight())).Where(x => x.Need > CardControl.CardHeight + 0.5).ToList();
            Assert.True(treasure.Count == 0, string.Join("\n", treasure.Select(x => $"{x.Name} (treasure): needs {x.Need:0}")));
        });
    }

    [Fact]
    public void The_signs_say_the_cost_the_accuracy_the_level_and_where_the_card_may_be_used()
    {
        Sta.Run(() =>
        {
            foreach (var spell in Pack)
            {
                var card = Make(spell);
                Assert.Equal(spell.IsX ? "X" : spell.PipCost.ToString(), card.Cost.Number);
                Assert.Equal($"{(int)Math.Round(spell.Accuracy * 100)}%", card.Accuracy.Number);

                // The bar on the bottom edge: both round marks always there, the one of a mode the card is not allowed in dimmed (never struck out),
                // and the level in the hexagon (nothing when the card has none).
                Assert.Equal((CardSignKind.PvEMark, CardSignKind.LevelBox, CardSignKind.PvPMark), (card.PveMark.Kind, card.LevelBox.Kind, card.PvpMark.Kind));
                Assert.Equal((!spell.AllowedInPvE, !spell.AllowedInPvP), (card.PveMark.Muted, card.PvpMark.Muted));
                Assert.Equal(spell.Level?.ToString() ?? "", card.LevelBox.Number);

                // Nothing of it is said again in the words.
                var words = string.Join("|", Texts(card).Select(t => t.Text));
                Assert.DoesNotContain("PvP", words);
                Assert.DoesNotContain("accuracy|", words + "|", StringComparison.Ordinal);
            }
            Assert.Contains(Pack, s => !s.AllowedInPvP);      // both kinds of mark were really looked at
            Assert.Contains(Pack, s => s is { AllowedInPvP: true, PvPLevel: > 1 and <= 50 });
            Assert.Contains(Pack, s => s is { AllowedInPvP: true, PvPLevel: > 50 });
            Assert.Contains(Pack, s => s.Level is null);      // and a card with no level
        });
    }

    [Fact]
    public void A_card_that_cannot_be_paid_for_loses_colour_and_has_a_red_pip_number_and_no_sheet_over_it()
    {
        Sta.Run(() =>
        {
            using var _ = Sta.OldLook();                 // the brushes of its parts
            var spell = Pack.First(s => s.SchoolId == "fire" && s.PipCost >= 2);
            var ok = Make(spell);
            var dim = Make(spell, canPay: false);

            Assert.Equal(1.0, dim.Opacity);
            Assert.Equal(1.0, ok.Opacity);
            var red = (Color)ColorConverter.ConvertFromString(CardControl.CannotPay);
            Assert.Equal(red, dim.Cost.NumberColour);
            Assert.NotEqual(red, ok.Cost.NumberColour);

            // Less colour: the frame is greyer than the real school colour, by saturation.
            static double Saturation(Color c)
            {
                double max = Math.Max(c.R, Math.Max(c.G, c.B)), min = Math.Min(c.R, Math.Min(c.G, c.B));
                return max == 0 ? 0 : (max - min) / max;
            }
            Assert.True(Saturation(((SolidColorBrush)dim.BorderBrush).Color) < 0.6 * Saturation(((SolidColorBrush)ok.BorderBrush).Color));

            // No sheet laid over it: the colour is lowered in the card's own parts, and nothing in the tree is a translucent cover.
            Assert.DoesNotContain(Sta.Descendants(dim).OfType<Border>(), x => x.Background is SolidColorBrush { Color.A: > 0 and < 255 });
            Assert.DoesNotContain(Sta.Descendants(dim).OfType<System.Windows.Shapes.Rectangle>(), _ => true);
            Assert.DoesNotContain(Sta.Descendants(dim).OfType<UIElement>(), x => x.Opacity < 1.0);
        });
    }

    [Fact]
    public void Empty_slot_is_a_faint_outline_the_size_and_line_of_a_card_with_no_words()
    {
        Sta.Run(() =>
        {
            var slot = CardControl.EmptySlot();
            var card = Make(Pack[0]);
            Assert.Equal(card.Width, slot.Width);
            Assert.Equal(card.Height, slot.Height);
            if (!ArcanaDuel.Art.NewLook.On) Assert.Equal(card.BorderThickness, slot.BorderThickness);          // a painted card has no border of its own
            if (!ArcanaDuel.Art.NewLook.On) Assert.Equal(card.CornerRadius, slot.CornerRadius);
            if (!ArcanaDuel.Art.NewLook.On) Assert.Null(slot.Child);          // there its outline is a drawing
            Assert.Empty(Texts(slot));
            // Faint: the slot's colour is darker and less bright than paper; it does not fill with colour.
            Assert.True(slot.Background is not SolidColorBrush { Color.A: > 0 });
        });
    }

    [Fact]
    public void Treasure_card_carries_a_banner_and_the_cards_are_larger()
    {
        Sta.Run(() =>
        {
            var heal = Pack.First(s => s.SchoolId == "life");
            static bool Shown(TextBlock t) => ((UIElement)VisualTreeHelper.GetParent(t)).Visibility == Visibility.Visible;
            Assert.Contains(Texts(Make(heal, treasure: true)), t => t.Text == "Treasure" && Shown(t));
            Assert.DoesNotContain(Texts(Make(heal)), t => t.Text == "Treasure" && Shown(t));
            // "Larger": a hand of seven is about 270 px tall at 1920x1080 (was 172+).
            Assert.InRange(CardControl.CardHeight, 255, 290);
            Assert.True(7 * (CardControl.CardWidth + 8) < 1920);
        });
    }

    [Fact]
    public void Card_figures_are_lining()
    {
        Sta.Run(() =>
        {
            var card = Make(Pack.First(s => s.PipCost >= 2));
            Assert.Equal("Trebuchet MS", Theme.Heading.Source.Split(',')[0]);      // the signs' numbers: this face has lining figures of its own
            Assert.Contains(card.Lines, l => l.Text.Any(char.IsDigit));      // and so do the lines, which are set in the same face
            Assert.DoesNotContain(Texts(card), t => t.Text.Any(char.IsDigit));
        });
    }

    [Fact]
    public void Log_lines_use_lining_figures()
    {
        Sta.Run(() =>
        {
            var line = new LogLine(new[]
            {
                new LogPart("Bryn Frostvar", LogRole.EnemyName), new LogPart(" takes "), new LogPart("418", LogRole.Damage),
                new LogPart(" Fire damage. 110 over time."),
            });
            var tb = LogPanel.Render(line);
            Assert.Equal(FontNumeralStyle.Lining, Typography.GetNumeralStyle(tb));
            Assert.Equal(TextWrapping.Wrap, tb.TextWrapping);
            Assert.Contains("418", string.Concat(tb.Inlines.OfType<Run>().Select(r => r.Text)));

            var panel = new LogPanel();
            panel.Append(new[] { line });
            Assert.All(Texts(panel).Where(t => t.Text.Any(char.IsDigit) || t.Inlines.Count > 0),
                t => Assert.Equal(FontNumeralStyle.Lining, Typography.GetNumeralStyle(t)));
        });
    }

    [Fact]
    public void The_card_sheet_renders_one_png_with_every_card()
    {
        Sta.Run(() =>
        {
            string folder = Path.Combine(Path.GetTempPath(), "arcanaduel-cardsheet-" + Guid.NewGuid().ToString("N"));
            try
            {
                Assert.Equal(0, CardSheet.Run(folder));
                var file = new FileInfo(Path.Combine(folder, "card-sheet.png"));
                Assert.True(file.Exists);
                Assert.True(file.Length > 100_000);
                Assert.Single(Directory.GetFiles(folder));

                var sheet = CardSheet.Build();
                sheet.Measure(new Size(1700, double.PositiveInfinity));
                sheet.Arrange(new Rect(sheet.DesiredSize));
                sheet.UpdateLayout();
                int cards = Sta.Descendants(sheet).OfType<CardControl>().Count();
                int wild = ArcanaDuel.Art.NewLook.On ? DisplayModels.NewLookStates(Pack, Pack.First()).Count() : 0;
                Assert.Equal(Pack.Count + 4 + 7 + SampleContent.StarterPack.BossSpells.Count + wild, cards);   // every card, plus four sample states (the fifth is the empty slot), the seven that others turn into and the spells only bosses have

                string? keep = Environment.GetEnvironmentVariable("ARCANADUEL_CARDSHEET_OUT");
                if (!string.IsNullOrEmpty(keep))
                {
                    Directory.CreateDirectory(keep);
                    File.Copy(file.FullName, Path.Combine(keep, "card-sheet.png"), overwrite: true);
                }
            }
            finally { try { Directory.Delete(folder, true); } catch (IOException) { } }
        });
    }

    /// <summary>A card that can not be cast for want of mana says so on itself, not only in the hover text (playtest of 0.8.4.4). Other reasons stay as they are.</summary>
    [Fact]
    public void A_card_that_lacks_only_mana_says_so_on_the_card()
    {
        Sta.Run(() =>
        {
            var spell = Pack.First(s => s.IsDamaging);
            CardControl Of(CardView view)
            {
                var card = new CardControl();
                card.Update(DisplayModels.Face(view, 50), false);
                card.Measure(new Size(CardControl.CardWidth, CardControl.CardHeight));
                card.Arrange(new Rect(0, 0, CardControl.CardWidth, CardControl.CardHeight));
                card.UpdateLayout();
                return card;
            }
            var card = Of(new CardView(1, spell, false, false) { TooLittleMana = true });
            var words = Texts(card).Single(t => t.Text == WhyNot.NotEnoughMana);
            Assert.True(words.IsVisible || words.ActualWidth > 0, "drawn");
            var box = Box(card, words);
            Assert.True(box.Left >= 8 && box.Right <= CardControl.CardWidth - 8, $"inside the card, {box}");
            foreach (var sign in Sta.Descendants(card).OfType<CardSign>().Where(s => s.Visibility == Visibility.Visible))
                Assert.False(box.IntersectsWith(Box(card, sign)), $"{box} covers the {sign.Kind} sign");
            // CONTROLS: pips missing, a card that can be cast, and a card that is only for fusing say nothing of mana.
            foreach (var view in new[] { new CardView(1, spell, false, false), new CardView(1, spell, false, true), new CardView(1, spell, false, false) { TooLittleMana = true, OnlyForFusing = true } })
                Assert.DoesNotContain(Texts(Of(view)), t => t.Text == WhyNot.NotEnoughMana && ((FrameworkElement)t.Parent).Visibility == Visibility.Visible);
            // A card that was short of mana and then is not loses the words.
            card.Update(DisplayModels.Face(new CardView(1, spell, false, true), 50), false);
            Assert.DoesNotContain(Texts(card), t => t.Text == WhyNot.NotEnoughMana && ((FrameworkElement)t.Parent).Visibility == Visibility.Visible);
        });
    }
}
