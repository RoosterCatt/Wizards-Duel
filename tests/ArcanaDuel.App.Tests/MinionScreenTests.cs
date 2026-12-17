using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Minions on the 2D screen: where they stand, what their plate says, how they are picked, and that the end does not count them.</summary>
public sealed class MinionScreenTests
{
    private static readonly Seat Me = new(0, 0), Pet = new(0, 1);
    private static ContentPack Pack => SampleContent.StarterPack;

    private static void Click(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    private static CardControl Card(DuelScreen screen, DuelSession s, string id) =>
        Sta.Descendants(screen).OfType<CardControl>().First(c => c.CardId == s.View.Hand.First(h => h.Spell.Id == id).Id);

    private static string[] Texts(DependencyObject root) => Sta.Descendants(root).OfType<TextBlock>().Select(t => t.Text).ToArray();

    private static void Play((string Id, int Copies)[] cards, Action<DuelSession, DuelScreen> then) => Sta.Run(() =>
    {
        var deck = DeckRules.New("mine", "Mine", "myth") with { Cards = cards.Select(c => new DeckCard(c.Id, c.Copies)).ToArray() };
        using var session = DuelSession.Start(Pack, new DuelChoices
        {
            PlayerSchool = "myth", OpponentSchool = "ice", Format = DuelFormat.PvPAlternating, Seed = 1, Difficulty = Difficulty.Easy, Level = 100,
            Decks = new Dictionary<string, Deck> { ["myth"] = deck },
        });
        var screen = new DuelScreen();
        screen.Begin(session, PlaySpeed.Instant);
        Sta.Layout(screen, 1280, 720);
        MyTurn(session, screen);
        then(session, screen);
        screen.Stop();
    });

    private static void MyTurn(DuelSession session, DuelScreen screen)
    {
        Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal), TimeSpan.FromSeconds(30)), screen.InfoText);
        Sta.Layout(screen, 1280, 720);
    }

    [Fact]
    public void The_mouse_on_a_minion_shows_a_Spells_button_that_opens_its_spells_as_cards() =>
        Play([("myth.cardboard-robot", 4), ("myth.duct-tape", 3)], (session, screen) =>
        {
            Click(Card(screen, session, "myth.cardboard-robot"));
            Sta.Descendants(screen).OfType<CombatButton>().First(b => b.Text == "Cast").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(Sta.Pump(() => session.View.Wizards.Any(w => w.Seat == Pet), TimeSpan.FromSeconds(30)));
            MyTurn(session, screen);
            var plate = Sta.Descendants(screen).OfType<WizardBadge>().Single(b => b.Seat == Pet);
            var wizard = Sta.Descendants(screen).OfType<WizardBadge>().Single(b => b.Seat == session.Own);
            Assert.False(plate.SpellsShown);
            plate.FigureHovered = true;                      // the mouse on its figure
            wizard.FigureHovered = true;
            Assert.True(plate.SpellsShown);
            Assert.False(wizard.SpellsShown);                // control: a wizard has no such button
            Assert.False(screen.MinionSpellsShown);
            plate.AskSpells();
            Sta.Layout(screen, 1280, 720);
            Assert.True(screen.MinionSpellsShown);
            var shown = Sta.Descendants(screen).OfType<CardControl>().Where(c => !c.IsHitTestVisible).ToArray();
            Assert.Contains(shown, c => c.Title == "Bonk");
            plate.FigureHovered = false;
            Assert.False(plate.SpellsShown);
        });

    [Fact]
    public void A_minion_gets_a_figure_and_a_plate_and_goes_again() =>
        Play([("myth.cardboard-robot", 4), ("myth.duct-tape", 3)], (session, screen) =>
        {
            Click(Card(screen, session, "myth.duct-tape"));
            Assert.Equal("Duct Tape: You have no minion", screen.InfoText);
            Click(Card(screen, session, "myth.cardboard-robot"));
            Assert.StartsWith("Ready to cast Cardboard Robot", screen.InfoText, StringComparison.Ordinal);
            Sta.Descendants(screen).OfType<CombatButton>().First(b => b.Text == "Cast").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.True(Sta.Pump(() => session.View.Wizards.Any(w => w.Seat == Pet), TimeSpan.FromSeconds(30)));
            MyTurn(session, screen);

            var plate = Sta.Descendants(screen).OfType<WizardBadge>().Single(b => b.Seat == Pet);
            Assert.Equal("Cardboard Robot", plate.Plate.NameText);
            Assert.StartsWith("Spells left: ", plate.Plate.NoteText, StringComparison.Ordinal);
            Assert.Equal(session.View.Wizards.Single(w => w.Seat == Pet).PlainPips, plate.Plate.Pips.Count(p => !p.IsPower));       // minions show their pips (item 14)
            string tip = TipWords(plate.ToolTip);         // the plate's hover shows everything on it (item 2)
            Assert.Contains("a Myth minion of rank 1.", tip);
            Assert.Contains("Bonk", tip);
            Assert.Equal("minion.box-robot", Sta.Descendants(screen).OfType<WizardFigure>().Single(f => f.Minion is not null).Minion);
            Assert.Equal(session.View.Wizards.Count, Sta.Descendants(screen).OfType<WizardFigure>().Count());
            Assert.Contains(Texts(screen), t => t.Contains("Order:", StringComparison.Ordinal) && t.Contains("Cardboard Robot", StringComparison.Ordinal));

            for (int i = 0; i < 6 && session.View.Wizards.Any(w => w.Seat == Pet); i++)
            {
                Assert.True(session.Pass().Accepted);
                MyTurn(session, screen);
            }
            // The other side may have brought one of its own by now.
            Assert.Equal(session.View.Wizards.Count, Sta.Descendants(screen).OfType<WizardFigure>().Count());
            Assert.DoesNotContain(Sta.Descendants(screen).OfType<WizardFigure>(), f => f.Minion == "minion.box-robot");
        });

    [Fact]
    public void The_picture_of_a_duel_full_of_minions_shows_all_of_them()
    {
        Sta.Run(() =>
        {
            var shot = ShotStates.Minions();
            var screen = new DuelScreen();
            screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
            Sta.Layout(screen, 2560, 1040);
            Assert.Equal(4, Sta.Descendants(screen).OfType<WizardFigure>().Count(f => f.Minion is not null));
            Assert.Equal(8, Sta.Descendants(screen).OfType<WizardBadge>().Select(b => b.Seat).Distinct().Count());
        });
    }

    [Fact]
    public void A_polymorphed_wizard_is_drawn_as_what_it_is_for_now_and_everything_of_the_shadow_rules_is_on_the_plates() => Sta.Run(() =>
    {
        var shot = ShotStates.Shadow();
        var screen = new DuelScreen();
        screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log);
        foreach (var (w, h) in new[] { (2560, 1040), (1280, 720) })
        {
            Sta.Layout(screen, w, h);
            Assert.Equal(new[] { "shape.goose", "shape.walking-freezer" }, Sta.Descendants(screen).OfType<WizardFigure>().Select(f => f.Minion).OfType<string>().Order());
            // No chips under the plates (user, 2026-12-07): every effect is in the hover of its plate. Control: a label missing from Chrome's effects fails here.
            var hovers = Sta.Descendants(screen).OfType<WizardBadge>().SelectMany(b => Texts((DependencyObject)((System.Windows.Controls.ToolTip)b.ToolTip).Content)).ToArray();
            foreach (string label in new[] { "Taunt, 3 rounds", "Guardian 15%", "Owes blades, 2 turns", "Pact: 10% health so far", "Confused 50%", "Beguiled" })
            {
                Assert.Contains(label, hovers);
                Assert.DoesNotContain(label, Texts(screen));
            }
        }
    });

    [Fact]
    public void A_boss_stands_as_its_own_full_size_figure_and_says_boss() => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, new BossChoices { School = "storm", Mode = BossMode.Challenge, Seed = 2 });
        var death = DisplayModels.Chrome(session.View.Wizards.Single(w => w.Seat == new Seat(1, 0)), 8);
        Assert.Equal("boss.death", death.Picture);
        Assert.True(death.IsFigure);
        Assert.Equal("Death boss, level 150", death.Title);
        var me = DisplayModels.Chrome(session.View.Wizards.Single(w => w.Seat == Me), 4);
        Assert.Null(me.Picture);
        Assert.False(me.IsFigure);
    });

    [Fact]
    public void The_message_says_minion_when_only_minions_can_be_picked() => Sta.Run(() =>
    {
        var shot = ShotStates.Minions();
        var card = shot.View.Hand.First(c => c.Spell.Mode == TargetMode.EnemyMinion);
        Assert.Equal("a glowing minion", DuelScreen.Whom(shot.View, Targeting.For(shot.View, card).Choices));
        Assert.Equal("a glowing wizard or minion", DuelScreen.Whom(shot.View, shot.View.Wizards.Select(w => w.Seat).ToArray()));
        Assert.Equal("a glowing wizard", DuelScreen.Whom(shot.View, [Me]));
    });

    [Fact]
    public void The_end_shows_only_people() => Sta.Run(() =>
    {
        var view = ShotStates.Minions().View;
        var end = new EndScreen(new DuelStep.DuelOver(0, 5, false) { Before = view, After = view });
        Sta.Layout(end, 1280, 720);
        Assert.DoesNotContain(Sta.Descendants(end).OfType<WizardFigure>(), f => f.Minion is not null);
        Assert.All(view.Wizards.Where(w => w.Minion is not null), w => Assert.DoesNotContain(w.Name, Texts(end)));
    });

    [Fact]
    public void The_large_card_says_what_the_minion_does() => Sta.Run(() =>
    {
        var page = new CardPage(Pack.Spells, 50, Pack);
        Sta.Layout(page, 1280, 720);
        page.ShowLarge(Pack.Spell("fire.sir-toasts-a-lot"));
        Sta.Layout(page, 1280, 720);
        Assert.Contains(Texts(page), t => t.StartsWith("Hot Doorknob: ", StringComparison.Ordinal));
        page.ShowLarge(Pack.Spell("fire.spark"));
        Sta.Layout(page, 1280, 720);
        Assert.DoesNotContain(Texts(page), t => t.StartsWith("Hot Doorknob", StringComparison.Ordinal));
    });

    [Fact]
    public void Every_minion_every_shape_and_every_spell_of_theirs_has_a_picture() => Sta.Run(() =>
    {
        foreach (string id in Pack.Minions.Select(m => m.Id).Concat(Pack.Shapes.Select(s => s.Id)).Concat(Pack.MinionSpells.Select(s => s.Id)))
        {
            Assert.True(Doodles.Has(id), $"{id} has no picture in doodles.txt");
            Assert.False(Doodles.For(id, "#c8442a").Bounds.IsEmpty);
        }
    });

    /// <summary>All words of a tooltip, whether it is words or a drawn page.</summary>
    private static string TipWords(object? tip)
    {
        if (tip is string words) return words;
        var all = new List<string>();
        void Walk(object node)
        {
            if (node is TextBlock t) all.Add(t.Text);
            if (node is DependencyObject d) foreach (var child in LogicalTreeHelper.GetChildren(d)) Walk(child);
        }
        if (tip is ToolTip { Content: { } content }) Walk(content);
        return string.Join(" ", all);
    }
}
