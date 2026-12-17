using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ArcanaDuel.App.Logic;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>Picking one to four enemies for a card on the 2D screen.</summary>
public sealed class SplitScreenTests
{
    private static readonly Seat Me = new(0, 0), A = new(1, 0), B = new(1, 1), C = new(1, 2);
    private const string Genie = "death.genie-with-fine-print", Title = "Genie with Fine Print";

    private static void Click(UIElement element) =>
        element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent });

    private static WizardBadge Plate(DuelScreen screen, Seat seat) => Sta.Descendants(screen).OfType<WizardBadge>().Single(b => b.Seat == seat);
    private static CombatButton CastButton(DuelScreen screen) =>
        Sta.Descendants(screen).OfType<CombatButton>().Single(b => b.Text.StartsWith("Cast", StringComparison.Ordinal));
    private static string[] Texts(DependencyObject root) => Sta.Descendants(root).OfType<TextBlock>().Select(t => t.Text).ToArray();

    private static void Play(int enemies, int seed, Action<DuelSession, DuelScreen> then) => Sta.Run(() =>
    {
        var deck = DeckRules.New("mine", "Mine", "death") with { Cards = [new DeckCard(Genie, 4), new DeckCard("death.dull-scythe", 3)] };
        using var session = DuelSession.Start(SampleContent.StarterPack, new DuelChoices
        {
            PlayerSchool = "death", OpponentSchool = "ice", Format = DuelFormat.PvPAlternating, Seed = seed, Difficulty = Difficulty.Easy, Level = 130, SideSize = enemies,
            Decks = new Dictionary<string, Deck> { ["death"] = deck },
        });
        var screen = new DuelScreen();
        screen.Begin(session, PlaySpeed.Instant);
        ToCard(session, screen);
        then(session, screen);
        screen.Stop();
    });

    /// <summary>On until the card can be paid, and then it is picked up.</summary>
    private static int ToCard(DuelSession session, DuelScreen screen)
    {
        while (true)
        {
            Assert.True(Sta.Pump(() => session.IsChoosing && screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal), TimeSpan.FromSeconds(30)), screen.InfoText);
            Sta.Layout(screen, 1920, 1080);
            if (session.View.Hand.FirstOrDefault(c => c.Spell.Id == Genie && c.CanPay) is { } card)
            {
                Click(Sta.Descendants(screen).OfType<CardControl>().First(c => c.CardId == card.Id));
                return card.Id;
            }
            Assert.True(session.Pass().Accepted);
            Sta.Pump(() => !session.IsChoosing, TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public void Clicks_pick_enemies_and_take_them_back_and_the_button_casts() => Play(3, 2, (session, screen) =>
    {
        var cast = new List<DuelStep.Cast>();
        screen.StepBegun += s => { if (s is DuelStep.Cast c && c.Caster == Me) cast.Add(c); };
        Assert.Equal($"Choosing targets for {Title}. Click one or more glowing wizards.", screen.InfoText);
        Assert.Equal(3, Targeting.For(session.View, session.View.Hand.First(c => c.Spell.Id == Genie)).Choices.Count);      // control: nobody fell and no minion came
        Assert.False(CastButton(screen).IsEnabled);
        Assert.Contains("Pick one to three enemies", Texts(screen));
        Assert.Contains("Base damage 340 to one, 255 to each of 2, 190 to each of 3", Texts(screen));

        Click(Plate(screen, C));
        Assert.True(session.IsChoosing);                                       // a click alone does not cast
        Assert.True(Plate(screen, C).IsPicked);
        Assert.False(Plate(screen, A).IsPicked);
        Assert.Equal("Cast on 1", CastButton(screen).Text);
        Assert.True(CastButton(screen).IsEnabled);
        Assert.Contains("Base damage 340", Texts(screen));

        Click(Plate(screen, A));
        Click(Plate(screen, B));
        Assert.Contains("Base damage 190 to each of 3", Texts(screen));
        Assert.EndsWith(". Click Cast.", screen.InfoText, StringComparison.Ordinal);
        Click(Plate(screen, B));                                               // taken back
        Assert.False(Plate(screen, B).IsPicked);
        Assert.Equal("Cast on 2", CastButton(screen).Text);
        Assert.Contains("Base damage 255 to each of 2", Texts(screen));
        Click(Plate(screen, Me));                                              // not an enemy
        Assert.Equal("Cast on 2", CastButton(screen).Text);

        CastButton(screen).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.True(Sta.Pump(() => cast.Count > 0, TimeSpan.FromSeconds(20)), screen.InfoText);
        Assert.Equal(Genie, cast[0].Spell.Id);
        if (cast[0].Outcome == CastOutcome.Resolved) Assert.Equal([A, C], cast[0].Hits.Select(h => h.Target));
        Assert.True(Sta.Pump(() => session.IsChoosing, TimeSpan.FromSeconds(20)));
        Sta.Layout(screen, 1920, 1080);
        Assert.DoesNotContain(Sta.Descendants(screen).OfType<WizardBadge>(), b => b.IsPicked);
    });

    [Fact]
    public void A_card_put_down_forgets_who_was_picked() => Play(2, 1, (session, screen) =>
    {
        Click(Plate(screen, A));
        Assert.True(Plate(screen, A).IsPicked);
        int id = session.View.Hand.First(c => c.Spell.Id == Genie).Id;
        Sta.Descendants(screen).OfType<CombatButton>().Single(b => b.Text == "Cancel").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.False(Plate(screen, A).IsPicked);
        Click(Sta.Descendants(screen).OfType<CardControl>().First(c => c.CardId == id));
        Assert.False(CastButton(screen).IsEnabled);
    });

    [Fact]
    public void Enter_casts_once_somebody_is_picked() => Play(2, 1, (session, screen) =>
    {
        using var source = new System.Windows.Interop.HwndSource(new System.Windows.Interop.HwndSourceParameters("keys") { WindowStyle = 0 });
        void Enter() => screen.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Enter) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Enter();
        Assert.Equal($"Choosing targets for {Title}", screen.InfoText.Split('.')[0]);      // nobody yet: nothing happens
        Click(Plate(screen, B));
        var cast = new List<DuelStep.Cast>();
        screen.StepBegun += s => { if (s is DuelStep.Cast c && c.Caster == Me) cast.Add(c); };
        Enter();
        Assert.True(Sta.Pump(() => cast.Count > 0, TimeSpan.FromSeconds(20)), screen.InfoText);
        Assert.Equal(Genie, cast[0].Spell.Id);
    });

    [Fact]
    public void With_one_enemy_left_a_click_casts_at_once() => Play(1, 1, (session, screen) =>
    {
        Assert.StartsWith($"Choosing a target for {Title}", screen.InfoText, StringComparison.Ordinal);
        Assert.False(screen.CastShown);
        Click(Plate(screen, A));
        Assert.True(Sta.Pump(() => !session.IsChoosing || screen.InfoText.StartsWith("Your turn", StringComparison.Ordinal), TimeSpan.FromSeconds(10)), screen.InfoText);
    });

    [Fact]
    public void The_picture_of_picking_shows_what_each_one_has() => Sta.Run(() =>
    {
        var shot = ShotStates.PickingSeveral();
        var screen = new DuelScreen();
        screen.ShowSnapshot(shot.View, PlaySpeed.Normal, shot.YourTurn, shot.Selected, shot.Targetable, shot.Info, shot.Log, shot.Picked);
        Sta.Layout(screen, 2560, 1040);
        Assert.Equal(shot.Picked, Sta.Descendants(screen).OfType<WizardBadge>().Where(b => b.IsPicked).Select(b => b.Seat));
        var picked = shot.View.Hand.First(c => c.Id == shot.Selected);
        Assert.Equal(TargetMode.SelectedEnemies, picked.Spell.Mode);
        var lines = DuelScreen.SharedPreview(shot.View, picked, shot.Picked).Lines;
        Assert.Equal(2 + shot.Picked.Count, lines.Count);                      // damage, blades, then one line for each
        Assert.Contains(lines, l => l.StartsWith("Bryn", StringComparison.Ordinal) && l.Contains('%'));
        Assert.Contains(lines, l => l.EndsWith(": nothing in the way", StringComparison.Ordinal));
    });
}
