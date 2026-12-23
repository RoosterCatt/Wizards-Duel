using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>The fight screen after the playtest of 2026-12-22: gold signs, item cards, a click on yourself, what a minion casts next, a friend's stats. The Linux twin: FightScreenGlTests.</summary>
public sealed class FightScreenTests
{
    private static readonly Seat Me = new(0, 0), Friend = new(0, 1), Foe = new(1, 0);
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Click(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    private static string[] Texts(DependencyObject root) => Sta.Descendants(root).OfType<TextBlock>().Select(t => t.Text).ToArray();
    private static WizardBadge Plate(DuelScreen screen, Seat seat) => Sta.Descendants(screen).OfType<WizardBadge>().Single(b => b.Seat == seat);

    private static void Play(DuelChoices choices, Action<DuelSession, DuelScreen> then) => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, choices);
        var screen = new DuelScreen();
        screen.Begin(session, PlaySpeed.Instant);
        Sta.Layout(screen, 1280, 720);
        Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal), TimeSpan.FromSeconds(30)), screen.InfoText);
        Sta.Layout(screen, 1280, 720);
        then(session, screen);
        screen.Stop();
    });

    // ---- signs ----

    private static Color At(ArenaSign sign, double x, double y)
    {
        var picture = (BitmapSource)SignArt.Picture(sign);
        var one = new byte[4];
        picture.CopyPixels(new Int32Rect((int)((SignArt.Reach + x) * 2), (int)((SignArt.Reach + y) * 2), 1, 1), one, 4, 0);
        return Color.FromArgb(one[3], one[2], one[1], one[0]);
    }

    [Fact]
    public void The_sign_of_a_treasure_card_has_a_gold_border_and_its_number_and_a_protected_one_its_blue_outside_of_that() => Sta.Run(() =>
    {
        var plain = new ArenaSign(SignRing.Head, SignFrame.Coin, null, new[] { "ice" }, true, false);
        var gold = plain with { IsTreasure = true, Number = "30%" };
        static bool IsGold(Color c) => c.A > 200 && c.R > 220 && c.G is > 150 and < 215 && c.B < 90;
        Assert.True(IsGold(At(gold, -27, 0)), At(gold, -27, 0).ToString());
        Assert.False(IsGold(At(plain, -27, 0)), At(plain, -27, 0).ToString());                 // control: the ordinary border is white
        var both = gold with { IsProtected = true };
        Assert.True(IsGold(At(both, -26.5, 0)), At(both, -26.5, 0).ToString());
        Assert.True(At(both, -29, 0).B > 200, At(both, -29, 0).ToString());                    // and the light blue still goes round it
        // The number stands on a dark board at the foot: its left end is dark there, on the plain one it is not.
        Assert.True(At(gold, -23, 23) is { A: > 200, R: < 110 }, At(gold, -23, 23).ToString());
        Assert.False(At(plain, -23, 23) is { A: > 200, R: < 110 }, At(plain, -23, 23).ToString());
    });

    // ---- item cards ----

    [Fact]
    public void An_item_card_is_one_plain_colour_whatever_its_school_and_says_so() => Sta.Run(() =>
    {
        foreach (string id in new[] { "fire.spark", "star.too-much-coffee" })
        {
            var spell = Pack.Spell(id);
            var item = new CardControl();
            item.Update(DisplayModels.Face(new CardView(1, spell, false, true) { IsItem = true }, 50), selected: false);
            Assert.Equal((Color)ColorConverter.ConvertFromString(Palette.ItemCard), Assert.IsType<SolidColorBrush>(item.Background).Color);
            Assert.Equal("Item card", item.Banner);
            Assert.Contains("can not be enchanted", (string)item.ToolTip);
            var plain = new CardControl();
            plain.Update(DisplayModels.Face(new CardView(1, spell, false, true), 50), selected: false);
            Assert.IsNotType<SolidColorBrush>(plain.Background);              // control: the painted colour of its school
            Assert.NotEqual("Item card", plain.Banner);
        }
    });

    // ---- a click on yourself ----

    [Fact]
    public void A_click_on_your_own_wizard_casts_a_card_that_works_on_you()
    {
        var deck = DeckRules.New("mine", "Mine", "fire") with { Cards = new[] { new DeckCard("star.too-much-coffee", 4) } };
        Play(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", Seed = 1, Difficulty = Difficulty.Easy, Level = 100, Decks = new Dictionary<string, Deck> { ["fire"] = deck } }, (session, screen) =>
        {
            screen.TestSelect(session.View.Hand.First(c => c.Spell.Id == "star.too-much-coffee").Id);
            Assert.Contains("click your own wizard", screen.InfoText, StringComparison.Ordinal);
            Assert.Equal(Cursors.Hand, Plate(screen, Me).Cursor);             // it glows as a place to click
            Click(Plate(screen, Foe));
            Assert.True(session.IsChoosing);                                  // control: a click on somebody else casts nothing
            Click(Plate(screen, Me));
            Assert.False(session.IsChoosing);
            Assert.True(Sta.Pump(() => session.View.Player.Effects.Any(e => e.Kind == CombatantEffectKind.Aura), TimeSpan.FromSeconds(30)));
        });
    }

    // ---- what a minion casts next ----

    [Fact]
    public void The_plate_of_your_minion_shows_the_spell_it_casts_next() => Sta.Run(() =>
    {
        var shot = ShotStates.Minions();
        var pet = shot.View.Wizards.First(w => w.Seat.Team == 0 && w.Minion is not null);
        var spell = pet.Minion!.Kind.Ways.SelectMany(w => w).SelectMany(s => s.Spells).First();
        DuelScreen Screen(DuelView view)
        {
            var screen = new DuelScreen();
            screen.ShowSnapshot(view, PlaySpeed.Normal, shot.YourTurn, null, Array.Empty<Seat>(), shot.Info, shot.Log);
            Sta.Layout(screen, 1920, 1040);
            return screen;
        }
        var shown = Plate(Screen(shot.View with { Plans = new[] { new PlanView(pet.Seat, spell, new[] { Foe }) } }), pet.Seat);
        Assert.Equal(spell.Id, shown.ChosenShown?.Spell.Id);
        Assert.Contains($"Casts next: {spell.Name}", Texts((DependencyObject)((ToolTip)shown.ToolTip).Content));
        var quiet = Plate(Screen(shot.View with { Plans = Array.Empty<PlanView>() }), pet.Seat);          // control
        Assert.Null(quiet.ChosenShown);
        Assert.DoesNotContain(Texts((DependencyObject)((ToolTip)quiet.ToolTip).Content), t => t.StartsWith("Casts next", StringComparison.Ordinal));
    });

    // ---- the stats of a friend ----

    private static DuelChoices Two => new() { PlayerSchool = "life", Format = DuelFormat.PvE, SideSize = 2, Seed = 3, Difficulty = Difficulty.Easy };

    [Fact]
    public void A_click_on_the_name_of_a_friend_shows_all_their_stats() => Play(Two, (session, screen) =>
    {
        Assert.Contains("Click the name for all stats.", Texts((DependencyObject)((ToolTip)Plate(screen, Friend).ToolTip).Content));
        Assert.DoesNotContain("Click the name for all stats.", Texts((DependencyObject)((ToolTip)Plate(screen, Foe).ToolTip).Content));
        Click(Plate(screen, Foe));
        Assert.False(screen.StatsShown);                                      // control: the other side keeps its numbers
        Click(Plate(screen, Friend));
        Sta.Layout(screen, 1280, 720);
        Assert.True(screen.StatsShown);
        var stats = session.StatsOf(Friend)!;
        var texts = Texts(screen);
        Assert.Contains(session.View.Wizards.Single(w => w.Seat == Friend).Name, texts);
        Assert.Contains(stats.MaxHealth.ToString(), texts);
        foreach (var row in stats.Schools) foreach (string cell in BackpackPopup.Cells(row)) Assert.Contains(cell, texts);
        screen.CloseCover();
        Assert.False(screen.StatsShown);
        Assert.True(session.IsChoosing);                                      // it costs no turn
    });

    [Fact]
    public void A_picked_card_goes_on_the_friend_whose_name_is_clicked() => Play(Two, (session, screen) =>
    {
        // As before: with a card in your hand that they can take, the name is a target and not a page.
        var heal = session.View.Hand.FirstOrDefault(c => c.CanPay && Targeting.For(session.View, c) is { NeedsChoice: true } o && o.Choices.Contains(Friend));
        Assert.True(heal is not null, string.Join(", ", session.View.Hand.Select(c => $"{c.Spell.Id} {c.CanPay}")));
        screen.TestSelect(heal!.Id);
        Click(Plate(screen, Friend));
        Assert.False(screen.StatsShown);
        Assert.False(session.IsChoosing);
    });
}
