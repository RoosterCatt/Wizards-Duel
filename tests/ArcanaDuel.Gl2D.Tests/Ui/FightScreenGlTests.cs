using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Gl2D.Ui;
using ArcanaDuel.Play;
using ArcanaDuel.Render.Draw2D;
using ArcanaDuel.Render.Windowing;

namespace ArcanaDuel.Gl2D.Tests.Ui;

/// <summary>The fight screen after the playtest of 2026-12-22, in the Linux game: gold signs, item cards, a click on yourself, what a minion casts next, a friend's stats. The Windows twin: FightScreenTests.</summary>
public sealed class FightScreenGlTests
{
    private static readonly Seat Me = new(0, 0), Friend = new(0, 1), Foe = new(1, 0);
    private static ContentPack Pack => SampleContent.StarterPack;

    private static IEnumerable<Element> All(Element e) => e.VisualChildren.SelectMany(All).Prepend(e);
    private static string[] Texts(Element root) => Seen.Words(root).ToArray();

    // ---- signs ----

    private static (int R, int G, int B, int A) At(ArenaSign sign, double x, double y)
    {
        const int side = 144;
        var img = Draw2DSurface.RenderRgba(side, side, c => SignArt.DrawAt(new DrawingContext(c, UiFonts.Lato(), new DrawResources()), sign, new Point(side / 2, side / 2), side / 2));
        int i = ((int)((SignArt.Reach + y) * 2) * side + (int)((SignArt.Reach + x) * 2)) * 4;
        return (img[i], img[i + 1], img[i + 2], img[i + 3]);
    }

    [Fact]
    public void The_sign_of_a_treasure_card_has_a_gold_border_and_its_number_and_a_protected_one_its_blue_outside_of_that()
    {
        var plain = new ArenaSign(SignRing.Head, SignFrame.Coin, null, new[] { "ice" }, true, false);
        var gold = plain with { IsTreasure = true, Number = "30%" };
        static bool IsGold((int R, int G, int B, int A) c) => c.A > 200 && c.R > 220 && c.G is > 150 and < 215 && c.B < 90;
        Assert.True(IsGold(At(gold, -27, 0)), At(gold, -27, 0).ToString());
        Assert.False(IsGold(At(plain, -27, 0)), At(plain, -27, 0).ToString());                 // control: the ordinary border is white
        var both = gold with { IsProtected = true };
        Assert.True(IsGold(At(both, -26.5, 0)), At(both, -26.5, 0).ToString());
        Assert.True(At(both, -29, 0).B > 200, At(both, -29, 0).ToString());                    // and the light blue still goes round it
        Assert.True(At(gold, -23, 23) is { A: > 200, R: < 110 }, At(gold, -23, 23).ToString());       // the dark board of the number
        Assert.False(At(plain, -23, 23) is { A: > 200, R: < 110 }, At(plain, -23, 23).ToString());
    }

    // ---- item cards ----

    [Fact]
    public void An_item_card_is_one_plain_colour_whatever_its_school_and_says_so()
    {
        using var look = Seen.OldLook();          // the paint of the old look; NewLookPaintGlTests has the new one
        foreach (string id in new[] { "fire.spark", "star.too-much-coffee" })
        {
            var spell = Pack.Spell(id);
            var item = new CardControl();
            item.Update(DisplayModels.Face(new CardView(1, spell, false, true) { IsItem = true }, 50), selected: false);
            Assert.Null(item.Fill);                                            // no painted streaks
            Assert.Equal(Color.Parse(Palette.ItemCard), Assert.IsType<SolidColorBrush>(item.Background).Color);
            Assert.Equal("Item card", item.Banner);
            Assert.Contains("can not be enchanted", item.ToolTip!.ToString()!, StringComparison.Ordinal);
            var plain = new CardControl();
            plain.Update(DisplayModels.Face(new CardView(1, spell, false, true), 50), selected: false);
            Assert.NotNull(plain.Fill);                                        // control: the painted colour of its school
            Assert.NotEqual("Item card", plain.Banner);
            item.Update(DisplayModels.Face(new CardView(1, spell, false, true), 50), selected: false);
            Assert.True(item.Fill is not null && item.Background is SolidColorBrush { Color.A: 0 });     // the same card control shown again for an ordinary card
        }
    }

    // ---- the screen with a duel in it ----

    private static void Play(DuelChoices choices, Action<DuelSession, DuelScreen, Action<Seat>, Func<Func<bool>, bool>> then)
    {
        using var session = DuelSession.Start(Pack, choices);
        var screen = new DuelScreen();
        var host = new UiHost { Root = screen };
        host.Layout(1280, 720);
        screen.Begin(session, PlaySpeed.Instant);
        bool Until(Func<bool> done)
        {
            var wall = System.Diagnostics.Stopwatch.StartNew();
            while (!done())
            {
                if (wall.Elapsed.TotalSeconds > 30) return false;
                host.Tick(1 / 60.0);
                Thread.Sleep(1);
            }
            host.Layout(1280, 720);
            return true;
        }
        void ClickName(Seat seat)
        {
            host.Layout(1280, 720);
            var r = HoverTip.OnScreen(screen.Circle.PlateOf(seat)!.Plate.View);
            var (x, y) = ((int)(r.X + r.Width / 2), (int)(r.Y + r.Height / 2));
            host.Dispatch(new WindowEvent(WindowEventKind.MouseMove, x, y));
            host.Dispatch(new WindowEvent(WindowEventKind.MouseDown, x, y, Button: MouseButton.Left));
            host.Dispatch(new WindowEvent(WindowEventKind.MouseUp, x, y, Button: MouseButton.Left));
            host.Layout(1280, 720);
        }
        Assert.True(Until(() => session.IsChoosing && screen.InputShown), screen.InfoText);
        try { then(session, screen, ClickName, Until); } finally { screen.Stop(); }
    }

    private static void Pick(DuelSession session, DuelScreen screen, CardView card)
    {
        int slot = session.View.Hand.ToList().FindIndex(c => c.Id == card.Id);
        screen.OwnerHost!.Dispatch(new WindowEvent(WindowEventKind.TextInput, Char: (char)('1' + slot)));
        Assert.Equal(card.Id, screen.SelectedCard);
    }

    [Fact]
    public void A_click_on_your_own_wizard_casts_a_card_that_works_on_you()
    {
        var deck = DeckRules.New("mine", "Mine", "fire") with { Cards = new[] { new DeckCard("star.too-much-coffee", 4) } };
        Play(new DuelChoices { PlayerSchool = "fire", OpponentSchool = "ice", Seed = 1, Difficulty = Difficulty.Easy, Level = 100, Decks = new Dictionary<string, Deck> { ["fire"] = deck } }, (session, screen, click, until) =>
        {
            Pick(session, screen, session.View.Hand.First(c => c.Spell.Id == "star.too-much-coffee"));
            Assert.Contains("click your own wizard", screen.InfoText, StringComparison.Ordinal);
            click(Foe);
            Assert.True(session.IsChoosing);                                   // control: a click on somebody else casts nothing
            click(Me);
            Assert.False(session.IsChoosing);
            Assert.True(until(() => session.View.Player.Effects.Any(e => e.Kind == CombatantEffectKind.Aura)));
        });
    }

    // ---- what a minion casts next ----

    [Fact]
    public void The_plate_of_your_minion_shows_the_spell_it_casts_next()
    {
        var shot = ShotStates.Minions();
        var pet = shot.View.Wizards.First(w => w.Seat.Team == 0 && w.Minion is not null);
        var spell = pet.Minion!.Kind.Ways.SelectMany(w => w).SelectMany(s => s.Spells).First();
        WizardBadge Plate(DuelView view)
        {
            var screen = new DuelScreen();
            screen.ShowSnapshot(view, PlaySpeed.Normal, shot.YourTurn, null, Array.Empty<Seat>(), shot.Info, shot.Log);
            new UiHost { Root = screen }.Layout(1920, 1040);
            return screen.Circle.PlateOf(pet.Seat)!;
        }
        var shown = Plate(shot.View with { Plans = new[] { new PlanView(pet.Seat, spell, new[] { Foe }) } });
        Assert.Equal(spell.Id, shown.ChosenShown?.Spell.Id);
        Assert.Contains($"Casts next: {spell.Name}", shown.ToolTip!.ToString()!, StringComparison.Ordinal);
        var quiet = Plate(shot.View with { Plans = Array.Empty<PlanView>() });          // control
        Assert.Null(quiet.ChosenShown);
        Assert.DoesNotContain("Casts next", quiet.ToolTip!.ToString()!, StringComparison.Ordinal);
    }

    // ---- the stats of a friend ----

    private static DuelChoices Two => new() { PlayerSchool = "life", Format = DuelFormat.PvE, SideSize = 2, Seed = 3, Difficulty = Difficulty.Easy };

    [Fact]
    public void A_click_on_the_name_of_a_friend_shows_all_their_stats() => Play(Two, (session, screen, click, _) =>
    {
        Assert.Contains("Click the name for all stats.", screen.Circle.PlateOf(Friend)!.ToolTip!.ToString()!, StringComparison.Ordinal);
        Assert.DoesNotContain("Click the name for all stats.", screen.Circle.PlateOf(Foe)!.ToolTip!.ToString()!, StringComparison.Ordinal);
        click(Foe);
        Assert.False(screen.StatsShown);                                       // control: the other side keeps its numbers
        click(Friend);
        Assert.True(screen.StatsShown);
        var stats = session.StatsOf(Friend)!;
        var texts = Texts(screen);
        Assert.Contains(session.View.Wizards.Single(w => w.Seat == Friend).Name, texts);
        Assert.Contains(stats.MaxHealth.ToString(), texts);
        foreach (var row in stats.Schools) foreach (string cell in BackpackPopup.Cells(row)) Assert.Contains(cell, texts);
        screen.OwnerHost!.Dispatch(new WindowEvent(WindowEventKind.KeyDown, Key: Key.Escape));
        Assert.False(screen.StatsShown);
        Assert.True(session.IsChoosing);                                       // it costs no turn
    });

    [Fact]
    public void A_picked_card_goes_on_the_friend_whose_name_is_clicked() => Play(Two, (session, screen, click, _) =>
    {
        var heal = session.View.Hand.FirstOrDefault(c => c.CanPay && Targeting.For(session.View, c) is { NeedsChoice: true } o && o.Choices.Contains(Friend));
        Assert.True(heal is not null, string.Join(", ", session.View.Hand.Select(c => $"{c.Spell.Id} {c.CanPay}")));
        Pick(session, screen, heal!);
        click(Friend);
        Assert.False(screen.StatsShown);
        Assert.False(session.IsChoosing);
    });
}
