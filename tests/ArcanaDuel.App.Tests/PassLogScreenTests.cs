using System.Windows.Controls;
using System.Windows.Documents;
using ArcanaDuel.App.Ui;
using ArcanaDuel.Content;
using ArcanaDuel.Core;
using ArcanaDuel.Play;

namespace ArcanaDuel.App.Tests;

/// <summary>P1 note 11, the 2D game's side: the duel log on the screen says when a wizard passes. A real duel session on a real <see cref="DuelScreen"/> (the person's pass goes
/// through the screen's own command, as the Pass button does), and the words are read from the log panel. The Play side (every mode) is <c>PassLogTests</c> in Play.Tests.</summary>
public sealed class PassLogScreenTests
{
    private static ContentPack Pack => SampleContent.StarterPack;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    private static string[] LogLines(DuelScreen screen) =>
        Sta.Descendants(screen.Log).OfType<TextBlock>().Select(t => string.Concat(t.Inlines.OfType<Run>().Select(r => r.Text))).Where(s => s.Length > 0).ToArray();

    private static DuelScreen Open(DuelSession session)
    {
        var screen = new DuelScreen();
        screen.Begin(session, PlaySpeed.Instant);
        Sta.Layout(screen, 1280, 720);
        Assert.True(Sta.Pump(() => session.IsChoosing, Wait), "the duel never asked for the person's choice");
        return screen;
    }

    [Fact]
    public void A_pass_by_the_person_shows_in_the_log_panel_of_the_duel_screen() => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 1, Seed = 13, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });
        var screen = Open(session);
        string name = session.View.Player.Name;
        Assert.DoesNotContain(LogLines(screen), l => l.Contains("passes"));           // CONTROL: before the pass nothing says it

        screen.TestPass();
        Assert.True(Sta.Pump(() => LogLines(screen).Any(l => l == $"{name} passes."), Wait), "the pass never reached the log; the log says: " + string.Join(" | ", LogLines(screen)));
        Assert.Single(LogLines(screen), l => l == $"{name} passes.");
        screen.Stop();
    });

    [Fact]
    public void CONTROL_a_cast_shows_the_cast_and_no_pass_line() => Sta.Run(() =>
    {
        using var session = DuelSession.Start(Pack, new DuelChoices { Format = DuelFormat.PvE, SideSize = 1, Seed = 13, Difficulty = Difficulty.Easy, PlayerSchool = "fire", OpponentSchool = "ice" });
        var screen = Open(session);
        string name = session.View.Player.Name;
        var view = session.View;
        var card = view.Hand.First(h => h.CanPay && !h.Spell.IsEnchant && !h.OnlyForFusing && h.Spell.Mode is TargetMode.SingleEnemy or TargetMode.SelfOrAlly);
        var target = card.Spell.Mode == TargetMode.SingleEnemy ? view.Wizards.First(w => w.Seat.Team == 1).Seat : view.Player.Seat;
        Assert.True(session.Cast(card.Id, target).Accepted);
        Assert.True(Sta.Pump(() => LogLines(screen).Any(l => l.StartsWith($"{name} casts ")), Wait), "the cast never reached the log: " + string.Join(" | ", LogLines(screen)));
        Assert.DoesNotContain(LogLines(screen).Where(l => l.StartsWith(name)), l => l.Contains("passes"));
        screen.Stop();
    });
}
